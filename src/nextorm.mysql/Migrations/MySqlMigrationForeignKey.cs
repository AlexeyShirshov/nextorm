using System.Text.Json;

namespace NextORM.MySql;

/// <summary>One explicitly managed MySQL or MariaDB foreign key, expressed using physical identifiers.</summary>
/// <param name="Name">The constraint name on the dependent table.</param>
/// <param name="DependentSchema">The dependent table's schema.</param>
/// <param name="DependentTable">The dependent table.</param>
/// <param name="DependentColumn">The referencing column.</param>
/// <param name="PrincipalSchema">The principal table's schema.</param>
/// <param name="PrincipalTable">The referenced table.</param>
/// <param name="PrincipalColumn">The referenced primary-key column.</param>
public sealed record MySqlMigrationForeignKey(string Name, string DependentSchema, string DependentTable,
    string DependentColumn, string PrincipalSchema, string PrincipalTable, string PrincipalColumn);

internal static class MySqlMigrationForeignKeys
{
    internal static MySqlMigrationForeignKey[] Add(MigrationTable[] tables, MySqlMigrationForeignKey[] previous,
        MySqlMigrationForeignKey? requested, List<string> statements, bool mariaDb)
    {
        var dialect = mariaDb ? "MariaDB" : "MySQL";
        foreach (var key in previous)
        {
            if (key is null)
                throw new JsonException($"Expected a non-null {dialect} foreign key.");
            Resolve(tables, key, dialect);
        }

        if (requested is null || previous.Contains(requested))
            return previous;

        var (dependent, principal) = Resolve(tables, requested, dialect);
        if (previous.Any(key => string.Equals(key.DependentSchema, requested.DependentSchema, StringComparison.OrdinalIgnoreCase)
            && string.Equals(key.Name, requested.Name, StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException($"{dialect} foreign key '{requested.Name}' cannot replace an existing managed constraint.");

        if (string.IsNullOrWhiteSpace(requested.Name) || requested.Name.Length > 64 || requested.Name.Any(c => char.IsControl(c) || char.IsSurrogate(c)) || requested.Name.EndsWith(' '))
            throw new NotSupportedException($"{dialect} foreign key '{requested.Name}' requires a nonempty name of at most 64 BMP characters without control characters or a trailing space.");

        statements.Add($"ALTER TABLE {MySqlMigrationSchema.Qualify(dependent)} ADD CONSTRAINT {MySqlMigrationSchema.Quote(requested.Name)} "
            + $"FOREIGN KEY ({MySqlMigrationSchema.Quote(requested.DependentColumn)}) "
            + $"REFERENCES {MySqlMigrationSchema.Qualify(principal)} ({MySqlMigrationSchema.Quote(requested.PrincipalColumn)});");
        return [.. previous, requested];
    }

    private static (MigrationTable Dependent, MigrationTable Principal) Resolve(
        MigrationTable[] tables, MySqlMigrationForeignKey key, string dialect)
    {
        var dependent = tables.FirstOrDefault(table => table.Schema == key.DependentSchema && table.Table == key.DependentTable);
        var principal = tables.FirstOrDefault(table => table.Schema == key.PrincipalSchema && table.Table == key.PrincipalTable);
        var source = dependent?.Columns.FirstOrDefault(column => column.Name == key.DependentColumn);
        var target = principal?.Columns.FirstOrDefault(column => column.Name == key.PrincipalColumn && column.Key);
        if (key.DependentSchema != key.PrincipalSchema || dependent is null || principal is null || source is null || target is null
            || target.Type is "text" or "longblob"
            || principal.Columns.Count(column => column.Key) != 1 || source.Type != target.Type)
            throw new NotSupportedException($"{dialect} foreign key '{key.Name}' from '{key.DependentSchema}.{key.DependentTable}.{key.DependentColumn}' "
                + $"to '{key.PrincipalSchema}.{key.PrincipalTable}.{key.PrincipalColumn}' requires managed columns of the same indexable storage type in one database and a single-column primary key.");
        return (dependent, principal);
    }

    internal static string Snapshot(MigrationTable[] tables, MySqlMigrationForeignKey[] keys, bool mariaDb) =>
        (keys.Length == 0
            ? JsonSerializer.Serialize(new { Provider = mariaDb ? "mariadb" : "mysql", Tables = tables })
            : JsonSerializer.Serialize(new { Provider = mariaDb ? "mariadb" : "mysql", Tables = tables, ForeignKeys = keys })) + "\n";
}
