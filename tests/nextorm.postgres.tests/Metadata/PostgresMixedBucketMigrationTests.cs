using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class PostgresMixedBucketMigrationTests
{
    [Fact]
    public void Shared_initial_advances_to_one_snapshot_and_two_scoped_scripts()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            topology.AddShard("west", "Host=west.invalid;Database=unused");
            var options = new DataContextBuilder().UsePostgres().UseSharding(topology);
            var input = Path.Combine(root.FullName, "1_initial.snapshot.json");
            var initial = PostgresMigrationHistory.GenerateBucketInitial(options, 52, root.FullName,
                root.FullName, typeof(PostgresMigrationHistoryTests.BucketEntry))!.Value;
            var accepted = Environment.GetEnvironmentVariable("NEXTORM_MIXED_INITIAL_SNAPSHOT");
            if (accepted is not null)
                File.ReadAllText(accepted).Should().Be(initial.Snapshot);
            File.WriteAllText(input, accepted is null ? initial.Snapshot : File.ReadAllText(accepted));

            var release = PostgresMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1, input,
                typeof(Category), typeof(Entry));
            PostgresMigrationHistory.GenerateMixedBucketUpgrade(options, 53, 1, input,
                typeof(Category), typeof(Entry)).Should().Be(release);
            release.Version.Should().Be(2);
            release.GlobalSql.Should().Be("-- +goose Up\nCREATE TABLE \"public\".\"ledger_categories\" (\n"
                + "    \"category_id\" integer NOT NULL,\n    PRIMARY KEY (\"category_id\")\n);\n");
            release.BucketSql.Should().Be("-- +goose Up\n-- +goose envsub on\n"
                + "ALTER TABLE \"bucket_${BUCKET}\".\"ledger_entries\" ADD COLUMN \"external_ref\" text;\n-- +goose envsub off\n");
            release.Snapshot.Should().Contain("\"Schema\":\"bucket_${BUCKET}\"")
                .And.Contain("\"Name\":\"external_ref\",\"Type\":\"text\",\"Nullable\":true,\"Key\":false")
                .And.Contain("\"Schema\":\"public\",\"Table\":\"ledger_categories\"");
            FluentActions.Invoking(() => PostgresMigrationHistory.GenerateMixedBucketUpgrade(options, 52, 1,
                input, typeof(Category), typeof(PostgresMigrationHistoryTests.BucketEntry)))
                .Should().Throw<NotSupportedException>().WithMessage("*changes in both public and bucket scope*");
            File.ReadAllText(input).Should().Be(initial.Snapshot);

            var output = Environment.GetEnvironmentVariable("NEXTORM_MIXED_OUTPUT");
            if (output is not null)
            {
                Directory.CreateDirectory(Path.Combine(output, "global"));
                Directory.CreateDirectory(Path.Combine(output, "bucket"));
                File.WriteAllText(Path.Combine(output, "global", $"{release.Version}_mixed.sql"), release.GlobalSql);
                File.WriteAllText(Path.Combine(output, "bucket", $"{release.Version}_mixed.sql"), release.BucketSql);
                File.WriteAllText(Path.Combine(output, $"{release.Version}_mixed.snapshot.json"), release.Snapshot);
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Table("ledger_categories", Schema = "public")]
    public sealed class Category
    {
        [Key, Column("category_id")] public int Id { get; set; }
    }

    [Table("ledger_entries", Schema = "ledger")]
    [ShardKey(nameof(Id))]
    public sealed class Entry
    {
        [Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
        [Column("external_ref")] public string? ExternalRef { get; set; }
    }
}
