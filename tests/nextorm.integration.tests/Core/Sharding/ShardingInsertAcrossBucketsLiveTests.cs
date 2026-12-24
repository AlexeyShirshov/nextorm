using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live mixed-bucket insert over one SQLite file per shard: one typed call must write every row into
/// the table of the bucket its shard key selects, on the file of the shard that owns that bucket.
/// </summary>
[Collection("Sqlite")]
public sealed class ShardingInsertAcrossBucketsLiveTests : IDisposable
{
    private const int BucketCount = 8;
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "nextorm-sharding-insert-live-" + Guid.NewGuid().ToString("N"));

    public ShardingInsertAcrossBucketsLiveTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void InsertAcrossBuckets_ShouldInsertEveryRowOnceIntoItsOwnBucket()
    {
        var topology = CreateTopology();
        var recorder = new InsertSqlRecorder();
        using var context = CreateContext(topology, recorder);
        Seed(topology);

        var sameShardBuckets = FindTwoBucketsOfShard(topology, "shard-1");
        var shard2 = FindTenant(topology, "shard-2");
        var shard3 = FindTenant(topology, "shard-3");
        var rows = new[]
        {
            new ShardedRow { Id = 1, Tenant = sameShardBuckets[0].Tenant, Name = "same-shard-a" },
            new ShardedRow { Id = 2, Tenant = shard2.Tenant, Name = "shard-2" },
            new ShardedRow { Id = 3, Tenant = sameShardBuckets[1].Tenant, Name = "same-shard-b" },
            new ShardedRow { Id = 4, Tenant = sameShardBuckets[0].Tenant, Name = "same-shard-a-2" },
            new ShardedRow { Id = 5, Tenant = shard3.Tenant, Name = "shard-3" },
        };

        var inserted = context.CreateInsertBuilder<ShardedRow>().ValuesAcrossBuckets(rows).InsertAcrossBuckets();

        inserted.Should().Be(rows.Length);

        // One INSERT statement per bucket, never one per row and never one per shard.
        var expectedBuckets = new[] { sameShardBuckets[0].Bucket, sameShardBuckets[1].Bucket, shard2.Bucket, shard3.Bucket };
        recorder.Buckets.Should().BeEquivalentTo(expectedBuckets);

        // Every row landed exactly once, in its own bucket table on the owning shard's file.
        CountRows(topology, "shard-1", $"SELECT COUNT(*) FROM ShardedRow_{sameShardBuckets[0].Bucket}").Should().Be(2L);
        CountRows(topology, "shard-1", $"SELECT COUNT(*) FROM ShardedRow_{sameShardBuckets[1].Bucket}").Should().Be(1L);
        CountRows(topology, "shard-2", $"SELECT COUNT(*) FROM ShardedRow_{shard2.Bucket}").Should().Be(1L);
        CountRows(topology, "shard-3", $"SELECT COUNT(*) FROM ShardedRow_{shard3.Bucket}").Should().Be(1L);

        var sameShardTenant = sameShardBuckets[0].Tenant;
        var shard3Tenant = shard3.Tenant;
        context.From<ShardedRow>().WithShardKey(sameShardTenant)
            .Select(row => row.Name).ToList().Should().BeEquivalentTo("same-shard-a", "same-shard-a-2");
        context.From<ShardedRow>().WithShardKey(shard3Tenant)
            .Select(row => row.Name).ToList().Should().Equal("shard-3");
    }

    [Fact]
    public async Task InsertAcrossBucketsAsync_ShouldInsertEveryRowOnceIntoItsOwnBucket()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        Seed(topology);

        var shard1 = FindTenant(topology, "shard-1");
        var shard2 = FindTenant(topology, "shard-2");
        var rows = new[]
        {
            new ShardedRow { Id = 1, Tenant = shard1.Tenant, Name = "async-1" },
            new ShardedRow { Id = 2, Tenant = shard2.Tenant, Name = "async-2" },
            new ShardedRow { Id = 3, Tenant = shard1.Tenant, Name = "async-3" },
        };

        var inserted = await context.CreateInsertBuilder<ShardedRow>().ValuesAcrossBuckets(rows)
            .InsertAcrossBucketsAsync(parallelism: 2, TestContext.Current.CancellationToken);

        inserted.Should().Be(rows.Length);
        CountRows(topology, "shard-1", $"SELECT COUNT(*) FROM ShardedRow_{shard1.Bucket}").Should().Be(2L);
        CountRows(topology, "shard-2", $"SELECT COUNT(*) FROM ShardedRow_{shard2.Bucket}").Should().Be(1L);
    }

    [Fact]
    public void InsertAcrossBuckets_WithParallelismTwo_ShouldOverlapAcrossShardsWithinTheLimit()
    {
        var topology = CreateTopology();
        var probe = new ShardBarrierProbe(topology);
        using var context = CreateContext(topology, probe);
        Seed(topology);

        var rows = topology.ShardIds
            .Select((shardId, index) =>
            {
                var (tenant, _) = FindTenant(topology, shardId);
                return new ShardedRow { Id = index + 1, Tenant = tenant, Name = $"barrier-{shardId}" };
            })
            .ToArray();

        var inserted = context.CreateInsertBuilder<ShardedRow>().ValuesAcrossBuckets(rows)
            .InsertAcrossBuckets(parallelism: 2);

        inserted.Should().Be(rows.Length);
        probe.TimedOut.Should().BeFalse("inserts on different shards overlap at the provider command boundary");
        probe.MaxDistinctShards.Should().BeLessThanOrEqualTo(2, "the parallelism limit bounds active shards");
        probe.MaxDistinctShards.Should().Be(2);
    }

    [Fact]
    public void InsertAcrossBuckets_WhenOneBucketFails_ShouldAttemptOtherShardsAndPropagate()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        Seed(topology);

        var failing = FindTenant(topology, "shard-1");
        var surviving = FindTenant(topology, "shard-2");
        context.CreateInsertBuilder<ShardedRow>()
            .Values(new ShardedRow { Id = 1, Tenant = failing.Tenant, Name = "already-there" }).Insert();

        var rows = new[]
        {
            new ShardedRow { Id = 1, Tenant = failing.Tenant, Name = "duplicate" },
            new ShardedRow { Id = 2, Tenant = surviving.Tenant, Name = "survivor" },
        };

        FluentActions.Invoking(() => context.CreateInsertBuilder<ShardedRow>().ValuesAcrossBuckets(rows).InsertAcrossBuckets())
            .Should().Throw<DbException>();

        // No cross-shard atomicity: the other shard's bucket was still attempted and written.
        CountRows(topology, "shard-2", $"SELECT COUNT(*) FROM ShardedRow_{surviving.Bucket}").Should().Be(1L);
        CountRows(topology, "shard-1", $"SELECT COUNT(*) FROM ShardedRow_{failing.Bucket}").Should().Be(1L);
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

    private static SqliteDataContext CreateContext(ShardTopology topology, IQueryInterceptor? interceptor = null)
    {
        var builder = new DataContextBuilder()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
        if (interceptor is not null)
            builder.AddInterceptor(interceptor);

        var context = new SqliteDataContext(builder);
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

    private static (string Tenant, int Bucket) FindTenant(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        for (var index = 0; index < 10_000; index++)
        {
            var tenant = $"tenant-{index}";
            var scope = router.ResolveShard(typeof(ShardedRow), [tenant]);
            var bucket = int.Parse(scope.Key!, CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                return (tenant, bucket);
        }

        throw new InvalidOperationException($"No tenant mapped to shard '{desiredShard}'.");
    }

    private static (string Tenant, int Bucket)[] FindTwoBucketsOfShard(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        var byBucket = new Dictionary<int, string>();
        for (var index = 0; index < 10_000 && byBucket.Count < 2; index++)
        {
            var tenant = $"tenant-{index}";
            var scope = router.ResolveShard(typeof(ShardedRow), [tenant]);
            var bucket = int.Parse(scope.Key!, CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                byBucket.TryAdd(bucket, tenant);
        }

        byBucket.Count.Should().Be(2, "the test shard needs two buckets");
        return [.. byBucket.OrderBy(static pair => pair.Key).Select(pair => (pair.Value, pair.Key))];
    }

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
                    $"CREATE TABLE ShardedRow_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL);");
                command.ExecuteNonQuery();
            }
        }
    }

    private static object? CountRows(ShardTopology topology, string shardId, string sql)
    {
        using var context = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand(sql);
        return command.ExecuteScalar();
    }

    /// <summary>Records the bucket of every INSERT statement that reaches the provider.</summary>
    private sealed class InsertSqlRecorder : IQueryInterceptor
    {
        private static readonly Regex BucketPattern = new(@"ShardedRow_(\d+)", RegexOptions.CultureInvariant);
        private readonly ConcurrentQueue<int> _buckets = [];

        public IReadOnlyList<int> Buckets => [.. _buckets];

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            var sql = command.CommandText;
            if (sql is null || !sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
                return;

            var match = BucketPattern.Match(sql);
            if (match.Success && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var bucket))
                _buckets.Enqueue(bucket);
        }
    }

    /// <summary>
    /// Holds each INSERT at the provider command boundary until inserts on two distinct shards are
    /// active at once, recording the peak number of distinct active shards. A timeout is recorded,
    /// never thrown, so a serialized schedule fails the assertion instead of hanging the suite.
    /// </summary>
    private sealed class ShardBarrierProbe(ShardTopology topology) : IQueryInterceptor
    {
        private static readonly Regex BucketPattern = new(@"ShardedRow_(\d+)", RegexOptions.CultureInvariant);
        private readonly ShardRouter _router = new(topology);
        private readonly object _gate = new();
        private readonly Dictionary<string, int> _activePerShard = new(StringComparer.Ordinal);
        private readonly ManualResetEventSlim _twoShards = new(false);
        private int _maxDistinctShards;
        private int _timedOut;

        public int MaxDistinctShards
        {
            get { lock (_gate) return _maxDistinctShards; }
        }

        public bool TimedOut => Volatile.Read(ref _timedOut) != 0;

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            if (!TryResolveShard(command.CommandText, out var shardId))
                return;

            lock (_gate)
            {
                _activePerShard.TryGetValue(shardId, out var current);
                _activePerShard[shardId] = ++current;
                var distinct = _activePerShard.Count(static pair => pair.Value > 0);
                _maxDistinctShards = Math.Max(_maxDistinctShards, distinct);
                if (distinct >= 2)
                    _twoShards.Set();
            }

            if (!_twoShards.Wait(TimeSpan.FromSeconds(10)))
                Interlocked.Exchange(ref _timedOut, 1);
        }

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => Release(command.CommandText);

        public void CommandFailed(CommandEventData eventData, DbCommand command, Exception exception)
            => Release(command.CommandText);

        private void Release(string? sql)
        {
            if (!TryResolveShard(sql, out var shardId))
                return;

            lock (_gate)
            {
                if (_activePerShard.TryGetValue(shardId, out var current) && current > 0)
                    _activePerShard[shardId] = current - 1;
            }
        }

        private bool TryResolveShard(string? sql, out string shardId)
        {
            shardId = string.Empty;
            if (sql is null || !sql.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
                return false;

            var match = BucketPattern.Match(sql);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var bucket))
                return false;

            shardId = _router.GetShard(bucket);
            return true;
        }
    }
}
