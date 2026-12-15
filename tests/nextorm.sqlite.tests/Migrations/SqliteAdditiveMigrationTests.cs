using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteAdditiveMigrationTests
{
    [Fact]
    public void Initial_snapshot_supports_additions_then_noop()
    {
        var options = new DataContextBuilder();
        var initial = SqliteInitialMigration.Generate<Before>(options);
        SqliteAdditiveMigration.Generate(options, initial.Snapshot, typeof(Before)).Should().BeNull();
        var result = SqliteAdditiveMigration.Generate(options, initial.Snapshot, typeof(After), typeof(NewTable))!.Value;
        result.Sql.Should().Contain("""ALTER TABLE "main"."inventory" ADD COLUMN "remark" TEXT;""")
            .And.Contain("CREATE TABLE \"main\".\"audit_log\"");
        using var snapshot = JsonDocument.Parse(result.Snapshot);
        snapshot.RootElement.GetProperty("Tables").GetArrayLength().Should().Be(2);
        SqliteAdditiveMigration.Generate(options, result.Snapshot, typeof(NewTable), typeof(After)).Should().BeNull();
    }

    [Fact]
    public void Required_addition_is_rejected_without_fabricating_a_default()
    {
        var options = new DataContextBuilder();
        var snapshot = SqliteInitialMigration.Generate<Before>(options).Snapshot;
        FluentActions.Invoking(() => SqliteAdditiveMigration.Generate(options, snapshot, typeof(Required)))
            .Should().Throw<NotSupportedException>().WithMessage("*nullable non-key column*inventory.required_value*");
    }

    [Table("inventory")]
    public sealed class Before
    {
        [Column("quantity")]
        public int Quantity { get; set; }
    }

    [Table("inventory")]
    public sealed class After
    {
        [Column("quantity")]
        public int Quantity { get; set; }

        [Column("remark")]
        public string? Remark { get; set; }
    }

    [Table("inventory")]
    public sealed class Required
    {
        [Column("quantity")]
        public int Quantity { get; set; }

        [Column("required_value")]
        public int RequiredValue { get; set; }
    }

    [Table("audit_log")]
    public sealed class NewTable
    {
        [Column("stored_number")]
        [ValueConverter(typeof(SqliteInitialMigrationTests.NumberToText))]
        public int Number { get; set; }
    }
}
