using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using System.Text.RegularExpressions;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Extensions.Tests;

/// <summary>
/// Serialized with the other plan-cache hit assertions: a concurrent <c>PurgeQueryCache</c> on another
/// xunit thread evicts a cached plan this thread just stored (see <see cref="QueryPlanCacheCollection"/>).
/// There is no raw-recipe bypass: every fresh command is prepared (and inferred) exactly once, and its
/// prepared IR is then matched to the retained cached plan.
/// </summary>
[Collection("Query plan cache")]
public class D362CacheLifecycleBTests
{
    private sealed class E
    {
        public long Id { get; set; }
        public int? Score { get; set; }
        public string? Name { get; set; }
        public string? Category { get; set; }
        public decimal Amount { get; set; }
    }

    private static DbPreparedQueryCommand<T> Prepare<T>(IDataContext ctx, QueryCommand<T> cmd)
        => NextORM.Tests.PreparedPlanObservation.GetPlan(ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None));

    private static string Normalize(string sql) => sql.Replace("\r\n", "\n");

    // 1. Clone and CloneForCache preserve effective state -> same SQL
    [Fact]
    public void Clone_PreservesEffectiveState()
    {
        using var ctx = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        var e = ctx.From<E>();
        var cmd = SelectGroupExtensions.SelectGroup(e, (Expression<Func<E, long>>)(x => x.Id));
        var sql1 = Normalize(Prepare(ctx, cmd).SqlStmt ?? string.Empty);

        var clone = (QueryCommand<long>)cmd.Clone();
        var sql2 = Normalize(Prepare(ctx, clone).SqlStmt ?? string.Empty);
        sql1.Should().Be(sql2);
    }

    [Fact]
    public void CloneForCache_PreservesShapeAndRebinds()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        // The cache clone must carry the prepared effective state (grouping + HAVING) and the live
        // capture must rebind from the shared closure. Behaviour, not a not-null smoke check.
        var min = 6;
        var original = ctx.From<Grp>()
            .Where(x => x.Amount > min)
            .SelectGroupHaving(
                x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) },
                r => r.Total > 0);

        var preparedOriginal = ctx.GetPreparedQueryCommand(original, false, true, CancellationToken.None);
        var originalPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(preparedOriginal);
        var sql = Normalize(originalPlan.SqlStmt!);
        originalPlan.NoParams.Should().BeFalse();
        originalPlan.NeedsParamRefresh.Should().BeTrue("the captured value refreshes per execution");
        ctx.ToList(preparedOriginal).Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        }, "min = 6 keeps only the 10/20/7 rows");

        var clone = (QueryCommand<GrpRow>)original.CloneForCache();
        min = 0;

        var preparedClone = ctx.GetPreparedQueryCommand(clone, false, true, CancellationToken.None);
        var clonePlan = NextORM.Tests.PreparedPlanObservation.GetPlan(preparedClone);
        Normalize(clonePlan.SqlStmt!).Should().Be(sql, "the clone derives the identical statement");
        CountOf(sql, "group by").Should().Be(1, "grouping survives the clone once");
        CountOf(sql, "having").Should().Be(1, "HAVING survives the clone once");
        Regex.Matches(sql, @"\bdistinct\b", RegexOptions.IgnoreCase).Count.Should().Be(0);

        ctx.ToList(preparedClone).Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        }, "the clone rebinds the changed captured value (min = 0)");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "the clone reuses the prepared shape without re-inference");

        // DISTINCT is part of the effective state too: clone the constant projection.
        var constant = ctx.From<Grp>().Where(x => x.Id < 0)
            .SelectGroup(x => new GrpRow { Category = null, Total = 1 });
        var preparedConstant = Prepare(ctx, constant);
        var constantClone = (QueryCommand<GrpRow>)constant.CloneForCache();
        var preparedConstantClone = Prepare(ctx, constantClone);

        Normalize(preparedConstantClone.SqlStmt!).Should().Be(Normalize(preparedConstant.SqlStmt!));
        Regex.Matches(Normalize(preparedConstantClone.SqlStmt!), @"\bdistinct\b", RegexOptions.IgnoreCase).Count
            .Should().Be(1, "the constant projection keeps exactly one DISTINCT after cloning");
        ctx.ToList(preparedConstantClone).Should().BeEmpty("the empty source still returns zero rows");
    }

    // 2. shared AnyCommand / sticky Cache flag untouched
    [Fact]
    public void Operator_DoesNotTouchCacheFlag()
    {
        using var ctx = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        var e = ctx.From<E>();
        var cmd = e.Select(x => x.Id);
        var before = cmd.Cache;
        var _ = SelectGroupExtensions.SelectGroup(e, (Expression<Func<E, long>>)(x => x.Id));
        cmd.Cache.Should().Be(before);
    }

    // 3. Same command: repeating preparation of the already-prepared command does not analyze it again
    //    and yields the identical SQL from the same retained plan. An explicit ResetPreparation discards
    //    that prepared state, so the next preparation of the same command analyzes it exactly once more.
    [Fact]
    public void RawCacheHit_IdenticalSql()
    {
        using var ctx = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());
        SelectGroupDiagnostics.Reset();
        var e = ctx.From<E>();
        var cmd = SelectGroupExtensions.SelectGroup(e, (Expression<Func<E, long>>)(x => x.Id));

        var firstPlan = Prepare(ctx, cmd);
        var sql1 = Normalize(firstPlan.SqlStmt ?? string.Empty);
        cmd.IsPrepared.Should().BeTrue("the fresh command prepares once");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "one analysis for the one preparation of this command");

        var repeatedPlan = Prepare(ctx, cmd);
        repeatedPlan.Should().BeSameAs(firstPlan, "the same prepared command keeps serving its retained plan");
        Normalize(repeatedPlan.SqlStmt ?? string.Empty).Should().Be(sql1);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1,
            "repeating the same command must not analyze it a second time");

        cmd.ResetPreparation();
        cmd.IsPrepared.Should().BeFalse("ResetPreparation discards the prepared state");
        var sql2 = Normalize(Prepare(ctx, cmd).SqlStmt ?? string.Empty);
        sql1.Should().Be(sql2);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "after ResetPreparation the same command is analyzed exactly once more");
    }

    private sealed class GrpRow
    {
        public string? Category { get; set; }
        public int Total { get; set; }
    }

    private sealed class Grp
    {
        public long Id { get; set; }
        public string? Category { get; set; }
        public int Amount { get; set; }
    }

    private const string GrpSeed =
        "CREATE TABLE Grp (Id INTEGER PRIMARY KEY, Category TEXT NULL, Amount INTEGER NOT NULL);" +
        "INSERT INTO Grp (Id, Category, Amount) VALUES (1,'a',10),(2,'a',20),(3,'b',5),(4,NULL,7);";

    private static (SqliteConnection Connection, SqliteDataContext Context) CreateGrpContext()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var seed = connection.CreateCommand();
        seed.CommandText = GrpSeed;
        seed.ExecuteNonQuery();
        var ctx = new SqliteDataContext(connection, new DataContextBuilder());
        ctx.PurgeQueryCache();
        return (connection, ctx);
    }

    // 4. Every fresh command prepares (and infers) exactly once; its prepared IR is then matched to the
    //    retained cached plan. There is no raw-recipe bypass that would skip preparation on the second
    //    command, so inference runs once per fresh command while both commands share one plan and SQL.
    [Fact]
    public void SelectGroup_WarmRawHit_RunsInferenceOnce()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var coldCmd = ctx.From<Grp>()
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        coldCmd.PrepareCommand(CancellationToken.None);
        coldCmd.IsPrepared.Should().BeTrue("the fresh cold command prepares once");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "the cold preparation runs the inference once");
        var coldPrepared = ctx.GetPreparedQueryCommand(coldCmd, false, true, CancellationToken.None);
        var coldPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(coldPrepared);
        var cold = ctx.ToList(coldPrepared);
        cold.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        });

        var warmCmd = ctx.From<Grp>()
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        warmCmd.PrepareCommand(CancellationToken.None);
        warmCmd.IsPrepared.Should().BeTrue(
            "the second fresh command also prepares once; no raw bypass leaves it unprepared");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(
            2, "exactly one inference run per fresh command (cold 1 + warm 1)");
        var warmPrepared = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        var warmPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(warmPrepared);
        warmPlan.Should().BeSameAs(coldPlan, "equivalent prepared IR matches the same retained plan");
        Normalize(warmPlan.SqlStmt!).Should().Be(Normalize(coldPlan.SqlStmt!),
            "the shared plan renders identical SQL for both commands");
        var warm = ctx.ToList(warmPrepared);
        warm.Should().BeEquivalentTo(cold);

        _ = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "repeating the same prepared command must not analyze it again");
    }

    [Fact]
    public void SelectGroupHaving_WarmRawHit_RunsInferenceOnce()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var coldCmd = ctx.From<Grp>()
            .SelectGroupHaving(
                x => new { x.Category, Total = SqlFunctions.Sql.count() },
                r => r.Category != null);
        coldCmd.PrepareCommand(CancellationToken.None);
        coldCmd.IsPrepared.Should().BeTrue("the fresh cold command prepares once");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "the cold preparation runs the inference once");
        var coldPrepared = ctx.GetPreparedQueryCommand(coldCmd, false, true, CancellationToken.None);
        var coldPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(coldPrepared);
        var cold = ctx.ToList(coldPrepared);
        cold.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
        });

        var warmCmd = ctx.From<Grp>()
            .SelectGroupHaving(
                x => new { x.Category, Total = SqlFunctions.Sql.count() },
                r => r.Category != null);
        warmCmd.PrepareCommand(CancellationToken.None);
        warmCmd.IsPrepared.Should().BeTrue(
            "the second fresh command also prepares once; no raw bypass leaves it unprepared");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(
            2, "exactly one inference run per fresh command (cold 1 + warm 1)");
        var warmPrepared = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        var warmPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(warmPrepared);
        warmPlan.Should().BeSameAs(coldPlan, "equivalent prepared IR matches the same retained plan");
        Normalize(warmPlan.SqlStmt!).Should().Be(Normalize(coldPlan.SqlStmt!),
            "the shared plan renders identical SQL for both commands");
        var warm = ctx.ToList(warmPrepared);
        warm.Should().BeEquivalentTo(cold);

        _ = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "repeating the same prepared command must not analyze it again");
    }

    // 6. Prepared-IR shape matrix: the same shape and closure prepare once per fresh command and then
    //    match the same retained plan; every distinct shape (different literal, condition expression,
    //    closure member, operator) builds different IR and must not share a plan.
    [Fact]
    public void RawShape_SameShapeAndClosure_ReusesTheSamePreparedCommand()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var min = 6;
        QueryCommand<GrpRow> Build() => ctx.From<Grp>()
            .Where(x => x.Amount > min)
            .SelectGroup(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) });

        var firstCmd = Build();
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var first = ctx.GetPreparedQueryCommand(firstCmd, false, true, CancellationToken.None);
        var firstRows = ctx.ToList(first);

        var secondCmd = Build();
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var second = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        var secondRows = ctx.ToList(second);

        var firstPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(first);
        var secondPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(second);
        secondPlan.Should().BeSameAs(firstPlan,
            "equivalent prepared IR matches one retained plan after each command prepares");
        Normalize(secondPlan.SqlStmt!).Should().Be(Normalize(firstPlan.SqlStmt!),
            "the shared plan renders identical SQL for both commands");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command, even for the same shape and closure");
        secondRows.Should().BeEquivalentTo(firstRows);
        firstRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        }, "min = 6 keeps only the 10/20/7 rows on both executions");

        _ = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "repeating the same prepared command must not analyze it again");
    }

    [Fact]
    public void RawShape_DifferentLiteral_IsADifferentKey()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var firstCmd = ctx.From<Grp>().Where(x => x.Amount > 6)
            .SelectGroup(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) });
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var firstPrepared = ctx.GetPreparedQueryCommand(firstCmd, false, true, CancellationToken.None);
        var firstPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(firstPrepared);
        var firstRows = ctx.ToList(firstPrepared);

        var secondCmd = ctx.From<Grp>().Where(x => x.Amount > 7)
            .SelectGroup(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) });
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var secondPrepared = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        var secondPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(secondPrepared);
        var secondRows = ctx.ToList(secondPrepared);

        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command; a different literal is a different prepared IR");
        secondPlan.Should().NotBeSameAs(firstPlan,
            "a different literal must not share the first command's retained plan");
        firstRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        }, "amount > 6 keeps the 10/20/7 rows");
        secondRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
        }, "amount > 7 drops the 7 row");
    }

    [Fact]
    public void RawShape_DifferentConditionExpression_IsADifferentKey()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var firstCmd = ctx.From<Grp>()
            .SelectGroupHaving(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) }, r => r.Category == "a");
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var firstPrepared = ctx.GetPreparedQueryCommand(firstCmd, false, true, CancellationToken.None);
        var firstPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(firstPrepared);
        var firstRows = ctx.ToList(firstPrepared);

        var secondCmd = ctx.From<Grp>()
            .SelectGroupHaving(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) }, r => r.Category == "b");
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var secondPrepared = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        var secondPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(secondPrepared);
        var secondRows = ctx.ToList(secondPrepared);

        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command; a different condition literal is a different prepared IR");
        secondPlan.Should().NotBeSameAs(firstPlan,
            "a different HAVING condition must not share the first command's retained plan");
        firstRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
        });
        secondRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"b", Total = 1 },
        });
    }

    [Fact]
    public void RawShape_DifferentOperator_IsADifferentKey()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var firstCmd = ctx.From<Grp>()
            .SelectGroup(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) });
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var firstPrepared = ctx.GetPreparedQueryCommand(firstCmd, false, true, CancellationToken.None);
        var firstPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(firstPrepared);
        var firstRows = ctx.ToList(firstPrepared);

        var secondCmd = ctx.From<Grp>()
            .SelectGroupHaving(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) }, r => r.Category != null);
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var secondPrepared = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        var secondPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(secondPrepared);
        var secondRows = ctx.ToList(secondPrepared);

        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command; SelectGroup and SelectGroupHaving carry different component state");
        secondPlan.Should().NotBeSameAs(firstPlan,
            "the HAVING operator must not share the plain SelectGroup command's retained plan");
        Normalize(secondPlan.SqlStmt!).Should().NotBe(Normalize(firstPlan.SqlStmt!),
            "the HAVING operator renders its own statement");
        firstRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        });
        secondRows.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
        });
    }

    // 7. ResetPreparation re-derives the effective state: the HAVING predicate is not duplicated and
    //    DISTINCT is not doubled.
    [Fact]
    public void ResetPreparation_RecomputesPredicatesWithoutDuplication()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;

        var cmd = ctx.From<Grp>()
            .SelectGroupHaving(
                x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) },
                r => r.Category != "z");

        var first = Normalize(((DbPreparedQueryCommand<GrpRow>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)).SqlStmt!);
        cmd.ResetPreparation();
        var second = Normalize(((DbPreparedQueryCommand<GrpRow>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)).SqlStmt!);

        second.Should().Be(first, "ResetPreparation must rebuild the same statement");
        CountOf(second, "having").Should().Be(1, "the HAVING clause is rendered once");
        CountOf(second, "'z'").Should().Be(1, "the HAVING predicate is not duplicated across prepare cycles");
    }

    [Fact]
    public void ResetPreparation_ConstantProjection_KeepsOneDistinct()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;

        var cmd = ctx.From<Grp>().Where(x => x.Id < 0).SelectGroup(x => new GrpRow { Category = null, Total = 1 });

        var first = Normalize(((DbPreparedQueryCommand<GrpRow>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)).SqlStmt!);
        cmd.ResetPreparation();
        var second = Normalize(((DbPreparedQueryCommand<GrpRow>)ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)).SqlStmt!);

        second.Should().Be(first);
        Regex.Matches(second, @"\bdistinct\b", RegexOptions.IgnoreCase).Count.Should().Be(1, "DISTINCT is not doubled");
        CountOf(second, "where").Should().Be(1, "the pre-group predicate is rendered once");
    }

    private static int CountOf(string sql, string fragment)
        => Regex.Matches(sql, Regex.Escape(fragment)).Count;

    // 8. Positional parameters (SqlFunctions.Parameter) are part of the prepared IR and bind per
    //    execution: each fresh command prepares (and infers) exactly once, matches the same retained
    //    plan, and the second execution reads the new positional value.
    [Fact]
    public void SelectGroup_PositionalWarmHit_RebindsRows_OneInference()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        QueryCommand<GrpRow> Build() => ctx.From<Grp>()
            .Where(x => x.Amount > SqlFunctions.Parameter<int>(0))
            .SelectGroup(x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) });

        var firstCmd = Build();
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var first = Prepare(ctx, firstCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "cold preparation infers once");
        ctx.ToList(first, new object[] { 6 }).Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        }, "positional value 6 keeps only the rows with amount > 6");

        var secondCmd = Build();
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var second = Prepare(ctx, secondCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command (cold 1 + warm 1)");
        second.Should().BeSameAs(first,
            "equivalent prepared IR matches the same retained plan after the second command prepares");
        Normalize(second.SqlStmt!).Should().Be(Normalize(first.SqlStmt!),
            "the shared plan renders identical SQL for both commands");

        _ = Prepare(ctx, secondCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "repeating the same prepared command must not analyze it again");

        ctx.ToList(second, new object[] { 0 }).Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        }, "the second execution binds the new positional value; the stale 6-row set is not observed");
    }

    [Fact]
    public void SelectGroupHaving_PositionalWarmHit_RebindsRows_OneInference()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        QueryCommand<GrpRow> Build() => ctx.From<Grp>()
            .SelectGroupHaving(
                x => new GrpRow { Category = x.Category, Total = SqlFunctions.Sql.count(x.Id) },
                r => r.Total > SqlFunctions.Parameter<int>(0));

        var firstCmd = Build();
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var first = Prepare(ctx, firstCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "cold preparation infers once");
        ctx.ToList(first, new object[] { 2 }).Should().BeEmpty("count > 2 filters every group");

        var secondCmd = Build();
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var second = Prepare(ctx, secondCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "exactly one inference run per fresh command (cold 1 + warm 1)");
        second.Should().BeSameAs(first,
            "equivalent prepared IR matches the same retained plan after the second command prepares");
        Normalize(second.SqlStmt!).Should().Be(Normalize(first.SqlStmt!),
            "the shared plan renders identical SQL for both commands");

        _ = Prepare(ctx, secondCmd);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(2,
            "repeating the same prepared command must not analyze it again");

        ctx.ToList(second, new object[] { 0 }).Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        }, "the HAVING threshold rebinds positionally; the empty stale result is not observed");
    }

    // 5. A changed captured value in the same closure: the second fresh command still prepares (and
    //    infers) exactly once, its prepared IR (built from the closure slot, not its value) matches the
    //    same retained plan, and the refreshed parameter reads the closure's current value.
    [Fact]
    public void SelectGroup_ChangedCapturedValue_SameClosure_IsARawHit()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var min = 6;
        var coldCmd = ctx.From<Grp>()
            .Where(x => x.Amount > min)
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        coldCmd.PrepareCommand(CancellationToken.None);
        coldCmd.IsPrepared.Should().BeTrue("the fresh cold command prepares once");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "the cold preparation runs the inference once");
        var coldPrepared = ctx.GetPreparedQueryCommand(coldCmd, false, true, CancellationToken.None);
        var coldPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(coldPrepared);
        var cold = ctx.ToList(coldPrepared);
        cold.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        });

        min = 0;
        var warmCmd = ctx.From<Grp>()
            .Where(x => x.Amount > min)
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        warmCmd.PrepareCommand(CancellationToken.None);
        warmCmd.IsPrepared.Should().BeTrue(
            "the second fresh command prepares once; the same closure does not skip preparation");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(
            2, "exactly one inference run per fresh command, even for the same closure instance");
        var warmPrepared = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        var warmPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(warmPrepared);
        warmPlan.Should().BeSameAs(coldPlan,
            "the same closure slot builds equivalent prepared IR, so the retained plan is shared");
        Normalize(warmPlan.SqlStmt!).Should().Be(Normalize(coldPlan.SqlStmt!),
            "the shared plan renders identical SQL for both commands");
        var warm = ctx.ToList(warmPrepared);
        warm.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        }, "the captured parameter must rebind to the new value on the shared plan");
    }

    [Fact]
    public void SelectGroupHaving_ChangedCapturedValue_SameClosure_IsARawHit()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var category = "a";
        var coldCmd = ctx.From<Grp>()
            .SelectGroupHaving(
                x => new { x.Category, Total = SqlFunctions.Sql.count() },
                r => r.Category == category);
        coldCmd.PrepareCommand(CancellationToken.None);
        coldCmd.IsPrepared.Should().BeTrue("the fresh cold command prepares once");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1, "the cold preparation runs the inference once");
        var coldPrepared = ctx.GetPreparedQueryCommand(coldCmd, false, true, CancellationToken.None);
        var coldPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(coldPrepared);
        var cold = ctx.ToList(coldPrepared);
        cold.Should().BeEquivalentTo(new[] { new { Category = (string?)"a", Total = 2 } });

        category = "b";
        var warmCmd = ctx.From<Grp>()
            .SelectGroupHaving(
                x => new { x.Category, Total = SqlFunctions.Sql.count() },
                r => r.Category == category);
        warmCmd.PrepareCommand(CancellationToken.None);
        warmCmd.IsPrepared.Should().BeTrue(
            "the second fresh command prepares once; the same closure does not skip preparation");
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(
            2, "exactly one inference run per fresh command, even for the same closure instance");
        var warmPrepared = ctx.GetPreparedQueryCommand(warmCmd, false, true, CancellationToken.None);
        var warmPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(warmPrepared);
        warmPlan.Should().BeSameAs(coldPlan,
            "the same closure slot builds equivalent prepared IR, so the retained plan is shared");
        Normalize(warmPlan.SqlStmt!).Should().Be(Normalize(coldPlan.SqlStmt!),
            "the shared plan renders identical SQL for both commands");
        var warm = ctx.ToList(warmPrepared);
        warm.Should().BeEquivalentTo(
            new[] { new { Category = (string?)"b", Total = 1 } },
            "the captured HAVING parameter must rebind to the new value on the shared plan");
    }

    // 6. No false sharing: the same closure instance but a different captured member builds different
    //    prepared IR, so the second command prepares (and infers) once and does not share the plan.
    [Fact]
    public void SelectGroup_DifferentCapturedMember_IsNotARawHit()
    {
        var (connection, ctx) = CreateGrpContext();
        using var connectionScope = connection;
        using var ctxScope = ctx;
        SelectGroupDiagnostics.Reset();

        var low = 6;
        var high = 0;
        var firstCmd = ctx.From<Grp>()
            .Where(x => x.Amount > low)
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        firstCmd.PrepareCommand(CancellationToken.None);
        firstCmd.IsPrepared.Should().BeTrue("the first fresh command prepares once");
        var firstPrepared = ctx.GetPreparedQueryCommand(firstCmd, false, true, CancellationToken.None);
        var firstPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(firstPrepared);
        var first = ctx.ToList(firstPrepared);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(1);

        var secondCmd = ctx.From<Grp>()
            .Where(x => x.Amount > high)
            .SelectGroup(x => new { x.Category, Total = SqlFunctions.Sql.count() });
        secondCmd.PrepareCommand(CancellationToken.None);
        secondCmd.IsPrepared.Should().BeTrue("the second fresh command prepares once");
        var secondPrepared = ctx.GetPreparedQueryCommand(secondCmd, false, true, CancellationToken.None);
        var secondPlan = NextORM.Tests.PreparedPlanObservation.GetPlan(secondPrepared);
        var second = ctx.ToList(secondPrepared);
        SelectGroupDiagnostics.AnalyzeCalls.Should().Be(
            2, "a different captured member is a different prepared IR and must not share the first plan");
        secondPlan.Should().NotBeSameAs(firstPlan,
            "a different captured member must not share the first command's retained plan");
        second.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)"b", Total = 1 },
            new { Category = (string?)null, Total = 1 },
        });
        first.Should().BeEquivalentTo(new[]
        {
            new { Category = (string?)"a", Total = 2 },
            new { Category = (string?)null, Total = 1 },
        });
    }
}
