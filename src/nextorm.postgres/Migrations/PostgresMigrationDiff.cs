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
    /// <returns>Up SQL and the complete target snapshot, or no value when the schema is unchanged.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the supported additive scope.</exception>
    /// <exception cref="JsonException">The previous snapshot is not valid JSON for this schema.</exception>
    /// <exception cref="ArgumentException">The previous snapshot exceeds the size limit.</exception>
    internal static (string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool requireEmptyTables = false,
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null, bool idempotent = false)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: false, requireEmptyTables, foreignKey, mappingVariant, idempotent);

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
        PostgresMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null, bool idempotent = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        var desired = models.Select(model => PostgresMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        return GenerateProjected(previousSnapshot, desired, removalsOnly, requireEmptyTables, foreignKey, idempotent: idempotent);
    }

    private static (string Sql, string Snapshot)? GenerateProjected(
        string previousSnapshot, MigrationTable[] desired, bool removalsOnly, bool requireEmptyTables,
        PostgresMigrationForeignKey? foreignKey, List<string>? bucketStatements = null, bool idempotent = false)
    {
        ArgumentNullException.ThrowIfNull(previousSnapshot);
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

        var hasReplacement = false;
        foreach (var old in oldByName.Values)
        {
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

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.Ordinal);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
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
                else if (column != next)
                    throw new NotSupportedException($"PostgreSQL additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"PostgreSQL additive migration cannot change the key of '{old.Table}'.");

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

        foreach (var table in desired.Where(table => !oldByName.ContainsKey((table.Schema, table.Table))))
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
        var statementsBeforeKeys = statements.Count;
        var targetKeys = PostgresMigrationForeignKeys.Add(desired, previousKeys, foreignKey, statements);
        if (idempotent && statements.Count != statementsBeforeKeys)
            throw new NotSupportedException("PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; adding a foreign key is unsupported in idempotent mode.");
        if (bucketStatements is not null && (statements.Count == 0 || bucketStatements.Count == 0))
            throw new NotSupportedException("Mixed PostgreSQL history requires changes in both public and bucket scope.");
        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                PostgresMigrationForeignKeys.Snapshot(desired, targetKeys));

        List<string> StatementsFor(MigrationTable table)
            => bucketStatements is not null && table.Schema == BucketTemplate ? bucketStatements : statements;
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
