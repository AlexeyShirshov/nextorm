using System.Text.Json;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>Generates offline, additive goose migrations for ordinary PostgreSQL tables.</summary>
internal static class PostgresMigrationDiff
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

    /// <summary>Compares explicitly selected models with the last matching PostgreSQL snapshot.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last managed snapshot, including a single-table Initial snapshot.
    /// The limit is 1,048,576 UTF-16 code units.</param>
    /// <param name="models">The full target set of ordinary, non-sharded model types.</param>
    /// <param name="requireEmptyTables">The caller ensures affected tables remain empty through application.</param>
    /// <param name="foreignKey">An explicitly requested foreign key, if any.</param>
    /// <param name="mappingVariant">An explicit variant, or null to resolve each model as before.</param>
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    internal static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool requireEmptyTables = false,
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false, requireEmptyTables, foreignKey, mappingVariant);

    /// <summary>Generates removals or a reviewable drop/add transition for one compatible nullable column.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last snapshot for the same managed set, at most 1,048,576 UTF-16 code units.</param>
    /// <param name="models">All remaining managed models. Omission means removal; verify dependencies before applying.</param>
    /// <param name="mappingVariant">An explicit variant, or null to resolve each model as before.</param>
    /// <returns>Up SQL with a data-loss warning per removal and the complete target snapshot, or null for no change.</returns>
    internal static (string Sql, string Snapshot)? GenerateRemovals(
        DataContextBuilder options, string previousSnapshot, Type[] models, MappingVariant? mappingVariant = null)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: true, mappingVariant: mappingVariant);

    internal const string BucketTemplate = "bucket_${BUCKET}";

    internal static (string GlobalSql, string BucketSql, string Snapshot) GenerateMixed(
        DataContextBuilder options, string previousSnapshot, Type globalModel, Type bucketModel,
        MappingVariant bucketVariant, string bucketSchema)
    {
        var global = PostgresMigrationSchema.Project(globalModel, options);
        var bucket = PostgresMigrationSchema.Project(bucketModel, options, bucketVariant);
        if (global.Schema != "public" || bucket.Schema != bucketSchema)
            throw new NotSupportedException("Mixed PostgreSQL history requires a public model and a matching bucket-local model.");
        if (PostgresMigrationSchema.CreateTable(bucket).Contains('$'))
            throw new NotSupportedException("Mixed PostgreSQL history does not support dollar signs in bucket identifiers.");
        var bucketStatements = new List<string>();
        var result = GenerateProjected(previousSnapshot, [bucket with { Schema = BucketTemplate }, global],
            removalsOnly: false, requireEmptyTables: false, foreignKey: null, bucketStatements)!.Value;
        return (result.Sql, "-- +goose Up\n-- +goose envsub on\n" + string.Join("\n", bucketStatements)
            + "\n-- +goose envsub off\n", result.Snapshot);
    }

    private static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly, bool requireEmptyTables = false,
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        var desired = models.Select(model => PostgresMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        return GenerateProjected(previousSnapshot, desired, removalsOnly, requireEmptyTables, foreignKey);
    }

    private static (string Sql, string Snapshot)? GenerateProjected(
        string previousSnapshot, MigrationTable[] desired, bool removalsOnly, bool requireEmptyTables,
        PostgresMigrationForeignKey? foreignKey, List<string>? bucketStatements = null)
    {
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("PostgreSQL snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a PostgreSQL schema snapshot object.");
        if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
            || provider.GetString() != "postgresql" || !root.TryGetProperty("Tables", out var tables))
            throw new JsonException("Expected a PostgreSQL migration snapshot.");
        var previous = tables.Deserialize<MigrationTable[]>();
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        if (bucketStatements is not null && !oldByName.ContainsKey((BucketTemplate, desired[0].Table)))
            throw new NotSupportedException("Mixed PostgreSQL history requires an existing bucket template in the previous snapshot.");
        var statements = new List<string>();
        var tableRename = ResolveTableRename(oldByName, newByName, !removalsOnly && bucketStatements is null);

        var hasReplacement = false;
        var renameCount = 0;
        var columnRenames = new Dictionary<(string Schema, string Table, string OldName), string>();
        foreach (var old in oldByName.Values)
        {
            if (ReferenceEquals(old, tableRename.Source))
            {
                statements.Add($"ALTER TABLE {PostgresMigrationSchema.Qualify(old)} RENAME TO {PostgresMigrationSchema.Quote(tableRename.Target!.Table)};");
                continue;
            }
            if (!newByName.TryGetValue((old.Schema, old.Table), out var target))
            {
                if (removalsOnly)
                {
                    var table = PostgresMigrationSchema.Qualify(old);
                    statements.Add($"-- WARNING: data loss: dropping table {table}.\nDROP TABLE {table};");
                    continue;
                }
                throw new NotSupportedException($"PostgreSQL additive migration cannot remove or rename '{old.Table}'.");
            }
            if (!string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"PostgreSQL migration cannot rename '{old.Table}'.");

            var oldColumns = old.Columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
            var renameByOldName = new Dictionary<string, MigrationColumn>(StringComparer.Ordinal);
            if (!removalsOnly)
            {
                foreach (var next in target.Columns)
                {
                    if (next.RenameFrom is not { } oldName)
                        continue;
                    if (string.Equals(oldName, next.Name, StringComparison.Ordinal))
                        throw new NotSupportedException($"PostgreSQL column rename hint for '{old.Table}.{next.Name}' must name a different previous column.");
                    if (oldColumns.TryGetValue(next.Name, out var current))
                    {
                        if (string.Equals(current.RenameFrom, oldName, StringComparison.Ordinal))
                            continue;
                        if (oldColumns.ContainsKey(oldName))
                            throw new NotSupportedException($"PostgreSQL column rename hint '{oldName}' to '{next.Name}' conflicts with existing columns in '{old.Table}'.");
                        throw new NotSupportedException($"PostgreSQL column rename hint for '{old.Table}.{next.Name}' refers to missing column '{oldName}' in schema '{old.Schema}'.");
                    }
                    if (!oldColumns.TryGetValue(oldName, out var source))
                        throw new NotSupportedException($"PostgreSQL column rename hint for '{old.Table}.{next.Name}' refers to missing column '{oldName}' in schema '{old.Schema}'.");
                    if (!SameColumnShape(source, next))
                        throw new NotSupportedException($"PostgreSQL column rename hint for '{old.Table}.{next.Name}' is incompatible with previous column '{oldName}'.");
                    if (!renameByOldName.TryAdd(oldName, next))
                        throw new NotSupportedException($"PostgreSQL column '{oldName}' in '{old.Table}' is mapped to more than one new column.");
                    columnRenames.Add((old.Schema, old.Table, oldName), next.Name);
                }
            }

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
            foreach (var column in old.Columns)
            {
                if (renameByOldName.TryGetValue(column.Name, out var renamed))
                {
                    var table = PostgresMigrationSchema.Qualify(old);
                    statements.Add($"ALTER TABLE {table} RENAME COLUMN {PostgresMigrationSchema.Quote(column.Name)} TO {PostgresMigrationSchema.Quote(renamed.Name)};");
                    renameCount++;
                }
                else if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
                {
                    var table = PostgresMigrationSchema.Qualify(old);
                    var name = PostgresMigrationSchema.Quote(column.Name);
                    statements.Add($"-- WARNING: data loss: dropping column {table}.{name}.\nALTER TABLE {table} DROP COLUMN {name};");
                }
                else if (!removalsOnly && next is not null && !column.Key && !next.Key
                    && column.Nullable == next.Nullable && column.Type == "text" && next.Type == "integer")
                {
                    var table = PostgresMigrationSchema.Qualify(old);
                    var name = PostgresMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"PostgreSQL cannot safely convert {table}.{name} from text to integer without an explicit conversion rule. Write a manual migration that defines how to convert existing values and how to handle values that cannot be converted.");
                }
                else if (!removalsOnly && !requireEmptyTables && column is { Key: false, Type: "text", Nullable: true }
                    && next == (column with { Nullable = false }))
                {
                    var table = PostgresMigrationSchema.Qualify(old);
                    var name = PostgresMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"PostgreSQL cannot safely change {table}.{name} from nullable text to NOT NULL without a guarantee or a rule for existing data. Write a manual migration that specifies how to handle existing NULL values and brings the data into compliance before setting NOT NULL.");
                }
                else if (!SameColumnShape(column, next))
                    throw new NotSupportedException($"PostgreSQL additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            var oldKeys = old.Columns.Where(column => column.Key)
                .Select(column => renameByOldName.GetValueOrDefault(column.Name, column)).ToArray();
            var desiredKeys = target.Columns.Where(column => column.Key).ToArray();
            if (oldKeys.Length != desiredKeys.Length
                || oldKeys.Zip(desiredKeys).Any(pair => pair.First.Name != pair.Second.Name
                    || !SameColumnShape(pair.First, pair.Second)))
                throw new NotSupportedException($"PostgreSQL additive migration cannot change the key of '{old.Table}'.");

            var oldNames = old.Columns.Select(column => column.Name).ToHashSet(StringComparer.Ordinal);
            var renamedTargets = renameByOldName.Values.Select(column => column.Name).ToHashSet(StringComparer.Ordinal);
            var additions = target.Columns.Where(column => !oldNames.Contains(column.Name) && !renamedTargets.Contains(column.Name));
            if (removalsOnly)
            {
                var replacement = additions.Take(2).ToArray();
                if (replacement.Length != 0)
                {
                    var removed = old.Columns.Where(column => !newColumns.ContainsKey(column.Name)).Take(2).ToArray();
                    if (replacement.Length != 1 || removed.Length != 1 || replacement[0].Key || removed[0].Key
                        || !replacement[0].Nullable || !removed[0].Nullable || replacement[0].Type != removed[0].Type)
                        throw new NotSupportedException($"PostgreSQL removal migration cannot add column '{old.Table}.{replacement[0].Name}'.");
                    hasReplacement = true;
                }
                additions = replacement;
            }
            foreach (var added in additions)
            {
                if (added.Key)
                    throw new NotSupportedException($"PostgreSQL additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = PostgresMigrationSchema.Qualify(old);
                if (!added.Nullable)
                {
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"PostgreSQL cannot add required column {tableName}.{PostgresMigrationSchema.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type.");
                    statements.Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                StatementsFor(old).Add($"ALTER TABLE {tableName} ADD COLUMN {PostgresMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !ReferenceEquals(table, tableRename.Target)
            && !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"PostgreSQL removal migration cannot add table '{table.Table}'.");
            StatementsFor(table).Add(PostgresMigrationSchema.CreateTable(table));
        }

        if (hasReplacement && statements.Count != 2)
            throw new NotSupportedException("PostgreSQL reviewable column replacement must be the only transition in the migration.");

        var previousKeys = root.TryGetProperty("ForeignKeys", out var keys)
            ? keys.Deserialize<PostgresMigrationForeignKey[]>() ?? throw new JsonException("Expected PostgreSQL foreign keys.")
            : [];
        if (previousKeys.Any(key => key is null))
            throw new JsonException("Expected a non-null PostgreSQL foreign key.");
        if (tableRename.Source is { } renamedTable && (statements.Count != 1 || foreignKey is not null
            || previousKeys.Any(key => (key.DependentSchema, key.DependentTable) == (renamedTable.Schema, renamedTable.Table)
                || (key.PrincipalSchema, key.PrincipalTable) == (renamedTable.Schema, renamedTable.Table))))
            throw new NotSupportedException("PostgreSQL table rename must be the only change and does not support managed foreign keys on the renamed table.");
        var remappedKeys = previousKeys.Select(key => key with
        {
            DependentColumn = columnRenames.TryGetValue((key.DependentSchema, key.DependentTable, key.DependentColumn), out var dependentColumn)
                ? dependentColumn : key.DependentColumn,
            PrincipalColumn = columnRenames.TryGetValue((key.PrincipalSchema, key.PrincipalTable, key.PrincipalColumn), out var principalColumn)
                ? principalColumn : key.PrincipalColumn,
        }).ToArray();
        var targetKeys = PostgresMigrationForeignKeys.Add(desired, remappedKeys, foreignKey, statements);
        if (renameCount != 0 && (renameCount != 1 || statements.Count != 1 || bucketStatements is not null))
            throw new NotSupportedException("PostgreSQL column rename must be the only change in an ordinary migration.");
        if (bucketStatements is not null && (statements.Count == 0 || bucketStatements.Count == 0))
            throw new NotSupportedException("Mixed PostgreSQL history requires changes in both public and bucket scope.");
        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                PostgresMigrationForeignKeys.Snapshot(desired, targetKeys));

        List<string> StatementsFor(MigrationTable table)
            => bucketStatements is not null && table.Schema == BucketTemplate ? bucketStatements : statements;

        static bool SameColumnShape(MigrationColumn? left, MigrationColumn? right) =>
            left is not null && right is not null
            && left.Type == right.Type && left.Nullable == right.Nullable && left.Key == right.Key;
    }

    private static (MigrationTable? Source, MigrationTable? Target) ResolveTableRename(
        Dictionary<(string Schema, string Table), MigrationTable> previous,
        Dictionary<(string Schema, string Table), MigrationTable> desired, bool ordinary)
    {
        (MigrationTable? Source, MigrationTable? Target) rename = default;
        foreach (var target in desired.Values)
        {
            if (target.RenameFrom is not { } oldName)
                continue;

            var current = previous.GetValueOrDefault((target.Schema, target.Table));
            if (current?.RenameFrom == oldName)
                continue;
            if (!ordinary)
                throw new NotSupportedException("PostgreSQL table rename requires an ordinary migration.");

            var oldKey = (target.Schema, oldName);
            if ((current is not null && previous.ContainsKey(oldKey)) || desired.ContainsKey(oldKey))
                throw new NotSupportedException($"PostgreSQL table rename '{oldName}' to '{target.Table}' conflicts with another mapping in schema '{target.Schema}'.");
            if (!previous.TryGetValue(oldKey, out var source))
                throw new NotSupportedException($"PostgreSQL table rename for '{target.Table}' refers to missing table '{oldName}' in schema '{target.Schema}'.");
            if (rename.Source is not null)
                throw new NotSupportedException(ReferenceEquals(rename.Source, source)
                    ? $"PostgreSQL table '{oldName}' in schema '{target.Schema}' is mapped to more than one new table."
                    : "PostgreSQL table rename must be the only change in an ordinary migration.");
            if (!source.Columns.SequenceEqual(target.Columns))
                throw new NotSupportedException($"PostgreSQL table rename from '{oldName}' to '{target.Table}' is incompatible with changes to column mappings.");
            rename = (source, target);
        }
        return rename;
    }

    internal static Dictionary<(string Schema, string Table), MigrationTable> Index(MigrationTable[]? tables, bool allowEmpty = false)
    {
        var result = new Dictionary<(string Schema, string Table), MigrationTable>();
        if (tables is null || !allowEmpty && tables.Length == 0)
            throw new NotSupportedException("PostgreSQL additive migration requires a nonempty table set.");

        foreach (var table in tables)
        {
            if (table is null || string.IsNullOrWhiteSpace(table.Schema) || string.IsNullOrWhiteSpace(table.Table)
                || table.Columns is not { Length: > 0 }
                || table.Columns.Any(column => column is null || string.IsNullOrWhiteSpace(column.Name)
                     || (column.Type is not ("text" or "smallint" or "integer" or "bigint" or "real" or "double precision" or "bytea" or "numeric" or "boolean" or "uuid" or "date" or "time without time zone" or "timestamp with time zone")
                         && !PostgresMigrationSchema.IsNumericTypmod(column.Type))
                     || column.Key && column.Nullable)
                || table.Columns.Select(column => column.Name).Distinct(StringComparer.Ordinal).Count() != table.Columns.Length
                || !result.TryAdd((table.Schema, table.Table), table))
                throw new NotSupportedException("PostgreSQL additive migration requires distinct ordinary tables and columns.");
        }

        return result;
    }
}
