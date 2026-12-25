using System.Text.Json;

namespace NextORM.Sqlite;

/// <summary>One explicitly managed SQLite foreign key in main, using physical identifiers.</summary>
/// <param name="Name">The constraint name on the dependent table.</param>
/// <param name="DependentTable">The table containing the foreign key column.</param>
/// <param name="DependentColumn">The referencing column.</param>
/// <param name="PrincipalTable">The referenced table.</param>
/// <param name="PrincipalColumn">The referenced primary key column.</param>
public sealed record SqliteMigrationForeignKey(string Name, string DependentTable, string DependentColumn,
    string PrincipalTable, string PrincipalColumn)
{
    internal void Validate(MigrationTable[] tables)
    {
        var dependent = tables.FirstOrDefault(table => table.Table == DependentTable);
        var principal = tables.FirstOrDefault(table => table.Table == PrincipalTable);
        if (dependent is null || principal is null || !dependent.Columns.Any(column => column.Name == DependentColumn))
            throw Refuse("both tables and the referencing column must be in the managed SQLite main schema");
        if (principal.Columns.Count(column => column.Key) != 1
            || !principal.Columns.Any(column => column.Key && column.Name == PrincipalColumn))
            throw Refuse("the referenced column must be the single-column primary key");
        if (string.IsNullOrWhiteSpace(Name) || Name.Any(char.IsControl))
            throw Refuse("the constraint name must be nonempty and contain no control characters");
    }

    internal NotSupportedException Refuse(string reason) => new(
        $"SQLite foreign key '{Name}' from '{DependentTable}.{DependentColumn}' to '{PrincipalTable}.{PrincipalColumn}': {reason}.");

    internal static string Snapshot(MigrationTable[] tables, SqliteMigrationForeignKey? key) =>
        (key is null ? JsonSerializer.Serialize(new { Tables = tables })
            : JsonSerializer.Serialize(new { Tables = tables, ForeignKey = key })) + "\n";
}
