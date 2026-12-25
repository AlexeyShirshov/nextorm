using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerBucketMigrationTests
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
        var westInitial = GenerateSs(west, westHistory, typeof(BucketEntry))!.Value;
        var northInitial = GenerateSs(north, northHistory, typeof(BucketEntry))!.Value;
        westInitial.Version.Should().Be(1);
        westInitial.Sql.Should().Contain("CREATE TABLE [bucket_52].[ledger_entries]")
            .And.Contain("[description] nvarchar(max) NOT NULL").And.Contain("PRIMARY KEY ([entry_id])");
        northInitial.Should().Be(westInitial);
        Save(westHistory, westInitial);
        Save(northHistory, northInitial);
        GenerateSs(north, westHistory, typeof(BucketEntry)).Should().BeNull();
        GenerateSs(west, northHistory, typeof(BucketEntry)).Should().BeNull();
        var westNext = GenerateSs(west, westHistory, typeof(ExpandedBucketEntry))!.Value;
        var northNext = GenerateSs(north, northHistory, typeof(ExpandedBucketEntry))!.Value;
        westNext.Version.Should().Be(2);
        westNext.Sql.Should().Contain("ALTER TABLE [bucket_52].[ledger_entries] ADD [note] nvarchar(max);");
        northNext.Should().Be(westNext);
        Save(westHistory, westNext);
        GenerateSs(north, westHistory, typeof(ExpandedBucketEntry)).Should().BeNull();
        GenerateSs(west, westHistory, typeof(BucketEntry), true)!.Value.Sql.Should().Contain(
            "ALTER TABLE [bucket_52].[ledger_entries] DROP COLUMN [note];");

        (long Version, string Sql, string Snapshot)? GenerateSs(DataContextBuilder options, TemporaryMigrationHistory history,
            Type model, bool remove = false) => SqlServerMigrationHistory.GenerateForVariant(options, variant, history.Sql, history.Snapshots, remove, model);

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
        initial.Sql.Should().Be("-- +goose Up\n-- +goose envsub on\nCREATE TABLE [bucket_${BUCKET}].[ledger_entries] (\n"
            + "    [entry_id] int NOT NULL,\n    [description] nvarchar(max) NOT NULL,\n    PRIMARY KEY ([entry_id])\n);\n-- +goose envsub off\n");
        initial.Snapshot.Should().Contain("\"Table\":\"ledger_entries\"").And.NotContain("bucket_52").And.NotContain("bucket_53");
        Generate(second, 53).Should().Be(initial);
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        Generate(first, 52).Should().BeNull();
        Generate(second, 53).Should().BeNull();
        FluentActions.Invoking(() => Generate(first, -1)).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("bucketId");
        FluentActions.Invoking(() => SqlServerMigrationHistory.GenerateBucketInitial(
            first, 52, history.Sql, history.Snapshots, typeof(ExpandedBucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*only an unchanged Initial snapshot*");
        using var suffixHistory = new TemporaryMigrationHistory();
        var suffixTopology = new ShardTopology(128, BucketPlacementMode.TableSuffix);
        suffixTopology.AddShard("west", "Server=west.invalid;Database=unused");
        var suffixOptions = new DataContextBuilder().UseSharding(suffixTopology);
        FluentActions.Invoking(() => SqlServerMigrationHistory.GenerateBucketInitial(
            suffixOptions, 52, suffixHistory.Sql, suffixHistory.Snapshots, typeof(BucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*matching bucket-local*");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, int id)
            => SqlServerMigrationHistory.GenerateBucketInitial(options, id, history.Sql, history.Snapshots, typeof(BucketEntry));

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
        FluentActions.Invoking(() => SqlServerMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(BucketEntry)))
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
            var initial = SqlServerMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(BucketEntry))!.Value;
            File.WriteAllText(input, initial.Snapshot);

            var release = SqlServerMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));
            SqlServerMigrationHistory.GenerateMixedBucketUpgrade(options, 53, 1, input,
                typeof(Category), typeof(Entry)).Should().Be(release);
            release.Version.Should().Be(2);
            release.GlobalSql.Should().Be("-- +goose Up\nCREATE TABLE [dbo].[ledger_categories] (\n"
                + "    [category_id] int NOT NULL,\n    PRIMARY KEY ([category_id])\n);\n");
            release.BucketSql.Should().Be("-- +goose Up\n-- +goose envsub on\n"
                + "ALTER TABLE [bucket_${BUCKET}].[ledger_entries] ADD [external_ref] nvarchar(max);\n-- +goose envsub off\n");
            release.Snapshot.Should().Contain("\"Schema\":\"bucket_${BUCKET}\"")
                .And.Contain("\"Name\":\"external_ref\",\"Type\":\"nvarchar(max)\",\"Nullable\":true,\"Key\":false")
                .And.Contain("\"Schema\":\"dbo\",\"Table\":\"ledger_categories\"");
            FluentActions.Invoking(() => SqlServerMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1,
                input, typeof(Category), typeof(BucketEntry)))
                .Should().Throw<NotSupportedException>().WithMessage("*changes in both*");
            File.ReadAllText(input).Should().Be(initial.Snapshot);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("ledger_other", false)]
    [InlineData("ledger", true)]
    public void Explicit_fk_is_generated_only_within_one_physical_database(string principalDatabase, bool allowed)
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Server=offline.invalid;Database=ledger");
        topology.AddShard("a", $"Server=offline.invalid;Database={principalDatabase}");
        topology.Ring.GetShard(52).Should().Be("west");
        topology.Ring.GetShard(53).Should().Be("a");
        var options = new DataContextBuilder().UseSharding(topology)
            .UseVariantResolver(new LedgerVariants());
        var key = new SqlServerMigrationForeignKey("fk_ledger_entries_category", "bucket_52", "ledger_entries",
            "category_id", "bucket_53", "ledger_categories", "category_id");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            (long Version, string Sql, string Snapshot)? result = null;
            var refusal = Record.Exception(() =>
            {
                result = SqlServerMigrationHistory.GenerateWithForeignKey(options, root.FullName, root.FullName,
                    key, typeof(ForeignKeyEntry), typeof(ForeignKeyCategory));
            });

            if (allowed)
            {
                refusal.Should().BeNull();
                result.Should().NotBeNull();
                result!.Value.Sql.Should().Contain("FOREIGN KEY ([category_id]) REFERENCES [bucket_53].[ledger_categories] ([category_id])");
                result.Value.Snapshot.Should().Contain("\"ForeignKeys\":").And.Contain(key.Name);
            }
            else
            {
                refusal.Should().BeOfType<NotSupportedException>();
                (refusal?.Message).Should().Contain("cross-database")
                    .And.Contain("bucket_52.ledger_entries.category_id")
                    .And.Contain("bucket_53.ledger_categories.category_id");
                result.Should().BeNull();
                Directory.GetFiles(root.FullName, "*.sql").Should().BeEmpty();
                Directory.GetFiles(root.FullName, "*.json").Should().BeEmpty();
            }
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
