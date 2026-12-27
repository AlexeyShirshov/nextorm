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
        command.EnsureAnalysis(CancellationToken.None);
        var dialect = _dialect();
        if (!dialect.SupportsDelete || naming is not (null or SnakeCaseNamingConvention)
            || command is not { Keys: null, BoundedKeys: null, OutputInto: null, ReturningColumns: null, Condition: { } source }
            || command.MappingVariant != MappingVariant.Default
            || DescribeBatchMutationPredicate(command.EntityType, source, naming, quoteIdentifiers, keywordCase) is not { } description)
        {
            return null;
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), description.Metadata,
            naming is not null, command.TableName, command.Schema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Delete,
            ContextType: _contextType);
        PackedShapeTokens packed;
        var writer = ShapeTokenWriter.RentAnalysis();
        try
        {
            writer.AddObject(description.Packed);
            packed = writer.ToPacked();
        }
        finally
        {
            writer.ReturnAnalysis();
        }

        var key = new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, packed), null, 0);
        var position = provider.Position;
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            // Bind from the prepared analysis slots only. Capture parameters allocate
            // no generated names, so a hit leaves the provider cursor untouched.
            var hitLayout = QueryPlan.GetLayout(description.Analysis, description.Source);
            if (template.TryBind(description.Analysis.Captures, description.Analysis.Handles, prefix, hitLayout.Values, hitLayout.HasValue) is not { } parameters)
            {
                return null;
            }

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
        var missLayout = QueryPlan.GetLayout(description.Analysis, description.Source);
        var missOccurrenceMap = InvocationSlotBinder.BuildOccurrenceMap(
            description.Analysis.Captures, description.Analysis.Handles, parametersOnMiss, missLayout.Groups, missLayout.Values, missLayout.HasValue, description.Source);
        if (capture.Finalize(sql, parametersOnMiss) is { } occurrences && occurrences.OccurrenceCount == description.Occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, parametersOnMiss, description.Analysis.Captures, prefix, position, missOccurrenceMap) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, parametersOnMiss);
    }

    // The predicate's identity is the prepared command's packed shape (the child
    // stream): entity and route types, mapping variant, result type, source,
    // projection and the WHERE roots with their capture slots. The context-type
    // partition the old raw header carried travels in Settings instead.
    private (object? Metadata, PackedShapeTokens Packed, int Occurrences, QueryAnalysis Analysis, QueryCommand Source)? DescribeBatchMutationPredicate(
        Type entityType, QueryCommand source, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        if (DescribeBatchMutationSource(entityType, source, naming, quoteIdentifiers, keywordCase) is not { } predicate)
        {
            return null;
        }

        var analysis = source.EnsureAnalysis();
        if (analysis.Shape is not { } child)
        {
            return null;
        }

        return (BatchTemplateCache.Stamp(predicate.Metadata), child, predicate.Occurrences, analysis, source);
    }

    // Capture producers use this same proof but key on their freshly rendered SQL, not a predicate template.
    private (IEntityMetadata Metadata, int Occurrences)? DescribeBatchMutationSource(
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

        return (metadata, occurrences);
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
