using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Integration.Tests;

[Collection("ShardedMigrations")]
public sealed class ShardedMigrationSqliteLiveTests
{
    [Fact]
    public void Variant_mode_applies_to_supported_bucket_layout_and_preserves_data_and_isolation()
    {
        using var db = new SqliteShardedLiveDatabase();
        ShardedLiveScenarios.Variant(db);
    }

    [Fact]
    public void Shared_initial_mode_applies_template_to_both_buckets_and_preserves_isolation()
    {
        using var db = new SqliteShardedLiveDatabase();
        ShardedLiveScenarios.SharedInitial(db);
    }

    [Fact]
    public void Mixed_upgrade_applies_global_and_bucket_streams_and_preserves_data_and_history()
    {
        using var db = new SqliteShardedLiveDatabase();
        ShardedLiveScenarios.MixedUpgrade(db);
    }

    private sealed class SqliteShardedLiveDatabase : ShardedLiveDatabase
    {
        private readonly string _databasePath;

        public SqliteShardedLiveDatabase()
        {
            _databasePath = Path.Combine(Root, "sharded-migrations.db");
            ConnectionString = $"Data Source={_databasePath};Pooling=False";
        }

        public override MigrationProviderKind Provider => MigrationProviderKind.Sqlite;
        public override BucketPlacementMode PlacementMode => BucketPlacementMode.TableSuffix;
        public override IReadOnlyList<string> ExpectedBucketScopeTables(int bucket) => [$"{BucketTable}_{bucket}"];

        public override void Provision()
        {
            ExecuteOnBase($"CREATE TABLE {SentinelTable} (val TEXT NOT NULL)");
            ExecuteOnBase($"INSERT INTO {SentinelTable} (val) VALUES ('{SentinelValue}')");
        }

        public override void Cleanup()
        {
            SqliteConnection.ClearAllPools();
        }

        public override IReadOnlyList<string> CaptureInventory()
        {
            var lines = new List<string>();
            lines.AddRange(QueryStrings(
                "SELECT 'table:' || name FROM sqlite_master WHERE type = 'table' " +
                "AND name NOT IN ('migr532_ledger_categories','migr532_ledger_entries_52','migr532_ledger_entries_53') " +
                "ORDER BY name"));
            lines.AddRange(QueryStrings(
                "SELECT 'col:' || m.name || '.' || p.name || ':' || p.type " +
                "FROM sqlite_master m JOIN pragma_table_info(m.name) p " +
                "WHERE m.type = 'table' AND m.name NOT IN ('migr532_ledger_categories','migr532_ledger_entries_52','migr532_ledger_entries_53') " +
                "ORDER BY 1"));
            return lines;
        }

        public override IReadOnlyList<string> ReadBucketColumns(int bucket) =>
            QueryStrings($"SELECT name FROM pragma_table_info('{BucketTable}_{bucket}') ORDER BY cid");

        public override IReadOnlyList<string> ReadGlobalColumns() =>
            QueryStrings($"SELECT name FROM pragma_table_info('{GlobalTable}') ORDER BY cid");

        public override IReadOnlyList<string> BucketScopeTables(int bucket) =>
            QueryStrings($"SELECT name FROM sqlite_master WHERE type = 'table' AND name = '{BucketTable}_{bucket}' ORDER BY name");

        protected override DbConnection OpenBaseConnection() => new SqliteConnection(ConnectionString);
        protected override DbConnection OpenAdminConnection() => new SqliteConnection(ConnectionString);
        protected override string QualifiedBucketTable(int bucket) => $"\"main\".{QuoteIdentifier($"{BucketTable}_{bucket}")}";
        protected override string QualifiedGlobalTable() => $"\"main\".{QuoteIdentifier(GlobalTable)}";
        protected override string QuoteIdentifier(string name) => $"\"{name}\"";
    }
}
