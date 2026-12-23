using System.Data.Common;
using FluentAssertions;
using NextORM.Core;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class ShardedMigrationPostgresLiveTests
{
    [Fact]
    public void Variant_mode_applies_to_supported_bucket_layout_and_preserves_data_and_isolation()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var db = new PostgresShardedLiveDatabase(PostgresContainer.ConnectionString);
        ShardedLiveScenarios.Variant(db);
    }

    [Fact]
    public void Shared_initial_mode_applies_template_to_both_buckets_and_preserves_isolation()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var db = new PostgresShardedLiveDatabase(PostgresContainer.ConnectionString);
        ShardedLiveScenarios.SharedInitial(db);
    }

    [Fact]
    public void Mixed_upgrade_applies_global_and_bucket_streams_and_preserves_data_and_history()
    {
        Assert.SkipUnless(PostgresContainer.IsAvailable, PostgresContainer.Failure ?? "PostgreSQL is not available.");
        using var db = new PostgresShardedLiveDatabase(PostgresContainer.ConnectionString);
        ShardedLiveScenarios.MixedUpgrade(db);
    }
}

internal sealed class PostgresShardedLiveDatabase(string connectionString) : ShardedLiveDatabase(connectionString)
{
    private const string ScratchDatabase = "nextorm532_postgres";

    public override MigrationProviderKind Provider => MigrationProviderKind.Postgres;
    public override BucketPlacementMode PlacementMode => BucketPlacementMode.SchemaPerBucket;

    public override void Provision()
    {
        using (var admin = OpenAdminConnection())
        {
            admin.Open();
            ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
            ExecuteOn(admin, $"CREATE DATABASE \"{ScratchDatabase}\"");
        }
        ExecuteOnBase($"CREATE SCHEMA {QuoteIdentifier($"bucket_{BucketA}")}");
        ExecuteOnBase($"CREATE SCHEMA {QuoteIdentifier($"bucket_{BucketB}")}");
        ExecuteOnBase($"CREATE TABLE public.{SentinelTable} (val text NOT NULL)");
        ExecuteOnBase($"INSERT INTO public.{SentinelTable} (val) VALUES ('{SentinelValue}')");
    }

    public override void Cleanup()
    {
        NpgsqlConnection.ClearAllPools();
        using var admin = OpenAdminConnection();
        admin.Open();
        ExecuteOn(admin, $"DROP DATABASE IF EXISTS \"{ScratchDatabase}\" WITH (FORCE)");
    }

    public override IReadOnlyList<string> CaptureInventory()
    {
        var lines = new List<string>();
        lines.AddRange(QueryStrings("SELECT 'db:' || datname FROM pg_database WHERE datistemplate = false ORDER BY datname"));
        lines.AddRange(QueryStrings(
            "SELECT 'schema:' || nspname FROM pg_namespace " +
            "WHERE nspname NOT LIKE 'pg_%' AND nspname <> 'information_schema' " +
            "AND nspname NOT IN ('bucket_52','bucket_53') ORDER BY nspname"));
        lines.AddRange(QueryStrings(
            "SELECT 'col:' || table_schema || '.' || table_name || '.' || column_name || ':' || data_type " +
            "FROM information_schema.columns WHERE table_catalog = current_database() " +
            "AND table_schema NOT IN ('bucket_52','bucket_53') " +
            "AND NOT (table_schema = 'public' AND table_name = 'migr532_ledger_categories') ORDER BY 1"));
        return lines;
    }

    public override IReadOnlyList<string> ReadBucketColumns(int bucket) => QueryStrings(
        "SELECT column_name FROM information_schema.columns WHERE table_catalog = current_database() " +
        $"AND table_schema = 'bucket_{bucket}' AND table_name = '{BucketTable}' ORDER BY ordinal_position");

    public override IReadOnlyList<string> ReadGlobalColumns() => QueryStrings(
        "SELECT column_name FROM information_schema.columns WHERE table_catalog = current_database() " +
        $"AND table_schema = 'public' AND table_name = '{GlobalTable}' ORDER BY ordinal_position");

    public override IReadOnlyList<string> BucketScopeTables(int bucket) => QueryStrings(
        "SELECT table_name FROM information_schema.tables WHERE table_catalog = current_database() " +
        $"AND table_schema = 'bucket_{bucket}' ORDER BY table_name");

    protected override DbConnection OpenBaseConnection() => new NpgsqlConnection(
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = ScratchDatabase, Pooling = false }.ConnectionString);

    protected override DbConnection OpenAdminConnection() => new NpgsqlConnection(
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "postgres", Pooling = false }.ConnectionString);

    protected override string QualifiedBucketTable(int bucket) =>
        $"{QuoteIdentifier($"bucket_{bucket}")}.{QuoteIdentifier(BucketTable)}";

    protected override string QualifiedGlobalTable() => $"\"public\".{QuoteIdentifier(GlobalTable)}";
    protected override string QuoteIdentifier(string name) => $"\"{name}\"";
}
