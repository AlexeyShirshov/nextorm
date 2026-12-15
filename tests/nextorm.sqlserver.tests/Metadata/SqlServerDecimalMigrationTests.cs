using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.SqlServer.Tests;

public sealed class SqlServerDecimalMigrationTests
{
    [Theory]
    [InlineData(typeof(Explicit), "decimal(12,2)")]
    [InlineData(typeof(Implicit), "decimal(38,18)")]
    public void Initial_preserves_decimal_storage_type(Type model, string sqlType)
    {
        using var history = new History();
        var initial = SqlServerMigrationHistory.Generate(new DataContextBuilder(), history.Sql, history.Snapshots, false, model)!.Value;
        initial.Sql.Should().Contain($"[amount] {sqlType} NOT NULL").And.Contain("PRIMARY KEY ([id])")
            .And.NotContain("DEFAULT").And.NotContain("IDENTITY");
        initial.Snapshot.Should().Contain($"\"Name\":\"amount\",\"Type\":\"{sqlType}\",\"Nullable\":false,\"Key\":false");
    }

    [Theory]
    [InlineData(typeof(Explicit), "decimal(12,2)")]
    [InlineData(typeof(Implicit), "decimal(38,18)")]
    public void Matching_saved_initial_produces_no_migration(Type model, string sqlType)
    {
        using var history = new History();
        var sql = Path.Combine(history.Sql, "1_initial.sql");
        var snapshot = Path.Combine(history.Snapshots, "1_initial.snapshot.json");
        var initialSql = $"-- +goose Up\nCREATE TABLE [dbo].[scaffold_amounts] ([id] int NOT NULL PRIMARY KEY, [amount] {sqlType} NOT NULL);\n";
        var initialSnapshot = $$"""
            {"Provider":"sqlserver","Tables":[{"Schema":"dbo","Table":"scaffold_amounts","Columns":[{"Name":"id","Type":"int","Nullable":false,"Key":true},{"Name":"amount","Type":"{{sqlType}}","Nullable":false,"Key":false}]}]}
            """;
        File.WriteAllText(sql, initialSql);
        File.WriteAllText(snapshot, initialSnapshot);

        var migration = SqlServerMigrationHistory.Generate(new DataContextBuilder(), history.Sql, history.Snapshots, false, model);

        migration.HasValue.Should().BeFalse();
        Directory.GetFiles(history.Sql).Should().Equal(sql);
        Directory.GetFiles(history.Snapshots).Should().Equal(snapshot);
        File.ReadAllText(sql).Should().Be(initialSql);
        File.ReadAllText(snapshot).Should().Be(initialSnapshot);
    }

    [Table("scaffold_amounts", Schema = "dbo")]
    public sealed class Explicit
    {
        [Key, Column("id", TypeName = "int")]
        public int Id { get; set; }

        [Column("amount", TypeName = "decimal(12,2)")]
        public decimal Amount { get; set; }
    }

    [Table("scaffold_amounts", Schema = "dbo")]
    public sealed class Implicit
    {
        [Key, Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public decimal Amount { get; set; }
    }

    private sealed class History : IDisposable
    {
        private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
        public string Sql => Directory.CreateDirectory(Path.Combine(_root.FullName, "sql")).FullName;
        public string Snapshots => Directory.CreateDirectory(Path.Combine(_root.FullName, "snap")).FullName;
        public void Dispose() => _root.Delete(recursive: true);
    }
}
