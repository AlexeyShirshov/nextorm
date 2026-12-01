using System.Text.Json;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>Generates offline, additive goose migrations for ordinary SQLite tables.</summary>
public static class SqliteAdditiveMigration
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    private const int MaxSnapshotLength = 1024 * 1024;

    /// <summary>Compares explicitly selected models with the last matching SQLite snapshot.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last managed snapshot, including a single-table Initial snapshot.
    /// The limit is 1,048,576 UTF-16 code units.</param>
    /// <param name="models">The full target set of ordinary, non-sharded model types.</param>
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    public static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        ArgumentNullException.ThrowIfNull(models);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("SQLite snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a SQLite schema snapshot object.");
        var previous = root.TryGetProperty("Tables", out var tables)
            ? tables.Deserialize<MigrationTable[]>()
            : [root.Deserialize<MigrationTable>()!];
        var desired = models.Select(model => SqliteInitialMigration.Project(model, options))
            .OrderBy(table => table.Table, StringComparer.Ordinal).ToArray();
        var oldByName = Index(previous);
        var newByName = Index(desired);
        var statements = new List<string>();

        foreach (var old in oldByName.Values)
        {
            if (!newByName.TryGetValue(old.Table, out var target)
                || !string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"SQLite additive migration cannot remove or rename '{old.Table}'.");

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) || column != next)
                    throw new NotSupportedException($"SQLite additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"SQLite additive migration cannot change the key of '{old.Table}'.");

            var oldNames = old.Columns.Select(column => column.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var added in target.Columns.Where(column => !oldNames.Contains(column.Name)))
            {
                if (!added.Nullable || added.Key)
                    throw new NotSupportedException($"SQLite additive migration requires a nullable non-key column: '{old.Table}.{added.Name}'.");
                statements.Add($"ALTER TABLE {SqliteInitialMigration.Qualify(old.Table)} ADD COLUMN {SqliteInitialMigration.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey(table.Table)))
            statements.Add(SqliteInitialMigration.CreateTable(table));

        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                JsonSerializer.Serialize(new { Tables = desired }) + "\n");
    }

    private static Dictionary<string, MigrationTable> Index(MigrationTable[]? tables)
    {
        var result = new Dictionary<string, MigrationTable>(StringComparer.OrdinalIgnoreCase);
        if (tables is null || tables.Length == 0)
            throw new NotSupportedException("SQLite additive migration requires a nonempty table set.");

        foreach (var table in tables)
        {
            if (table is null || table.Schema != "main" || string.IsNullOrWhiteSpace(table.Table)
                || table.Columns is not { Length: > 0 }
                || table.Columns.Any(column => column is null || string.IsNullOrWhiteSpace(column.Name)
                    || column.Type is not ("TEXT" or "INTEGER" or "REAL" or "BLOB") || column.Key && column.Nullable)
                || table.Columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != table.Columns.Length
                || !result.TryAdd(table.Table, table))
                throw new NotSupportedException("SQLite additive migration requires distinct ordinary tables and columns in main.");
        }

        return result;
    }
}
