using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Globalization;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// DRT-001-CH / DRT-003-CH (issue #624): structural routing and bucket fan-out against a real
/// ClickHouse server. Two databases on the one server stand in for two hosts, mirroring the
/// PostgreSQL live sharding shape: a row present in only one database proves that the statement
/// ran on the connection of the topology/shard that owns it. The scratch databases are dropped
/// afterwards, because every other class of the shared container expects the catalog as created.
/// </summary>
[Collection("ClickHouse")]
public sealed class ClickHouseRoutingLiveTests
{
    private const int BucketCount = 8;
    private const string MainDatabase = "ch624_route_main";
    private const string RoutedDatabase = "ch624_route_routed";
    private const string ShardADatabase = "ch624_shard_a";
    private const string ShardBDatabase = "ch624_shard_b";
    private const string ShardMainDatabase = "ch624_shard_main";

    /// <summary>DRT-001-CH: <c>UseDataRouting</c> sends an entity to its topology by attribute.</summary>
    [Fact]
    public void AttributeRule_ShouldRouteEntityToItsTopology()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        try
        {
            EnsureDatabase(MainDatabase);
            EnsureDatabase(RoutedDatabase);
            SeedRouteTable(MainDatabase, "default");
            SeedRouteTable(RoutedDatabase, "routed");

            var builder = new DataContextBuilder().UseDataRouting(routing =>
            {
                routing.UseDefaultTopology("main", WithDatabase(MainDatabase));
                routing.AddTopology(new FixedTopology("crm", WithDatabase(RoutedDatabase)));
            });
            using var context = new ClickHouseDataContext(builder);

            context.From<Ch624RoutedRow>().Select(x => x.Name).ToList()
                .Should().Equal(new[] { "routed" }, "the [RouteTo] entity must run on the crm topology connection");
            context.From<Ch624PlainRouteRow>().Select(x => x.Name).ToList()
                .Should().Equal(new[] { "default" }, "an unrouted entity stays on the default topology connection");
        }
        finally
        {
            DropDatabases(MainDatabase, RoutedDatabase);
        }
    }

    /// <summary>DRT-003-CH: <c>AcrossBuckets</c> returns one vector per bucket.</summary>
    [Fact]
    public void AcrossBuckets_ShouldReturnOneVectorPerBucket()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");

        try
        {
            EnsureDatabase(ShardMainDatabase);
            EnsureDatabase(ShardADatabase);
            EnsureDatabase(ShardBDatabase);

            var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
            topology.AddShard("shard-a", WithDatabase(ShardADatabase));
            topology.AddShard("shard-b", WithDatabase(ShardBDatabase));
            SeedShardTables();

            var builder = new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", WithDatabase(ShardMainDatabase)));
            using var context = new ClickHouseDataContext(builder);

            var (tenantA, bucketA) = FindTenant(topology, "shard-a");
            var (tenantB, bucketB) = FindTenant(topology, "shard-b");
            context.CreateInsertBuilder<Ch624ShardRow>()
                .Values(new Ch624ShardRow { Id = 1, Tenant = tenantA, Name = "row-a" }).Insert();
            context.CreateInsertBuilder<Ch624ShardRow>()
                .Values(new Ch624ShardRow { Id = 2, Tenant = tenantB, Name = "row-b" }).Insert();

            var vectors = context.From<Ch624ShardRow>().AcrossBuckets().Select(row => row.Name).ToList();

            vectors.Should().HaveCount(BucketCount);
            vectors[bucketA].Should().Equal("row-a");
            vectors[bucketB].Should().Equal("row-b");
            vectors.Where((_, bucket) => bucket != bucketA && bucket != bucketB)
                .Should().OnlyContain(vector => vector.Count == 0);
        }
        finally
        {
            DropDatabases(ShardMainDatabase, ShardADatabase, ShardBDatabase);
        }
    }

    private static string WithDatabase(string database)
    {
        var parts = ClickHouseContainer.ConnectionString
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.TrimStart().StartsWith("Database=", StringComparison.OrdinalIgnoreCase));
        return string.Join(';', parts) + $";Database={database}";
    }

    private static void EnsureDatabase(string database)
        => ExecuteAdmin($"CREATE DATABASE IF NOT EXISTS `{database}`");

    private static void DropDatabases(params string[] databases)
    {
        foreach (var database in databases)
            ExecuteAdmin($"DROP DATABASE IF EXISTS `{database}`");
    }

    private static void ExecuteAdmin(string sql)
    {
        using var admin = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());
        Execute(admin, sql);
    }

    private static void Execute(string database, string sql)
    {
        using var context = new ClickHouseDataContext(WithDatabase(database), new DataContextBuilder());
        Execute(context, sql);
    }

    private static void Execute(IDataContext context, string sql)
    {
        ((DataContext)context).EnsureConnectionOpen();
        using var cmd = ((DataContext)context).CreateCommand(sql);
        cmd.ExecuteNonQuery();
    }

    private static void SeedRouteTable(string database, string name)
    {
        Execute(database, "DROP TABLE IF EXISTS ch624_route_row");
        Execute(database, "CREATE TABLE ch624_route_row (id Int32, name Nullable(String)) engine = Memory");
        Execute(database, $"INSERT INTO ch624_route_row (id, name) VALUES (1, '{name}')");
    }

    private static void SeedShardTables()
    {
        foreach (var database in new[] { ShardADatabase, ShardBDatabase })
        {
            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                Execute(database, $"DROP TABLE IF EXISTS ch624_shard_row_{bucket}");
                Execute(database,
                    $"CREATE TABLE ch624_shard_row_{bucket} (Id Int32, Tenant String, Name String) engine = Memory");
            }
        }
    }

    private static (string Tenant, int Bucket) FindTenant(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        for (var index = 0; index < 10_000; index++)
        {
            var tenant = $"tenant-{index}";
            var bucket = int.Parse(
                router.ResolveShard(typeof(Ch624ShardRow), [tenant]).Key!,
                CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                return (tenant, bucket);
        }

        throw new InvalidOperationException($"No tenant mapped to shard '{desiredShard}'.");
    }

    private sealed class FixedTopology(string name, string connectionString) : IHostTopology
    {
        public string Name => name;

        public bool TryGetHost(in TopologyContext context, out HostTarget host)
        {
            host = new HostTarget("only", connectionString);
            return true;
        }
    }
}

[SqlTable("ch624_route_row")]
[RouteTo("crm")]
internal sealed class Ch624RoutedRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[SqlTable("ch624_route_row")]
internal sealed class Ch624PlainRouteRow
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string? Name { get; set; }
}

[SqlTable("ch624_shard_row")]
[ShardKey(nameof(Tenant))]
internal sealed class Ch624ShardRow
{
    [Key]
    [Column("Id")]
    public int Id { get; set; }

    [Column("Tenant")]
    public string Tenant { get; set; } = string.Empty;

    [Column("Name")]
    public string Name { get; set; } = string.Empty;
}
