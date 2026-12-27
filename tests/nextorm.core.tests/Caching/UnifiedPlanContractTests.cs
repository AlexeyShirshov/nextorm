using System.Data;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #548 (IR/G): unified plan contract — program/binding/materializer equivalence across
/// hit/miss/uncached, hit-path compilation counters by component, immutability of the
/// published plan/holder, and first-owner release. OBSERVED lines carry the counters.
/// </summary>
[Collection("Query cache controls")]
public sealed class UnifiedPlanContractTests
{
    private sealed class CountingHolder
    {
        public int Reads;
        private int _value;
        public int Value
        {
            get { Reads++; return _value; }
            set => _value = value;
        }
    }

    private sealed class Scale10Converter : ValueConverter<int, int>
    {
        public override int ConvertToProvider(int model) => model * 10;
        public override int ConvertFromProvider(int provider) => provider / 10;
    }

    [SqlTable("conv_rows")]
    private sealed class ConvRow
    {
        public int Id { get; set; }
        [ValueConverter(typeof(Scale10Converter))]
        public int Code { get; set; }
    }

    private sealed class DynRow
    {
        public int Id { get; set; }
        [DynamicColumns]
        public Dictionary<string, object?> Extra { get; set; } = new();
    }

    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static QueryCommand<int> CapturedCommand(IDataContext ctx, CountingHolder holder)
        => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(SimpleEntity),
            Exp = (Expression<Func<SimpleEntity, int>>)(x => x.Id),
            Condition = (Expression<Func<SimpleEntity, bool>>)(x => x.Id > holder.Value),
        });

    private static object? GetField(object target, string name)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
        {
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) is { } field)
                return field.GetValue(target);
        }

        return null;
    }

    private static int MapperCacheCount()
    {
        var scope = MapperCache.ForColumns(null, null);
        var entries = (System.Collections.Concurrent.ConcurrentDictionary<MapperCacheKey, Delegate>)GetField(scope, "_entries")!;
        return entries.Count;
    }

    private static int[] ParameterCompiledFlags(InvocationSlotBinder binder)
    {
        var plans = (Array)GetField(binder, "_sourcePlans")!;
        var flags = new int[plans.Length];
        for (var i = 0; i < plans.Length; i++)
        {
            var resolved = plans.GetValue(i)!.GetType().GetProperty("Source")!.GetValue(plans.GetValue(i))!;
            var source = resolved.GetType().GetProperty("Source")!.GetValue(resolved)!;
            flags[i] = GetField(source, "_compiled") is null ? 0 : 1;
        }
        return flags;
    }

    [Fact]
    public void HitCounters_NeedsParamRefresh_BinderCompilesOnceAtPublication()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SimpleEntity>();
        ctx.PurgeQueryCache();
        InvocationSlotBinder.ResetCounters();

        var holder1 = new CountingHolder { Value = 10 };
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, holder1), false, true, CancellationToken.None);
        var plan = BoundQueryInvocation<int>.GetPlan(first)!;
        var binderAfterMiss = plan.ParamBinder;
        var hitsAfterMiss = InvocationSlotBinder.BindHits;

        var holder2 = new CountingHolder { Value = 20 };
        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, holder2), false, true, CancellationToken.None);
        var binderAfterHit1 = plan.ParamBinder;
        var flagsAfterHit1 = binderAfterHit1 is null ? "null" : string.Join(",", ParameterCompiledFlags(binderAfterHit1));

        var holder3 = new CountingHolder { Value = 30 };
        var third = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            CapturedCommand(ctx, holder3), false, true, CancellationToken.None);
        var binderAfterHit2 = plan.ParamBinder;

        // #559 B-02: the binder is built once at publication so a published refresh-needing
        // plan demonstrably binds; a hit never degrades into silent re-preparation.
        binderAfterMiss.Should().NotBeNull("a published NeedsParamRefresh plan carries its binder from publication");
        binderAfterHit1.Should().BeSameAs(binderAfterMiss, "the first hit reuses the publication binder (no recompile)");
        binderAfterHit2.Should().BeSameAs(binderAfterHit1, "the second hit reuses the published binder (no recompile)");
        second.Values.Should().Equal([20]);
        third.Values.Should().Equal([30]);
        Observed($"hit-binder afterMissNull={binderAfterMiss is null} afterHit1Null={binderAfterHit1 is null} sameBinder={ReferenceEquals(binderAfterHit1, binderAfterHit2)} paramCompiledFlags={flagsAfterHit1} bindHitsAfterMiss={hitsAfterMiss} bindHitsEnd={InvocationSlotBinder.BindHits}");
    }

    [Fact]
    public void HitCounters_NoParamRefresh_BinderNeverBuilt_SqlNotRenderedOnHit()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        QueryCommand<int> Build() => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);

        var missEvents = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(missEvents.Add))
        {
            _ = ctx.GetPreparedQueryCommand(Build(), false, true, token);
        }

        var hitEvents = new List<QueryIrDiagnostics.Observation>();
        DbPreparedQueryCommand<int>? plan;
        using (QueryIrDiagnostics.Observe(hitEvents.Add))
        {
            var prepared = ctx.GetPreparedQueryCommand(Build(), false, true, token);
            plan = BoundQueryInvocation<int>.GetPlan(prepared);
        }

        int Decoded(List<QueryIrDiagnostics.Observation> events)
            => events.Count(e => e.Stage.ToString().StartsWith("DecodedSql", StringComparison.Ordinal));
        var decodedMiss = Decoded(missEvents);
        var decodedHit = Decoded(hitEvents);

        plan!.ParamBinder.Should().BeNull("without NeedsParamRefresh the binder is never built");
        decodedHit.Should().Be(0, "an ordinary hit renders no SQL");
        Observed($"hit-sql decodedMiss={decodedMiss} decodedHit={decodedHit} binderNull={plan.ParamBinder is null}");
    }

    [Fact]
    public async Task HitCounters_ParallelFirstHit_SinglePublishedBinder()
    {
        using var anchor = new BinderTestContext();
        _ = anchor.From<SimpleEntity>();
        anchor.PurgeQueryCache();

        const int n = 6;
        using var barrier = new Barrier(n);
        var tasks = new Task<(int Value, InvocationSlotBinder? Binder, DbPreparedQueryCommand<int> Plan)>[n];
        for (var i = 0; i < n; i++)
        {
            var index = i;
            tasks[i] = Task.Run(() =>
            {
                using var ctx = new BinderTestContext();
                var holder = new CountingHolder { Value = 200 + index };
                var command = CapturedCommand(ctx, holder);
                barrier.SignalAndWait();
                var bound = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
                bound.Values[0].Should().Be(200 + index);
                var plan = BoundQueryInvocation<int>.GetPlan(bound)!;
                return (200 + index, plan.ParamBinder, plan);
            });
        }

        var results = await Task.WhenAll(tasks);
        results.Select(r => r.Value).Should().Equal(200, 201, 202, 203, 204, 205);

        var followHolder = new CountingHolder { Value = 299 };
        var follow = (BoundQueryInvocation<int>)anchor.GetPreparedQueryCommand(
            CapturedCommand(anchor, followHolder), false, true, CancellationToken.None);
        follow.Values.Should().Equal([299]);
        var followPlan = BoundQueryInvocation<int>.GetPlan(follow)!;
        followPlan.ParamBinder.Should().NotBeNull("the follow-up hit publishes exactly one binder");
        var distinctPlans = results.Select(r => r.Plan).Distinct().Count();
        Observed($"hit-binder-parallel n={n} distinctPlans={distinctPlans} followBinderNull={followPlan.ParamBinder is null} followValues={string.Join(",", follow.Values!)}");
    }

    [Fact]
    public void MatOrdinaryHit_NoMapperCacheEntry_NoBuildMap()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var first = ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id), false, true, token);
        var plan = BoundQueryInvocation<int>.GetPlan(first)!;
        var countAfterMiss = MapperCacheCount();
        var mapAfterMiss = plan.MapDelegate;

        _ = ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id), false, true, token);
        var countAfterHit = MapperCacheCount();

        plan.MapDelegate.Should().BeSameAs(mapAfterMiss);
        countAfterHit.Should().Be(countAfterMiss, "an ordinary hit performs no BuildMap (cache lookup would be a new entry only on compile)");
        Observed($"hit-mat-ordinary cacheAfterMiss={countAfterMiss} cacheAfterHit={countAfterHit} sameDelegate={ReferenceEquals(plan.MapDelegate, mapAfterMiss)}");
    }

    private static DataTableReader Row(params (string Name, Type Type, object Value)[] values)
    {
        var table = new DataTable();
        foreach (var (name, type, _) in values)
            table.Columns.Add(name, type);
        table.Rows.Add(values.Select(static v => v.Value).ToArray());
        var reader = table.CreateDataReader();
        reader.Read();
        return reader;
    }

    [Fact]
    public void MatInvocationHit_LookupOnly_SameDelegateSemantics()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<ConvRow>().Where(x => x.Id > 1).Select(x => x.Code), false, true, token);
        var plan = BoundQueryInvocation<int>.GetPlan(first)!;
        var missMapper = first.Mapper;
        var countAfterMiss = MapperCacheCount();
        plan.MapDelegate.Should().BeNull("the invocation branch publishes the plan without a holder materializer");

        var second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            (QueryCommand<int>)ctx.From<ConvRow>().Where(x => x.Id > 1).Select(x => x.Code), false, true, token);
        var countAfterHit = MapperCacheCount();

        second.Mapper.Should().BeSameAs(missMapper, "the invocation hit finds the cached delegate (lookup only, no compile)");

        using var row = Row(("Code", typeof(int), 50));
        var missOut = ((Func<IDataRecord, int>)missMapper!)(row);
        using var row2 = Row(("Code", typeof(int), 50));
        var hitOut = ((Func<IDataRecord, int>)second.Mapper!)(row2);
        missOut.Should().Be(5);
        hitOut.Should().Be(missOut, "invocation and miss materializers are semantically identical (converter applied)");
        Observed($"hit-mat-invocation cacheAfterMiss={countAfterMiss} cacheAfterHit={countAfterHit} sameDelegate={ReferenceEquals(missMapper, second.Mapper)} missOut={missOut} hitOut={hitOut}");
    }

    [Fact]
    public void ImmQueryPlan_HitsDoNotMutatePublishedPlanOrHolderCaptures()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SimpleEntity>();
        ctx.PurgeQueryCache();

        var holder1 = new CountingHolder { Value = 10 };
        var cmd1 = CapturedCommand(ctx, holder1);
        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
            cmd1, false, true, CancellationToken.None);
        var plan = BoundQueryInvocation<int>.GetPlan(first)!;

        // Publish-side CacheStoredPlanKey memoizes the stored QueryPlan instance on the command.
        var storedPlan = (QueryPlan)GetField(cmd1, "_planKey")!;
        storedPlan.Should().NotBeNull("the published holder is reachable from the store");
        object? Field(string name) => GetField(storedPlan!, name);
        var shapeBefore = Field("_shape");
        var commandBefore = storedPlan!.QueryCommand;
        var hashBefore = storedPlan.GetHashCode();
        var isCacheVersionBefore = Field("_isCacheVersion");
        var weakBefore = storedPlan.RequiresWeakOwner;

        // Holder captures live on the DbPreparedQueryCommand, not on QueryPlan.
        var capturesBefore = GetField(plan, "_preparedCaptures");
        var fixedBefore = GetField(plan, "_fixedSlots");

        for (var i = 0; i < 2; i++)
        {
            var h = new CountingHolder { Value = 40 + i };
            _ = ctx.GetPreparedQueryCommand(CapturedCommand(ctx, h), false, true, CancellationToken.None);
        }

        Field("_shape").Should().BeSameAs(shapeBefore);
        storedPlan.QueryCommand.Should().BeSameAs(commandBefore);
        storedPlan.GetHashCode().Should().Be(hashBefore);
        Field("_isCacheVersion").Should().Be(isCacheVersionBefore);
        storedPlan.RequiresWeakOwner.Should().Be(weakBefore);
        GetField(plan, "_preparedCaptures").Should().BeSameAs(capturesBefore,
            "hit calls never re-run SetPreparedCaptures on the published holder");
        GetField(plan, "_fixedSlots").Should().BeSameAs(fixedBefore);
        Observed($"imm-qp shapeSame={ReferenceEquals(Field("_shape"), shapeBefore)} capturesSame={ReferenceEquals(GetField(plan, "_preparedCaptures"), capturesBefore)} binderNowNull={plan.ParamBinder is null}");
    }

    [Fact]
    public void UniBindDesc_UncachedNoBinderState()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SimpleEntity>();
        ctx.PurgeQueryCache();

        var h1 = new CountingHolder { Value = 11 };
        var first = ctx.GetPreparedQueryCommand(CapturedCommand(ctx, h1), false, false, CancellationToken.None);
        var plan1 = BoundQueryInvocation<int>.GetPlan(first)!;
        var h2 = new CountingHolder { Value = 22 };
        var second = ctx.GetPreparedQueryCommand(CapturedCommand(ctx, h2), false, false, CancellationToken.None);
        var plan2 = BoundQueryInvocation<int>.GetPlan(second)!;

        plan2.Should().NotBeSameAs(plan1);
        plan1.ParamBinder.Should().BeNull("uncached plans never build binder state");
        plan2.ParamBinder.Should().BeNull();
        Observed($"uni-bind-uncached samePlan={ReferenceEquals(plan1, plan2)} binderNull1={plan1.ParamBinder is null} binderNull2={plan2.ParamBinder is null}");
    }

    [Fact]
    public void UniProg_MissHitUncached_SameProgramAndSql()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var missCmd = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var miss = ctx.GetPreparedQueryCommand(missCmd, false, true, token);
        var missPlan = BoundQueryInvocation<int>.GetPlan(miss)!;

        var hitCmd = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var hit = ctx.GetPreparedQueryCommand(hitCmd, false, true, token);
        var hitPlan = BoundQueryInvocation<int>.GetPlan(hit)!;

        var uncachedCmd = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 3).Select(x => x.Id);
        var uncached = ctx.GetPreparedQueryCommand(uncachedCmd, false, false, token);
        var uncachedPlan = BoundQueryInvocation<int>.GetPlan(uncached)!;

        hitPlan.Should().BeSameAs(missPlan, "the hit serves the published holder");
        uncachedPlan.Should().NotBeSameAs(missPlan, "uncached builds its own local holder");
        var shapeMiss = missCmd.Prep!.Analysis!.Shape!;
        shapeMiss.Matches(hitCmd.Prep!.Analysis!.Shape!).Should().BeTrue("hit program equals miss program");
        shapeMiss.Matches(uncachedCmd.Prep!.Analysis!.Shape!).Should().BeTrue("uncached program equals miss program");
        hitPlan.CommandText.Should().Be(missPlan.CommandText);
        uncachedPlan.CommandText.Should().Be(missPlan.CommandText, "all three paths render the same SQL semantics");
        Observed($"uni-prog hitSamePlan={ReferenceEquals(hitPlan, missPlan)} uncachedSamePlan={ReferenceEquals(uncachedPlan, missPlan)} sqlEqual={hitPlan.CommandText == missPlan.CommandText && uncachedPlan.CommandText == missPlan.CommandText}");
    }

    [Fact]
    public void UniBindHit_RenderedShapeAndRaw_OwnValuesPerCall()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var ids1 = new List<int> { 41 };
        var first = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(
            (QueryCommand<bool>)ctx.From<SimpleEntity>().Select(x => ids1.Contains(x.Id)), false, true, token);
        var ids2 = new List<int> { 42 };
        var second = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(
            (QueryCommand<bool>)ctx.From<SimpleEntity>().Select(x => ids2.Contains(x.Id)), false, true, token);
        // Rendered-shape identity includes the rendered parameter layout/values, so a different
        // element value is a miss+publish of its own plan; binding values stay per-call correct.
        BoundQueryInvocation<bool>.GetPlan(second).Should().NotBeSameAs(BoundQueryInvocation<bool>.GetPlan(first));
        second.Values.Should().Equal([42]);

        var min1 = 1;
        var raw1 = (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id);
        raw1.WithSql("select id from simple_entity where id > @min", new { min = min1 });
        var rawFirst = ctx.GetPreparedQueryCommand(raw1, false, true, token);
        var rawPlan1 = BoundQueryInvocation<int>.GetPlan(rawFirst)!;
        var min2 = 2;
        var raw2 = (QueryCommand<int>)ctx.From<SimpleEntity>().Select(x => x.Id);
        raw2.WithSql("select id from simple_entity where id > @min", new { min = min2 });
        var rawSecond = ctx.GetPreparedQueryCommand(raw2, false, true, token);
        var rawPlan2 = BoundQueryInvocation<int>.GetPlan(rawSecond)!;
        rawPlan2.Should().BeSameAs(rawPlan1, "repeated raw form hits its own published plan");
        Observed($"uni-bindhit renderedShapeSame={ReferenceEquals(BoundQueryInvocation<bool>.GetPlan(first), BoundQueryInvocation<bool>.GetPlan(second))} renderedSecondValues={string.Join(",", second.Values!)} rawSame={ReferenceEquals(rawPlan1, rawPlan2)}");
    }

    [Fact]
    public void HitParamSrc_ComputedSource_SeedsPathNoBinderCompile()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<SimpleEntity>();
        ctx.PurgeQueryCache();

        var h1 = new CountingHolder { Value = 3 };
        var h2 = new CountingHolder { Value = 4 };
        QueryCommand<int> Build() => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(SimpleEntity),
            Exp = (Expression<Func<SimpleEntity, int>>)(x => x.Id),
            Condition = (Expression<Func<SimpleEntity, bool>>)(x => x.Id > h1.Value + h2.Value),
        });

        var first = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        first.Values.Should().Equal([3, 4]);
        var plan = BoundQueryInvocation<int>.GetPlan(first)!;
        var binderAfterMiss = plan.ParamBinder;

        _ = ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        var binderAfterHit = plan.ParamBinder;

        h1.Value = 10;
        var third = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(Build(), false, true, CancellationToken.None);
        third.Values.Should().Equal([10, 4], "the computed source re-evaluates per call on the seeds path");
        Observed($"hit-paramsrc-seeds binderAfterMissNull={binderAfterMiss is null} binderAfterHitNull={binderAfterHit is null} values=3+4,10+4");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Ctx, WeakReference Cmd, DbPreparedQueryCommand<int> Plan) PublishDynamic()
    {
        var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        var cmd = (QueryCommand<int>)ctx.From<DynRow>().Where(x => x.Id > 1).Select(x => x.Id);
        var prepared = ctx.GetPreparedQueryCommand(cmd, false, true, token);
        var plan = BoundQueryInvocation<int>.GetPlan(prepared)!;
        return (new WeakReference(ctx), new WeakReference(cmd), plan);
    }

    [Fact]
    public void OwnerMat_DynamicColumnsDelegateDoesNotRetainFirstOwner()
    {
        QueryPlanStore.Clear();
        var (weakCtx, weakCmd, plan) = PublishDynamic();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        weakCtx.IsAlive.Should().BeFalse("the mapper delegate (incl. DynamicColumns constant) does not root the first context");
        weakCmd.IsAlive.Should().BeFalse("the mapper delegate does not root the first command");
        plan.Should().NotBeNull("the published plan outlives the first owner");
        Observed($"owner-mat ctxAlive={weakCtx.IsAlive} cmdAlive={weakCmd.IsAlive}");
    }
}
