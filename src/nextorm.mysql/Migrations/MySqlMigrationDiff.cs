using System.Text.Json;
using NextORM.Core;

namespace NextORM.MySql;

/// <summary>Generates offline, additive goose migrations for ordinary MySQL tables.</summary>
internal static class MySqlMigrationDiff
{
    // Bound parser work for local migration artifacts without allocating a UTF-8 copy to check size.
    internal const int MaxSnapshotLength = 1024 * 1024;

    internal const string BucketTemplate = "bucket_${BUCKET}";

    internal static (string GlobalSql, string BucketSql, string Snapshot) GenerateMixed(
        DataContextBuilder options, string previousSnapshot, Type globalModel, Type bucketModel,
        MappingVariant bucketVariant, string bucketSchema, bool mariaDb)
    {
        var dialect = mariaDb ? "MariaDB" : "MySQL";
        var global = MySqlMigrationSchema.Project(globalModel, options);
        var bucket = MySqlMigrationSchema.Project(bucketModel, options, bucketVariant);
        if (global.Schema.Length != 0 || bucket.Schema != bucketSchema)
            throw new NotSupportedException($"Mixed {dialect} history requires a model in the connection database and a matching bucket-local model.");
        if (MySqlMigrationSchema.CreateTable(bucket).Contains('$'))
            throw new NotSupportedException($"Mixed {dialect} history does not support dollar signs in bucket identifiers.");
        var bucketStatements = new List<string>();
        var result = GenerateProjected(previousSnapshot, [bucket with { Schema = BucketTemplate }, global],
            removalsOnly: false, mariaDb, requireEmptyTables: false, foreignKey: null, bucketStatements)!.Value;
        return (result.Sql, "-- +goose Up\n-- +goose envsub on\n" + string.Join("\n", bucketStatements)
            + "\n-- +goose envsub off\n", result.Snapshot);
    }

    internal static (string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string previousSnapshot, Type[] models, bool removalsOnly, bool mariaDb, bool requireEmptyTables = false,
        MySqlMigrationForeignKey? foreignKey = null, MappingVariant? mappingVariant = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        var desired = models.Select(model => MySqlMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        return GenerateProjected(previousSnapshot, desired, removalsOnly, mariaDb, requireEmptyTables, foreignKey);
    }

    private static (string Sql, string Snapshot)? GenerateProjected(
        string previousSnapshot, MigrationTable[] desired, bool removalsOnly, bool mariaDb, bool requireEmptyTables,
        MySqlMigrationForeignKey? foreignKey, List<string>? bucketStatements = null)
    {
        ArgumentNullException.ThrowIfNull(previousSnapshot);
        if (previousSnapshot.Length > MaxSnapshotLength)
            throw new ArgumentException("MySQL snapshot exceeds 1,048,576 UTF-16 code units.", nameof(previousSnapshot));

        using var json = JsonDocument.Parse(previousSnapshot);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new JsonException("Expected a MySQL schema snapshot object.");
        if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
            || provider.GetString() != (mariaDb ? "mariadb" : "mysql") || !root.TryGetProperty("Tables", out var tables))
            throw new JsonException(mariaDb ? "Expected a MariaDB migration snapshot." : "Expected a MySQL migration snapshot.");
        var previous = tables.Deserialize<MigrationTable[]>();
        var oldByName = Index(previous, allowEmpty: removalsOnly);
        var newByName = Index(desired, allowEmpty: removalsOnly);
        var snapshotTables = desired;
        var changes = MigrationRenames.Resolve(oldByName.Values.Select(Shape).ToArray(), desired.Select(Shape).ToArray(),
            !removalsOnly && bucketStatements is null, StringComparer.Ordinal, "MySQL/MariaDB");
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
            throw new NotSupportedException($"Mixed {(mariaDb ? "MariaDB" : "MySQL")} history requires an existing bucket template in the previous snapshot.");
        var statements = new List<string>();
        foreach (var change in changes.OrderBy(change => change.OldColumn is not null))
        {
            statements.Add(change.OldColumn is null
                ? $"RENAME TABLE {MySqlMigrationSchema.Qualify(new MigrationTable(change.Source.Schema, change.Source.Name, []))} TO {MySqlMigrationSchema.Qualify(new MigrationTable(change.Target.Schema, change.Target.Name, []))};"
                : $"ALTER TABLE {MySqlMigrationSchema.Qualify(new MigrationTable(change.Target.Schema, change.Target.Name, []))} RENAME COLUMN {MySqlMigrationSchema.Quote(change.OldColumn.Name)} TO {MySqlMigrationSchema.Quote(change.NewColumn!.Name)};");
        }


        var hasReplacement = false;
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
                else if (!removalsOnly && !column.Key && column.Type == "text" &&
                    next is { Type: "int" } && (column with { Type = next.Type }) == next)
                {
                    var table = MySqlMigrationSchema.Qualify(old);
                    var name = MySqlMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException(
                        $"{(mariaDb ? "MariaDB" : "MySQL")} migration cannot change {table}.{name} from TEXT to INT without a conversion rule. " +
                        "Write a manual migration that defines how to convert existing data, including how to handle " +
                        "unconvertible values and values outside the INT range.");
                }
                else if (!removalsOnly && !requireEmptyTables && column is { Type: "text", Key: false, Nullable: true } &&
                    next == (column with { Nullable = false }))
                {
                    var table = MySqlMigrationSchema.Qualify(old);
                    var name = MySqlMigrationSchema.Quote(column.Name);
                    throw new NotSupportedException(
                        $"{(mariaDb ? "MariaDB" : "MySQL")} cannot safely change {table}.{name} from TEXT NULL to TEXT NOT NULL. " +
                        "Write a manual migration that defines how to handle existing NULL values and brings the data into compliance before setting NOT NULL.");
                }
                else if (column != next)
                    throw new NotSupportedException($"MySQL additive migration cannot change or remove '{old.Table}.{column.Name}'.");
            }

