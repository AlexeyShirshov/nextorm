using System.Data.Common;
using System.Diagnostics;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class PostgresGooseIdempotentLiveTests
{
    private const string ScratchDatabase = "nextorm530g_postgres";

    [Fact]
    public void Goose_apply_executes_up_adds_absent_nullable_column_and_records_success()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\") VALUES (1), (2);");

        database.ColumnDefinition("note").Should().BeNull("the column is absent before goose applies Up");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().Be(0, up.Output);
        up.Output.Should().Contain("OK").And.Contain("00001");
        database.ColumnDefinition("note").Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:<null>", "2:<null>");
        database.AppliedJournalVersions().Should().Equal(1L);
    }

    [Fact]
    public void Goose_replay_after_explicit_journal_reset_reexecutes_up_and_preserves_values()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');");

        var firstUp = RunGoose(goose, migrations.MigrationDirectory, "up");
        firstUp.Exit.Should().Be(0, firstUp.Output);
        var before = database.ColumnDefinition("note");
        before.Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.AppliedJournalVersions().Should().Equal(1L);

        database.ExecuteOnScratch("DELETE FROM goose_db_version WHERE version_id = 1 AND is_applied = true");
        database.AppliedJournalVersions().Should().BeEmpty("the explicit dev reset removed the goose record before the repeat");

        var repeat = RunGoose(goose, migrations.MigrationDirectory, "up");

        repeat.Exit.Should().Be(0, repeat.Output);
        repeat.Output.Should().Contain("OK").And.Contain("00001")
            .And.NotContain("no migrations to run", "goose re-executed Up instead of skipping version 1 by its journal");
        database.ColumnDefinition("note").Should().Be(before);
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'stock' AND column_name = 'note'")
            .Should().Be(1);
        database.AppliedJournalVersions().Should().Equal(1L);
    }

    [Fact]
    public void Goose_conflict_on_incompatible_column_shows_drift_diagnostic_and_preserves_object_and_data()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        var goose = FindGoose();
        if (goose is null)
        {
            Assert.Skip("goose executable is not installed; set NEXTORM_GOOSE_BIN to run the live goose scenario.");
            return;
        }

        using var database = new ScratchDatabaseFixture();
        using var migrations = GeneratedMigrations.Create();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 10), (2, 20);");

        database.ColumnDefinition("note").Should().Be("integer:NO");

        var up = RunGoose(goose, migrations.MigrationDirectory, "up");

        up.Exit.Should().NotBe(0, up.Output);
        up.Output.Should().Contain("NextORM idempotent migration conflict")
            .And.NotContain("syntax error", "the failure is the guard drift diagnostic, not a parse or transport error");
        database.ColumnDefinition("note").Should().Be("integer:NO");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || \"note\"::text FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:10", "2:20");
        database.AppliedJournalVersions().Should().BeEmpty("goose must not record a failed migration as applied");
    }

    private static string? FindGoose()
    {
        var configured = Environment.GetEnvironmentVariable("NEXTORM_GOOSE_BIN");
        if (!string.IsNullOrWhiteSpace(configured))
            return File.Exists(configured) ? configured : null;
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in new[] { "goose", "goose.exe" })
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        return null;
    }

    private static (int Exit, string Output) RunGoose(string goose, string migrationDirectory, string command)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = goose,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            },
        };
        process.StartInfo.ArgumentList.Add("-dir");
        process.StartInfo.ArgumentList.Add(migrationDirectory);
        process.StartInfo.ArgumentList.Add(command);
        process.StartInfo.Environment["GOOSE_DRIVER"] = "postgres";
        process.StartInfo.Environment["GOOSE_DBSTRING"] = GooseConnectionString(ScratchDatabase);
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        var finished = process.WaitForExit(TimeSpan.FromMinutes(2));
        if (!finished)
        {
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException("goose did not finish within two minutes.");
        }
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
    }

    private static string GooseConnectionString(string database)
    {
        var builder = new NpgsqlConnectionStringBuilder(PostgresContainer.ConnectionString) { Database = database };
        static string Quote(string value) => "'" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "'";
        return $"host={Quote(builder.Host ?? string.Empty)} port={builder.Port} user={Quote(builder.Username ?? string.Empty)} password={Quote(builder.Password ?? string.Empty)} dbname={Quote(database)} sslmode=disable";
    }

    private sealed class GeneratedMigrations : IDisposable
    {
        private readonly DirectoryInfo _root;

        private GeneratedMigrations(DirectoryInfo root, string directory)
        {
            _root = root;
            MigrationDirectory = directory;
        }

        public string MigrationDirectory { get; }

        public static GeneratedMigrations Create()
        {
            var root = Directory.CreateTempSubdirectory("nextorm530g-");
            try
            {
                var sqlDirectory = root.CreateSubdirectory("sql").FullName;
                var snapshotDirectory = root.CreateSubdirectory("snapshots").FullName;
                var options = new DataContextBuilder().UsePostgres();
                var baseline = PostgresMigrationHistory.GenerateSnapshotOnly(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockBase));
                File.WriteAllText(Path.Combine(snapshotDirectory, baseline.FileName), baseline.Snapshot);

                var addition = PostgresMigrationHistory.GenerateIdempotent(
                    options, sqlDirectory, snapshotDirectory, typeof(GooseLiveStockExpanded))!.Value;
                addition.Version.Should().Be(1);
                addition.Sql.Should().StartWith("-- +goose Up\n");
                File.WriteAllText(Path.Combine(sqlDirectory, "00001_migration.sql"), addition.Sql);
                return new GeneratedMigrations(root, sqlDirectory);
            }
            catch
            {
                root.Delete(recursive: true);
                throw;
            }
        }

        public void Dispose() => _root.Delete(recursive: true);
    }

    private sealed class ScratchDatabaseFixture : IDisposable
    {
        public void Provision(string setupSql)
        {
            NpgsqlConnection.ClearAllPools();
            using (var admin = OpenConnection("postgres"))
            {
                admin.Open();
                ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
                ExecuteOn(admin, $"CREATE DATABASE \"{ScratchDatabase}\"");
            }

            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            ExecuteOn(connection, setupSql);
        }

        public void ExecuteOnScratch(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            ExecuteOn(connection, sql);
        }

        public string? ColumnDefinition(string column)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT data_type || ':' || is_nullable FROM information_schema.columns "
                + "WHERE table_schema = 'public' AND table_name = 'stock' AND column_name = @column";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "column";
            parameter.Value = column;
            command.Parameters.Add(parameter);
            return command.ExecuteScalar() as string;
        }

        public int ScalarInt(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt32(command.ExecuteScalar());
        }

        public IReadOnlyList<string> QueryStrings(string sql)
        {
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(reader.GetString(0));
            return rows;
        }

        public IReadOnlyList<long> AppliedJournalVersions()
        {
            if (ScalarInt("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'goose_db_version'") == 0)
                return [];
            using var connection = OpenConnection(ScratchDatabase);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT version_id FROM goose_db_version WHERE is_applied = true AND version_id > 0 ORDER BY version_id";
            using var reader = command.ExecuteReader();
            var rows = new List<long>();
            while (reader.Read())
                rows.Add(reader.GetInt64(0));
            return rows;
        }

        public void Dispose()
        {
            NpgsqlConnection.ClearAllPools();
            try
            {
                using var admin = OpenConnection("postgres");
                admin.Open();
                ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
            }
            catch (DbException)
            {
                // The scratch database is disposable; a failed cleanup is visible in the next run's provision.
            }
        }

        private static DbConnection OpenConnection(string database) => new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(PostgresContainer.ConnectionString) { Database = database, Pooling = false }.ConnectionString);

        private static void ExecuteOn(DbConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    [SqlTable("stock")]
    private sealed class GooseLiveStockBase
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    private sealed class GooseLiveStockExpanded
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.Column("note")]
        public string? Note { get; set; }
    }
}
