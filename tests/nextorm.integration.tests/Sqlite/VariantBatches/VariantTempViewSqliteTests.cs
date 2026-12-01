using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class VariantTempViewSqliteTests(ITestOutputHelper output)
{
    [Fact]
    public void OneGroupKeepsTwoViewDefinitionsAndRawInOneSession()
    {
        var file = Path.Combine(Path.GetTempPath(), $"nextorm-view-{Guid.NewGuid():N}.db");
        var address = $"Data Source={file};Pooling=False";
        try
        {
            using (var setup = new SqliteConnection(address))
            {
                setup.Open();
                Execute(setup, """
                    CREATE TABLE ViewSeed_3 (Tenant TEXT, Value INTEGER);
                    CREATE TABLE ViewSeed_5 (Tenant TEXT, Value INTEGER);
                    INSERT INTO ViewSeed_3 VALUES ('three', 303);
                    INSERT INTO ViewSeed_5 VALUES ('five', 505);
                    CREATE TABLE audit (ViewCount INTEGER, VisibleSource TEXT);
                    CREATE VIEW work AS SELECT 17 AS Value;
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", address);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);
            const string raw = "INSERT INTO audit SELECT count(*), min(CASE WHEN instr(sql, 'ViewSeed_3') > 0 THEN 'three' ELSE 'five' END) FROM sqlite_temp_master WHERE type='view'";

            var result = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
            {
                batch.CreateView("work", batch.From<ViewSeed>().Select(row => row));
                batch.Raw(raw);
                var adjustment = batch.Variant.Key == "3" ? 10 : 20;
                batch.Read<ViewSeed, int>("work", row => row.Value + adjustment);
                batch.Drop("work");
            });

            result.Read<int>().Should().Equal(313);
            result.Read<int>().Should().Equal(525);
            var execution = context.Calls.Should().ContainSingle().Which;
            execution.Kind.Should().Be("reader");
            execution.Connection.Should().NotBeNull();
            var statements = execution.Sql.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            statements.Should().HaveCount(8);
            for (var i = 0; i < 2; i++)
            {
                statements[4 * i].Should().StartWith("create temp view ")
                    .And.Contain(i == 0 ? "ViewSeed_3" : "ViewSeed_5");
                statements[4 * i + 1].Should().Be(raw);
                statements[4 * i + 2].Should().StartWith("select ");
                statements[4 * i + 3].Should().StartWith("drop view if exists \"temp\".");
            }
            // Postconditions on the originally measured connection, outside the measurement window.
            using var probe = execution.Connection!.CreateCommand();
            probe.CommandText = "SELECT group_concat(ViewCount || ':' || VisibleSource) FROM (SELECT * FROM audit ORDER BY rowid)";
            probe.ExecuteScalar().Should().Be("1:three,1:five");
            probe.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE type='view'";
            probe.ExecuteScalar().Should().Be(0L);
            probe.CommandText = "SELECT Value FROM work";
            probe.ExecuteScalar().Should().Be(17L);
            output.WriteLine("variants=3,5; reader=1; nonquery=0; scalar=0; sessions=1; results=313,525; raw_audit=1:three,1:five; temp_views_after=0; persistent_sentinel=17");
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class ViewSeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    private sealed record Execution(DbConnection? Connection, string Kind, string Sql);

    private sealed class ObservedContext(DataContextBuilder builder) : SqliteDataContext(builder)
    {
        public List<Execution> Calls { get; } = [];
        protected override DbConnection CreateDbConnection(string? connectionString) =>
            new ObservedConnection(connectionString, Calls);
    }

    private sealed class ObservedConnection(string? connectionString, List<Execution> calls)
        : SqliteConnection(connectionString)
    {
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this, calls);

        private sealed class ObservedCommand(ObservedConnection connection, List<Execution> calls)
            : SqliteCommand(null, connection)
        {
            private int _depth;
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));
            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);
            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> execute)
            {
                if (_depth++ == 0)
                    calls.Add(new(Connection, kind, CommandText));
                try
                {
                    return execute();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }
}
