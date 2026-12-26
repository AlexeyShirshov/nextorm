using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class UnifiedVariantBatchSqliteTests
{
    [Fact]
    public void TwoVariantsKeepOrderedStateInOnePhysicalCommand()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-variant-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={file};Pooling=False";
        try
        {
            using (var setup = new SqliteConnection(connectionString))
            {
                setup.Open();
                Execute(setup, """
                    CREATE TABLE SeedRow_3 (Tenant TEXT, Value INTEGER NOT NULL);
                    CREATE TABLE SeedRow_5 (Tenant TEXT, Value INTEGER NOT NULL);
                    INSERT INTO SeedRow_3 VALUES ('three', 303);
                    INSERT INTO SeedRow_5 VALUES ('five', 505);
                    CREATE TABLE raw_audit (active_tables INTEGER NOT NULL);
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", connectionString);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);
            const string raw = "INSERT INTO raw_audit SELECT count(*) FROM sqlite_temp_master WHERE name = 'shared'";
            const string logicalName = "shared";

            var result = context.CreateBatchBuilder()
                .CreateTempTable(logicalName, context.From<SeedRow>(new MappingVariant("3")).Select(row => row))
                .Raw(raw)
                .Raw("UPDATE shared SET Value = Value + 10")
                .AddQuery(context.From(logicalName).Select(t => t.GetInt32("Value")))
                .Raw("DROP TABLE IF EXISTS shared")
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            result.Read<int>().Should().Equal(313);
            result.Read<int>().Should().Equal(515);
            var execution = context.Calls.Should().ContainSingle().Which;
            execution.Connection.Should().NotBeNull();
            execution.Sql.Split(raw, StringSplitOptions.None).Should().HaveCount(3);
            using (var probe = new SqliteConnection(connectionString))
            {
                probe.Open();
                using var check = probe.CreateCommand();
                check.CommandText = "SELECT group_concat(active_tables, ',') FROM raw_audit";
                check.ExecuteScalar().Should().Be("1,1");
                check.CommandText = "SELECT group_concat(Value, ',') FROM (SELECT Value FROM SeedRow_3 UNION ALL SELECT Value FROM SeedRow_5)";
                check.ExecuteScalar().Should().Be("303,505");
            }
            var manager = context.ManagerFor(new("3"), [typeof(SeedRow)], CommandKind.Write);
            using var session = manager.GetConnection().CreateCommand();
            session.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE name = 'shared'";
            session.ExecuteScalar().Should().Be(0L);
        }
        finally
        {
            File.Delete(file);
        }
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

    [ShardKey(nameof(Tenant))]
    private sealed class SeedRow
    {
        public string Tenant { get; set; } = string.Empty;
        public int Value { get; set; }
    }

    private sealed record Execution(DbConnection? Connection, string Sql);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public List<Execution> Calls { get; } = [];
        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, List<Execution> calls)
        : SqliteConnection(connectionString ?? "Data Source=:memory:")
    {
        internal List<(DbConnection? Connection, string Sql)> Executions { get; } = new();

        public ObservedConnection() : this("Data Source=:memory:", [])
        {
        }

        protected override DbCommand CreateDbCommand() => new ObservedCommand(this, calls);

        private sealed class ObservedCommand(ObservedConnection owner, List<Execution> calls) : SqliteCommand(null, owner)
        {
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                owner.Executions.Add((Connection, CommandText));
                calls.Add(new(Connection, CommandText));
                return base.ExecuteDbDataReader(behavior);
            }
        }
    }
}
