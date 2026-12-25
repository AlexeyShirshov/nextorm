using System.Globalization;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live typed-UPDATE fan-out across buckets (issue #637) over one database file per shard.
/// SQLite stands in for the servers, so a routed update must reach the file its bucket belongs
/// to; row state is verified with raw SQL on each shard file.
/// </summary>
[Collection("Sqlite")]
public sealed class ShardUpdateLiveTests : IDisposable
{
    private const int BucketCount = 8;
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "nextorm-sharding-update-live-" + Guid.NewGuid().ToString("N"));

    public ShardUpdateLiveTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void UpdateAcrossBuckets_ShouldUpdateEveryBucketOnItsOwnShard()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        Seed(topology);

        var counts = context.CreateUpdateBuilder<ShardedRow>()
            .Set(row => row.Name, "updated")
            .Where(row => row.Name == "old")
            .AcrossBuckets()
            .Update();

        counts.Should().Equal([1, 1, 1, 1, 1, 1, 1, 1], "one matching row per bucket");
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            CountRows(topology, bucket, $"SELECT COUNT(*) FROM ShardedRow_{bucket} WHERE Name = 'updated'")
                .Should().Be(1L, $"bucket {bucket} updated in its own shard file");
            CountRows(topology, bucket, $"SELECT COUNT(*) FROM ShardedRow_{bucket} WHERE Name = 'keep'")
                .Should().Be(1L, $"bucket {bucket} control row outside the predicate untouched");
        }
    }

    [Fact]
    public async Task UpdateAcrossSelectedBuckets_ShouldLeaveUnselectedBucketsUntouched()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        Seed(topology);
        var selected = new[] { 1, 6 };

        var counts = await context.From<ShardedRow>().AcrossBuckets(selected, parallelism: 1)
            .CreateUpdateBuilder<ShardedRow>()
            .Set(row => row.Name, "selected")
            .Where(row => row.Id == 1)
            .UpdateAsync(TestContext.Current.CancellationToken);

        counts.Should().Equal([1, 1], "one matching row in each selected bucket, in the supplied order");
        foreach (var bucket in selected)
        {
            CountRows(topology, bucket, $"SELECT COUNT(*) FROM ShardedRow_{bucket} WHERE Name = 'selected'")
                .Should().Be(1L, $"selected bucket {bucket} updated");
            CountRows(topology, bucket, $"SELECT COUNT(*) FROM ShardedRow_{bucket} WHERE Name = 'old'")
                .Should().Be(0L);
        }

        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            if (selected.Contains(bucket))
                continue;

            CountRows(topology, bucket, $"SELECT COUNT(*) FROM ShardedRow_{bucket} WHERE Name = 'old'")
                .Should().Be(1L, $"unselected bucket {bucket} untouched");
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A pooled handle may still hold a file on this platform; the OS temp cleaner owns the rest.
        }
    }

    private static SqliteDataContext CreateContext(ShardTopology topology)
    {
        var context = new SqliteDataContext(new DataContextBuilder()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")));
        context.EnsureConnectionOpen();
        return context;
    }

    private ShardTopology CreateTopology()
    {
        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        for (var shard = 1; shard <= 3; shard++)
            topology.AddShard($"shard-{shard}", ConnectionString($"shard-{shard}"));
        return topology;
    }

    private string ConnectionString(string shardId) => $"Data Source={Path.Combine(_directory, shardId + ".db")}";

    private void Seed(ShardTopology topology)
    {
        var router = new ShardRouter(topology);
        foreach (var shardId in topology.ShardIds)
        {
            using var context = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
            context.EnsureConnectionOpen();
            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                if (router.GetShard(bucket) != shardId)
                    continue;

                using var command = context.CreateCommand(
                    $"DROP TABLE IF EXISTS ShardedRow_{bucket}; " +
                    $"CREATE TABLE ShardedRow_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL); " +
                    $"INSERT INTO ShardedRow_{bucket} (Id, Tenant, Name) VALUES (1, 't-{bucket.ToString(CultureInfo.InvariantCulture)}', 'old'), (2, 't-{bucket.ToString(CultureInfo.InvariantCulture)}', 'keep');");
                command.ExecuteNonQuery();
            }
        }
    }

    private static long CountRows(ShardTopology topology, int bucket, string sql)
    {
        var shardId = new ShardRouter(topology).GetShard(bucket);
        using var context = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand(sql);
        return (long)command.ExecuteScalar()!;
    }
}
