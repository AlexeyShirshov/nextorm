using System.Data.Common;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// #556 (IR/L Parameter Binder) B2 permanent cells a1-a12 + OQ-556-1/2/4:
/// bound values, positions, per-call getter deltas and hit/miss/uncached
/// outcomes are pinned through the existing seams (bound invocation values,
/// plan identity, QueryPlanner/binder counters, diagnostic events) on the
/// fake binder context and live in-process SQLite. OBSERVED lines carry the
/// exact per-mode facts the RC-4 validator checks.
/// </summary>
[Collection("Query cache controls")]
public sealed class ParameterBinder556Tests
{
    [SqlTable("probe556b2")]
    private sealed class ProbeRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public int Val { get; set; }
    }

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

    private sealed class LoHolder
    {
        public int Reads;
        private int _val;
        public int Val { get { Reads++; return _val; } set => _val = value; }
    }

    private sealed class HiHolder
    {
        public int Reads;
        private int _limit;
        public int Limit { get { Reads++; return _limit; } set => _limit = value; }
    }

    private sealed class RangeHolder
    {
        public int LoReads;
        public int HiReads;
        private int _lo;
        private int _hi;
        public int Lo { get { LoReads++; return _lo; } set => _lo = value; }
        public int Hi { get { HiReads++; return _hi; } set => _hi = value; }
    }

    private sealed class ListHolder
    {
        public int Reads;
        private List<int> _list = [];
        public List<int> List
        {
            get { Reads++; return _list; }
            set => _list = value;
        }
    }

    private sealed class TupleHolder
    {
        public int Reads;
        private List<(int, string)> _tuples = [];
        public List<(int, string)> Tuples
        {
            get { Reads++; return _tuples; }
            set => _tuples = value;
        }
    }

    private sealed class DictHolder
    {
        public int Reads;
        private Dictionary<int, int> _dict = [];
        public Dictionary<int, int> Dict
        {
            get { Reads++; return _dict; }
            set => _dict = value;
        }
    }

    private sealed class RawParams
    {
        public int Reads;
        private int _min;
        public int Min
        {
            get { Reads++; return _min; }
            set => _min = value;
        }
    }

    private sealed record Counters(long Binds, long Rejects, long Layout, long BinderHits, long UnprovCap)
    {
        public static Counters Now() => new(
            QueryPlanner.PreparedSlotBinds, QueryPlanner.PreparedSlotRejects,
            ParameterBindingCounters.LayoutHitBinds, InvocationSlotBinder.BindHits,
            ParameterBindingCounters.UnprovableDuplicateCaptureName);
        public string Delta(Counters before)
            => $"dBinds={Binds - before.Binds} dRejects={Rejects - before.Rejects} dLayout={Layout - before.Layout} dBinderHits={BinderHits - before.BinderHits} dUnprovCap={UnprovCap - before.UnprovCap}";
    }

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static string J<T>(IEnumerable<T> values) => string.Join(",", values.Select(v => v?.ToString() ?? "null"));

    private static int DecodedCount(List<QueryIrDiagnostics.Observation> events)
        => events.Count(e => e.Stage.ToString().StartsWith("DecodedSql", StringComparison.Ordinal));

    private static QueryCommand<int> Cmd(IDataContext ctx, Expression<Func<ProbeRow, bool>> condition)
        => ctx.CreateCommand<int>(new QueryDefinition
        {
            SrcType = typeof(ProbeRow),
            Exp = (Expression<Func<ProbeRow, int>>)(x => x.Id),
            Condition = condition,
        });

    private static BoundQueryInvocation<int> BindC(BinderTestContext ctx, QueryCommand<int> cmd, bool store = true)
        => (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(cmd, false, store, CancellationToken.None);

    private static object?[] ValuesOf<T>(BinderTestContext ctx, QueryCommand<T> cmd, bool store, out DbPreparedQueryCommand<T> plan)
    {
        var prep = ctx.GetPreparedQueryCommand(cmd, false, store, CancellationToken.None);
        plan = BoundQueryInvocation<T>.GetPlan(prep)!;
        return (prep as BoundQueryInvocation<T>)?.Values
            ?? plan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.Value).ToArray();
    }

    private static SqliteDataContext CreateSeeded(out string path)
    {
        path = Path.Combine(Path.GetTempPath(), "nextorm-556-" + Guid.NewGuid().ToString("N") + ".db");
        using (var conn = new SqliteConnection($"Data Source={path}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE probe556b2 (Id INTEGER, Name TEXT, Val INTEGER);
                INSERT INTO probe556b2 VALUES (1,'a',10),(2,'b',20),(3,'c',30),(4,'d',40),(5,'e',50),(6,'f',60),(7,'g',70),(8,'h',80),(9,'i',90),(10,'j',100),(11,'k',110),(12,'l',120),(13,'m',130),(14,'n',140),(15,'o',150),(16,'p',160),(17,'q',170),(18,'r',180),(19,'s',190),(20,'t',200);
                """;
            cmd.ExecuteNonQuery();
        }
        return new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
    }

    private static void DeleteDb(string path)
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(path))
            File.Delete(path);
    }

    private static (List<int> Rows, DbPreparedQueryCommand<int>? Plan) ExecLive(
        SqliteDataContext ctx, QueryCommand<int> cmd, bool store, object?[]? runtime = null)
    {
        var prep = ctx.GetPreparedQueryCommand(cmd, false, store, TestContext.Current.CancellationToken);
        var rows = runtime is null ? ctx.ToList(prep, default(ReadOnlySpan<object?>)) : ctx.ToList(prep, runtime);
        return (rows, BoundQueryInvocation<int>.GetPlan(prep));
    }

    // ---- a1: current owner (H/M/U), binder values + live rows ----

    [Fact]
    public void A1_CurrentOwner_HitMissUncached_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> Cond(CountingHolder h) => x => x.Id > h.Value;
        static QueryCommand<int> Command(IDataContext c, CountingHolder h) => Cmd(c, Cond(h));

        var h1 = new CountingHolder { Value = 5 };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Command(ctx, h1));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A1 mode=M values=[{J(miss.Values!)}] dGetter={h1.Reads} {Counters.Now().Delta(before)} binderNull={plan!.ParamBinder is null}");
        miss.Values.Should().Equal([5]);
        h1.Reads.Should().Be(1);

        var h2 = new CountingHolder { Value = 7 };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Command(ctx, h2));
        Observed($"556-A1 mode=H values=[{J(hit.Values!)}] dGetter={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)} binderNull={plan.ParamBinder is null}");
        hit.Values.Should().Equal([7], "the hit binds the current owner's value, not the miss seed");
        h2.Reads.Should().Be(1);

        var h3 = new CountingHolder { Value = 9 };
        h3.Reads = 0;
        before = Counters.Now();
        var uncValues = ValuesOf(ctx, Command(ctx, h3), store: false, out var uncPlan);
        Observed($"556-A1 mode=U values=[{J(uncValues)}] dGetter={h3.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(uncPlan, plan)}");
        uncValues.Should().Equal([9], "the uncached call binds its own current value (factory seed of this call)");
        h3.Reads.Should().Be(1);
        uncPlan.Should().NotBeSameAs(plan);

        var h4 = new CountingHolder { Value = 11 };
        h4.Reads = 0;
        before = Counters.Now();
        var hit2 = BindC(ctx, Command(ctx, h4));
        Observed($"556-A1 mode=H-after-U values=[{J(hit2.Values!)}] dGetter={h4.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit2), plan)}");
        hit2.Values.Should().Equal([11], "storeInCache:false stays local: the next cached call still hits and binds fresh");
        h4.Reads.Should().Be(1);
    }

    [Fact]
    public void A1_Live_RowsFollowCurrentOwner()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var h = new CountingHolder { Value = 5 };
            QueryCommand<int> Q() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => x.Id > h.Value).OrderBy(x => x.Id).Select(x => x.Id);

            h.Reads = 0;
            var miss = ExecLive(live, Q(), store: true);
            var dMiss = h.Reads;
            h.Value = 10;
            h.Reads = 0;
            var hit = ExecLive(live, Q(), store: true);
            var dHit = h.Reads;
            h.Reads = 0;
            var unc = ExecLive(live, Q(), store: false);
            Observed($"556-A1-LIVE mode=M rows=[{J(miss.Rows)}] dGetter={dMiss} mode=H rows=[{J(hit.Rows)}] dGetter={dHit} samePlan={ReferenceEquals(hit.Plan, miss.Plan)} mode=U rows=[{J(unc.Rows)}] dGetter={h.Reads} samePlanU={ReferenceEquals(unc.Plan, miss.Plan)}");
            miss.Rows.Should().Equal(6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20);
            hit.Rows.Should().Equal(11, 12, 13, 14, 15, 16, 17, 18, 19, 20);
            unc.Rows.Should().Equal(11, 12, 13, 14, 15, 16, 17, 18, 19, 20);
            dMiss.Should().Be(1);
            dHit.Should().Be(1);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a2 / OQ-556-1: owner change, distinct leaves and same-leaf ----

    [Fact]
    public void A2_OwnerChange_DistinctLeaves_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> TwoCond(LoHolder lo, HiHolder hi)
            => x => x.Id > lo.Val && x.Id < hi.Limit;
        static Expression<Func<ProbeRow, bool>> OneCond(RangeHolder c)
            => x => x.Id > c.Lo && x.Id < c.Hi;
        static QueryCommand<int> Command(IDataContext c, Expression<Func<ProbeRow, bool>> cond) => Cmd(c, cond);

        var lo1 = new LoHolder { Val = 10 };
        var hi1 = new HiHolder { Limit = 20 };
        lo1.Reads = 0; hi1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Command(ctx, TwoCond(lo1, hi1)));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A2 mode=M values=[{J(miss.Values!)}] dLo={lo1.Reads} dHi={hi1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([10, 20]);

        var lo2 = new LoHolder { Val = 11 };
        var hi2 = new HiHolder { Limit = 19 };
        lo2.Reads = 0; hi2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Command(ctx, TwoCond(lo2, hi2)));
        Observed($"556-A2 mode=H values=[{J(hit.Values!)}] dLo={lo2.Reads} dHi={hi2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([11, 19], "fresh owners bind into their own positions on the shared plan");
        lo2.Reads.Should().Be(1);
        hi2.Reads.Should().Be(1);

        var one = new RangeHolder { Lo = 12, Hi = 18 };
        one.LoReads = 0; one.HiReads = 0;
        before = Counters.Now();
        var oneCmd = Command(ctx, OneCond(one));
        var missOne = BindC(ctx, oneCmd);
        var onePlan = BoundQueryInvocation<int>.GetPlan(missOne);
        var twoShape = hitCmdShape(ctx, TwoCond(new LoHolder { Val = 1 }, new HiHolder { Limit = 2 }));
        Observed($"556-A2 mode=M-oneOwner values=[{J(missOne.Values!)}] dLo={one.LoReads} dHi={one.HiReads} {Counters.Now().Delta(before)} samePlanAsTwo={ReferenceEquals(onePlan, plan)} shapeMatchesTwo={oneCmd.Prep!.Analysis!.Shape!.Matches(twoShape)}");
        missOne.Values.Should().Equal([12, 18]);
        one.LoReads.Should().Be(1);
        one.HiReads.Should().Be(1);

        var one2 = new RangeHolder { Lo = 13, Hi = 17 };
        one2.LoReads = 0; one2.HiReads = 0;
        before = Counters.Now();
        var hitOne = BindC(ctx, Command(ctx, OneCond(one2)));
        Observed($"556-A2 mode=H-oneOwner values=[{J(hitOne.Values!)}] dLo={one2.LoReads} dHi={one2.HiReads} {Counters.Now().Delta(before)} samePlanAsOne={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hitOne), onePlan)}");
        hitOne.Values.Should().Equal([13, 17]);
        one2.LoReads.Should().Be(1);
        one2.HiReads.Should().Be(1);

        static PackedShapeTokens hitCmdShape(BinderTestContext c, Expression<Func<ProbeRow, bool>> cond)
        {
            var cmd = Cmd(c, cond);
            _ = c.GetPreparedQueryCommand(cmd, false, false, CancellationToken.None);
            return cmd.Prep!.Analysis!.Shape!;
        }
    }

    [Fact]
    public void A2_SameLeafOwners_LookupMissEveryCall_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> RangeCond(CountingHolder lo, CountingHolder hi)
            => x => x.Id > lo.Value && x.Id < hi.Value;

        var a = new CountingHolder { Value = 10 };
        var b = new CountingHolder { Value = 20 };
        a.Reads = 0; b.Reads = 0;
        var before = Counters.Now();
        var ev1 = new List<QueryIrDiagnostics.Observation>();
        var cmd1 = Cmd(ctx, RangeCond(a, b));
        BoundQueryInvocation<int> first;
        using (QueryIrDiagnostics.Observe(ev1.Add))
            first = BindC(ctx, cmd1);
        var plan1 = BoundQueryInvocation<int>.GetPlan(first);
        Observed($"556-A2-SAMELEAF mode=M values=[{J(first.Values!)}] dA={a.Reads} dB={b.Reads} {Counters.Now().Delta(before)} decoded={DecodedCount(ev1)} binderNull={plan1!.ParamBinder is null}");
        first.Values.Should().Equal([10, 20]);
        a.Reads.Should().Be(1);
        b.Reads.Should().Be(1);

        var a2 = new CountingHolder { Value = 11 };
        var b2 = new CountingHolder { Value = 19 };
        a2.Reads = 0; b2.Reads = 0;
        before = Counters.Now();
        var ev2 = new List<QueryIrDiagnostics.Observation>();
        var cmd2 = Cmd(ctx, RangeCond(a2, b2));
        BoundQueryInvocation<int> second;
        using (QueryIrDiagnostics.Observe(ev2.Add))
            second = BindC(ctx, cmd2);
        Observed($"556-A2-SAMELEAF mode=M-repeat values=[{J(second.Values!)}] dA={a2.Reads} dB={b2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(second), plan1)} shapeMatchesFirst={cmd2.Prep!.Analysis!.Shape!.Matches(cmd1.Prep!.Analysis!.Shape!)} decoded={DecodedCount(ev2)}");
        second.Values.Should().Equal([11, 19]);
        a2.Reads.Should().Be(1);
        b2.Reads.Should().Be(1);

        // two slots, one holder instance behind both: lo and hi are distinct
        // slots (paths lo.Value / hi.Value); each is read once by the primary render.
        var c = new CountingHolder { Value = 15 };
        c.Reads = 0;
        before = Counters.Now();
        var ev3 = new List<QueryIrDiagnostics.Observation>();
        var cmd3 = Cmd(ctx, RangeCond(c, c));
        BoundQueryInvocation<int> one;
        using (QueryIrDiagnostics.Observe(ev3.Add))
            one = BindC(ctx, cmd3);
        var analysis = cmd3.Prep!.Analysis!;
        Observed($"556-A2-SAMELEAF mode=M-oneInstance values=[{J(one.Values!)}] dC={c.Reads} {Counters.Now().Delta(before)} decoded={DecodedCount(ev3)} captures={analysis.Captures.Length} paths={string.Join(";", analysis.Captures.Select(cp => string.Join(".", cp.Path.Select(m => m.Name))))} handlesSame={ReferenceEquals(analysis.Handles[0], analysis.Handles[1])}");
        one.Values.Should().Equal([15, 15]);
        c.Reads.Should().Be(2, "lo.Value and hi.Value are two independent slots; one read each, no re-read");
        analysis.Captures.Length.Should().Be(2);
    }

    // ---- a3: same path ----

    [Fact]
    public void A3_SamePath_BinderLive()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> Cond(CountingHolder h)
            => x => x.Id >= h.Value && x.Id < h.Value + 3;

        var h1 = new CountingHolder { Value = 10 };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Cmd(ctx, Cond(h1)));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A3 mode=M values=[{J(miss.Values!)}] dGetter={h1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([10]);
        h1.Reads.Should().Be(1);

        var h2 = new CountingHolder { Value = 15 };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Cmd(ctx, Cond(h2)));
        Observed($"556-A3 mode=H values=[{J(hit.Values!)}] dGetter={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([15]);
        h2.Reads.Should().Be(1, "one group read for the repeated path, not one per occurrence");

        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var h = new CountingHolder { Value = 10 };
            QueryCommand<int> Q() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => x.Id >= h.Value && x.Id < h.Value + 3).OrderBy(x => x.Id).Select(x => x.Id);
            h.Reads = 0;
            var m = ExecLive(live, Q(), store: true);
            var dM = h.Reads;
            h.Value = 15;
            h.Reads = 0;
            var hh = ExecLive(live, Q(), store: true);
            Observed($"556-A3-LIVE mode=M rows=[{J(m.Rows)}] dGetter={dM} mode=H rows=[{J(hh.Rows)}] dGetter={h.Reads} samePlan={ReferenceEquals(hh.Plan, m.Plan)}");
            m.Rows.Should().Equal(10, 11, 12);
            hh.Rows.Should().Equal(15, 16, 17);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a4: positional incl index>0, mixed, swapped ----

    [Fact]
    public void A4_Positional_MixedAndSwapped_BinderLive()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> Mixed(CountingHolder h)
            => x => x.Id > h.Value && x.Id < SqlFunctions.Parameter<int>(2);
        static Expression<Func<ProbeRow, bool>> Swapped()
            => x => x.Id > SqlFunctions.Parameter<int>(1) && x.Id < SqlFunctions.Parameter<int>(0);

        var h1 = new CountingHolder { Value = 5 };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Cmd(ctx, Mixed(h1)));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        var missNames = string.Join(",", plan!.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.ParameterName));
        Observed($"556-A4 mode=M values=[{J(miss.Values!)}] dGetter={h1.Reads} {Counters.Now().Delta(before)} paramNames={missNames}");
        miss.Values![0].Should().Be(5);
        miss.Values[1].Should().Be(DBNull.Value, "the runtime placeholder is left for the invocation span");
        h1.Reads.Should().Be(1);

        var h2 = new CountingHolder { Value = 7 };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Cmd(ctx, Mixed(h2)));
        Observed($"556-A4 mode=H values=[{J(hit.Values!)}] dGetter={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)} paramNames={missNames}");
        hit.Values![0].Should().Be(7);
        hit.Values[1].Should().Be(DBNull.Value);
        h2.Reads.Should().Be(1, "positional binding adds no capture reads; the captured slot reads once");

        var swapCmd = Cmd(ctx, Swapped());
        var swapPrep = ctx.GetPreparedQueryCommand(swapCmd, false, true, CancellationToken.None);
        var swapPlan = BoundQueryInvocation<int>.GetPlan(swapPrep)!;
        var swapNames = string.Join(",", swapPlan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.ParameterName));
        Observed($"556-A4-SWAP mode=M paramNames={swapNames} captures={swapCmd.Prep!.Analysis!.Captures.Length} type={swapPrep.GetType().Name}");
        swapNames.Should().Be("norm_p1,norm_p0", "occurrence order is preserved, indices are not renumbered");
        swapCmd.Prep!.Analysis!.Captures.Should().BeEmpty();

        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var h = new CountingHolder { Value = 5 };
            QueryCommand<int> MixedLive() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => x.Id > h.Value && x.Id < SqlFunctions.Parameter<int>(2)).OrderBy(x => x.Id).Select(x => x.Id);
            h.Reads = 0;
            var m = ExecLive(live, MixedLive(), store: true, runtime: new object?[] { 999, 999, 8 });
            var dM = h.Reads;
            h.Value = 7;
            h.Reads = 0;
            var hitLive = ExecLive(live, MixedLive(), store: true, runtime: new object?[] { 999, 999, 9 });
            Observed($"556-A4-LIVE mode=M rows=[{J(m.Rows)}] dGetter={dM} mode=H rows=[{J(hitLive.Rows)}] dGetter={h.Reads} samePlan={ReferenceEquals(hitLive.Plan, m.Plan)}");
            m.Rows.Should().Equal(6, 7);
            hitLive.Rows.Should().Equal(8);

            QueryCommand<int> SwapLive() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => x.Id > SqlFunctions.Parameter<int>(1) && x.Id < SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id);
            var s1 = ExecLive(live, SwapLive(), store: true, runtime: new object?[] { 9, 7 });
            var s2 = ExecLive(live, SwapLive(), store: true, runtime: new object?[] { 12, 10 });
            Observed($"556-A4-LIVE-SWAP rows1=[{J(s1.Rows)}] rows2=[{J(s2.Rows)}] samePlan={ReferenceEquals(s2.Plan, s1.Plan)}");
            s1.Rows.Should().Equal(new[] { 8 }, "span[1]=7 is the lower bound, span[0]=9 the upper: indices map by @norm_pN, not position");
            s2.Rows.Should().Equal(11);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a5: nested ----

    [Fact]
    public void A5_Nested_DistinctLeaves_BinderLive()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        QueryCommand<int> Build(LoHolder ih, HiHolder oh)
        {
            var inner = ctx.From<ProbeRow>().Where(x => x.Id > ih.Val).Select(x => new { x.Id });
            return (QueryCommand<int>)ctx.From(inner).Where(t => t.Id > oh.Limit).Select(t => t.Id);
        }

        var inner1 = new LoHolder { Val = 15 };
        var outer1 = new HiHolder { Limit = 17 };
        inner1.Reads = 0; outer1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Build(inner1, outer1));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A5 mode=M values=[{J(miss.Values!)}] dInner={inner1.Reads} dOuter={outer1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([15, 17]);

        var inner2 = new LoHolder { Val = 18 };
        var outer2 = new HiHolder { Limit = 19 };
        inner2.Reads = 0; outer2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Build(inner2, outer2));
        Observed($"556-A5 mode=H values=[{J(hit.Values!)}] dInner={inner2.Reads} dOuter={outer2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([18, 19], "inner and outer slots keep their own positions");
        inner2.Reads.Should().Be(1);
        outer2.Reads.Should().Be(1);

        var uncInner = new LoHolder { Val = 16 };
        var uncOuter = new HiHolder { Limit = 18 };
        uncInner.Reads = 0; uncOuter.Reads = 0;
        before = Counters.Now();
        var uncPrep = ctx.GetPreparedQueryCommand(Build(uncInner, uncOuter), false, false, CancellationToken.None);
        var uncPlan = BoundQueryInvocation<int>.GetPlan(uncPrep)!;
        var uncValues = (uncPrep as BoundQueryInvocation<int>)?.Values
            ?? uncPlan.DbCommand.Parameters.Cast<DbParameter>().Select(p => p.Value).ToArray();
        Observed($"556-A5 mode=U values=[{J(uncValues)}] dInner={uncInner.Reads} dOuter={uncOuter.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(uncPlan, plan)}");
        uncValues.Should().Equal([16, 18]);

        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var ih = new LoHolder { Val = 15 };
            var oh = new HiHolder { Limit = 17 };
            QueryCommand<int> LiveBuild()
            {
                var inner = live.From<ProbeRow>().Where(x => x.Id > ih.Val).Select(x => new { x.Id });
                return (QueryCommand<int>)live.From(inner).Where(t => t.Id > oh.Limit).Select(t => t.Id);
            }
            ih.Reads = 0; oh.Reads = 0;
            var m = ExecLive(live, LiveBuild(), store: true);
            var dMi = ih.Reads; var dMo = oh.Reads;
            ih.Val = 18; oh.Limit = 19;
            ih.Reads = 0; oh.Reads = 0;
            var hh = ExecLive(live, LiveBuild(), store: true);
            Observed($"556-A5-LIVE mode=M rows=[{J(m.Rows)}] dInner={dMi} dOuter={dMo} mode=H rows=[{J(hh.Rows)}] dInner={ih.Reads} dOuter={oh.Reads} samePlan={ReferenceEquals(hh.Plan, m.Plan)}");
            m.Rows.Should().Equal(18, 19, 20);
            hh.Rows.Should().Equal(20);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a6: scalar IN + lookup (binder), tuple IN (live) ----

    [Fact]
    public void A6_ScalarIn_LengthChanges_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> Cond(ListHolder h) => x => h.List.Contains(x.Id);
        static QueryCommand<int> Command(IDataContext c, ListHolder h) => Cmd(c, Cond(h));

        var h1 = new ListHolder { List = [10, 20] };
        h1.Reads = 0;
        var before = Counters.Now();
        var ev1 = new List<QueryIrDiagnostics.Observation>();
        BoundQueryInvocation<int> miss;
        using (QueryIrDiagnostics.Observe(ev1.Add))
            miss = BindC(ctx, Command(ctx, h1));
        var plan2 = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A6 mode=M values=[{J(miss.Values!)}] dList={h1.Reads} {Counters.Now().Delta(before)} decoded={DecodedCount(ev1)}");
        miss.Values.Should().Equal([10, 20]);
        h1.Reads.Should().Be(1);

        var h2 = new ListHolder { List = [30, 40] };
        h2.Reads = 0;
        before = Counters.Now();
        var ev2 = new List<QueryIrDiagnostics.Observation>();
        BoundQueryInvocation<int> hit;
        using (QueryIrDiagnostics.Observe(ev2.Add))
            hit = BindC(ctx, Command(ctx, h2));
        Observed($"556-A6 mode=H values=[{J(hit.Values!)}] dList={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan2)} decoded={DecodedCount(ev2)}");
        hit.Values.Should().Equal([30, 40]);
        h2.Reads.Should().Be(1, "one collection read per call: the shape partition captured this call is reused by the binder");

        var h3 = new ListHolder { List = [31, 41] };
        h3.Reads = 0;
        before = Counters.Now();
        var hit2 = BindC(ctx, Command(ctx, h3));
        Observed($"556-A6 mode=H-repeat values=[{J(hit2.Values!)}] dList={h3.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit2), plan2)}");
        hit2.Values.Should().Equal([31, 41]);
        h3.Reads.Should().Be(1);

        var h4 = new ListHolder { List = [5, 6, 7] };
        h4.Reads = 0;
        before = Counters.Now();
        var grow = BindC(ctx, Command(ctx, h4));
        var plan3 = BoundQueryInvocation<int>.GetPlan(grow);
        Observed($"556-A6 mode=M-grow values=[{J(grow.Values!)}] dList={h4.Reads} {Counters.Now().Delta(before)} samePlanAsLen2={ReferenceEquals(plan3, plan2)}");
        grow.Values.Should().Equal([5, 6, 7]);
        h4.Reads.Should().Be(1);
        plan3.Should().NotBeSameAs(plan2, "length is part of the key: a longer list is a miss with its own layout");

        var h5 = new ListHolder { List = [7, 8, 9] };
        h5.Reads = 0;
        before = Counters.Now();
        var hit3 = BindC(ctx, Command(ctx, h5));
        Observed($"556-A6 mode=H-len3 values=[{J(hit3.Values!)}] dList={h5.Reads} {Counters.Now().Delta(before)} samePlanAsLen3={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit3), plan3)} samePlanAsLen2={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit3), plan2)}");
        hit3.Values.Should().Equal([7, 8, 9]);
        h5.Reads.Should().Be(1);

        var h6 = new ListHolder { List = [9] };
        h6.Reads = 0;
        before = Counters.Now();
        var shrink = BindC(ctx, Command(ctx, h6));
        Observed($"556-A6 mode=M-shrink values=[{J(shrink.Values!)}] dList={h6.Reads} {Counters.Now().Delta(before)} samePlanAsLen2={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(shrink), plan2)} samePlanAsLen3={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(shrink), plan3)}");
        shrink.Values.Should().Equal([9]);
        h6.Reads.Should().Be(1);
    }

    [Fact]
    public void A6_LookupDict_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> Cond(DictHolder h) => x => h.Dict[x.Id] > 10;
        static QueryCommand<int> Command(IDataContext c, DictHolder h) => Cmd(c, Cond(h));

        var h1 = new DictHolder { Dict = new Dictionary<int, int> { [1] = 11, [2] = 12 } };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Command(ctx, h1));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A6-LOOKUP mode=M values=[{J(miss.Values!)}] dDict={h1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([1, 11, 2, 12]);
        h1.Reads.Should().Be(1);

        var h2 = new DictHolder { Dict = new Dictionary<int, int> { [3] = 13, [4] = 14 } };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Command(ctx, h2));
        Observed($"556-A6-LOOKUP mode=H values=[{J(hit.Values!)}] dDict={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([3, 13, 4, 14]);
        h2.Reads.Should().Be(1, "one dictionary read per call: the evaluated lookup entries of this call are reused");
    }

    [Fact]
    public void A6_TupleIn_LiveSqlite()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            QueryPlanner.ResetCounters();
            InvocationSlotBinder.ResetCounters();
            var th = new TupleHolder { Tuples = [(2, "b"), (4, "d")] };
            QueryCommand<int> Build() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => th.Tuples.Contains(new ValueTuple<int, string>(x.Id, x.Name!)))
                .OrderBy(x => x.Id).Select(x => x.Id);

            th.Reads = 0;
            var before = Counters.Now();
            var miss = ExecLive(live, Build(), store: true);
            Observed($"556-A6-TUPLE mode=M rows=[{J(miss.Rows)}] dTuples={th.Reads} {Counters.Now().Delta(before)}");
            miss.Rows.Should().Equal(2, 4);
            th.Reads.Should().Be(1);

            th.Tuples = [(3, "c"), (5, "e")];
            th.Reads = 0;
            before = Counters.Now();
            var hit = ExecLive(live, Build(), store: true);
            Observed($"556-A6-TUPLE mode=H rows=[{J(hit.Rows)}] dTuples={th.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(hit.Plan, miss.Plan)}");
            hit.Rows.Should().Equal(3, 5);
            th.Reads.Should().Be(1, "one tuple-collection read per call on the hit");

            th.Tuples = [(6, "f")];
            th.Reads = 0;
            before = Counters.Now();
            var lenChange = ExecLive(live, Build(), store: true);
            Observed($"556-A6-TUPLE mode=M-lenChange rows=[{J(lenChange.Rows)}] dTuples={th.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(lenChange.Plan, miss.Plan)}");
            lenChange.Rows.Should().Equal(6);
            th.Reads.Should().Be(1);

            th.Tuples = [(7, "g"), (8, "h")];
            th.Reads = 0;
            before = Counters.Now();
            var unc = ExecLive(live, Build(), store: false);
            Observed($"556-A6-TUPLE mode=U rows=[{J(unc.Rows)}] dTuples={th.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(unc.Plan, miss.Plan)}");
            unc.Rows.Should().Equal(7, 8);
            th.Reads.Should().Be(1);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a7: computed captures ----

    [Fact]
    public void A7_Computed_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> PlusConst(CountingHolder h) => x => x.Id > h.Value + 3;
        static Expression<Func<ProbeRow, bool>> NestedComputed(CountingHolder h) => x => x.Id > (h.Value + 2) * 2;
        static Expression<Func<ProbeRow, bool>> PlusOther(CountingHolder a, CountingHolder b) => x => x.Id > a.Value + b.Value;

        var h1 = new CountingHolder { Value = 5 };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Cmd(ctx, PlusConst(h1)));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A7 mode=M values=[{J(miss.Values!)}] dGetter={h1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([5], "the capture slot carries the raw capture; SQL applies +3");
        h1.Reads.Should().Be(1);

        var h2 = new CountingHolder { Value = 7 };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Cmd(ctx, PlusConst(h2)));
        Observed($"556-A7 mode=H values=[{J(hit.Values!)}] dGetter={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([7]);
        h2.Reads.Should().Be(1);

        var n1 = new CountingHolder { Value = 3 };
        n1.Reads = 0;
        before = Counters.Now();
        var nmiss = BindC(ctx, Cmd(ctx, NestedComputed(n1)));
        var nplan = BoundQueryInvocation<int>.GetPlan(nmiss);
        Observed($"556-A7-NESTED mode=M values=[{J(nmiss.Values!)}] dGetter={n1.Reads} {Counters.Now().Delta(before)}");
        nmiss.Values.Should().Equal([3]);
        n1.Reads.Should().Be(1);

        var n2 = new CountingHolder { Value = 4 };
        n2.Reads = 0;
        before = Counters.Now();
        var nhit = BindC(ctx, Cmd(ctx, NestedComputed(n2)));
        Observed($"556-A7-NESTED mode=H values=[{J(nhit.Values!)}] dGetter={n2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(nhit), nplan)}");
        nhit.Values.Should().Equal([4]);
        n2.Reads.Should().Be(1);

        // Two same-leaf captures under one computed node: duplicate capture
        // names make the layout unprovable, so nothing publishes and every
        // call takes the primary render with one read per source.
        var a1 = new CountingHolder { Value = 3 };
        var b1 = new CountingHolder { Value = 4 };
        a1.Reads = 0; b1.Reads = 0;
        before = Counters.Now();
        var pmiss = BindC(ctx, Cmd(ctx, PlusOther(a1, b1)));
        var pplan = BoundQueryInvocation<int>.GetPlan(pmiss);
        Observed($"556-A7-TWO mode=M values=[{J(pmiss.Values!)}] dA={a1.Reads} dB={b1.Reads} {Counters.Now().Delta(before)} binderNull={pplan!.ParamBinder is null}");
        pmiss.Values.Should().Equal([3, 4]);
        a1.Reads.Should().Be(1);
        b1.Reads.Should().Be(1);

        var a2 = new CountingHolder { Value = 10 };
        var b2 = new CountingHolder { Value = 20 };
        a2.Reads = 0; b2.Reads = 0;
        before = Counters.Now();
        var phit = BindC(ctx, Cmd(ctx, PlusOther(a2, b2)));
        Observed($"556-A7-TWO mode=M-repeat values=[{J(phit.Values!)}] dA={a2.Reads} dB={b2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(phit), pplan)}");
        phit.Values.Should().Equal([10, 20]);
        a2.Reads.Should().Be(1);
        b2.Reads.Should().Be(1);
    }

    // ---- a7 computed collection (round 2, 556-A7-COMPUTED-COLLECTION-REREAD) ----

    [Fact]
    public void A7_ComputedCollection_ToArray_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        static Expression<Func<ProbeRow, bool>> ToArrayCond(ListHolder h)
            => x => h.List.ToArray().Contains(x.Id);
        static Expression<Func<ProbeRow, bool>> CountCond(ListHolder h)
            => x => x.Id < h.List.Count;

        var h1 = new ListHolder { List = [10, 20] };
        h1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Cmd(ctx, ToArrayCond(h1)));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A7-COMPCOLL mode=M values=[{J(miss.Values!)}] dList={h1.Reads} {Counters.Now().Delta(before)} samePlanNA");
        miss.Values.Should().Equal([10, 20]);
        h1.Reads.Should().Be(1);

        var h2 = new ListHolder { List = [30, 40] };
        h2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Cmd(ctx, ToArrayCond(h2)));
        Observed($"556-A7-COMPCOLL mode=H values=[{J(hit.Values!)}] dList={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([30, 40], "the hit binds the current computed collection's elements in order");
        h2.Reads.Should().Be(1, "one list read per call: the shape-evaluated computed collection is reused at bind");

        var c1 = new ListHolder { List = [1, 2, 3] };
        c1.Reads = 0;
        before = Counters.Now();
        var cmiss = BindC(ctx, Cmd(ctx, CountCond(c1)));
        var cplan = BoundQueryInvocation<int>.GetPlan(cmiss);
        Observed($"556-A7-COMPCOLL-COUNT mode=M values=[{J(cmiss.Values!)}] dList={c1.Reads} {Counters.Now().Delta(before)}");
        cmiss.Values.Should().Equal([3]);
        c1.Reads.Should().Be(1);

        var c2 = new ListHolder { List = [1, 2, 3, 4, 5] };
        c2.Reads = 0;
        before = Counters.Now();
        var chit = BindC(ctx, Cmd(ctx, CountCond(c2)));
        Observed($"556-A7-COMPCOLL-COUNT mode=H values=[{J(chit.Values!)}] dList={c2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(chit), cplan)}");
        chit.Values.Should().Equal([5]);
        c2.Reads.Should().Be(1);
    }

    // ---- a8: CTE ----

    [Fact]
    public void A8_Cte_BinderLive()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        QueryCommand<int> Build(CountingHolder ih)
        {
            var body = ctx.From<ProbeRow>().Where(x => x.Id > ih.Value).Select(x => x.Id);
            return (QueryCommand<int>)ctx.With("recent556", body).From("recent556").Select(t => t["id"].AsInt);
        }

        var inner1 = new CountingHolder { Value = 15 };
        inner1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Build(inner1));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A8 mode=M values=[{J(miss.Values!)}] dInner={inner1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([15]);
        inner1.Reads.Should().Be(1);

        var inner2 = new CountingHolder { Value = 18 };
        inner2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Build(inner2));
        Observed($"556-A8 mode=H values=[{J(hit.Values!)}] dInner={inner2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([18], "the CTE-body slot binds the current value at its SQL position");
        inner2.Reads.Should().Be(1);

        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var h = new CountingHolder { Value = 15 };
            QueryCommand<int> LiveBuild()
            {
                var body = live.From<ProbeRow>().Where(x => x.Id > h.Value).Select(x => x.Id);
                return (QueryCommand<int>)live.With("recent556", body).From("recent556").Select(t => t["id"].AsInt);
            }
            h.Reads = 0;
            var m = ExecLive(live, LiveBuild(), store: true);
            var dM = h.Reads;
            h.Value = 18;
            h.Reads = 0;
            var hh = ExecLive(live, LiveBuild(), store: true);
            var dH = h.Reads;
            h.Value = 19;
            h.Reads = 0;
            var unc = ExecLive(live, LiveBuild(), store: false);
            Observed($"556-A8-LIVE mode=M rows=[{J(m.Rows)}] dInner={dM} mode=H rows=[{J(hh.Rows)}] dInner={dH} samePlan={ReferenceEquals(hh.Plan, m.Plan)} mode=U rows=[{J(unc.Rows)}] dInner={h.Reads} samePlanU={ReferenceEquals(unc.Plan, m.Plan)}");
            m.Rows.Should().Equal(16, 17, 18, 19, 20);
            hh.Rows.Should().Equal(19, 20);
            unc.Rows.Should().Equal(20);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a9 / OQ-556-4: raw override ----

    [Fact]
    public void A9_RawOverride_BinderLive()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        QueryCommand<int> Build(RawParams p)
        {
            var q = (QueryCommand<int>)ctx.From<ProbeRow>().Select(x => x.Id);
            q.WithSql("select id from probe556b2 where id > @Min order by id", p);
            return q;
        }

        var p1 = new RawParams { Min = 15 };
        p1.Reads = 0;
        var before = Counters.Now();
        var miss = BindC(ctx, Build(p1));
        var plan = BoundQueryInvocation<int>.GetPlan(miss);
        Observed($"556-A9 mode=M values=[{J(miss.Values!)}] dMin={p1.Reads} {Counters.Now().Delta(before)}");
        miss.Values.Should().Equal([15]);
        p1.Reads.Should().Be(1);

        var p2 = new RawParams { Min = 18 };
        p2.Reads = 0;
        before = Counters.Now();
        var hit = BindC(ctx, Build(p2));
        Observed($"556-A9 mode=H values=[{J(hit.Values!)}] dMin={p2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<int>.GetPlan(hit), plan)}");
        hit.Values.Should().Equal([18], "the current override wins over any seed");
        p2.Reads.Should().Be(1);

        var p3 = new RawParams { Min = 3 };
        p3.Reads = 0;
        before = Counters.Now();
        var uncValues = ValuesOf(ctx, Build(p3), store: false, out var uncPlan);
        Observed($"556-A9 mode=U values=[{J(uncValues)}] dMin={p3.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(uncPlan, plan)}");
        uncValues.Should().Equal([3]);
        p3.Reads.Should().Be(1);

        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var p = new RawParams { Min = 15 };
            QueryCommand<int> LiveBuild()
            {
                var q = (QueryCommand<int>)live.From<ProbeRow>().Select(x => x.Id);
                q.WithSql("select id from probe556b2 where id > @Min order by id", p);
                return q;
            }
            p.Reads = 0;
            var m = ExecLive(live, LiveBuild(), store: true);
            var dM = p.Reads;
            p.Min = 18;
            p.Reads = 0;
            var hh = ExecLive(live, LiveBuild(), store: true);
            Observed($"556-A9-LIVE mode=M rows=[{J(m.Rows)}] dMin={dM} mode=H rows=[{J(hh.Rows)}] dMin={p.Reads} samePlan={ReferenceEquals(hh.Plan, m.Plan)}");
            m.Rows.Should().Equal(16, 17, 18, 19, 20);
            hh.Rows.Should().Equal(19, 20);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- OQ-556-2: renderedShape (scalar IN in SELECT projection) ----

    [Fact]
    public void OQ2_RenderedShape_ProjectionIn_Binder()
    {
        using var ctx = new BinderTestContext();
        _ = ctx.From<ProbeRow>();
        ctx.PurgeQueryCache();
        QueryPlanner.ResetCounters();
        InvocationSlotBinder.ResetCounters();

        QueryCommand<bool> Build(ListHolder h)
            => (QueryCommand<bool>)ctx.From<ProbeRow>().Select(x => h.List.Contains(x.Id));

        var h1 = new ListHolder { List = [10, 20] };
        h1.Reads = 0;
        var before = Counters.Now();
        var cmd1 = Build(h1);
        var miss = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(cmd1, false, true, CancellationToken.None);
        var plan = BoundQueryInvocation<bool>.GetPlan(miss);
        Observed($"556-OQ2 mode=M values=[{J(miss.Values!)}] dList={h1.Reads} {Counters.Now().Delta(before)} unkeyed={cmd1.HasUnkeyedSqlShape} binderNull={plan!.ParamBinder is null} needsRefresh={plan.NeedsParamRefresh}");
        miss.Values.Should().Equal([10, 20]);
        h1.Reads.Should().Be(1);
        cmd1.HasUnkeyedSqlShape.Should().BeTrue("scalar IN outside the keyed predicate is the unkeyed rendered shape");

        var h2 = new ListHolder { List = [10, 20] };
        h2.Reads = 0;
        before = Counters.Now();
        var cmd2 = Build(h2);
        var repeat = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(cmd2, false, true, CancellationToken.None);
        Observed($"556-OQ2 mode=H values=[{J(repeat.Values!)}] dList={h2.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<bool>.GetPlan(repeat), plan)} unkeyed={cmd2.HasUnkeyedSqlShape}");
        repeat.Values.Should().Equal([10, 20]);
        h2.Reads.Should().Be(1, "exactly one render read per call; no second extraction after the render");

        var h3 = new ListHolder { List = [20, 30] };
        h3.Reads = 0;
        before = Counters.Now();
        var changed = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(Build(h3), false, true, CancellationToken.None);
        Observed($"556-OQ2 mode=H-changedValues values=[{J(changed.Values!)}] dList={h3.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<bool>.GetPlan(changed), plan)}");
        changed.Values.Should().Equal([20, 30], "same rendered layout, current values from this call's render");
        h3.Reads.Should().Be(1);

        var h4 = new ListHolder { List = [5] };
        h4.Reads = 0;
        before = Counters.Now();
        var shrink = (BoundQueryInvocation<bool>)ctx.GetPreparedQueryCommand(Build(h4), false, true, CancellationToken.None);
        Observed($"556-OQ2 mode=M-lenChange values=[{J(shrink.Values!)}] dList={h4.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(BoundQueryInvocation<bool>.GetPlan(shrink), plan)}");
        shrink.Values.Should().Equal([5]);
        h4.Reads.Should().Be(1);

        var h5 = new ListHolder { List = [10, 20] };
        h5.Reads = 0;
        before = Counters.Now();
        var uncValues = ValuesOf(ctx, Build(h5), store: false, out var uncPlan);
        Observed($"556-OQ2 mode=U values=[{J(uncValues)}] dList={h5.Reads} {Counters.Now().Delta(before)} samePlan={ReferenceEquals(uncPlan, plan)}");
        uncValues.Should().Equal([10, 20]);
        h5.Reads.Should().Be(1);
    }

    // ---- OQ-556-4: baked literal seeds ----

    [Fact]
    public void OQ4_BakedLiteral_Live()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            QueryCommand<int> Build() => (QueryCommand<int>)live.From<ProbeRow>()
                .Where(x => x.Id > 5).OrderBy(x => x.Id).Select(x => x.Id);

            var missEvents = new List<QueryIrDiagnostics.Observation>();
            DbPreparedQueryCommand<int>? missPlan;
            List<int> missRows;
            using (QueryIrDiagnostics.Observe(missEvents.Add))
            {
                var prep = live.GetPreparedQueryCommand(Build(), false, true, TestContext.Current.CancellationToken);
                missPlan = BoundQueryInvocation<int>.GetPlan(prep);
                missRows = live.ToList(prep, default(ReadOnlySpan<object?>));
            }

            var hitEvents = new List<QueryIrDiagnostics.Observation>();
            DbPreparedQueryCommand<int>? hitPlan;
            List<int> hitRows;
            using (QueryIrDiagnostics.Observe(hitEvents.Add))
            {
                var prep = live.GetPreparedQueryCommand(Build(), false, true, TestContext.Current.CancellationToken);
                hitPlan = BoundQueryInvocation<int>.GetPlan(prep);
                hitRows = live.ToList(prep, default(ReadOnlySpan<object?>));
            }

            Observed($"556-OQ4-BAKED mode=M rows=[{J(missRows)}] decoded={DecodedCount(missEvents)} binderNull={missPlan!.ParamBinder is null} needsRefresh={missPlan.NeedsParamRefresh} mode=H rows=[{J(hitRows)}] decoded={DecodedCount(hitEvents)} samePlan={ReferenceEquals(hitPlan, missPlan)} binderNullAfter={missPlan.ParamBinder is null}");
            missRows.Should().Equal(6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20);
            hitRows.Should().Equal(missRows);
            missPlan.NeedsParamRefresh.Should().BeFalse("a literal bound is genuinely stable: no refresh, no binder");
            missPlan.ParamBinder.Should().BeNull();
            DecodedCount(hitEvents).Should().Be(0, "an ordinary baked hit renders no SQL");
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a10: BatchBuilder.Execute incl batch IN ----

    [Fact]
    public void A10_BatchExecute_Live()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var a = new CountingHolder { Value = 10 };
            var b = new CountingHolder { Value = 20 };
            var ids = new ListHolder { List = [1, 2, 99] };

            BatchBuilder BuildBatch() => live.CreateBatchBuilder()
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == a.Value).Select(x => x.Id))
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == b.Value).Select(x => x.Id))
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => ids.List.Contains(x.Id)).OrderBy(x => x.Id).Select(x => x.Id));

            a.Reads = 0; b.Reads = 0; ids.Reads = 0;
            var r1 = BuildBatch().Execute();
            var s1 = r1.Read<int>(); var s2 = r1.Read<int>(); var s3 = r1.Read<int>();
            Observed($"556-A10 mode=U exec1 sets=[{J(s1)}]/[{J(s2)}]/[{J(s3)}] dA={a.Reads} dB={b.Reads} dIds={ids.Reads} resultSetCount={r1.ResultSetCount}");
            s1.Should().Equal(10);
            s2.Should().Equal(20);
            s3.Should().Equal(1, 2);
            a.Reads.Should().Be(1);
            b.Reads.Should().Be(1);
            ids.Reads.Should().Be(1);

            a.Value = 11; b.Value = 19;
            ids.List = [3, 4];
            a.Reads = 0; b.Reads = 0; ids.Reads = 0;
            var r2 = BuildBatch().Execute();
            var t1 = r2.Read<int>(); var t2 = r2.Read<int>(); var t3 = r2.Read<int>();
            Observed($"556-A10 mode=U exec2 sets=[{J(t1)}]/[{J(t2)}]/[{J(t3)}] dA={a.Reads} dB={b.Reads} dIds={ids.Reads} resultSetCount={r2.ResultSetCount}");
            t1.Should().Equal(new[] { 11 }, "each element binds its own current value on re-execution");
            t2.Should().Equal(19);
            t3.Should().Equal(new[] { 3, 4 }, "the IN step follows the current list, including its new length");
            a.Reads.Should().Be(1);
            b.Reads.Should().Be(1);
            ids.Reads.Should().Be(1);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a10 reuse (corrective round 1, 556-A10-STALE-IN-REUSE) ----

    [Fact]
    public void A10_BatchExecuteBuilderReuse_Live()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var ids = new ListHolder { List = [1, 2] };
            var batch = live.CreateBatchBuilder()
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => ids.List.Contains(x.Id)).OrderBy(x => x.Id).Select(x => x.Id));

            ids.Reads = 0;
            var r1 = batch.Execute();
            var s1 = r1.Read<int>();
            var d1 = ids.Reads;

            ids.List = [3, 4];
            ids.Reads = 0;
            var r2 = batch.Execute();
            var s2 = r2.Read<int>();
            var d2 = ids.Reads;
            Observed($"556-A10-REUSE exec1 sets=[{J(s1)}] dIds={d1} exec2 sets=[{J(s2)}] dIds={d2}");
            s1.Should().Equal(1, 2);
            s2.Should().Equal(new[] { 3, 4 }, "the second Execute of the same builder binds the current list, not the first call's");
            d2.Should().BeGreaterThan(0, "the second call re-reads its own current collection");
            d1.Should().Be(1);
            d2.Should().Be(1);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a11: PreparedBatch (non-deferred contract; deferred is PG-only, OQ-556-5) ----

    [Fact]
    public void A11_PreparedBatch_Live()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var cap = new CountingHolder { Value = 10 };
            var cap2 = new CountingHolder { Value = 20 };

            cap.Reads = 0; cap2.Reads = 0;
            var prepared = live.CreateBatchBuilder()
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == cap.Value).Select(x => x.Id))
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Id))
                .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == cap2.Value && x.Id == SqlFunctions.Parameter<int>(1)).Select(x => x.Id))
                .Prepare();
            var dCapPrepare = cap.Reads;
            var dCap2Prepare = cap2.Reads;
            Observed($"556-A11 mode=M-prepare dCap={dCapPrepare} dCap2={dCap2Prepare}");
            dCapPrepare.Should().Be(1, "captures are evaluated once, at preparation");
            dCap2Prepare.Should().Be(1);

            cap.Reads = 0; cap2.Reads = 0;
            var r1 = prepared.Execute(5, 20);
            var a1 = r1.Read<int>(); var a2 = r1.Read<int>(); var a3 = r1.Read<int>();
            Observed($"556-A11 mode=H exec1 sets=[{J(a1)}]/[{J(a2)}]/[{J(a3)}] dCap={cap.Reads} dCap2={cap2.Reads}");
            a1.Should().Equal(10);
            a2.Should().Equal(new[] { 5 }, "runtime @norm_p0 binds the current execution value per element");
            a3.Should().Equal(20);
            cap.Reads.Should().Be(0, "a fixed capture is not re-read on repeated execution");
            cap2.Reads.Should().Be(0);

            cap.Value = 11; cap2.Value = 21;
            cap.Reads = 0; cap2.Reads = 0;
            var r2 = prepared.Execute(6, 20);
            var b1 = r2.Read<int>(); var b2 = r2.Read<int>(); var b3 = r2.Read<int>();
            Observed($"556-A11 mode=H exec2 sets=[{J(b1)}]/[{J(b2)}]/[{J(b3)}] dCap={cap.Reads} dCap2={cap2.Reads}");
            b1.Should().Equal(new[] { 10 }, "the prepared capture stays frozen at its preparation value");
            b2.Should().Equal(new[] { 6 }, "the runtime slot follows the current execution");
            b3.Should().Equal(new[] { 20 }, "frozen capture 20 and runtime @norm_p1=20 agree in this element");
            cap.Reads.Should().Be(0);
            cap2.Reads.Should().Be(0);

            var r3 = prepared.Execute(7, 21);
            var c1 = r3.Read<int>(); var c2 = r3.Read<int>(); var c3 = r3.Read<int>();
            Observed($"556-A11 mode=H exec3 sets=[{J(c1)}]/[{J(c2)}]/[{J(c3)}] dCap={cap.Reads} dCap2={cap2.Reads}");
            c2.Should().Equal(7);
            c3.Should().BeEmpty("runtime @norm_p1=21 no longer matches frozen capture 20: positions stay distinct");
        }
        finally { live.Dispose(); DeleteDb(path); }
    }

    // ---- a12: batch update/delete ----

    [Fact]
    public void A12_BatchUpdateDelete_Live()
    {
        var live = CreateSeeded(out var path);
        try
        {
            live.PurgeQueryCache();
            var setVal = new CountingHolder { Value = 111 };
            var updId = new CountingHolder { Value = 3 };
            var delId = new CountingHolder { Value = 4 };

            BatchResult RunBatch()
                => live.CreateBatchBuilder()
                    .Update(live.CreateUpdateBuilder<ProbeRow>().Set(x => x.Val, setVal.Value).Where(x => x.Id == updId.Value))
                    .Delete(live.CreateDeleteBuilder<ProbeRow>().Where(x => x.Id == delId.Value))
                    .AddQuery((QueryCommand<int>)live.From<ProbeRow>().Where(x => x.Id == updId.Value).Select(x => x.Val))
                    .Execute();

            setVal.Reads = 0; updId.Reads = 0; delId.Reads = 0;
            var r1 = RunBatch();
            var v1 = r1.Read<int>();
            Observed($"556-A12 mode=U exec1 updVal=[{J(v1)}] dSet={setVal.Reads} dUpdId={updId.Reads} dDelId={delId.Reads}");
            v1.Should().Equal(111);
            setVal.Reads.Should().Be(1);
            updId.Reads.Should().Be(2, "updId is read once by the update step and once by the read-back step");
            delId.Reads.Should().Be(1);
            live.From<ProbeRow>().Where(x => x.Id == 4).Select(x => x.Id).ToList().Should().BeEmpty("the delete step removed its current row");

            setVal.Value = 222; updId.Value = 5; delId.Value = 6;
            setVal.Reads = 0; updId.Reads = 0; delId.Reads = 0;
            var r2 = RunBatch();
            var v2 = r2.Read<int>();
            Observed($"556-A12 mode=U exec2 updVal=[{J(v2)}] dSet={setVal.Reads} dUpdId={updId.Reads} dDelId={delId.Reads}");
            v2.Should().Equal(222);
            live.From<ProbeRow>().Where(x => x.Id == 3).Select(x => x.Val).ToList().Should().Equal(new[] { 111 },
                "the first update's row keeps its value: the second execution touched only its own current row");
            live.From<ProbeRow>().Where(x => x.Id == 6).Select(x => x.Id).ToList().Should().BeEmpty();
            live.From<ProbeRow>().Where(x => x.Id == 4 || x.Id == 5).OrderBy(x => x.Id).Select(x => x.Id).ToList()
                .Should().Equal(5);
        }
        finally { live.Dispose(); DeleteDb(path); }
    }
}
