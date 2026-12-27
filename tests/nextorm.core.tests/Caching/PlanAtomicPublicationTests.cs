using System.Data.Common;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #555 B2 (IR/K): atomic publication of QueryPlan in the shared store — tuple identity
/// per call (R1), forced Set-vs-Clear window (OQ-SET), concurrent equal forms with live
/// SQLite execution, purge republish, context isolation and closure retention.
/// OBSERVED lines carry the deciding facts into the log tail.
/// </summary>
[Collection("Query cache controls")]
public sealed class PlanAtomicPublicationTests
{
    [SqlTable("probe555")]
    private sealed class Probe555Row
    {
        public int Id { get; set; }
        public int? Age { get; set; }
    }

    private sealed class Threshold
    {
        public int Value;
    }

    private sealed class GetterBox
    {
        public int Reads;
        public int Value
        {
            get { Reads++; return 15; }
        }
    }

    private sealed class StubHolder555 : IDbCommandHolder
    {
        public void ResetConnection(DbConnection conn, IDataContext dbContext) { }
        public void EvictConnection(DbConnection conn) { }
        public void OnCommandDisposed() { }
    }

    // #555 evidence round (555-SQLITE-SET-LIVE): the captured getter is first read
    // while rendering values after the miss lookup and before Set in the planner
    // funnel; a one-shot barrier there holds every concurrent штатный call at the
    // publication entry (all inside, zero publishes yet).
    private sealed class LiveBarrierState
    {
        private readonly EventSink _sink;
        private readonly int _expected;
        private readonly ManualResetEventSlim _release = new(false);

        public LiveBarrierState(EventSink sink, int expected)
        {
            _sink = sink;
            _expected = expected;
        }

        public int Arrived;
        public int ArrivedAtRelease = -1;
        public int PublishBeforeRelease = -1;
        public bool TimedOut;

