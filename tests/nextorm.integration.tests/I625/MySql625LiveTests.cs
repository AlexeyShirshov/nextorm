using FluentAssertions;
using MySqlConnector;
using NextORM.Core;
using NextORM.MySql;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #625 MySQL lane: the inherited live facts (QLN-001/002/003-MYSQL, DMP-002-MYSQL,
/// DOB-001/003/004/005-MYSQL) plus DRT-001-MYSQL routing over a second database on the one
/// live server.
/// </summary>
public sealed class MySql625LiveTests : Issue625LiveBase
{
    private const string RoutedDatabase = "nextorm_i625_routed";

    protected override ITestProvider Provider => MySqlTestProvider.Instance;

    // DRT-001-MYSQL: UseDataRouting sends the attribute-routed entity to the second database
    // (the `i625crm` topology) for both the routed write and the routed read, while the same
    // table in the default database keeps only its own row.
    [Fact]
    public void Drt001_UseDataRouting_RoutesWriteAndReadToTheSecondDatabase()
    {
        try
        {
            EnsureRoutedDatabase();
            SeedRoutedTables();

            using var context = new MySqlDataContext(new DataContextBuilder()
                .UseDataRouting(routing => routing
                    .UseDefaultTopology("main", MySqlContainer.ConnectionString)
                    .AddTopology(new I625FixedTopology("i625crm", WithDatabase(RoutedDatabase)))));

            context.From<I625RoutedRow>().ToList()
                .Should().ContainSingle().Which.Name.Should().Be("routed");

            context.CreateInsertBuilder<I625RoutedRow>()
                .Values(new I625RoutedRow { Id = 2, Name = "inserted" }).Insert().Should().Be(1);

            Convert.ToInt32(ScalarInDatabase(RoutedDatabase,
                "SELECT COUNT(*) FROM i625_routed WHERE name = 'inserted'")).Should().Be(1);
            Convert.ToInt32(ScalarInDatabase(RoutedDatabase,
                "SELECT COUNT(*) FROM i625_routed")).Should().Be(2);
            Convert.ToInt32(ScalarInDefaultDatabase(
                "SELECT COUNT(*) FROM i625_routed WHERE name = 'inserted'")).Should().Be(0);
            Convert.ToInt32(ScalarInDefaultDatabase(
                "SELECT COUNT(*) FROM i625_routed")).Should().Be(1);
        }
        finally
        {
            DropRoutedDatabase();
        }
    }

    private static string WithDatabase(string database)
        => new MySqlConnectionStringBuilder(MySqlContainer.ConnectionString)
        {
            Database = database,
        }.ConnectionString;

    private static void EnsureRoutedDatabase()
    {
        using var connection = new MySqlConnection(MySqlContainer.ConnectionString);
        connection.Open();
        using var create = connection.CreateCommand();
        create.CommandText = $"CREATE DATABASE IF NOT EXISTS {RoutedDatabase}";
        create.ExecuteNonQuery();
    }

    private static void DropRoutedDatabase()
    {
        MySqlConnection.ClearAllPools();
        using var connection = new MySqlConnection(MySqlContainer.ConnectionString);
        connection.Open();
        using var drop = connection.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS {RoutedDatabase}";
        drop.ExecuteNonQuery();
    }

    private static void SeedRoutedTables()
    {
        ExecuteInDefaultDatabase("DROP TABLE IF EXISTS i625_routed");
        ExecuteInDefaultDatabase(
            "CREATE TABLE i625_routed (id int primary key, name varchar(100) not null)");
        ExecuteInDefaultDatabase("INSERT INTO i625_routed (id, name) VALUES (1, 'default')");

        ExecuteInDatabase(RoutedDatabase, "DROP TABLE IF EXISTS i625_routed");
        ExecuteInDatabase(RoutedDatabase,
            "CREATE TABLE i625_routed (id int primary key, name varchar(100) not null)");
        ExecuteInDatabase(RoutedDatabase, "INSERT INTO i625_routed (id, name) VALUES (1, 'routed')");
    }

    private static object? ScalarInDatabase(string database, string sql)
    {
        using var connection = new MySqlConnection(WithDatabase(database));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static object? ScalarInDefaultDatabase(string sql)
    {
        using var connection = new MySqlConnection(MySqlContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void ExecuteInDatabase(string database, string sql)
    {
        using var connection = new MySqlConnection(WithDatabase(database));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void ExecuteInDefaultDatabase(string sql)
    {
        using var connection = new MySqlConnection(MySqlContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
