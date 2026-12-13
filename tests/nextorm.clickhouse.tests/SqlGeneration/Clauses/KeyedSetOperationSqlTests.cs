using FluentAssertions;
using NextORM.Core;

namespace NextORM.ClickHouse.Tests;

/// <summary>
/// Keyed set operations (#510): the ranked envelope renders on this dialect
/// (<c>row_number() over (partition by ...)</c> for <c>UnionBy</c>, NULL-safe
/// <c>EXISTS</c> envelopes for <c>IntersectBy</c>/<c>ExceptBy</c>).
/// </summary>
public class KeyedSetOperationSqlTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText);

    [Fact]
    public void UnionBy_ShouldEmitRankedEnvelope()
    {
        using var ctx = ClickHouseTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("partition by").And.Contain("__nextorm_rn");
    }


    // Corrective attempt 3: the union-all derived table inside the ranked envelope must carry
    // its own alias (SQL Server/MySQL/MariaDB reject an unaliased derived table).
    [Fact]
    public void UnionBy_ShouldAliasInnerUnionDerivedTable()
    {
        using var ctx = ClickHouseTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().MatchRegex(@"union all[\s\S]*?\)\s+(as\s+)?[`\x22'\[]?t\d+[`\x22'\]]?\s*\)");
    }

    // Corrective attempt 3: a From(...)-wrapped keyed result exposes the envelope's projected
    // output names, so the wrapper must reference Id (the envelope output), not the physical
    // `id` ClickHouse cannot resolve (case-sensitive identifiers).
    [Fact]
    public void UnionBy_WrappedFrom_ShouldReferenceEnvelopeOutputNames()
    {
        using var ctx = ClickHouseTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, ctx.From(e.UnionBy(e.Where(x => x.Id >= 2), x => x.Int)).ToCommand());

        sql.Should().Contain("`Id` as `id`");
    }
    [Fact]
    public void IntersectBy_ShouldEmitJoinedEnvelope()
    {
        using var ctx = ClickHouseTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.IntersectBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("global any left join").And.Contain("<=>").And.Contain("__nextorm_m");
    }

    [Fact]
    public void ExceptBy_ShouldEmitJoinedEnvelope()
    {
        using var ctx = ClickHouseTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.ExceptBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("global any left join").And.Contain("<=>").And.Contain("__nextorm_m");
    }
}
