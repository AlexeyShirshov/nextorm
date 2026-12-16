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
        var options = new DataContextBuilder().UsePostgres();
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
        var options = new DataContextBuilder().UsePostgres();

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
        var options = new DataContextBuilder().UsePostgres();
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
