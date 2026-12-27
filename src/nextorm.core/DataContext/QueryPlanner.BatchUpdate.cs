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
        command.EnsureAnalysis(CancellationToken.None);
        var dialect = _dialect();
        if (!dialect.SupportsUpdate || naming is not (null or SnakeCaseNamingConvention)
            || command is not { Keys: null, OutputInto: null, ReturningColumns: null, DynamicColumns: null }
            || command.MappingVariant != MappingVariant.Default
            || DescribeBatchUpdate(command, dialect, naming, quoteIdentifiers, keywordCase) is not { } description)
        {
            return null;
        }

        var (key, occurrenceCount, analysis) = description;
        var position = provider.Position;
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            // Known generated SET parameters: allocate their names first (exactly as
            // the miss render does, so the cursor layout is identical), convert each
            // constant through its property, and bind the WHERE captures from the
            // prepared analysis. No predicate render runs on a hit.
            var cursor = new DefaultParameterProvider { Position = position };
            var generatedNames = new string[command.Assignments.Count];
            var generatedValues = new object?[command.Assignments.Count];
            for (var i = 0; i < command.Assignments.Count; i++)
            {
                var assignment = command.Assignments[i];
                generatedNames[i] = cursor.GetParamName();
                generatedValues[i] = DurationStorage.ToParameterValue(assignment.Constant, assignment.Property, dialect);
            }

            var hitLayout = QueryPlan.GetLayout(analysis, command.Source);
            if (template.TryBind(analysis.Captures, analysis.Handles, prefix, generatedNames, generatedValues, hitLayout.Values, hitLayout.HasValue) is not { } parameters)
            {
                return null;
            }

            provider.Position = cursor.Position;
            hit = true;
            return new BatchStatement(template.Format(dialect, parameters), parameters);
        }

        var parametersOnMiss = new List<Parameter>(occurrenceCount);
        using var activity = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
        var capture = new SqlParameterTemplateCapture();
        var lowering = MutationParameterLowering.For(dialect, MutationRenderKind.Batch);
        var (setSql, _) = RenderAssignments(command, provider, parametersOnMiss, prefix, lowering, capture);
        var (whereSql, _) = RenderPredicate(command.Source, provider, parametersOnMiss, prefix, lowering, capture: capture);
        var (sql, bindings) = SqlMutationBuilder.MakeUpdate(dialect, quoteIdentifiers, naming, command, setSql, parametersOnMiss, whereSql,
            provider, keywordCase, MutationRenderKind.Batch, lowering, metadataProvider: _metadataProvider, capture: capture);
        var missLayout = QueryPlan.GetLayout(analysis, command.Source);
        var missOccurrenceMap = InvocationSlotBinder.BuildOccurrenceMap(
            analysis.Captures, analysis.Handles, bindings, missLayout.Groups, missLayout.Values, missLayout.HasValue, command.Source);
        if (capture.Finalize(sql, bindings) is { } occurrences && occurrences.OccurrenceCount == occurrenceCount
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, analysis.Captures, prefix, position, command.Assignments.Count, missOccurrenceMap) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, bindings);
    }

    private (BatchTemplateCache.EntryKey Key, int OccurrenceCount, QueryAnalysis Analysis)? DescribeBatchUpdate(
        UpdateCommand command, ISqlDialect dialect, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        var assignments = command.Assignments;
        if (!HasDirectBatchUpdateAssignments(assignments)
            || DescribeBatchMutationPredicate(command.EntityType, command.Source, naming, quoteIdentifiers, keywordCase) is not { } predicate
            || assignments.Count + predicate.Occurrences > MaxCachedUpdateBindings)
        {
            return null;
        }

        // Append the ordered SET layout, not the assigned values, after the
        // predicate's packed child: per assignment its constant type, column name
        // and auto-mapped flag, in assignment order.
        PackedShapeTokens packed;
        var writer = ShapeTokenWriter.RentAnalysis();
        try
        {
            writer.AddObject(predicate.Packed);
            for (var i = 0; i < assignments.Count; i++)
            {
                var assignment = assignments[i];
                var property = assignment.Property;
                writer.AddType(assignment.Constant!.GetType());
                writer.AddText(property.ColumnName);
                writer.AddBool(property.IsColumnNameAuto);
            }

            packed = writer.ToPacked();
        }
        finally
        {
            writer.ReturnAnalysis();
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), predicate.Metadata,
            naming is not null, command.TableName, command.TableSchema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Update,
            ContextType: _contextType);
        var key = new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, packed), null, 0);
        return (key, assignments.Count + predicate.Occurrences, predicate.Analysis);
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