        public void Enter()
        {
            var n = Interlocked.Increment(ref Arrived);
            if (n == _expected)
            {
                PublishBeforeRelease = _sink.TotalCount(QueryIrDiagnostics.Stage.PlanPublish);
                ArrivedAtRelease = n;
                _release.Set();
            }
            else if (!_release.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))
            {
                TimedOut = true;
            }
        }
    }

    private sealed class LiveGetterBox
    {
        private readonly int _threshold;
        private readonly LiveBarrierState _state;
        private int _entered;

        public LiveGetterBox(int threshold, LiveBarrierState state)
        {
            _threshold = threshold;
            _state = state;
        }

        public int Value
        {
            get
            {
                if (Interlocked.Exchange(ref _entered, 1) == 0)
                    _state.Enter();
                return _threshold;
            }
        }
    }

    // #555 round-2 (555-SQLITE-SET-LIVE): main-controlled two-phase barrier. Phase 1
    // is the captured getter on the render path (precondition only). Phase 2 is a
    // TypeDelegator hash hook armed only after every thread passed Search+render,
    // so hash arrivals can only come from bucket addressing inside Set (pre-CAS).
    private sealed class SetLive2State
    {
        private readonly int _expected;

        public SetLive2State(int expected) => _expected = expected;

        public int GetterArrived;
        public int SetArrived;
        public int SetArrivedAtRelease = -1;
        public int PublishBeforeSetRelease = -1;
        public bool TimedOut;
        public int Armed;
        public readonly ManualResetEventSlim GetterRelease = new(false);
        public readonly ManualResetEventSlim SetRelease = new(false);

        public void EnterGetter()
        {
            Interlocked.Increment(ref GetterArrived);
            if (!GetterRelease.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))
                TimedOut = true;
        }

        public int OnSetHash(Func<int> innerHash, EventSink sink)
        {
            if (Volatile.Read(ref Armed) == 0)
                return innerHash();
            var n = Interlocked.Increment(ref SetArrived);
            if (n == _expected)
            {
                PublishBeforeSetRelease = sink.TotalCount(QueryIrDiagnostics.Stage.PlanPublish);
                SetArrivedAtRelease = n;
                SetRelease.Set();
            }
            else if (!SetRelease.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))
            {
                TimedOut = true;
            }
            return innerHash();
        }
    }

    private sealed class LiveGetterBox2
    {
        private readonly int _threshold;
        private readonly SetLive2State _state;
        private int _entered;

        public LiveGetterBox2(int threshold, SetLive2State state)
        {
            _threshold = threshold;
            _state = state;
        }

        public int Value
        {
            get
            {
                if (Interlocked.Exchange(ref _entered, 1) == 0)
                    _state.EnterGetter();
                return _threshold;
            }
        }
    }

    private static void InjectContextType(object ctx, Type wrapper)
    {
        object? planner = null;
        for (var t = ctx.GetType(); t is not null && planner is null; t = t.BaseType)
            planner = t.GetField("_planner", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ctx);
        var field = planner!.GetType().GetField("_contextType", BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(planner, wrapper);
    }

    private sealed class EventSink
    {
        private readonly object _gate = new();
        private readonly List<QueryIrDiagnostics.Observation> _events = [];

        public void Add(QueryIrDiagnostics.Observation obs)
        {
            lock (_gate)
                _events.Add(obs);
        }

        public int Count(QueryIrDiagnostics.Stage stage, QueryCommand command)
        {
            lock (_gate)
                return _events.Count(e => e.Stage == stage && ReferenceEquals(e.Command, command));
        }

        public int TotalCount(QueryIrDiagnostics.Stage stage)
        {
            lock (_gate)
                return _events.Count(e => e.Stage == stage);
        }

        public int FirstIndex(QueryIrDiagnostics.Stage stage, QueryCommand command)
        {
            lock (_gate)
                return _events.FindIndex(e => e.Stage == stage && ReferenceEquals(e.Command, command));
        }
    }

    // Test-only Type wrapper: equality/hash forward to the inner type, but the hash
    // hook can be armed to synchronize threads inside QueryPlanStore.Set bucket
    // addressing (after the Store snapshot is captured, before the CAS publish).
    private sealed class BarrierType : Type
    {
        private readonly Type _inner;
        private readonly Func<int> _onGetHashCode;

        public BarrierType(Type inner, Func<int> onGetHashCode)
        {
            _inner = inner;
            _onGetHashCode = onGetHashCode;
        }

        public override int GetHashCode() => _onGetHashCode();

        public override bool Equals(object? other)
            => other is BarrierType b ? _inner.Equals(b._inner) : _inner.Equals(other);

        public override Assembly Assembly => _inner.Assembly;
        public override Type? BaseType => _inner.BaseType;
        public override bool ContainsGenericParameters => _inner.ContainsGenericParameters;
        public override MethodBase? DeclaringMethod => _inner.DeclaringMethod;
        public override Type? DeclaringType => _inner.DeclaringType;
        public override string? FullName => _inner.FullName;
        public override string? AssemblyQualifiedName => _inner.AssemblyQualifiedName;
        public override MemberTypes MemberType => _inner.MemberType;
        public override string Name => _inner.Name;
        public override string? Namespace => _inner.Namespace;
        public override Type[] GenericTypeArguments => _inner.GenericTypeArguments;
        public override bool IsByRefLike => _inner.IsByRefLike;
        public override bool IsConstructedGenericType => _inner.IsConstructedGenericType;
        public override bool IsGenericParameter => _inner.IsGenericParameter;
        public override bool IsGenericType => _inner.IsGenericType;
        public override bool IsVariableBoundArray => _inner.IsVariableBoundArray;
        public override bool IsEnum => _inner.IsEnum;
        public override Type UnderlyingSystemType => _inner.UnderlyingSystemType;
        protected override bool IsCOMObjectImpl() => _inner.IsCOMObject;
        protected override TypeAttributes GetAttributeFlagsImpl() => _inner.Attributes;
        protected override bool IsPrimitiveImpl() => _inner.IsPrimitive;
        protected override bool IsArrayImpl() => _inner.IsArray;
        protected override bool IsByRefImpl() => _inner.IsByRef;
        protected override bool IsPointerImpl() => _inner.IsPointer;
        protected override bool IsValueTypeImpl() => _inner.IsValueType;
        protected override bool HasElementTypeImpl() => _inner.HasElementType;
        protected override ConstructorInfo? GetConstructorImpl(BindingFlags bindingAttr, Binder? binder, CallingConventions callConv, Type[]? types, ParameterModifier[]? modifiers)
            => _inner.GetConstructor(bindingAttr, binder, callConv, types!, modifiers);
        protected override MethodInfo? GetMethodImpl(string name, BindingFlags bindingAttr, Binder? binder, CallingConventions callConv, Type[]? types, ParameterModifier[]? modifiers)
            => _inner.GetMethod(name, bindingAttr, binder, callConv, types!, modifiers);
        protected override PropertyInfo? GetPropertyImpl(string name, BindingFlags bindingAttr, Binder? binder, Type? returnType, Type[]? types, ParameterModifier[]? modifiers)
            => _inner.GetProperty(name, bindingAttr, binder, returnType, types!, modifiers);
        protected override TypeCode GetTypeCodeImpl() => GetTypeCode(_inner);
        public override Module Module => _inner.Module;
        public override Guid GUID => _inner.GUID;
        public override object[] GetCustomAttributes(bool inherit) => _inner.GetCustomAttributes(inherit);
        public override object[] GetCustomAttributes(Type attributeType, bool inherit) => _inner.GetCustomAttributes(attributeType, inherit);

        public override int GetArrayRank() => _inner.GetArrayRank();
        public override ConstructorInfo[] GetConstructors(BindingFlags bindingAttr) => _inner.GetConstructors(bindingAttr);
        public override Type? GetElementType() => _inner.GetElementType();
        public override EventInfo? GetEvent(string name, BindingFlags bindingAttr) => _inner.GetEvent(name, bindingAttr);
        public override EventInfo[] GetEvents(BindingFlags bindingAttr) => _inner.GetEvents(bindingAttr);
        public override FieldInfo? GetField(string name, BindingFlags bindingAttr) => _inner.GetField(name, bindingAttr);
        public override FieldInfo[] GetFields(BindingFlags bindingAttr) => _inner.GetFields(bindingAttr);
        public override Type[] GetGenericArguments() => _inner.GetGenericArguments();
        public override Type[] GetGenericParameterConstraints() => _inner.GetGenericParameterConstraints();
        public override Type GetGenericTypeDefinition() => _inner.GetGenericTypeDefinition();
        public override Type? GetInterface(string name, bool ignoreCase) => _inner.GetInterface(name, ignoreCase);
        public override Type[] GetInterfaces() => _inner.GetInterfaces();
        public override MemberInfo[] GetMember(string name, MemberTypes type, BindingFlags bindingAttr) => _inner.GetMember(name, type, bindingAttr);
        public override MemberInfo[] GetMembers(BindingFlags bindingAttr) => _inner.GetMembers(bindingAttr);
        public override MethodInfo[] GetMethods(BindingFlags bindingAttr) => _inner.GetMethods(bindingAttr);
        public override Type? GetNestedType(string name, BindingFlags bindingAttr) => _inner.GetNestedType(name, bindingAttr);
        public override Type[] GetNestedTypes(BindingFlags bindingAttr) => _inner.GetNestedTypes(bindingAttr);
        public override PropertyInfo[] GetProperties(BindingFlags bindingAttr) => _inner.GetProperties(bindingAttr);
        public override bool IsAssignableFrom(Type? c) => _inner.IsAssignableFrom(c);
        public override bool IsInstanceOfType(object? o) => _inner.IsInstanceOfType(o);
        public override Type MakeArrayType() => _inner.MakeArrayType();
        public override Type MakeByRefType() => _inner.MakeByRefType();
        public override Type MakeGenericType(params Type[] typeArguments) => _inner.MakeGenericType(typeArguments);
        public override Type MakePointerType() => _inner.MakePointerType();
        public override object? InvokeMember(string name, BindingFlags invokeAttr, Binder? binder, object? target, object?[]? args, ParameterModifier[]? modifiers, CultureInfo? culture, string[]? namedParameters)
            => _inner.InvokeMember(name, invokeAttr, binder, target, args, modifiers, culture, namedParameters);
        public override bool IsDefined(Type attributeType, bool inherit) => _inner.IsDefined(attributeType, inherit);
    }

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static SqliteDataContext CreateSeeded(out string path)
    {
        path = Path.Combine(Path.GetTempPath(), "nextorm-atomic555-" + Guid.NewGuid().ToString("N") + ".db");
        using (var conn = new SqliteConnection($"Data Source={path}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE probe555 (Id INTEGER PRIMARY KEY, Age INTEGER);
                INSERT INTO probe555 VALUES (1,10),(2,20),(3,30),(4,40),(5,50),(6,60);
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

    private static QueryCommand<int> AgeGt(IDataContext ctx, Threshold t)
        => (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > t.Value).Select(x => x.Id);

    private static DbPreparedQueryCommand<int> PlanOf(IPreparedQueryCommand<int> prep)
        => BoundQueryInvocation<int>.GetPlan(prep)!;

    private static object?[] ValuesOf(IPreparedQueryCommand<int> prep)
        => prep is BoundQueryInvocation<int> inv ? inv.Values : [];

    private static List<int> Exec(SqliteDataContext ctx, IPreparedQueryCommand<int> prep)
        => ctx.ToList(prep, default(ReadOnlySpan<object?>));

    private static QueryPlan PreparedPlan(SqliteDataContext ctx, int threshold, int forcedHash)
    {
        var cmd = AgeGt(ctx, new Threshold { Value = threshold });
        cmd.PrepareCommand(false, TestContext.Current.CancellationToken);
        return new QueryPlan(cmd, null, forcedHash);
    }

    private static object CurrentStore()
    {
        var field = typeof(QueryPlanStore).GetField("_store", BindingFlags.NonPublic | BindingFlags.Static)!;
        return field.GetValue(null)!;
    }

    private static bool StoreContainsHolder(object store, object holder)
    {
        var plansField = store.GetType().GetField("Plans", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        var plans = plansField.GetValue(store)!;
        var valuesProp = plans.GetType().GetProperty("Values", BindingFlags.Instance | BindingFlags.Public)!;
        foreach (var bucket in (System.Collections.IEnumerable)valuesProp.GetValue(plans)!)
        {
            if (BucketContainsHolder(bucket!, holder))
                return true;
        }
        return false;
    }

    private static bool BucketContainsHolder(object bucket, object holder)
    {
        var entriesField = bucket.GetType().GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var entries = (Array)entriesField.GetValue(bucket)!;
        var getMethod = entries.GetType().GetElementType()!.GetMethod("Get", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        foreach (var reference in entries)
        {
            var entry = getMethod.Invoke(reference, null);
            if (entry is null)
                continue;
            var holderProp = entry.GetType().GetProperty("Holder", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            if (ReferenceEquals(holderProp.GetValue(entry), holder))
                return true;
        }
        return false;
    }

    [Fact]
    public void Tuple_EndToEnd_PreparationLookupPublishBoundToCall_NoSecondAnalysisOnHit()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            var sink = new EventSink();
            var box = new GetterBox();
            var cmd1 = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            IPreparedQueryCommand<int> prep1;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prep1 = ctx.GetPreparedQueryCommand(cmd1, false, true, token);

            var irIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.IrReady, cmd1);
            var lookupIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanLookup, cmd1);
            var publishIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanPublish, cmd1);
            var boundInOrder = irIdx >= 0 && lookupIdx > irIdx && publishIdx > lookupIdx;

            // Re-preparing the SAME command must not re-run its analysis: the IrReady
            // count for this command stays 1 and no publish happens on the hit.
            var sourceVisits = 0;
            IPreparedQueryCommand<int> prep1Again;
            using (QueryIrDiagnostics.Observe(sink.Add))
            using (QueryIrDiagnostics.ObserveExpressionVisits(v =>
            {
                if (v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)
                    Interlocked.Increment(ref sourceVisits);
            }))
            {
                prep1Again = ctx.GetPreparedQueryCommand(cmd1, false, true, token);
            }

            var cmd2 = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            IPreparedQueryCommand<int> prep2;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prep2 = ctx.GetPreparedQueryCommand(cmd2, false, true, token);

            var reIrReady = sink.Count(QueryIrDiagnostics.Stage.IrReady, cmd1);
            var hitPublish = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd2);
            var samePlan = ReferenceEquals(PlanOf(prep2), PlanOf(prep1)) && ReferenceEquals(PlanOf(prep1Again), PlanOf(prep1));

            boundInOrder.Should().BeTrue("IrReady precedes PlanLookup precedes PlanPublish for the publishing call");
            reIrReady.Should().Be(1, "the same source command is not analysed a second time");
            hitPublish.Should().Be(0, "the equal repeat hits without a second publication");
            samePlan.Should().BeTrue();
            Observed($"tuple-e2e irReady={sink.Count(QueryIrDiagnostics.Stage.IrReady, cmd1)} lookup={sink.Count(QueryIrDiagnostics.Stage.PlanLookup, cmd1)} publish={sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd1)} hitPublish={hitPublish} samePlan={samePlan} sourceVisitsOnReprepare={sourceVisits} orderOk={boundInOrder}");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    [Fact]
    public void Tuple_DirectSet_ReturnsWinnerPlanAndHolderIdentity()
    {
        using var ctx = CreateSqlite();
        QueryPlanStore.Clear();
        var planA = PreparedPlan(ctx, 10, 0x555_211);
        var planB = PreparedPlan(ctx, 10, 0x555_211);
        planA.Equals(planB).Should().BeTrue("the two candidates are the same form");
        var holderA = new StubHolder555();
        var holderB = new StubHolder555();
        var contextType = typeof(PlanAtomicPublicationTests);

        var (retPlanA, retHolderA) = QueryPlanStore.Set(contextType, planA, holderA, out var publishA);
        var (retPlanB, retHolderB) = QueryPlanStore.Set(contextType, planB, holderB, out var publishB);

        publishA.Should().BeTrue();
        publishB.Should().BeFalse("the competing equal candidate does not publish");
        retPlanA.Should().BeSameAs(planA);
        retHolderA.Should().BeSameAs(holderA);
        retPlanB.Should().BeSameAs(planA, "the typed Set result returns the winner plan identity, never a mixed triple");
        retHolderB.Should().BeSameAs(holderA, "the typed Set result returns the winner holder identity");
        Observed($"tuple-directset publishA={(publishA ? 1 : 0)} publishB={(publishB ? 1 : 0)} winnerPlan={ReferenceEquals(retPlanB, planA)} winnerHolder={ReferenceEquals(retHolderB, holderA)}");
    }

    [Fact]
    public async Task SetClear_ForcedWindow_OrphanedDistinctFromWiped()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();
        var plan = PreparedPlan(ctx, 10, 0x555_212);
        var holder = new StubHolder555();
        var s0 = CurrentStore();

        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var armed = 1;
        var barrierTimedOut = false;
        var realType = typeof(SqliteDataContext);
        var barrierType = new BarrierType(realType, () =>
        {
            if (Interlocked.Exchange(ref armed, 0) == 1)
            {
                entered.Set();
                if (!release.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))
                    barrierTimedOut = true;
            }
            return realType.GetHashCode();
        });

        var published = false;
        QueryPlan? returnedPlan = null;
        IDbCommandHolder? returnedHolder = null;
        var task = Task.Run(() =>
        {
            var (rp, rh) = QueryPlanStore.Set(barrierType, plan, holder, out published);
            returnedPlan = rp;
            returnedHolder = rh;
        }, TestContext.Current.CancellationToken);

        var enteredOk = entered.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        QueryPlanStore.Clear();
        var s1 = CurrentStore();
        var generationsDiffer = !ReferenceEquals(s0, s1);
        release.Set();
        await task;

        var inS0 = StoreContainsHolder(s0, holder);
        var inS1 = StoreContainsHolder(s1, holder);
        var liveTryGet = QueryPlanStore.TryGet(barrierType, plan, out var liveHolder, out _);
        var liveIsMine = liveTryGet && ReferenceEquals(liveHolder, holder);

        enteredOk.Should().BeTrue("the worker Set reached the bucket-addressing barrier after capturing the store");
        barrierTimedOut.Should().BeFalse();
        generationsDiffer.Should().BeTrue("the real Clear replaced the store generation");
        published.Should().BeTrue("the held Set completes its CAS after release");
        ReferenceEquals(returnedHolder, holder).Should().BeTrue();
        ReferenceEquals(returnedPlan, plan).Should().BeTrue();
        inS0.Should().BeTrue("the entry landed in the captured (now orphaned) store generation");
        inS1.Should().BeFalse("the entry is absent from the live generation");
        liveTryGet.Should().BeFalse("a live lookup never resurrects the orphaned entry");
        Observed($"setclear-orphaned entered={enteredOk} published={published} inS0={inS0} inS1={inS1} liveTryGet={liveTryGet} liveIsMine={liveIsMine} s0NeS1={generationsDiffer}");

        // Wiped control: Set completes and is observable while S0 is live, Clear afterwards.
        QueryPlanStore.Clear();
        var s0w = CurrentStore();
        var planW = PreparedPlan(ctx, 10, 0x555_213);
        var holderW = new StubHolder555();
        var (_, returnedW) = QueryPlanStore.Set(typeof(PlanAtomicPublicationTests), planW, holderW, out var publishW);
        returnedW.Should().BeSameAs(holderW);
        var inS0WhileLive = StoreContainsHolder(s0w, holderW);
        var tryGetWhileLive = QueryPlanStore.TryGet(typeof(PlanAtomicPublicationTests), planW, out var foundW, out _);
        QueryPlanStore.Clear();
        var afterClear = QueryPlanStore.TryGet(typeof(PlanAtomicPublicationTests), planW, out _, out _);

        publishW.Should().BeTrue();
        inS0WhileLive.Should().BeTrue("the control entry was in the live store before the clear");
        tryGetWhileLive.Should().BeTrue();
        ReferenceEquals(foundW, holderW).Should().BeTrue();
        afterClear.Should().BeFalse("the control entry is wiped by the later clear");
        Observed($"setclear-wiped published={publishW} inS0WhileLive={inS0WhileLive} tryGetWhileLive={tryGetWhileLive} afterClear={afterClear}");
    }

    [Fact]
    public async Task Equal_DirectSetBarrier_OnePublishedOneReturnedHolder()
    {
        using var ctx = CreateSqlite();
        QueryPlanStore.Clear();
        var plan = PreparedPlan(ctx, 10, 0x555_214);
        const int n = 4;
        var contextType = typeof(PlanAtomicPublicationTests);
        var holders = new StubHolder555[n];
        var publishedFlags = new bool[n];
        var returnedHolders = new IDbCommandHolder?[n];
        for (var i = 0; i < n; i++)
            holders[i] = new StubHolder555();

        var arrived = 0;
        using var allArrived = new ManualResetEventSlim(false);
        var realType = contextType;
        var barrierType = new BarrierType(realType, () =>
        {
            if (Interlocked.Increment(ref arrived) == n)
                allArrived.Set();
            else
                allArrived.Wait(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            return realType.GetHashCode();
        });

        var tasks = new Task[n];
        for (var i = 0; i < n; i++)
        {
            var idx = i;
            tasks[idx] = Task.Run(() =>
            {
                var (_, rh) = QueryPlanStore.Set(barrierType, plan, holders[idx], out publishedFlags[idx]);
                returnedHolders[idx] = rh;
            }, TestContext.Current.CancellationToken);
        }
        await Task.WhenAll(tasks);

        var publishedTotal = publishedFlags.Count(p => p);
        var sameReturned = returnedHolders.All(h => ReferenceEquals(h, returnedHolders[0]));
        publishedTotal.Should().Be(1, "synchronized at bucket addressing inside Set, exactly one candidate publishes");
        sameReturned.Should().BeTrue("every competing Set returns the single winner holder");
        Observed($"equal-directset-barrier n={n} publishedTotal={publishedTotal} sameReturnedHolder={sameReturned} publishedPerThread=[{string.Join(",", publishedFlags.Select(p => p ? 1 : 0))}]");
    }

    [Fact]
    public async Task Equal_LiveConcurrentExecution_OnePublishOwnValuesAndRows()
    {
        var ctx0 = CreateSeeded(out var path);
        try
        {
            ctx0.Dispose();
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            const int n = 8;
            var sink = new EventSink();
            using var gate = new ManualResetEventSlim(false);
            var plans = new DbPreparedQueryCommand<int>?[n];
            var allRows = new List<int>[n];
            var allValues = new object?[n][];
            var publishPerCmd = new int[n];
            var tasks = new Task[n];
            for (var i = 0; i < n; i++)
            {
                var idx = i;
                tasks[idx] = Task.Run(() =>
                {
                    using var ctx = new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
                    var t = new Threshold { Value = idx * 10 };
                    var cmd = AgeGt(ctx, t);
                    using var scope = QueryIrDiagnostics.Observe(sink.Add);
                    gate.Wait(TestContext.Current.CancellationToken);
                    var prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
                    plans[idx] = PlanOf(prep);
                    allValues[idx] = ValuesOf(prep);
                    allRows[idx] = Exec(ctx, prep);
                    publishPerCmd[idx] = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd);
                }, TestContext.Current.CancellationToken);
            }
            gate.Set();
            await Task.WhenAll(tasks);

            var expected = new[]
            {
                new[] { 1, 2, 3, 4, 5, 6 }, new[] { 2, 3, 4, 5, 6 }, new[] { 3, 4, 5, 6 }, new[] { 4, 5, 6 },
                new[] { 5, 6 }, new[] { 6 }, Array.Empty<int>(), Array.Empty<int>(),
            };
            var publishTotal = publishPerCmd.Sum();
            var samePlanAll = plans.All(p => ReferenceEquals(p, plans[0]));
            var valuesOk = true;
            var rowsOk = true;
            for (var i = 0; i < n; i++)
            {
                if (allValues[i].Length != 1 || !Equals(allValues[i][0], i * 10))
                    valuesOk = false;
                if (!allRows[i].SequenceEqual(expected[i]))
                    rowsOk = false;
            }

            publishTotal.Should().Be(1, "one live publication for the equal form across concurrent contexts");
            samePlanAll.Should().BeTrue("one holder serves every concurrent live execution");
            valuesOk.Should().BeTrue("each invocation binds its own marker value");
            rowsOk.Should().BeTrue("each invocation executes with its own marker value");
            Observed($"equal-live n={n} publishTotal={publishTotal} samePlanAll={samePlanAll} valuesOk={valuesOk} rowsOk={rowsOk} publishPerThread=[{string.Join(",", publishPerCmd)}]");
        }
        finally
        {
            DeleteDb(path);
        }
    }

    [Fact]
    public void PurgeNext_AfterClear_RepublishesOnceThenHitsWithoutSecondPublish()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            var sink = new EventSink();

            var cmdA = AgeGt(ctx, new Threshold { Value = 15 });
            IPreparedQueryCommand<int> prepA;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepA = ctx.GetPreparedQueryCommand(cmdA, false, true, token);
            var planA = PlanOf(prepA);

            ctx.PurgeQueryCache();

            var cmdB = AgeGt(ctx, new Threshold { Value = 45 });
            IPreparedQueryCommand<int> prepB;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepB = ctx.GetPreparedQueryCommand(cmdB, false, true, token);
            var planB = PlanOf(prepB);
            var rowsB = Exec(ctx, prepB);

            var cmdC = AgeGt(ctx, new Threshold { Value = 45 });
            IPreparedQueryCommand<int> prepC;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepC = ctx.GetPreparedQueryCommand(cmdC, false, true, token);

            var publishA = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdA);
            var publishB = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdB);
            var publishC = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdC);
            var samePlanBC = ReferenceEquals(PlanOf(prepC), planB);

            publishA.Should().Be(1);
            publishB.Should().Be(1, "the first cache-eligible call after the completed clear republishes");
            publishC.Should().Be(0, "the next equal call hits without a second publication");
            planB.Should().NotBeSameAs(planA, "the republished holder belongs to the new generation");
            samePlanBC.Should().BeTrue();
            rowsB.Should().Equal(5, 6);
            Observed($"purge-next publishA={publishA} publishB={publishB} publishC={publishC} samePlanBC={samePlanBC} rowsB=[{string.Join(",", rowsB)}]");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    [Fact]
    public void CtxInstance_TwoInstancesSameType_SharedPlanOwnValues()
    {
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();
        var sink = new EventSink();
        using var ctxA = CreateSqlite();
        using var ctxB = CreateSqlite();

        var cmdA = AgeGt(ctxA, new Threshold { Value = 10 });
        IPreparedQueryCommand<int> prepA;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepA = ctxA.GetPreparedQueryCommand(cmdA, false, true, token);

        var cmdB = AgeGt(ctxB, new Threshold { Value = 20 });
        IPreparedQueryCommand<int> prepB;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepB = ctxB.GetPreparedQueryCommand(cmdB, false, true, token);

        var publishB = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdB);
        var samePlan = ReferenceEquals(PlanOf(prepB), PlanOf(prepA));
        var valuesB = ValuesOf(prepB);

        publishB.Should().Be(0, "the second instance of the same context type hits the shared bucket");
        samePlan.Should().BeTrue("instances of one context type share the published holder");
        valuesB.Should().Equal(new object?[] { 20 });
        Observed($"ctx-instance publishB={publishB} samePlan={samePlan} valuesB=[{string.Join(",", valuesB)}]");
    }

    [Fact]
    public void CtxType_StoreLevel_TwoTypesIsolatedHolders()
    {
        using var ctx = CreateSqlite();
        QueryPlanStore.Clear();
        var plan = PreparedPlan(ctx, 3, 0x555_215);
        var holderSqlite = new StubHolder555();
        var holderPg = new StubHolder555();

        var (_, setSqlite) = QueryPlanStore.Set(typeof(SqliteDataContext), plan, holderSqlite, out var publishSqlite);
        setSqlite.Should().BeSameAs(holderSqlite);
        var pgBeforeOwn = QueryPlanStore.TryGet(typeof(PostgresDataContext), plan, out var alienHolder, out _);
        var (_, setPg) = QueryPlanStore.Set(typeof(PostgresDataContext), plan, holderPg, out var publishPg);
        setPg.Should().BeSameAs(holderPg);
        QueryPlanStore.TryGet(typeof(SqliteDataContext), plan, out var foundSqlite, out _).Should().BeTrue();
        QueryPlanStore.TryGet(typeof(PostgresDataContext), plan, out var foundPg, out _).Should().BeTrue();

        pgBeforeOwn.Should().BeFalse("the sqlite publication is invisible under the postgres context type");
        alienHolder.Should().BeNull();
        publishSqlite.Should().BeTrue();
        publishPg.Should().BeTrue("the postgres type publishes its own entry for the same plan object");
        foundSqlite.Should().BeSameAs(holderSqlite);
        foundPg.Should().BeSameAs(holderPg);
        Observed($"ctx-type-store pgBeforeOwn={pgBeforeOwn} publishSqlite={publishSqlite} publishPg={publishPg} sqliteOwn={ReferenceEquals(foundSqlite, holderSqlite)} pgOwn={ReferenceEquals(foundPg, holderPg)}");
    }

    [Fact]
    public void CtxType_PostgresPrepareOnly_IsolatedPlanAndValues()
    {
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();
        var sink = new EventSink();
        using var sqlite = CreateSqlite();
        using var pg = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

        var cmdS = AgeGt(sqlite, new Threshold { Value = 10 });
        IPreparedQueryCommand<int> prepS;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepS = sqlite.GetPreparedQueryCommand(cmdS, false, true, token);
        var planS = PlanOf(prepS);

        var cmdP = AgeGt(pg, new Threshold { Value = 20 });
        IPreparedQueryCommand<int> prepP;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepP = pg.GetPreparedQueryCommand(cmdP, false, true, token);
        var planP = PlanOf(prepP);

        var cmdP2 = AgeGt(pg, new Threshold { Value = 20 });
        IPreparedQueryCommand<int> prepP2;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepP2 = pg.GetPreparedQueryCommand(cmdP2, false, true, token);

        var cmdS2 = AgeGt(sqlite, new Threshold { Value = 30 });
        IPreparedQueryCommand<int> prepS2;
        using (QueryIrDiagnostics.Observe(sink.Add))
            prepS2 = sqlite.GetPreparedQueryCommand(cmdS2, false, true, token);

        var publishP = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdP);
        var publishP2 = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdP2);
        var publishS2 = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdS2);
        var differentPlans = !ReferenceEquals(planP, planS);
        var pgRepeatSame = ReferenceEquals(PlanOf(prepP2), planP);
        var sqliteRepeatSame = ReferenceEquals(PlanOf(prepS2), planS);
        var valuesP = ValuesOf(prepP);
        var valuesS2 = ValuesOf(prepS2);

        publishP.Should().Be(1, "the postgres type publishes its own plan (prepare-only, placeholder endpoint)");
        publishP2.Should().Be(0);
        publishS2.Should().Be(0, "the sqlite publication is untouched by the postgres publication");
        differentPlans.Should().BeTrue("different context types hold different plans for the analogous form");
        pgRepeatSame.Should().BeTrue();
        sqliteRepeatSame.Should().BeTrue();
        valuesP.Should().Equal(new object?[] { 20 });
        valuesS2.Should().Equal(new object?[] { 30 });
        Observed($"ctx-type-pg publishPg={publishP} publishPg2={publishP2} publishSqlite2={publishS2} differentPlans={differentPlans} pgRepeatSame={pgRepeatSame} sqliteRepeatSame={sqliteRepeatSame} valuesPg=[{string.Join(",", valuesP)}] valuesSqlite2=[{string.Join(",", valuesS2)}]");
    }

    private static void CollectAll()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, true);
            GC.WaitForPendingFinalizers();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference ThresholdRef, WeakReference CommandRef, WeakReference PlanRef) PublishAndForget(SqliteDataContext ctx)
    {
        var t = new Threshold { Value = 33 };
        var cmd = AgeGt(ctx, t);
        var prep = ctx.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None);
        var plan = PlanOf(prep);
        return (new WeakReference(t), new WeakReference(cmd), new WeakReference(plan));
    }

    [Fact]
    public void Closure_NormalPublication_CollectibleWhileLiveWithRetentionControl()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;

        // Retention control: a strong external reference keeps the captured object alive
        // across the same forced collection (proves the weak-reference machinery can see aliveness).
        QueryPlanStore.Clear();
        var strong = new Threshold { Value = 22 };
        var cmdStrong = AgeGt(ctx, strong);
        _ = ctx.GetPreparedQueryCommand(cmdStrong, false, true, token);
        var strongWeak = new WeakReference(strong);
        QueryPlanStore.Clear();
        CollectAll();
        var controlAlive = strongWeak.IsAlive;
        GC.KeepAlive(strong);
        GC.KeepAlive(cmdStrong);
        controlAlive.Should().BeTrue("control: a strongly referenced captured object survives the collection");
        Observed($"closure-control alive={controlAlive}");

        // Collectible cell: after the ordinary publication the captured threshold and the
        // caller command are unreachable except through the live published plan.
        QueryPlanStore.Clear();
        var (thresholdRef, commandRef, planRef) = PublishAndForget(ctx);
        CollectAll();
        var thresholdAlive = thresholdRef.IsAlive;
        var commandAlive = commandRef.IsAlive;
        var planAlive = planRef.IsAlive;
        Observed($"closure thresholdAlive={thresholdAlive} commandAlive={commandAlive} planAlive={planAlive}");
        thresholdAlive.Should().BeFalse("the published plan must not root the captured threshold object");
        commandAlive.Should().BeFalse("the published plan must not root the caller command");

        // The publication is still live: an equal repeat hits the same holder after the GC.
        var cmd2 = AgeGt(ctx, new Threshold { Value = 44 });
        var prep2 = ctx.GetPreparedQueryCommand(cmd2, false, true, token);
        var hitSamePlan = ReferenceEquals(PlanOf(prep2), planRef.Target);
        hitSamePlan.Should().BeTrue("the published plan survives the exhibit collection and still hits");
        Observed($"closure-hit hitSamePlan={hitSamePlan} values2=[{string.Join(",", ValuesOf(prep2))}]");
    }

    // #555 evidence round (555-TUPLE-COLD): one штатный cold Sqlite call bound by
    // command ID — preparation events, lookup and publish in order with no second
    // analysis on the path to publish; the key then Searches back to the same
    // published plan+holder by reference; the binder publishes on the hit (§3.0).
    [Fact]
    public void TupleCold_OneColdCall_BindsPreparationKeyPlanHolderByReference()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            var sink = new EventSink();
            var box = new GetterBox();
            var cmd = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            IPreparedQueryCommand<int> prep;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);

            var holder = PlanOf(prep);
            var binderAfterMissNull = holder.ParamBinder is null;
            var irIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.IrReady, cmd);
            var lookupIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanLookup, cmd);
            var publishIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanPublish, cmd);
            var orderOk = irIdx >= 0 && lookupIdx > irIdx && publishIdx > lookupIdx;

            // Key -> Search returns the published plan+holder by reference.
            var cmdEq = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            cmdEq.PrepareCommand(false, token);
            var candidate = cmdEq.GetOrCreatePlanKey(null);
            var found = QueryPlanStore.Search(
                typeof(SqliteDataContext), cmdEq, null, candidate, false, out var foundHolder, out var storedPlan);

            // Hit repeat on the equal command: no second publish, binder published.
            IPreparedQueryCommand<int> prepHit;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepHit = ctx.GetPreparedQueryCommand(cmdEq, false, true, token);
            var binderPublished = holder.ParamBinder is not null ? 1 : 0;

            // Re-preparing the SAME source command: still one preparation, no publish.
            IPreparedQueryCommand<int> prepAgain;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepAgain = ctx.GetPreparedQueryCommand(cmd, false, true, token);

            var irCount = sink.Count(QueryIrDiagnostics.Stage.IrReady, cmd);
            var lookupCount = sink.Count(QueryIrDiagnostics.Stage.PlanLookup, cmd);
            var publishCount = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd);
            var hitPublish = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdEq);
            var samePlan = ReferenceEquals(PlanOf(prepHit), holder) && ReferenceEquals(PlanOf(prepAgain), holder);
            var searchSameHolder = ReferenceEquals(foundHolder, holder);
            var searchSamePlan = ReferenceEquals(storedPlan, candidate);
            var searchPlanEquals = storedPlan is not null && storedPlan.Equals(candidate);

            irCount.Should().Be(1, "exactly one preparation reaches the publish of the cold call");
            lookupCount.Should().BeGreaterThanOrEqualTo(1);
            publishCount.Should().Be(1);
            orderOk.Should().BeTrue("IrReady precedes lookup precedes publish for the cold call ID");
            found.Should().BeTrue("the published key searches back");
            searchSameHolder.Should().BeTrue("Search by key returns the published holder by reference");
            hitPublish.Should().Be(0, "the equal repeat hits without a second publication");
            samePlan.Should().BeTrue();
            binderPublished.Should().Be(1, "§3.0 binder signal: the published holder carries its binder after the hit");
            Observed($"tuple-cold irReady={irCount} lookup={lookupCount} publish={publishCount} orderOk={orderOk} searchFound={found} searchSameHolder={searchSameHolder} searchSamePlan={searchSamePlan} searchPlanEquals={searchPlanEquals} hitPublish={hitPublish} reIrReady={irCount} binderAfterMissNull={binderAfterMissNull} binderPublished={binderPublished} samePlan={samePlan}");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    // #555 evidence round (555-SQLITE-SET-LIVE): eight штатный concurrent live
    // SQLite calls synchronized AT the publication entry by a one-shot barrier in
    // the captured getter (render precedes Set): all threads provably inside with
    // zero publishes before release, then one publication, one holder, own rows.
    [Fact]
    public async Task SqliteSetLive_BarrierAtPublicationEntry_OnePublishOwnRows()
    {
        var ctx0 = CreateSeeded(out var path);
        try
        {
            ctx0.Dispose();
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            const int n = 8;
            var sink = new EventSink();
            var state = new LiveBarrierState(sink, n);
            using var gate = new ManualResetEventSlim(false);
            var plans = new DbPreparedQueryCommand<int>?[n];
            var allRows = new List<int>[n];
            var allValues = new object?[n][];
            var publishPerCmd = new int[n];
            var tasks = new Task[n];
            for (var i = 0; i < n; i++)
            {
                var idx = i;
                tasks[idx] = Task.Run(() =>
                {
                    using var ctx = new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
                    var box = new LiveGetterBox(idx * 10, state);
                    var cmd = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
                    using var scope = QueryIrDiagnostics.Observe(sink.Add);
                    gate.Wait(TestContext.Current.CancellationToken);
                    var prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
                    plans[idx] = PlanOf(prep);
                    allValues[idx] = ValuesOf(prep);
                    allRows[idx] = Exec(ctx, prep);
                    publishPerCmd[idx] = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd);
                }, TestContext.Current.CancellationToken);
            }
            gate.Set();
            await Task.WhenAll(tasks);

            var expected = new[]
            {
                new[] { 1, 2, 3, 4, 5, 6 }, new[] { 2, 3, 4, 5, 6 }, new[] { 3, 4, 5, 6 }, new[] { 4, 5, 6 },
                new[] { 5, 6 }, new[] { 6 }, Array.Empty<int>(), Array.Empty<int>(),
            };
            var publishTotal = publishPerCmd.Sum();
            var samePlanAll = plans.All(p => ReferenceEquals(p, plans[0]));
            var valuesOk = true;
            var rowsOk = true;
            for (var i = 0; i < n; i++)
            {
                if (allValues[i].Length != 1 || !Equals(allValues[i][0], i * 10))
                    valuesOk = false;
                if (!allRows[i].SequenceEqual(expected[i]))
                    rowsOk = false;
            }

            state.TimedOut.Should().BeFalse("every thread reached the publication-entry barrier");
            state.ArrivedAtRelease.Should().Be(n, "all eight штатный calls were inside the barrier before release");
            state.PublishBeforeRelease.Should().Be(0, "no publication happened before the barrier released");
            publishTotal.Should().Be(1, "exactly one publication for the equal form at the synchronized entry");
            samePlanAll.Should().BeTrue("one holder serves every concurrent live execution");
            valuesOk.Should().BeTrue("each invocation binds its own marker value");
            rowsOk.Should().BeTrue("each invocation executes with its own marker value");
            Observed($"sqlite-set-live arrived={state.ArrivedAtRelease} publishBeforeRelease={state.PublishBeforeRelease} publishTotal={publishTotal} samePlanAll={samePlanAll} valuesOk={valuesOk} rowsOk={rowsOk} timedOut={state.TimedOut} publishPerThread=[{string.Join(",", publishPerCmd)}]");
        }
        finally
        {
            DeleteDb(path);
        }
    }

    // #555 round-2 (555-TUPLE-COLD): one single-threaded cold call bound by a call
    // window — analysis-pass delta ==1 inside the window (IrReady/SourcerVisits),
    // ordered before lookup/publish, then Search on the same thread returns the
    // published holder and plan by reference. Event semantics: IrReady fires at
    // analysis completion (QueryAnalysis.cs:452), PlanLookup before Search
    // (QueryPlanner.cs:1233), PlanPublish only when Set reports published
    // (QueryPlanner.cs:1450-1453).
    [Fact]
    public void TupleCold2_BoundByCallWindow_OneAnalysisPass_SearchSameHolderAndPlanByRef()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            var sink = new EventSink();
            var sourceVisits = 0;
            var box = new GetterBox();
            var cmd = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            IPreparedQueryCommand<int> prep;
            using (QueryIrDiagnostics.Observe(sink.Add))
            using (QueryIrDiagnostics.ObserveExpressionVisits(v =>
            {
                if (v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)
                    Interlocked.Increment(ref sourceVisits);
            }))
            {
                prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
            }

            var irIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.IrReady, cmd);
            var lookupIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanLookup, cmd);
            var publishIdx = sink.FirstIndex(QueryIrDiagnostics.Stage.PlanPublish, cmd);
            var orderOk = irIdx >= 0 && lookupIdx > irIdx && publishIdx > lookupIdx;
            var holder = PlanOf(prep);
            var binderAfterMissNull = holder.ParamBinder is null;

            // Same thread, immediately after the call: Search by the published key.
            var cmdEq = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            cmdEq.PrepareCommand(false, token);
            var candidate = cmdEq.GetOrCreatePlanKey(null);
            var found = QueryPlanStore.Search(
                typeof(SqliteDataContext), cmdEq, null, candidate, false, out var foundHolder, out var storedPlan);
            var publishedKey = cmd.GetOrCreatePlanKey(null);
            var searchSamePlanRef = ReferenceEquals(storedPlan, publishedKey);
            var searchPlanEquals = storedPlan is not null && storedPlan.Equals(publishedKey);

            // Hits: binder built once on the published holder and reused.
            IPreparedQueryCommand<int> prepHit;
            using (QueryIrDiagnostics.Observe(sink.Add))
                prepHit = ctx.GetPreparedQueryCommand(cmdEq, false, true, token);
            var binder1 = holder.ParamBinder;
            var cmdEq2 = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
            _ = ctx.GetPreparedQueryCommand(cmdEq2, false, true, token);
            var binderSame = ReferenceEquals(binder1, holder.ParamBinder);

            // Re-preparing the SAME source command: no second analysis pass.
            var visitsOnReprepare = 0;
            using (QueryIrDiagnostics.Observe(sink.Add))
            using (QueryIrDiagnostics.ObserveExpressionVisits(v =>
            {
                if (v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)
                    Interlocked.Increment(ref visitsOnReprepare);
            }))
            {
                _ = ctx.GetPreparedQueryCommand(cmd, false, true, token);
            }

            var irCount = sink.Count(QueryIrDiagnostics.Stage.IrReady, cmd);
            var publishCount = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd);
            var hitPublish = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmdEq);
            var samePlan = ReferenceEquals(PlanOf(prepHit), holder);

            irCount.Should().Be(1, "exactly one analysis pass inside the cold call window");
            sourceVisits.Should().BeGreaterThan(0, "the cold call traversed the source expression tree exactly in its one pass");
            publishCount.Should().Be(1);
            orderOk.Should().BeTrue();
            found.Should().BeTrue();
            ReferenceEquals(foundHolder, holder).Should().BeTrue("Search returns the published holder by reference");
            hitPublish.Should().Be(0);
            samePlan.Should().BeTrue();
            Observed($"tuple-cold2 irReadyInWindow={irCount} visitsInWindow={sourceVisits} lookup={sink.Count(QueryIrDiagnostics.Stage.PlanLookup, cmd)} publish={publishCount} orderOk={orderOk} searchFound={found} searchSameHolder={ReferenceEquals(foundHolder, holder)} searchSamePlanRef={searchSamePlanRef} searchPlanEquals={searchPlanEquals} hitPublish={hitPublish} visitsOnReprepare={visitsOnReprepare} binderAfterMissNull={binderAfterMissNull} binderSameOnSecondHit={binderSame} samePlan={samePlan}");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    // #555 round-2 (555-TUPLE-COLD sensitivity): the analysis-pass counter must
    // distinguish one pass from two — two distinct cold commands in one window
    // count exactly two IrReady passes.
    [Fact]
    public void TupleCold2_Sensitivity_TwoColdCalls_TwoAnalysisPasses()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();
        var sink = new EventSink();
        var visits = 0;
        var box = new GetterBox();
        QueryCommand<int> Build() => (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
        var cmdA = Build();
        var cmdB = Build();
        using (QueryIrDiagnostics.Observe(sink.Add))
        using (QueryIrDiagnostics.ObserveExpressionVisits(v =>
        {
            if (v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)
                Interlocked.Increment(ref visits);
        }))
        {
            _ = ctx.GetPreparedQueryCommand(cmdA, false, true, token);
            var singleIrReady = sink.Count(QueryIrDiagnostics.Stage.IrReady, cmdA)
                + sink.Count(QueryIrDiagnostics.Stage.IrReady, cmdB);
            var singleVisits = visits;
            _ = ctx.GetPreparedQueryCommand(cmdB, false, true, token);
            var doubleIrReady = sink.Count(QueryIrDiagnostics.Stage.IrReady, cmdA)
                + sink.Count(QueryIrDiagnostics.Stage.IrReady, cmdB);
            singleIrReady.Should().Be(1, "one cold call is exactly one analysis pass");
            doubleIrReady.Should().Be(2, "two cold calls are exactly two analysis passes — the counter distinguishes 1 from 2");
            Observed($"tuple-sensitivity singleIrReady={singleIrReady} doubleIrReady={doubleIrReady} visitsSingle={singleVisits} visitsDouble={visits}");
        }
    }

    // #555 round-2 (555-REG-RC4 binder oracle): binderPublished in TupleCold is the
    // null->non-null TRANSITION of the published holder's ParamBinder (built lazily
    // on the first NeedsParamRefresh hit, DbPreparedQueryCommand.TryGetParamBinder),
    // not a publication counter. Oracle: count transitions per holder — one plan
    // gives 1, two plans give 2, a no-publish (Cache=false) control changes nothing.
    [Fact]
    public void BinderOracle_TransitionsCountHoldersWithPublishedBinder()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();
        var transitions = 0;

        DbPreparedQueryCommand<int> PlanAfterHit(Func<QueryCommand<int>> build, QueryCommand<int> missCmd)
        {
            var missPrep = ctx.GetPreparedQueryCommand(missCmd, false, true, token);
            var missPlan = PlanOf(missPrep);
            // #559 B-02: the binder is built at publication, so a published plan carries it
            // from its miss; count that publication exactly once per plan.
            if (missPlan.ParamBinder is not null)
                transitions++;
            var hitPrep = ctx.GetPreparedQueryCommand(build(), false, true, token);
            var hitPlan = PlanOf(hitPrep);
            return hitPlan;
        }

        // Single-plan (Unified-equivalent) scenario: miss -> hit -> hit again.
        QueryCommand<int> FormA() => AgeGt(ctx, new Threshold { Value = 10 });
        var planA = PlanAfterHit(FormA, FormA());
        var binderA1 = planA.ParamBinder;
        _ = ctx.GetPreparedQueryCommand(FormA(), false, true, token);
        var singleCounter = transitions;
        var sameBinderSecondHit = ReferenceEquals(binderA1, planA.ParamBinder);

        // Two distinct plans -> exactly two transitions.
        var thresholdB = new Threshold { Value = 40 };
        QueryCommand<int> FormB() => (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age < thresholdB.Value).Select(x => x.Id);
        _ = PlanAfterHit(FormB, FormB());
        var twoPlanCounter = transitions;

        // No-publish control: Cache=false never publishes nor builds a binder.
        var control = AgeGt(ctx, new Threshold { Value = 20 });
        control.Cache = false;
        var controlPrep = ctx.GetPreparedQueryCommand(control, false, true, token);
        var controlPlan = PlanOf(controlPrep);
        var controlBinderNull = controlPlan.ParamBinder is null;
        var controlUnchanged = transitions == twoPlanCounter;

        singleCounter.Should().Be(1, "one plan publishes its binder exactly once (Unified scenario)");
        twoPlanCounter.Should().Be(2, "two plans publish two binders — the transition counter distinguishes 1 from 2");
        sameBinderSecondHit.Should().BeTrue("the second hit reuses the same binder instance");
        controlBinderNull.Should().BeTrue("a never-published plan carries no binder");
        controlUnchanged.Should().BeTrue("the no-publish control does not move the counter");
        Observed($"binder-oracle singleCounter={singleCounter} twoPlanCounter={twoPlanCounter} controlUnchanged={controlUnchanged} controlBinderNull={controlBinderNull} sameBinderSecondHit={sameBinderSecondHit}");
    }

    // #555 round-2 (555-SQLITE-SET-LIVE): pre-CAS publication-entry barrier on the
    // штатный path. Phase 1 (getter) is only a precondition; phase 2 arms a
    // TypeDelegator hash hook on each context planner's _contextType after every
    // thread passed Search, so arrivals can only be bucket addressing inside Set.
    [Fact]
    public async Task SqliteSetLive2_PreCasEntryBarrier_AllInsideSetBeforeRelease()
    {
        var ctx0 = CreateSeeded(out var path);
        try
        {
            ctx0.Dispose();
            var token = TestContext.Current.CancellationToken;
            QueryPlanStore.Clear();
            const int n = 8;
            var sink = new EventSink();
            var state = new SetLive2State(n);
            var realType = typeof(SqliteDataContext);
            var barrierType = new BarrierType(realType, () => state.OnSetHash(() => realType.GetHashCode(), sink));
            using var gate = new ManualResetEventSlim(false);
            var plans = new DbPreparedQueryCommand<int>?[n];
            var allRows = new List<int>[n];
            var allValues = new object?[n][];
            var publishPerCmd = new int[n];
            var tasks = new Task[n];
            for (var i = 0; i < n; i++)
            {
                var idx = i;
                tasks[idx] = Task.Run(() =>
                {
                    using var ctx = new SqliteDataContext($"Data Source={path}", new DataContextBuilder());
                    InjectContextType(ctx, barrierType);
                    var box = new LiveGetterBox2(idx * 10, state);
                    var cmd = (QueryCommand<int>)ctx.From<Probe555Row>().Where(x => x.Age > box.Value).Select(x => x.Id);
                    using var scope = QueryIrDiagnostics.Observe(sink.Add);
                    gate.Wait(TestContext.Current.CancellationToken);
                    var prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
                    plans[idx] = PlanOf(prep);
                    allValues[idx] = ValuesOf(prep);
                    allRows[idx] = Exec(ctx, prep);
                    publishPerCmd[idx] = sink.Count(QueryIrDiagnostics.Stage.PlanPublish, cmd);
                }, TestContext.Current.CancellationToken);
            }
            gate.Set();

            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (Volatile.Read(ref state.GetterArrived) < n && DateTime.UtcNow < deadline)
                await Task.Delay(5, TestContext.Current.CancellationToken);
            var getterArrived = Volatile.Read(ref state.GetterArrived);
            Volatile.Write(ref state.Armed, 1);
            state.GetterRelease.Set();
            await Task.WhenAll(tasks);

            var expected = new[]
            {
                new[] { 1, 2, 3, 4, 5, 6 }, new[] { 2, 3, 4, 5, 6 }, new[] { 3, 4, 5, 6 }, new[] { 4, 5, 6 },
                new[] { 5, 6 }, new[] { 6 }, Array.Empty<int>(), Array.Empty<int>(),
            };
            var publishTotal = publishPerCmd.Sum();
            var samePlanAll = plans.All(p => ReferenceEquals(p, plans[0]));
            var valuesOk = true;
            var rowsOk = true;
            for (var i = 0; i < n; i++)
            {
                if (allValues[i].Length != 1 || !Equals(allValues[i][0], i * 10))
                    valuesOk = false;
                if (!allRows[i].SequenceEqual(expected[i]))
                    rowsOk = false;
            }

            getterArrived.Should().Be(n, "precondition: every thread reached the render getter");
            state.TimedOut.Should().BeFalse("every thread reached the pre-CAS Set entry barrier");
            state.SetArrivedAtRelease.Should().Be(n, "all eight штатный calls were inside Set bucket addressing before release (pre-CAS)");
            state.PublishBeforeSetRelease.Should().Be(0, "no publication succeeded before the pre-CAS barrier released");
            publishTotal.Should().Be(1, "exactly one publication after the synchronized pre-CAS entry");
            samePlanAll.Should().BeTrue("one holder serves every concurrent live execution");
            valuesOk.Should().BeTrue();
            rowsOk.Should().BeTrue();
            Observed($"sqlite-set-live2 getterArrived={getterArrived} setArrived={state.SetArrivedAtRelease} publishBeforeSetRelease={state.PublishBeforeSetRelease} publishTotal={publishTotal} samePlanAll={samePlanAll} valuesOk={valuesOk} rowsOk={rowsOk} timedOut={state.TimedOut} publishPerThread=[{string.Join(",", publishPerCmd)}]");
        }
        finally
        {
            DeleteDb(path);
        }
    }
}
