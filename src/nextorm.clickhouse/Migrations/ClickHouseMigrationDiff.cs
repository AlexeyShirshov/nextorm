using System.Text.Json;
using NextORM.Core;

namespace NextORM.ClickHouse;

/// <summary>Generates offline, additive goose migrations for ordinary ClickHouse tables.</summary>
internal static class ClickHouseMigrationDiff
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

    /// <summary>Compares explicitly selected models with the last matching ClickHouse snapshot.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last managed snapshot, including a single-table Initial snapshot.
    /// The limit is 1,048,576 UTF-16 code units.</param>
    /// <param name="models">The full target set of ordinary, non-sharded model types.</param>
    /// <param name="requireEmptyTables">The caller ensures affected tables remain empty through application.</param>
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    internal static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool requireEmptyTables = false)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false, requireEmptyTables);

    /// <summary>Generates only table and ordinary column removals for a managed ClickHouse schema.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last snapshot for the same managed set, at most 1,048,576 UTF-16 code units.</param>
    /// <param name="models">All remaining managed models. Omission means removal; verify dependencies before applying.</param>
    /// <returns>Up SQL with a data-loss warning per removal and the complete target snapshot, or null for no change.</returns>
    internal static (string Sql, string Snapshot)? GenerateRemovals(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: true);

    private static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly, bool requireEmptyTables = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        ArgumentNullException.ThrowIfNull(models);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("ClickHouse snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a ClickHouse schema snapshot object.");
        if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
            || provider.GetString() != "clickhouse" || !root.TryGetProperty("Tables", out var tables))
            throw new JsonException("Expected a ClickHouse migration snapshot.");
        var previous = tables.Deserialize<MigrationTable[]>();
        var desired = models.Select(model => ClickHouseMigrationSchema.Project(model, options))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        var statements = new List<string>();

        var hasReplacement = false;
        foreach (var old in oldByName.Values)
        {
            if (!newByName.TryGetValue((old.Schema, old.Table), out var target))
            {
                if (removalsOnly)
                {
                    var table = ClickHouseMigrationSchema.Qualify(old);
                    statements.Add($"-- WARNING: data loss: dropping table {table}.\nDROP TABLE {table};");
                    continue;
                }
                throw new NotSupportedException($"ClickHouse additive migration cannot remove or rename '{old.Table}'.");
            }
            if (!string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"ClickHouse migration cannot rename '{old.Table}'.");

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
                {
                    var table = ClickHouseMigrationSchema.Qualify(old);
                    var name = ClickHouseMigrationSchema.Quote(column.Name);
                    statements.Add($"-- WARNING: data loss: dropping column {table}.{name}.\nALTER TABLE {table} DROP COLUMN {name};");
                }
                else if (!removalsOnly && next is { Key: false, Type: "Int32" }
                    && column is { Key: false, Type: "String" } && column.Nullable == next.Nullable)
                {
                    var table = ClickHouseMigrationSchema.Qualify(old);
                    var name = ClickHouseMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"ClickHouse cannot change {table}.{name} from String to Int32 without a conversion rule. Write a manual migration that defines how to convert existing values and handles values that cannot be converted or are outside the Int32 range.");
                }
                else if (!removalsOnly && next is { Key: false, Type: "String", Nullable: false }
                    && column is { Key: false, Type: "String", Nullable: true })
                {
                    var table = ClickHouseMigrationSchema.Qualify(old);
                    var name = ClickHouseMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"ClickHouse cannot change {table}.{name} from Nullable(String) to String automatically. Write a manual migration that defines how to handle existing NULL values before removing Nullable.");
                }
                else if (column != next)
                    throw new NotSupportedException($"ClickHouse additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"ClickHouse additive migration cannot change the key of '{old.Table}'.");

            var oldNames = old.Columns.Select(column => column.Name).ToHashSet(StringComparer.Ordinal);
            var additions = target.Columns.Where(column => !oldNames.Contains(column.Name));
            if (removalsOnly)
            {
                var replacement = additions.Take(2).ToArray();
                if (replacement.Length != 0)
                {
                    var removed = old.Columns.Where(column => !newColumns.ContainsKey(column.Name)).Take(2).ToArray();
                    if (replacement.Length != 1 || removed.Length != 1 || replacement[0].Key || removed[0].Key
                        || !replacement[0].Nullable || !removed[0].Nullable || replacement[0].Type != removed[0].Type)
                        throw new NotSupportedException($"ClickHouse removal migration cannot add column '{old.Table}.{replacement[0].Name}'.");
                    hasReplacement = true;
                }
                additions = replacement;
            }
            foreach (var added in additions)
            {
                if (added.Key)
                    throw new NotSupportedException($"ClickHouse additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = ClickHouseMigrationSchema.Qualify(old);
                if (!added.Nullable)
                {
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"ClickHouse cannot add required column {tableName}.{ClickHouseMigrationSchema.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type.");
                    statements.Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                statements.Add($"ALTER TABLE {tableName} ADD COLUMN {ClickHouseMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"ClickHouse removal migration cannot add table '{table.Table}'.");
            statements.Add(ClickHouseMigrationSchema.CreateTable(table));
        }

        if (hasReplacement && statements.Count != 2)
            throw new NotSupportedException("ClickHouse reviewable column replacement must be the only transition in the migration.");

        return statements.Count == 0 ? null
            : ("-- +goose NO TRANSACTION\n-- +goose Up\n" + string.Join("\n", statements) + "\n",
                JsonSerializer.Serialize(new { Provider = "clickhouse", Tables = desired }) + "\n");
    }

    internal static Dictionary<(string Schema, string Table), MigrationTable> Index(MigrationTable[]? tables, bool allowEmpty = false)
    {
        var result = new Dictionary<(string Schema, string Table), MigrationTable>();
        if (tables is null || !allowEmpty && tables.Length == 0)
            throw new NotSupportedException("ClickHouse additive migration requires a nonempty table set.");

        foreach (var table in tables)
        {
            if (table is null || table.Schema is null || table.Schema.Length != 0 && string.IsNullOrWhiteSpace(table.Schema) || string.IsNullOrWhiteSpace(table.Table)
                || table.Columns is not { Length: > 0 }
                || table.Columns.Any(column => column is null || string.IsNullOrWhiteSpace(column.Name)
                    || column.Type is not ("Int8" or "UInt8" or "Int16" or "UInt16" or "Int32" or "UInt32" or "Int64" or "UInt64" or "Bool" or "Float32" or "Float64" or "Decimal(38,10)" or "String" or "UUID" or "Date32" or "DateTime64(7)") || column.Key && column.Nullable)
                || table.Columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() != table.Columns.Length
                || !result.TryAdd((table.Schema, table.Table), table))
                throw new NotSupportedException("ClickHouse additive migration requires distinct ordinary tables and columns.");
        }

        return result;
    }
}
