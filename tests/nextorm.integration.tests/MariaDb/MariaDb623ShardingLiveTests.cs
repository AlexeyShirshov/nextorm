using System.Globalization;
using FluentAssertions;
using MySqlConnector;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Integration.Tests;

/// <summary>
/// #623 live MariaDB lane for <c>DRT-001-MARIADB</c>: <c>UseDataRouting</c> by
/// topology over two MariaDB databases (<c>nextorm623_shard_a</c>,
/// <c>nextorm623_shard_b</c>) on one server, standing in for two shards.
/// Mirrors <c>PostgresShardingLiveTests</c>: every bucket table exists in both
/// databases, so a row present in only one of them proves the statement ran on
/// the owning shard's connection. The scratch databases are dropped afterwards.
/// </summary>
public sealed class MariaDb623ShardingLiveTests
{
    private const int BucketCount = 4;

    private const string ShardADatabase = "nextorm623_shard_a";

    private const string ShardBDatabase = "nextorm623_shard_b";

    [Fact]
    public void Drt001_UseDataRouting_ShouldLandRowsInTheOwningShardDatabase()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");

        try
        {
            var topology = CreateTopology();
            using var context = CreateContext(topology);
            Seed(topology);

            var (tenantA, bucketA) = FindTenant(topology, "shard-a");
            var (tenantB, bucketB) = FindTenant(topology, "shard-b");
            bucketA.Should().NotBe(bucketB);

            context.CreateInsertBuilder<ShardedRow>()
                .Values(new ShardedRow { Id = 1, Tenant = tenantA, Name = "on-a" }).Insert().Should().Be(1);
            context.CreateInsertBuilder<ShardedRow>()
                .Values(new ShardedRow { Id = 2, Tenant = tenantB, Name = "on-b" }).Insert().Should().Be(1);

            CountIn(ShardADatabase, bucketA).Should().Be(1L);
            CountIn(ShardADatabase, bucketB).Should().Be(0L);
            CountIn(ShardBDatabase, bucketB).Should().Be(1L);
            CountIn(ShardBDatabase, bucketA).Should().Be(0L);

            // A routed point read resolves the shard from the shard key and reads that database only.
            context.From<ShardedRow>().Where(row => row.Tenant == tenantA).Select(row => row.Name).ToList()
                .Should().Equal("on-a");
            context.From<ShardedRow>().Where(row => row.Tenant == tenantB).Select(row => row.Name).ToList()
                .Should().Equal("on-b");
        }
        finally
        {
            DropShardDatabases();
        }
    }

    private static MariaDbDataContext CreateContext(ShardTopology topology)
    {
        var context = new MariaDbDataContext(new DataContextBuilder()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", MariaDbContainer.ConnectionString)));
        context.EnsureConnectionOpen();
        return context;
    }

    /// <summary>Two shards, one server: each shard is a database of the same MariaDB instance.</summary>
    private static ShardTopology CreateTopology()
    {
        EnsureDatabase(ShardADatabase);
        EnsureDatabase(ShardBDatabase);

        var topology = new ShardTopology(BucketCount, BucketPlacementMode.TableSuffix);
        topology.AddShard("shard-a", WithDatabase(ShardADatabase));
        topology.AddShard("shard-b", WithDatabase(ShardBDatabase));
        return topology;
    }

    /// <summary>Creates <paramref name="database"/> on the MariaDB server when it does not exist yet.</summary>
    private static void EnsureDatabase(string database)
    {
        using var connection = new MySqlConnection(MariaDbContainer.ConnectionString);
        connection.Open();

        using (var probe = connection.CreateCommand())
        {
            probe.CommandText = "SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name = @name";
            probe.Parameters.AddWithValue("name", database);
            if (Convert.ToInt64(probe.ExecuteScalar()) > 0)
                return;
        }

        using var create = connection.CreateCommand();
        create.CommandText = $"CREATE DATABASE `{database}`";
        create.ExecuteNonQuery();
    }

    /// <summary>
    /// Removes the two scratch databases so the shared server keeps the catalog state
    /// every other class starts from. Pooled handles are dropped first.
    /// </summary>
    private static void DropShardDatabases()
    {
        try
        {
            MySqlConnection.ClearAllPools();
            using var connection = new MySqlConnection(MariaDbContainer.ConnectionString);
            connection.Open();
            foreach (var database in new[] { ShardADatabase, ShardBDatabase })
            {
                using var drop = connection.CreateCommand();
                drop.CommandText = $"DROP DATABASE IF EXISTS `{database}`";
                drop.ExecuteNonQuery();
            }
        }
        catch
        {
            // Best-effort cleanup of scratch databases owned by this class only.
        }
    }

    private static string WithDatabase(string database)
        => new MySqlConnectionStringBuilder(MariaDbContainer.ConnectionString) { Database = database }.ConnectionString;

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

    /// <summary>Creates every bucket table in both databases, so a missing row is a routing fact.</summary>
    private static void Seed(ShardTopology topology)
    {
        foreach (var database in new[] { ShardADatabase, ShardBDatabase })
        {
            using var context = new MariaDbDataContext(
                WithDatabase(database), new DataContextBuilder());
            context.EnsureConnectionOpen();

            for (var bucket = 0; bucket < BucketCount; bucket++)
                context.CreateCommand($"DROP TABLE IF EXISTS ShardedRow_{bucket}").ExecuteNonQuery();

            for (var bucket = 0; bucket < BucketCount; bucket++)
            {
                using var create = context.CreateCommand(
                    $"CREATE TABLE ShardedRow_{bucket} (Id INT NOT NULL PRIMARY KEY, Tenant VARCHAR(100) NOT NULL, Name VARCHAR(100) NOT NULL)");
                create.ExecuteNonQuery();
            }
        }
    }

    private static long CountIn(string database, int bucket)
    {
        using var context = new MariaDbDataContext(WithDatabase(database), new DataContextBuilder());
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand($"SELECT COUNT(*) FROM ShardedRow_{bucket}");
        return Convert.ToInt64(command.ExecuteScalar());
    }
}
