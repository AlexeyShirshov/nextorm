using System.Globalization;
using System.Text;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Sqlite;

/// <summary>Generates the next offline migration for one explicitly selected SQLite migration set.</summary>
public static class SqliteMigrationHistory
{
    /// <summary>Reads the set's history and returns the next migration without writing any files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this SQLite set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="removeObjects">Opt in to removals, including a reviewable drop/add of one compatible nullable column. Otherwise removals are refused.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    public static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, false, models, null);

    /// <summary>Generates the next migration for one explicitly selected mapping variant.</summary>
    /// <remarks>Use a separate history for each bucket. The caller selects where to apply the SQL;
    /// this method does not route or connect to shards.</remarks>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of goose SQL files for the set.</param>
    /// <param name="snapshotDirectory">The directory of corresponding snapshots.</param>
    /// <param name="removeObjects">Whether to opt in to removal migrations.</param>
    /// <param name="models">The full target set for this history.</param>
    /// <returns>The next version, SQL and snapshot, or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, bool removeObjects, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, false, models, null, mappingVariant);

    /// <summary>Generates one shared goose Initial for a table-suffix bucket model, or returns null for an unchanged shared snapshot.</summary>
    /// <remarks>SQLite has no per-bucket schemas in one database file; bucket placement is a table-name
    /// suffix in <c>main</c>. Before invoking goose, validate BUCKET as a canonical nonnegative 32-bit integer.
    /// Goose substitutes text, not SQL parameters.</remarks>
    /// <param name="options">The application's table-suffix mapping options.</param>
    /// <param name="bucketId">The bucket whose mapping to project; this ID is not persisted.</param>
    /// <param name="migrationDirectory">The shared directory of goose SQL files.</param>
    /// <param name="snapshotDirectory">The shared directory of matching snapshots.</param>
    /// <param name="model">The single bucket-local model.</param>
    /// <returns>The shared Initial or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateBucketInitial(
        DataContextBuilder options, int bucketId, string migrationDirectory, string snapshotDirectory, Type model)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bucketId);
        ArgumentNullException.ThrowIfNull(model);
        RequireTableSuffixPlacement(options);
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, false, false, [model], null,
            mappingVariant: new MappingVariant(key), bucketInitial: true);
    }

    /// <summary>Generates one additive release with both main-schema and bucket-local changes, without writing files.</summary>
    /// <remarks>Use separate goose directories and journals for main and bucket SQL.
    /// Validate BUCKET as a canonical nonnegative 32-bit integer before applying the bucket SQL.</remarks>
    /// <param name="options">The effective mapping options.</param>
    /// <param name="bucketId">The bucket mapping to project without persisting its concrete ID.</param>
    /// <param name="previousVersion">The version corresponding to the supplied snapshot.</param>
    /// <param name="previousSnapshotPath">The shared bucket Initial or subsequent mixed snapshot.</param>
    /// <param name="globalModel">The model in main.</param>
    /// <param name="bucketModel">The bucket-local model.</param>
    /// <returns>The next version, two goose Up scripts and one shared target snapshot.</returns>
    public static (long Version, string GlobalSql, string BucketSql, string Snapshot) GenerateMixedBucketUpgrade(
        DataContextBuilder options, int bucketId, long previousVersion, string previousSnapshotPath,
        Type globalModel, Type bucketModel)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(bucketId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(previousVersion);
        ArgumentNullException.ThrowIfNull(globalModel);
        ArgumentNullException.ThrowIfNull(bucketModel);
        RequireTableSuffixPlacement(options);
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        var (globalSql, bucketSql, snapshot) = SqliteAdditiveMigration.GenerateMixed(options,
            ReadSnapshot(previousSnapshotPath), globalModel, bucketModel, new MappingVariant(key));
        var packed = Pack(checked(previousVersion + 1), globalSql, snapshot);
        return (packed.Version, packed.Sql, bucketSql, packed.Snapshot);
    }

    private static void RequireTableSuffixPlacement(DataContextBuilder options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.ShardTopology is { PlacementMode: BucketPlacementMode.SchemaPerBucket })
            throw new NotSupportedException("SQLite does not support schema-per-bucket placement for bucket migrations; configure BucketPlacementMode.TableSuffix (tables in main with a bucket suffix).");
    }

    /// <summary>Generates additive migrations when affected tables will remain empty through application.</summary>
    /// <remarks>Pause writes and verify emptiness before applying; required additions have no backfill.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateForEmptyTables(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, false, true, models, null);

    /// <summary>Opts in to one named single-column foreign key when generating SQLite Initial.</summary>
    /// <remarks>An existing managed key is retained. Adding a key after Initial requires a manual migration.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        SqliteMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, false, false, models, foreignKey);
    }

    private static (long Version, string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects,
        bool requireEmptyTables, Type[] models, SqliteMigrationForeignKey? foreignKey,
        MappingVariant? mappingVariant = null, bool bucketInitial = false)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        var scripts = new Dictionary<long, string>();
        foreach (var file in Directory.EnumerateFiles(migrationDirectory, "*.sql"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var separator = stem.IndexOf('_');
            if (separator <= 0 || separator == stem.Length - 1
                || !long.TryParse(stem.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                || version <= 0 || !scripts.TryAdd(version, stem))
                throw new InvalidDataException($"Invalid or duplicate goose migration version: '{stem}'.");
        }

        var pairing = scripts.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var snapshots = new Dictionary<long, string>();
        foreach (var file in Directory.EnumerateFiles(snapshotDirectory, "*.json"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            if (stem.EndsWith(".snapshot", StringComparison.Ordinal))
                stem = stem[..^".snapshot".Length];
            if (!pairing.TryGetValue(stem, out var version) || !snapshots.TryAdd(version, file))
                throw new InvalidDataException($"Snapshot has no unique matching SQL migration: '{Path.GetFileName(file)}'.");
        }

        if (bucketInitial)
        {
            var concrete = SqliteInitialMigration.Project(models[0], options, mappingVariant);
            var baseTable = SqliteInitialMigration.Project(models[0], options, MappingVariant.Default);
            var key = mappingVariant!.Value.Key!;
            if (!string.Equals(concrete.Table, baseTable.Table + "_" + key, StringComparison.Ordinal))
                throw new NotSupportedException("Shared SQLite Initial requires a matching table-suffix bucket-local mapping.");
            var template = concrete with { Table = baseTable.Table + "_${BUCKET}" };
            var snapshotText = SqliteMigrationForeignKey.Snapshot([template], null);
            if (scripts.Count != 0)
            {
                if (scripts.Count == 1 && snapshots.TryGetValue(1, out var file)
                    && string.Equals(ReadSnapshot(file), snapshotText, StringComparison.Ordinal))
                    return null;
                throw new NotSupportedException("Shared SQLite history supports only an unchanged Initial snapshot.");
            }

            // No mapped identifier may introduce an additional goose substitution.
            if (SqliteInitialMigration.CreateTable(concrete).Contains('$'))
                throw new NotSupportedException("Shared SQLite Initial does not support dollar signs in mapped identifiers.");
            var sql = "-- +goose Up\n-- +goose envsub on\n" + SqliteInitialMigration.CreateTable(template)
                + "\n-- +goose envsub off\n";
            return Pack(1, sql, snapshotText);
        }

        if (scripts.Count == 0)
        {
            if (removeObjects)
                throw new InvalidOperationException("A removal migration requires existing managed history.");
            var tables = models.Select(model => SqliteInitialMigration.Project(model, options, mappingVariant))
                .OrderBy(table => table.Table, StringComparer.Ordinal).ToArray();
            SqliteAdditiveMigration.Index(tables);
            foreignKey?.Validate(tables);
            var sql = "-- +goose Up\n" + string.Join("\n", tables.Select(table => SqliteInitialMigration.CreateTable(table, foreignKey))) + "\n";
            return Pack(1, sql, SqliteMigrationForeignKey.Snapshot(tables, foreignKey));
        }

        if (snapshots.Count == 0)
            throw new InvalidDataException("Existing SQL history has no managed snapshot.");

        var snapshot = ReadSnapshot(snapshots[snapshots.Keys.Max()]);
        var migration = removeObjects
            ? SqliteAdditiveMigration.GenerateCore(options, snapshot, models, removalsOnly: true, requireEmptyTables, foreignKey, mappingVariant)
            : SqliteAdditiveMigration.GenerateCore(options, snapshot, models, removalsOnly: false, requireEmptyTables, foreignKey, mappingVariant);
        return migration is { } artifacts ? Pack(checked(scripts.Keys.Max() + 1), artifacts.Sql, artifacts.Snapshot) : null;
    }

    private static (long Version, string Sql, string Snapshot) Pack(long version, string sql, string snapshot)
    {
        if (snapshot.Length > SqliteAdditiveMigration.MaxSnapshotLength)
            throw new InvalidOperationException("SQLite target snapshot exceeds 1,048,576 UTF-16 code units.");
        return (version, sql, snapshot);
    }

    private static string ReadSnapshot(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        var buffer = new char[SqliteAdditiveMigration.MaxSnapshotLength + 1];
        var count = reader.ReadBlock(buffer);
        if (count > SqliteAdditiveMigration.MaxSnapshotLength)
            throw new InvalidDataException("SQLite snapshot exceeds 1,048,576 UTF-16 code units.");
        return new string(buffer, 0, count);
    }
}
