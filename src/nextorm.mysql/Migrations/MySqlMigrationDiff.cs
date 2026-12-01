using System.Text.Json;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>Generates offline, additive goose migrations for ordinary MySQL tables.</summary>
internal static class MySqlMigrationDiff
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

    /// <summary>Compares explicitly selected models with the last matching MySQL snapshot.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last managed snapshot, including a single-table Initial snapshot.
    /// The limit is 1,048,576 UTF-16 code units.</param>
    /// <param name="models">The full target set of ordinary, non-sharded model types.</param>
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    internal static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false);

    /// <summary>Generates only table and ordinary column removals for a managed MySQL schema.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last snapshot for the same managed set, at most 1,048,576 UTF-16 code units.</param>
    /// <param name="models">All remaining managed models. Omission means removal; verify dependencies before applying.</param>
    /// <returns>Up SQL with a data-loss warning per removal and the complete target snapshot, or null for no change.</returns>
    internal static (string Sql, string Snapshot)? GenerateRemovals(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: true);

    private static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        ArgumentNullException.ThrowIfNull(models);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("MySQL snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a MySQL schema snapshot object.");
        if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
            || provider.GetString() != "mysql" || !root.TryGetProperty("Tables", out var tables))
            throw new JsonException("Expected a MySQL migration snapshot.");
        var previous = tables.Deserialize<MigrationTable[]>();
        var desired = models.Select(model => MySqlMigrationSchema.Project(model, options))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        var statements = new List<string>();

        foreach (var old in oldByName.Values)
        {
            if (!newByName.TryGetValue((old.Schema, old.Table), out var target))
            {
                if (removalsOnly)
                {
                    var table = MySqlMigrationSchema.Qualify(old);
                    statements.Add($"-- WARNING: data loss: dropping table {table}.\nDROP TABLE {table};");
                    continue;
                }
                throw new NotSupportedException($"MySQL additive migration cannot remove or rename '{old.Table}'.");
            }
            if (!string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"MySQL migration cannot rename '{old.Table}'.");

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
                {
                    var table = MySqlMigrationSchema.Qualify(old);
                    var name = MySqlMigrationSchema.Quote(column.Name);
                    statements.Add($"-- WARNING: data loss: dropping column {table}.{name}.\nALTER TABLE {table} DROP COLUMN {name};");
                }
                else if (column != next)
                    throw new NotSupportedException($"MySQL additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"MySQL additive migration cannot change the key of '{old.Table}'.");

            var oldNames = old.Columns.Select(column => column.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var added in target.Columns.Where(column => !oldNames.Contains(column.Name)))
            {
                if (removalsOnly || !added.Nullable || added.Key)
                    throw new NotSupportedException($"MySQL additive migration requires a nullable non-key column: '{old.Table}.{added.Name}'.");
                statements.Add($"ALTER TABLE {MySqlMigrationSchema.Qualify(old)} ADD COLUMN {MySqlMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"MySQL removal migration cannot add table '{table.Table}'.");
            statements.Add(MySqlMigrationSchema.CreateTable(table));
        }

        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                JsonSerializer.Serialize(new { Provider = "mysql", Tables = desired }) + "\n");
    }

    internal static Dictionary<(string Schema, string Table), MigrationTable> Index(MigrationTable[]? tables, bool allowEmpty = false)
    {
        var result = new Dictionary<(string Schema, string Table), MigrationTable>();
        if (tables is null || !allowEmpty && tables.Length == 0)
            throw new NotSupportedException("MySQL additive migration requires a nonempty table set.");

        foreach (var table in tables)
        {
            if (table is null || table.Schema is null || string.IsNullOrWhiteSpace(table.Table)
                || table.Columns is not { Length: > 0 }
                || table.Columns.Any(column => column is null || string.IsNullOrWhiteSpace(column.Name)
                    || column.Type is not ("text" or "smallint" or "int" or "bigint" or "float" or "double" or "longblob" or "decimal(65,30)" or "tinyint(1)" or "date" or "time(6)" or "datetime(6)") || column.Key && column.Nullable)
                || table.Columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != table.Columns.Length
                || !result.TryAdd((table.Schema, table.Table), table))
                throw new NotSupportedException("MySQL additive migration requires distinct ordinary tables and columns.");
        }

        return result;
    }
}
