using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class UnifiedBatchAcrossBucketsSqliteTests(ITestOutputHelper output)
{
    [Fact]
    public async Task StreamingYieldsPerVariantResultsInSuppliedOrderDespiteCompletionInversion()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nextorm-stream-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var (topology, third, _, _) = BuildTwoShardTopology(directory, out var left, out var right);
            var slowFile = topology.GetConnectionString(topology.Ring.GetShard(3));
            var fastFile = topology.GetConnectionString(topology.Ring.GetShard(third));
            Seed(slowFile, [3, 5], withAudit: true);
            Seed(fastFile, [third], withAudit: true);
            using var observation = new Observation(slowFile);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder, observation);
            var last = third.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var values = new List<int>();
            // The SQLite batch_enter function blocks its executing thread on a barrier, so the
            // enumeration itself must not run on the thread that starts the group tasks.
            await Task.Run(async () =>
            {
                await foreach (var part in context.CreateBatchBuilder()
                                   .CreateTempTable("work", context.From<SeedStream>(new MappingVariant("3")).Select(row => row))
                                   .Raw("INSERT INTO audit VALUES (batch_enter())")
                                   .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
                                   .Raw("DROP TABLE IF EXISTS work")
                                   .Raw("INSERT INTO audit VALUES (batch_leave())")
                                   .AcrossBuckets([new("3"), new("5"), new(last)])
                                   .AsAsyncEnumerable(TestContext.Current.CancellationToken))
                {
                    values.Add(part.Read<int>().Single());
                    output.WriteLine($"yielded={values[^1]} at_tick={Stopwatch.GetTimestamp()}");
                }
            }, TestContext.Current.CancellationToken);

            values.Should().Equal(301, 501, third * 100 + 1);
            var slow = observation.Events[true];
            var fast = observation.Events[false];
            fast.Last.Should().BeLessThan(slow.Last);
            output.WriteLine($"slow=[{slow.First},{slow.Last}]; fast=[{fast.First},{fast.Last}]; frequency={Stopwatch.Frequency}");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task StreamingGroupErrorRaisesAfterYieldedVariants()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nextorm-stream-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var (topology, third, _, _) = BuildTwoShardTopology(directory, out var left, out var right);
            var slowFile = topology.GetConnectionString(topology.Ring.GetShard(3));
            var fastFile = topology.GetConnectionString(topology.Ring.GetShard(third));
            Seed(slowFile, [3, 5], withAudit: true);
            Seed(fastFile, [third], withAudit: false);

            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new SqliteDataContext(builder);
            var last = third.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var batch = context.CreateBatchBuilder()
                .CreateTempTable("work", context.From<SeedStream>(new MappingVariant("3")).Select(row => row))
                .Raw("INSERT INTO audit VALUES (1)")
                .AddQuery(context.From("work").Select(t => t.GetInt32("Value")))
                .Raw("DROP TABLE IF EXISTS work")
                .AcrossBuckets([new("3"), new("5"), new(last)]);

            var collected = new List<int>();
            Func<Task> act = async () =>
            {
                await foreach (var part in batch.AsAsyncEnumerable(TestContext.Current.CancellationToken))
                    collected.Add(part.Read<int>().Single());
            };

            await act.Should().ThrowAsync<SqliteException>().WithMessage("*audit*");
            collected.Should().Equal(301, 501);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task AddQueryRawAddQueryWorksInBothModes()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                CREATE TABLE Seed (Value INTEGER);
                INSERT INTO Seed VALUES (10), (20);
                CREATE TEMP TABLE audit (Value INTEGER);
                """;
            setup.ExecuteNonQuery();
        }
        using var context = new SqliteDataContext(connection, new DataContextBuilder());

        var batch = context.CreateBatchBuilder()
            .AddQuery(context.From<PlainSeed>().Where(row => row.Value == 10).Select(row => row.Value))
            .Raw("INSERT INTO audit VALUES (99)")
            .AddQuery(context.From<PlainSeed>().Where(row => row.Value == 20).Select(row => row.Value));

        var unscoped = batch.Execute();
        unscoped.Read<int>().Should().Equal(10);
        unscoped.Read<int>().Should().Equal(20);

        var streamed = new List<BatchResult>();
        await foreach (var part in batch.AcrossBuckets([new("3"), new("5")])
                           .AsAsyncEnumerable(TestContext.Current.CancellationToken))
            streamed.Add(part);
        streamed.Should().HaveCount(2);
        foreach (var part in streamed)
        {
            part.Read<int>().Should().Equal(10);
            part.Read<int>().Should().Equal(20);
        }

        using var probe = connection.CreateCommand();
        probe.CommandText = "SELECT group_concat(Value, ',') FROM audit";
        probe.ExecuteScalar().Should().Be("99,99,99");
    }

    [Fact]
    public void ConflictingRoutes_RefuseBeforeSql()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nextorm-conflict-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            using var context = new SqliteDataContext(new DataContextBuilder().UseDataRouting(routing =>
            {
                routing.UseDefaultTopology("main", $"Data Source={Path.Combine(directory, "main.db")}");
                routing.AddTopology(new FileTopology("crm", $"Data Source={Path.Combine(directory, "crm.db")}"));
                routing.AddTopology(new FileTopology("billing", $"Data Source={Path.Combine(directory, "billing.db")}"));
            }));

            var act = () => context.CreateBatchBuilder()
                .AddQuery(context.From<CrmRow>().Select(row => row.Name))
                .AddQuery(context.From<BillingRow>().Select(row => row.Name))
                .AcrossBuckets([new("3")])
                .Execute();

            FluentActions.Invoking(act).Should().Throw<NotSupportedException>().WithMessage("*stay on one connection*");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }


    private static (ShardTopology Topology, int Third, string Left, string Right) BuildTwoShardTopology(
        string directory, out string left, out string right)
    {
        left = $"Data Source={Path.Combine(directory, "left.db")};Pooling=False";
        right = $"Data Source={Path.Combine(directory, "right.db")};Pooling=False";
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("left", left);
        var third = -1;
        for (var i = 0; i < 128; i++)
        {
            var rightName = $"right-{i}";
            topology.AddShard(rightName, right);
            third = Enumerable.Range(0, 8).FirstOrDefault(bucket =>
                topology.Ring.GetShard(bucket) != topology.Ring.GetShard(3), -1);
            if (topology.Ring.GetShard(3) == topology.Ring.GetShard(5) && third >= 0)
                break;
            topology.RemoveShard(rightName);
        }
        third.Should().BeInRange(0, 7);
        topology.Ring.GetShard(3).Should().Be(topology.Ring.GetShard(5));
        topology.Ring.GetShard(third).Should().NotBe(topology.Ring.GetShard(3));
        return (topology, third, left, right);
    }

    private static void Seed(string connectionString, IReadOnlyList<int> buckets, bool withAudit)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        if (withAudit)
        {
            command.CommandText = "CREATE TABLE audit (Event INTEGER)";
            command.ExecuteNonQuery();
        }
        foreach (var bucket in buckets)
        {
            command.CommandText = $"CREATE TABLE SeedStream_{bucket} (Tenant TEXT, Value INTEGER);"
                + $"INSERT INTO SeedStream_{bucket} VALUES ('bucket', {bucket * 100 + 1});";
            command.ExecuteNonQuery();
        }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class SeedStream
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    [SqlTable("Seed")]
    private sealed class PlainSeed
    {
        public int Value { get; set; }
    }

    private sealed class Observation(string slowConnection) : IDisposable
    {
        private readonly Barrier _inSql = new(2);
        private readonly ManualResetEventSlim _fastLastStatement = new(false);
        public ConcurrentDictionary<bool, (long First, long Last)> Events { get; } = new();

        public DbConnection Connect(string? connectionString)
        {
            var slow = connectionString == slowConnection;
            var connection = new SqliteConnection(connectionString);
            connection.CreateFunction("batch_enter", () =>
            {
                if (Events.TryAdd(slow, (Stopwatch.GetTimestamp(), 0)))
                {
                    if (!_inSql.SignalAndWait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("Both connections must enter SQLite execution.");
                    if (slow && !_fastLastStatement.Wait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("The later variant must reach its final SQLite statement.");
                }
                return 1;
            });
            connection.CreateFunction("batch_leave", () =>
            {
                var first = Events[slow].First;
                Events[slow] = (first, Stopwatch.GetTimestamp());
                if (!slow)
                    _fastLastStatement.Set();
                return 2;
            });
            return connection;
        }

        public void Dispose()
        {
            _inSql.Dispose();
            _fastLastStatement.Dispose();
        }
    }

    private sealed class ObservedContext(DataContextBuilder builder, Observation observation) : SqliteDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString) => observation.Connect(connectionString);
    }

    private sealed class ObservedConnection() : SqliteConnection("Data Source=:memory:")
    {
        internal List<string> Executions { get; } = new();

        protected override DbCommand CreateDbCommand() => new ObservedCommand(this);

        private sealed class ObservedCommand(ObservedConnection owner) : SqliteCommand(null, owner)
        {
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
            {
                owner.Executions.Add(CommandText);
                return base.ExecuteDbDataReader(behavior);
            }

            public override int ExecuteNonQuery()
            {
                owner.Executions.Add(CommandText);
                return base.ExecuteNonQuery();
            }
        }
    }

    private sealed class FileTopology(string name, string connectionString) : IHostTopology
    {
        public string Name => name;

        public bool TryGetHost(in TopologyContext context, out HostTarget host)
        {
            host = new HostTarget("only", connectionString);
            return true;
        }
    }

    [RouteTo("crm")]
    private sealed class CrmRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    [RouteTo("billing")]
    private sealed class BillingRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
