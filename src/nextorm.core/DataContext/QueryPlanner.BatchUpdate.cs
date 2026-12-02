namespace NextORM.Core;

internal sealed partial class QueryPlanner
{
    // Use the same 256-slot budget as INSERT, including the WHERE placeholders.
    private const int MaxCachedUpdateBindings = 256;

    internal bool IsPlainBatchUpdateOrDelete(
        MutationCommand command, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
        => naming is (null or SnakeCaseNamingConvention) && command.MappingVariant == MappingVariant.Default && command.OutputInto is null
            && (command switch
            {
                DeleteCommand { Keys: null, BoundedKeys: null, Condition: { } source } delete
                    => DescribeBatchMutationSource(delete.EntityType, source, naming, quoteIdentifiers, keywordCase) is not null,
                UpdateCommand { Keys: null, DynamicColumns: null } update
                    => HasDirectBatchUpdateAssignments(update.Assignments)
                        && DescribeBatchMutationSource(update.EntityType, update.Source, naming, quoteIdentifiers, keywordCase) is { } predicate
                        && update.Assignments.Count + predicate.Occurrences <= MaxCachedUpdateBindings,
                _ => false,
            });

    internal BatchStatement? TryRenderBatchUpdate(
        UpdateCommand command, DefaultParameterProvider provider, string prefix,
        INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase, out bool hit)
    {
        hit = false;
        var dialect = _dialect();
        if (!dialect.SupportsUpdate || naming is not (null or SnakeCaseNamingConvention)
            || command is not { Keys: null, OutputInto: null, ReturningColumns: null, DynamicColumns: null }
            || command.MappingVariant != MappingVariant.Default
            || DescribeBatchUpdate(command, dialect, naming, quoteIdentifiers, keywordCase) is not { } description)
        {
            return null;
        }

        var position = provider.Position;
        var (key, occurrenceCount) = description;
        var parameters = new List<Parameter>(occurrenceCount);
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            var cursor = new DefaultParameterProvider { Position = position };
            // Eligible SET values are already provider values. Allocate their names before the WHERE.
            foreach (var assignment in command.Assignments)
            {
                parameters.Add(new Parameter(cursor.GetParamName(), assignment.Constant));
            }
            RenderPredicate(command.Source, cursor, parameters, prefix, paramMode: true);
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
        var (setSql, _) = RenderAssignments(command, provider, parameters, prefix, lowering, capture);
        var (whereSql, _) = RenderPredicate(command.Source, provider, parameters, prefix, lowering, capture: capture);
        var (sql, bindings) = SqlMutationBuilder.MakeUpdate(dialect, quoteIdentifiers, naming, command, setSql, parameters, whereSql,
            provider, keywordCase, MutationRenderKind.Batch, lowering, metadataProvider: _metadataProvider, capture: capture);
        if (capture.Finalize(sql, bindings) is { } occurrences && occurrences.OccurrenceCount == occurrenceCount
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, key.Step.Shape, prefix, position) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, bindings);
    }

    private (BatchTemplateCache.EntryKey Key, int OccurrenceCount)? DescribeBatchUpdate(
        UpdateCommand command, ISqlDialect dialect, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        var assignments = command.Assignments;
        if (!HasDirectBatchUpdateAssignments(assignments)
            || DescribeBatchMutationPredicate(command.EntityType, command.Source, naming, quoteIdentifiers, keywordCase) is not { } predicate
            || assignments.Count + predicate.Occurrences > MaxCachedUpdateBindings)
        {
            return null;
        }

        // Append the ordered SET layout, not the assigned values, to the predicate's shape.
        var offset = predicate.Shape.Tokens.Length;
        var tokens = new ShapeToken[offset + assignments.Count];
        predicate.Shape.Tokens.CopyTo(tokens, 0);
        var hash = new HashCode();
        hash.Add(predicate.Shape.Hash);
        for (var i = 0; i < assignments.Count; i++)
        {
            var assignment = assignments[i];
            var property = assignment.Property;
            var token = new ShapeToken(ShapeTokenKind.Literal, assignment.Constant!.GetType(),
                property.ColumnName, property.IsColumnNameAuto ? 1 : 0);
            tokens[offset + i] = token;
            hash.Add(token);
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), predicate.Metadata,
            naming is not null, command.TableName, command.TableSchema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Update);
        var shape = new ShapeKey(predicate.Shape.Header, tokens, predicate.Shape.Captures, hash.ToHashCode());
        var key = new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, shape), null, 0);
        return (key, assignments.Count + predicate.Occurrences);
    }

    private static bool HasDirectBatchUpdateAssignments(IReadOnlyList<UpdateAssignment> assignments)
    {
        if (assignments.Count is 0 or >= MaxCachedUpdateBindings)
        {
            return false;
        }

        foreach (var assignment in assignments)
        {
            if (assignment is not
                {
                    Kind: UpdateValueKind.Constant,
                    Constant: int or long or short or byte or bool or decimal,
                    Property: { Converter: null, RangeColumns: null },
                })
            {
                return false;
            }
        }

        return true;
    }
}
