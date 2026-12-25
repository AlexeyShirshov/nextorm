using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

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
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("partition by").And.Contain("__nextorm_rn");
    }


    // Corrective attempt 3: the union-all derived table inside the ranked envelope must carry
    // its own alias (SQL Server/MySQL/MariaDB reject an unaliased derived table).
    [Fact]
    public void UnionBy_ShouldAliasInnerUnionDerivedTable()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().MatchRegex(@"union all[\s\S]*?\)\s+(as\s+)?[`\x22'\[]?t\d+[`\x22'\]]?\s*\)");
    }

    // Corrective attempt 3: a From(...)-wrapped keyed result exposes the envelope's projected
    // output names, so the wrapper must reference "Id" (the envelope output), not the folded
    // physical `id` PostgreSQL cannot resolve against the quoted alias.
    [Fact]
    public void UnionBy_WrappedFrom_ShouldReferenceEnvelopeOutputNames()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, ctx.From(e.UnionBy(e.Where(x => x.Id >= 2), x => x.Int)).ToCommand());

        sql.Should().Contain("\x22Id\x22 as \x22id\x22");
    }
    [Fact]
    public void IntersectBy_ShouldEmitExistsEnvelope()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.IntersectBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("exists (").And.Contain("is null");
    }

    [Fact]
    public void ExceptBy_ShouldEmitNotExistsEnvelope()
    {
        using var ctx = PostgresTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.ExceptBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("not exists (").And.Contain("is null");
    }

    // Corrective attempt 3 (recheck4 F-510-PG-builder): a whole-element operation before a keyed
    // one wraps the combined left operand as a derived source; the keyed branch must reference
    // the derived body's physical output (`id`), not a case-only forced alias ("id"/"Id" are
    // distinct quoted identifiers on PostgreSQL).
    [Fact]
    public void UnionBy_AfterWholeExcept_ShouldReferenceDerivedPhysicalOutput()
    {
        using var ctx = PostgresTestContext.Create();
        var s = ctx.From<ISimpleEntity>();
        var c = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, s.Select(it => it.Id)
            .Except(c.Select(it => (int)it.Id))
            .UnionBy(s.Select(it => it.Id), it => it));

        sql.Should().Contain("except");
        // The derived left body keeps its physical output name (`id`, first branch unaliased) and
        // the branch reads that name; a forced `id as "Id"` alias in the body would rename the
        // derived column away from what the branch references.
        sql.Should().Contain("from (select id\n from simple_entity");
        sql.Should().Contain("id as \"__nextorm_k0\", 0 as \"__nextorm_side\"");
        sql.Should().NotContain("from (select id as \"Id\"\n from simple_entity");
    }

    // Corrective attempt 3 (recheck4 F-510-PG-builder): a From(...)-wrapped scalar keyed result
    // is consumed through the physical output name (`id`); the envelope must expose that name
    // (aliased from the property name), not the bare property name "Id".
    [Fact]
    public void UnionBy_WrappedScalar_ShouldExposePhysicalOutputName()
    {
        using var ctx = PostgresTestContext.Create();
        var s = ctx.From<ISimpleEntity>();
        var c = ctx.From<IComplexEntity>();
        var cmd = s.Select(it => it.Id)
            .Except(c.Select(it => (int)it.Id))
            .UnionBy(s.Select(it => it.Id), it => it);

        var sql = SqlOf<int>(ctx, ctx.From(cmd).OrderBy(it => it));

        sql.Should().Contain("select \"Id\" as \"id\"");
        sql.Should().Contain("select \"id\"");
    }

    [Fact]
    public void UnionBy_AfterWholeUnionEntity_ShouldReferenceDerivedPhysicalOutput()
    {
        using var ctx = PostgresTestContext.Create();
        var c = ctx.From<IComplexEntity>();

        var sql = SqlOf<IComplexEntity>(ctx, c.Where(it => it.Id == 2)
            .Union(c.Where(it => it.Id == 3))
            .UnionBy(c.Where(it => it.Id == 4), it => it.Int));

        // The derived body emits physical `id` (unaliased) and the branch reads it as "Id".
        sql.Should().Contain("from (select id, nullableint as \"Int\"");
        sql.Should().Contain("select id as \"Id\", \"Int\" as \"Int\"");
        sql.Should().NotContain("from (select id as \"Id\", nullableint as \"Int\"");
    }
}