            if (!old.Columns.Where(column => column.Key).SequenceEqual(target.Columns.Where(column => column.Key)))
                throw new NotSupportedException($"MySQL additive migration cannot change the key of '{old.Table}'.");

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
                        throw new NotSupportedException($"MySql removal migration cannot add column '{old.Table}.{replacement[0].Name}'.");
                    hasReplacement = true;
                }
                additions = replacement;
            }
            foreach (var added in additions)
            {
                if (added.Key)
                    throw new NotSupportedException($"MySQL additive migration requires a non-key column: '{old.Table}.{added.Name}'.");
                var tableName = MySqlMigrationSchema.Qualify(old);
                if (!added.Nullable)
                {
                    if (!requireEmptyTables)
                        throw new NotSupportedException($"Cannot add required column {tableName}.{MySqlMigrationSchema.Quote(added.Name)} without a value for existing rows. Write a manual migration: add it as nullable, backfill existing rows, then enforce the required type.");
                    StatementsFor(old).Add($"-- WARNING: {tableName} must be empty and writes must stay paused until this migration completes. Otherwise the database can reject the addition or implicitly fill existing rows.");
                }
                StatementsFor(old).Add($"ALTER TABLE {tableName} ADD COLUMN {MySqlMigrationSchema.Define(added)};");
            }
        }

        foreach (var table in desired.Where(table => !oldByName.ContainsKey((table.Schema, table.Table))))
        {
            if (removalsOnly)
                throw new NotSupportedException($"MySQL removal migration cannot add table '{table.Table}'.");
            StatementsFor(table).Add(MySqlMigrationSchema.CreateTable(table, foreignKey is not null));
        }

        if (hasReplacement && statements.Count != 2)
            throw new NotSupportedException("MySql reviewable column replacement must be the only transition in the migration.");

        var previousKeys = root.TryGetProperty("ForeignKeys", out var keys)
            ? keys.Deserialize<MySqlMigrationForeignKey[]>() ?? throw new JsonException(mariaDb ? "Expected MariaDB foreign keys." : "Expected MySQL foreign keys.")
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
        var targetKeys = MySqlMigrationForeignKeys.Add(desired, previousKeys, foreignKey, statements, mariaDb);
        if (bucketStatements is not null && (statements.Count == 0 || bucketStatements.Count == 0))
            throw new NotSupportedException($"Mixed {(mariaDb ? "MariaDB" : "MySQL")} history requires changes in both connection-database and bucket scope.");
        return statements.Count == 0 ? null
            : ("-- +goose Up\n" + string.Join("\n", statements) + "\n",
                MySqlMigrationForeignKeys.Snapshot(snapshotTables, targetKeys, mariaDb));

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
