namespace NextORM.Core;

// Only VALUES inserts with directly bound values. Query-sourced inserts and captures
// can read batch-local state, and text, converters or defaults can specialize the SQL.
internal static class BatchInsertTemplate
{
    // Bound the amount of SQL and binding layout that a wide VALUES producer can retain in L1.
    internal const int MaxCachedBindings = 256;

    internal static BatchStatement? TryRender(
        InsertCommand command, ISqlDialect dialect, INamingConvention? naming, bool quoteIdentifiers,
        KeywordCase keywordCase, DefaultParameterProvider provider, out bool hit)
    {
        hit = false;
        command.EnsureAnalysis(CancellationToken.None);
        if (Describe(command, dialect, naming, quoteIdentifiers, keywordCase) is not { } key)
        {
            return null;
        }

        var position = provider.Position;
        var bindingCount = command.RowCount * command.Columns.Count;
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            var cursor = new DefaultParameterProvider { Position = position };
            var parameters = new List<Parameter>(bindingCount);
            // The input stores values by column; the renderer allocates names in row-major order.
            for (var row = 0; row < command.RowCount; row++)
            {
                foreach (var column in command.Columns)
                {
                    var value = DurationStorage.ToParameterValue(column.Values[row].Constant, column.Property, dialect);
                    parameters.Add(new Parameter(cursor.GetParamName(), value));
                }
            }

            if (!template.Matches(parameters, string.Empty, position))
            {
                return null;
            }

            provider.Position = cursor.Position;
            hit = true;
            return new BatchStatement(template.Format(dialect, parameters), parameters);
        }

        using var activity = QueryActivities.Source.StartActivity(QueryActivities.SqlRender);
        var capture = new SqlParameterTemplateCapture();
        var (sql, bindings) = SqlMutationBuilder.MakeInsert(dialect, quoteIdentifiers, naming, command,
            keywordCase, parameterProvider: provider, renderKind: MutationRenderKind.Batch, capture: capture);
        if (bindings.Count == bindingCount && capture.Finalize(sql, bindings) is { } occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, [], string.Empty, position, bindingCount) is { } candidate)
        {
            BatchTemplateCache.Set(key, candidate);
        }

        return new BatchStatement(sql, bindings);
    }

    private static BatchTemplateCache.EntryKey? Describe(
        InsertCommand command, ISqlDialect dialect, INamingConvention? naming, bool quoteIdentifiers, KeywordCase keywordCase)
    {
        if (naming is not (null or SnakeCaseNamingConvention)
            || command is not
            {
                RowCount: > 0, Columns.Count: > 0, Source: null, IdentityColumn: null, ReturningColumns: null,
                OutputInto: null, DynamicColumns: null, IgnoreConflicts: false, KeepIdentity: false,
                IsBulkReturning: false,
            }
            || command.MappingVariant != MappingVariant.Default || command.EntityType.IsInterface
            || command.RowCount > MaxCachedBindings / command.Columns.Count)
        {
            return null;
        }

        // The row count determines the VALUES layout. For a column with one supported binding type
        // across all rows, store its type and identifier once rather than storing a token per cell.
        PackedShapeTokens packed;
        var writer = ShapeTokenWriter.RentAnalysis();
        try
        {
            writer.AddType(command.EntityType);
            writer.AddInt(command.RowCount);
            for (var i = 0; i < command.Columns.Count; i++)
            {
                var column = command.Columns[i];
                var property = column.Property;
                if (property.Converter is not null || column.Values.Count != command.RowCount)
                {
                    return null;
                }

                var firstValue = column.Values[0].Constant;
                if (firstValue is not (int or long or short or byte or bool or decimal))
                {
                    return null;
                }

                var valueType = firstValue.GetType();
                for (var row = 0; row < command.RowCount; row++)
                {
                    var value = column.Values[row];
                    if (value.IsDefault || value.IsColumn || value.IsExpression || value.Constant?.GetType() != valueType)
                    {
                        return null;
                    }
                }

                writer.AddType(valueType);
                writer.AddText(property.ColumnName);
                writer.AddBool(property.IsColumnNameAuto);
            }

            packed = writer.ToPacked();
        }
        finally
        {
            writer.ReturnAnalysis();
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), null, naming is not null,
            command.TableName, command.TableSchema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Insert);
        return new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, packed), null, 0);
    }
}
