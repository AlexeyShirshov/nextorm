namespace NextORM.Postgres;

/// <summary>One explicitly managed ordinary non-unique single-column PostgreSQL index, expressed using physical identifiers.</summary>
/// <param name="Name">The index name in <paramref name="Schema"/>.</param>
/// <param name="Schema">The schema of the indexed table and of the index.</param>
/// <param name="Table">The indexed table.</param>
/// <param name="Column">The single indexed column. Expressions, predicates, uniqueness and multi-column indexes are not supported.</param>
public sealed record PostgresMigrationIndex(string Name, string Schema, string Table, string Column);

internal static class PostgresMigrationIndexes
{
    internal static PostgresMigrationIndex[] Previous(MigrationTable[] tables, PostgresMigrationIndex[]? previous, string source)
    {
        if (previous is null || previous.Length == 0)
            return [];

        var seen = new HashSet<(string Schema, string Name)>();
        foreach (var index in previous)
        {
            if (index is null || string.IsNullOrWhiteSpace(index.Name) || string.IsNullOrWhiteSpace(index.Schema)
                || string.IsNullOrWhiteSpace(index.Table) || string.IsNullOrWhiteSpace(index.Column)
                || !seen.Add((index.Schema, index.Name)))
                throw new NotSupportedException($"PostgreSQL migration snapshot ({source}) requires distinct ordinary indexes with nonempty name, schema, table and column.");
            Resolve(tables, index);
        }

        return previous;
    }

    internal static PostgresMigrationIndex Resolve(MigrationTable[] tables, PostgresMigrationIndex index)
    {
        ArgumentNullException.ThrowIfNull(index);
        _ = PostgresMigrationSchema.Quote(index.Name);
        _ = PostgresMigrationSchema.Quote(index.Schema);
        _ = PostgresMigrationSchema.Quote(index.Table);
        _ = PostgresMigrationSchema.Quote(index.Column);
        var table = tables.FirstOrDefault(candidate => candidate.Schema == index.Schema && candidate.Table == index.Table);
        if (table is null || !table.Columns.Any(column => column.Name == index.Column))
            throw new NotSupportedException(
                $"PostgreSQL idempotent index generation requires index '{index.Name}' on an existing managed column; column '{index.Schema}.{index.Table}.{index.Column}' was not found in the target models.");
        return index;
    }

    internal static PostgresMigrationIndex[] FilterToTables(MigrationTable[] tables, PostgresMigrationIndex[] previous)
        => previous.Where(index => tables.Any(table => table.Schema == index.Schema && table.Table == index.Table
            && table.Columns.Any(column => column.Name == index.Column))).ToArray();
}
