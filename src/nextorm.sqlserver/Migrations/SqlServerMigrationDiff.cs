using System.Text.Json;
using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>Generates offline, additive goose migrations for ordinary SQL Server tables.</summary>
internal static class SqlServerMigrationDiff
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

    /// <summary>Compares explicitly selected models with the last matching SQL Server snapshot.</summary>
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

    /// <summary>Generates only table and ordinary column removals for a managed SQL Server schema.</summary>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="previousSnapshot">The last snapshot for the same managed set, at most 1,048,576 UTF-16 code units.</param>
    /// <param name="models">All remaining managed models. Omission means removal; verify dependencies before applying.</param>
    /// <returns>Up SQL with a data-loss warning per removal and the complete target snapshot, or null for no change.</returns>
    internal static (string Sql, string Snapshot)? GenerateRemovals(
        DataContextBuilder options, string previousSnapshot, params Type[] models)
        => GenerateCore(options, previousSnapshot, models, removalsOnly: true);

    internal const string BucketTemplate = "bucket_${BUCKET}";

    internal static (string GlobalSql, string BucketSql, string Snapshot) GenerateMixed(
        DataContextBuilder options, string previousSnapshot, Type globalModel, Type bucketModel,
        MappingVariant bucketVariant, string bucketSchema)
    {
        var global = SqlServerMigrationSchema.Project(globalModel, options);
        var bucket = SqlServerMigrationSchema.Project(bucketModel, options, bucketVariant);
        if (global.Schema != "dbo" || bucket.Schema != bucketSchema)
            throw new NotSupportedException("Mixed SQL Server history requires a dbo model and a matching bucket-local model.");
        if (SqlServerMigrationSchema.CreateTable(bucket).Contains('$'))
            throw new NotSupportedException("Mixed SQL Server history does not support dollar signs in bucket identifiers.");
        var bucketStatements = new List<string>();
        var result = GenerateProjected(previousSnapshot, [bucket with { Schema = BucketTemplate }, global],
            removalsOnly: false, requireEmptyTables: false, foreignKey: null, bucketStatements)!.Value;
        return (result.Sql, "-- +goose Up\n-- +goose envsub on\n" + string.Join("\n", bucketStatements)
            + "\n-- +goose envsub off\n", result.Snapshot);
    }

    internal static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly, bool requireEmptyTables = false,
        SqlServerMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        ArgumentNullException.ThrowIfNull(models);
        var desired = models.Select(model => SqlServerMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        return GenerateProjected(previousSnapshot, desired, removalsOnly, requireEmptyTables, foreignKey);
    }

    private static (string Sql, string Snapshot)? GenerateProjected(
        string previousSnapshot, MigrationTable[] desired, bool removalsOnly, bool requireEmptyTables,
        SqlServerMigrationForeignKey? foreignKey, List<string>? bucketStatements = null)
    {
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("SQL Server snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a SQL Server schema snapshot object.");
        if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
            || provider.GetString() != "sqlserver" || !root.TryGetProperty("Tables", out var tables))
            throw new JsonException("Expected a SQL Server migration snapshot.");
        var previous = tables.Deserialize<MigrationTable[]>();
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        var snapshotTables = desired;
        var changes = MigrationRenames.Resolve(oldByName.Values.Select(Shape).ToArray(), desired.Select(Shape).ToArray(),
            !removalsOnly && bucketStatements is null, StringComparer.Ordinal, "SQL Server");
        if (changes.Count != 0 || oldByName.Values.Any(HasColumnHint) || desired.Any(HasColumnHint))
        {
            var prior = oldByName.Values.Select(t => t with
            {
                Table = MigrationRenames.Apply(changes, t.Schema, t.Table, "").Table,
                Columns = t.Columns.Select(c => c with
                {
                    Name = MigrationRenames.Apply(changes, t.Schema, t.Table, c.Name).Column,
                    RenameFrom = null,
                }).ToArray(),
            }).ToArray();
            oldByName = Index(prior, allowEmpty: removalsOnly);
            desired = desired.Select(t => HasColumnHint(t)
                ? t with { Columns = t.Columns.Select(c => c with { RenameFrom = null }).ToArray() }
                : t).ToArray();
            newByName = Index(desired, allowEmpty: removalsOnly);
        }

        if (bucketStatements is not null && !oldByName.ContainsKey((BucketTemplate, desired[0].Table)))
            throw new NotSupportedException("Mixed SQL Server history requires an existing bucket template in the previous snapshot.");
        var statements = new List<string>();
        foreach (var change in changes.OrderBy(change => change.OldColumn is not null))
        {
            var column = change.OldColumn;
            var qualified = column is null ? SqlServerMigrationSchema.Qualify(new MigrationTable(change.Source.Schema, change.Source.Name, [])) : SqlServerMigrationSchema.Qualify(new MigrationTable(change.Target.Schema, change.Target.Name, [])) + "." + SqlServerMigrationSchema.Quote(column.Name);
            var destination = column is null ? change.Target.Name : change.NewColumn!.Name;
            _ = SqlServerMigrationSchema.Quote(destination);
            statements.Add($"EXEC sys.sp_rename {Literal(qualified)}, {Literal(destination)}, '{(column is null ? "OBJECT" : "COLUMN")}';");
        }

        static string Literal(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";


        var hasReplacement = false;
        foreach (var old in oldByName.Values)
        {
            if (!newByName.TryGetValue((old.Schema, old.Table), out var target))
            {
                if (removalsOnly)
                {
                    var table = SqlServerMigrationSchema.Qualify(old);
                    statements.Add($"-- WARNING: data loss: dropping table {table}.\nDROP TABLE {table};");
                    continue;
                }
                throw new NotSupportedException($"SQL Server additive migration cannot remove or rename '{old.Table}'.");
            }
            if (!string.Equals(old.Table, target.Table, StringComparison.Ordinal))
                throw new NotSupportedException($"SQL Server migration cannot rename '{old.Table}'.");

            var newColumns = target.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var column in old.Columns)
            {
                if (!newColumns.TryGetValue(column.Name, out var next) && removalsOnly && !column.Key)
                {
                    var table = SqlServerMigrationSchema.Qualify(old);
                    var name = SqlServerMigrationSchema.Quote(column.Name);
                    statements.Add($"-- WARNING: data loss: dropping column {table}.{name}.\nALTER TABLE {table} DROP COLUMN {name};");
                }
                else if (!removalsOnly && next is not null && !column.Key
                    && column.Type == "nvarchar(max)" && next.Type == "int"
                    && (column with { Type = next.Type }) == next)
                {
                    var table = SqlServerMigrationSchema.Qualify(old);
                    var name = SqlServerMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"SQL Server cannot change {table}.{name} from {column.Type} to {next.Type}. Write a manual migration that explicitly defines the conversion of existing values, including how to handle non-convertible and out-of-range values.");
                }
                else if (!removalsOnly && next is not null && !column.Key
                    && column.Type == "nvarchar(max)" && column.Nullable && !next.Nullable
                    && (column with { Nullable = false }) == next)
                {
                    var table = SqlServerMigrationSchema.Qualify(old);
                    var name = SqlServerMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException($"SQL Server cannot change {table}.{name} from nvarchar(max) NULL to nvarchar(max) NOT NULL. Write a manual migration that defines how to handle existing NULL values and brings the data into compliance before setting NOT NULL.");
                }
                else if (column != next)
                    throw new NotSupportedException($"SQL Server additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"SQL Server additive migration cannot change the key of '{old.Table}'.");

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
                        throw new NotSupportedException($"SqlServer removal migration cannot add column '{old.Table}.{replacement[0].Name}'.");
                    hasReplacement = true;
                }
                additions = replacement;
            }
            foreach (var added in additions)
            {
                if (added.Key)
                    throw new NotSupportedException($"SQL Server additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = SqlServerMigrationSchema.Qualify(old);
                if (!added.Nullable)
                {
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"Cannot add required column {tableName}.{SqlServerMigrationSchema.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type.");
                    StatementsFor(old).Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                StatementsFor(old).Add($"ALTER TABLE {tableName} ADD {SqlServerMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"SQL Server removal migration cannot add table '{table.Table}'.");
            StatementsFor(table).Add(SqlServerMigrationSchema.CreateTable(table));
        }

        if (hasReplacement && statements.Count != 2)
            throw new NotSupportedException("SqlServer reviewable column replacement must be the only transition in the migration.");

        var previousKeys = root.TryGetProperty("ForeignKeys", out var keys)
            ? keys.Deserialize<SqlServerMigrationForeignKey[]>() ?? throw new JsonException("Expected SQL Server foreign keys.")
            : [];
        if (changes.Count != 0)
        {
            previousKeys = previousKeys.Select(key =>
            {
                var dependent = MigrationRenames.Apply(changes, key.DependentSchema, key.DependentTable, key.DependentColumn);
                var principal = MigrationRenames.Apply(changes, key.PrincipalSchema, key.PrincipalTable, key.PrincipalColumn);
                return key with
                {
                    DependentTable = dependent.Table, DependentColumn = dependent.Column,
                    PrincipalTable = principal.Table, PrincipalColumn = principal.Column,
                };
            }).ToArray();
        }
        var targetKeys = SqlServerMigrationForeignKeys.Add(desired, previousKeys, foreignKey, statements);
        if (bucketStatements is not null && (statements.Count == 0 || bucketStatements.Count == 0))
            throw new NotSupportedException("Mixed SQL Server history requires changes in both dbo and bucket scope.");
        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                SqlServerMigrationForeignKeys.Snapshot(snapshotTables, targetKeys));

        List<string> StatementsFor(MigrationTable table)
            => bucketStatements is not null && table.Schema == BucketTemplate ? bucketStatements : statements;
    }

    private static bool HasColumnHint(MigrationTable table) => table.Columns.Any(column => column.RenameFrom is not null);

    private static MigrationRenames.Table Shape(MigrationTable table) => new(table.Schema, table.Table,
        table.Columns.Select(c => new MigrationRenames.Column(c.Name, c.Type, c.Nullable, c.Key, c.RenameFrom)).ToArray(),
        table.RenameFrom);

    internal static Dictionary<(string Schema, string Table), MigrationTable> Index(MigrationTable[]? tables, bool allowEmpty = false)
    {
        var result = new Dictionary<(string Schema, string Table), MigrationTable>();
        if (tables is null || !allowEmpty && tables.Length == 0)
            throw new NotSupportedException("SQL Server additive migration requires a nonempty table set.");

        foreach (var table in tables)
        {
            if (table is null || string.IsNullOrWhiteSpace(table.Schema) || string.IsNullOrWhiteSpace(table.Table)
                || table.Columns is not { Length: > 0 }
                || table.Columns.Any(column => column is null || string.IsNullOrWhiteSpace(column.Name)
                    || (column.Type is not ("varbinary(max)" or "bit" or "tinyint" or "smallint" or "int" or "bigint" or "real" or "float" or "nvarchar(max)" or "uniqueidentifier" or "date" or "time(7)" or "datetime2(7)" or "datetimeoffset(7)")
                        && !SqlServerMigrationSchema.IsDecimalStorageType(column.Type))
                    || column.Key && column.Nullable)
                || table.Columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != table.Columns.Length
                || !result.TryAdd((table.Schema, table.Table), table))
                throw new NotSupportedException("SQL Server additive migration requires distinct ordinary tables and columns.");
        }

        return result;
    }
}
