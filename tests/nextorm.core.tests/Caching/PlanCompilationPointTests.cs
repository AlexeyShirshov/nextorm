using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #549 (IR/H): single compilation point — miss/uncached compile from packed IR by cursor
/// without authored Expression keys; strip probes null the registered root sources after
/// preparation and compilation must still produce the same SQL.
/// </summary>
[Collection("Query cache controls")]
public sealed class PlanCompilationPointTests
{
    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static void StripRoots(QueryAnalysis analysis)
    {
        var field = typeof(QueryAnalysis).GetField("_expressions",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var roots = (Array)field.GetValue(analysis)!;
        var rootType = roots.GetType().GetElementType()!;
        for (var i = 0; i < roots.Length; i++)
        {
            var root = roots.GetValue(i)!;
            var start = rootType.GetProperty("Start")!.GetValue(root);
            var stripped = Activator.CreateInstance(rootType, null, start);
            roots.SetValue(stripped, i);
        }
    }

    [Fact]
    public void StripRoots_MissAndUncached_CompileSameSql()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var baseline = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var baselineText = BoundQueryInvocation<int>.GetPlan(
            ctx.GetPreparedQueryCommand(baseline, false, true, token))!.CommandText;

        ctx.PurgeQueryCache();
        var stripped = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        stripped.PrepareCommand(false, token);
        var analysis = stripped.Prep!.Analysis!;
        StripRoots(analysis);

        var prepared = ctx.GetPreparedQueryCommand(stripped, false, false, token);
        var text = BoundQueryInvocation<int>.GetPlan(prepared)!.CommandText;
        text.Should().Be(baselineText, "compilation proceeds from cursors with authored roots stripped");
        Observed($"strip-miss-uncached sameSql={text == baselineText} whereCursorNull={analysis.WhereCursor is null}");
    }

    [Fact]
    public void StripRoots_HitDoesNotCompile()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var warm = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var warmPlan = BoundQueryInvocation<int>.GetPlan(ctx.GetPreparedQueryCommand(warm, false, true, token))!;

        var hit = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        hit.PrepareCommand(false, token);
        StripRoots(hit.Prep!.Analysis!);

        var decoded = 0;
        using var scope = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage.ToString().StartsWith("DecodedSql", StringComparison.Ordinal)
                && ReferenceEquals(item.Command, hit))
                decoded++;
        });
        var prepared = ctx.GetPreparedQueryCommand(hit, false, true, token);
        BoundQueryInvocation<int>.GetPlan(prepared).Should().BeSameAs(warmPlan);
        decoded.Should().Be(0, "a hit performs no compilation (numbers #546/#548 unchanged)");
        Observed($"strip-hit decoded={decoded} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(prepared), warmPlan)}");
    }

    [Fact]
    public void RoleCursors_WhereSortArrayJoin_ResolvedAtPreparation()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        var command = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        command.PrepareCommand(false, token);
        var analysis = command.Prep!.Analysis!;

        var viaExpression = analysis.TryGetExpression(command.PreparedCondition!, out var exprCursor);
        Observed($"role-cursors whereNull={analysis.WhereCursor is null} preWhereNull={analysis.PreWhereCursor is null} tryGetExpr={viaExpression} cursorEqual={analysis.WhereCursor == exprCursor}");
        analysis.WhereCursor.Should().NotBeNull();
        viaExpression.Should().BeTrue();
        analysis.WhereCursor!.Value.Should().Be(exprCursor);
    }
}
