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
