using System.Data.Common;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// SQL generation for the engine positional-numbering capability: a 1-based
/// <c>row_number() over (order by ...)</c> derived source over the ordered sequence, with the
/// numbering point at the operator's place in the query chain.
/// </summary>
public class RowNumberingSqlGenerationTests
{
    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None)).DbCommand.CommandText;

    [Fact]
    public void Index_Ordered_RendersRowNumberOverTheOrdering()
    {
        using var ctx = SqliteTestContext.Create();
        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>().OrderBy(x => x.Id).Index());

        sql.Should().Contain("row_number() over (order by id)");
        sql.Should().Contain("\"__nextorm_rn\"");
    }

    [Fact]
    public void Index_Paged_NumbersThePage()
    {
        using var ctx = SqliteTestContext.Create();
        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>().OrderBy(x => x.Id).Page(3, 2).Index());

        sql.Should().Contain("limit 3 offset 2");
        sql.Should().Contain("row_number() over (order by id)");
        var rank = sql.IndexOf("row_number()", StringComparison.Ordinal);
        var page = sql.IndexOf("limit 3 offset 2", StringComparison.Ordinal);
        rank.Should().BeGreaterThanOrEqualTo(0);
        page.Should().BeGreaterThan(rank);
        sql[rank..page].Should().Contain("from (select",
            "the window numbers the derived table that selects the page");
    }

    [Fact]
    public void SelectIndexed_ProjectsTheOneBasedPosition()
    {
        using var ctx = SqliteTestContext.Create();
        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>().OrderBy(x => x.Id)
            .SelectIndexed((x, i) => new { x.Id, Position = i }));

        sql.Should().Contain("row_number() over (order by id)");
    }

    [Fact]
    public void WhereIndexed_FiltersOutsideTheWindowSource()
    {
        using var ctx = SqliteTestContext.Create();
        var sql = SqlOf(ctx, ctx.From<ISimpleEntity>().Where(x => x.Id > 0).OrderBy(x => x.Id)
            .WhereIndexed((x, i) => i % 2 == 1));

        sql.Should().Contain("row_number() over (order by id)");
        sql.Should().Contain("where (id > 0)");
        sql.Should().Contain("where (t1.\"__nextorm_rn\" % 2) = 1");
    }

    [Fact]
    public void Index_ThenPage_PageAppliesAfterTheWindow()
    {
        using var ctx = SqliteTestContext.Create();
        var numbered = ctx.From<ISimpleEntity>().OrderBy(x => x.Id).Index();
        var sql = SqlOf(ctx, numbered.Page(3, 2));

        sql.Should().Contain("row_number() over (order by id)");
        sql.IndexOf("limit 3 offset 2", StringComparison.Ordinal)
            .Should().BeGreaterThan(sql.IndexOf("row_number()", StringComparison.Ordinal),
                "paging after numbering selects a window of the already-numbered sequence");
    }

    [Fact]
    public void Distinct_RefusesWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var command = ctx.From<ISimpleEntity>().OrderBy(x => x.Id).Distinct().Index();

        var act = () => SqlOf(ctx, command);

        act.Should().Throw<NotSupportedException>().WithMessage("*DISTINCT*");
    }

    [Fact]
    public void GroupBy_RefusesWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var command = ctx.From<ISimpleEntity>().GroupBy(x => x.Id).OrderBy(x => x.Id).Index();

        var act = () => SqlOf(ctx, command);

        act.Should().Throw<NotSupportedException>().WithMessage("*GROUP BY*");
    }

    [Fact]
    public void ProviderUnmappedProjectedSource_RefusalStaysTyped()
    {
        using var ctx = SqliteTestContext.Create();

        var act = () => ctx.From<ISimpleEntity>().AsQueryable().OrderBy(x => x.Id)
            .Select(x => new { x.Id })
            .Where((row, i) => i >= 0)
            .ToQueryCommand();

        act.Should().Throw<NotSupportedException>().WithMessage("*mapped entity*");
    }

    [Fact]
    public void Index_Unordered_RefusesWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var command = ctx.From<ISimpleEntity>().Index();

        var act = () => SqlOf(ctx, command);

        act.Should().Throw<NotSupportedException>().WithMessage("*ordered*");
    }

    [Fact]
    public void CommandIndex_OrderedEntityCommand_RendersNumbering()
    {
        using var ctx = SqliteTestContext.Create();
        var source = ctx.From<ISimpleEntity>().OrderBy(x => x.Id).Select(x => x);
        var sql = SqlOf(ctx, source.Index());

        sql.Should().Contain("row_number() over (order by id)");
    }
}
