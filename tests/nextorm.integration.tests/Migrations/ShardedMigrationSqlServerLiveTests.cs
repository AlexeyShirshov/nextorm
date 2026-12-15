using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using NextORM.Core;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class ShardedMigrationSqlServerLiveTests
{
    [Fact]
    public void Variant_mode_applies_to_supported_bucket_layout_and_preserves_data_and_isolation()
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is not available.");
        using var db = new SqlServerShardedLiveDatabase(SqlServerContainer.ConnectionString);
        ShardedLiveScenarios.Variant(db);
    }

    [Fact]
    public void Shared_initial_mode_applies_template_to_both_buckets_and_preserves_isolation()
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is not available.");
        using var db = new SqlServerShardedLiveDatabase(SqlServerContainer.ConnectionString);
        ShardedLiveScenarios.SharedInitial(db);
    }

    [Fact]
    public void Mixed_upgrade_applies_global_and_bucket_streams_and_preserves_data_and_history()
    {
        Assert.SkipUnless(SqlServerContainer.IsAvailable, SqlServerContainer.Failure ?? "SQL Server is not available.");
        using var db = new SqlServerShardedLiveDatabase(SqlServerContainer.ConnectionString);
        ShardedLiveScenarios.MixedUpgrade(db);
    }
}

internal sealed class SqlServerShardedLiveDatabase(string connectionString) : ShardedLiveDatabase(connectionString)
{
    private const string ScratchDatabase = "nextorm532_sqlserver";

    public override MigrationProviderKind Provider => MigrationProviderKind.SqlServer;
    public override BucketPlacementMode PlacementMode => BucketPlacementMode.SchemaPerBucket;

    public override void Provision()
    {
        using (var admin = OpenAdminConnection())
        {
            admin.Open();
            ExecuteOn(admin,
                $"IF DB_ID(N'{ScratchDatabase}') IS NOT NULL BEGIN ALTER DATABASE [{ScratchDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{ScratchDatabase}]; END");
            ExecuteOn(admin, $"CREATE DATABASE [{ScratchDatabase}]");
        }
        ExecuteOnBase($"CREATE SCHEMA [{QuoteRaw($"bucket_{BucketA}")}]");
        ExecuteOnBase($"CREATE SCHEMA [{QuoteRaw($"bucket_{BucketB}")}]");
        ExecuteOnBase($"CREATE TABLE [dbo].[{SentinelTable}] ([val] nvarchar(100) NOT NULL)");
        ExecuteOnBase($"INSERT INTO [dbo].[{SentinelTable}] ([val]) VALUES (N'{SentinelValue}')");
    }

    public override void Cleanup()
    {
        SqlConnection.ClearAllPools();
        using var admin = OpenAdminConnection();
        admin.Open();
        ExecuteOn(admin,
            $"IF DB_ID(N'{ScratchDatabase}') IS NOT NULL BEGIN ALTER DATABASE [{ScratchDatabase}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{ScratchDatabase}]; END");
    }

    public override IReadOnlyList<string> CaptureInventory()
    {
        var lines = new List<string>();
        lines.AddRange(QueryStrings("SELECT 'db:' + name FROM sys.databases ORDER BY name"));
        lines.AddRange(QueryStrings(
            "SELECT 'schema:' + name FROM sys.schemas " +
            "WHERE name NOT IN ('bucket_52','bucket_53','sys','INFORMATION_SCHEMA','guest') " +
            "AND name NOT LIKE 'db\\_%' ESCAPE '\\' ORDER BY name"));
        lines.AddRange(QueryStrings(
            "SELECT 'col:' + s.name + '.' + t.name + '.' + c.name + ':' + ty.name " +
            "FROM sys.schemas s JOIN sys.tables t ON t.schema_id = s.schema_id " +
            "JOIN sys.columns c ON c.object_id = t.object_id " +
            "JOIN sys.types ty ON ty.user_type_id = c.user_type_id " +
            "WHERE s.name NOT IN ('bucket_52','bucket_53') " +
            "AND NOT (s.name = 'dbo' AND t.name = 'migr532_ledger_categories') ORDER BY 1"));
        return lines;
    }

    public override IReadOnlyList<string> ReadBucketColumns(int bucket) => QueryStrings(
        "SELECT c.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
        "JOIN sys.columns c ON c.object_id = t.object_id " +
        $"WHERE s.name = 'bucket_{bucket}' AND t.name = '{BucketTable}' ORDER BY c.column_id");

    public override IReadOnlyList<string> ReadGlobalColumns() => QueryStrings(
        "SELECT c.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
        "JOIN sys.columns c ON c.object_id = t.object_id " +
        $"WHERE s.name = 'dbo' AND t.name = '{GlobalTable}' ORDER BY c.column_id");

    public override IReadOnlyList<string> BucketScopeTables(int bucket) => QueryStrings(
        "SELECT t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id " +
        $"WHERE s.name = 'bucket_{bucket}' ORDER BY t.name");

    protected override DbConnection OpenBaseConnection() => new SqlConnection(
        new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = ScratchDatabase, Pooling = false }.ConnectionString);

    protected override DbConnection OpenAdminConnection() => new SqlConnection(
        new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master", Pooling = false }.ConnectionString);

    protected override string QualifiedBucketTable(int bucket) =>
        $"[{QuoteRaw($"bucket_{bucket}")}].[{QuoteRaw(BucketTable)}]";

    protected override string QualifiedGlobalTable() => $"[dbo].[{QuoteRaw(GlobalTable)}]";
    protected override string QuoteIdentifier(string name) => $"[{QuoteRaw(name)}]";

    private static string QuoteRaw(string name) => name.Replace("]", "]]", StringComparison.Ordinal);
}
