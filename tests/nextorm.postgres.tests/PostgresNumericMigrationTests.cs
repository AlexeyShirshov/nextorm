using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class PostgresNumericMigrationTests
{
    [Fact]
    public void Initial_preserves_numeric_typmod_and_leaves_plain_numeric_unspecified()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var initial = PostgresMigrationHistory.Generate(
                new DataContextBuilder(), sql, snapshots, false, typeof(Amounts))!.Value;
            initial.Sql.Should().Contain("\"amount\" numeric(12,2) NOT NULL")
                .And.Contain("\"plain\" numeric NOT NULL")
                .And.NotContain("DEFAULT");
            initial.Snapshot.Should().Contain("\"numeric(12,2)\"").And.Contain("\"numeric\"");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Table("scaffold_amounts", Schema = "public")]
    private sealed class Amounts
    {
        [Key]
        [Column("id", TypeName = "integer")]
        public int Id { get; set; }

        [Column("amount", TypeName = "numeric(12,2)")]
        public decimal Amount { get; set; }

        [Column("plain", TypeName = "numeric")]
        public decimal Plain { get; set; }
    }
}
