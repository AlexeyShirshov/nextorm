using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class VariantTemporaryBatchSqliteTests
{
    [Fact]
    public void TwoVariantsKeepOrderedStateInOnePhysicalCommand()
    {
        using var connection = new ObservedConnection();
        connection.Open();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        Execute(connection, """
            CREATE TABLE SeedRow (Value INTEGER NOT NULL);
            INSERT INTO SeedRow VALUES (303), (505);
            CREATE TEMP TABLE raw_audit (active_tables INTEGER NOT NULL);
            """);

        const string raw = "INSERT INTO raw_audit SELECT count(*) FROM sqlite_temp_master WHERE name GLOB '__nextorm_temp_*'";
        const string logicalName = "shared";
        connection.Executions.Clear();
        var result = context.ExecuteOrderedVariantBatch([new("3"), new("5")], scope =>
        {
            var seed = scope.Variant.Key == "3" ? 303 : 505;
            var updated = seed + 10;
            scope.Create(logicalName, scope.From<SeedRow>().Where(r => r.Value == seed).Select(r => r));
            scope.Raw(raw);
            scope.Update<SeedRow, int>(logicalName, r => r.Value, updated, r => r.Value == seed);
            scope.Read<SeedRow, int>(logicalName, r => r.Value);
            scope.Drop(logicalName);
        });

        result.Read<int>().Should().Equal(313);
        result.Read<int>().Should().Equal(515);
        var execution = connection.Executions.Should().ContainSingle().Which;
        execution.Connection.Should().BeSameAs(connection);
        execution.Sql.Split(raw, StringSplitOptions.None).Should().HaveCount(3);
        using var check = connection.CreateCommand();
        check.CommandText = """
            SELECT group_concat(active_tables, ',') FROM raw_audit;
            """;
        check.ExecuteScalar().Should().Be("1,1");
        check.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name GLOB '__nextorm_temp_*'";
        check.ExecuteScalar().Should().Be(0L);
        check.CommandText = "SELECT group_concat(Value, ',') FROM (SELECT Value FROM SeedRow ORDER BY Value)";
        check.ExecuteScalar().Should().Be("303,505");
    }

    [Fact]
    public void OrdinaryBatchStillUsesOneSessionWithoutFanOut()
    {
        using var connection = new ObservedConnection();
        connection.Open();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        Execute(connection, "CREATE TEMP TABLE SeedRow (Value INTEGER NOT NULL)");
        connection.Executions.Clear();

        var result = context.CreateBatchBuilder()
            .Raw("INSERT INTO SeedRow VALUES (303)")
            .AddQuery(context.From<SeedRow>().Select(r => r.Value))
            .Execute();

        result.Read<int>().Should().Equal(303);
        connection.Executions.Should().ContainSingle().Which.Connection.Should().BeSameAs(connection);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private sealed class SeedRow
    {
        public int Value { get; set; }
    }

    private sealed class ObservedConnection() : SqliteConnection("Data Source=:memory:")
    {
        internal List<(DbConnection? Connection, string Sql)> Executions { get; } = new();

        protected override DbCommand CreateDbCommand() => new ObservedCommand(this);

        private sealed class ObservedCommand(ObservedConnection owner) : SqliteCommand(null, owner)
        {
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                owner.Executions.Add((Connection, CommandText));
                return base.ExecuteDbDataReader(behavior);
            }
        }
    }
}
