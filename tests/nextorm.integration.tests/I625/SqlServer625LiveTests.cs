using System.Globalization;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #625 SQL Server lane: the inherited live facts (QLN-001/002/003-MSSQL, DMP-002-MSSQL,
/// DOB-001/003/004/005-MSSQL) plus the SQL Server routing/sharding pairs DRT-001-MSSQL and
/// DRT-003-MSSQL over two scratch databases on the one live server.
/// </summary>
public sealed class SqlServer625LiveTests : Issue625LiveBase
{
    private const int BucketCount = 8;
    private const string RoutedDatabase = "nextorm_i625_routed";
    private const string ShardADatabase = "nextorm_i625_sharda";
    private const string ShardBDatabase = "nextorm_i625_shardb";

    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    // DRT-001-MSSQL: UseDataRouting sends the attribute-routed entity to the second database
    // (the `i625crm` topology) for both the routed write and the routed read, while the same
    // table in the default database keeps only its own row.
    [Fact]
    public void Drt001_UseDataRouting_RoutesWriteAndReadToTheSecondDatabase()
    {
        try
        {
            EnsureDatabase(RoutedDatabase);
            SeedRoutedTables();

            using var context = new SqlServerDataContext(new DataContextBuilder()
                .UseDataRouting(routing => routing
                    .UseDefaultTopology("main", SqlServerContainer.ConnectionString)
                    .AddTopology(new I625FixedTopology("i625crm", WithDatabase(RoutedDatabase)))));

            context.From<I625RoutedRow>().ToList()
                .Should().ContainSingle().Which.Name.Should().Be("routed");

            context.CreateInsertBuilder<I625RoutedRow>()
                .Values(new I625RoutedRow { Id = 2, Name = "inserted" }).Insert().Should().Be(1);

            Convert.ToInt32(ScalarInDatabase(RoutedDatabase,
                "SELECT COUNT(*) FROM i625_routed WHERE name = N'inserted'")).Should().Be(1);
            Convert.ToInt32(ScalarInDatabase(RoutedDatabase,
                "SELECT COUNT(*) FROM i625_routed")).Should().Be(2);
            Convert.ToInt32(ScalarInDefaultDatabase(
                "SELECT COUNT(*) FROM i625_routed WHERE name = N'inserted'")).Should().Be(0);
            Convert.ToInt32(ScalarInDefaultDatabase(
                "SELECT COUNT(*) FROM i625_routed")).Should().Be(1);
        }
        finally
        {
            DropDatabases(RoutedDatabase);
        }
    }

