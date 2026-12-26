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
                    CREATE VIEW work AS SELECT 17 AS Value;
                    """);
            }
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("one", address);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder);

            // Unified form: the deferred view source is declared once; the scoped execution
            // creates each variant's view immediately before its read and drops it after.
            var view = context.From<ViewSeed>(new MappingVariant("3")).Select(row => row).AsTempView();
            var result = context.CreateBatchBuilder()
                .AddQuery(context.From(view).Select(row => row.GetInt32("Value")))
                .AcrossBuckets([new("3"), new("5")])
                .Execute();

            result.Read<int>().Should().Equal(303);
            result.Read<int>().Should().Equal(505);
            var execution = context.Calls.Should().ContainSingle().Which;
            execution.Kind.Should().Be("reader");
            execution.Connection.Should().NotBeNull();
            var statements = execution.Sql.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            statements.Should().HaveCount(6);
            for (var i = 0; i < 2; i++)
            {
                statements[3 * i].Should().StartWith("create temp view ")
                    .And.Contain(i == 0 ? "ViewSeed_3" : "ViewSeed_5");
                statements[3 * i + 1].Should().StartWith("select ");
                statements[3 * i + 2].Should().StartWith("drop view if exists");
            }
            // Postconditions on the originally measured connection, outside the measurement window.
            using var probe = execution.Connection!.CreateCommand();
            probe.CommandText = "SELECT count(*) FROM sqlite_temp_master WHERE type='view' AND name LIKE '__nextorm_view_%'";
            probe.ExecuteScalar().Should().Be(0L);
            probe.CommandText = "SELECT Value FROM work";
            probe.ExecuteScalar().Should().Be(17L);
            output.WriteLine("variants=3,5; reader=1; nonquery=0; scalar=0; sessions=1; results=303,505; temp_views_after=0; persistent_sentinel=17");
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
