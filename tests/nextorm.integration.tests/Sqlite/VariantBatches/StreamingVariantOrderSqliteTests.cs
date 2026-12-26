using System.Collections.Concurrent;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

public sealed class StreamingVariantOrderSqliteTests
{
    [Fact]
    public async Task NonAdjacentGroupsYieldInputOrderEvenWhenMiddleGroupFinishesSqlFirst()
    {
        using var topology = new TwoConnections(seedMiddle: true);
        using var middleFinishedSql = new ManualResetEventSlim();
        var sqlOrder = new ConcurrentQueue<string>();
        using var context = topology.Open((connection, first) =>
        {
            connection.CreateFunction("mark_final_step", () =>
            {
                if (first && !middleFinishedSql.Wait(TimeSpan.FromSeconds(15)))
                    throw new TimeoutException("Group B must execute its final SQL step before group A finishes.");
                sqlOrder.Enqueue(first ? "A" : "B");
                if (!first)
                    middleFinishedSql.Set();
                return 1;
            });
        });
        var unbound = () => Declare(context);
        unbound.Should().Throw<InvalidOperationException>().WithMessage("*is sharded*before building the query*");
        var batch = Declare(context, context.From<ShardSeed>(new MappingVariant("3")))
            .Raw("INSERT INTO audit VALUES (mark_final_step())");

        var values = new List<int>();
        await foreach (var result in batch.AcrossBuckets([new("3"), new("5"), new("7")])
            .AsAsyncEnumerable(TestContext.Current.CancellationToken))
            values.Add(result.Read<int>().Single());

        sqlOrder.Should().Equal("B", "A", "A");
        values.Should().Equal(3, 5, 7);
    }

    [Fact]
    public async Task NonAdjacentGroupsThrowAtFailedMiddleVariantBeforeYieldingLaterVariantFromFirstGroup()
    {
        using var topology = new TwoConnections(seedMiddle: false);
        using var context = topology.Open();
        var batch = Declare(context, context.From<ShardSeed>(new MappingVariant("3")))
            .AcrossBuckets([new("3"), new("5"), new("7")]);
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var stream = batch.AsAsyncEnumerable(cancellationToken).GetAsyncEnumerator(cancellationToken);

        (await stream.MoveNextAsync()).Should().BeTrue();
        stream.Current.Read<int>().Should().Equal(3);
        var next = async () => { await stream.MoveNextAsync(); };
        await next.Should().ThrowAsync<SqliteException>().WithMessage("*no such table*ShardSeed_5*");
    }

    [Fact]
    public async Task OneUnscopedDeclarationHasSameResultsAndEffectsInBufferedStreamingAndPreparedModes()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE ShardSeed (Tenant TEXT, Value INTEGER);"
            + "INSERT INTO ShardSeed VALUES ('tenant', 9); CREATE TABLE audit (Event INTEGER);";
        command.ExecuteNonQuery();
        using var context = new SqliteDataContext(connection, new DataContextBuilder());
        var declaration = Declare(context).Raw("INSERT INTO audit VALUES (19)");

        declaration.Execute().Read<int>().Should().Equal(9);
        VerifyEffect();
        (await declaration.ExecuteAsync(TestContext.Current.CancellationToken)).Read<int>().Should().Equal(9);
        VerifyEffect();
        var streamed = new List<int>();
        await foreach (var result in declaration.AsAsyncEnumerable(TestContext.Current.CancellationToken))
            streamed.Add(result.Read<int>().Single());
        streamed.Should().Equal(9);
        VerifyEffect();
        var prepared = declaration.Prepare();
        prepared.Execute().Read<int>().Should().Equal(9);
        VerifyEffect();
        prepared.Execute().Read<int>().Should().Equal(9);
        VerifyEffect();

        void VerifyEffect()
        {
            command.CommandText = "SELECT group_concat(Event) FROM audit";
            command.ExecuteScalar().Should().Be("19");
            command.CommandText = "DELETE FROM audit";
            command.ExecuteNonQuery();
        }
    }

    private static BatchBuilder Declare(SqliteDataContext context, EntityBuilder<ShardSeed>? source = null) => context.CreateBatchBuilder()
        .CreateTempTable("work", (source ?? context.From<ShardSeed>()).Select(row => row))
        .AddQuery(context.From("work").Select(row => row.GetInt32("Value")))
        .Raw("DROP TABLE IF EXISTS work");

    [ShardKey(nameof(Tenant))]
    private sealed class ShardSeed
    {
        public string Tenant { get; set; } = "";
        public int Value { get; set; }
    }

    private sealed class TwoConnections : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"nextorm-stream-{Guid.NewGuid():N}");
        private readonly ShardTopology _topology = new(8, BucketPlacementMode.TableSuffix);
        private readonly string _first;

        public TwoConnections(bool seedMiddle)
        {
            Directory.CreateDirectory(_directory);
            try
            {
                var left = $"Data Source={Path.Combine(_directory, "left.db")};Pooling=False";
                var right = $"Data Source={Path.Combine(_directory, "right.db")};Pooling=False";
                _topology.AddShard("left", left);
                for (var i = 0; i < 128; i++)
                {
                    var name = $"right-{i}";
                    _topology.AddShard(name, right);
                    var first = _topology.Ring.GetShard(3);
                    var middle = _topology.Ring.GetShard(5);
                    if (first == _topology.Ring.GetShard(7) && first != middle)
                    {
                        _first = _topology.GetConnectionString(first);
                        Seed(_first, [3, 7]);
                        Seed(_topology.GetConnectionString(middle), seedMiddle ? [5] : []);
                        return;
                    }
                    _topology.RemoveShard(name);
                }
                throw new InvalidOperationException("No topology matched A/B/A for buckets 3/5/7.");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public SqliteDataContext Open(Action<SqliteConnection, bool>? configure = null) =>
            new TopologyContext(new DataContextBuilder().UseSharding(_topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")), _first, configure);

        private static void Seed(string connectionString, int[] buckets)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE audit (Event INTEGER)";
            command.ExecuteNonQuery();
            foreach (var bucket in buckets)
            {
                command.CommandText = $"CREATE TABLE ShardSeed_{bucket} (Tenant TEXT, Value INTEGER);"
                    + $"INSERT INTO ShardSeed_{bucket} VALUES ('tenant', {bucket});";
                command.ExecuteNonQuery();
            }
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }

    private sealed class TopologyContext(DataContextBuilder builder, string first,
        Action<SqliteConnection, bool>? configure) : SqliteDataContext(builder)
    {
        protected override DbConnection CreateDbConnection(string? connectionString)
        {
            var connection = new SqliteConnection(connectionString);
            configure?.Invoke(connection, connectionString == first);
            return connection;
        }
    }
}
