using FluentAssertions;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-3a differential: the prepared-command IR must agree with the legacy
/// <see cref="QueryPlanEqualityComparer"/> on equal and unequal pairs of prepared commands. The encoder
/// has no production consumer yet; this test is the only proof of parity.
/// </summary>
[Collection("Query cache controls")] // clears the process-wide plan store; see Caching/QueryCacheControlsTests
public sealed class PreparedShapeDifferentialTests
{
    private const string SqlServerPlaceholder =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    private static SqlServerDataContext CreateSqlServerContext()
        => new(SqlServerPlaceholder, new DataContextBuilder());

    private static void AssertParity(QueryCommand left, QueryCommand right, bool expected)
    {
        left.PrepareCommand(false, TestContext.Current.CancellationToken);
        right.PrepareCommand(false, TestContext.Current.CancellationToken);

        var comparer = left.GetQueryPlanEqualityComparer();
        var legacy = comparer.Equals(left, right);

        var leftShape = QueryCommand.PreparedShape.Capture(left);
        var rightShape = QueryCommand.PreparedShape.Capture(right);

        leftShape.Should().NotBeNull("the differential corpus uses representable prepared forms");
        rightShape.Should().NotBeNull("the differential corpus uses representable prepared forms");

        var ir = leftShape!.Matches(rightShape);
        var detail = $"legacy={legacy} ir={ir} leftCondition={left.PreparedCondition} rightCondition={right.PreparedCondition}";
        if (left.Ctes is { Count: > 0 } lc && right.Ctes is { Count: > 0 } rc)
        {
            detail += $" leftCte={lc[0].Query.PreparedCondition} rightCte={rc[0].Query.PreparedCondition}";
        }
        legacy.Should().Be(expected, "the corpus pair must have the expected legacy verdict: {0}", detail);
        ir.Should().Be(legacy,
            "the canonical prepared stream must reproduce the legacy plan-key comparison: {0}", detail);

        if (legacy)
        {
            leftShape.Fingerprint.Should().Be(rightShape!.Fingerprint,
                "equal prepared shapes must hash alike");
        }
    }

    private static void AssertEqual(QueryCommand left, QueryCommand right)
        => AssertParity(left, right, expected: true);

    private static void AssertUnequal(QueryCommand left, QueryCommand right)
        => AssertParity(left, right, expected: false);

    // --- corpus shapes ---------------------------------------------------------------------------

