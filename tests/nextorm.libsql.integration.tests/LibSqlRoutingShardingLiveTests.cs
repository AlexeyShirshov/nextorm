using System.Data.Common;
using System.Globalization;
using System.Threading;
using FluentAssertions;
using NextORM.Core;
using Turso;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// Live routed/sharded libSQL evidence (issue #629): topology routing (DRT-001-LIBSQL),
/// <c>WithShardKey</c> point reads/writes (DRT-002-LIBSQL), <c>AcrossBuckets</c> fan-out
/// (DRT-003-LIBSQL), and the pre-SQL guards (629-D1). Two independent sqld endpoints stand in
/// for the two shards; every bucket table exists on both endpoints, so a row readable only on
/// one endpoint proves the statement ran on the configured destination. The endpoints come
/// from <c>NEXTORM_LIBSQL_DIRECT</c> (shard A) and <c>NEXTORM_LIBSQL_SECONDARY</c> (shard B).
/// Each test reseeds its own tables, so reruns start from a known state.
/// </summary>
[CollectionDefinition("LibSql routing live", DisableParallelization = true)]
public sealed class LibSqlRoutingLiveCollection;

[Collection("LibSql routing live")]
public sealed class LibSqlRoutingShardingLiveTests
{
    private const int BucketCount = 8;

    private static string EndpointA => Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_DIRECT")!;
    private static string EndpointB => Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_SECONDARY")!;

    public LibSqlRoutingShardingLiveTests()
    {
        Assert.SkipUnless(
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_DIRECT"))
            && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NEXTORM_LIBSQL_SECONDARY")),
            "Set NEXTORM_LIBSQL_DIRECT and NEXTORM_LIBSQL_SECONDARY to two dedicated sqld endpoints.");
    }

    // DRT-001-LIBSQL: a routed context built from the builder alone reads from the destination
    // its topology selects; the pin makes the destination observable one host at a time.
    [Fact]
    public void TopologyRouting_PinHost_ShouldReadFromThePinnedDestination()
    {
        SeedPool();
        using var context = CreateTopologyContext();

        using (context.PinHost("pool", "host-2"))
        {
            context.From<PoolRow>().Select(row => row.Name).ToList().Should().Equal("pool-b");
        }

        using (context.PinHost("pool", "host-1"))
        {
            context.From<PoolRow>().Select(row => row.Name).ToList().Should().Equal("pool-a");
        }

        // Unpinned round-robin reaches both configured destinations over repeated reads.
        var markers = new List<string>();
        for (var read = 0; read < 6; read++)
            markers.Add(context.From<PoolRow>().Select(row => row.Name).Single());
        markers.Should().OnlyContain(marker => marker == "pool-a" || marker == "pool-b");
        markers.Should().Contain("pool-a").And.Contain("pool-b");
    }

