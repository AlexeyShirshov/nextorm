using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;
using NextORM.MySql;

namespace NextORM.MariaDb.Tests;

public sealed class MariaDbBucketMigrationTests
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
        var westInitial = GenerateMariaDb(west, westHistory, typeof(BucketEntry))!.Value;
        var northInitial = GenerateMariaDb(north, northHistory, typeof(BucketEntry))!.Value;
        westInitial.Version.Should().Be(1);
        westInitial.Sql.Should().Contain("CREATE TABLE `bucket_52`.`ledger_entries`")
            .And.Contain("`description` text NOT NULL").And.Contain("PRIMARY KEY (`entry_id`)");
        northInitial.Should().Be(westInitial);
        Save(westHistory, westInitial);
        Save(northHistory, northInitial);
        GenerateMariaDb(north, westHistory, typeof(BucketEntry)).Should().BeNull();
        GenerateMariaDb(west, northHistory, typeof(BucketEntry)).Should().BeNull();
        var westNext = GenerateMariaDb(west, westHistory, typeof(ExpandedBucketEntry))!.Value;
        var northNext = GenerateMariaDb(north, northHistory, typeof(ExpandedBucketEntry))!.Value;
        westNext.Version.Should().Be(2);
        westNext.Sql.Should().Contain("ALTER TABLE `bucket_52`.`ledger_entries` ADD COLUMN `note` text;");
        northNext.Should().Be(westNext);
        Save(westHistory, westNext);
        GenerateMariaDb(north, westHistory, typeof(ExpandedBucketEntry)).Should().BeNull();
        GenerateMariaDb(west, westHistory, typeof(BucketEntry), true)!.Value.Sql.Should().Contain(
            "ALTER TABLE `bucket_52`.`ledger_entries` DROP COLUMN `note`;");

        (long Version, string Sql, string Snapshot)? GenerateMariaDb(DataContextBuilder options, TemporaryMigrationHistory history,
            Type model, bool remove = false) => MariaDbMigrationHistory.GenerateForVariant(options, variant, history.Sql, history.Snapshots, remove, model);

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
        initial.Sql.Should().Be("-- +goose Up\n-- +goose envsub on\nCREATE TABLE `bucket_${BUCKET}`.`ledger_entries` (\n"
            + "    `entry_id` int NOT NULL,\n    `description` text NOT NULL,\n    PRIMARY KEY (`entry_id`)\n);\n-- +goose envsub off\n");
        initial.Snapshot.Should().Contain("\"Provider\":\"mariadb\"").And.NotContain("bucket_52").And.NotContain("bucket_53");
        Generate(second, 53).Should().Be(initial);
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        Generate(first, 52).Should().BeNull();
        Generate(second, 53).Should().BeNull();
        FluentActions.Invoking(() => Generate(first, -1)).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("bucketId");
        FluentActions.Invoking(() => MariaDbMigrationHistory.GenerateBucketInitial(
            first, 52, history.Sql, history.Snapshots, typeof(ExpandedBucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*only an unchanged Initial snapshot*");
        using var suffixHistory = new TemporaryMigrationHistory();
        var suffixTopology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
        suffixTopology.AddShard("west", "Server=west.invalid;Database=unused");
        var suffixOptions = new DataContextBuilder().UseSharding(suffixTopology);
        FluentActions.Invoking(() => MariaDbMigrationHistory.GenerateBucketInitial(
            suffixOptions, 52, suffixHistory.Sql, suffixHistory.Snapshots, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*matching bucket-local*");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, int id)
            => MariaDbMigrationHistory.GenerateBucketInitial(options, id, history.Sql, history.Snapshots, typeof(BucketEntry));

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
        FluentActions.Invoking(() => MariaDbMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(BucketEntry)))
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
            var initial = MariaDbMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(BucketEntry))!.Value;
            File.WriteAllText(input, initial.Snapshot);

            var release = MariaDbMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));
            MariaDbMigrationHistory.GenerateMixedBucketUpgrade(options, 53, 1, input,
                typeof(Category), typeof(Entry)).Should().Be(release);
            release.Version.Should().Be(2);
            release.GlobalSql.Should().Be("-- +goose Up\nCREATE TABLE `ledger_categories` (\n"
                + "    `category_id` int NOT NULL,\n    PRIMARY KEY (`category_id`)\n);\n");
            release.BucketSql.Should().Be("-- +goose Up\n-- +goose envsub on\n"
                + "ALTER TABLE `bucket_${BUCKET}`.`ledger_entries` ADD COLUMN `external_ref` text;\n-- +goose envsub off\n");
            release.Snapshot.Should().Contain("\"Schema\":\"bucket_${BUCKET}\"")
                .And.Contain("\"Name\":\"external_ref\",\"Type\":\"text\",\"Nullable\":true,\"Key\":false")
                .And.Contain("\"Schema\":\"\",\"Table\":\"ledger_categories\"");
            FluentActions.Invoking(() => MariaDbMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1,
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
    public void Cross_database_foreign_key_is_refused_without_artifacts()
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Server=offline.invalid;Database=ledger_a");
        topology.AddShard("a", "Server=offline.invalid;Database=ledger_b");
        topology.Ring.GetShard(52).Should().Be("west");
        topology.Ring.GetShard(53).Should().Be("a");
        var options = new DataContextBuilder().UseSharding(topology)
            .UseVariantResolver(new LedgerVariants());
        var key = new MySqlMigrationForeignKey("fk_ledger_entries_category", "bucket_52", "ledger_entries",
            "category_id", "bucket_53", "ledger_categories", "category_id");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            (long Version, string Sql, string Snapshot)? result = null;
            var refusal = Record.Exception(() =>
            {
                result = MariaDbMigrationHistory.GenerateWithForeignKey(options, root.FullName, root.FullName,
                    key, typeof(ForeignKeyEntry), typeof(ForeignKeyCategory));
            });
            refusal.Should().BeOfType<NotSupportedException>();
            (refusal?.Message).Should().Contain("bucket_52.ledger_entries.category_id")
                .And.Contain("bucket_53.ledger_categories.category_id").And.Contain("one database");
            result.Should().BeNull();
            Directory.GetFiles(root.FullName, "*.sql").Should().BeEmpty();
            Directory.GetFiles(root.FullName, "*.json").Should().BeEmpty();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class LedgerVariants : IEntityVariantResolver
    {
        public MappingVariant Resolve(Type entityType) => new(entityType == typeof(ForeignKeyEntry) ? "52" : "53");
        public MappingVariant Resolve(Type entityType, object entity) => Resolve(entityType);
        public MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => Resolve(entityType);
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
