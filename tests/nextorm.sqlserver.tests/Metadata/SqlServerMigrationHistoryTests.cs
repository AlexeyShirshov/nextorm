using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.SqlServer;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerMigrationHistoryTests
{
    [Fact]
    public void Offline_text_to_int_refusal_preserves_history()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var initial = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename))!.Value;
            var initialPath = Path.Combine(sql, "1_initial.sql");
            var snapshotPath = Path.Combine(snapshots, "1_initial.snapshot.json");
            var manualPath = Path.Combine(sql, "2_manual.sql");
            const string manual = "-- +goose Up\nSELECT 1;\n";
            File.WriteAllText(initialPath, initial.Sql);
            File.WriteAllText(snapshotPath, initial.Snapshot);
            File.WriteAllText(manualPath, manual);

            FluentActions.Invoking(() => SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(WithIntegerNote)))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*SQL Server*[dbo].[stock].[note]*nvarchar(max)*int*manual migration*conversion*non-convertible*out-of-range*");

            Directory.GetFiles(sql).Should().BeEquivalentTo(new[] { initialPath, manualPath });
            Directory.GetFiles(snapshots).Should().Equal(snapshotPath);
            File.ReadAllText(initialPath).Should().Be(initial.Sql);
            File.ReadAllText(manualPath).Should().Be(manual);
            File.ReadAllText(snapshotPath).Should().Be(initial.Snapshot);
            SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(BeforeRename)).Should().BeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [SqlTable("stock")]
    public sealed class WithIntegerNote
    {
        public int Id { get; set; }

        [Column("note")]
        public int? Note { get; set; }
    }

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
            var key = new SqlServerMigrationForeignKey("stock_parent", "dbo", "stock", "stored_number",
                "dbo", "parents", "id");
            void Save((long Version, string Sql, string Snapshot) value)
            {
                File.WriteAllText(Path.Combine(sql, $"{value.Version}_generated.sql"), value.Sql);
                File.WriteAllText(Path.Combine(snapshots, $"{value.Version}_generated.snapshot.json"), value.Snapshot);
            }

            var initial = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, models)!.Value;
            initial.Sql.Should().NotContain("FOREIGN KEY");
            const string manual = "-- +goose Up\nALTER TABLE [dbo].[stock] ADD CONSTRAINT [manual_parent] FOREIGN KEY ([stored_number]) REFERENCES [dbo].[parents] ([id]);\n";
            var manualPath = Path.Combine(sql, "2_manual.sql");
            if (existing)
            {
                Save(initial);
                File.WriteAllText(manualPath, manual);
            }

            var generated = SqlServerMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models)!.Value;
            generated.Version.Should().Be(existing ? 3 : 1);
            generated.Sql.Should().Contain("ADD CONSTRAINT [stock_parent] FOREIGN KEY ([stored_number]) REFERENCES [dbo].[parents] ([id])")
                .And.NotContain("DROP").And.NotContain("manual_parent");
            generated.Sql.Contains("CREATE TABLE", StringComparison.Ordinal).Should().Be(!existing);
            generated.Snapshot.Should().Contain("\"ForeignKeys\"").And.Contain("\"stock_parent\"");
            Save(generated);
            SqlServerMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models).Should().BeNull();
            var expanded = SqlServerMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Principal))!.Value;
            expanded.Sql.Should().NotContain("CONSTRAINT");
            expanded.Snapshot.Should().Contain("\"stock_parent\"");
            if (existing)
                File.ReadAllText(manualPath).Should().Be(manual);

            var invalid = key with { PrincipalColumn = "missing" };
            FluentActions.Invoking(() => SqlServerMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, invalid, models))
                .Should().Throw<NotSupportedException>().WithMessage("*SQL Server foreign key 'stock_parent'*parents.missing*single-column primary key*");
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
