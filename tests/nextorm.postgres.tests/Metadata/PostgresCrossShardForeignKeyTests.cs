using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class PostgresCrossShardForeignKeyTests
{
    [Theory]
    [InlineData("ledger_other", false)]
    [InlineData("ledger", true)]
    public void Explicit_fk_is_generated_only_within_one_physical_database(string principalDatabase, bool allowed)
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Host=offline.invalid;Database=ledger");
        topology.AddShard("a", $"Host=offline.invalid;Database={principalDatabase}");
        topology.Ring.GetShard(52).Should().Be("west");
        topology.Ring.GetShard(53).Should().Be("a");
        var options = new DataContextBuilder().UsePostgres().UseSharding(topology)
            .UseVariantResolver(new LedgerVariants());
        var key = new PostgresMigrationForeignKey("fk_ledger_entries_category", "bucket_52", "ledger_entries",
            "category_id", "bucket_53", "ledger_categories", "category_id");
        var root = Directory.CreateTempSubdirectory();
        try
        {
            (long Version, string Sql, string Snapshot)? result = null;
            var refusal = Record.Exception(() =>
            {
                result = PostgresMigrationHistory.GenerateWithForeignKey(options, root.FullName, root.FullName,
                    key, typeof(Entry), typeof(Category));
            });

            if (allowed)
            {
                refusal.Should().BeNull();
                result.Should().NotBeNull();
                result!.Value.Sql.Should().Contain("FOREIGN KEY (\"category_id\") REFERENCES \"bucket_53\".\"ledger_categories\" (\"category_id\")");
                result.Value.Snapshot.Should().Contain("\"ForeignKeys\":").And.Contain(key.Name);
            }
            else
            {
                var (sql, snapshot) = (result?.Sql, result?.Snapshot);
                using var scope = new FluentAssertions.Execution.AssertionScope();
                refusal.Should().BeOfType<NotSupportedException>();
                (refusal?.Message).Should()
                    .Contain("cross-database").And.Contain("bucket_52.ledger_entries.category_id")
                    .And.Contain("bucket_53.ledger_categories.category_id");
                sql.Should().BeNull();
                snapshot.Should().BeNull();
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private sealed class LedgerVariants : IEntityVariantResolver
    {
        public NextORM.Core.MappingVariant Resolve(Type entityType) => new(entityType == typeof(Entry) ? "52" : "53");
        public NextORM.Core.MappingVariant Resolve(Type entityType, object entity) => Resolve(entityType);
        public NextORM.Core.MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => Resolve(entityType);
    }

    [Table("ledger_entries")]
    [ShardKey(nameof(Id))]
    public sealed class Entry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("category_id")] public int CategoryId { get; set; }
    }

    [Table("ledger_categories")]
    [ShardKey(nameof(Id))]
    public sealed class Category
    {
        [Key, Column("category_id")] public int Id { get; set; }
    }
}
