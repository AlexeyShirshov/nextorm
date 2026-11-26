using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed partial class QueryPlanner
{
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

        var capture = new SqlParameterTemplateCapture();
        var lowering = MutationParameterLowering.For(dialect, MutationRenderKind.Batch);
        var (whereSql, bindings) = RenderPredicate(source, provider, null, prefix, lowering, capture: capture);
        var (sql, parametersOnMiss) = SqlMutationBuilder.MakeDelete(dialect, quoteIdentifiers, naming, command, whereSql, bindings,
            keywordCase, provider, MutationRenderKind.Batch, lowering, metadataProvider: _metadataProvider, capture: capture);
        if (parametersOnMiss.Count == 1 && capture.Finalize(sql, parametersOnMiss) is { } occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, parametersOnMiss, key.Step.Shape, prefix, position) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, parametersOnMiss);
    }

    private (object? Metadata, ShapeKey Shape)? DescribeBatchMutationPredicate(
        Type entityType, QueryCommand source, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        if (_metadataProvider is not DefaultEntityMetadataProvider || _scopeResolver is not DefaultEntityVariantResolver
            || entityType.IsInterface || entityType == typeof(TableAlias)
            || source is not { Cache: true, CustomData: null, Joins: null or { Length: 0 }, Ctes: null or { Count: 0 }, HasDataModifyingCte: false }
            || source.MappingVariant != MappingVariant.Default
            || source.Condition is not LambdaExpression input || !IsBatchDeleteEquality(entityType, input)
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
            || source.ReferencedQueries is { Count: > 0 } || source.HasUnkeyedScalarInValues
            || source.HasUnkeyedTupleInValues || source.HasTopLevelInValues
            || source.ResolvedQuoteIdentifiers != quoteIdentifiers || source.ResolvedKeywordCase != keywordCase
            || !ReferenceEquals(source.ResolvedNamingConvention, naming)
            || source.PreparedCondition is not { } prepared)
        {
            return null;
        }

        var condition = prepared as LambdaExpression ?? Expression.Lambda(input.Type, prepared, input.Parameters);
        if (!IsBatchDeleteEquality(entityType, condition))
        {
            return null;
        }

        var shape = ShapeIdentity.TryCreate(new ShapeHeader(entityType, null, _contextType, 0), condition, null, null);
        return shape is null ? null : (BatchTemplateCache.Stamp(metadata), shape);
    }

    // The first supported form is a mapped column compared to one live capture. SQL functions,
    // compound predicates and literal-dependent comparisons still use the regular mutation path.
    private static bool IsBatchDeleteEquality(Type entityType, LambdaExpression predicate)
        => predicate.Body is BinaryExpression
        {
            NodeType: ExpressionType.Equal,
            Left: MemberExpression { Member: PropertyInfo, Expression: ParameterExpression },
            Right: MemberExpression { Member: FieldInfo, Expression: ConstantExpression },
        } && BatchReadExpression.IsSupportedPredicate(entityType, predicate);
}
