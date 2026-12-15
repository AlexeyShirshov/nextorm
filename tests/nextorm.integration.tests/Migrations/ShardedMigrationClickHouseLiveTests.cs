using System.Data.Common;
using ClickHouse.Driver.ADO;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class ShardedMigrationClickHouseLiveTests
{
    [Fact]
    public void Variant_mode_applies_to_supported_bucket_layout_and_preserves_data_and_isolation()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");
        using var db = new ClickHouseShardedLiveDatabase(ClickHouseContainer.ConnectionString);
        ShardedLiveScenarios.Variant(db);
    }

    [Fact]
    public void Shared_initial_mode_applies_template_to_both_buckets_and_preserves_isolation()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");
        using var db = new ClickHouseShardedLiveDatabase(ClickHouseContainer.ConnectionString);
        ShardedLiveScenarios.SharedInitial(db);
    }

    [Fact]
    public void Mixed_upgrade_applies_global_and_bucket_streams_and_preserves_data_and_history()
    {
        Assert.SkipUnless(ClickHouseContainer.IsAvailable, ClickHouseContainer.Failure ?? "ClickHouse is not available.");
        using var db = new ClickHouseShardedLiveDatabase(ClickHouseContainer.ConnectionString);
        ShardedLiveScenarios.MixedUpgrade(db);
    }
}

internal sealed class ClickHouseShardedLiveDatabase(string connectionString) : ShardedLiveDatabase(connectionString)
{
    private const string ScratchDatabase = "nextorm532_clickhouse";

    public override MigrationProviderKind Provider => MigrationProviderKind.ClickHouse;
    public override BucketPlacementMode PlacementMode => BucketPlacementMode.SchemaPerBucket;

    public override void Provision()
    {
        using (var admin = OpenAdminConnection())
        {
            admin.Open();
            ExecuteOn(admin, $"DROP DATABASE IF EXISTS `{ScratchDatabase}`");
            ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketA}`");
            ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketB}`");
            ExecuteOn(admin, $"CREATE DATABASE `{ScratchDatabase}`");
            ExecuteOn(admin, $"CREATE DATABASE `bucket_{BucketA}`");
            ExecuteOn(admin, $"CREATE DATABASE `bucket_{BucketB}`");
        }
        ExecuteOnBase($"CREATE TABLE {SentinelTable} (val String) ENGINE = MergeTree ORDER BY val");
        ExecuteOnBase($"INSERT INTO {SentinelTable} VALUES ('{SentinelValue}')");
    }

    public override void Cleanup()
    {
        using var admin = OpenAdminConnection();
        admin.Open();
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `{ScratchDatabase}`");
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketA}`");
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketB}`");
    }

    public override IReadOnlyList<string> CaptureInventory()
    {
        var lines = new List<string>();
        lines.AddRange(QueryStrings("SELECT concat('db:', name) FROM system.databases ORDER BY name"));
        lines.AddRange(QueryStrings(
            "SELECT concat('col:', table, '.', name, ':', type) FROM system.columns " +
            "WHERE database = currentDatabase() AND table <> 'migr532_ledger_categories' ORDER BY 1"));
        return lines;
    }

    public override IReadOnlyList<string> ReadBucketColumns(int bucket) => QueryStrings(
        "SELECT name FROM system.columns " +
        $"WHERE database = 'bucket_{bucket}' AND table = '{BucketTable}' ORDER BY position");

    public override IReadOnlyList<string> ReadGlobalColumns() => QueryStrings(
        "SELECT name FROM system.columns " +
        $"WHERE database = currentDatabase() AND table = '{GlobalTable}' ORDER BY position");

    public override IReadOnlyList<string> BucketScopeTables(int bucket) => QueryStrings(
        $"SELECT name FROM system.tables WHERE database = 'bucket_{bucket}' ORDER BY name");

    protected override DbConnection OpenBaseConnection() =>
        new ClickHouseConnection(WithDatabase(ConnectionString, ScratchDatabase));

    protected override DbConnection OpenAdminConnection() =>
        new ClickHouseConnection(WithDatabase(ConnectionString, "default"));

    protected override string QualifiedBucketTable(int bucket) =>
        $"{QuoteIdentifier($"bucket_{bucket}")}.{QuoteIdentifier(BucketTable)}";

    protected override string QualifiedGlobalTable() => QuoteIdentifier(GlobalTable);
    protected override string QuoteIdentifier(string name) => $"`{name}`";

    private static string WithDatabase(string connectionString, string database)
    {
        var parts = connectionString
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !part.TrimStart().StartsWith("Database=", StringComparison.OrdinalIgnoreCase));
        return string.Join(';', parts) + $";Database={database}";
    }
}
