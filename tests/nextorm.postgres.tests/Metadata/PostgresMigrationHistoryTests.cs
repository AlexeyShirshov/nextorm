using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Postgres.Tests;

public sealed class PostgresMigrationHistoryTests
{
    [Fact]
    public void Offline_text_to_not_null_requires_manual_migration_and_leaves_history_unchanged()
    {
        using var root = new TemporaryMigrationHistory();
        var options = new DataContextBuilder();
        var initial = PostgresMigrationHistory.Generate(options, root.Sql, root.Snapshots, false, typeof(NullableTextStock))!.Value;
        var files = new Dictionary<string, byte[]>
        {
            [Path.Combine(root.Sql, "1_initial.sql")] = System.Text.Encoding.UTF8.GetBytes(initial.Sql),
            [Path.Combine(root.Sql, "2_manual.sql")] = "-- +goose Up\nSELECT 1;\n"u8.ToArray(),
            [Path.Combine(root.Snapshots, "1_initial.snapshot.json")] = System.Text.Encoding.UTF8.GetBytes(initial.Snapshot),
        };
        foreach (var (path, content) in files)
            File.WriteAllBytes(path, content);

        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, root.Sql, root.Snapshots, false, typeof(TextStock)))
            .Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL*stock*value*NOT NULL*manual migration*existing NULL*before setting NOT NULL*");
        Directory.GetFiles(root.Sql).Concat(Directory.GetFiles(root.Snapshots)).Should().BeEquivalentTo(files.Keys);
        foreach (var (path, content) in files)
            File.ReadAllBytes(path).Should().Equal(content);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Offline_text_to_integer_requires_manual_conversion_and_leaves_history_unchanged(bool nullable)
    {
        using var root = new TemporaryMigrationHistory();
        var options = new DataContextBuilder();
        var initial = PostgresMigrationHistory.Generate(options, root.Sql, root.Snapshots, false, nullable ? typeof(NullableTextStock) : typeof(TextStock))!.Value;
        var files = new Dictionary<string, string>
        {
            [Path.Combine(root.Sql, "1_initial.sql")] = initial.Sql,
            [Path.Combine(root.Sql, "2_manual.sql")] = "-- +goose Up\nSELECT 1;\n",
            [Path.Combine(root.Snapshots, "1_initial.snapshot.json")] = initial.Snapshot,
        };
        foreach (var (path, content) in files)
            File.WriteAllText(path, content);

        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, root.Sql, root.Snapshots, false,
                nullable ? typeof(NullableIntegerStock) : typeof(IntegerStock)))
            .Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL*stock*value*text*integer*explicit conversion rule*manual migration*existing values*cannot be converted*");
        Directory.GetFiles(root.Sql).Concat(Directory.GetFiles(root.Snapshots)).Should().BeEquivalentTo(files.Keys);
        foreach (var (path, content) in files)
            File.ReadAllText(path).Should().Be(content);
    }

    [Fact]
    public void Explicit_bucket_history_is_independent_of_owner()
    {
        using var westHistory = new TemporaryMigrationHistory();
        using var northHistory = new TemporaryMigrationHistory();
        var west = BucketOptions("east", "west");
        var north = BucketOptions("east", "west", "north");
        ((IShardRouter)west.EntityVariantResolver).GetShard(52).Should().Be("west");
        ((IShardRouter)north.EntityVariantResolver).GetShard(52).Should().Be("north");
        var variant = new global::NextORM.Core.MappingVariant("52");
        var westInitial = Generate(west, westHistory, typeof(BucketEntry))!.Value;
        var northInitial = Generate(north, northHistory, typeof(BucketEntry))!.Value;
        westInitial.Version.Should().Be(1);
        westInitial.Sql.Should().Contain("CREATE TABLE \"bucket_52\".\"ledger_entries\"")
            .And.Contain("\"description\" text NOT NULL").And.Contain("PRIMARY KEY (\"entry_id\")");
        northInitial.Should().Be(westInitial);
        Save(westHistory, westInitial);
        Save(northHistory, northInitial);
        Generate(north, westHistory, typeof(BucketEntry)).Should().BeNull();
        Generate(west, northHistory, typeof(BucketEntry)).Should().BeNull();
        var westNext = Generate(west, westHistory, typeof(ExpandedBucketEntry))!.Value;
        var northNext = Generate(north, northHistory, typeof(ExpandedBucketEntry))!.Value;
        westNext.Version.Should().Be(2);
        westNext.Sql.Should().Contain("ALTER TABLE \"bucket_52\".\"ledger_entries\" ADD COLUMN \"note\" text;");
        northNext.Should().Be(westNext);
        Save(westHistory, westNext);
        Generate(north, westHistory, typeof(ExpandedBucketEntry)).Should().BeNull();
        Generate(north, westHistory, typeof(BucketEntry), true)!.Value.Sql.Should().Contain(
            "ALTER TABLE \"bucket_52\".\"ledger_entries\" DROP COLUMN \"note\";");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, TemporaryMigrationHistory history,
            Type model, bool remove = false) => PostgresMigrationHistory.GenerateForVariant(options, variant, history.Sql, history.Snapshots, remove, model);

        static void Save(TemporaryMigrationHistory history, (long Version, string Sql, string Snapshot) value)
        {
            File.WriteAllText(Path.Combine(history.Sql, $"{value.Version}_migration.sql"), value.Sql);
            File.WriteAllText(Path.Combine(history.Snapshots, $"{value.Version}_migration.snapshot.json"), value.Snapshot);
        }

        static DataContextBuilder BucketOptions(params string[] shards)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            foreach (var shard in shards)
                topology.AddShard(shard, $"Host={shard}.invalid;Database=unused");
            return new DataContextBuilder().UsePostgres().UseSharding(topology);
        }
    }

    [Fact]
    public void Ordinary_history_retains_initial_and_no_change_replay()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(OrdinaryEntry))!.Value;
        initial.Version.Should().Be(1);
        initial.Sql.Should().Be("-- +goose Up\nCREATE TABLE \"public\".\"ledger_entries\" (\n    \"entry_id\" integer NOT NULL,\n    \"description\" text NOT NULL,\n    PRIMARY KEY (\"entry_id\")\n);\n");
        initial.Snapshot.Should().Be("""{"Provider":"postgresql","Tables":[{"Schema":"public","Table":"ledger_entries","Columns":[{"Name":"entry_id","Type":"integer","Nullable":false,"Key":true},{"Name":"description","Type":"text","Nullable":false,"Key":false}]}]}""" + "\n");
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(OrdinaryEntry)).Should().BeNull();
    }

    [Fact]
    public void Shared_bucket_initial_and_replay_do_not_depend_on_bucket_or_owner()
    {
        using var history = new TemporaryMigrationHistory();
        var first = CreateOptions("west");
        var second = CreateOptions("north");
        var initial = Generate(first, 52)!.Value;
        initial.Version.Should().Be(1);
        initial.Sql.Should().Be("-- +goose Up\n-- +goose envsub on\nCREATE TABLE \"bucket_${BUCKET}\".\"ledger_entries\" (\n"
            + "    \"entry_id\" integer NOT NULL,\n    \"description\" text NOT NULL,\n    PRIMARY KEY (\"entry_id\")\n);\n-- +goose envsub off\n");
        initial.Snapshot.Should().Contain("\"Table\":\"ledger_entries\"").And.NotContain("bucket_52").And.NotContain("bucket_53");
        Generate(second, 53).Should().Be(initial);
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        Generate(first, 52).Should().BeNull();
        Generate(second, 53).Should().BeNull();
        FluentActions.Invoking(() => Generate(first, -1)).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("bucketId");
        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateBucketInitial(
            first, 52, history.Sql, history.Snapshots, typeof(ExpandedBucketEntry)))
            .Should().Throw<NotSupportedException>().WithMessage("*only an unchanged Initial snapshot*");

        (long Version, string Sql, string Snapshot)? Generate(DataContextBuilder options, int id)
            => PostgresMigrationHistory.GenerateBucketInitial(options, id, history.Sql, history.Snapshots, typeof(BucketEntry));

        static DataContextBuilder CreateOptions(string owner)
        {
            var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
            topology.AddShard(owner, $"Host={owner}.invalid;Database=unused");
            return new DataContextBuilder().UsePostgres().UseSharding(topology);
        }
    }

    [Table("ledger_entries", Schema = "ledger")]
    public sealed class OrdinaryEntry
    {
        [System.ComponentModel.DataAnnotations.Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
    }

    [Table("ledger_entries", Schema = "ledger")]
    [ShardKey(nameof(Id))]
    public sealed class BucketEntry
    {
        [System.ComponentModel.DataAnnotations.Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
    }

    [Table("ledger_entries", Schema = "ledger")]
    [ShardKey(nameof(Id))]
    public sealed class ExpandedBucketEntry
    {
        [System.ComponentModel.DataAnnotations.Key, Column("entry_id")] public int Id { get; set; }
        [Column("description")] public string Description { get; set; } = "";
        [Column("note")] public string? Note { get; set; }
    }

    private sealed class TemporaryMigrationHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public string Sql => _root.CreateSubdirectory("sql").FullName;
        public string Snapshots => _root.CreateSubdirectory("snapshots").FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }

    [SqlTable("stock")]
    public sealed class TextStock
    {
        [Column("value")]
        public string Value { get; set; } = "";
    }

    [SqlTable("stock")]
    public sealed class NullableTextStock
    {
        [Column("value")]
        public string? Value { get; set; }
    }

    [SqlTable("stock")]
    public sealed class IntegerStock
    {
        [Column("value")]
        public int Value { get; set; }
    }

    [SqlTable("stock")]
    public sealed class NullableIntegerStock
    {
        [Column("value")]
        public int? Value { get; set; }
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
            var key = new PostgresMigrationForeignKey("stock_parent", "public", "stock", "stored_number",
                "public", "parents", "id");
            void Save((long Version, string Sql, string Snapshot) value)
            {
                File.WriteAllText(Path.Combine(sql, $"{value.Version}_generated.sql"), value.Sql);
                File.WriteAllText(Path.Combine(snapshots, $"{value.Version}_generated.snapshot.json"), value.Snapshot);
            }

            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false, models)!.Value;
            initial.Sql.Should().NotContain("FOREIGN KEY");
            const string manual = "-- +goose Up\nALTER TABLE \"public\".\"stock\" ADD CONSTRAINT \"manual_parent\" FOREIGN KEY (\"stored_number\") REFERENCES \"public\".\"parents\" (\"id\");\n";
            var manualPath = Path.Combine(sql, "2_manual.sql");
            if (existing)
            {
                Save(initial);
                File.WriteAllText(manualPath, manual);
            }

            var generated = PostgresMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models)!.Value;
            generated.Version.Should().Be(existing ? 3 : 1);
            generated.Sql.Should().Contain("ADD CONSTRAINT \"stock_parent\" FOREIGN KEY (\"stored_number\") REFERENCES \"public\".\"parents\" (\"id\")")
                .And.NotContain("DROP").And.NotContain("manual_parent");
            generated.Sql.Contains("CREATE TABLE", StringComparison.Ordinal).Should().Be(!existing);
            generated.Snapshot.Should().Contain("\"ForeignKeys\"").And.Contain("\"stock_parent\"");
            Save(generated);
            PostgresMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, key, models).Should().BeNull();
            var expanded = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Principal))!.Value;
            expanded.Sql.Should().NotContain("CONSTRAINT");
            expanded.Snapshot.Should().Contain("\"stock_parent\"");
            if (existing)
                File.ReadAllText(manualPath).Should().Be(manual);

            var invalid = key with { PrincipalColumn = "missing" };
            FluentActions.Invoking(() => PostgresMigrationHistory.GenerateWithForeignKey(options, sql, snapshots, invalid, models))
                .Should().Throw<NotSupportedException>().WithMessage("*PostgreSQL foreign key 'stock_parent'*parents.missing*single-column primary key*");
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

            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base))!.Value;
            initial.Sql.Should().Contain("\"public\".\"stock\"").And.Contain("\"stored_number\" bigint NOT NULL");
            Save(initial);
            File.WriteAllText(Path.Combine(sql, "2_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            var added = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded), typeof(Audit))!.Value;
            added.Version.Should().Be(3);
            added.Sql.Should().Contain("ADD COLUMN \"note\" text;").And.Contain("CREATE TABLE \"public\".\"audit\"");
            Save(added);
            var removed = PostgresMigrationHistory.Generate(options, sql, snapshots, true, typeof(Base))!.Value;
            removed.Sql.Should().Contain("data loss: dropping table \"public\".\"audit\"")
                .And.Contain("data loss: dropping column \"public\".\"stock\".\"note\"");
            Save(removed);
            PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Base)).Should().BeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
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
            var initial = PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Expanded))!.Value;
            File.WriteAllText(Path.Combine(sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            var transition = PostgresMigrationHistory.Generate(options, sql, snapshots, true, typeof(Renamed))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Contain("data loss: dropping column \"public\".\"stock\".\"note\"")
                .And.Contain("ADD COLUMN \"memo\" text;").And.NotContain("RENAME COLUMN");
            var migration = Path.Combine(sql, "2_rename.sql");
            const string edited = """
                -- +goose Up
                ALTER TABLE "public"."stock" RENAME COLUMN "note" TO "memo";
                -- +goose Down
                ALTER TABLE "public"."stock" RENAME COLUMN "memo" TO "note";
                """;
            File.WriteAllText(migration, edited);
            var snapshot = Path.Combine(snapshots, "2_rename.snapshot.json");
            File.WriteAllText(snapshot, transition.Snapshot);
            PostgresMigrationHistory.Generate(options, sql, snapshots, false, typeof(Renamed)).Should().BeNull();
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
    public void Offline_explicit_column_rename_generates_native_rename()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameBefore))!.Value;
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

        var transition = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameAfter))!.Value;

        transition.Version.Should().Be(2);
        transition.Sql.Should().Contain("ALTER TABLE \"public\".\"rename_records\" RENAME COLUMN \"remark\" TO \"memo\";")
            .And.NotContain("DROP COLUMN").And.NotContain("ADD COLUMN");
        transition.Snapshot.Should().Contain("\"Name\":\"memo\"").And.NotContain("\"Name\":\"remark\"");
    }

    [Fact]
    public void Offline_column_rename_requires_explicit_hint()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameBefore))!.Value;
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                false, typeof(ColumnRenameAfterWithoutHint)))
            .Should().Throw<NotSupportedException>().WithMessage("*cannot change or remove*remark*");
    }

    [Fact]
    public void Offline_column_rename_does_not_match_a_same_named_table_in_another_schema()
    {
        // TableAttribute.Schema is not projected by the default metadata provider (see
        // Ordinary_history_retains_initial_and_no_change_replay), so the other-schema previous
        // snapshot is supplied directly: the public rename hint must not consume it.
        var options = new DataContextBuilder().UsePostgres();
        const string previousSnapshot = """{"Provider":"postgresql","Tables":[{"Schema":"other","Table":"rename_records","Columns":[{"Name":"id","Type":"integer","Nullable":false,"Key":true},{"Name":"remark","Type":"text","Nullable":true,"Key":false}]}]}""" + "\n";

        FluentActions.Invoking(() => PostgresMigrationDiff.Generate(options, previousSnapshot,
                [typeof(ColumnRenameAfter)]))
            .Should().Throw<NotSupportedException>().WithMessage("*cannot remove or rename*rename_records*");
    }

    [Fact]
    public void Offline_column_rename_hint_rejects_missing_or_incompatible_sources()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameBefore))!.Value;
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                false, typeof(ColumnRenameMissingSource)))
            .Should().Throw<NotSupportedException>().WithMessage("*missing column 'absent'*schema 'public'*");
        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                false, typeof(ColumnRenameIncompatible)))
            .Should().Throw<NotSupportedException>().WithMessage("*incompatible*previous column 'remark'*");
        File.ReadAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json")).Should().Be(initial.Snapshot);
        Directory.GetFiles(history.Sql).Should().ContainSingle();
        Directory.GetFiles(history.Snapshots).Should().ContainSingle();
    }

    [Fact]
    public void Offline_column_rename_hint_rejects_conflicting_and_ambiguous_mappings()
    {
        using (var history = new TemporaryMigrationHistory())
        {
            var options = new DataContextBuilder().UsePostgres();
            var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
                typeof(ColumnRenameConflictBefore))!.Value;
            File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                    false, typeof(ColumnRenameConflictAfter)))
                .Should().Throw<NotSupportedException>().WithMessage("*conflicts with existing columns*");
        }

        using (var history = new TemporaryMigrationHistory())
        {
            var options = new DataContextBuilder().UsePostgres();
            var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
                typeof(ColumnRenameBefore))!.Value;
            File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

            FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                    false, typeof(ColumnRenameDuplicateSource)))
                .Should().Throw<NotSupportedException>().WithMessage("*mapped to more than one new column*");
        }
    }

    [Fact]
    public void Offline_column_rename_hint_rejects_an_unrelated_schema_change()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameBefore))!.Value;
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

        FluentActions.Invoking(() => PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots,
                false, typeof(ColumnRenameAfterWithNote)))
            .Should().Throw<NotSupportedException>().WithMessage("*rename must be the only change*");
        Directory.GetFiles(history.Sql).Should().ContainSingle();
        Directory.GetFiles(history.Snapshots).Should().ContainSingle();
    }

    [Fact]
    public void Offline_column_rename_preserves_managed_foreign_key_snapshot()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var key = new PostgresMigrationForeignKey("rename_parent", "public", "rename_children", "parent_remark",
            "public", "rename_parents", "remark");
        var initial = PostgresMigrationHistory.GenerateWithForeignKey(options, history.Sql, history.Snapshots,
            key, typeof(RenameParentBefore), typeof(RenameChild))!.Value;
        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);

        var transition = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(RenameParentAfter), typeof(RenameChild))!.Value;

        transition.Sql.Should().Contain("RENAME COLUMN \"remark\" TO \"memo\"")
            .And.NotContain("DROP CONSTRAINT").And.NotContain("ADD CONSTRAINT");
        transition.Snapshot.Should().Contain("\"PrincipalColumn\":\"memo\"")
            .And.NotContain("\"PrincipalColumn\":\"remark\"");
    }

    [Fact]
    public void Offline_rename_hint_is_recorded_and_consumed_without_repeating_after_snapshot()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameAfter))!.Value;
        initial.Sql.Should().Contain("CREATE TABLE").And.Contain("\"memo\" text");
        initial.Sql.Should().NotContain("RENAME COLUMN");
        initial.Snapshot.Should().Contain("\"RenameFrom\":\"remark\"");

        File.WriteAllText(Path.Combine(history.Sql, "1_initial.sql"), initial.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, "1_initial.snapshot.json"), initial.Snapshot);
        var added = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            typeof(ColumnRenameAfterWithNote))!.Value;
        added.Version.Should().Be(2);
        added.Sql.Should().Contain("ADD COLUMN \"note\" text;").And.NotContain("RENAME COLUMN");
        added.Snapshot.Should().Contain("\"Name\":\"memo\"");
    }

    [Theory]
    [InlineData("unmarked", "cannot remove or rename")]
    [InlineData("missing", "refers to missing table 'previous_table' in schema 'public'")]
    [InlineData("collision", "conflicts with another mapping")]
    [InlineData("retained", "conflicts with another mapping")]
    [InlineData("duplicate", "mapped to more than one new table")]
    [InlineData("incompatible", "incompatible with changes to column mappings")]
    public void Offline_table_rename_refuses_unsafe_transitions(string scenario, string diagnostic)
    {
        var options = new DataContextBuilder().UsePostgres();
        var before = PostgresMigrationSchema.Project(typeof(PreviousTable), options);
        var after = PostgresMigrationSchema.Project(typeof(CurrentTable), options);
        MigrationTable[] previous = scenario switch
        {
            "missing" => [before with { Schema = "other" }],
            "collision" => [before, after with { RenameFrom = null }],
            _ => [before],
        };
        Type[] desired = scenario switch
        {
            "unmarked" => [typeof(UnmarkedTable)],
            "retained" => [typeof(PreviousTable), typeof(CurrentTable)],
            "duplicate" => [typeof(CurrentTable), typeof(OtherTarget)],
            "incompatible" => [typeof(ExpandedTable)],
            _ => [typeof(CurrentTable)],
        };
        var snapshot = PostgresMigrationForeignKeys.Snapshot(previous, []);
        FluentActions.Invoking(() => PostgresMigrationDiff.Generate(options, snapshot, desired))
            .Should().Throw<NotSupportedException>().WithMessage($"*{diagnostic}*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Offline_table_hint_is_consumed_by_initial_or_rename_then_allows_next_change(bool rename)
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataContextBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false,
            rename ? typeof(PreviousTable) : typeof(CurrentTable))!.Value;
        initial.Version.Should().Be(1);
        initial.Sql.Should().Contain(rename ? "CREATE TABLE \"public\".\"previous_table\"" : "CREATE TABLE \"public\".\"current_table\"")
            .And.NotContain("RENAME TO");
        Save(1, initial.Sql, initial.Snapshot);

        if (rename)
        {
            var transition = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(CurrentTable))!.Value;
            transition.Version.Should().Be(2);
            transition.Sql.Should().Be("-- +goose Up\nALTER TABLE \"public\".\"previous_table\" RENAME TO \"current_table\";\n");
            transition.Snapshot.Should().Contain("\"Table\":\"current_table\"").And.Contain("\"RenameFrom\":\"previous_table\"");
            Save(2, transition.Sql, transition.Snapshot);
        }
        else
        {
            initial.Snapshot.Should().Contain("\"Table\":\"current_table\"").And.Contain("\"RenameFrom\":\"previous_table\"");
        }

        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(CurrentTable)).Should().BeNull();
        var addition = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(ExpandedTable))!.Value;
        addition.Version.Should().Be(rename ? 3 : 2);
        addition.Sql.Should().Be("-- +goose Up\nALTER TABLE \"public\".\"current_table\" ADD COLUMN \"note\" text;\n");
        addition.Snapshot.Should().Contain("\"Name\":\"note\"");

        void Save(int version, string sql, string snapshot)
        {
            File.WriteAllText(Path.Combine(history.Sql, $"{version}_change.sql"), sql);
            File.WriteAllText(Path.Combine(history.Snapshots, $"{version}_change.snapshot.json"), snapshot);
        }
    }

    [SqlTable("previous_table")]
    public sealed class PreviousTable
    {
        [Column("id")]
        public int Id { get; set; }
    }

    [SqlTable("current_table")]
    public sealed class UnmarkedTable
    {
        [Column("id")]
        public int Id { get; set; }
    }

    [SqlTable("current_table"), RenameFrom("previous_table")]
    public sealed class CurrentTable
    {
        [Column("id")]
        public int Id { get; set; }
    }

    [SqlTable("other_target"), RenameFrom("previous_table")]
    public sealed class OtherTarget
    {
        [Column("id")]
        public int Id { get; set; }
    }

    [SqlTable("current_table"), RenameFrom("previous_table")]
    public sealed class ExpandedTable
    {
        [Column("id")]
        public int Id { get; set; }
        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("stock")]
    public sealed class Renamed
    {
        [Column("stored_number")]
        [ValueConverter(typeof(NumberConverter))]
        public int Number { get; set; }

        [Column("memo")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameBefore
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("remark")]
        public string? Remark { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameAfter
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameAfterWithoutHint
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameMissingSource
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("absent")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameConflictBefore
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("remark")]
        public string? Remark { get; set; }

        [Column("memo")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameConflictAfter
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public string? Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameIncompatible
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public int Memo { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameAfterWithNote
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public string? Memo { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("rename_records")]
    public sealed class ColumnRenameDuplicateSource
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("remark")]
        public string? Memo { get; set; }

        [Column("note")]
        [RenameFrom("remark")]
        public string? Note { get; set; }
    }

    [SqlTable("rename_parents")]
    public sealed class RenameParentBefore
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("remark")]
        public string Remark { get; set; } = "";
    }

    [SqlTable("rename_parents")]
    public sealed class RenameParentAfter
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("memo")]
        [RenameFrom("remark")]
        public string Memo { get; set; } = "";
    }

    [SqlTable("rename_children")]
    public sealed class RenameChild
    {
        [System.ComponentModel.DataAnnotations.Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_remark")]
        public string ParentRemark { get; set; } = "";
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
