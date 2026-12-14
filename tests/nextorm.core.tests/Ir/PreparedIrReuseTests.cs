using FluentAssertions;
using NextORM.Sqlite;
using NextORM.SqlServer;

namespace NextORM.Core.Tests;

/// <summary>
/// #534 (IR/B): a prepared command's IR may be reused only while every dependency it folded in is
/// still current — including nested commands and CTE bodies — and a value-only change must rebind
/// fresh data without rebuilding the structural form.
/// </summary>
[Collection("Query cache controls")] // clears the process-wide plan store; see Caching/QueryCacheControlsTests
public sealed class PreparedIrReuseTests
{
    private const string SqlServerPlaceholder =
        "Server=localhost,1433;Database=nextorm;User Id=sa;Password=nextorm!Passw0rd;TrustServerCertificate=True";

    private static SqlServerDataContext CreateSqlServerContext()
        => new(SqlServerPlaceholder, new DataContextBuilder());

    private static SqliteDataContext CreateSqliteContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenNestedSubqueryInValuesGrow()
    {
        using var ctx = CreateSqlServerContext();
        var token = TestContext.Current.CancellationToken;
        var ids = new List<int> { 1 };
        var inner = ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
        var parent = ctx.From(inner).Select(t => t.Id);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        var shapeOne = parentAnalysis.Shape!;

        parent.RefreshInValuesShape();
        parent.EnsureAnalysis().Should().BeSameAs(parentAnalysis,
            "unchanged nested dependencies keep the prepared IR");

        ids.Add(2);
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "an IN-length change in a nested command invalidates the dependent form");
        rebuilt.Shape.Should().NotBeNull().And.NotBeSameAs(shapeOne);

        var freshInner = ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
        var freshParent = ctx.From(freshInner).Select(t => t.Id);
        freshParent.PrepareCommand(false, token);
        rebuilt.Shape!.Matches(freshParent.Prep!.Analysis!.Shape!)
            .Should().BeTrue("the rebuilt parent IR matches a fresh parent over the grown list");
        rebuilt.Shape!.Matches(shapeOne).Should().BeFalse(
            "the old dependent form must not be applied to the changed nested dependency");
    }

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenCteBodyInValuesGrow()
    {
        using var ctx = CreateSqlServerContext();
        var token = TestContext.Current.CancellationToken;
        var ids = new List<int> { 1 };
        var body = ctx.From<SimpleEntity>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id });
        var parent = ctx.With("recent", body)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        parent.RefreshInValuesShape();
        parent.EnsureAnalysis().Should().BeSameAs(parentAnalysis,
            "an unchanged CTE body keeps the parent prepared IR");

        ids.Add(2);
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "an IN-length change in a CTE body invalidates the dependent form");

        var freshBody = ctx.From<SimpleEntity>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id });
        var freshParent = ctx.With("recent", freshBody)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        freshParent.PrepareCommand(false, token);
        rebuilt.Shape!.Matches(freshParent.Prep!.Analysis!.Shape!)
            .Should().BeTrue("the rebuilt parent IR matches a fresh parent over the grown CTE list");
    }

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenNestedSubqueryTupleNullLayoutChanges()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var tuples = new List<(int, int?)> { (1, null), (2, 20) };
        var inner = ctx.From<TuplePair>()
            .Where(x => tuples.Contains(new ValueTuple<int, int?>(x.Id, x.Tag)))
            .Select(x => new { x.Id });
        var parent = ctx.From(inner).Select(t => t.Id);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        parent.RefreshInValuesShape();
        parent.EnsureAnalysis().Should().BeSameAs(parentAnalysis);

        tuples = [(1, 10), (2, null)];
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "the NULL position layout of a nested tuple value list is part of the dependent form");
    }

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenNestedCommandTerminalFlagChanges()
    {
        using var ctx = CreateSqlServerContext();
        var token = TestContext.Current.CancellationToken;
        var body = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        var parent = ctx.With("recent", body)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        var bodyAnalysis = body.Prep!.Analysis!;

        // The correlated-subquery terminal rewrite mutates these flags on an already-prepared child
        // (First -> FirstOrDefault / Single), so its prepared form is no longer current.
        body.DefaultOnEmpty = true;
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "a terminal-shape change in the child invalidates the dependent parent form");
        body.EnsureAnalysis().Should().NotBeSameAs(bodyAnalysis,
            "the child's own prepared form must reflect the changed terminal flag");
    }

    [Fact]
    public void ParentAnalysis_ShouldReprepareAResetNestedCommandBeforeRebuilding()
    {
        using var ctx = CreateSqlServerContext();
        var token = TestContext.Current.CancellationToken;
        var body = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        var parent = ctx.With("recent", body)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        body.ResetPreparation();
        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "a reset nested dependency invalidates the parent preparation");
        body.IsPrepared.Should().BeTrue(
            "the parent rebuild must restore the nested command's IR before folding it in");

        var freshBody = ctx.From<SimpleEntity>().Where(c => c.Id > 1).Select(c => new { c.Id });
        var freshParent = ctx.With("recent", freshBody)
            .From("recent")
            .Join(ctx.From<SimpleEntity>(), (r, s) => r["id"].AsInt == s.Id)
            .Select(p => p.Item1["id"].AsInt);
        freshParent.PrepareCommand(false, token);
        rebuilt.Shape!.Matches(freshParent.Prep!.Analysis!.Shape!)
            .Should().BeTrue("the rebuilt parent IR must match a fresh preparation of the same graph");
    }

    [Fact]
    public void ParentAnalysis_ShouldRebuildWhenNestedSubquerySourceChanges()
    {
        using var ctx = CreateSqlServerContext();
        var token = TestContext.Current.CancellationToken;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var parent = ctx.From(inner).Select(t => t.Id);
        parent.PrepareCommand(false, token);

        var parentAnalysis = parent.Prep!.Analysis!;
        var oldShape = parentAnalysis.Shape!;
        inner.From = new FromExpression("other_table");

        parent.RefreshInValuesShape();
        var rebuilt = parent.EnsureAnalysis();

        rebuilt.Should().NotBeSameAs(parentAnalysis,
            "a source-structure change in the nested command invalidates the dependent form");
        rebuilt.Shape!.Matches(oldShape).Should().BeFalse(
            "the old dependent form must not be applied to the changed child structure");
    }

    [Fact]
    public void ParentAnalysis_ShouldKeepTheFormAndRebindWhenOnlyANestedValueChanges()
    {
        using var ctx = CreateSqliteContext();
        var token = TestContext.Current.CancellationToken;
        var threshold = 10;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => new { x.Id });
        var parent = ctx.From(inner).Select(t => t.Id);

        var first = ctx.GetPreparedQueryCommand(parent, false, true, token);
        var firstAnalysis = parent.Prep!.Analysis!;
        ((BoundQueryInvocation<int>)first).Values.Should().Equal(10);

        threshold = 20;
        var second = ctx.GetPreparedQueryCommand(parent, false, true, token);

        parent.Prep!.Analysis.Should().BeSameAs(firstAnalysis,
            "a value-only change must reuse the same structural form");
        BoundQueryInvocation<int>.GetPlan(second).Should().BeSameAs(BoundQueryInvocation<int>.GetPlan(first));
        ((BoundQueryInvocation<int>)second).Values.Should().Equal(new object?[] { 20 },
            "the repeated execution binds the new value, not the stale first value");
    }

    public sealed class TuplePair
    {
        public int Id { get; set; }
        public int? Tag { get; set; }
    }
}
