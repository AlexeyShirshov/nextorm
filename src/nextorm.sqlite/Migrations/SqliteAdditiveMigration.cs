using System.Text.Json;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>Generates offline, additive goose migrations for ordinary SQLite tables.</summary>
public static class SqliteAdditiveMigration
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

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
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false);

    /// <summary>Generates only table and ordinary column removals for a managed SQLite schema.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last snapshot for the same managed set, at most 1,048,576 UTF-16 code units.</param>
    /// <param name="models">All remaining managed models. Omission means removal; verify dependencies before applying.</param>
    /// <returns>Up SQL with a data-loss warning per removal and the complete target snapshot, or null for no change.</returns>
    public static (string Sql, string Snapshot)? GenerateRemovals(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: true);

    internal static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly, bool requireEmptyTables = false,
        SqliteMigrationForeignKey? requestedKey = null)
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
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        var existingKey = root.TryGetProperty("ForeignKey", out var keyElement)
            ? keyElement.Deserialize<SqliteMigrationForeignKey>() ?? throw new JsonException("Expected a SQLite foreign key object.")
            : null;
        existingKey?.Validate(previous!);
        existingKey?.Validate(desired);
        if (requestedKey is not null && requestedKey != existingKey)
        {
            requestedKey.Validate(desired);
            throw requestedKey.Refuse("adding or replacing a key after Initial is not automatic; adding a constraint to an existing column requires rebuilding the table");
        }
        var statements = new List<string>();

        var hasReplacement = false;
        foreach (var old in oldByName.Values)
        {
            if (!newByName.TryGetValue(old.Table, out var target))
            {
                if (removalsOnly)
                {
                    var table = SqliteInitialMigration.Qualify(old.Table);
                    statements.Add($"-- WARNING: data loss: dropping table {table}.\nDROP TABLE {table};");
                    continue;
                }
                throw new NotSupportedException($"SQLite additive migration cannot remove or rename '{old.Table}'.");
            }
            if (!string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"SQLite migration cannot rename '{old.Table}'.");

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
                {
                    var table = SqliteInitialMigration.Qualify(old.Table);
                    var name = SqliteInitialMigration.Quote(column.Name);
                    statements.Add($"-- WARNING: data loss: dropping column {table}.{name}.\nALTER TABLE {table} DROP COLUMN {name};");
                }
                else if (column != next)
                {
                    if (!removalsOnly && next is { Type: "INTEGER", Key: false }
                        && column is { Type: "TEXT", Key: false }
                        && column.Name == next.Name && column.Nullable == next.Nullable)
                        throw new NotSupportedException($"SQLite additive migration cannot change '{old.Table}.{column.Name}' from TEXT to INTEGER. Write a manual migration to rebuild the table with an explicit data transfer rule that handles values that cannot be converted.");

                    if (!removalsOnly && !requireEmptyTables && column is { Type: "TEXT", Key: false, Nullable: true }
                        && next == (column with { Nullable = false }))
                        throw new NotSupportedException($"SQLite cannot safely change '{old.Table}.{column.Name}' from TEXT NULL to TEXT NOT NULL. Write a manual migration that defines how to handle existing NULL values and brings the data into compliance before setting NOT NULL.");

                    throw new NotSupportedException($"SQLite additive migration cannot change or remove '{old.Table}.{column.Name}'.");
                }
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"SQLite additive migration cannot change the key of '{old.Table}'.");

            var oldNames = old.Columns.Select(column => column.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var additions = target.Columns.Where(column => !oldNames.Contains(column.Name));
            if (removalsOnly)
            {
                var replacement = additions.Take(2).ToArray();
                if (replacement.Length != 0)
                {
                    var removed = old.Columns.Where(column => !newColumns.ContainsKey(column.Name)).Take(2).ToArray();
                    if (replacement.Length != 1 || removed.Length != 1 || replacement[0].Key || removed[0].Key
                        || !replacement[0].Nullable || !removed[0].Nullable || replacement[0].Type != removed[0].Type)
                        throw new NotSupportedException($"Sqlite removal migration cannot add column '{old.Table}.{replacement[0].Name}'.");
                    hasReplacement = true;
                }
                additions = replacement;
            }
            foreach (var added in additions)
            {
                if (added.Key)
                    throw new NotSupportedException($"SQLite additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = SqliteInitialMigration.Qualify(old.Table);
                if (!added.Nullable)
                {
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"SQLite additive migration requires a nullable non-key column when existing rows are possible: '{old.Table}.{added.Name}'. Cannot add required column {tableName}.{SqliteInitialMigration.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type; rebuild the table when required by SQLite.");
                    statements.Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                statements.Add($"ALTER TABLE {tableName} ADD COLUMN {SqliteInitialMigration.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey(table.Table)))
        {
            if (removalsOnly)
                throw new NotSupportedException($"SQLite removal migration cannot add table '{table.Table}'.");
            statements.Add(SqliteInitialMigration.CreateTable(table));
        }

        if (hasReplacement && statements.Count != 2)
            throw new NotSupportedException("Sqlite reviewable column replacement must be the only transition in the migration.");

        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                SqliteMigrationForeignKey.Snapshot(desired, existingKey));
    }

    internal static Dictionary<string, MigrationTable> Index(MigrationTable[]? tables, bool allowEmpty = false)
    {
        var result = new Dictionary<string, MigrationTable>(StringComparer.OrdinalIgnoreCase);
        if (tables is null || !allowEmpty && tables.Length == 0)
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
