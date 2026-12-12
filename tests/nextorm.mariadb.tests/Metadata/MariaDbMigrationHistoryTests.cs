using System.Text.Json;
using NextORM.MySql;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.MariaDb.Tests;

public sealed class MariaDbMigrationHistoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Explicit_foreign_key_is_additive_and_survives_disabling_management(bool existing)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            Type[] models = [typeof(Base), typeof(Principal)];
            var key = new MySqlMigrationForeignKey("stock_parent", "", "stock", "stored_number",
                "", "parents", "id");
            void Save((long Version, string Sql, string Snapshot) value)
            {
                File.WriteAllText(Path.Combine(sql, $"{value.Version}_generated.sql"), value.Sql);
                File.WriteAllText(Path.Combine(snapshots, $"{value.Version}_generated.snapshot.json"), value.Snapshot);
            }

            var initial = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, models)!.Value;
            initial.Sql.Should().NotContain("FOREIGN KEY");
            const string manual = "-- +goose Up\nALTER TABLE `stock` ADD CONSTRAINT `manual_parent` FOREIGN KEY (`stored_number`) REFERENCES `parents` (`id`);\n";
            var manualPath = Path.Combine(sql, "2_manual.sql");
            if (existing)
            {
                Save(initial);
                File.WriteAllText(manualPath, manual);
            }

            var generated = MariaDbMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models)!.Value;
            generated.Version.Should().Be(existing ? 3 : 1);
            generated.Sql.Should().Contain("ADD CONSTRAINT `stock_parent` FOREIGN KEY (`stored_number`) REFERENCES `parents` (`id`)")
                .And.NotContain("DROP").And.NotContain("manual_parent");
            generated.Sql.Contains("CREATE TABLE", StringComparison.Ordinal).Should().Be(!existing);
            if (!existing)
                generated.Sql.Should().Contain("ENGINE=InnoDB");
            using var snapshot = System.Text.Json.JsonDocument.Parse(generated.Snapshot);
            snapshot.RootElement.GetProperty("Provider").GetString().Should().Be("mariadb");
            var keys = snapshot.RootElement.GetProperty("ForeignKeys");
            keys.GetArrayLength().Should().Be(1);
            keys[0].Deserialize<MySqlMigrationForeignKey>().Should().Be(key);
            Save(generated);
            MariaDbMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models).Should().BeNull();
            var expanded = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Principal))!.Value;
            expanded.Sql.Should().NotContain("CONSTRAINT");
            expanded.Snapshot.Should().Contain("\"stock_parent\"");
            if (existing)
                File.ReadAllText(manualPath).Should().Be(manual);

            var invalid = key with { PrincipalColumn = "missing" };
            FluentActions.Invoking(() => MariaDbMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, invalid, models))
                .Should().Throw<NotSupportedException>().WithMessage("*MariaDB foreign key 'stock_parent'*parents.missing*single-column primary key*");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("parents")]
    public sealed class Principal
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public long Id { get; set; }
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
            var initial = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            var transition = MariaDbMigrationHistory.Generate(options, sql, snapshots, true, typeof(Renamed))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Contain("data loss: dropping column `stock`.`note`")
                .And.Contain("ADD COLUMN `memo` text;").And.NotContain("RENAME COLUMN");
            var migration = Path.Combine(sql, "2_rename.sql");
            const string edited = """
                -- +goose Up
                ALTER TABLE `stock` RENAME COLUMN `note` TO `memo`;
                -- +goose Down
                ALTER TABLE `stock` RENAME COLUMN `memo` TO `note`;
                """;
            File.WriteAllText(migration, edited);
            var snapshot = Path.Combine(snapshots, "2_rename.snapshot.json");
            File.WriteAllText(snapshot, transition.Snapshot);
            MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Renamed)).Should().BeNull();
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

    [Fact]
    public void Offline_text_to_int_refusal_preserves_history_and_allows_nullable_addition()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            var initialPath = Path.Combine(sql, "1_initial.sql");
            var snapshotPath = Path.Combine(snapshots, "1_initial.snapshot.json");
            var manualPath = Path.Combine(sql, "2_manual.sql");
            const string manual = "-- +goose Up\nSELECT 1;\n";
            File.WriteAllText(initialPath, initial.Sql);
            File.WriteAllText(snapshotPath, initial.Snapshot);
            File.WriteAllText(manualPath, manual);

            FluentActions.Invoking(() => MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(IntegerNote)))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*MariaDB*`stock`.`note`*TEXT to INT*conversion rule*manual migration*existing data*unconvertible values*outside the INT range*");

            Directory.GetFiles(sql).Should().BeEquivalentTo(new[] { initialPath, manualPath });
            Directory.GetFiles(snapshots).Should().BeEquivalentTo(new[] { snapshotPath });
            File.ReadAllText(initialPath).Should().Be(initial.Sql);
            File.ReadAllText(snapshotPath).Should().Be(initial.Snapshot);
            File.ReadAllText(manualPath).Should().Be(manual);

            var addition = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(AdditionalNote))!.Value;
            addition.Version.Should().Be(3);
            addition.Sql.Should().Contain("ADD COLUMN `memo` text;").And.NotContain("MODIFY");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class IntegerNote
    {
        public int Id { get; set; }
        [Column("note")]
        public int? Note { get; set; }
    }

    [SqlTable("stock")]
    public sealed class AdditionalNote
    {
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
        [Column("memo")]
        public string? Memo { get; set; }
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

            var initial = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            initial.Sql.Should().Contain("`stock`").And.Contain("`stored_number` bigint NOT NULL");
            Save(initial);
            var prior = Path.Combine(snapshots, "1_generated.snapshot.json");
            File.WriteAllText(prior, initial.Snapshot.Replace("\"mariadb\"", "\"mysql\"", StringComparison.Ordinal));
            FluentActions.Invoking(() => MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)))
                .Should().Throw<System.Text.Json.JsonException>().WithMessage("Expected a MariaDB migration snapshot.");
            File.WriteAllText(prior, initial.Snapshot);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var added = MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Audit))!.Value;
            added.Version.Should().Be(3);
            added.Sql.Should().Contain("ADD COLUMN `note` text;").And.Contain("CREATE TABLE `audit`");
            Save(added);
            var removed = MariaDbMigrationHistory.Generate(options, sql, snapshots, true, typeof(Base))!.Value;
            removed.Sql.Should().Contain("data loss: dropping table `audit`")
                .And.Contain("data loss: dropping column `stock`.`note`");
            Save(removed);
            MariaDbMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)).Should().BeNull();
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
