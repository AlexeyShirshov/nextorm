using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Postgres.Tests;

public sealed class PostgresIdempotentMigrationTests
{
    [Fact]
    public void Idempotent_nullable_addition_emits_definition_checking_guard_and_keeps_default_sql_unchanged()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);

        var ordinary = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentExpanded))!.Value;
        ordinary.Sql.Should().Be("-- +goose Up\nALTER TABLE \"public\".\"stock\" ADD COLUMN \"note\" text;\n");
        ordinary.Sql.Should().NotContain("DO $nextorm_idempotent$");

        var idempotent = PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded))!.Value;
        idempotent.Version.Should().Be(2);
        idempotent.Sql.Should().StartWith("-- +goose Up\n");
        idempotent.Sql.Should().Contain("-- +goose StatementBegin");
        idempotent.Sql.Should().Contain("-- +goose StatementEnd");
        idempotent.Sql.Should().Contain("DO $nextorm_idempotent$");
        idempotent.Sql.Should().Contain("pg_catalog.pg_attribute");
        idempotent.Sql.Should().Contain("pg_catalog.pg_class");
        idempotent.Sql.Should().Contain("format_type(a.atttypid, a.atttypmod) = 'text'");
        idempotent.Sql.Should().Contain("a.attnotnull = false");
        idempotent.Sql.Should().Contain("a.atthasdef = false");
        idempotent.Sql.Should().Contain("ALTER TABLE \"public\".\"stock\" ADD COLUMN \"note\" text;");
        idempotent.Sql.Should().Contain("NextORM idempotent migration conflict");
        idempotent.Sql.Should().Contain("Resolve the schema drift manually");
        idempotent.Snapshot.Should().Be(ordinary.Snapshot);

        Save(history, idempotent);
        PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded)).Should().BeNull();
        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentExpanded)).Should().BeNull();
    }

    [Fact]
    public void Idempotent_mode_refuses_initial_creation()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentBase)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*idempotent*only*adding a nullable column to an existing table*creating table*stock*unsupported*");
        Directory.GetFiles(history.Sql).Should().BeEmpty();
        Directory.GetFiles(history.Snapshots).Should().BeEmpty();
    }

    [Fact]
    public void Idempotent_mode_refuses_new_tables_and_required_columns()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotent(
                options, history.Sql, history.Snapshots, typeof(IdempotentExpanded), typeof(IdempotentAudit)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*idempotent*only*adding a nullable column to an existing table*creating table*audit*unsupported*");

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotent(
                options, history.Sql, history.Snapshots, typeof(IdempotentRequiredExpanded)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*idempotent*only*nullable*column*note*required*unsupported*");

        Directory.GetFiles(history.Sql).Should().HaveCount(1);
        Directory.GetFiles(history.Snapshots).Should().HaveCount(1);
    }

    [Fact]
    public void Idempotent_index_generation_emits_definition_checking_guard_and_preserves_snapshot_contracts()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);
        var columnAddition = PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded))!.Value;
        Save(history, columnAddition);

        // Ordinary (default) generation stays exactly as before: no index DDL, and no change is pending.
        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentExpanded)).Should().BeNull();

        var index = new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note");
        var withIndex = PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots, index, typeof(IdempotentExpanded))!.Value;
        withIndex.Version.Should().Be(3);
        withIndex.Sql.Should().StartWith("-- +goose Up\n");
        withIndex.Sql.Should().Contain("-- +goose StatementBegin");
        withIndex.Sql.Should().Contain("-- +goose StatementEnd");
        withIndex.Sql.Should().Contain("DO $nextorm_idempotent$");
        withIndex.Sql.Should().Contain("pg_catalog.pg_index");
        withIndex.Sql.Should().Contain("CREATE INDEX \"ix_stock_note\" ON \"public\".\"stock\" (\"note\");");
        withIndex.Sql.Should().Contain("ix.indisunique = false");
        withIndex.Sql.Should().Contain("ix.indnatts = 1");
        withIndex.Sql.Should().Contain("ix.indpred IS NULL");
        withIndex.Sql.Should().Contain("ix.indexprs IS NULL");
        withIndex.Sql.Should().Contain("am.amname = 'btree'");
        var up = withIndex.Sql[..withIndex.Sql.IndexOf("-- +goose Down", StringComparison.Ordinal)];
        up.Should().Contain("oc.opcdefault");
        up.Should().Contain("ix.indcollation[0] = a.attcollation");
        withIndex.Sql.Should().Contain("NextORM idempotent migration conflict");
        withIndex.Sql.Should().Contain("Resolve the schema drift manually");
        withIndex.Sql.Should().NotContain("CREATE UNIQUE INDEX");
        withIndex.Snapshot.Should().Contain("\"Indexes\"");
        withIndex.Snapshot.Should().Contain("ix_stock_note");

        Save(history, withIndex);
        // Already-recorded index: no further migration from any mode, and the 001 snapshot contract is intact.
        PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots, index, typeof(IdempotentExpanded)).Should().BeNull();
        PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded)).Should().BeNull();
        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentExpanded)).Should().BeNull();
    }

    [Fact]
    public void Idempotent_index_generation_emits_guarded_down_for_target_index_only()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);
        var columnAddition = PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded))!.Value;
        Save(history, columnAddition);

        var index = new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note");
        var withIndex = PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots, index, typeof(IdempotentExpanded))!.Value;
        withIndex.Version.Should().Be(3);
        withIndex.Sql.Should().StartWith("-- +goose Up\n");
        withIndex.Sql.Should().Contain("-- +goose Down\n");
        withIndex.Sql.IndexOf("-- +goose Down", StringComparison.Ordinal)
            .Should().BeGreaterThan(withIndex.Sql.IndexOf("CREATE INDEX", StringComparison.Ordinal));
        var down = withIndex.Sql[withIndex.Sql.IndexOf("-- +goose Down", StringComparison.Ordinal)..];
        down.Should().Contain("-- +goose StatementBegin");
        down.Should().Contain("-- +goose StatementEnd");
        down.Should().Contain("DO $nextorm_idempotent$");
        down.Should().Contain("pg_catalog.pg_index");
        down.Should().Contain("DROP INDEX \"public\".\"ix_stock_note\";");
        down.Should().Contain("ix.indisunique = false");
        down.Should().Contain("ix.indnatts = 1");
        down.Should().Contain("ix.indpred IS NULL");
        down.Should().Contain("ix.indexprs IS NULL");
        down.Should().Contain("am.amname = 'btree'");
        down.Should().Contain("oc.opcdefault");
        down.Should().Contain("ix.indcollation[0] = a.attcollation");
        down.Should().Contain("NextORM idempotent migration conflict");
        down.Should().Contain("Down for index");
        down.Should().Contain("Resolve the schema drift manually");
        down.Should().NotContain("DROP COLUMN");
        down.Should().NotContain("DROP TABLE");
        down.Should().NotContain("ix_stock_note_old");
        withIndex.Sql.Should().NotContain("DROP COLUMN");
        withIndex.Sql.Should().NotContain("DROP TABLE");
        withIndex.Sql.Split("-- +goose StatementBegin").Length.Should().Be(3, "both the Up create and the Down drop blocks are single goose statements");
        withIndex.Snapshot.Should().Contain("\"Indexes\"");
        withIndex.Snapshot.Should().Contain("ix_stock_note");

        Save(history, withIndex);
        PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots, index, typeof(IdempotentExpanded)).Should().BeNull();
        PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded)).Should().BeNull();
        PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentExpanded)).Should().BeNull();
    }

    [Fact]
    public void Idempotent_index_generation_preserves_combined_column_and_index_as_up_only()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);

        var index = new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note");
        var combined = PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots, index, typeof(IdempotentExpanded))!.Value;
        combined.Version.Should().Be(2);
        combined.Sql.Should().StartWith("-- +goose Up\n").And.Contain("ADD COLUMN").And.Contain("CREATE INDEX")
            .And.NotContain("-- +goose Down");
        combined.Snapshot.Should().Contain("ix_stock_note");

        Directory.GetFiles(history.Sql).Should().HaveCount(1);
        Directory.GetFiles(history.Snapshots).Should().HaveCount(1);
    }

    [Fact]
    public void Idempotent_index_generation_refuses_unknown_column_same_name_replacement_and_new_tables()
    {
        using var history = new TemporaryMigrationHistory();
        var options = new DataSessionBuilder().UsePostgres();
        var initial = PostgresMigrationHistory.Generate(options, history.Sql, history.Snapshots, false, typeof(IdempotentBase))!.Value;
        Save(history, initial);
        var columnAddition = PostgresMigrationHistory.GenerateIdempotent(options, history.Sql, history.Snapshots, typeof(IdempotentExpanded))!.Value;
        Save(history, columnAddition);

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotentWithIndex(
                options, history.Sql, history.Snapshots,
                new PostgresMigrationIndex("ix_stock_missing", "public", "stock", "missing"), typeof(IdempotentExpanded)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*index*missing*not found*");

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotentWithIndex(
                options, history.Sql, history.Snapshots,
                new PostgresMigrationIndex("ix_stock$note", "public", "stock", "note"), typeof(IdempotentExpanded)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*dollar*");

        var legit = PostgresMigrationHistory.GenerateIdempotentWithIndex(
            options, history.Sql, history.Snapshots,
            new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note"), typeof(IdempotentExpanded))!.Value;
        Save(history, legit);

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotentWithIndex(
                options, history.Sql, history.Snapshots,
                new PostgresMigrationIndex("ix_stock_note", "public", "stock", "stored_number"), typeof(IdempotentExpanded)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*ix_stock_note*cannot replace*");

        FluentActions.Invoking(() => PostgresMigrationHistory.GenerateIdempotentWithIndex(
                options, history.Sql, history.Snapshots,
                new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note"),
                typeof(IdempotentExpanded), typeof(IdempotentAudit)))
            .Should().Throw<NotSupportedException>()
            .WithMessage("*creating table*audit*unsupported*");

        Directory.GetFiles(history.Sql).Should().HaveCount(3);
        Directory.GetFiles(history.Snapshots).Should().HaveCount(3);
    }

    private static void Save(TemporaryMigrationHistory history, (long Version, string Sql, string Snapshot) value)
    {
        File.WriteAllText(Path.Combine(history.Sql, $"{value.Version}_migration.sql"), value.Sql);
        File.WriteAllText(Path.Combine(history.Snapshots, $"{value.Version}_migration.snapshot.json"), value.Snapshot);
    }

    private sealed class TemporaryMigrationHistory : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public string Sql => _root.CreateSubdirectory("sql").FullName;
        public string Snapshots => _root.CreateSubdirectory("snapshots").FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }

    [SqlTable("stock")]
    public sealed class IdempotentBase
    {
        [Column("stored_number")]
        public int Number { get; set; }
    }

    [SqlTable("stock")]
    public sealed class IdempotentExpanded
    {
        [Column("stored_number")]
        public int Number { get; set; }

        [Column("note")]
        public string? Note { get; set; }
    }

    [SqlTable("stock")]
    public sealed class IdempotentRequiredExpanded
    {
        [Column("stored_number")]
        public int Number { get; set; }

        [Column("note")]
        public string Note { get; set; } = "";
    }

    [SqlTable("audit")]
    public sealed class IdempotentAudit
    {
        [Column("quantity")]
        public int Quantity { get; set; }
    }
}
