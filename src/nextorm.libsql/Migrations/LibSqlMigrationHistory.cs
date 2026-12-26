using System.Text;
using System.Text.RegularExpressions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.LibSql;

/// <summary>Generates offline goose migrations for one managed libSQL migration set.</summary>
/// <remarks>
/// libSQL shares the SQLite-family schema snapshot shape, so generation reuses the SQLite
/// projection and diff. The libSQL surface differs from SQLite in three observable ways:
/// generated SQL names tables without the <c>"main".</c> qualifier (sqld rejects
/// main-qualified index DDL, and every emitted table form is admitted unqualified),
/// snapshots are tagged <c>"Provider":"libsql"</c>, and a generation is refused instead of
/// reported successful when the produced SQL would contain a form sqld does not admit
/// (temporary tables or views, <c>ATTACH</c>, or index DDL). Generation only reads and
/// produces local SQL and snapshot artifacts; it never connects to a database. Apply the
/// artifacts with an external process such as Goose against a direct libSQL endpoint.
/// Sharded bucket generation is not part of this surface. Removal and rename migrations are
/// not generated for libSQL at all: the shared SQLite-family core returns forward-only (Up)
/// SQL and does not expose the dropped or renamed shapes needed to synthesize an exact
/// generated Down, so generation refuses those operations with a libSQL
/// <see cref="NotSupportedException"/> and produces no artifact instead of reporting success
/// without a Down. Write removal and rename migrations manually.
/// </remarks>
public static class LibSqlMigrationHistory
{
    /// <summary>Reads the set's history and returns the next migration without writing any files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="removeObjects">libSQL refuses removal migrations: passing <see langword="true"/> is an explicit generation error, never a successful removal artifact.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    /// <exception cref="NotSupportedException">Removals are opted into, a rename would be generated, or the mapping is outside the libSQL generation scope.</exception>
    public static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects, params Type[] models)
    {
        if (removeObjects)
            throw new NotSupportedException("libSQL generation refused: removal migrations are not supported for libSQL (the RemoveObjects opt-in is refused); write the migration manually.");
        try
        {
            return Map(SqliteMigrationHistory.Generate(options, migrationDirectory, snapshotDirectory, removeObjects, models));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Generates the next migration for one explicitly selected mapping variant.</summary>
    /// <remarks>Use a separate history for each bucket. The caller selects where to apply the SQL;
    /// this method does not route or connect to shards.</remarks>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of goose SQL files for the set.</param>
    /// <param name="snapshotDirectory">The directory of corresponding snapshots.</param>
    /// <param name="removeObjects">libSQL refuses removal migrations: passing <see langword="true"/> is an explicit generation error, never a successful removal artifact.</param>
    /// <param name="models">The full target set for this history.</param>
    /// <returns>The next version, SQL and snapshot, or null if unchanged.</returns>
    /// <exception cref="NotSupportedException">Removals are opted into, a rename would be generated, or the mapping is outside the libSQL generation scope.</exception>
    public static (long Version, string Sql, string Snapshot)? GenerateForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, bool removeObjects, params Type[] models)
    {
        if (removeObjects)
            throw new NotSupportedException("libSQL generation refused: removal migrations are not supported for libSQL (the RemoveObjects opt-in is refused); write the migration manually.");
        try
        {
            return Map(SqliteMigrationHistory.GenerateForVariant(options, mappingVariant, migrationDirectory, snapshotDirectory, removeObjects, models));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Generates additive migrations when affected tables will remain empty through application.</summary>
    /// <remarks>Pause writes and verify emptiness before applying; required additions have no backfill.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot, or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateForEmptyTables(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
    {
        try
        {
            return Map(SqliteMigrationHistory.GenerateForEmptyTables(options, migrationDirectory, snapshotDirectory, models));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Opts in to one named single-column foreign key when generating libSQL Initial.</summary>
    /// <remarks>An existing managed key is retained. Adding a key after Initial requires a manual migration.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="foreignKey">The explicitly managed foreign key, using the SQLite-family physical identifiers.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot, or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        SqliteMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        try
        {
            return Map(SqliteMigrationHistory.GenerateWithForeignKey(options, migrationDirectory, snapshotDirectory, foreignKey, models));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Computes the snapshot-only artifact without writing files.</summary>
    /// <remarks>Empty migration and snapshot directories produce <c>00000_baseline.snapshot.json</c>.
    /// Otherwise the target is the unique unpaired SQL migration at the top of the history, and the file name is
    /// its stem plus <c>.snapshot.json</c>.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this libSQL set's goose SQL files; a missing directory is treated as empty.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots; a missing directory is treated as empty.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history has an invalid or duplicate SQL version, an orphan snapshot, or a gap before the target.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the libSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
    {
        try
        {
            var target = SqliteMigrationHistory.GenerateSnapshotOnly(options, migrationDirectory, snapshotDirectory, models);
            return (target.FileName, TagSnapshot(target.Snapshot));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Computes the snapshot-only artifact for one explicit existing SQL version without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="version">The positive numeric goose version of the target SQL migration.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The requested SQL is missing or already has a snapshot.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the libSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, long version, params Type[] models)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        try
        {
            var target = SqliteMigrationHistory.GenerateSnapshotOnly(options, migrationDirectory, snapshotDirectory, version, models);
            return (target.FileName, TagSnapshot(target.Snapshot));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Computes the snapshot-only artifact for one explicit mapping variant without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the libSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, params Type[] models)
    {
        try
        {
            var target = SqliteMigrationHistory.GenerateSnapshotOnlyForVariant(options, mappingVariant, migrationDirectory, snapshotDirectory, models);
            return (target.FileName, TagSnapshot(target.Snapshot));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    /// <summary>Computes the snapshot-only artifact while retaining or recording one explicit foreign key.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this libSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="foreignKey">The explicitly managed foreign key to record in the target snapshot.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The foreign key or mapping is invalid for the target schema.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        SqliteMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        try
        {
            var target = SqliteMigrationHistory.GenerateSnapshotOnlyWithForeignKey(options, migrationDirectory, snapshotDirectory, foreignKey, models);
            return (target.FileName, TagSnapshot(target.Snapshot));
        }
        catch (NotSupportedException ex)
        {
            throw Refuse(ex);
        }
    }

    private static (long Version, string Sql, string Snapshot)? Map((long Version, string Sql, string Snapshot)? generated)
    {
        if (generated is null)
            return null;
        var sql = generated.Value.Sql.Replace("\"main\".", string.Empty, StringComparison.Ordinal);
        GuardAdmittedSql(sql);
        return (generated.Value.Version, sql, TagSnapshot(generated.Value.Snapshot));
    }

    private static NotSupportedException Refuse(NotSupportedException exception) =>
        exception.Message.StartsWith("libSQL", StringComparison.Ordinal)
            ? exception
            : new NotSupportedException($"libSQL generation refused: {exception.Message}", exception);

    private static string TagSnapshot(string snapshot)
    {
        if (!snapshot.StartsWith('{'))
            throw new InvalidDataException("Expected a libSQL schema snapshot object.");
        return "{\"Provider\":\"libsql\"," + snapshot[1..];
    }

    // sqld admits none of these forms (temporary objects, ATTACH, index DDL) in a pipeline,
    // and the shared SQLite-family generator emits none of them today. Refusing here keeps a
    // future shared change from silently reporting success with SQL sqld would reject.
    // Removal and rename statements are refused for the same reason: libSQL generation does
    // not produce a generated Down for them (see class remarks), so reporting success for an
    // Up-only removal/rename would be a false success. Internal so provider tests can
    // exercise each refusal boundary directly.
    internal static void GuardAdmittedSql(string sql)
    {
        var statements = new StringBuilder();
        foreach (var line in sql.Split('\n'))
        {
            if (line.TrimStart().StartsWith("--", StringComparison.Ordinal))
                continue;
            statements.Append(line).Append('\n');
        }

        var text = statements.ToString();
        if (text.Contains("\"main\".", StringComparison.Ordinal))
            throw new NotSupportedException(
                "libSQL generation refused: generated SQL still contains a main-qualified object, which sqld does not admit for every object kind; write the migration manually.");

        var stripped = StripQuotedIdentifiers(text);
        var unsupported = UnsupportedOperation.Match(stripped);
        if (unsupported.Success)
            throw new NotSupportedException(
                $"libSQL generation refused: generated SQL contains a removal or rename operation ('{unsupported.Value.Trim()}'), which libSQL generation does not support because it produces no generated Down; write the migration manually.");

        var match = ProhibitedForm.Match(stripped);
        if (match.Success)
            throw new NotSupportedException(
                $"libSQL generation refused: generated SQL contains '{match.Value.Trim()}', a form sqld does not admit; write the migration manually.");
    }

    private static string StripQuotedIdentifiers(string sql)
    {
        var result = new StringBuilder(sql.Length);
        for (var i = 0; i < sql.Length; i++)
        {
            if (sql[i] != '"')
            {
                result.Append(sql[i]);
                continue;
            }

            result.Append('"');
            i++;
            while (i < sql.Length)
            {
                if (sql[i] == '"')
                {
                    if (i + 1 < sql.Length && sql[i + 1] == '"')
                    {
                        i += 2;
                        continue;
                    }

                    break;
                }

                i++;
            }

            result.Append('"');
        }

        return result.ToString();
    }

    private static readonly Regex ProhibitedForm = new(
        @"\bTEMP\s+(?:TABLE|VIEW)\b|\bATTACH\b|\bCREATE\s+(?:UNIQUE\s+)?INDEX\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UnsupportedOperation = new(
        @"\bDROP\s+(?:TABLE|COLUMN)\b|\bRENAME\s+(?:TO|COLUMN)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
}
