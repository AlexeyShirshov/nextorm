using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using M = NextORM.Sqlite.Tests.SqliteAdditiveMigrationTests;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteMigrationHistoryTests
{
    [Fact]
    public void Offline_ambiguous_column_rename_warns_and_accepts_the_unedited_target_snapshot()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = SqliteMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            var transition = SqliteMigrationHistory.Generate(options, sql, snapshots, true, typeof(Renamed))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Contain("data loss: dropping column \"main\".\"stock\".\"note\"")
                .And.Contain("ADD COLUMN \"memo\" TEXT;").And.NotContain("RENAME COLUMN");
            var migration = Path.Combine(sql, "2_rename.sql");
            const string edited = """
                -- +goose Up
                ALTER TABLE "main"."stock" RENAME COLUMN "note" TO "memo";
                -- +goose Down
                ALTER TABLE "main"."stock" RENAME COLUMN "memo" TO "note";
                """;
            File.WriteAllText(migration, edited);
            var snapshot = Path.Combine(snapshots, "2_rename.snapshot.json");
            File.WriteAllText(snapshot, transition.Snapshot);
            SqliteMigrationHistory.Generate(options, sql, snapshots, false, typeof(Renamed)).Should().BeNull();
            File.ReadAllText(snapshot).Should().Be(transition.Snapshot);
            File.ReadAllText(migration).Should().Be(edited);
            Directory.GetFiles(sql).Should().HaveCount(2);
            Directory.GetFiles(snapshots).Should().HaveCount(2);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class BeforeRename
    {
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("stock")]
    public sealed class Renamed
    {
        public int Id { get; set; }
        [Column("memo")]
        public string? Memo { get; set; }
    }

    [Fact]
    public void History_uses_matching_snapshot_but_reserves_manual_versions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var o = new DataContextBuilder();
            var initial = SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.Before), typeof(M.NewTable))!.Value;
            initial.Version.Should().Be(1);
            initial.Sql.Should().Contain("CREATE TABLE \"main\".\"inventory\"").And.Contain("CREATE TABLE \"main\".\"audit_log\"");
            File.WriteAllText(Path.Combine(sql, "00001_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "00001_initial.snapshot.json"), initial.Snapshot);
            File.WriteAllText(Path.Combine(sql, "00009_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.NewTable), typeof(M.Before)).Should().BeNull();
            var next = SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.After), typeof(M.NewTable))!.Value;
            next.Version.Should().Be(10);
            next.Sql.Should().Contain("ADD COLUMN").And.NotContain("CREATE TABLE");
            Directory.GetFiles(sql).Should().HaveCount(2);
            File.WriteAllText(Path.Combine(snapshots, "00100_other.snapshot.json"), initial.Snapshot);
            FluentActions.Invoking(() => SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.After)))
                .Should().Throw<InvalidDataException>().WithMessage("*no unique matching SQL migration*00100_other*");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
