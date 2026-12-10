using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed partial class QueryPlanner
{
    private const int MaxCachedMutationComparisons = 16;

    internal BatchStatement? TryRenderBatchDelete(
        DeleteCommand command, DefaultParameterProvider provider, string prefix,
        INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase, out bool hit)
    {
        hit = false;
        var dialect = _dialect();
        if (!dialect.SupportsDelete || naming is not (null or SnakeCaseNamingConvention)
            || command is not { Keys: null, BoundedKeys: null, OutputInto: null, ReturningColumns: null, Condition: { } source }
            || command.MappingVariant != MappingVariant.Default
            || DescribeBatchMutationPredicate(command.EntityType, source, naming, quoteIdentifiers, keywordCase) is not { } predicate)
        {
            return null;
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), predicate.Metadata,
            naming is not null, command.TableName, command.Schema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Delete);
        var key = new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, predicate.Shape), null, 0);
        var position = provider.Position;
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            var cursor = new DefaultParameterProvider { Position = position };
            var (_, parameters) = RenderPredicate(source, cursor, null, prefix, paramMode: true);
            if (!template.Matches(parameters, prefix, position))
            {
                return null;
            }

            provider.Position = cursor.Position;
            hit = true;
            return new BatchStatement(template.Format(dialect, parameters), parameters);
        }

        using var activity = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
        var capture = new SqlParameterTemplateCapture();
        var lowering = MutationParameterLowering.For(dialect, MutationRenderKind.Batch);
        var (whereSql, bindings) = RenderPredicate(source, provider, null, prefix, lowering, capture: capture);
        var (sql, parametersOnMiss) = SqlMutationBuilder.MakeDelete(dialect, quoteIdentifiers, naming, command, whereSql, bindings,
            keywordCase, provider, MutationRenderKind.Batch, lowering, metadataProvider: _metadataProvider, capture: capture);
        // Captured comparisons can share a slot, but each must emit a placeholder.
        if (capture.Finalize(sql, parametersOnMiss) is { } occurrences && occurrences.OccurrenceCount == predicate.Occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, parametersOnMiss, key.Step.Shape, prefix, position) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, parametersOnMiss);
    }

    private (object? Metadata, ShapeKey Shape, int Occurrences)? DescribeBatchMutationPredicate(
        Type entityType, QueryCommand source, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        if (DescribeBatchMutationSource(entityType, source, naming, quoteIdentifiers, keywordCase) is not { } predicate)
        {
            return null;
        }

        var shape = ShapeIdentity.TryCreate(new ShapeHeader(entityType, null, _contextType, 0), predicate.Condition, null, null);
        return shape is null ? null : (BatchTemplateCache.Stamp(predicate.Metadata), shape, predicate.Occurrences);
    }

    // Capture producers use this same proof but key on their freshly rendered SQL, not a predicate template.
    private (IEntityMetadata Metadata, LambdaExpression Condition, int Occurrences)? DescribeBatchMutationSource(
        Type entityType, QueryCommand source, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        if (_metadataProvider is not DefaultEntityMetadataProvider || _scopeResolver is not DefaultEntityVariantResolver
            || entityType.IsInterface || entityType == typeof(TableAlias)
            || source is not { Cache: true, CustomData: null, Joins: null or { Length: 0 }, Ctes: null or { Count: 0 }, HasDataModifyingCte: false }
            || source.MappingVariant != MappingVariant.Default
            || source.Condition is not LambdaExpression input
            || CountBatchMutationComparisons(entityType, input, out _) == 0
            || QueryCommand.HasApplicableFiltersInCommandGraph(source, _context))
        {
            return null;
        }

        var from = GetFrom(entityType, MappingVariant.Default);
        if (source.From is not null && !ReferenceEquals(source.From, from))
        {
            return null;
        }

        var metadata = _metadataProvider.GetMetadata(entityType, MappingVariant.Default);
        foreach (var property in metadata.Properties)
        {
            if (property.Converter is not null)
            {
                return null;
            }
        }

        if (!source.IsPrepared)
        {
            source.PrepareCommand(false, CancellationToken.None);
        }

        if (source.EntityType != entityType || (source.From is not null && !ReferenceEquals(source.From, from))
            || source.ReferencedQueries is { Count: > 0 } || source.HasUnkeyedSqlShape
            || source.HasUnkeyedTupleInValues || source.HasTopLevelInValues
            || source.ResolvedQuoteIdentifiers != quoteIdentifiers || source.ResolvedKeywordCase != keywordCase
            || !ReferenceEquals(source.ResolvedNamingConvention, naming)
            || source.PreparedCondition is not { } prepared)
        {
            return null;
        }

        var condition = prepared as LambdaExpression ?? Expression.Lambda(input.Type, prepared, input.Parameters);
        if (CountBatchMutationComparisons(entityType, condition, out var occurrences) == 0)
        {
            return null;
        }

        return (metadata, condition, occurrences);
    }

    private static int CountBatchMutationComparisons(Type entityType, LambdaExpression predicate, out int occurrences)
    {
        if (predicate.Parameters is { Count: 1 } && predicate.Parameters[0].Type == entityType)
            return CountBatchMutationComparisons(predicate.Parameters[0], predicate.Body, MaxCachedMutationComparisons, out occurrences);

        occurrences = 0;
        return 0;
    }

    // Bound the SQL and the tree walk by counting all leaves, even checks with no placeholder.
    private static int CountBatchMutationComparisons(ParameterExpression row, Expression node, int budget, out int occurrences)
    {
        occurrences = 0;
        if (budget == 0)
            return 0;

        // A NOT wrapper does not emit another binding. The original expression still determines the key and SQL.
        var predicate = node is UnaryExpression { NodeType: ExpressionType.Not, Method: null } unary ? unary.Operand : node;
        if (BatchReadExpression.IsMappedBooleanColumn(row, predicate))
            return 1;

        if (predicate is not BinaryExpression { Conversion: null } binary)
        {
            return 0;
        }

        if (binary is { Method: null, NodeType: ExpressionType.AndAlso or ExpressionType.OrElse })
        {
            var left = CountBatchMutationComparisons(row, binary.Left, budget - 1, out var leftOccurrences);
            if (left == 0)
            {
                return 0;
            }
            var right = CountBatchMutationComparisons(row, binary.Right, budget - left, out var rightOccurrences);
            if (right == 0)
                return 0;

            occurrences = leftOccurrences + rightOccurrences;
            return left + right;
        }

        if (BatchReadExpression.IsMappedCaptureComparison(row, binary))
        {
            occurrences = 1;
            return 1;
        }

        return (BatchReadExpression.IsMappedNullCheck(row, binary)
            || BatchReadExpression.IsMappedColumnComparison(row, binary)) ? 1 : 0;
    }
}
