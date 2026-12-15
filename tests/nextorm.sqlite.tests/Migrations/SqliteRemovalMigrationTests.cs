using System.Text.Json;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteRemovalMigrationTests
{
    [Fact]
    public void Removals_are_explicit_and_warn_for_each_dropped_object()
    {
        var options = new DataContextBuilder();
        var initial = SqliteInitialMigration.Generate<SqliteAdditiveMigrationTests.Before>(options);
        var prior = SqliteAdditiveMigration.Generate(options, initial.Snapshot,
            typeof(SqliteAdditiveMigrationTests.After), typeof(SqliteAdditiveMigrationTests.NewTable))!.Value;
        var remaining = typeof(SqliteAdditiveMigrationTests.Before);
        FluentActions.Invoking(() => SqliteAdditiveMigration.Generate(options, prior.Snapshot, remaining))
            .Should().Throw<NotSupportedException>().WithMessage("*cannot remove or rename*audit_log*");

        var migration = SqliteAdditiveMigration.GenerateRemovals(options, prior.Snapshot, remaining)!.Value;
        migration.Sql.Should().Contain("-- WARNING: data loss: dropping table \"main\".\"audit_log\".")
            .And.Contain("-- WARNING: data loss: dropping column \"main\".\"inventory\".\"remark\".")
            .And.Contain("DROP TABLE \"main\".\"audit_log\";")
            .And.Contain("ALTER TABLE \"main\".\"inventory\" DROP COLUMN \"remark\";");
        using var json = JsonDocument.Parse(migration.Snapshot);
        var table = json.RootElement.GetProperty("Tables").EnumerateArray().Should().ContainSingle().Subject;
        table.GetProperty("Table").GetString().Should().Be("inventory");
        table.GetProperty("Columns").EnumerateArray().Should().ContainSingle().Subject
            .GetProperty("Name").GetString().Should().Be("quantity");
        SqliteAdditiveMigration.GenerateRemovals(options, migration.Snapshot, remaining).Should().BeNull();
    }
}
