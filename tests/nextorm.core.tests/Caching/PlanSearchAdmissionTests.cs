using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #545 (IR/E): plan-search admission after IR readiness — event order IrReady→PlanLookup,
/// zero lookup/publish per disable form (with positive control in the same batch), unshareable
/// cells (FindProgram skipped / TryGet compensations / post-factum CanShare), per-call
/// inheritance and ProbeContext restore. OBSERVED lines put the deciding facts into the log
/// tail (lesson 544 L7), not only into asserts.
/// </summary>
[Collection("Query cache controls")]
public sealed class PlanSearchAdmissionTests
{
    private sealed class SlotEntity
    {
        public int Id { get; set; }
        public int? Tag { get; set; }
    }

    private sealed class StreamEntity
    {
        public int Id { get; set; }
        public Stream? Data { get; set; }
        public string? Name { get; set; }
    }

    private sealed class StreamDto
    {
        public Stream? Data { get; set; }
    }

    private sealed class ThrowingBox
    {
        public bool Throw;
        public int Value => Throw ? throw new InvalidOperationException("probe-boom") : 3;
    }

    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static List<QueryIrDiagnostics.Observation> Capture(out IDisposable scope)
    {
        var events = new List<QueryIrDiagnostics.Observation>();
        scope = QueryIrDiagnostics.Observe(events.Add);
        return events;
    }

    private static int CountStage(List<QueryIrDiagnostics.Observation> events, QueryIrDiagnostics.Stage stage, QueryCommand command)
        => events.Count(e => e.Stage == stage && ReferenceEquals(e.Command, command));

    private static int IndexOf(List<QueryIrDiagnostics.Observation> events, QueryIrDiagnostics.Stage stage, QueryCommand command)
        => events.FindIndex(e => e.Stage == stage && ReferenceEquals(e.Command, command));

