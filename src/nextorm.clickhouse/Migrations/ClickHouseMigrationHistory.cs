using System.Globalization;
using System.Text;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.ClickHouse;

/// <summary>Generates the next offline migration for one explicitly selected ClickHouse migration set.</summary>
public static class ClickHouseMigrationHistory
{
    /// <summary>Reads the set's history and returns the next migration without writing any files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this ClickHouse set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="removeObjects">Opt in to removals, including a reviewable drop/add of one compatible nullable column. Otherwise removals are refused.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    public static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, requireEmptyTables: false, models);

    /// <summary>Generates the next migration for one explicitly selected mapping variant.</summary>
    /// <remarks>Use a separate history for the bucket database. The caller provisions the database
    /// and selects where to apply the SQL; this method does not route or connect to shards.</remarks>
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
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects,
            requireEmptyTables: false, models, mappingVariant: mappingVariant);

    /// <summary>Generates one shared goose Initial for a schema-per-bucket model, or returns null for an unchanged shared snapshot.</summary>
    /// <remarks>Before invoking goose, validate BUCKET as a canonical nonnegative 32-bit integer.
    /// Goose substitutes text, not SQL parameters. Provision the bucket database separately.</remarks>
    /// <param name="options">The application's schema-per-bucket mapping options.</param>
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
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, false,
            requireEmptyTables: false, [model], mappingVariant: new MappingVariant(key), bucketSchema: "bucket_" + key);
    }

    /// <summary>Generates one additive release with both connection-database and bucket-local changes, without writing files.</summary>
    /// <remarks>Use separate goose directories and journals for connection-database and bucket SQL.
    /// Validate BUCKET as a canonical nonnegative 32-bit integer before applying the bucket SQL.</remarks>
    /// <param name="options">The effective mapping options.</param>
    /// <param name="bucketId">The bucket mapping to project without persisting its concrete ID.</param>
    /// <param name="previousVersion">The version corresponding to the supplied snapshot.</param>
    /// <param name="previousSnapshotPath">The shared bucket Initial or subsequent mixed snapshot.</param>
    /// <param name="globalModel">The model in the connection database.</param>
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
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        var (globalSql, bucketSql, snapshot) = ClickHouseMigrationDiff.GenerateMixed(options,
            ReadSnapshot(previousSnapshotPath), globalModel, bucketModel, new MappingVariant(key), "bucket_" + key);
        var packed = Pack(checked(previousVersion + 1), globalSql, snapshot);
        return (packed.Version, packed.Sql, bucketSql, packed.Snapshot);
    }

    /// <summary>Generates additive migrations when affected tables will remain empty through application.</summary>
    /// <remarks>Required column additions have no backfill. Quiesce writes and verify emptiness before applying.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateForEmptyTables(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects: false, requireEmptyTables: true, models);

    /// <summary>Reports that ClickHouse cannot represent an explicitly requested physical foreign key.</summary>
    /// <remarks>This method does not read or write migration history or connect to a database.</remarks>
    /// <exception cref="NotSupportedException">A physical foreign key was requested.</exception>
    public static (long Version, string Sql, string Snapshot)? GenerateWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        ClickHouseMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        throw new NotSupportedException(
            $"ClickHouse foreign key '{foreignKey.Name}' from '{foreignKey.DependentTable}.{foreignKey.DependentColumn}' to '{foreignKey.PrincipalTable}.{foreignKey.PrincipalColumn}': a physical referential integrity constraint is not supported.");
    }

    private static (long Version, string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects,
        bool requireEmptyTables, Type[] models, MappingVariant? mappingVariant = null, string? bucketSchema = null)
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

        if (bucketSchema is not null)
        {
            var table = ClickHouseMigrationSchema.Project(models[0], options, mappingVariant);
            if (!string.Equals(table.Schema, bucketSchema, StringComparison.Ordinal))
                throw new NotSupportedException("Shared ClickHouse Initial requires a matching bucket-local schema mapping.");
            var template = table with { Schema = ClickHouseMigrationDiff.BucketTemplate };
            var snapshotText = JsonSerializer.Serialize(new { Provider = "clickhouse", Tables = new[] { template } }) + "\n";
            if (scripts.Count != 0)
            {
                if (scripts.Count == 1 && snapshots.TryGetValue(1, out var file)
                    && string.Equals(ReadSnapshot(file), snapshotText, StringComparison.Ordinal))
                    return null;
                throw new NotSupportedException("Shared ClickHouse history supports only an unchanged Initial snapshot.");
            }

            // No mapped identifier may introduce an additional goose substitution.
            if (ClickHouseMigrationSchema.CreateTable(table).Contains('$'))
                throw new NotSupportedException("Shared ClickHouse Initial does not support dollar signs in mapped identifiers.");
            var sql = "-- +goose NO TRANSACTION\n-- +goose Up\n-- +goose envsub on\n" + ClickHouseMigrationSchema.CreateTable(template)
                + "\n-- +goose envsub off\n";
            return Pack(1, sql, snapshotText);
        }

        if (scripts.Count == 0)
        {
            if (removeObjects)
                throw new InvalidOperationException("A removal migration requires existing managed history.");
            var tables = models.Select(model => ClickHouseMigrationSchema.Project(model, options, mappingVariant))
                .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
            ClickHouseMigrationDiff.Index(tables);
            var sql = "-- +goose NO TRANSACTION\n-- +goose Up\n" + string.Join("\n", tables.Select(ClickHouseMigrationSchema.CreateTable)) + "\n";
            return Pack(1, sql, JsonSerializer.Serialize(new { Provider = "clickhouse", Tables = tables }) + "\n");
        }

        if (snapshots.Count == 0)
            throw new InvalidDataException("Existing SQL history has no managed snapshot.");

        var snapshot = ReadSnapshot(snapshots[snapshots.Keys.Max()]);
        var migration = removeObjects
            ? ClickHouseMigrationDiff.GenerateRemovalsCore(options, snapshot, models, mappingVariant)
            : ClickHouseMigrationDiff.Generate(options, snapshot, models, requireEmptyTables, mappingVariant);
        return migration is { } artifacts ? Pack(checked(scripts.Keys.Max() + 1), artifacts.Sql, artifacts.Snapshot) : null;
    }

    private static (long Version, string Sql, string Snapshot) Pack(long version, string sql, string snapshot)
    {
        if (snapshot.Length > ClickHouseMigrationDiff.MaxSnapshotLength)
            throw new InvalidOperationException("ClickHouse target snapshot exceeds 1,048,576 UTF-16 code units.");
        return (version, sql, snapshot);
    }

    private static string ReadSnapshot(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        var buffer = new char[ClickHouseMigrationDiff.MaxSnapshotLength + 1];
        var count = reader.ReadBlock(buffer);
        if (count > ClickHouseMigrationDiff.MaxSnapshotLength)
            throw new InvalidDataException("ClickHouse snapshot exceeds 1,048,576 UTF-16 code units.");
        return new string(buffer, 0, count);
    }
}
