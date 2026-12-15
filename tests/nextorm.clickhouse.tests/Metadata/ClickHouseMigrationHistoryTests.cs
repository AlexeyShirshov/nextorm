using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.ClickHouse;

namespace NextORM.ClickHouse.Tests;

public sealed class ClickHouseMigrationHistoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Explicit_physical_foreign_key_is_refused_offline_without_changing_history(bool existingHistory)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            Type[] models = [typeof(ForeignKeyChild), typeof(ForeignKeyParent)];
            var initial = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, models)!.Value;
            initial.Sql.Should().Contain("`fk_parent_id`").And.NotContain("FOREIGN KEY");
            if (existingHistory)
            {
                File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
                File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            }
            var before = CaptureHistory(root);
            var request = new ClickHouseMigrationForeignKey("fk_child_parent", "fk_child", "fk_parent_id", "fk_parent", "id");

            FluentActions.Invoking(() => ClickHouseMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, request, models))
                .Should().Throw<NotSupportedException>()
                .WithMessage("ClickHouse foreign key 'fk_child_parent' from 'fk_child.fk_parent_id' to 'fk_parent.id': a physical referential integrity constraint is not supported.");

            CaptureHistory(root).Should().Equal(before);
            var ordinary = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, models);
            if (existingHistory)
                ordinary.Should().BeNull();
            else
                ordinary.Should().Be(initial);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Offline_string_to_int32_refusal_leaves_history_unchanged()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var before = CaptureHistory(root);

            var refusal = FluentActions.Invoking(() => ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(ConvertedNote)))
                .Should().Throw<NotSupportedException>().Which;
            refusal.Message.Should().Contain("ClickHouse").And.Contain("`stock`.`note`")
                .And.Contain("String to Int32").And.Contain("manual migration")
                .And.Contain("existing values").And.Contain("cannot be converted").And.Contain("outside the Int32 range");
            CaptureHistory(root).Should().Equal(before);
            ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename)).Should().BeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Offline_nullable_string_to_string_refusal_leaves_history_unchanged()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var before = CaptureHistory(root);

            var refusal = FluentActions.Invoking(() => ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(RequiredNote)))
                .Should().Throw<NotSupportedException>().Which;
            refusal.Message.Should().Contain("ClickHouse").And.Contain("`stock`.`note`")
                .And.Contain("Nullable(String) to String").And.Contain("manual migration")
                .And.Contain("handle existing NULL values").And.Contain("before removing Nullable");
            CaptureHistory(root).Should().Equal(before);
            ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename)).Should().BeNull();

            var additive = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(AddedMemo))!.Value;
            additive.Version.Should().Be(3);
            additive.Sql.Should().Contain("ADD COLUMN `memo` Nullable(String);").And.NotContain("MODIFY COLUMN");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class RequiredNote
    {
        public int Id { get; set; }
        [Column("note")]
        public string Note { get; set; } = null!;
    }

    [SqlTable("stock")]
    public sealed class AddedMemo
    {
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
        [Column("memo")]
        public string? Memo { get; set; }
    }

    [SqlTable("stock")]
    public sealed class ConvertedNote
    {
        public int Id { get; set; }
        [Column("note")]
        public int? Note { get; set; }
    }

    private static string[] CaptureHistory(DirectoryInfo root) =>
        Directory.GetFiles(root.FullName, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => $"{Path.GetRelativePath(root.FullName, path)}:{Convert.ToHexString(File.ReadAllBytes(path))}").ToArray();

    [SqlTable("fk_child")]
    public sealed class ForeignKeyChild
    {
        [Column("fk_parent_id")]
        public int ParentId { get; set; }
    }

    [SqlTable("fk_parent")]
    public sealed class ForeignKeyParent
    {
        [Column("id")]
        public int Id { get; set; }
    }

    [Fact]
    public void Offline_ambiguous_column_rename_warns_and_accepts_the_unedited_target_snapshot()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            var transition = ClickHouseMigrationHistory.Generate(options, sql, snapshots, true, typeof(Renamed))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Contain("data loss: dropping column `stock`.`note`")
                .And.Contain("ADD COLUMN `memo` Nullable(String);").And.NotContain("RENAME COLUMN");
            var migration = Path.Combine(sql, "2_rename.sql");
            const string edited = """
                -- +goose NO TRANSACTION
                -- +goose Up
                ALTER TABLE `stock` RENAME COLUMN `note` TO `memo`;
                -- +goose Down
                ALTER TABLE `stock` RENAME COLUMN `memo` TO `note`;
                """;
            File.WriteAllText(migration, edited);
            var snapshot = Path.Combine(snapshots, "2_rename.snapshot.json");
            File.WriteAllText(snapshot, transition.Snapshot);
            ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(Renamed)).Should().BeNull();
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

            var initial = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            initial.Sql.Should().Contain("`stock`").And.Contain("`stored_number` Int64");
            Save(initial);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var added = ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Audit))!.Value;
            added.Version.Should().Be(3);
            added.Sql.Should().Contain("ADD COLUMN `note` Nullable(String);").And.Contain("CREATE TABLE `audit`");
            Save(added);
            var removed = ClickHouseMigrationHistory.Generate(options, sql, snapshots, true, typeof(Base))!.Value;
            removed.Sql.Should().Contain("data loss: dropping table `audit`")
                .And.Contain("data loss: dropping column `stock`.`note`");
            Save(removed);
            ClickHouseMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)).Should().BeNull();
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
