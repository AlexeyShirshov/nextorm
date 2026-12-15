using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

public sealed class ClickHouseBucketMigrationTests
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
        var westInitial = GenerateCh(west, westHistory, typeof(BucketEntry))!.Value;
        var northInitial = GenerateCh(north, northHistory, typeof(BucketEntry))!.Value;
        westInitial.Version.Should().Be(1);
        westInitial.Sql.Should().Contain("CREATE TABLE `bucket_52`.`ledger_entries`")
            .And.Contain("`description` String").And.Contain("ORDER BY (`entry_id`)");
        northInitial.Should().Be(westInitial);
        Save(westHistory, westInitial);
        Save(northHistory, northInitial);
        GenerateCh(north, westHistory, typeof(BucketEntry)).Should().BeNull();
        GenerateCh(west, northHistory, typeof(BucketEntry)).Should().BeNull();
        var westNext = GenerateCh(west, westHistory, typeof(ExpandedBucketEntry))!.Value;
        var northNext = GenerateCh(north, northHistory, typeof(ExpandedBucketEntry))!.Value;
        westNext.Version.Should().Be(2);
        westNext.Sql.Should().Contain("ALTER TABLE `bucket_52`.`ledger_entries` ADD COLUMN `note` Nullable(String);");
        northNext.Should().Be(westNext);
        Save(westHistory, westNext);
        GenerateCh(north, westHistory, typeof(ExpandedBucketEntry)).Should().BeNull();
        GenerateCh(west, westHistory, typeof(BucketEntry), true)!.Value.Sql.Should().Contain(
            "ALTER TABLE `bucket_52`.`ledger_entries` DROP COLUMN `note`;");

        (long Version, string Sql, string Snapshot)? GenerateCh(DataContextBuilder options, TemporaryMigrationHistory history,
            Type model, bool remove = false) => ClickHouseMigrationHistory.GenerateForVariant(options, variant, history.Sql, history.Snapshots, remove, model);

        static void Save(TemporaryMigrationHistory history, (long Version, string Sql, string Snapshot) value)
        {
            File.WriteAllText(Path.Combine(history.Sql, $"{value.Version}_migration.sql"), value.Sql);
            File.WriteAllText(Path.Combine(history.Snapshots, $"{value.Version}_migration.snapshot.json"), value.Snapshot);
        }

        static DataContextBuilder BucketOptions(params string[] shards)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            foreach (var shard in shards)
                topology.AddShard(shard, $"Server={shard}.invalid;Database=unused");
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
        initial.Sql.Should().Be("-- +goose NO TRANSACTION\n-- +goose Up\n-- +goose envsub on\nCREATE TABLE `bucket_${BUCKET}`.`ledger_entries` (\n"
            + "    `entry_id` Int32,\n    `description` String\n) ENGINE = MergeTree ORDER BY (`entry_id`);\n-- +goose envsub off\n");
        initial.Snapshot.Should().Contain("\"Table\":\"ledger_entries\"").And.NotContain("bucket_52").And.NotContain("bucket_53");
        Generate(second, 53).Should().Be(initial);
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        Generate(first, 52).Should().BeNull();
        Generate(second, 53).Should().BeNull();
        FluentActions.Invoking(() => Generate(first, -1)).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("bucketId");
        FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateBucketInitial(
            first, 52, history.Sql, history.Snapshots, typeof(ExpandedBucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*only an unchanged Initial snapshot*");
        using var suffixHistory = new TemporaryMigrationHistory();
        var suffixTopology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
        suffixTopology.AddShard("west", "Server=west.invalid;Database=unused");
        var suffixOptions = new DataContextBuilder().UseSharding(suffixTopology);
        FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateBucketInitial(
            suffixOptions, 52, suffixHistory.Sql, suffixHistory.Snapshots, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*matching bucket-local*");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, int id)
            => ClickHouseMigrationHistory.GenerateBucketInitial(options, id, history.Sql, history.Snapshots, typeof(BucketEntry));

        static DataContextBuilder CreateOptions(string owner)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            topology.AddShard(owner, $"Server={owner}.invalid;Database=unused");
            return new DataContextBuilder().UseSharding(topology);
        }
    }

    [Fact]
    public void Ordinary_generate_rejects_a_sharded_model()
    {
        using var history = new TemporaryMigrationHistory();
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Server=west.invalid;Database=unused");
        var options = new DataContextBuilder().UseSharding(topology);
        FluentActions.Invoking(() => ClickHouseMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*sharded*GenerateForVariant*");
    }

    [Fact]
    public void Shared_initial_advances_to_one_snapshot_and_two_scoped_scripts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            topology.AddShard("west", "Server=west.invalid;Database=unused");
            var options = new DataContextBuilder().UseSharding(topology);
            var input = Path.Combine(root.FullName, "1_initial.snapshot.json");
            var initial = ClickHouseMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(BucketEntry))!.Value;
            File.WriteAllText(input, initial.Snapshot);

            var release = ClickHouseMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));
            ClickHouseMigrationHistory.GenerateMixedBucketUpgrade(options, 53, 1, input,
                typeof(Category), typeof(Entry)).Should().Be(release);
            release.Version.Should().Be(2);
            release.GlobalSql.Should().Be("-- +goose NO TRANSACTION\n-- +goose Up\nCREATE TABLE `ledger_categories` (\n"
                + "    `category_id` Int32\n) ENGINE = MergeTree ORDER BY (`category_id`);\n");
            release.BucketSql.Should().Be("-- +goose NO TRANSACTION\n-- +goose Up\n-- +goose envsub on\n"
                + "ALTER TABLE `bucket_${BUCKET}`.`ledger_entries` ADD COLUMN `external_ref` Nullable(String);\n-- +goose envsub off\n");
            release.Snapshot.Should().Contain("\"Schema\":\"bucket_${BUCKET}\"")
                .And.Contain("\"Name\":\"external_ref\",\"Type\":\"String\",\"Nullable\":true,\"Key\":false")
                .And.Contain("\"Schema\":\"\",\"Table\":\"ledger_categories\"");
            FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1,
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
    public void Foreign_key_opt_in_and_opt_out_boundary()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder();
        var initial = ClickHouseMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ForeignKeyEntry), typeof(ForeignKeyCategory))!.Value;
        // No explicit opt-in: ordinary generation manages no foreign key.
        initial.Sql.Should().NotContain("FOREIGN KEY").And.NotContain("REFERENCES");
        initial.Snapshot.Should().NotContain("ForeignKey");

        // Explicit opt-out is the same ordinary path: it still emits no FK management.
        ClickHouseMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ForeignKeyEntry), typeof(ForeignKeyCategory)).Should().Be(initial);

        // Explicit opt-in request for a physical FK: concrete refusal, no artifacts, never a success claim.
        var request = new ClickHouseMigrationForeignKey("fk_ledger_entries_category", "ledger_entries",
            "category_id", "ledger_categories", "category_id");
        FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateWithForeignKey(options, history.Sql, history.Snapshots,
                request, typeof(ForeignKeyEntry), typeof(ForeignKeyCategory)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("ClickHouse foreign key 'fk_ledger_entries_category' from 'ledger_entries.category_id' to 'ledger_categories.category_id': a physical referential integrity constraint is not supported.");
        Directory.GetFiles(history.Sql).Should().BeEmpty();
        Directory.GetFiles(history.Snapshots).Should().BeEmpty();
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

    [SqlTable("ledger_entries")]
    [ShardKey(nameof(Id))]
    public sealed class ForeignKeyEntry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("category_id")] public int CategoryId { get; set; }
    }

    [SqlTable("ledger_categories")]
    [ShardKey(nameof(Id))]
    public sealed class ForeignKeyCategory
    {
        [Key, Column("category_id")] public int Id { get; set; }
    }

    private sealed class TemporaryMigrationHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public string Sql => _root.CreateSubdirectory("sql").FullName;
        public string Snapshots => _root.CreateSubdirectory("snapshots").FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }
}
