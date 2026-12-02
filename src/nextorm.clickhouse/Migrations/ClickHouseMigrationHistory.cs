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
        bool requireEmptyTables, Type[] models)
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

        if (scripts.Count == 0)
        {
            if (removeObjects)
                throw new InvalidOperationException("A removal migration requires existing managed history.");
            var tables = models.Select(model => ClickHouseMigrationSchema.Project(model, options))
                .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
            ClickHouseMigrationDiff.Index(tables);
            var sql = "-- +goose NO TRANSACTION\n-- +goose Up\n" + string.Join("\n", tables.Select(ClickHouseMigrationSchema.CreateTable)) + "\n";
            return Pack(1, sql, JsonSerializer.Serialize(new { Provider = "clickhouse", Tables = tables }) + "\n");
        }

        if (snapshots.Count == 0)
            throw new InvalidDataException("Existing SQL history has no managed snapshot.");

        var snapshot = ReadSnapshot(snapshots[snapshots.Keys.Max()]);
        var migration = removeObjects
            ? ClickHouseMigrationDiff.GenerateRemovals(options, snapshot, models)
            : ClickHouseMigrationDiff.Generate(options, snapshot, models, requireEmptyTables);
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
