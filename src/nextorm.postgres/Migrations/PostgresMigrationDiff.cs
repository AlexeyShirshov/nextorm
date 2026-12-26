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
    /// <param name="idempotent">Whether to emit repeat-safe guarded nullable column additions.</param>
    /// <param name="index">An explicitly requested ordinary non-unique single-column index; requires <paramref name="idempotent"/>.</param>
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    internal static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool requireEmptyTables = false,
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null, bool idempotent = false,
        PostgresMigrationIndex? index = null)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false, requireEmptyTables, foreignKey, mappingVariant, idempotent, index);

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
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null, bool idempotent = false,
        PostgresMigrationIndex? index = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        var desired = models.Select(model => PostgresMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        return GenerateProjected(previousSnapshot, desired, removalsOnly, requireEmptyTables, foreignKey,
            idempotent: idempotent, index: index);
    }

    private static (string Sql, string Snapshot)? GenerateProjected(
        string previousSnapshot, MigrationTable[] desired, bool removalsOnly, bool requireEmptyTables,
        PostgresMigrationForeignKey? foreignKey, List<string>? bucketStatements = null, bool idempotent = false,
        PostgresMigrationIndex? index = null)
    {
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        if (index is not null && !idempotent)
            throw new NotSupportedException("PostgreSQL index generation requires the explicit idempotent opt-in; ordinary generation does not emit index DDL.");
        if (idempotent && removalsOnly)
            throw new NotSupportedException("PostgreSQL idempotent migration generation does not support removal migrations; removals are unsupported in idempotent mode.");
        if (idempotent && foreignKey is not null)
            throw new NotSupportedException("PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; adding foreign key '" + foreignKey.Name + "' is unsupported in idempotent mode.");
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
                    throw new NotSupportedException(idempotent
                        ? $"PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; adding key column '{old.Table}.{added.Name}' is unsupported in idempotent mode."
                        : $"PostgreSQL additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = PostgresMigrationSchema.Qualify(old);
                if (!added.Nullable)
                {
                    if (idempotent)
                        throw new NotSupportedException($"PostgreSQL idempotent migration generation currently supports only nullable column additions to existing tables; column '{old.Table}.{added.Name}' is required and unsupported in idempotent mode. Write a manual migration that defines how existing rows receive a value.");
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"PostgreSQL cannot add required column {tableName}.{PostgresMigrationSchema.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type.");
                    statements.Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                StatementsFor(old).Add(idempotent
                    ? GuardedAddColumn(old, added)
                    : $"ALTER TABLE {tableName} ADD COLUMN {PostgresMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !ReferenceEquals(table, tableRename.Target)
            && !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"PostgreSQL removal migration cannot add table '{table.Table}'.");
            if (idempotent)
                throw new NotSupportedException($"PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; creating table '{table.Table}' is unsupported in idempotent mode. Generate the new-table migration without the idempotent opt-in or write it manually.");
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
        var previousIndexes = root.TryGetProperty("Indexes", out var indexesElement)
            ? indexesElement.Deserialize<PostgresMigrationIndex[]>() ?? throw new JsonException("Expected PostgreSQL indexes.")
            : [];
        var statementsBeforeKeys = statements.Count;
        var targetKeys = PostgresMigrationForeignKeys.Add(desired, remappedKeys, foreignKey, statements);
        if (idempotent && statements.Count != statementsBeforeKeys)
            throw new NotSupportedException("PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; adding a foreign key is unsupported in idempotent mode.");

        PostgresMigrationIndex[] targetIndexes;
        string? indexDown = null;
        if (removalsOnly)
        {
            PostgresMigrationIndexes.Previous(previous!, previousIndexes, "previous snapshot");
            targetIndexes = PostgresMigrationIndexes.FilterToTables(desired, previousIndexes);
        }
        else
        {
            targetIndexes = PostgresMigrationIndexes.Previous(desired, previousIndexes, "previous snapshot");
            if (index is not null)
            {
                PostgresMigrationIndexes.Resolve(desired, index);
                if (index.Name.Contains('$') || index.Schema.Contains('$') || index.Table.Contains('$') || index.Column.Contains('$'))
                    throw new NotSupportedException("PostgreSQL idempotent migration generation does not support dollar signs in mapped identifiers.");
                if (targetIndexes.Contains(index))
                {
                    // Already recorded in the snapshot: repeat generation of the same migration is no change.
                }
                else if (targetIndexes.Any(existing => existing.Schema == index.Schema && existing.Name == index.Name))
                    throw new NotSupportedException($"PostgreSQL index '{index.Name}' cannot replace an existing managed index with a different definition; write a manual migration for the rename or replacement.");
                else
                {
                    var table = desired.First(candidate => candidate.Schema == index.Schema && candidate.Table == index.Table);
                    // A mixed migration keeps its prior Up-only behavior: removing just the
                    // index would mark the whole version rolled back while leaving the column.
                    if (statements.Count == 0)
                        indexDown = GuardedDropIndex(table, index);
                    statements.Add(GuardedCreateIndex(table, index));
                    targetIndexes = [.. targetIndexes, index];
                }
            }
        }

        if (renameCount != 0 && (renameCount != 1 || statements.Count != 1 || bucketStatements is not null))
            throw new NotSupportedException("PostgreSQL column rename must be the only change in an ordinary migration.");
        if (bucketStatements is not null && (statements.Count == 0 || bucketStatements.Count == 0))
            throw new NotSupportedException("Mixed PostgreSQL history requires changes in both public and bucket scope.");
        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n"
                + (indexDown is null ? "" : "\n-- +goose Down\n" + indexDown + "\n"),
                PostgresMigrationForeignKeys.Snapshot(desired, targetKeys, targetIndexes));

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

    // Repeat-safe form of one nullable ADD COLUMN, wrapped in goose StatementBegin/StatementEnd
    // annotations so goose does not split the DO block at its inner semicolons. The DO block checks the full required definition
    // (canonical type incl. typmod, nullability, no default/identity/generated) in pg_catalog before
    // deciding between add, already-satisfied skip and explicit conflict; a name-only IF NOT EXISTS
    // would silently skip an incompatible column. Dollar signs are refused so no mapped identifier can
    // terminate the dollar-quoted body early.
    private static string GuardedAddColumn(MigrationTable table, MigrationColumn column)
    {
        if (table.Schema.Contains('$') || table.Table.Contains('$') || column.Name.Contains('$'))
            throw new NotSupportedException("PostgreSQL idempotent migration generation does not support dollar signs in mapped identifiers.");

        var schema = Literal(table.Schema);
        var tableName = Literal(table.Table);
        var columnName = Literal(column.Name);
        var typeName = Literal(column.Type);
        var qualified = PostgresMigrationSchema.Qualify(table);
        var definition = PostgresMigrationSchema.Define(column);
        var conflict = Literal(
            $"NextORM idempotent migration conflict: column {qualified}.{PostgresMigrationSchema.Quote(column.Name)} already exists with an incompatible definition (required: {definition}, nullable, without default). Resolve the schema drift manually; this migration made no changes to the column.",
            escapePercent: true);

        return "-- +goose StatementBegin\n"
            + "DO $nextorm_idempotent$\n"
            + "BEGIN\n"
            + "    IF NOT EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_attribute a\n"
            + "        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace\n"
            + $"        WHERE n.nspname = {schema} AND c.relname = {tableName} AND a.attname = {columnName} AND NOT a.attisdropped\n"
            + "    ) THEN\n"
            + $"        ALTER TABLE {qualified} ADD COLUMN {definition};\n"
            + "    ELSIF NOT EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_attribute a\n"
            + "        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace\n"
            + $"        WHERE n.nspname = {schema} AND c.relname = {tableName} AND a.attname = {columnName} AND NOT a.attisdropped\n"
            + $"          AND format_type(a.atttypid, a.atttypmod) = {typeName} AND a.attnotnull = false AND a.atthasdef = false\n"
            + "          AND a.attidentity = '' AND a.attgenerated = ''\n"
            + "    ) THEN\n"
            + $"        RAISE EXCEPTION {conflict};\n"
            + "    END IF;\n"
            + "END\n"
            + "$nextorm_idempotent$;\n"
            + "-- +goose StatementEnd";
    }

    // Repeat-safe form of one ordinary, non-unique, single-column CREATE INDEX, wrapped in goose
    // StatementBegin/StatementEnd annotations like GuardedAddColumn. The DO block checks the full
    // required definition in pg_catalog (target relation, single btree key column, non-unique,
    // non-primary, valid/ready, no predicate/expression, default ordering) before deciding between
    // create, already-satisfied skip and explicit conflict; a name-only IF NOT EXISTS would silently
    // skip an incompatible index occupying the target name. A differently named legacy index is not
    // inspected: it stays in place and is never counted as the target index.
    private static string GuardedCreateIndex(MigrationTable table, PostgresMigrationIndex index)
    {
        if (table.Schema.Contains('$') || table.Table.Contains('$') || index.Name.Contains('$')
            || index.Schema.Contains('$') || index.Table.Contains('$') || index.Column.Contains('$'))
            throw new NotSupportedException("PostgreSQL idempotent migration generation does not support dollar signs in mapped identifiers.");

        var schema = Literal(index.Schema);
        var indexName = Literal(index.Name);
        var tableName = Literal(index.Table);
        var columnName = Literal(index.Column);
        var qualified = PostgresMigrationSchema.Qualify(table);
        var quotedIndex = $"{PostgresMigrationSchema.Quote(index.Schema)}.{PostgresMigrationSchema.Quote(index.Name)}";
        var quotedColumn = PostgresMigrationSchema.Quote(index.Column);
        // PostgreSQL CREATE INDEX takes an unqualified index name (the index lands in the table's schema);
        // a schema-qualified name there is a syntax error, so only the ON table is schema-qualified.
        var definition = $"CREATE INDEX {PostgresMigrationSchema.Quote(index.Name)} ON {qualified} ({quotedColumn})";
        var conflict = Literal(
            $"NextORM idempotent migration conflict: index {quotedIndex} on {qualified} ({quotedColumn}) already exists with an incompatible definition (required: {definition}). Resolve the schema drift manually; this migration made no changes to the index.",
            escapePercent: true);

        return "-- +goose StatementBegin\n"
            + "DO $nextorm_idempotent$\n"
            + "BEGIN\n"
            + "    IF NOT EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_class i\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace\n"
            + $"        WHERE n.nspname = {schema} AND i.relname = {indexName}\n"
            + "    ) THEN\n"
            + $"        {definition};\n"
            + "    ELSIF NOT EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_class i\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace\n"
            + "        JOIN pg_catalog.pg_index ix ON ix.indexrelid = i.oid\n"
            + "        JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid\n"
            + "        JOIN pg_catalog.pg_namespace tn ON tn.oid = t.relnamespace\n"
            + "        JOIN pg_catalog.pg_am am ON am.oid = i.relam\n"
            + "        JOIN pg_catalog.pg_opclass oc ON oc.oid = ix.indclass[0]\n"
            + "        JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = ix.indkey[0]\n"
            + $"        WHERE n.nspname = {schema} AND i.relname = {indexName} AND i.relkind = 'i'\n"
            + $"          AND tn.nspname = {schema} AND t.relname = {tableName} AND a.attname = {columnName}\n"
            + "          AND am.amname = 'btree' AND ix.indisunique = false AND ix.indisprimary = false\n"
            + "          AND ix.indisvalid = true AND ix.indisready = true\n"
            + "          AND ix.indnatts = 1 AND ix.indnkeyatts = 1\n"
            + "          AND oc.opcdefault AND ix.indcollation[0] = a.attcollation\n"
            + "          AND ix.indpred IS NULL AND ix.indexprs IS NULL AND ix.indoption[0] = 0\n"
            + "    ) THEN\n"
            + $"        RAISE EXCEPTION {conflict};\n"
            + "    END IF;\n"
            + "END\n"
            + "$nextorm_idempotent$;\n"
            + "-- +goose StatementEnd";
    }

    // Repeat-safe Down of GuardedCreateIndex, wrapped in goose StatementBegin/StatementEnd
    // annotations like the Up block. The DO block drops only the target index when pg_catalog
    // proves the full required definition (the same checks as the Up guard); an absent target
    // is a successful no-op; any other object occupying the target name in the target schema
    // raises the conflict diagnostic and is left untouched. A differently named legacy index
    // is not inspected or dropped.
    private static string GuardedDropIndex(MigrationTable table, PostgresMigrationIndex index)
    {
        if (table.Schema.Contains('$') || table.Table.Contains('$') || index.Name.Contains('$')
            || index.Schema.Contains('$') || index.Table.Contains('$') || index.Column.Contains('$'))
            throw new NotSupportedException("PostgreSQL idempotent migration generation does not support dollar signs in mapped identifiers.");

        var schema = Literal(index.Schema);
        var indexName = Literal(index.Name);
        var tableName = Literal(index.Table);
        var columnName = Literal(index.Column);
        var qualified = PostgresMigrationSchema.Qualify(table);
        var quotedIndex = $"{PostgresMigrationSchema.Quote(index.Schema)}.{PostgresMigrationSchema.Quote(index.Name)}";
        var quotedColumn = PostgresMigrationSchema.Quote(index.Column);
        var definition = $"CREATE INDEX {PostgresMigrationSchema.Quote(index.Name)} ON {qualified} ({quotedColumn})";
        var drop = $"DROP INDEX {quotedIndex};";
        var conflict = Literal(
            $"NextORM idempotent migration conflict: Down for index {quotedIndex} on {qualified} ({quotedColumn}) already exists with an incompatible definition (required: {definition}). Resolve the schema drift manually; this Down made no changes to the index.",
            escapePercent: true);

        return "-- +goose StatementBegin\n"
            + "DO $nextorm_idempotent$\n"
            + "BEGIN\n"
            + "    IF NOT EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_class i\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace\n"
            + $"        WHERE n.nspname = {schema} AND i.relname = {indexName}\n"
            + "    ) THEN\n"
            + "    ELSIF EXISTS (\n"
            + "        SELECT 1 FROM pg_catalog.pg_class i\n"
            + "        JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace\n"
            + "        JOIN pg_catalog.pg_index ix ON ix.indexrelid = i.oid\n"
            + "        JOIN pg_catalog.pg_class t ON t.oid = ix.indrelid\n"
            + "        JOIN pg_catalog.pg_namespace tn ON tn.oid = t.relnamespace\n"
            + "        JOIN pg_catalog.pg_am am ON am.oid = i.relam\n"
            + "        JOIN pg_catalog.pg_opclass oc ON oc.oid = ix.indclass[0]\n"
            + "        JOIN pg_catalog.pg_attribute a ON a.attrelid = t.oid AND a.attnum = ix.indkey[0]\n"
            + $"        WHERE n.nspname = {schema} AND i.relname = {indexName} AND i.relkind = 'i'\n"
            + $"          AND tn.nspname = {schema} AND t.relname = {tableName} AND a.attname = {columnName}\n"
            + "          AND am.amname = 'btree' AND ix.indisunique = false AND ix.indisprimary = false\n"
            + "          AND ix.indisvalid = true AND ix.indisready = true\n"
            + "          AND ix.indnatts = 1 AND ix.indnkeyatts = 1\n"
            + "          AND oc.opcdefault AND ix.indcollation[0] = a.attcollation\n"
            + "          AND ix.indpred IS NULL AND ix.indexprs IS NULL AND ix.indoption[0] = 0\n"
            + "    ) THEN\n"
            + $"        {drop}\n"
            + "    ELSE\n"
            + $"        RAISE EXCEPTION {conflict};\n"
            + "    END IF;\n"
            + "END\n"
            + "$nextorm_idempotent$;\n"
            + "-- +goose StatementEnd";
    }

    private static string Literal(string value, bool escapePercent = false)
    {
        var escaped = value.Replace("'", "''", StringComparison.Ordinal);
        if (escapePercent)
            escaped = escaped.Replace("%", "%%", StringComparison.Ordinal);
        return $"'{escaped}'";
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
