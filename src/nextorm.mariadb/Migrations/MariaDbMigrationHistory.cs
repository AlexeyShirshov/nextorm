using NextORM.Core;
using NextORM.MySql;

namespace NextORM.MariaDb;

/// <summary>Generates offline goose migrations for one managed MariaDB migration set.</summary>
public static class MariaDbMigrationHistory
{
    /// <summary>Reads MariaDB history and returns the next migration without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory for the set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory for the matching MariaDB snapshots.</param>
    /// <param name="removeObjects">Opt in to removals, including a reviewable drop/add of one compatible nullable column.</param>
    /// <param name="models">The full target set of ordinary, non-sharded model types.</param>
    /// <returns>The version, SQL and snapshot, or null if the schema is unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects, params Type[] models)
        => MySqlMigrationHistory.GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, models, mariaDb: true);

    /// <summary>Computes the snapshot-only artifact without writing files.</summary>
    /// <remarks>Empty migration and snapshot directories produce <c>00000_baseline.snapshot.json</c>.
    /// Otherwise the target is the unique unpaired SQL migration at the top of the history, and the file name is
    /// its stem plus <c>.snapshot.json</c>.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this MariaDB set's goose SQL files; a missing directory is treated as empty.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots; a missing directory is treated as empty.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history has an invalid or duplicate SQL version, an orphan snapshot, or a gap before the target.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the MariaDB migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => MySqlMigrationHistory.GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, null, models, mariaDb: true);

    /// <summary>Computes the snapshot-only artifact for one explicit existing SQL version without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this MariaDB set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="version">The positive numeric goose version of the target SQL migration.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The requested SQL is missing or already has a snapshot.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the MariaDB migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, long version, params Type[] models)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        return MySqlMigrationHistory.GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, version, null, models, mariaDb: true);
    }

    /// <summary>Computes the snapshot-only artifact for one explicit mapping variant without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of this set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="models">The full target set for this history.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the MariaDB migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, params Type[] models)
        => MySqlMigrationHistory.GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, mappingVariant, models, mariaDb: true);

    /// <summary>Computes the snapshot-only artifact while retaining or recording one explicit MariaDB foreign key.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="foreignKey">The explicitly managed MariaDB foreign key to record in the target snapshot.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The foreign key or mapping is invalid for the target schema.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        MySqlMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        return MySqlMigrationHistory.GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, null, models, mariaDb: true, foreignKey);
    }

    /// <summary>Generates the next migration for one explicitly selected mapping variant.</summary>
    /// <remarks>Use a separate history for the bucket schema. The caller provisions the schema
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
        => MySqlMigrationHistory.GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, models, mariaDb: true, mappingVariant: mappingVariant);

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
        => MySqlMigrationHistory.GenerateBucketInitialCore(options, bucketId, migrationDirectory, snapshotDirectory, model, mariaDb: true);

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
        => MySqlMigrationHistory.GenerateMixedBucketUpgradeCore(options, bucketId, previousVersion, previousSnapshotPath, globalModel, bucketModel, mariaDb: true);

    /// <summary>Generates additive migrations when affected tables will remain empty through application.</summary>
    /// <remarks>Pause writes and verify emptiness before applying; required additions have no backfill.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateForEmptyTables(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => MySqlMigrationHistory.GenerateCore(options, migrationDirectory, snapshotDirectory, false, models, mariaDb: true, requireEmptyTables: true);

    /// <summary>Generates an offline migration with one explicitly managed foreign key between InnoDB tables in one MariaDB database.</summary>
    /// <remarks>Existing rows must satisfy the constraint when goose applies the migration.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        MySqlMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        return MySqlMigrationHistory.GenerateCore(options, migrationDirectory, snapshotDirectory, false, models, mariaDb: true, foreignKey: foreignKey);
    }
}
