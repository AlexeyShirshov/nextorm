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

public sealed class ParallelVariantBatchSqliteTests(ITestOutputHelper output)
{
    [Fact]
    public void OneBatchPerConnectionOverlapsAndResultsRetainInputOrder()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nextorm-variant-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var left = $"Data Source={Path.Combine(directory, "left.db")};Pooling=False";
        var right = $"Data Source={Path.Combine(directory, "right.db")};Pooling=False";
        try
        {
            var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
            topology.AddShard("left", left);
            var rightName = "";
            var third = -1;
            for (var i = 0; i < 128; i++)
            {
                rightName = $"right-{i}";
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
            var slow = topology.GetConnectionString(topology.Ring.GetShard(3));
            var fast = topology.GetConnectionString(topology.Ring.GetShard(third));
            Seed(slow, [3, 5]);
            Seed(fast, [third]);

            using var observation = new Observation(slow);
            var builder = new DataContextBuilder().UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
            using var context = new ObservedContext(builder, observation);
            const string firstRaw = "INSERT INTO audit VALUES (batch_enter())";
            const string lastRaw = "INSERT INTO audit VALUES (batch_leave())";
            const string table = "work";
            var last = third.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var result = context.ExecuteVariantBatch([new("3"), new("5"), new(last)], scope =>
            {
                var bucket = int.Parse(scope.Variant.Key!, System.Globalization.CultureInfo.InvariantCulture);
                var seed = bucket * 100 + 1;
                scope.Create(table, scope.From<ShardSeed>().Where(row => row.Value == seed).Select(row => row));
                scope.Raw(firstRaw);
                scope.Update<ShardSeed, int>(table, row => row.Value, seed + 10, row => row.Value == seed);
                scope.Read<ShardSeed, int>(table, row => row.Value);
                scope.Drop(table);
                scope.Raw(lastRaw);
            });

            result.Read<int>().Should().Equal(311);
            result.Read<int>().Should().Equal(511);
            result.Read<int>().Should().Equal(third * 100 + 11);
            var calls = observation.Calls.ToArray();
            calls.Should().HaveCount(2).And.OnlyContain(call => call.Kind == "reader");
            calls.Select(call => call.Connection).Distinct(ReferenceEqualityComparer.Instance).Should().HaveCount(2);
            foreach (var call in calls)
            {
                var statements = call.Sql.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var variants = call.Slow ? 2 : 1;
                statements.Should().HaveCount(6 * variants);
                for (var i = 0; i < variants; i++)
                {
                    statements[6 * i].Should().StartWith("create temporary table");
                    statements[6 * i + 1].Should().Be(firstRaw);
                    statements[6 * i + 2].Should().StartWith("update ");
                    statements[6 * i + 3].Should().StartWith("select ");
                    statements[6 * i + 4].Should().StartWith("drop ");
                    statements[6 * i + 5].Should().Be(lastRaw);
                }
            }
            var slowSql = observation.Events[true];
            var fastSql = observation.Events[false];
            var overlap = Math.Min(slowSql.Last, fastSql.Last) - Math.Max(slowSql.First, fastSql.First);
            overlap.Should().BePositive();
            fastSql.Last.Should().BeLessThan(slowSql.Last);
            Audit(slow).Should().Be("1,2,1,2");
            Audit(fast).Should().Be("1,2");
            output.WriteLine($"buckets=3,5,{third}; connections=2 reader=2 nonquery=0 scalar=0; " +
                $"slow_sql_ticks=[{slowSql.First},{slowSql.Last}]; fast_sql_ticks=[{fastSql.First},{fastSql.Last}]; " +
                $"overlap_ticks={overlap}; frequency={Stopwatch.Frequency}");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static void Seed(string connectionString, IReadOnlyList<int> buckets)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE audit (Event INTEGER)";
        command.ExecuteNonQuery();
        foreach (var bucket in buckets)
        {
            command.CommandText = $"CREATE TABLE ShardSeed_{bucket} (Tenant TEXT, Value INTEGER);"
                + $"INSERT INTO ShardSeed_{bucket} VALUES ('bucket', {bucket * 100 + 1});";
            command.ExecuteNonQuery();
        }
    }

    private static object? Audit(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(Event) FROM (SELECT Event FROM audit ORDER BY rowid)";
        return command.ExecuteScalar();
    }

    [ShardKey(nameof(Tenant))]
    private sealed class ShardSeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    private sealed record Execution(DbConnection? Connection, bool Slow, string Kind, string Sql);

    private sealed class Observation(string slowConnection) : IDisposable
    {
        private readonly Barrier _inSql = new(2);
        private readonly ManualResetEventSlim _fastLastStatement = new(false);
        public ConcurrentQueue<Execution> Calls { get; } = new();
        public ConcurrentDictionary<bool, (long First, long Last)> Events { get; } = new();

        public DbConnection Connect(string? connectionString)
        {
            var slow = connectionString == slowConnection;
            var connection = new ObservedConnection(connectionString, slow, Calls);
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

    private sealed class ObservedConnection(string? connectionString, bool slow, ConcurrentQueue<Execution> calls)
        : SqliteConnection(connectionString)
    {
        protected override DbCommand CreateDbCommand() => new ObservedCommand(this, slow, calls);

        private sealed class ObservedCommand(ObservedConnection owner, bool slow, ConcurrentQueue<Execution> calls)
            : SqliteCommand(null, owner)
        {
            private int _depth;
            protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) =>
                Observe("reader", () => base.ExecuteDbDataReader(behavior));
            public override int ExecuteNonQuery() => Observe("nonquery", base.ExecuteNonQuery);
            public override object? ExecuteScalar() => Observe("scalar", base.ExecuteScalar);

            private T Observe<T>(string kind, Func<T> exec)
            {
                if (_depth++ == 0)
                    calls.Enqueue(new(Connection, slow, kind, CommandText));
                try
                {
                    return exec();
                }
                finally
                {
                    _depth--;
                }
            }
        }
    }
}