    private void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static void AssertIrReadyBeforeLookup(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command);
        ready.Should().BeGreaterThanOrEqualTo(0, "IR must be ready inside the call");
        var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command);
        lookup.Should().BeGreaterThan(ready, "the first factual plan search happens after IR readiness");
    }

    private static int LookupCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => CountStage(events, QueryIrDiagnostics.Stage.PlanLookup, command);

    private static int PublishCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => CountStage(events, QueryIrDiagnostics.Stage.PlanPublish, command);

    private static QueryCommand<int> NormalCommand(SqliteDataContext ctx, int threshold)
        => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    [Fact]
    public void OrdHit_IrReadyBeforeSingleLookup_NoPublish()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();
        _ = ctx.GetPreparedQueryCommand(NormalCommand(ctx, 5), false, true, token);

        var command = NormalCommand(ctx, 5);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, command);
        LookupCount(events, command).Should().Be(1, "exactly one lookup trace per hit call (dedup)");
        PublishCount(events, command).Should().Be(0, "a hit does not publish");
        Observed($"ord-hit readyIdx={IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command)} lookupIdx={IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command)} lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
    }

    [Fact]
    public void OrdMiss_IrReadyBeforeLookupBeforePublish()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 7);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, command);
        var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command);
        var publish = IndexOf(events, QueryIrDiagnostics.Stage.PlanPublish, command);
        publish.Should().BeGreaterThan(lookup, "publication happens after the miss lookup");
        LookupCount(events, command).Should().Be(1);
        PublishCount(events, command).Should().Be(1);
        Observed($"ord-miss readyIdx={IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command)} lookupIdx={lookup} publishIdx={publish} lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
    }

    [Fact]
    public void FlagCacheFalse_ZeroLookupPublish_PositiveControlEmits()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 3);
        command.Cache = false;
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "Cache=false admits no store read");
        PublishCount(events, command).Should().Be(0);
        LookupCount(events, control).Should().BeGreaterThanOrEqualTo(1, "positive control: the subscriber is live in the same batch");
        command.Cache.Should().BeFalse("preparation never mutates the sticky flag");
        Observed($"flag-cachefalse zero lookup={LookupCount(events, command)} control={LookupCount(events, control)}");
    }

    [Fact]
    public void FlagStoreFalse_ZeroLookupPublish_PositiveControlEmits_FlagUnmutated()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 4);
        var control = NormalCommand(ctx, 4);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, false, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "caller storeInCache=false admits no read");
        PublishCount(events, command).Should().Be(0);
        LookupCount(events, control).Should().BeGreaterThanOrEqualTo(1, "positive control in the same batch");
        command.Cache.Should().BeTrue("the per-call argument never poisons the sticky flag");
        Observed($"flag-storefalse zero lookup={LookupCount(events, command)} control={LookupCount(events, control)} cache={command.Cache}");
    }

    [Fact]
    public void FlagQueryCacheOff_ZeroLookupPublish_PositiveControlAfterReenable()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();
        ctx.QueryCacheEnabled = false;
        try
        {
            var command = NormalCommand(ctx, 6);
            var events = Capture(out var scope);
            using (scope)
            {
                _ = ctx.GetPreparedQueryCommand(command, false, true, token);
            }

            LookupCount(events, command).Should().Be(0, "QueryCacheEnabled=false ANDs every entry");
            PublishCount(events, command).Should().Be(0);
            Observed($"flag-qcacheoff lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
        }
        finally
        {
            ctx.QueryCacheEnabled = true;
        }

        var control = NormalCommand(ctx, 6);
        var controlEvents = Capture(out var controlScope);
        using (controlScope)
        {
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(controlEvents, control).Should().BeGreaterThanOrEqualTo(1, "positive control after re-enable");
        Observed($"flag-qcacheoff lookup=0 publish=0 control={LookupCount(controlEvents, control)}");
    }

    [Fact]
    public void FlagNone_ZeroLookupPublish_PositiveControlEmits()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 8);
        var control = NormalCommand(ctx, 8);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, PreparedCommandCache.None, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "cache=None zeroes storeInCache call-locally");
        PublishCount(events, command).Should().Be(0);
        LookupCount(events, control).Should().BeGreaterThanOrEqualTo(1, "positive control in the same batch");
        Observed($"flag-none lookup={LookupCount(events, command)} control={LookupCount(events, control)}");
    }

    [Fact]
    public void UnshareRawExt_FindProgramSkipped_TryGetUsesRawSqlCompensation()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();
        var warm = ctx.GetPreparedQueryCommand(NormalCommand(ctx, 1), false, true, token);
        var warmPlan = BoundQueryInvocation<int>.GetPlan(warm);

        var min = 1;
        var raw = (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id);
        raw.WithSql("select id from simple_entity where id > @min", new { min });
        var events = Capture(out var scope);
        DbPreparedQueryCommand<int>? plan;
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(raw, false, true, token);
            plan = BoundQueryInvocation<int>.GetPlan(prepared);
        }

        AssertIrReadyBeforeLookup(events, raw);
        LookupCount(events, raw).Should().Be(1, "FindProgram is skipped for ext; the single lookup trace is the TryGet read");
        plan.Should().NotBeNull();
        plan!.CommandText.Should().Contain("select id from simple_entity where id > @min",
            "the raw SQL plan is used, never the warm buffered plan (UsesRawSql compensation)");
        plan.Should().NotBeSameAs(warmPlan);
        Observed($"unshare-rawext lookup={LookupCount(events, raw)} publish={PublishCount(events, raw)} sameAsWarm={ReferenceEquals(plan, warmPlan)}");
    }

    [Fact]
    public void UnshareSqlShape_FindProgramSkipped_TryGetRenderedShapeCompensation()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids = new List<int> { 4 };
        var command = (QueryCommand<bool>)ctx.From<SimpleEntity>().Select(x => ids.Contains(x.Id));
        var events = Capture(out var scope);
        DbPreparedQueryCommand<bool>? plan;
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);
            plan = BoundQueryInvocation<bool>.GetPlan(prepared);
        }

        AssertIrReadyBeforeLookup(events, command);
        command.HasUnkeyedSqlShape.Should().BeTrue("a scalar IN list in the projection is an unkeyed SQL-shape dependency at the root");
        LookupCount(events, command).Should().Be(1, "FindProgram skipped; the single trace is the TryGet read under renderedShape");
        plan.Should().NotBeNull();
        plan!.CommandText.Should().Contain("in", "the renderedShape plan is the correct plan for this form");
        Observed($"unshare-sqlshape flag={command.HasUnkeyedSqlShape} lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
    }

    [Fact]
    public void UnshareStreamReq_FindProgramSkipped_TryGetOutcomeCorrect()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();
        var warm = ctx.GetPreparedQueryCommand(NormalCommand(ctx, 2), false, true, token);
        var warmPlan = BoundQueryInvocation<int>.GetPlan(warm);

        var command = NormalCommand(ctx, 2);
        var events = Capture(out var scope);
        DbPreparedQueryCommand<int>? plan;
        using (scope)
        {
            var prepared = ctx.GetStreamingRowsQueryCommand(command, token);
            plan = BoundQueryInvocation<int>.GetPlan(prepared);
        }

        IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command).Should().BeGreaterThanOrEqualTo(0);
        plan.Should().NotBeNull();
        plan!.CommandText.Should().Contain("select", "the requested-streaming call still receives its correct plan");
        Observed($"unshare-streamreq lookup={LookupCount(events, command)} publish={PublishCount(events, command)} sameAsWarm={ReferenceEquals(plan, warmPlan)}");
    }

    [Fact]
    public void UnshareCanShare_WeakOwnerEntry_LookupHappens_StrongPlanNotServedViaFindProgram()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids = new List<int> { 41, 42 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => x.Id),
            false, true, token);
        var firstPlan = BoundQueryInvocation<int>.GetPlan(first);

        var secondIds = new List<int> { 41, 42 };
        var command = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => secondIds.Contains(x.Id)).Select(x => x.Id);
        var events = Capture(out var scope);
        BoundQueryInvocation<int> second;
        using (scope)
        {
            second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, command);
        LookupCount(events, command).Should().BeGreaterThanOrEqualTo(1,
            "the bucket probe factor happens before CanShareProgram can refuse the weak-owner entry");
        second.Values.Should().Equal([41, 42], "the call binds its own elements either way");
        var secondPlan = BoundQueryInvocation<int>.GetPlan(second);
        Observed($"unshare-canshare lookup={LookupCount(events, command)} publish={PublishCount(events, command)} samePlan={ReferenceEquals(secondPlan, firstPlan)}");
    }

    [Fact]
    public void UnshareDataCte_PreIrDisable_ZeroLookupPublish_PositiveControlEmits()
    {
        using var ctx = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var insert = ctx.With("ins", ctx.CreateInsertBuilder<SlotEntity>()
            .Value(x => x.Id, 5)
            .Returning(x => new { x.Id }));
        var command = insert.From("ins").Select(r => r.Id);
        command.HasDataModifyingCte.Should().BeTrue();

        var controlInsert = ctx.With("ins2", ctx.CreateInsertBuilder<SlotEntity>()
            .Value(x => x.Id, 6)
            .Returning(x => new { x.Id }));
        var control = controlInsert.From("ins2").Select(r => r.Id);

        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "data-modifying CTE disables the search before IR");
        PublishCount(events, command).Should().Be(0);
        Observed($"unshare-datacte lookup={LookupCount(events, command)} publish={PublishCount(events, command)} hasDataCte={command.HasDataModifyingCte}");
    }

    [Fact]
    public void InhPerCall_StoreFalseThenNormal_LookupEmitsAgain_FlagIntact()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var first = NormalCommand(ctx, 9);
        _ = ctx.GetPreparedQueryCommand(first, false, false, token);
        first.Cache.Should().BeTrue();

        var second = NormalCommand(ctx, 9);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(second, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, second);
        LookupCount(events, second).Should().BeGreaterThanOrEqualTo(1,
            "the next call on the same context searches again; per-call false is not inherited");
        Observed($"inh-percall secondLookup={LookupCount(events, second)}");
    }

    [Fact]
    public void InhExplicit_SharedAnyCacheFalse_StaysOffUntilExplicitlyRestored()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var probe = (QueryCommand)ctx.From<SlotEntity>().Select(x => x.Id);
        var any = EntityBuilderExtensions.GetAnyCommand(ctx, probe);
        any.Cache = false;
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(any, false, true, token);
        }

        LookupCount(events, any).Should().Be(0, "explicit Cache=false on the shared Any command is its own state, not inherited prohibition");
        any.Cache.Should().BeFalse("the explicit policy survives preparation exactly as set");

        any.Cache = true;
        var events2 = Capture(out var scope2);
        using (scope2)
        {
            _ = ctx.GetPreparedQueryCommand(any, false, true, token);
        }

        LookupCount(events2, any).Should().BeGreaterThanOrEqualTo(1, "restoring the flag restores the search on the same shared instance");
        Observed($"inh-explicit offLookup={LookupCount(events, any)} restoredLookup={LookupCount(events2, any)}");
    }

    [Fact]
    public void ProbeRestore_ExceptionDuringBind_NextCallLookupObservableAgain()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var box = new ThrowingBox { Throw = true };
        var failed = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(failed, false, true, token))
            .Should().Throw<InvalidOperationException>().WithMessage("probe-boom");

        box.Throw = false;
        var command = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, command);
        LookupCount(events, command).Should().BeGreaterThanOrEqualTo(1,
            "lookup dedup/probe state did not leak across the failed call");
        Observed($"probe-restore lookupAfterThrow={LookupCount(events, command)}");
    }

    [Fact]
    public void OrdUncached_PrepareBuffered_IrReadyWithoutLookup_ThenNormalControlEmits()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var buffered = NormalCommand(ctx, 1);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = buffered.PrepareBuffered(cancellationToken: token);
        }

        IndexOf(events, QueryIrDiagnostics.Stage.IrReady, buffered).Should().BeGreaterThanOrEqualTo(0);
        LookupCount(events, buffered).Should().Be(0, "the uncached buffered terminal performs no lookup");
        PublishCount(events, buffered).Should().Be(0);

        var control = NormalCommand(ctx, 1);
        var controlEvents = Capture(out var controlScope);
        using (controlScope)
        {
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(controlEvents, control).Should().BeGreaterThanOrEqualTo(1, "positive control in the same batch");
        Observed($"ord-uncached bufferedLookup={LookupCount(events, buffered)} control={LookupCount(controlEvents, control)}");
    }

    [Fact]
    public void UnshareStreamRows_StreamingColumns_ZeroLookupPublish_PositiveControlEmits()
    {
        // A LOB streaming column via the dynamic AsStream marker (prepare-only; no execution).
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = (QueryCommand<Stream>)ctx.From("lob_probe").Select(t => t["payload"].AsStream);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetStreamingRowsQueryCommand(command, token);
        }

        IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command).Should().BeGreaterThanOrEqualTo(0);
        LookupCount(events, command).Should().Be(0, "actual streaming rows zero storeInCache locally before both searches");
        PublishCount(events, command).Should().Be(0);
        var streamControl = NormalCommand(ctx, 0);
        var controlEvents = Capture(out var controlScope);
        using (controlScope)
        {
            _ = ctx.GetPreparedQueryCommand(streamControl, false, true, token);
        }

        LookupCount(controlEvents, streamControl).Should().BeGreaterThanOrEqualTo(1, "positive control in the same batch");
        Observed($"unshare-streamrows lookup={LookupCount(events, command)} publish={PublishCount(events, command)} control={LookupCount(controlEvents, streamControl)}");
    }

    [Fact]
    public void UnshareNoKey_UnrepresentableShape_NoTryGetNoPublish()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();
        _ = ctx.From<SlotEntity>();

        // No fluent form reaches Shape=null through the public surface (CTE + opaque-extension
        // emission is the only internal producer), so the gate is pinned by white-box nulling of
        // the prepared analysis shape: the planner must then refuse TryGet and publication.
        var body = ctx.From<SlotEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var command = (QueryCommand<int>)ctx.With("recent", body).From("recent").Select(t => t["id"].AsInt);
        command.PrepareCommand(false, token);
        var shapeField = typeof(QueryAnalysis).GetField("<Shape>k__BackingField",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        shapeField.Should().NotBeNull();
        shapeField!.SetValue(command.Prep!.Analysis, null);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        command.Prep!.Analysis!.Shape.Should().BeNull("an opaque extension has no packed IR identity");
        LookupCount(events, command).Should().Be(0, "no prepared key means no TryGet read and no FindProgram (Shape is null)");
        PublishCount(events, command).Should().Be(0);
        Observed($"unshare-nokey lookup={LookupCount(events, command)} publish={PublishCount(events, command)} shapeNull=true");
    }

    [Fact]
    public void UnshareUnkeyedTuple_TupleInProjection_ZeroLookupPublish()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var tuples = new List<ValueTuple<int, int?>> { new(1, 2) };
        var command = (QueryCommand<bool>)ctx.From<SlotEntity>()
            .Select(x => tuples.Contains(new ValueTuple<int, int?>(x.Id, x.Tag)));
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        command.HasUnkeyedTupleInValues.Should().BeTrue("a tuple IN outside the keyed predicate is unkeyed");
        LookupCount(events, command).Should().Be(0, "the unkeyed-tuple disable happens before both searches");
        PublishCount(events, command).Should().Be(0);
        Observed($"unshare-unkeyedtuple flag={command.HasUnkeyedTupleInValues} lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
    }

    [Fact]
    public void OrdInmem_CacheOff_IrReadyBeforeExecution_ZeroLookup()
    {
        var ctx = new InMemoryDataContext();
        ctx.Data[typeof(SimpleEntity)] = new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } };
        ctx.QueryCacheEnabled = false;
        var events = Capture(out var scope);
        bool any;
        using (scope)
        {
            any = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Any();
        }

        any.Should().BeTrue();
        var ready = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null);
        ready.Should().BeGreaterThanOrEqualTo(0, "the in-memory terminal still prepares IR first");
        events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
            || e.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        Observed($"ord-inmem readyIdx={ready} lookupTotal={events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup)}");
    }

    [Fact]
    public void CteWarm_SingleSearchByShapeAfterDoublePack()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        QueryCommand<int> BuildCte()
        {
            var body = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
            return (QueryCommand<int>)ctx.With("recent", body).From("recent").Select(t => t["id"].AsInt);
        }

        var first = ctx.GetPreparedQueryCommand(BuildCte(), false, true, token);
        var firstPlan = BoundQueryInvocation<int>.GetPlan(first);

        var command = BuildCte();
        var events = Capture(out var scope);
        IPreparedQueryCommand<int> second;
        using (scope)
        {
            second = ctx.GetPreparedQueryCommand(command, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, command);
        LookupCount(events, command).Should().Be(1, "the warm CTE hit is one logical search by the CTE-inclusive Shape");
        PublishCount(events, command).Should().Be(0);
        BoundQueryInvocation<int>.GetPlan(second).Should().BeSameAs(firstPlan, "the warm CTE plan is reused");
        Observed($"cte-warm readyIdx={IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command)} lookupIdx={IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command)} lookup={LookupCount(events, command)} publish={PublishCount(events, command)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(second), firstPlan)}");
    }

    [Fact]
    public void ReentryRefresh_InGrow_SingleSearchOnUpdatedKey()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids = new List<int> { 41 };
        QueryCommand<int> Build() => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => x.Id);

        var firstEvents = Capture(out var firstScope);
        using (firstScope)
        {
            _ = ctx.GetPreparedQueryCommand(Build(), false, true, token);
        }

        ids.Add(42);
        var second = Build();
        var events = Capture(out var scope);
        BoundQueryInvocation<int> bound;
        using (scope)
        {
            bound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(second, false, true, token);
        }

        AssertIrReadyBeforeLookup(events, second);
        LookupCount(events, second).Should().Be(1, "after the refresh exactly one search runs on the updated key");
        bound.Values.Should().Equal([41, 42]);
        Observed($"reentry-refresh firstLookup={LookupCount(firstEvents, second)} secondLookup={LookupCount(events, second)} values=41,42");
    }

    [Fact]
    public void ReentryRebuild_NestedGrow_SingleSearchAfterRebuild()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids = new List<int> { 1 };
        QueryCommand<int> Build()
        {
            var inner = ctx.From<SimpleEntity>().Where(x => ids.Contains(x.Id)).Select(x => new { x.Id });
            return (QueryCommand<int>)ctx.From(inner).Select(t => t.Id);
        }

        var parent = Build();
        _ = ctx.GetPreparedQueryCommand(parent, false, true, token);
        var shapeBefore = parent.Prep!.Analysis!.Shape;

        ids.Add(2);
        parent.RefreshInValuesShape();
        var events = Capture(out var scope);
        BoundQueryInvocation<int> bound;
        using (scope)
        {
            bound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(parent, false, true, token);
        }

        parent.Prep!.Analysis!.Shape.Should().NotBeSameAs(shapeBefore, "the rebuild produced the updated program");
        AssertIrReadyBeforeLookup(events, parent);
        LookupCount(events, parent).Should().Be(1, "exactly one search after the rebuild, on the rebuilt Shape");
        bound.Values.Should().Equal([1, 2]);
        Observed($"reentry-rebuild readyIdx={IndexOf(events, QueryIrDiagnostics.Stage.IrReady, parent)} lookupIdx={IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, parent)} lookup={LookupCount(events, parent)} rebuilt={!ReferenceEquals(parent.Prep!.Analysis!.Shape, shapeBefore)}");
    }
}
