using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.LibSql.Tests;

public sealed class LibSqlMigrationHistoryTests
{
    [Fact]
    public void Initial_generation_is_unqualified_tagged_and_writes_no_files()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();

        // No connection string exists on these options at all: generation is offline by construction.
        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryBefore))!.Value;

        initial.Version.Should().Be(1);
        initial.Sql.Should().Contain("CREATE TABLE \"inventory\"")
            .And.Contain("PRIMARY KEY (\"id\")")
            .And.NotContain("\"main\".")
            .And.NotContain("TEMP")
            .And.NotContain("ATTACH");
        using var snapshot = JsonDocument.Parse(initial.Snapshot);
        snapshot.RootElement.GetProperty("Provider").GetString().Should().Be("libsql");
        snapshot.RootElement.GetProperty("Tables").GetArrayLength().Should().Be(1);
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        Directory.GetFiles(history.SnapshotDirectory).Should().BeEmpty();

        // The same model through the SQLite generator keeps the main qualifier and no provider tag,
        // so libSQL artifacts are distinguishable from a SQLite fallback by more than the kind value.
        using var sqliteHistory = new TempHistory();
        var sqliteInitial = SqliteMigrationHistory.Generate(
            options, sqliteHistory.MigrationDirectory, sqliteHistory.SnapshotDirectory, false, typeof(InventoryBefore))!.Value;
        sqliteInitial.Sql.Should().Contain("CREATE TABLE \"main\".\"inventory\"");
        sqliteInitial.Snapshot.Should().NotContain("\"Provider\":\"libsql\"");
        initial.Sql.Should().NotBe(sqliteInitial.Sql);
        initial.Snapshot.Should().NotBe(sqliteInitial.Snapshot);
    }

    [Fact]
    public void Additive_from_prior_history_then_unchanged_replay_is_null()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();
        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryBefore))!.Value;
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);

        var additive = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false,
            typeof(InventoryAfter), typeof(AuditLog))!.Value;
        additive.Version.Should().Be(2);
        additive.Sql.Should().Contain("ALTER TABLE \"inventory\" ADD COLUMN \"remark\" TEXT;")
            .And.Contain("CREATE TABLE \"audit_log\"")
            .And.NotContain("\"main\".");
        using (var snapshot = JsonDocument.Parse(additive.Snapshot))
        {
            snapshot.RootElement.GetProperty("Provider").GetString().Should().Be("libsql");
            snapshot.RootElement.GetProperty("Tables").GetArrayLength().Should().Be(2);
        }
        history.WritePair("00002_migration", additive.Sql, additive.Snapshot);

        // The tagged snapshot is accepted on re-read and an unchanged model generates nothing.
        LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false,
            typeof(InventoryAfter), typeof(AuditLog)).Should().BeNull();
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(2);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(2);
    }

    [Fact]
    public void Removals_are_refused_by_default_and_opt_in_is_also_refused_without_artifact()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();
        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false,
            typeof(InventoryAfter), typeof(AuditLog))!.Value;
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);

        // Default (no opt-in): the shared core refuses the removal; libSQL rethrows with its identity.
        FluentActions.Invoking(() => LibSqlMigrationHistory.Generate(
                options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryAfter)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*libSQL generation refused*cannot remove*audit_log*");

        // Opt-in: libSQL refuses removal migrations outright (no generated Down), before any artifact.
        FluentActions.Invoking(() => LibSqlMigrationHistory.Generate(
                options, history.MigrationDirectory, history.SnapshotDirectory, true, typeof(InventoryBefore)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*libSQL generation refused*removal migrations are not supported for libSQL*");
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(1);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(1);
    }

    [Fact]
    public void Required_addition_is_refused_with_libsql_identity()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();
        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryBefore))!.Value;
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);

        FluentActions.Invoking(() => LibSqlMigrationHistory.Generate(
                options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryRequired)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*libSQL generation refused*nullable non-key column*required_value*");
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(1);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(1);
    }

    [Fact]
    public void Rename_with_hint_is_refused_without_artifact()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();
        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(NoteBefore))!.Value;
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);

        // Renames are not generated for libSQL (no generated Down): explicit refusal, no artifact.
        FluentActions.Invoking(() => LibSqlMigrationHistory.Generate(
                options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(NoteAfter)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*libSQL generation refused*removal or rename*n*Down*");
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(1);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(1);
    }

    [Fact]
    public void Foreign_key_initial_is_unqualified_key_is_retained_and_fk_rename_is_refused()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();
        var foreignKey = new SqliteMigrationForeignKey("fk_parent", "child", "parent_id", "parent", "id");
        var initial = LibSqlMigrationHistory.GenerateWithForeignKey(
            options, history.MigrationDirectory, history.SnapshotDirectory, foreignKey,
            typeof(Parent), typeof(ChildBefore))!.Value;
        initial.Sql.Should().Contain(
                "CONSTRAINT \"fk_parent\" FOREIGN KEY (\"parent_id\") REFERENCES \"parent\" (\"id\")")
            .And.NotContain("\"main\".");
        initial.Snapshot.Should().Contain("\"Provider\":\"libsql\"").And.Contain("\"ForeignKey\"");
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);

        var additive = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false,
            typeof(Parent), typeof(ChildAfter))!.Value;
        additive.Sql.Should().Contain("ALTER TABLE \"child\" ADD COLUMN \"note\" TEXT;");
        additive.Snapshot.Should().Contain("\"fk_parent\"");
        history.WritePair("00002_migration", additive.Sql, additive.Snapshot);

        // An FK-affecting rename is refused like every rename: no successful Up-only artifact.
        FluentActions.Invoking(() => LibSqlMigrationHistory.Generate(
                options, history.MigrationDirectory, history.SnapshotDirectory, false,
                typeof(Parent), typeof(ChildFkRenamed)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*libSQL generation refused*removal or rename*");
        Directory.GetFiles(history.MigrationDirectory).Should().HaveCount(2);
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(2);
    }

    [Fact]
    public void Sql_guard_refuses_each_prohibited_form_and_admits_supported_shapes()
    {
        // Prohibited forms sqld rejects (baseline-probed): explicit libSQL refusal, no success.
        foreach (var sql in new[]
        {
            "CREATE TEMP TABLE \"t\" (\"id\" INTEGER NOT NULL);",
            "CREATE TEMP VIEW \"v\" AS SELECT \"id\" FROM \"t\";",
            "ATTACH DATABASE 'aux.db' AS \"aux\";",
            "CREATE INDEX \"ix_t_id\" ON \"t\" (\"id\");",
            "CREATE UNIQUE INDEX \"ix_t_id\" ON \"main\".\"t\" (\"id\");",
            "CREATE TABLE \"main\".\"t\" (\"id\" INTEGER NOT NULL);",
            "DROP TABLE \"t\";",
            "ALTER TABLE \"t\" DROP COLUMN \"note\";",
            "ALTER TABLE \"t\" RENAME TO \"t2\";",
            "ALTER TABLE \"t\" RENAME COLUMN \"a\" TO \"b\";",
        })
        {
            FluentActions.Invoking(() => LibSqlMigrationHistory.GuardAdmittedSql(sql))
                .Should().Throw<NotSupportedException>()
                .WithMessage("*libSQL generation refused*");
        }

        // Supported generated shapes pass the guard unchanged in meaning.
        Action admitted = () => LibSqlMigrationHistory.GuardAdmittedSql(
            "-- +goose Up\n" +
            "CREATE TABLE \"t\" (\n    \"id\" INTEGER NOT NULL,\n    PRIMARY KEY (\"id\"),\n    CONSTRAINT \"fk_t\" FOREIGN KEY (\"parent_id\") REFERENCES \"p\" (\"id\")\n);\n" +
            "ALTER TABLE \"t\" ADD COLUMN \"note\" TEXT;\n");
        admitted.Should().NotThrow();
    }

    [Fact]
    public void Snapshot_only_baseline_and_manual_pair_are_tagged_without_sql()
    {
        using var history = new TempHistory();
        var options = new DataContextBuilder();

        var baseline = LibSqlMigrationHistory.GenerateSnapshotOnly(
            options, history.MigrationDirectory, history.SnapshotDirectory, typeof(InventoryBefore));
        baseline.FileName.Should().Be("00000_baseline.snapshot.json");
        baseline.Snapshot.Should().Contain("\"Provider\":\"libsql\"");
        Directory.GetFiles(history.MigrationDirectory).Should().BeEmpty();
        Directory.GetFiles(history.SnapshotDirectory).Should().BeEmpty();

        var initial = LibSqlMigrationHistory.Generate(
            options, history.MigrationDirectory, history.SnapshotDirectory, false, typeof(InventoryBefore))!.Value;
        history.WritePair("00001_initial", initial.Sql, initial.Snapshot);
        File.WriteAllText(Path.Combine(history.MigrationDirectory, "00002_manual.sql"), "-- +goose Up\n-- manual\n");

        var manual = LibSqlMigrationHistory.GenerateSnapshotOnly(
            options, history.MigrationDirectory, history.SnapshotDirectory, 2, typeof(InventoryAfter));
        manual.FileName.Should().Be("00002_manual.snapshot.json");
        manual.Snapshot.Should().Contain("\"Provider\":\"libsql\"").And.Contain("\"Name\":\"remark\"");
        Directory.GetFiles(history.SnapshotDirectory).Should().HaveCount(1);
    }

    private sealed class TempHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nextorm-libsql-history-");

        public TempHistory()
        {
            Directory.CreateDirectory(MigrationDirectory);
            Directory.CreateDirectory(SnapshotDirectory);
        }

        public string MigrationDirectory => Path.Combine(_root.FullName, "migrations");

        public string SnapshotDirectory => Path.Combine(_root.FullName, "snapshots");

        public void WritePair(string stem, string sql, string snapshot)
        {
            File.WriteAllText(Path.Combine(MigrationDirectory, stem + ".sql"), sql);
            File.WriteAllText(Path.Combine(SnapshotDirectory, stem + ".snapshot.json"), snapshot);
        }

        public void Dispose() => _root.Delete(recursive: true);
    }

    [Table("inventory")]
    public sealed class InventoryBefore
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("quantity")]
        public int Quantity { get; set; }
    }

    [Table("inventory")]
    public sealed class InventoryAfter
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("quantity")]
        public int Quantity { get; set; }

        [Column("remark")]
        public string? Remark { get; set; }
    }

    [Table("inventory")]
    public sealed class InventoryRequired
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("quantity")]
        public int Quantity { get; set; }

        [Column("required_value")]
        public int RequiredValue { get; set; }
    }

    [Table("audit_log")]
    public sealed class AuditLog
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("stored_number")]
        public int Number { get; set; }
    }

    [Table("stock")]
    public sealed class NoteBefore
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [Table("stock")]
    public sealed class NoteAfter
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("memo")]
        [RenameFrom("note")]
        public string? Memo { get; set; }
    }

    [Table("parent")]
    public sealed class Parent
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }
    }

    [Table("child")]
    public sealed class ChildBefore
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }
    }

    [Table("child")]
    public sealed class ChildAfter
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [Table("child")]
    public sealed class ChildFkRenamed
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("owner_id")]
        [RenameFrom("parent_id")]
        public int OwnerId { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }
}
