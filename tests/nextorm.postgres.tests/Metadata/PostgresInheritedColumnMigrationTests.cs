using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

public sealed class PostgresInheritedColumnMigrationTests
{
    [Fact]
    public void Initial_preserves_explicit_inherited_names_and_the_implicit_name()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var initial = PostgresMigrationHistory.Generate(
                new DataContextBuilder(), sql, snapshots, false, typeof(Item))!.Value;

            initial.Sql.Should().Contain("\"ImplicitName\" integer NOT NULL")
                .And.Contain("\"item_id\" integer NOT NULL")
                .And.Contain("\"MixedCase\" text")
                .And.Contain("PRIMARY KEY (\"item_id\")");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private abstract class BaseItem
    {
        [Key]
        [Column("item_id")]
        public int Id { get; set; }

        [Column("MixedCase")]
        public string? Note { get; set; }

        public int ImplicitName { get; set; }
    }

    [Table("inherited_item")]
    private sealed class Item : BaseItem;
}