    private static QueryCommand<int> SimpleShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);

    private static QueryCommand<int> CapturedThresholdShape(IDataContext ctx, int threshold)
        => ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    private static QueryCommand<int> PagedSortedShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Select(x => x.Id).OrderBy(x => x).Offset(10).Limit(5);

    private static QueryCommand<int> DistinctShape(IDataContext ctx)
        => ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id).Distinct();

    private static QueryCommand<int> SetOperationShape(IDataContext ctx, bool except)
    {
        var left = ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id);
        var right = ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        return except ? left.Except(right) : left.Intersect(right);
    }

    private static QueryCommand<int> CteShape(IDataContext ctx)
        => CteShape(ctx, bump: false);

    private static QueryCommand<int> CteShape(IDataContext ctx, bool bump)
    {
        var recent = bump
            ? ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { Value = c.Id + 1 })
            : ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { Value = c.Id });
        return ctx.With("recent", recent)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["value"].AsInt == s.Id)
            .Select(p => p.Item1["value"].AsInt);
    }

    private static QueryCommand<int> SubquerySourceShape(IDataContext ctx)
        => SubquerySourceShape(ctx, greater: true);

    private static QueryCommand<int> SubquerySourceShape(IDataContext ctx, bool greater)
    {
        var inner = greater
            ? ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => new { x.Id })
            : ctx.From<SimpleEntity>().Where(x => x.Id < 0).Select(x => new { x.Id });
        return ctx.From(inner).Select(t => t.Id);
    }

    private static QueryCommand<int> JoinShape(IDataContext ctx)
        => ctx.From<SimpleEntity>()
            .Join(ctx.From<SimpleEntity>(), (a, b) => a.Id == b.Id)
            .Select(p => p.Item1.Id);

    private static QueryCommand GroupShape(IDataContext ctx)
        => ctx.From<SimpleEntity>()
            .GroupBy(x => x.Id)
            .Select(x => new { x.Id, Count = SqlFunctions.Sql.count() });

    private static QueryCommand<int> TagShape(IDataContext ctx, string tag)
        => ctx.From<SimpleEntity>().WithTag(tag).Select(x => x.Id);

    // --- equal pairs -----------------------------------------------------------------------------

    [Fact]
    public void EqualPreparedShapes_ShouldMatchTheLegacyComparer()
    {
        using var ctx = CreateSqlServerContext();

        AssertEqual(SimpleShape(ctx), SimpleShape(ctx));
        AssertEqual(CapturedThresholdShape(ctx, 10), CapturedThresholdShape(ctx, 11));
        AssertEqual(PagedSortedShape(ctx), PagedSortedShape(ctx));
        AssertEqual(DistinctShape(ctx), DistinctShape(ctx));
        AssertEqual(SetOperationShape(ctx, except: true), SetOperationShape(ctx, except: true));
        AssertEqual(CteShape(ctx), CteShape(ctx));
        AssertEqual(SubquerySourceShape(ctx), SubquerySourceShape(ctx));
        AssertEqual(JoinShape(ctx), JoinShape(ctx));
        AssertEqual(GroupShape(ctx), GroupShape(ctx));
    }

    // --- unequal pairs ---------------------------------------------------------------------------

    [Fact]
    public void DifferentPreparedShapes_ShouldNotMatchTheLegacyComparer()
    {
        using var ctx = CreateSqlServerContext();

        AssertUnequal(SimpleShape(ctx), ctx.From<SimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id));
        AssertUnequal(PagedSortedShape(ctx), ctx.From<SimpleEntity>().Select(x => x.Id).OrderByDescending(x => x).Offset(10).Limit(5));
        AssertUnequal(PagedSortedShape(ctx), ctx.From<SimpleEntity>().Select(x => x.Id).OrderBy(x => x).Offset(11).Limit(5));
        AssertUnequal(DistinctShape(ctx), ctx.From<SimpleEntity>().Where(x => x.Id > 0).Select(x => x.Id));
        AssertUnequal(SetOperationShape(ctx, except: true), SetOperationShape(ctx, except: false));
        AssertUnequal(TagShape(ctx, "a"), TagShape(ctx, "b"));
        AssertUnequal(CteShape(ctx, bump: false), CteShape(ctx, bump: true));
        AssertUnequal(SubquerySourceShape(ctx, greater: true), SubquerySourceShape(ctx, greater: false));
        AssertUnequal(
            JoinShape(ctx),
            ctx.From<SimpleEntity>()
                .Join(ctx.From<SimpleEntity>(), (a, b) => a.Id != b.Id)
                .Select(p => p.Item1.Id));
        AssertUnequal(
            ctx.From<SimpleEntity>().Window("w", partitionBy: [x => x.Id]).Select(x => x.Id),
            ctx.From<SimpleEntity>().Window("w", partitionBy: [x => x.Id % 2]).Select(x => x.Id));
        AssertUnequal(
            GroupShape(ctx),
            ctx.From<SimpleEntity>()
                .GroupBy(x => x.Id % 2)
                .Select(x => new { x.Id, Count = SqlFunctions.Sql.count() }));
    }

    // --- totalization slices --------------------------------------------------------------------

    [Fact]
    public void NanDoubleField_ShouldBeKeyableAndNeverMatch()
    {
        using var ctx = CreateSqlServerContext();
        var left = ctx.From<SimpleEntity>().Select(x => x.Id);
        left.SampleRatio = double.NaN;
        var right = ctx.From<SimpleEntity>().Select(x => x.Id);
        right.SampleRatio = double.NaN;

        left.PrepareCommand(false, TestContext.Current.CancellationToken);
        right.PrepareCommand(false, TestContext.Current.CancellationToken);

        var leftShape = QueryCommand.PreparedShape.Capture(left);
        var rightShape = QueryCommand.PreparedShape.Capture(right);

        leftShape.Should().NotBeNull("NaN is encoded by the never-equal token instead of the legacy fallback");
        rightShape.Should().NotBeNull();
        leftShape!.Matches(rightShape).Should().BeFalse(
            "the legacy comparer compares NaN fields with ==, so two NaN shapes never match");
    }

    [Fact]
    public void DeepNestedCommand_ShouldBeKeyable()
    {
        using var ctx = CreateSqlServerContext();
        QueryCommand<int> command = ctx.From<SimpleEntity>().Select(x => x.Id);
        for (var i = 0; i < 9; i++)
            command = ctx.From(command).Select(x => x + 1);

        command.PrepareCommand(false, TestContext.Current.CancellationToken);

        var shape = QueryCommand.PreparedShape.Capture(command);
        shape.Should().NotBeNull("the IR has no depth limit; the legacy comparer has none either");
    }
}
