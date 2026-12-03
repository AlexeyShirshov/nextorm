using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.MariaDb.Tests;

public sealed class MariaDbNullabilityTransitionTests
{
    [Fact]
    public void Nullable_text_to_not_null_is_rejected_offline_without_changing_migration_history()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Before))!.Value;
            var original = new Dictionary<string, string>
            {
                [Path.Combine(sql, $"{initial.Version}_initial.sql")] = initial.Sql,
                [Path.Combine(snapshots, $"{initial.Version}_initial.snapshot.json")] = initial.Snapshot,
                [Path.Combine(sql, "2_manual.sql")] = "-- +goose Up\nSELECT 1;\n",
            };
            foreach (var (path, text) in original)
                File.WriteAllText(path, text);

            var refusal = FluentActions.Invoking(() =>
                MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(After)))
                .Should().Throw<NotSupportedException>();
            refusal.Which.Message.Should().Contain("MariaDB").And.Contain("`stock`.`note`")
                .And.Contain("TEXT NULL to TEXT NOT NULL").And.Contain("manual migration")
                .And.Contain("handle existing NULL values").And.Contain("before setting NOT NULL");
            Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories).Should().BeEquivalentTo(original.Keys);
            foreach (var (path, text) in original)
                File.ReadAllText(path).Should().Be(text);

            var additive = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded))!.Value;
            additive.Version.Should().Be(3);
            additive.Sql.Should().Contain("ADD COLUMN `memo` text;").And.NotContain("MODIFY COLUMN");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class Before
    {
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("stock")]
    public sealed class After
    {
        public int Id { get; set; }
        [Column("note")]
        public string Note { get; set; } = null!;
    }

    [SqlTable("stock")]
    public sealed class Expanded
    {
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
        [Column("memo")]
        public string? Memo { get; set; }
    }
}
