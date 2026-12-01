using FluentAssertions;
using NextORM.Core;
using M = NextORM.Sqlite.Tests.SqliteAdditiveMigrationTests;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteMigrationHistoryTests
{
    [Fact]
    public void History_uses_matching_snapshot_but_reserves_manual_versions()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var o = new DataContextBuilder();
            var initial = SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.Before), typeof(M.NewTable))!.Value;
            initial.Version.Should().Be(1);
            initial.Sql.Should().Contain("CREATE TABLE \"main\".\"inventory\"").And.Contain("CREATE TABLE \"main\".\"audit_log\"");
            File.WriteAllText(Path.Combine(sql, "00001_initial.sql"), initial.Sql);
            File.WriteAllText(Path.Combine(snapshots, "00001_initial.snapshot.json"), initial.Snapshot);
            File.WriteAllText(Path.Combine(sql, "00009_manual.sql"), "-- +goose Up\nSELECT 1;\n");
            SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.NewTable), typeof(M.Before)).Should().BeNull();
            var next = SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.After), typeof(M.NewTable))!.Value;
            next.Version.Should().Be(10);
            next.Sql.Should().Contain("ADD COLUMN").And.NotContain("CREATE TABLE");
            Directory.GetFiles(sql).Should().HaveCount(2);
            File.WriteAllText(Path.Combine(snapshots, "00100_other.snapshot.json"), initial.Snapshot);
            FluentActions.Invoking(() => SqliteMigrationHistory.Generate(o, sql, snapshots, false, typeof(M.After)))
                .Should().Throw<InvalidDataException>().WithMessage("*no unique matching SQL migration*00100_other*");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
