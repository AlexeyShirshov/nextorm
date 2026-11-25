namespace NextORM.Core;

// Only single-row VALUES inserts with directly bound values. Query-sourced inserts and captures
// can read batch-local state, and text, converters or defaults can specialize the SQL.
internal static class BatchInsertTemplate
{
    internal static BatchStatement? TryRender(
        InsertCommand command, ISqlDialect dialect, INamingConvention? naming, bool quoteIdentifiers,
        KeywordCase keywordCase, DefaultParameterProvider provider, out bool hit)
    {
        hit = false;
        if (Describe(command, dialect, naming, quoteIdentifiers, keywordCase) is not { } key)
        {
            return null;
        }

        var position = provider.Position;
        if (BatchTemplateCache.TryGet(key, out var template))
        {
            var cursor = new DefaultParameterProvider { Position = position };
            var parameters = new List<Parameter>(command.Columns.Count);
            foreach (var column in command.Columns)
            {
                // Same column order and value normalization as the single-row VALUES renderer.
                var value = DurationStorage.ToParameterValue(column.Values[0].Constant, column.Property, dialect);
                parameters.Add(new Parameter(cursor.GetParamName(), value));
            }

            if (!template.Matches(parameters, string.Empty, position))
            {
                return null;
            }

            provider.Position = cursor.Position;
            hit = true;
            return new BatchStatement(template.Format(dialect, parameters), parameters);
        }

        var capture = new SqlParameterTemplateCapture();
        var (sql, bindings) = SqlMutationBuilder.MakeInsert(dialect, quoteIdentifiers, naming, command,
            keywordCase, parameterProvider: provider, renderKind: MutationRenderKind.Batch, capture: capture);
        if (bindings.Count == command.Columns.Count && capture.Finalize(sql, bindings) is { } occurrences
            && BatchTemplateCache.Template.TryCreate(occurrences, bindings, key.Step.Shape, string.Empty, position) is { } candidate)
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
                RowCount: 1, Columns.Count: > 0, Source: null, IdentityColumn: null, ReturningColumns: null,
                OutputInto: null, DynamicColumns: null, IgnoreConflicts: false, KeepIdentity: false,
                IsBulkReturning: false,
            }
            || command.MappingVariant != MappingVariant.Default || command.EntityType.IsInterface)
        {
            return null;
        }

        foreach (var column in command.Columns)
        {
            if (column.Property.Converter is not null
                || column.Values is not [{ IsDefault: false, IsColumn: false, Constant: int or long or short or byte or bool }])
            {
                return null;
            }
        }

        // No renderer consults scoped metadata for the default variant. The raw identifiers and
        // convention flags uniquely describe its naming inputs, in the order they're written.
        var tokens = new ShapeToken[command.Columns.Count + 1];
        tokens[0] = new ShapeToken(ShapeTokenKind.Node, command.EntityType);
        var hash = new HashCode();
        hash.Add(tokens[0]);
        for (var i = 0; i < command.Columns.Count; i++)
        {
            var column = command.Columns[i];
            var property = column.Property;
            var token = new ShapeToken(ShapeTokenKind.Literal, column.Values[0].Constant!.GetType(),
                property.ColumnName, property.IsColumnNameAuto ? 1 : 0);
            tokens[i + 1] = token;
            hash.Add(token);
        }

        var settings = new BatchTemplateCache.Settings(BatchTemplateCache.Stamp(dialect), null, naming is not null,
            command.TableName, command.TableSchema, command.IsTableNameAuto, quoteIdentifiers, keywordCase, SqlStatementType.Insert);
        return new BatchTemplateCache.EntryKey(new BatchTemplateCache.Key(settings, new ShapeKey(tokens, [], hash.ToHashCode())), null, 0);
    }
}
