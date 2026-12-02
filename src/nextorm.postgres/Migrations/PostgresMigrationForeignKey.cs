using System.Text.Json;

namespace NextORM.Postgres;

/// <summary>One explicitly managed PostgreSQL foreign key, expressed using physical identifiers.</summary>
/// <param name="Name">The constraint name on the dependent table.</param>
/// <param name="DependentSchema">The dependent table's schema.</param>
/// <param name="DependentTable">The dependent table.</param>
/// <param name="DependentColumn">The referencing column.</param>
/// <param name="PrincipalSchema">The principal table's schema.</param>
/// <param name="PrincipalTable">The referenced table.</param>
/// <param name="PrincipalColumn">The referenced primary-key column.</param>
public sealed record PostgresMigrationForeignKey(string Name, string DependentSchema, string DependentTable,
    string DependentColumn, string PrincipalSchema, string PrincipalTable, string PrincipalColumn);

internal static class PostgresMigrationForeignKeys
{
    internal static PostgresMigrationForeignKey[] Add(MigrationTable[] tables, PostgresMigrationForeignKey[] previous,
        PostgresMigrationForeignKey? requested, List<string> statements)
    {
        foreach (var key in previous)
        {
            if (key is null)
                throw new JsonException("Expected a non-null PostgreSQL foreign key.");
            Resolve(tables, key);
        }

        if (requested is null || previous.Contains(requested))
            return previous;

        var (dependent, principal) = Resolve(tables, requested);
        if (previous.Any(key => key.DependentSchema == requested.DependentSchema
            && key.DependentTable == requested.DependentTable && key.Name == requested.Name))
            throw new NotSupportedException($"PostgreSQL foreign key '{requested.Name}' cannot replace an existing managed constraint.");

        statements.Add($"ALTER TABLE {PostgresMigrationSchema.Qualify(dependent)} ADD CONSTRAINT {PostgresMigrationSchema.Quote(requested.Name)} "
            + $"FOREIGN KEY ({PostgresMigrationSchema.Quote(requested.DependentColumn)}) "
            + $"REFERENCES {PostgresMigrationSchema.Qualify(principal)} ({PostgresMigrationSchema.Quote(requested.PrincipalColumn)});");
        return [.. previous, requested];
    }

    private static (MigrationTable Dependent, MigrationTable Principal) Resolve(
        MigrationTable[] tables, PostgresMigrationForeignKey key)
    {
        var dependent = tables.FirstOrDefault(table => table.Schema == key.DependentSchema && table.Table == key.DependentTable);
        var principal = tables.FirstOrDefault(table => table.Schema == key.PrincipalSchema && table.Table == key.PrincipalTable);
        var source = dependent?.Columns.FirstOrDefault(column => column.Name == key.DependentColumn);
        var target = principal?.Columns.FirstOrDefault(column => column.Name == key.PrincipalColumn && column.Key);
        if (dependent is null || principal is null || source is null || target is null
            || principal.Columns.Count(column => column.Key) != 1 || source.Type != target.Type)
            throw new NotSupportedException($"PostgreSQL foreign key '{key.Name}' from '{key.DependentSchema}.{key.DependentTable}.{key.DependentColumn}' "
                + $"to '{key.PrincipalSchema}.{key.PrincipalTable}.{key.PrincipalColumn}' requires managed columns of the same storage type and a single-column primary key.");
        return (dependent, principal);
    }

    internal static string Snapshot(MigrationTable[] tables, PostgresMigrationForeignKey[] keys) =>
        (keys.Length == 0
            ? JsonSerializer.Serialize(new { Provider = "postgresql", Tables = tables })
            : JsonSerializer.Serialize(new { Provider = "postgresql", Tables = tables, ForeignKeys = keys })) + "\n";
}
