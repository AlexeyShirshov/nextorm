using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Sqlite.Tests;

/// <summary>Issue #509 probe entity for extremum-by-key SQL generation.</summary>
[SqlTable("i509_extreme_probe")]
internal interface II509ExtremeProbe
{
    [Key]
    [Column("id")]
    int Id { get; set; }

    [Column("score")]
    int Score { get; set; }

    [Column("nullable_score")]
    int? NullableScore { get; set; }
}

/// <summary>
/// Issue #509: the engine <c>MaxBy</c>/<c>MinBy</c> operation renders one pinned ordering
/// (extremal key with explicit NULL placement, source ordering, key tie-break) limited to one row.
/// </summary>
public class ExtremeBySqlGenerationTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText);

    [Fact]
    public void MaxBy_RendersDescendingKeyKeyTieBreakAndLimitOne()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        var sql = SqlOf(ctx, e.MaxBy(x => x.Score).Select(x => new { x.Id, x.Score })).ToLowerInvariant();

        sql.Should().Contain("order by score desc, id")
            .And.EndWith("limit 1");
    }

    [Fact]
    public void MinBy_RendersAscendingKeyKeyTieBreakAndLimitOne()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        var sql = SqlOf(ctx, e.MinBy(x => x.Score).Select(x => new { x.Id, x.Score })).ToLowerInvariant();

        sql.Should().Contain("order by score, id")
            .And.EndWith("limit 1");
    }

    [Fact]
    public void MaxByNullable_RendersNullsLast_MinByNullableRendersNullsFirst()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        var maxSql = SqlOf(ctx, e.MaxBy(x => x.NullableScore).Select(x => new { x.Id })).ToLowerInvariant();
        var minSql = SqlOf(ctx, e.MinBy(x => x.NullableScore).Select(x => new { x.Id })).ToLowerInvariant();

        maxSql.Should().Contain("order by nullable_score desc nulls last, id")
            .And.EndWith("limit 1");
        minSql.Should().Contain("order by nullable_score nulls first, id")
            .And.EndWith("limit 1");
    }

    [Fact]
    public void MaxBy_WithWhereAndOrderBy_KeepsFilteredSourceAndSourceOrderAsTieBreak()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        var sql = SqlOf(ctx, e.Where(x => x.Id > 10).OrderBy(x => x.Id).MaxBy(x => x.Score)
            .Select(x => new { x.Id, x.Score }));

        sql.Should().Contain("where (id > 10)")
            .And.Contain("order by score desc, id")
            .And.EndWith("limit 1");
    }

    [Fact]
    public void MaxBy_OnPagedBuilder_RefusesWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        FluentActions.Invoking(() => e.Limit(2).MaxBy(x => x.Score))
            .Should().Throw<NotSupportedException>().WithMessage("*paged*");
    }

    [Fact]
    public void MaxBy_OnNonOrderableKey_RefusesWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<II509ExtremeProbe>();

        FluentActions.Invoking(() => e.MaxBy(x => x))
            .Should().Throw<NotSupportedException>().WithMessage("*orderable scalar*");
    }
}
