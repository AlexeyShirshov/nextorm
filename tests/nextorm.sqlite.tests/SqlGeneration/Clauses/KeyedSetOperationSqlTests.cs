using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

/// <summary>
/// Keyed set operations (#510) SQL generation on the SQLite dialect: the ranked envelope
/// (<c>row_number() over (partition by ...)</c>) for <c>UnionBy</c> and the NULL-safe
/// <c>EXISTS</c> envelopes for <c>IntersectBy</c>/<c>ExceptBy</c>. Behavioural (live) coverage
/// lives in the integration suite's <c>CommonTestSuite.SetOperations</c>.
/// </summary>
public class KeyedSetOperationSqlTests
{
    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    private static string SqlOf<T>(IDataContext ctx, QueryCommand<T> cmd)
        => Normalize(((DbPreparedQueryCommand<T>)ctx.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None))
            .DbCommand.CommandText);

    [Fact]
    public void UnionBy_Entity_ShouldEmitRankedEnvelope()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("partition by").And.Contain("__nextorm_rn")
            .And.Contain("union all").And.Contain("__nextorm_side");
    }


    // Corrective attempt 3: the union-all derived table inside the ranked envelope must carry
    // its own alias (SQL Server/MySQL/MariaDB reject an unaliased derived table).
    [Fact]
    public void UnionBy_ShouldAliasInnerUnionDerivedTable()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Id).ToCommand());

        sql.Should().MatchRegex(@"union all[\s\S]*?\)\s+(as\s+)?[`\x22'\[]?t\d+[`\x22'\]]?\s*\)");
    }
    [Fact]
    public void UnionBy_ProjectedScalar_ShouldEmitRankedEnvelope()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => x.Id).UnionBy(e.Select(x => x.Id), x => x));

        sql.Should().Contain("row_number()").And.Contain("partition by");
    }

    [Fact]
    public void IntersectBy_ShouldEmitExistsEnvelope()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.IntersectBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("exists (").And.Contain("is null");
    }

    [Fact]
    public void ExceptBy_ShouldEmitNotExistsEnvelope()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.ExceptBy(e.Where(x => x.Id <= 2), x => x.Id).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("not exists (").And.Contain("is null");
    }

    [Fact]
    public void UnionBy_WithWhereOnBranches_ShouldRenderFiltersInsideEnvelope()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.Where(x => x.Id > 1).UnionBy(e.Where(x => x.Id < 3), x => x.Int).ToCommand());

        sql.Should().Contain("where").And.Contain("row_number()");
    }

    [Fact]
    public void UnionBy_ThenOrderBy_ShouldEmitOrdinalOrderBy()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => x.Id).UnionBy(e.Select(x => x.Id), x => x).OrderBy(x => x));

        sql.Should().Contain("order by 1");
    }

    [Fact]
    public void SetOperationAfterKeyed_ShouldRefuseWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e.Select(x => x.Id)
            .UnionBy(e.Select(x => x.Id), x => x)
            .Except(e.Select(x => x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*last set operation*");
    }

    [Fact]
    public void UnionBy_EntityThenOrderByAndSelect_ShouldRenderEnvelopePayload()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<IComplexEntity>();

        var sql = SqlOf(ctx, e.UnionBy(e.Where(x => x.Id > 2), x => x.Int).OrderBy(x => x.Id).Select(x => x.String));

        sql.Should().Contain("row_number()");
    }

    [Fact]
    public void UnionBy_AfterWholeElementExceptScalarOrderByIdentity_ShouldRender()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => x.Id)
            .Except(e.Select(x => x.Id))
            .UnionBy(e.Select(x => x.Id), x => x)
            .OrderBy(x => x));

        sql.Should().Contain("row_number()").And.Contain("order by 1");
    }

    [Fact]
    public void UnionBy_WholeElementBeforeKeyed_ShouldRender()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var sql = SqlOf(ctx, e.Select(x => x.Id)
            .Except(e.Select(x => x.Id))
            .UnionBy(e.Select(x => x.Id), x => x));

        sql.Should().Contain("except").And.Contain("row_number()");
    }

    // Corrective attempt 2 (F-probe-1): query components on the LEFT node of a keyed set
    // operation must refuse with the cause-specific marker before the component-rebuild
    // intercept can discard them; the right arm already refused and stays pinned.
    [Fact]
    public void UnionBy_ComponentsOnLeft_ShouldRefuseWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();
        var cmd = e.Select(x => x.Id).UnionBy(e.Select(x => x.Id), x => x);
        cmd.Components = new IQueryComponent[] { new StubQueryComponent() };

        var act = () => SqlOf(ctx, cmd);

        act.Should().Throw<NotSupportedException>().WithMessage("*Query components*");
    }

    [Fact]
    public void UnionBy_ComponentsOnRight_ShouldRefuseWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();
        var right = e.Select(x => x.Id);
        right.Components = new IQueryComponent[] { new StubQueryComponent() };
        var cmd = e.Select(x => x.Id).UnionBy(right, x => x);

        var act = () => SqlOf(ctx, cmd);

        act.Should().Throw<NotSupportedException>().WithMessage("*Query components*");
    }

    [Fact]
    public void UnionBy_ThenDirectUnion_ShouldRefuseWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();

        var act = () => SqlOf(ctx, e.Select(x => x.Id)
            .UnionBy(e.Select(x => x.Id), x => x)
            .Union(e.Select(x => x.Id)));

        act.Should().Throw<NotSupportedException>().WithMessage("*must be the last set operation*");
    }

    [Fact]
    public void UnionBy_WrappedWithFrom_ThenUnion_ShouldRenderEnvelopeAndUnion()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();
        var keyed = e.Select(x => x.Id).UnionBy(e.Select(x => x.Id), x => x);

        var sql = SqlOf<int>(ctx, ctx.From(keyed).Union(e.Select(x => x.Id)).ToCommand());

        sql.Should().Contain("row_number()").And.Contain("union");
    }

    // The keyed guard's per-parent refusal must fire on the left node even when the per-parent
    // shape is otherwise valid (partition key present), instead of being shadowed by the
    // per-parent lowering's own refusals.
    [Fact]
    public void UnionBy_PerParentPagingOnLeftWithPartitionKey_ShouldRefuseWithReason()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<ISimpleEntity>();
        var cmd = e.Select(x => x.Id).UnionBy(e.Select(x => x.Id), x => x);
        cmd.PerParentPaging = true;
        cmd.PerParentPartition = (ISimpleEntity x) => x.Id;

        var act = () => SqlOf(ctx, cmd);

        act.Should().Throw<NotSupportedException>().WithMessage("*Per-parent paging*");
    }

    // Public shape: ordering a keyed result by a member outside its projection is refused at
    // preparation with the preparer's reason (the SqlBuilder guard behind it is covered by
    // prepared-state probes, not by this public fact).
    [Fact]
    public void UnionBy_OrderByNotProjectedMemberPublic_ShouldRefuseAtPreparation()
    {
        using var ctx = SqliteTestContext.Create();
        var e = ctx.From<IComplexEntity>();
        QueryCommand<ProbeRow> keyedCmd = e.Select(x => new ProbeRow { Id = x.Id, Int = x.Int })
            .UnionBy(e.Select(x => new ProbeRow { Id = x.Id, Int = x.Int }), x => x.Id);
        var keyed = keyedCmd.OrderBy(x => x.String);

        var act = () => SqlOf(ctx, keyed);

        act.Should().Throw<QueryPreparationException>().WithMessage("*is not part of the projection*");
    }

    private sealed class ProbeRow
    {
        public long Id { get; set; }

        public int? Int { get; set; }

        public string? String { get; set; }
    }

    private sealed class StubQueryComponent : IQueryComponent
    {
        public Type Slot => GetType();

        public QueryComponentContribution Contribution => QueryComponentContribution.AdditivePredicate;

        public IQueryComponentDescriptor Prepare(IQueryComponentPrepareContext context) => new Descriptor(Slot);

        public void BuildQuery(IQueryComponentBuildContext context)
        {
        }

        private sealed class Descriptor(Type slot) : IQueryComponentDescriptor
        {
            public Type Slot { get; } = slot;

            public Type ComponentType => typeof(StubQueryComponent);

            public QueryComponentContribution Contribution => QueryComponentContribution.AdditivePredicate;

            public string Discriminator => "stub";

            public int StructuralHash => 42;

            public bool StructurallyEquals(IQueryComponentDescriptor? other) => other is Descriptor && other.Slot == Slot;
        }
    }
}
