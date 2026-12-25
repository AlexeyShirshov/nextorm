using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteBucketMigrationTests
{
    [Fact]
    public void Explicit_bucket_history_is_independent_of_owner()
    {
        using var westHistory = new TemporaryMigrationHistory();
        using var northHistory = new TemporaryMigrationHistory();
        var west = BucketOptions("east", "west");
        var north = BucketOptions("east", "west", "north");
        ((IShardRouter)west.EntityVariantResolver).GetShard(52).Should().Be("west");
        ((IShardRouter)north.EntityVariantResolver).GetShard(52).Should().Be("north");
        var variant = new MappingVariant("52");
        var westInitial = GenerateSqlite(west, westHistory, typeof(BucketEntry))!.Value;
        var northInitial = GenerateSqlite(north, northHistory, typeof(BucketEntry))!.Value;
        westInitial.Version.Should().Be(1);
        westInitial.Sql.Should().Contain("CREATE TABLE \"main\".\"ledger_entries_52\"")
            .And.Contain("\"description\" TEXT NOT NULL").And.Contain("PRIMARY KEY (\"entry_id\")");
        northInitial.Should().Be(westInitial);
        Save(westHistory, westInitial);
        Save(northHistory, northInitial);
        GenerateSqlite(north, westHistory, typeof(BucketEntry)).Should().BeNull();
        GenerateSqlite(west, northHistory, typeof(BucketEntry)).Should().BeNull();
        var westNext = GenerateSqlite(west, westHistory, typeof(ExpandedBucketEntry))!.Value;
        var northNext = GenerateSqlite(north, northHistory, typeof(ExpandedBucketEntry))!.Value;
        westNext.Version.Should().Be(2);
        westNext.Sql.Should().Contain("ALTER TABLE \"main\".\"ledger_entries_52\" ADD COLUMN \"note\" TEXT;");
        northNext.Should().Be(westNext);
        Save(westHistory, westNext);
        GenerateSqlite(north, westHistory, typeof(ExpandedBucketEntry)).Should().BeNull();
        GenerateSqlite(west, westHistory, typeof(BucketEntry), true)!.Value.Sql.Should().Contain(
            "ALTER TABLE \"main\".\"ledger_entries_52\" DROP COLUMN \"note\";");

        (long Version, string Sql, string Snapshot)? GenerateSqlite(DataContextBuilder options, TemporaryMigrationHistory history,
            Type model, bool remove = false) => SqliteMigrationHistory.GenerateForVariant(options, variant, history.Sql, history.Snapshots, remove, model);

        static void Save(TemporaryMigrationHistory history, (long Version, string Sql, string Snapshot) value)
        {
            File.WriteAllText(Path.Combine(history.Sql, $"{value.Version}_migration.sql"), value.Sql);
            File.WriteAllText(Path.Combine(history.Snapshots, $"{value.Version}_migration.snapshot.json"), value.Snapshot);
        }

        static DataContextBuilder BucketOptions(params string[] shards)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
            foreach (var shard in shards)
                topology.AddShard(shard, $"Data Source={shard}.invalid");
            return new DataContextBuilder().UseSharding(topology);
        }
    }

    [Fact]
    public void Shared_bucket_initial_and_replay_do_not_depend_on_bucket_or_owner()
    {
        using var history = new TemporaryMigrationHistory();
        var first = CreateOptions("west");
        var second = CreateOptions("north");
        var initial = Generate(first, 52)!.Value;
        initial.Version.Should().Be(1);
        initial.Sql.Should().Be("-- +goose Up\n-- +goose envsub on\nCREATE TABLE \"main\".\"ledger_entries_${BUCKET}\" (\n"
            + "    \"entry_id\" INTEGER NOT NULL,\n    \"description\" TEXT NOT NULL,\n    PRIMARY KEY (\"entry_id\")\n);\n-- +goose envsub off\n");
        initial.Snapshot.Should().Contain("\"Table\":\"ledger_entries_${BUCKET}\"")
            .And.NotContain("ledger_entries_52").And.NotContain("ledger_entries_53");
        Generate(second, 53).Should().Be(initial);
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        Generate(first, 52).Should().BeNull();
        Generate(second, 53).Should().BeNull();
        FluentActions.Invoking(() => Generate(first, -1)).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("bucketId");
        FluentActions.Invoking(() => SqliteMigrationHistory.GenerateBucketInitial(
            first, 52, history.Sql, history.Snapshots, typeof(ExpandedBucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*only an unchanged Initial snapshot*");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, int id)
            => SqliteMigrationHistory.GenerateBucketInitial(options, id, history.Sql, history.Snapshots, typeof(BucketEntry));

        static DataContextBuilder CreateOptions(string owner)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
            topology.AddShard(owner, $"Data Source={owner}.invalid");
            return new DataContextBuilder().UseSharding(topology);
        }
    }

    [Fact]
    public void Schema_per_bucket_placement_is_refused_with_a_table_suffix_diagnostic()
    {
        using var history = new TemporaryMigrationHistory();
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Data Source=west.invalid");
        var options = new DataContextBuilder().UseSharding(topology);
        FluentActions.Invoking(() => SqliteMigrationHistory.GenerateBucketInitial(
                options, 52, history.Sql, history.Snapshots, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*TableSuffix*");
        FluentActions.Invoking(() => SqliteMigrationHistory.GenerateMixedBucketUpgrade(
                options, 52, 1, Path.Combine(history.Sql, "missing.snapshot.json"), typeof(Category), typeof(Entry)))
            .Should().Throw<NotSupportedException>().WithMessage("*TableSuffix*");
    }

    [Fact]
    public void Ordinary_generate_rejects_a_sharded_model()
    {
        using var history = new TemporaryMigrationHistory();
        var topology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
        topology.AddShard("west", "Data Source=west.invalid");
        var options = new DataContextBuilder().UseSharding(topology);
        FluentActions.Invoking(() => SqliteMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*sharded*GenerateForVariant*");
    }

    [Fact]
    public void Shared_initial_advances_to_one_snapshot_and_two_scoped_scripts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var topology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
            topology.AddShard("west", "Data Source=west.invalid");
            var options = new DataContextBuilder().UseSharding(topology);
            var input = Path.Combine(root.FullName, "1_initial.snapshot.json");
            var initial = SqliteMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(BucketEntry))!.Value;
            File.WriteAllText(input, initial.Snapshot);

            var release = SqliteMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));
            SqliteMigrationHistory.GenerateMixedBucketUpgrade(options, 53, 1, input,
                typeof(Category), typeof(Entry)).Should().Be(release);
            release.Version.Should().Be(2);
            release.GlobalSql.Should().Be("-- +goose Up\nCREATE TABLE \"main\".\"ledger_categories\" (\n"
                + "    \"category_id\" INTEGER NOT NULL,\n    PRIMARY KEY (\"category_id\")\n);\n");
            release.BucketSql.Should().Be("-- +goose Up\n-- +goose envsub on\n"
                + "ALTER TABLE \"main\".\"ledger_entries_${BUCKET}\" ADD COLUMN \"external_ref\" TEXT;\n-- +goose envsub off\n");
            release.Snapshot.Should().Contain("\"Table\":\"ledger_entries_${BUCKET}\"")
                .And.Contain("\"Name\":\"external_ref\",\"Type\":\"TEXT\",\"Nullable\":true,\"Key\":false")
                .And.Contain("\"Table\":\"ledger_categories\"");
            FluentActions.Invoking(() => SqliteMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1,
                input, typeof(Category), typeof(BucketEntry)))
                .Should().Throw<NotSupportedException>().WithMessage("*changes in both*");
            File.ReadAllText(input).Should().Be(initial.Snapshot);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Shared_and_mixed_sql_apply_to_two_bucket_tables_in_one_database()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var topology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
            topology.AddShard("west", "Data Source=west.invalid");
            var options = new DataContextBuilder().UseSharding(topology);
            var initial = SqliteMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(BucketEntry))!.Value;
            var input = Path.Combine(root.FullName, "1_initial.snapshot.json");
            File.WriteAllText(input, initial.Snapshot);
            var mixed = SqliteMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));

            var dbPath = Path.Combine(root.FullName, "buckets.db");
            using (var connection = new SqliteConnection($"Data Source={dbPath}"))
            {
                connection.Open();
                Execute(connection, mixed.GlobalSql);
                foreach (var bucket in new[] { 52, 53 })
                {
                    // The goose binary is unavailable on this host; envsub substitution is the
                    // documented textual ${BUCKET} replacement performed here before execution.
                    Execute(connection, initial.Sql.Replace("${BUCKET}", bucket.ToString(), StringComparison.Ordinal));
                    Execute(connection, mixed.BucketSql.Replace("${BUCKET}", bucket.ToString(), StringComparison.Ordinal));
                }

                var tables = new List<string>();
                using (var query = connection.CreateCommand())
                {
                    query.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
                    using var reader = query.ExecuteReader();
                    while (reader.Read())
                        tables.Add(reader.GetString(0));
                }
                tables.Should().Contain("ledger_categories").And.Contain("ledger_entries_52").And.Contain("ledger_entries_53");

                using var insert = connection.CreateCommand();
                insert.CommandText = "INSERT INTO \"ledger_entries_53\" (\"entry_id\", \"description\", \"external_ref\") VALUES (53, 'live', 'ref-53'); "
                    + "SELECT \"description\" || '/' || \"external_ref\" FROM \"ledger_entries_53\" WHERE \"entry_id\" = 53;";
                insert.ExecuteScalar().Should().Be("live/ref-53");
            }
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            root.Delete(recursive: true);
        }

        static void Execute(SqliteConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }

    [SqlTable("ledger_entries")]
    [ShardKey(nameof(Id))]
    public sealed class BucketEntry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
    }

    [SqlTable("ledger_entries")]
    [ShardKey(nameof(Id))]
    public sealed class ExpandedBucketEntry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
        [Column("note")] public string? Note { get; set; }
    }

    [SqlTable("ledger_categories")]
    public sealed class Category
    {
        [Key, Column("category_id")] public int Id { get; set; }
    }

    [SqlTable("ledger_entries")]
    [ShardKey(nameof(Id))]
    public sealed class Entry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
        [Column("external_ref")] public string? ExternalRef { get; set; }
    }

    private sealed class TemporaryMigrationHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public string Sql => _root.CreateSubdirectory("sql").FullName;
        public string Snapshots => _root.CreateSubdirectory("snapshots").FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }
}
