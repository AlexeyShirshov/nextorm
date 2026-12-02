using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerMigrationHistoryTests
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
            var initial = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            var transition = SqlServerMigrationHistory.Generate(options, sql, snapshots, true, typeof(Renamed))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Contain("data loss: dropping column [dbo].[stock].[note]")
                .And.Contain("ADD [memo] nvarchar(max);").And.NotContain("RENAME COLUMN");
            var migration = Path.Combine(sql, "2_rename.sql");
            const string edited = """
                -- +goose Up
                EXEC sp_rename N'dbo.stock.note', N'memo', N'COLUMN';
                -- +goose Down
                EXEC sp_rename N'dbo.stock.memo', N'note', N'COLUMN';
                """;
            File.WriteAllText(migration, edited);
            var snapshot = Path.Combine(snapshots, "2_rename.snapshot.json");
            File.WriteAllText(snapshot, transition.Snapshot);
            SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Renamed)).Should().BeNull();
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
    public void Offline_history_generates_initial_additions_and_explicit_removals()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            void Save((long Version, string Sql, string Snapshot) value)
            {
                File.WriteAllText(Path.Combine(sql, $"{value.Version}_generated.sql"), value.Sql);
                File.WriteAllText(Path.Combine(snapshots, $"{value.Version}_generated.snapshot.json"), value.Snapshot);
            }

            var initial = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            initial.Sql.Should().Contain("[dbo].[stock]").And.Contain("[stored_number] bigint NOT NULL");
            Save(initial);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var added = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Audit))!.Value;
            added.Version.Should().Be(3);
            added.Sql.Should().Contain("ADD [note] nvarchar(max);").And.Contain("CREATE TABLE [dbo].[audit]");
            Save(added);
            var removed = SqlServerMigrationHistory.Generate(options, sql, snapshots, true, typeof(Base))!.Value;
            removed.Sql.Should().Contain("data loss: dropping table [dbo].[audit]")
                .And.Contain("data loss: dropping column [dbo].[stock].[note]");
            Save(removed);
            SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)).Should().BeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class Base
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberConverter))]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    public sealed class Expanded
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberConverter))]
        public int Number { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("audit")]
    public sealed class Audit
    {
        public int Quantity { get; set; }
    }

    public sealed class NumberConverter : ValueConverter<int, long>
    {
        public override long ConvertToProvider(int model) => model;
        public override int ConvertFromProvider(long provider) => checked((int)provider);
    }
}
