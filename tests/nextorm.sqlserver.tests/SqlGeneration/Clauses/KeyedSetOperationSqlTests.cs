using FluentAssertions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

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
        using var ctx = SqlServerTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("partition by").And.Contain("__nextorm_rn");
    }


    // Corrective attempt 3: the union-all derived table inside the ranked envelope must carry
    // its own alias (SQL Server/MySQL/MariaDB reject an unaliased derived table).
    [Fact]
    public void UnionBy_ShouldAliasInnerUnionDerivedTable()
    {
        using var ctx = SqlServerTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().MatchRegex(@"union all[\s\S]*?\)\s+(as\s+)?[`\x22'\[]?t\d+[`\x22'\]]?\s*\)");
    }
    [Fact]
    public void IntersectBy_ShouldEmitExistsEnvelope()
    {
        using var ctx = SqlServerTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.IntersectBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("exists (").And.Contain("is null");
    }

    [Fact]
    public void ExceptBy_ShouldEmitNotExistsEnvelope()
    {
        using var ctx = SqlServerTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.ExceptBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("not exists (").And.Contain("is null");
    }
}