    // DRT-003-MSSQL: AcrossBuckets fans one read out over every bucket table of both shard
    // databases and returns one vector per bucket, in bucket order.
    [Fact]
    public void Drt003_AcrossBuckets_ReturnsOneVectorPerBucket()
    {
        try
        {
            var topology = CreateShardTopology();
            using var context = new SqlServerDataContext(new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", SqlServerContainer.ConnectionString)));
            SeedShardTables();

            var (tenantA, bucketA) = FindTenant(topology, "shard-a");
            var (tenantB, bucketB) = FindTenant(topology, "shard-b");
            context.CreateInsertBuilder<ShardedRow>()
                .Values(new ShardedRow { Id = 1, Tenant = tenantA, Name = "row-a" }).Insert();
            context.CreateInsertBuilder<ShardedRow>()
                .Values(new ShardedRow { Id = 2, Tenant = tenantB, Name = "row-b" }).Insert();

            var vectors = context.From<ShardedRow>().AcrossBuckets().Select(row => row.Name).ToList();

            vectors.Should().HaveCount(BucketCount);
            vectors[bucketA].Should().Equal("row-a");
            vectors[bucketB].Should().Equal("row-b");
            vectors.Where((_, bucket) => bucket != bucketA && bucket != bucketB)
                .Should().OnlyContain(vector => vector.Count == 0);

            var counts = context.From<ShardedRow>().AcrossBuckets().Count();
            var any = context.From<ShardedRow>().AcrossBuckets().Any();

            counts.Should().HaveCount(BucketCount);
            counts.Sum().Should().Be(2);
            counts[bucketA].Should().Be(1);
            counts[bucketB].Should().Be(1);
            any[bucketA].Should().BeTrue();
            any[bucketB].Should().BeTrue();
            any.Count(static value => value).Should().Be(2);
        }
        finally
        {
            DropDatabases(ShardADatabase, ShardBDatabase);
        }
    }

    private static ShardTopology CreateShardTopology()
    {
        EnsureDatabase(ShardADatabase);
        EnsureDatabase(ShardBDatabase);

        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        topology.AddShard("shard-a", WithDatabase(ShardADatabase));
        topology.AddShard("shard-b", WithDatabase(ShardBDatabase));
        return topology;
    }

    private static (string Tenant, int Bucket) FindTenant(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        for (var index = 0; index < 10_000; index++)
        {
            var tenant = $"tenant-{index}";
            var bucket = int.Parse(
                router.ResolveShard(typeof(ShardedRow), [tenant]).Key!,
                CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                return (tenant, bucket);
        }

        throw new InvalidOperationException($"No tenant mapped to shard '{desiredShard}'.");
    }

    private static void SeedRoutedTables()
    {
        ExecuteInDefaultDatabase("DROP TABLE IF EXISTS i625_routed");
        ExecuteInDefaultDatabase(
            "CREATE TABLE i625_routed (id int primary key, name nvarchar(100) not null)");
        ExecuteInDefaultDatabase("INSERT INTO i625_routed (id, name) VALUES (1, N'default')");

        ExecuteInDatabase(RoutedDatabase, "DROP TABLE IF EXISTS i625_routed");
        ExecuteInDatabase(RoutedDatabase,
            "CREATE TABLE i625_routed (id int primary key, name nvarchar(100) not null)");
        ExecuteInDatabase(RoutedDatabase, "INSERT INTO i625_routed (id, name) VALUES (1, N'routed')");
    }

    private static void SeedShardTables()
    {
        foreach (var database in new[] { ShardADatabase, ShardBDatabase })
        {
            for (var bucket = 0; bucket < BucketCount; bucket++)
                ExecuteInDatabase(database, $"DROP TABLE IF EXISTS ShardedRow_{bucket}");

            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                ExecuteInDatabase(database,
                    $"CREATE TABLE ShardedRow_{bucket} (Id int primary key, Tenant nvarchar(100) not null, Name nvarchar(100) not null)");
            }
        }
    }

    private static string WithDatabase(string database)
        => new SqlConnectionStringBuilder(SqlServerContainer.ConnectionString)
        {
            InitialCatalog = database,
        }.ConnectionString;

    private static void EnsureDatabase(string database)
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using (var probe = connection.CreateCommand())
        {
            probe.CommandText = "SELECT 1 FROM sys.databases WHERE name = @name";
            probe.Parameters.AddWithValue("@name", database);
            if (probe.ExecuteScalar() is not null)
                return;
        }

        using var create = connection.CreateCommand();
        create.CommandText = $"CREATE DATABASE [{database}]";
        create.ExecuteNonQuery();
    }

    private static void DropDatabases(params string[] databases)
    {
        SqlConnection.ClearAllPools();
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        foreach (var database in databases)
        {
            using var drop = connection.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS [{database}]";
            drop.ExecuteNonQuery();
        }
    }

    private static object? ScalarInDatabase(string database, string sql)
    {
        using var connection = new SqlConnection(WithDatabase(database));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static object? ScalarInDefaultDatabase(string sql)
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static void ExecuteInDatabase(string database, string sql)
    {
        using var connection = new SqlConnection(WithDatabase(database));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void ExecuteInDefaultDatabase(string sql)
    {
        using var connection = new SqlConnection(SqlServerContainer.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
