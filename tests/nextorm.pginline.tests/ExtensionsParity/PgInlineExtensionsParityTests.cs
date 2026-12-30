using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class PgInlineExtensionsParityTests
{
    [Fact]
    public void SelectGroup_CountsByProperty()
    {
        WithRows(rows =>
        {
            var first = rows.SelectGroup(row => new { row.Category, Count = SqlFunctions.Sql.count(row.Id) })
                .ToList();
            var second = rows.SelectGroup(row => new { row.Category, Count = SqlFunctions.Sql.count(row.Id) })
                .ToList();

            first.Select(row => (row.Category, row.Count)).Should()
                .BeEquivalentTo([("a", 2), ("b", 1), ("c", 3)]);
            second.Select(row => (row.Category, row.Count)).Should()
                .BeEquivalentTo([("a", 2), ("b", 1), ("c", 3)]);
        });
    }

    [Fact]
    public void SelectGroupHaving_FiltersByAggregateCount()
    {
        WithRows(rows =>
        {
            var first = rows.SelectGroupHaving(
                row => new { row.Category, Count = SqlFunctions.Sql.count(row.Id) },
                group => group.Count > 1).ToList();
            var second = rows.SelectGroupHaving(
                row => new { row.Category, Count = SqlFunctions.Sql.count(row.Id) },
                group => group.Count > 1).ToList();

            first.Select(row => (row.Category, row.Count)).Should()
                .BeEquivalentTo([("a", 2), ("c", 3)]);
            second.Select(row => (row.Category, row.Count)).Should()
                .BeEquivalentTo([("a", 2), ("c", 3)]);
        });
    }

    [Fact]
    public void SelectWhereMinAndMax_ReturnTheExtremeRows()
    {
        WithRows(rows =>
        {
            var min = rows.SelectWhereMin(row => row.Score).ToList();
            var max = rows.SelectWhereMax(row => row.Score).ToList();

            min.Select(row => (row.Id, row.Category, row.Score)).Should().HaveCount(1);
            max.Select(row => (row.Id, row.Category, row.Score)).Should().HaveCount(1);
            min.Select(row => (row.Id, row.Category, row.Score)).Should().Equal((2, "a", 10));
            max.Select(row => (row.Id, row.Category, row.Score)).Should().Equal((5, "c", 90));
        });
    }

    private static void WithRows(Action<EntityBuilder<ParityRow>> run)
    {
        var directory = Directory.CreateTempSubdirectory("nextorm-pginline-extensions-parity-");
        try
        {
            using var context = (PgInlineDataSession)new DataSessionBuilder()
                .UsePgInline(directory.FullName)
                .CreateDataSession();
            context.Engine.Execute("create table parity_rows (id integer primary key, category text not null, score integer not null)");
            context.Engine.Execute("insert into parity_rows values (1, 'a', 40), (2, 'a', 10), (3, 'b', 80), (4, 'c', 50), (5, 'c', 90), (6, 'c', 30)");
            run(context.From<ParityRow>());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [SqlTable("parity_rows")]
    private sealed class ParityRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("category")]
        public string Category { get; set; } = string.Empty;

        [Column("score")]
        public int Score { get; set; }
    }
}
