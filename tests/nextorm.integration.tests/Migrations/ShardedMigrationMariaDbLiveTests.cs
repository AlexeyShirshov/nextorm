using System.Data.Common;
using FluentAssertions;
using MySqlConnector;
using NextORM.Core;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class ShardedMigrationMariaDbLiveTests
{
    [Fact]
    public void Variant_mode_applies_to_supported_bucket_layout_and_preserves_data_and_isolation()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");
        using var db = new MariaDbShardedLiveDatabase(MariaDbContainer.ConnectionString);
        ShardedLiveScenarios.Variant(db);
    }

    [Fact]
    public void Shared_initial_mode_applies_template_to_both_buckets_and_preserves_isolation()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");
        using var db = new MariaDbShardedLiveDatabase(MariaDbContainer.ConnectionString);
        ShardedLiveScenarios.SharedInitial(db);
    }

    [Fact]
    public void Mixed_upgrade_applies_global_and_bucket_streams_and_preserves_data_and_history()
    {
        Assert.SkipUnless(MariaDbContainer.IsAvailable, MariaDbContainer.Failure ?? "MariaDB is not available.");
        using var db = new MariaDbShardedLiveDatabase(MariaDbContainer.ConnectionString);
        ShardedLiveScenarios.MixedUpgrade(db);
    }
}

internal sealed class MariaDbShardedLiveDatabase(string connectionString) : ShardedLiveDatabase(connectionString)
{
    private const string ScratchDatabase = "nextorm532_mariadb";

    public override MigrationProviderKind Provider => MigrationProviderKind.MariaDb;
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
        ExecuteOnBase($"CREATE TABLE {SentinelTable} (val varchar(100) NOT NULL)");
        ExecuteOnBase($"INSERT INTO {SentinelTable} (val) VALUES ('{SentinelValue}')");
    }

    public override void Cleanup()
    {
        MySqlConnection.ClearAllPools();
        using var admin = OpenAdminConnection();
        admin.Open();
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `{ScratchDatabase}`");
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketA}`");
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS `bucket_{BucketB}`");
    }

    public override IReadOnlyList<string> CaptureInventory()
    {
        var lines = new List<string>();
        lines.AddRange(QueryStrings("SELECT CONCAT('db:', schema_name) FROM information_schema.schemata ORDER BY schema_name"));
        lines.AddRange(QueryStrings(
            "SELECT CONCAT('col:', table_name, '.', column_name, ':', column_type) " +
            "FROM information_schema.columns WHERE table_schema = DATABASE() " +
            "AND table_name <> 'migr532_ledger_categories' ORDER BY 1"));
        return lines;
    }

    public override IReadOnlyList<string> ReadBucketColumns(int bucket) => QueryStrings(
        "SELECT column_name FROM information_schema.columns " +
        $"WHERE table_schema = 'bucket_{bucket}' AND table_name = '{BucketTable}' ORDER BY ordinal_position");

    public override IReadOnlyList<string> ReadGlobalColumns() => QueryStrings(
        "SELECT column_name FROM information_schema.columns " +
        $"WHERE table_schema = DATABASE() AND table_name = '{GlobalTable}' ORDER BY ordinal_position");

    public override IReadOnlyList<string> BucketScopeTables(int bucket) => QueryStrings(
        $"SELECT table_name FROM information_schema.tables WHERE table_schema = 'bucket_{bucket}' ORDER BY table_name");

    protected override DbConnection OpenBaseConnection() => new MySqlConnection(
        new MySqlConnectionStringBuilder(ConnectionString) { Database = ScratchDatabase, Pooling = false }.ConnectionString);

    protected override DbConnection OpenAdminConnection() => new MySqlConnection(
        new MySqlConnectionStringBuilder(ConnectionString) { Database = string.Empty, Pooling = false }.ConnectionString);

    protected override string QualifiedBucketTable(int bucket) =>
        $"{QuoteIdentifier($"bucket_{bucket}")}.{QuoteIdentifier(BucketTable)}";

    protected override string QualifiedGlobalTable() => QuoteIdentifier(GlobalTable);
    protected override string QuoteIdentifier(string name) => $"`{name}`";
}