    // DRT-002-LIBSQL: a point write and point reads land on, and read back from, only the
    // endpoint owning the resolved bucket; the other endpoint holds no copy.
    [Fact]
    public void ShardedWritesAndPointReads_ShouldStayInTheResolvedBucket()
    {
        var topology = CreateShardTopology();
        using var context = CreateShardedContext(topology);
        SeedShardTables();

        var (tenantA, bucketA) = FindTenant(topology, "server-a");
        var (tenantB, bucketB) = FindTenant(topology, "server-b");

        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 1, Tenant = tenantA, Name = "on-a" }).Insert().Should().Be(1);
        context.CreateInsertBuilder<ShardRow>()
            .WithShardKey(tenantB)
            .Values(new ShardRow { Id = 2, Tenant = tenantB, Name = "on-b" }).Insert().Should().Be(1);

        CountOn(EndpointA, bucketA).Should().Be(1L);
        CountOn(EndpointA, bucketB).Should().Be(0L);
        CountOn(EndpointB, bucketB).Should().Be(1L);
        CountOn(EndpointB, bucketA).Should().Be(0L);

        context.From<ShardRow>().Where(row => row.Tenant == tenantA).Select(row => row.Name).ToList()
            .Should().Equal("on-a");
        context.From<ShardRow>().WithShardKey(tenantB).Select(row => row.Name).ToList()
            .Should().Equal("on-b");
        context.From<ShardRow>().WithShardKey(tenantA).Select(row => row.Name).ToList()
            .Should().Equal("on-a");
    }

    // DRT-003-LIBSQL: fan-out returns one vector per bucket under the existing semantics, with
    // each bucket's rows read from its owning endpoint.
    [Fact]
    public void AcrossBuckets_ShouldReturnOneVectorPerBucket()
    {
        var topology = CreateShardTopology();
        using var context = CreateShardedContext(topology);
        SeedShardTables();

        var (tenantA, bucketA) = FindTenant(topology, "server-a");
        var (tenantB, bucketB) = FindTenant(topology, "server-b");
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 1, Tenant = tenantA, Name = "row-a" }).Insert();
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 2, Tenant = tenantB, Name = "row-b" }).Insert();

        var vectors = context.From<ShardRow>().AcrossBuckets().Select(row => row.Name).ToList();

        vectors.Should().HaveCount(BucketCount);
        vectors[bucketA].Should().Equal("row-a");
        vectors[bucketB].Should().Equal("row-b");
        vectors.Where((_, bucket) => bucket != bucketA && bucket != bucketB)
            .Should().OnlyContain(vector => vector.Count == 0);

        var counts = context.From<ShardRow>().AcrossBuckets().Count();
        var any = context.From<ShardRow>().AcrossBuckets().Any();

        counts.Should().HaveCount(BucketCount);
        counts.Sum().Should().Be(2);
        counts[bucketA].Should().Be(1);
        counts[bucketB].Should().Be(1);
        any[bucketA].Should().BeTrue();
        any[bucketB].Should().BeTrue();
        any.Count(static value => value).Should().Be(2);
    }

    // 629-D1 (i): a sharded query with no shard key and no WithShardKey is refused by the named
    // core guard before any SQL reaches either endpoint. The interceptor proves no command was
    // dispatched, and the positive controls prove the same interceptor does observe dispatched
    // reads (and dispatched remote errors) on each endpoint.
    [Fact]
    public void D1_UnroutedShardedAccess_ShouldFailBeforeSqlAtEitherDestination()
    {
        var topology = CreateShardTopology();
        var observer = new CountingInterceptor();
        using var context = CreateShardedContext(topology, observer);
        SeedShardTables();

        var (tenantA, bucketA) = FindTenant(topology, "server-a");
        var (tenantB, bucketB) = FindTenant(topology, "server-b");
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 1, Tenant = tenantA, Name = "on-a" }).Insert();
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 2, Tenant = tenantB, Name = "on-b" }).Insert();

        var dispatchedBefore = observer.Executing;
        var guard = FluentActions.Invoking(
                () => context.From<ShardRow>().Where(row => row.Id > 0).Select(row => row.Name).ToList())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*is sharded. Add an equality on the shard key*WithShardKey*");
        guard.Which.Should().NotBeOfType<TursoRemoteSqlException>();

        observer.Executing.Should().Be(dispatchedBefore, "the guard must refuse before any command is dispatched");
        CountOn(EndpointA, bucketA).Should().Be(1L);
        CountOn(EndpointB, bucketB).Should().Be(1L);

        AssertPositiveControls(context, observer, tenantA, tenantB);
    }

    // 629-D1 (ii): selecting a bucket outside the topology is refused by the named core guard
    // before any SQL reaches either endpoint, with the same observer discipline as (i).
    [Fact]
    public void D1_UnresolvableBucket_ShouldFailBeforeSqlAtEitherDestination()
    {
        var topology = CreateShardTopology();
        var observer = new CountingInterceptor();
        using var context = CreateShardedContext(topology, observer);
        SeedShardTables();

        var (tenantA, bucketA) = FindTenant(topology, "server-a");
        var (tenantB, bucketB) = FindTenant(topology, "server-b");
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 1, Tenant = tenantA, Name = "on-a" }).Insert();
        context.CreateInsertBuilder<ShardRow>()
            .Values(new ShardRow { Id = 2, Tenant = tenantB, Name = "on-b" }).Insert();

        var dispatchedBefore = observer.Executing;
        FluentActions.Invoking(
                () => context.From<ShardRow>().AcrossBuckets([BucketCount], parallelism: 1).Select(row => row.Name).ToList())
            .Should().Throw<ArgumentException>()
            .WithMessage("*Select distinct buckets within the configured topology*");

        observer.Executing.Should().Be(dispatchedBefore, "the guard must refuse before any command is dispatched");
        CountOn(EndpointA, bucketA).Should().Be(1L);
        CountOn(EndpointB, bucketB).Should().Be(1L);

        AssertPositiveControls(context, observer, tenantA, tenantB);
    }

    // The observer must be shown to detect dispatch at each destination: routed point reads
    // return the marker stored only on that endpoint, and a routed read whose bucket table was
    // dropped on the owning endpoint fails with the remote SQL error only that endpoint can
    // produce. Tables and rows are reseeded afterwards.
    private static void AssertPositiveControls(
        LibSqlDataContext context,
        CountingInterceptor observer,
        string tenantA,
        string tenantB)
    {
        var dispatchedBefore = observer.Executing;

        context.From<ShardRow>().WithShardKey(tenantA).Select(row => row.Name).ToList()
            .Should().Equal("on-a");
        context.From<ShardRow>().WithShardKey(tenantB).Select(row => row.Name).ToList()
            .Should().Equal("on-b");
        observer.Executing.Should().BeGreaterThan(dispatchedBefore);

        var router = context.GetShardRouter();
        var bucketA = router.GetBucket(typeof(ShardRow), new ShardRow { Tenant = tenantA });
        var bucketB = router.GetBucket(typeof(ShardRow), new ShardRow { Tenant = tenantB });

        RunOn(EndpointA, $"DROP TABLE libsql_shard_rows_{bucketA}");
        var failedBefore = observer.Failed;
        FluentActions.Invoking(() => context.From<ShardRow>().WithShardKey(tenantA).Select(row => row.Name).ToList())
            .Should().Throw<TursoRemoteSqlException>()
            .WithMessage("*no such table*");
        observer.Failed.Should().BeGreaterThan(failedBefore);

        RunOn(EndpointB, $"DROP TABLE libsql_shard_rows_{bucketB}");
        failedBefore = observer.Failed;
        FluentActions.Invoking(() => context.From<ShardRow>().WithShardKey(tenantB).Select(row => row.Name).ToList())
            .Should().Throw<TursoRemoteSqlException>()
            .WithMessage("*no such table*");
        observer.Failed.Should().BeGreaterThan(failedBefore);

        SeedShardTables();
    }

    private static LibSqlDataContext CreateTopologyContext()
    {
        var pool = new RoundRobinTopology("pool", new[]
        {
            new HostTarget("host-1", EndpointA),
            new HostTarget("host-2", EndpointB)
        });
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseDataRouting(routing => routing
                .UseDefaultTopology("main", EndpointA)
                .AddTopology(pool));
        return (LibSqlDataContext)builder.CreateDataContext();
    }

    private static LibSqlDataContext CreateShardedContext(ShardTopology topology, CountingInterceptor? observer = null)
    {
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", EndpointA));
        if (observer is not null)
            builder.AddInterceptor(observer);
        return (LibSqlDataContext)builder.CreateDataContext();
    }

    private static ShardTopology CreateShardTopology()
    {
        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        topology.AddShard("server-a", EndpointA);
        topology.AddShard("server-b", EndpointB);
        return topology;
    }

    private static (string Tenant, int Bucket) FindTenant(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        for (var index = 0; index < 10_000; index++)
        {
            var tenant = $"tenant-{index}";
            var bucket = int.Parse(
                router.ResolveShard(typeof(ShardRow), [tenant]).Key!,
                CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                return (tenant, bucket);
        }

        throw new InvalidOperationException($"No tenant mapped to shard '{desiredShard}'.");
    }

    private static void SeedShardTables()
    {
        foreach (var endpoint in new[] { EndpointA, EndpointB })
        {
            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                RunOn(endpoint, $"DROP TABLE IF EXISTS libsql_shard_rows_{bucket}");
                RunOn(endpoint,
                    $"CREATE TABLE libsql_shard_rows_{bucket} (Id INTEGER PRIMARY KEY, Tenant TEXT NOT NULL, Name TEXT NOT NULL)");
            }
        }
    }

    private static void SeedPool()
    {
        RunOn(EndpointA, "DROP TABLE IF EXISTS libsql_pool_rows");
        RunOn(EndpointA, "CREATE TABLE libsql_pool_rows (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL)");
        RunOn(EndpointA, "INSERT INTO libsql_pool_rows (Id, Name) VALUES (1, 'pool-a')");
        RunOn(EndpointB, "DROP TABLE IF EXISTS libsql_pool_rows");
        RunOn(EndpointB, "CREATE TABLE libsql_pool_rows (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL)");
        RunOn(EndpointB, "INSERT INTO libsql_pool_rows (Id, Name) VALUES (1, 'pool-b')");
    }

    private static long CountOn(string endpoint, int bucket)
    {
        using var db = LibSqlTestProvider.OpenContext(endpoint);
        return db.FromSql($"select count(*) as total from libsql_shard_rows_{bucket}", null)
            .Select(row => row.GetInt64("total")).Single();
    }

    private static void RunOn(string endpoint, string sql)
    {
        using var db = LibSqlTestProvider.OpenContext(endpoint);
        using var result = db.ExecuteRaw(sql);
    }

    private sealed class CountingInterceptor : IQueryInterceptor
    {
        public int Executing;
        public int Executed;
        public int Failed;

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
            => Interlocked.Increment(ref Executing);

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => Interlocked.Increment(ref Executed);

        public void CommandFailed(CommandEventData eventData, DbCommand command, Exception exception)
            => Interlocked.Increment(ref Failed);
    }

    [SqlTable("libsql_pool_rows")]
    [RouteTo("pool")]
    private sealed class PoolRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    [ShardKey(nameof(Tenant))]
    [SqlTable("libsql_shard_rows")]
    private sealed class ShardRow
    {
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }
}
