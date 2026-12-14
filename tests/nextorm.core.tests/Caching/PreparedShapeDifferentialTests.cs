using System.Linq.Expressions;
using FluentAssertions;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// Phase-3a/4c corpus: the prepared-command IR is the sole plan identity, so this corpus asserts the
/// expected equal/unequal verdict for each pair directly on the canonical stream. The legacy structural
/// oracle was deleted in phase 4c; the comparer now delegates to the same stream.
/// </summary>
[Collection("Query cache controls")] // clears the process-wide plan store; see Caching/QueryCacheControlsTests
public sealed class PreparedShapeDifferentialTests
{
    private const string SqlServerPlaceholder =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    private static SqlServerDataContext CreateSqlServerContext()
        => new(SqlServerPlaceholder, new DataContextBuilder());

    private static void AssertParity(
        QueryCommand left,
        QueryCommand right,
        bool expected,
        Action<QueryCommand, QueryCommand>? configure = null)
    {
        left.PrepareCommand(false, TestContext.Current.CancellationToken);
        right.PrepareCommand(false, TestContext.Current.CancellationToken);
        configure?.Invoke(left, right);

        var leftShape = QueryCommand.PreparedShape.Capture(left);
        var rightShape = QueryCommand.PreparedShape.Capture(right);

        leftShape.Should().NotBeNull("the corpus uses representable prepared forms");
        rightShape.Should().NotBeNull("the corpus uses representable prepared forms");

        var ir = leftShape!.Matches(rightShape);
        var detail = $"ir={ir} leftCondition={left.PreparedCondition} rightCondition={right.PreparedCondition}";
        if (left.Ctes is { Count: > 0 } lc && right.Ctes is { Count: > 0 } rc)
        {
            detail += $" leftCte={lc[0].Query.PreparedCondition} rightCte={rc[0].Query.PreparedCondition}";
        }
        ir.Should().Be(expected, "the corpus pair must have the expected IR verdict: {0}", detail);

        // Exercise the warm lookup independently of the bucket hash, including unequal pairs.
        try
        {
            QueryCommand.PreparedShape.TryCaptureProbe(right, out _, out var generation).Should().BeTrue();
            QueryCommand.PreparedShape.TryMatchProbeBuffer(leftShape.Packed!, generation, out var match)
                .Should().BeTrue();
            match.Should().Be(expected, "packed-to-probe equality must agree with stored equality: {0}", detail);
        }
        finally
        {
            QueryCommand.PreparedShape.ReleaseProbeHandles();
        }

        if (expected)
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

    private static QueryCommand<int> CapturedSubqueryShape(IDataContext ctx, int threshold)
    {
        var subquery = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

        // The renderer prepares the nested command before the outer statement is rendered; the
        // differential corpus never renders SQL, so it prepares the nested command explicitly.
        subquery.PrepareCommand(false, TestContext.Current.CancellationToken);

        return ctx.From<SimpleEntity>()
            .Where(x => SqlFunctions.Sql.exists(subquery))
            .Select(x => x.Id);
    }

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
        AssertEqual(CapturedSubqueryShape(ctx, 10), CapturedSubqueryShape(ctx, 11));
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

    [Fact]
    public void CapturedCommandMember_ShouldBeSerializedRecursively()
    {
        using var ctx = CreateSqlServerContext();
        var leftCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);
        var rightCommand = ctx.From<SimpleEntity>().Where(x => x.Id > 20).Select(x => x.Id);
        leftCommand.PrepareCommand(false, TestContext.Current.CancellationToken);
        rightCommand.PrepareCommand(false, TestContext.Current.CancellationToken);

        var left = SimpleShape(ctx);
        var right = SimpleShape(ctx);
        left.PrepareCommand(false, TestContext.Current.CancellationToken);
        right.PrepareCommand(false, TestContext.Current.CancellationToken);
        left.PreparedCondition = CapturedCommandCondition(leftCommand);
        right.PreparedCondition = CapturedCommandCondition(rightCommand);

        var comparer = left.GetPreparedPlanComparer();
        comparer.Equals(left, right).Should().BeFalse(
            "the plan comparer is the IR: a captured command's own structure is part of the key");

        var leftShape = QueryCommand.PreparedShape.Capture(left);
        var rightShape = QueryCommand.PreparedShape.Capture(right);
        leftShape.Should().NotBeNull("the captured command is serialised into the token stream");
        rightShape.Should().NotBeNull();
        leftShape!.Matches(rightShape).Should().BeFalse(
            "the IR folds the captured command's own structure into the key");
    }

