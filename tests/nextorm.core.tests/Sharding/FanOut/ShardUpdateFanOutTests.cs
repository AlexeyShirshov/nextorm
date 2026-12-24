using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests.Sharding.FanOut;

/// <summary>
/// Issue #637: one typed <c>UPDATE</c> defined once and executed across all or selected buckets,
/// keeping each bucket's own mapping and applicable filters, with parallelism bounded across
/// physical shards. Two SQLite files per test stand in for servers; bucket tables follow the
/// table-suffix placement (<c>ShardUpdateRow_{bucket}</c>).
/// </summary>
public sealed class ShardUpdateFanOutTests : IDisposable
{
    private const int BucketCount = 8;
    private static readonly TimeSpan FakeServerLatency = TimeSpan.FromMilliseconds(25);
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "nextorm-sharding-update-fanout-" + Guid.NewGuid().ToString("N"));

    public ShardUpdateFanOutTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void UpdateFanOut_AllBuckets_ShouldUpdateOnlyMatchingRowsInEveryBucket()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        SeedUpdateRows(topology);

        var counts = context.CreateUpdateBuilder<ShardUpdateRow>()
            .Set(row => row.Name, "updated")
            .Where(row => row.Name == "old")
            .AcrossBuckets()
            .Update();

        counts.Should().Equal([1, 1, 1, 1, 1, 1, 1, 1], "one matching row per bucket");
        for (var bucket = 0; bucket < BucketCount; bucket++)
        {
            CountNames(topology, bucket, "updated").Should().Be(1L, $"bucket {bucket} row updated in its own table");
            CountNames(topology, bucket, "keep").Should().Be(1L, $"bucket {bucket} row outside the predicate untouched");
        }
    }

    [Fact]
    public async Task UpdateFanOut_SelectedBuckets_ShouldRespectSelectionAndOrder()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        SeedUpdateRows(topology, extraOldRowsInBucket: 7);

        // The shape reported in #637: start the fan-out, then define the typed update on it.
        var counts = await context.From<ShardUpdateRow>().AcrossBuckets([7, 3], parallelism: 1)
            .CreateUpdateBuilder<ShardUpdateRow>()
            .Set(row => row.Name, "selected")
            .Where(row => row.Name == "old")
            .UpdateAsync(TestContext.Current.CancellationToken);

        counts.Should().Equal([2, 1], "results follow the supplied bucket order [7, 3]");
        CountNames(topology, 7, "selected").Should().Be(2L);
        CountNames(topology, 3, "selected").Should().Be(1L);
        CountNames(topology, 0, "selected").Should().Be(0L, "unselected buckets are untouched");
        CountNames(topology, 0, "old").Should().Be(1L, "unselected bucket keeps its matching row");
    }

    [Fact]
    public void UpdateFanOut_ShouldPreserveGlobalFilters_AndHonorIgnoreFilters()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);
        // First touch of this entity type registers its global filter for the process.
        _ = context.From<FilteredShardUpdateRow>(builder => builder.HasQueryFilter(row => row.Archived == 0));
        SeedFilteredRows(topology);
        var buckets = new[] { 1, 2 };

        var filtered = context.CreateUpdateBuilder<FilteredShardUpdateRow>()
            .Set(row => row.Name, "visible")
            .Where(row => row.Name == "old")
            .AcrossBuckets(buckets, parallelism: 1)
            .Update();

        filtered.Should().Equal([1, 1], "the global filter keeps archived rows out of every bucket");
        foreach (var bucket in buckets)
        {
            CountFilteredNames(topology, bucket, "visible").Should().Be(1L);
            CountFilteredNames(topology, bucket, "old").Should().Be(1L, "archived row untouched while the filter applies");
        }

        var unfiltered = context.CreateUpdateBuilder<FilteredShardUpdateRow>()
            .IgnoreFilters()
            .Set(row => row.Name, "visible")
            .Where(row => row.Name == "old")
            .AcrossBuckets(buckets, parallelism: 1)
            .Update();

        unfiltered.Should().Equal([1, 1], "IgnoreFilters reaches the archived row in every bucket");
        foreach (var bucket in buckets)
            CountFilteredNames(topology, bucket, "old").Should().Be(0L);
    }

    [Fact]
    public void UpdateFanOut_ToSql_ShouldRenderOneStatementPerBucketTable()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);

        var sql = context.CreateUpdateBuilder<ShardUpdateRow>()
            .Set(row => row.Name, "x")
            .Where(row => row.Id == 1)
            .AcrossBuckets([3, 5], parallelism: null)
            .ToSql();

        sql.Should().HaveCount(2);
        sql[0].Should().Contain("ShardUpdateRow_3");
        sql[1].Should().Contain("ShardUpdateRow_5");
    }

    [Fact]
    public void UpdateFanOut_ShouldRunDifferentShardsInParallel()
    {
        var topology = CreateTopology();
        var probe = new ConcurrencyProbe(topology);
        using var context = CreateContext(topology, probe);
        SeedUpdateRows(topology);

        _ = context.CreateUpdateBuilder<ShardUpdateRow>()
            .Set(row => row.Name, "parallel")
            .Where(row => row.Name == "old")
            .AcrossBuckets()
            .Update();

        probe.MaxOverall.Should().BeGreaterThan(1, "different shards execute updates at the same time");
        probe.MaxOverall.Should().BeLessThanOrEqualTo(topology.ShardIds.Count);
        probe.MaxPerShard.Values.Should().OnlyContain(max => max == 1,
            "buckets that share a shard run sequentially on that shard's connection");
    }

    [Fact]
    public void UpdateFanOut_WithParallelismOne_ShouldSerializeAcrossShards()
    {
        var topology = CreateTopology();
        var probe = new ConcurrencyProbe(topology);
        using var context = CreateContext(topology, probe);
        SeedUpdateRows(topology);

        _ = context.CreateUpdateBuilder<ShardUpdateRow>()
            .Set(row => row.Name, "serial")
            .Where(row => row.Name == "old")
            .AcrossBuckets(parallelism: 1)
            .Update();

        probe.MaxOverall.Should().Be(1, "parallelism 1 serializes the whole fan-out");
    }

    [Fact]
    public void UpdateFanOut_WithoutShardRouter_ShouldThrow()
    {
        using var context = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());

        FluentActions.Invoking(() => context.CreateUpdateBuilder<ShardUpdateRow>()
                .Set(row => row.Name, "x")
                .AcrossBuckets())
            .Should().Throw<InvalidOperationException>().WithMessage("*shard router*");
    }

    [Fact]
    public void UpdateFanOut_WithDuplicateOrOutOfRangeBuckets_ShouldThrow()
    {
        var topology = CreateTopology();
        using var context = CreateContext(topology);

        FluentActions.Invoking(() => context.CreateUpdateBuilder<ShardUpdateRow>()
                .Set(row => row.Name, "x")
                .AcrossBuckets([3, 3], parallelism: null))
            .Should().Throw<ArgumentException>().WithMessage("*distinct buckets*");

        FluentActions.Invoking(() => context.CreateUpdateBuilder<ShardUpdateRow>()
                .Set(row => row.Name, "x")
                .AcrossBuckets([99], parallelism: null))
            .Should().Throw<ArgumentException>().WithMessage("*distinct buckets*");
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

    private ShardTopology CreateTopology()
    {
        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        for (var shard = 1; shard <= 4; shard++)
            topology.AddShard($"shard-{shard}", ConnectionString(shard.ToString(CultureInfo.InvariantCulture)));

        return topology;
    }

    private string ConnectionString(string name) => $"Data Source={Path.Combine(_directory, name + ".db")}";

    private static SqliteDataContext CreateContext(ShardTopology topology, IQueryInterceptor? probe = null)
    {
        var builder = new DataContextBuilder()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:"));
        if (probe is not null)
            builder.AddInterceptor(probe);

        var context = new SqliteDataContext(builder);
        context.EnsureConnectionOpen();
        return context;
    }

    private void SeedUpdateRows(ShardTopology topology, int? extraOldRowsInBucket = null)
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
                    $"DROP TABLE IF EXISTS ShardUpdateRow_{bucket}; " +
                    $"CREATE TABLE ShardUpdateRow_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL); " +
                    $"INSERT INTO ShardUpdateRow_{bucket} (Id, Tenant, Name) VALUES (1, 't', 'old'), (2, 't', 'keep');");
                command.ExecuteNonQuery();
                if (extraOldRowsInBucket == bucket)
                {
                    using var extra = context.CreateCommand(
                        $"INSERT INTO ShardUpdateRow_{bucket} (Id, Tenant, Name) VALUES (3, 't', 'old');");
                    extra.ExecuteNonQuery();
                }
            }
        }
    }

    private void SeedFilteredRows(ShardTopology topology)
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
                    $"DROP TABLE IF EXISTS FilteredShardUpdateRow_{bucket}; " +
                    $"CREATE TABLE FilteredShardUpdateRow_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL, Archived INTEGER NOT NULL); " +
                    $"INSERT INTO FilteredShardUpdateRow_{bucket} (Id, Tenant, Name, Archived) VALUES (1, 't', 'old', 0), (2, 't', 'old', 1);");
                command.ExecuteNonQuery();
            }
        }
    }

    private long CountNames(ShardTopology topology, int bucket, string name)
        => CountOnShard(topology, bucket, $"SELECT COUNT(*) FROM ShardUpdateRow_{bucket} WHERE Name = '{name}'");

    private long CountFilteredNames(ShardTopology topology, int bucket, string name)
        => CountOnShard(topology, bucket, $"SELECT COUNT(*) FROM FilteredShardUpdateRow_{bucket} WHERE Name = '{name}'");

    private long CountOnShard(ShardTopology topology, int bucket, string sql)
    {
        var shardId = new ShardRouter(topology).GetShard(bucket);
        using var context = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand(sql);
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>
    /// Records how many fan-out UPDATE commands execute at the same time per shard and overall; the
    /// latency inside <see cref="IQueryInterceptor.CommandExecuting"/> makes overlap observable.
    /// </summary>
    private sealed class ConcurrencyProbe(ShardTopology topology) : IQueryInterceptor
    {
        private static readonly Regex BucketPattern = new(@"ShardUpdateRow_(\d+)", RegexOptions.CultureInvariant);
        private readonly ShardRouter _router = new(topology);
        private readonly object _gate = new();
        private readonly Dictionary<string, int> _currentPerShard = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _maxPerShard = new(StringComparer.Ordinal);
        private int _current;
        private int _maxOverall;

        public int MaxOverall => Volatile.Read(ref _maxOverall);

        public IReadOnlyDictionary<string, int> MaxPerShard
        {
            get
            {
                lock (_gate)
                    return new Dictionary<string, int>(_maxPerShard, StringComparer.Ordinal);
            }
        }

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            if (!TryResolveShard(command.CommandText, out var shardId))
                return;

            lock (_gate)
            {
                _maxOverall = Math.Max(_maxOverall, ++_current);
                _currentPerShard.TryGetValue(shardId, out var current);
                _currentPerShard[shardId] = ++current;
                _maxPerShard.TryGetValue(shardId, out var max);
                _maxPerShard[shardId] = Math.Max(max, current);
            }

            try
            {
                Thread.Sleep(FakeServerLatency);
            }
            finally
            {
                lock (_gate)
                {
                    _current--;
                    _currentPerShard[shardId]--;
                }
            }
        }

        private bool TryResolveShard(string? sql, out string shardId)
        {
            shardId = string.Empty;
            if (sql is null || !sql.Contains("UPDATE", StringComparison.OrdinalIgnoreCase))
                return false;

            var match = BucketPattern.Match(sql);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var bucket))
                return false;

            shardId = _router.GetShard(bucket);
            return true;
        }
    }

    [ShardKey(nameof(Tenant))]
    private sealed class ShardUpdateRow
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    [ShardKey(nameof(Tenant))]
    private sealed class FilteredShardUpdateRow
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Archived { get; set; }
    }
}
