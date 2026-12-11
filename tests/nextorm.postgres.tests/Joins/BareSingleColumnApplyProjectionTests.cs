using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Postgres.Tests;

/// <summary>
/// Issue #504: a bare projection (<c>p.Item2</c>) of a single-column correlated derived
/// <c>CrossApply</c> must bind the derived source's output column, not render an
/// unfinished <c>Item2.</c> reference. The member projection (<c>p.Item2.Id</c>) over an
/// entity-shaped derived source keeps working. No database is involved.
/// </summary>
public sealed class BareSingleColumnApplyProjectionTests
{
    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText.Replace("\r\n", "\n");

    private static string SqlCached<T>(IDataContext ctx, QueryCommand<T> cmd)
        => ((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None))
            .DbCommand.CommandText.Replace("\r\n", "\n");

    [Fact]
    public void BareSingleColumnCorrelatedApplyProjection_ShouldBindDerivedOutputColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 }));

        sql.Should().NotContain("Item2.", "the bare item must name the derived source's output column, not the projection member");
        sql.Should().Contain("select t4.id", "V is the derived source's single output column (x.Id)");
    }

    [Fact]
    public void BareSingleColumnCorrelatedApplyProjection_CachedSecondPrepare_ShouldBindDerivedOutputColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var firstCmd = ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 });
        var first = SqlCached(ctx, firstCmd);

        var secondCmd = ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 });
        var second = SqlCached(ctx, secondCmd);

        first.Should().NotContain("Item2.");
        second.Should().NotContain("Item2.", "the cached second prepare must bind the same derived output column");
        second.Should().Contain("select t4.id");
    }

    [Fact]
    public void BareSingleColumnCorrelatedApplyProjection_AfterPriorPrepareOnSameContext_ShouldBindDerivedOutputColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var priorSql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>().Where(x => x.Num == m.Num && x.Id > m.Id))
            .Select(p => new { V = p.Item2.Id }));
        priorSql.Should().NotContain("Item2.");

        var sql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 }));

        sql.Should().NotContain("Item2.", "a prior prepare on the same context must not change the bare-slot binding");
        sql.Should().Contain("select t");
    }

    [Fact]
    public void MemberProjectionOfCorrelatedApply_ShouldBindDerivedColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>().Where(x => x.Num == m.Num && x.Id > m.Id))
            .Select(p => new { V = p.Item2.Id }));

        sql.Should().NotContain("Item2.");
        sql.Should().Contain("select t4.id");
    }

    [Fact]
    public void ShapeVariants_ShouldBindDerivedOutputColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var variants = new Dictionary<string, string>
        {
            ["no-outer-where"] = SqlOf(ctx, ctx.From<Issue504Marker>()
                .CrossApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .Select(p => new { V = p.Item2 })),
            ["direct-bare"] = SqlOf(ctx, ctx.From<Issue504Marker>()
                .Where(m => m.Grp == 1)
                .CrossApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .Select(p => p.Item2)),
            ["outer-apply"] = SqlOf(ctx, ctx.From<Issue504Marker>()
                .Where(m => m.Grp == 1)
                .OuterApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .Select(p => new { V = p.Item2 })),
            ["orderby-bare"] = SqlOf(ctx, ctx.From<Issue504Marker>()
                .Where(m => m.Grp == 1)
                .CrossApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .OrderBy(p => p.Item2)
                .Select(p => new { V = p.Item2 })),
            ["where-bare"] = SqlOf(ctx, ctx.From<Issue504Marker>()
                .Where(m => m.Grp == 1)
                .CrossApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .Where(p => p.Item2 > 1)
                .Select(p => new { V = p.Item2 })),
        };

        foreach (var (name, sql) in variants)
            sql.Should().NotContain("Item2.", $"{name} must bind the derived output column: {sql}");
    }

    [Fact]
    public void QuotedAnonymousAndStringVariants_ShouldBindDerivedOutputColumn()
    {
        using var quoted = PostgresTestContext.CreateQuoted();

        var quotedSql = SqlOf(quoted, quoted.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => quoted.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 }));
        quotedSql.Should().NotContain("Item2.", $"quoted variant must bind: {quotedSql}");

        using var ctx = PostgresTestContext.Create();

        var anonSql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => new { x.Id }))
            .Select(p => new { V = p.Item2.Id }));
        anonSql.Should().NotContain("Item2.", $"anonymous derived member must bind: {anonSql}");

        var stringSql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Label))
            .Select(p => new { V = p.Item2 }));
        stringSql.Should().NotContain("Item2.", $"string scalar bare must bind: {stringSql}");
    }

    [Fact]
    public void BareSingleColumnApply_WithCapturedParameter_ShouldBindAndParameterize()
    {
        using var ctx = PostgresTestContext.Create();
        var bound = 1;

        var sql = SqlOf(ctx, ctx.From<Issue504Marker>()
                .Where(m => m.Grp == bound)
                .CrossApply(m => ctx.From<Issue504Marker>()
                    .Where(x => x.Num == m.Num && x.Id > m.Id)
                    .Select(x => x.Id))
                .Select(p => new { V = p.Item2 }));

        sql.Should().NotContain("Item2.", $"captured-parameter variant must bind: {sql}");
        sql.Should().Contain("select t");
    }

    [Fact]
    public void JoinScalarDerivedBare_ShouldBindDerivedOutputColumn()
    {
        using var ctx = PostgresTestContext.Create();

        var sql = SqlOf(ctx, ctx.From<Issue504Marker>()
            .CrossJoin(ctx.From<Issue504Marker>().Where(x => x.Grp == 1).Select(x => x.Id))
            .Select(p => new { V = p.Item2 }));

        sql.Should().NotContain("Item2.", $"join scalar bare must bind or refuse cleanly: {sql}");
    }

    [Fact]
    public void BareScalarSlotWithoutDerivedOutput_ShouldRefuseCleanlyAtBuild()
    {
        using var ctx = PostgresTestContext.Create();

        var command = ctx.From<Issue504Marker>()
            .Where(m => m.Grp == 1)
            .CrossApply(m => ctx.From<Issue504Marker>()
                .Where(x => x.Num == m.Num && x.Id > m.Id)
                .Select(x => x.Id))
            .Select(p => new { V = p.Item2 });

        SqlOf(ctx, command).Should().Contain("select t4.id", "the intact command binds the derived output column");

        // Fabricate the unbindable shape (the T324 binding-test pattern): replace the prepared
        // derived APPLY source with a plain physical source, so slot 2 exposes no derived output
        // column for the bare scalar item to bind to.
        command.Joins![0] = new JoinExpression(null, JoinType.CrossApply)
        {
            From = new FromExpression(typeof(Issue504Marker)),
            EntityType = typeof(int),
        };

        Action act = () => SqlOf(ctx, command);
        act.Should().Throw<BuildSqlCommandException>()
            .Which.Message.Should().Contain("bare projection item 'Item2'");
    }

    /// <summary>Marker row mirroring the issue's <c>pg4r_marker</c> shape.</summary>
    [SqlTable("pg4r_marker")]
    public sealed class Issue504Marker
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("num")]
        public int? Num { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("grp")]
        public int? Grp { get; set; }
    }
}