    private static Expression CapturedCommandCondition(QueryCommand<int> command)
    {
        var holder = new CommandHolder { Command = command };
        return Expression.Call(
            Expression.Constant(null, typeof(CommonFunctions)),
            typeof(CommonFunctions).GetMethod(nameof(CommonFunctions.exists))!,
            Expression.Field(Expression.Constant(holder), nameof(CommandHolder.Command)));
    }

    private sealed class CommandHolder
    {
        public QueryCommand<int>? Command;
    }

    [Fact]
    public void PreparedComponents_ShouldFollowTheDescriptorContract()
    {
        using var ctx = CreateSqlServerContext();

        AssertParity(SimpleShape(ctx), SimpleShape(ctx), expected: true, (left, right) =>
        {
            left.PreparedComponents = [new TestQueryComponentDescriptor("same", 7)];
            right.PreparedComponents = [new TestQueryComponentDescriptor("same", 7)];
        });

        // Same StructuralHash, different StructurallyEquals: the bucket is shared, the exact
        // comparison must still reject the pair (the descriptor token carries both dimensions).
        AssertParity(SimpleShape(ctx), SimpleShape(ctx), expected: false, (left, right) =>
        {
            left.PreparedComponents = [new TestQueryComponentDescriptor("same", 7)];
            right.PreparedComponents = [new TestQueryComponentDescriptor("different", 7)];
        });
    }

    [Fact]
    public void NonImmutableConstants_ShouldKeepTheLegacyStructuralEquality()
    {
        using var ctx = CreateSqlServerContext();

        AssertParity(SimpleShape(ctx), SimpleShape(ctx), expected: true, (left, right) =>
        {
            left.PreparedCondition = Expression.Constant(new[] { 1, 2, 3 });
            right.PreparedCondition = Expression.Constant(new[] { 1, 2, 3 });
        });

        AssertParity(SimpleShape(ctx), SimpleShape(ctx), expected: false, (left, right) =>
        {
            left.PreparedCondition = Expression.Constant(new[] { 1, 2, 3 });
            right.PreparedCondition = Expression.Constant(new[] { 1, 2, 4 });
        });
    }

    // --- rendering overrides --------------------------------------------------------------------

    [Fact]
    public void RenderingOverrides_ShouldKeepThePreparedIdentityDistinct()
    {
        using var ctx = CreateSqlServerContext();

        AssertUnequal(
            SimpleShape(ctx).WithQuotedIdentifiers(true),
            SimpleShape(ctx).WithQuotedIdentifiers(false));
        AssertUnequal(
            SimpleShape(ctx).WithKeywordCase(KeywordCase.Upper),
            SimpleShape(ctx).WithKeywordCase(KeywordCase.Lower));

        // The context default resolves to no timeout (null), so this pair also covers null vs non-null.
        AssertUnequal(SimpleShape(ctx), SimpleShape(ctx).WithCommandTimeout(30));
        AssertUnequal(
            SimpleShape(ctx).WithCommandTimeout(30),
            SimpleShape(ctx).WithCommandTimeout(42));
    }

    [Fact]
    public void ExplicitRenderingOverrides_ShouldKeepThePreparedIdentityEqual()
    {
        using var ctx = CreateSqlServerContext();

        QueryCommand<int> Configured() => SimpleShape(ctx)
            .WithQuotedIdentifiers(true)
            .WithKeywordCase(KeywordCase.Upper)
            .WithCommandTimeout(42);

        AssertEqual(Configured(), Configured());
    }
}
