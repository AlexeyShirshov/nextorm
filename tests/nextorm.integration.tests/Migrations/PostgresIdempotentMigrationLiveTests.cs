using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class PostgresIdempotentMigrationLiveTests
{
    private const string ScratchDatabase = "nextorm530_postgres";

    [Fact]
    public void Apply_adds_absent_nullable_column_and_preserves_rows()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var database = new ScratchDatabaseFixture();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\") VALUES (1), (2);");
        var sql = GenerateIdempotentAddition();

        database.ColumnDefinition("note").Should().BeNull("the column is absent before applying Up");

        database.Execute(sql);

        database.ColumnDefinition("note").Should().Be("text:YES");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:<null>", "2:<null>");
    }

    [Fact]
    public void Repeat_with_compatible_existing_column_preserves_values_without_recreate()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var database = new ScratchDatabaseFixture();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" text);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 'keep-1'), (2, 'keep-2');");
        var sql = GenerateIdempotentAddition();
        var before = database.ColumnDefinition("note");
        before.Should().Be("text:YES");

        database.Execute(sql);

        database.ColumnDefinition("note").Should().Be(before);
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || coalesce(\"note\", '<null>') FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:keep-1", "2:keep-2");
        database.ScalarInt("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'stock' AND column_name = 'note'")
            .Should().Be(1);
    }

    [Fact]
    public void Existing_incompatible_column_fails_with_conflict_and_preserves_data()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var database = new ScratchDatabaseFixture();
        database.Provision("CREATE TABLE \"public\".\"stock\" (\"stored_number\" integer NOT NULL, \"note\" integer NOT NULL);"
            + "INSERT INTO \"public\".\"stock\" (\"stored_number\", \"note\") VALUES (1, 10), (2, 20);");
        var sql = GenerateIdempotentAddition();

        var act = () => database.Execute(sql);
        FluentActions.Invoking(act).Should().Throw<PostgresException>()
            .Which.Message.Should().Contain("NextORM idempotent migration conflict");

        database.ColumnDefinition("note").Should().Be("integer:NO");
        database.QueryStrings("SELECT \"stored_number\"::text || ':' || \"note\"::text FROM \"public\".\"stock\" ORDER BY \"stored_number\"")
            .Should().Equal("1:10", "2:20");
    }

    private static string GenerateIdempotentAddition()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sqlDirectory = root.CreateSubdirectory("sql").FullName;
            var snapshotDirectory = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder().UsePostgres();
            var initial = PostgresMigrationHistory.Generate(options, sqlDirectory, snapshotDirectory, false, typeof(LiveStockBase))!.Value;
            File.WriteAllText(Path.Combine(sqlDirectory, "1_migration.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshotDirectory, "1_migration.snapshot.json"), initial.Snapshot);

            var addition = PostgresMigrationHistory.GenerateIdempotent(options, sqlDirectory, snapshotDirectory, typeof(LiveStockExpanded))!.Value;
            addition.Sql.Should().StartWith("-- +goose Up\n");
            return addition.Sql["-- +goose Up\n".Length..];
        }
        finally
        {
            root.Delete(recursive: true);
        }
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

        public void Execute(string sql)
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
    private sealed class LiveStockBase
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    private sealed class LiveStockExpanded
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("stored_number")]
        public int Number { get; set; }

        [System.ComponentModel.DataAnnotations.Schema.Column("note")]
        public string? Note { get; set; }
    }
}
