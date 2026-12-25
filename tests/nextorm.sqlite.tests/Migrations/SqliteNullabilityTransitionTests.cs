using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteNullabilityTransitionTests
{
    [Fact]
    public void Nullable_text_to_not_null_requires_manual_migration_without_changing_history()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = SqliteMigrationHistory.Generate(options, sql, snapshots, false, typeof(Before))!.Value;
            var initialPath = Path.Combine(sql, "1_initial.sql");
            var snapshotPath = Path.Combine(snapshots, "1_initial.snapshot.json");
            var manualPath = Path.Combine(sql, "2_manual.sql");
            const string manualSql = "-- +goose Up\nSELECT 1;\n";
            File.WriteAllText(initialPath, initial.Sql);
            File.WriteAllText(snapshotPath, initial.Snapshot);
            File.WriteAllText(manualPath, manualSql);

            FluentActions.Invoking(() => SqliteMigrationHistory.Generate(options, sql, snapshots, false, typeof(After)))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*SQLite*stock.quantity*TEXT NULL to TEXT NOT NULL*manual migration*existing NULL*before setting NOT NULL*");

            Directory.GetFiles(sql).Should().BeEquivalentTo([initialPath, manualPath]);
            Directory.GetFiles(snapshots).Should().BeEquivalentTo([snapshotPath]);
            File.ReadAllText(initialPath).Should().Be(initial.Sql);
            File.ReadAllText(snapshotPath).Should().Be(initial.Snapshot);
            File.ReadAllText(manualPath).Should().Be(manualSql);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Table("stock")]
    public sealed class Before
    {
        [Column("quantity")]
        public string? Quantity { get; set; }
    }

    [Table("stock")]
    public sealed class After
    {
        [Column("quantity")]
        public string Quantity { get; set; } = string.Empty;
    }
}
