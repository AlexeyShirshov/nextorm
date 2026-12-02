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
        bool requireEmptyTables, Type[] models, SqliteMigrationForeignKey? foreignKey)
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
            var tables = models.Select(model => SqliteInitialMigration.Project(model, options))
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
            ? SqliteAdditiveMigration.GenerateRemovals(options, snapshot, models)
            : SqliteAdditiveMigration.GenerateCore(options, snapshot, models, removalsOnly: false, requireEmptyTables, foreignKey);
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
