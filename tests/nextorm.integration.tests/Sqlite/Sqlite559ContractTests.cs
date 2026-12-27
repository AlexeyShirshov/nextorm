using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #559 B-02 probes use CancellationToken.None where the token is not the variable under
// test, so xUnit1051's TestContext-token rule is not applicable in this file.
#pragma warning disable xUnit1051

/// <summary>
/// #559 B-02 (block O, common SQL route) permanent contract coverage on live in-process
/// SQLite: fluent list/terminal, prepared and identity-scalar entries must run one
/// observable lifecycle (preparation or canonical artifact reuse, cache lookup/publish
/// events, binding, execution, result issuance). Uncached execution excludes only
/// lookup/publish and must not mutate the shared command's cache mode; a binder reject
/// on a hit must not silently re-prepare the same invocation.
/// </summary>
[Collection("Query plan cache")]
public sealed class Sqlite559ContractTests : IDisposable
{
    [Table("b559c_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    [Table("b559c_row")]
    private sealed class ConvRowAttr
    {
        [ValueConverter(typeof(CountingOffsetConverter))]
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class CountingOffsetConverter : IPropertyValueConverter
    {
        internal static int Calls;
        public Type ProviderType => typeof(int);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model;
        public object? ConvertFromProvider(object? provider)
        {
            Calls++;
            return (object)(int)(Convert.ToInt64(provider) + 1000);
        }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;
    private readonly ITestOutputHelper _output;

    public Sqlite559ContractTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b559c_row (id integer primary key, value integer, name text); " +
                "insert into b559c_row (id, value, name) values " +
                "(1, 10, 'a'), (2, 20, null), (3, 30, 'c'), (4, 40, 'd'), (5, 50, 'e');";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        ResetCaches();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void ResetCaches()
    {
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
        MapperCache.Clear();
    }

    private void Obs(string line)
    {
        _output.WriteLine(line);
        Console.Out.WriteLine(line);
    }

    private sealed record Snap(long Builds, long Invocations, long SlotBinds, long SlotRejects,
        long LayoutBinds, long LookupBinds, long BinderHits, long BinderRejected, long MapperHits);

    private static Snap TakeSnap() => new(
        RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds,
        RowMaterializerCounters.Invocations,
        QueryPlanner.PreparedSlotBinds,
        QueryPlanner.PreparedSlotRejects,
        ParameterBindingCounters.LayoutHitBinds,
        ParameterBindingCounters.LookupHitBinds,
        InvocationSlotBinder.BindHits,
        InvocationSlotBinder.BindRejected,
        RowMaterializerCounters.Hits);

    private sealed class Window : IDisposable
    {
        private readonly IDisposable _scope;
        private Snap _start = TakeSnap();

        public List<QueryIrDiagnostics.Observation> Events { get; } = [];

        public Window()
        {
            _scope = QueryIrDiagnostics.Observe(e => Events.Add(e));
        }

        private readonly Dictionary<QueryIrDiagnostics.Stage, int> _lastStages = [];

        /// <summary>Stage counts of the slice most recently taken by <see cref="Slice"/> (Slice clears Events).</summary>
        public int Stages(QueryIrDiagnostics.Stage stage)
            => _lastStages.TryGetValue(stage, out var count) ? count : Events.Count(e => e.Stage == stage);

        public string Slice(string label)
        {
            _lastStages.Clear();
            foreach (var e in Events)
                _lastStages[e.Stage] = _lastStages.GetValueOrDefault(e.Stage) + 1;
            var now = TakeSnap();
            var text = $"SLICE[{label}] buildsDelta={now.Builds - _start.Builds} invocationsDelta={now.Invocations - _start.Invocations} " +
                $"slotBinds={now.SlotBinds - _start.SlotBinds} slotRejects={now.SlotRejects - _start.SlotRejects} " +
                $"layoutBinds={now.LayoutBinds - _start.LayoutBinds} lookupBinds={now.LookupBinds - _start.LookupBinds} " +
                $"binderHits={now.BinderHits - _start.BinderHits} binderRejected={now.BinderRejected - _start.BinderRejected} mapperHits={now.MapperHits - _start.MapperHits} " +
                $"events=[{string.Join(",", Events.GroupBy(e => e.Stage).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"))}]";
            Reset();
            return text;
        }

        public Snap Delta()
        {
            var now = TakeSnap();
            return new Snap(now.Builds - _start.Builds, now.Invocations - _start.Invocations,
                now.SlotBinds - _start.SlotBinds, now.SlotRejects - _start.SlotRejects,
                now.LayoutBinds - _start.LayoutBinds, now.LookupBinds - _start.LookupBinds,
                now.BinderHits - _start.BinderHits, now.BinderRejected - _start.BinderRejected,
                now.MapperHits - _start.MapperHits);
        }

        public void Reset()
        {
            _start = TakeSnap();
            Events.Clear();
        }

        public void Dispose() => _scope.Dispose();
    }

    private QueryCommand<int> IdListCommand() => _context.From<Row>()
        .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
        .OrderBy(x => x.Id)
        .Select(x => x.Id);

    // B-02.1/B-02.2: fluent list M/H/U — hit reuses the canonical artifact (no rebuild),
    // uncached excludes only lookup/publish while preparation and execution still occur.
    [Fact]
    public void FluentList_MissHitUncached_StagesAndNoRebuildOnHit()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        IdListCommand().ToList(3).Should().Equal(3, 4, 5);
        Obs(window.Slice("fluentList.miss"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().BeGreaterThanOrEqualTo(1,
            "a miss on a cacheable shape publishes the canonical plan");

        IdListCommand().ToList(4).Should().Equal(4, 5);
        var hit = window.Delta();
        Obs(window.Slice("fluentList.hit"));
        hit.Builds.Should().Be(0, "a hit uses the found artifact without hidden rebuild");
        hit.Invocations.Should().Be(2);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        var uncachedCmd = IdListCommand();
        uncachedCmd.Cache = false;
        fluentUncachedToList(uncachedCmd, 5).Should().Equal(5);
        Obs(window.Slice("fluentList.uncached"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0,
            "uncached preparation performs no lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "uncached preparation performs no publish");
    }

    private static List<int> fluentUncachedToList(QueryCommand<int> command, int min)
        => command.ToList(min);

    // B-02.2: fluent scalar terminal (Count) on hit reads through the plan program once,
    // without rebuild.
    [Fact]
    public void FluentCountTerminal_HitReadsThroughPlanProgramNoRebuild()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        _context.From<Row>().Count().Should().Be(5);
        Obs(window.Slice("fluentCount.miss"));

        _context.From<Row>().Count().Should().Be(5);
        var hit = window.Delta();
        Obs(window.Slice("fluentCount.hit"));
        hit.Builds.Should().Be(0, "the terminal hit reuses the canonical plan");
        hit.Invocations.Should().Be(1, "the scalar result is issued through the plan program");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // #559 B-03 round 2 (T243 oracle restoration): the deleted warm-scalar-artifact
    // suite's public-behavior asserts, re-expressed through the canonical route —
    // Sum binds the CURRENT captured value on every call (no stored-value reuse),
    // nullable/member sums stay correct, and empty sources keep scalar defaults.
    [Fact]
    public void FluentSumTerminal_BindsCurrentClosureValueAndKeepsDefaults()
    {
        ResetCaches();

        var offset = 1;
        _context.From<Row>().Sum(x => x.Id + offset).Should().Be(20,
            "ids 1..5 plus offset 1 per row");

        offset = 10;
        _context.From<Row>().Sum(x => x.Id + offset).Should().Be(65,
            "the hit binds the current closure value, not the published one");

        _context.From<Row>().Sum(x => x.Value).Should().Be(150);
        _context.From<Row>().Where(x => x.Id > 100).Count().Should().Be(0);
        _context.From<Row>().Where(x => x.Id > 100).Sum(x => x.Value).Should().Be(0);
        _context.From<Row>().Sum(x => x.Id > 3 ? x.Id : 0).Should().Be(9,
            "a conditional selector stays correct through the same route");
    }

    // B-02.2: one shared QueryCommand — an uncached preparation in the middle neither
    // looks up nor publishes, and does not change the mode of later calls on the command.
    [Fact]
    public void PreparedSharedCommand_UncachedDoesNotMutateStickyMode()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var command = IdListCommand();
        var miss = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        Obs(window.Slice("preparedShared.missPrep"));
        miss.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("preparedShared.missExec"));

        var hitPrep = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        var hitPrepDelta = window.Delta();
        Obs(window.Slice("preparedShared.hitPrep"));
        hitPrepDelta.Builds.Should().Be(0, "the hit preparation reuses the published plan");

        var uncachedPrep = _context.GetPreparedQueryCommand(command, false, false, CancellationToken.None);
        var sharedUDelta = window.Delta();
        Obs(window.Slice("preparedShared.uncachedPrep"));
        sharedUDelta.MapperHits.Should().Be(0,
            "the uncached preparation performs no mapper-cache lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0,
            "uncached preparation performs no lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "uncached preparation performs no publish");
        uncachedPrep.ToList(_context, new object[] { 4 }).Should().Equal(4, 5);
        Obs(window.Slice("preparedShared.uncachedExec"));

        command.Cache.Should().BeTrue(
            "the call-local uncached policy must not mutate the shared command (sticky hazard)");

        var afterPrep = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        var afterDelta = window.Delta();
        Obs(window.Slice("preparedShared.afterUncachedPrep"));
        afterDelta.Builds.Should().Be(0,
            "after an uncached call the same command still hits the canonical plan without rebuild");
        afterPrep.ToList(_context, new object[] { 5 }).Should().Equal(5);
        Obs(window.Slice("preparedShared.afterUncachedExec"));
    }

    // B-02.2: a hit binds the current capture values (never baked plan-time values) through
    // the slot layout, in M and H alike; U binds the same current values without lookup.
    [Fact]
    public void PreparedCapture_CurrentValueBoundOnMissHitUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var threshold = 3;
        QueryCommand<int> CaptureCommand() => _context.From<Row>()
            .Where(x => x.Id >= threshold)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var missPrep = _context.GetPreparedQueryCommand(CaptureCommand(), false, true, CancellationToken.None);
        missPrep.ToList(_context, new object[0]).Should().Equal(3, 4, 5);
        Obs(window.Slice("capture.miss"));

        threshold = 4;
        var hitPrep = _context.GetPreparedQueryCommand(CaptureCommand(), false, true, CancellationToken.None);
        var hitDelta = window.Delta();
        Obs(window.Slice("capture.hitPrep"));
        hitPrep.ToList(_context, new object[0]).Should().Equal(new[] { 4, 5 },
            "the hit binds the current capture value, not the value baked at publication");
        var hitExec = window.Delta();
        Obs(window.Slice("capture.hitExec"));
        (hitDelta.LayoutBinds + hitExec.LayoutBinds).Should().BeGreaterThanOrEqualTo(1,
            "the hit binds through the slot layout");
        (hitDelta.LookupBinds + hitExec.LookupBinds).Should().Be(0,
            "binding must not fall back to an ExpressionKey lookup");

        var uncachedCmd = CaptureCommand();
        var uncachedPrep = _context.GetPreparedQueryCommand(uncachedCmd, false, false, CancellationToken.None);
        Obs(window.Slice("capture.uncachedPrep"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0);
        uncachedPrep.ToList(_context, new object[0]).Should().Equal(4, 5);
        Obs(window.Slice("capture.uncachedExec"));
    }

    // B-02.2: converter-carrying projection reads through the converter in M, H and U
    // with identical values (converter origin belongs to the canonical plan).
    [Fact]
    public void PreparedConverterProjection_SameValuesMissHitUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();
        CountingOffsetConverter.Calls = 0;

        QueryCommand<int> ConvCommand() => _context.From<ConvRowAttr>()
            .Where(x => x.Name == SqlFunctions.Parameter<string?>(0))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var missPrep = _context.GetPreparedQueryCommand(ConvCommand(), false, true, CancellationToken.None);
        missPrep.ToList(_context, new object[] { "c" }).Should().Equal(1003);
        Obs(window.Slice("conv.miss"));

        var hitPrep = _context.GetPreparedQueryCommand(ConvCommand(), false, true, CancellationToken.None);
        hitPrep.ToList(_context, new object[] { "c" }).Should().Equal(1003);
        Obs(window.Slice("conv.hit"));

        var uncachedCmd = ConvCommand();
        var uncachedPrep = _context.GetPreparedQueryCommand(uncachedCmd, false, false, CancellationToken.None);
        Obs(window.Slice("conv.uncachedPrep"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0);
        uncachedPrep.ToList(_context, new object[] { "c" }).Should().Equal(1003);
        Obs(window.Slice("conv.uncachedExec"));

        CountingOffsetConverter.Calls.Should().BeGreaterThanOrEqualTo(3,
            "the converter transforms the result in every cache mode");
    }

    // B-02.1 (corrective B02-IDENTITY-IR-BYPASS): the identity-function scalar entry runs
    // through the canonical planner lifecycle — first call miss+publish of the rendered
    // identity statement, second same-shape call lookup hit without publish — and issues
    // the generated key as scalar (no row mapper).
    [Fact]
    public void IdentityFunctionInsert_ReturnsGeneratedKeyThroughExecutorLifecycle()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var key = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 60)
            .Value(x => x.Name, "generated-559")
            .ReturningIdentity<long>()
            .Single();

        Obs(window.Slice("identity.insert.miss"));
        key.Should().BeGreaterThan(5, "SQLite assigns the next rowid");
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the identity read performs the canonical plan lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the first identity preparation publishes the canonical artifact");
        window.Stages(QueryIrDiagnostics.Stage.ExecutionStarted).Should().BeGreaterThanOrEqualTo(1,
            "the scalar identity read runs through the observed executor lifecycle");

        var key2 = _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 70)
            .Value(x => x.Name, "generated-559-2")
            .ReturningIdentity<long>()
            .Single();

        Obs(window.Slice("identity.insert.hit"));
        key2.Should().BeGreaterThan(key);
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1,
            "the second same-shape identity read hits the canonical artifact");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "a hit does not republish");

        _context.From<Row>().Where(x => x.Id == key).Single().Name.Should().Be("generated-559");
        _context.From<Row>().Where(x => x.Id == key2).Single().Name.Should().Be("generated-559-2");
    }

    // B02-TRACE-MHU async twin: the async identity entry takes the same canonical
    // planner route (miss publish, then hit lookup without publish).
    [Fact]
    public async Task IdentityFunctionInsertAsync_MissPublishThenHitLookup()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var key = await _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 80)
            .Value(x => x.Name, "generated-559-async")
            .ReturningIdentity<long>()
            .SingleAsync(CancellationToken.None);

        Obs(window.Slice("identityAsync.miss"));
        key.Should().BeGreaterThan(5);
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.ExecutionStarted).Should().BeGreaterThanOrEqualTo(1);

        var key2 = await _context.CreateInsertBuilder<Row>()
            .Value(x => x.Value, 90)
            .Value(x => x.Name, "generated-559-async")
            .ReturningIdentity<long>()
            .SingleAsync(CancellationToken.None);

        Obs(window.Slice("identityAsync.hit"));
        key2.Should().BeGreaterThan(key);
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // B-02.1 corrective B02-DUPCAPTURE-ORIGIN: two captures with the same leaf name and
    // slot path from distinct closures of one helper. The plan publishes, and on the hit
    // each occurrence binds its own source value into its own placeholder (origin
    // occurrence order), proven by asymmetric thresholds whose swap would change rows.
    [Fact]
    public void DuplicateCaptureLeafNames_BindsByOriginOccurrenceOnHit()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> Bound(int value, bool high)
        {
            var threshold = value;
            return high
                ? (Expression<Func<Row, bool>>)(x => x.Value <= threshold * 10)
                : x => x.Id >= threshold;
        }

        List<int> Call(int low, int high) => _context.From<Row>()
            .Where(Bound(low, high: false))
            .Where(Bound(high, high: true))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        var unprovable0 = ParameterBindingCounters.UnprovableDuplicateCaptureName;
        Call(2, 3).Should().Equal(new[] { 2, 3 }, "Id>=2 and Value<=30 on the miss");
        Obs(window.Slice("dupcapture.first"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "same-named slots from distinct closures publish by origin occurrence");
        (ParameterBindingCounters.UnprovableDuplicateCaptureName - unprovable0).Should().Be(0,
            "slot-carrying duplicates are no longer refused by leaf name");

        Call(3, 4).Should().Equal(new[] { 3, 4 },
            "Id>=3 and Value<=40 on the hit: swapped binding would yield no rows");
        var second = window.Delta();
        Obs(window.Slice("dupcapture.second"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
        second.SlotRejects.Should().Be(0);
        second.BinderRejected.Should().Be(0);
        second.Builds.Should().Be(0, "the hit reuses the canonical plan without rebuild");
    }

    // B-02.1: changing a captured IN-list length between calls is a contractual new
    // variant (miss/publish), never a hit whose binder reject silently re-prepares.
    [Fact]
    public void InListLengthChange_NoBinderRejectRepreparation()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var ids = new List<int> { 1, 2 };
        List<int> Call() => _context.From<Row>()
            .Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        Call().Should().Equal(1, 2);
        Obs(window.Slice("inlist.len2"));

        ids.Add(3);
        Call().Should().Equal(new[] { 1, 2, 3 }, "the lengthened list binds its current elements");
        var second = window.Delta();
        Obs(window.Slice("inlist.len3"));
        second.SlotRejects.Should().Be(0,
            "a contractual new variant is identified as such, not handled by binder-reject re-preparation");
        second.BinderRejected.Should().Be(0);
    }

    // B-02.2/B02-TRACE-MHU: fluent stream terminal (enumerable) M/H/U through the
    // canonical planner: miss lookup+publish, hit lookup without publish or rebuild,
    // uncached without lookup/publish; rows issue through the plan program per row.
    // (PrepareStreaming's deferred handle emits no lookup/publish events — 558 K11
    // slices in log 007 show the same; the fluent enumerable terminal is the stream
    // cell that discriminates cache stages.)
    [Fact]
    public void FluentStream_MissHitUncached_Stages()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        IdListCommand().ToEnumerable(3).ToList().Should().Equal(3, 4, 5);
        Obs(window.Slice("stream.miss"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);

        IdListCommand().ToEnumerable(4).ToList().Should().Equal(4, 5);
        var hit = window.Delta();
        Obs(window.Slice("stream.hit"));
        hit.Builds.Should().Be(0, "the streaming hit reuses the canonical plan");
        hit.Invocations.Should().Be(2);
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        var uncached = IdListCommand();
        uncached.Cache = false;
        uncached.ToEnumerable(5).ToList().Should().Equal(5);
        var streamUDelta = window.Delta();
        Obs(window.Slice("stream.uncached"));
        streamUDelta.MapperHits.Should().Be(0,
            "the uncached stream performs no mapper-cache lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0,
            "the uncached stream performs no lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "the uncached stream performs no publish");
    }

    // B-02.2/B02-TRACE-MHU: prepared scalar uncached — no lookup/publish, scalar still
    // issued through this invocation's prepared artifact; the following cached call on a
    // fresh equivalent command still hits (mode restored by policy, not by mutation).
    [Fact]
    public void PreparedScalar_UncachedNoLookupNoPublish()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        QueryCommand<int> ScalarCommand() => _context.From<Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id);

        var missPrep = _context.GetPreparedQueryCommand(ScalarCommand(), false, true, CancellationToken.None);
        _context.ExecuteScalar(missPrep, new object[] { 3 }, throwIfNull: true).Should().Be(3);
        Obs(window.Slice("scalarU.miss"));

        var uncachedCmd = ScalarCommand();
        uncachedCmd.Cache = false;
        var uncachedPrep = _context.GetPreparedQueryCommand(uncachedCmd, false, false, CancellationToken.None);
        var count = _context.ExecuteScalar(uncachedPrep, new object[] { 4 }, throwIfNull: true);
        Obs(window.Slice("scalarU.uncached"));
        count.Should().Be(4);
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0,
            "the uncached terminal performs no lookup");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "the uncached terminal performs no publish");
    }

    // B02-MERGED-LAYOUT-IDENTITY: one outer expression, two layouts — merged (same
    // predicate instance twice, one placeholder) and split (distinct instances, two
    // placeholders). Each layout is its own plan variant: alternating A→B→A→B publishes
    // each variant once, then hits it without publish and without slot rejects; equal
    // split values bind on the split variant's hit.
    [Fact]
    public void MergedSlot_AlternatingLayoutsPublishOnceEachThenHit()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> MakeLowA(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        var sharedA = MakeLowA(2);
        QueryCommand<int> SharedCmdA() => _context.From<Row>()
            .Where(sharedA)
            .Where(sharedA)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        QueryCommand<int> DistinctCmdA(int a, int b) => _context.From<Row>()
            .Where(MakeLowA(a))
            .Where(MakeLowA(b))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        // A (merged) miss+publish; capture its plan identity.
        var prepA = _context.GetPreparedQueryCommand(SharedCmdA(), false, true, CancellationToken.None);
        var planA = BoundQueryInvocation<int>.GetPlan((BoundQueryInvocation<int>)prepA);
        prepA.ToList(_context, new object[0]).Should().Equal(2, 3, 4, 5);
        Obs(window.Slice("merged.A.miss"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);

        // B (split, different values) is its own variant: miss+publish, no reject.
        var prepB = _context.GetPreparedQueryCommand(DistinctCmdA(3, 5), false, true, CancellationToken.None);
        var planB = prepB is BoundQueryInvocation<int> boundB ? BoundQueryInvocation<int>.GetPlan(boundB) : null;
        planB.Should().NotBeNull("the split layout publishes its own canonical variant (baseline: execution-local only)");
        prepB.ToList(_context, new object[0]).Should().Equal(new[] { 5 });
        var bDelta = window.Delta();
        Obs(window.Slice("merged.B.miss"));
        planB!.GetHashCode().Should().NotBe(planA!.GetHashCode(),
            "merged and split layouts are distinct plan variants");
        bDelta.SlotRejects.Should().Be(0, "the split layout never reaches the merged binder");
        bDelta.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the split variant publishes its own plan");

        // A again: hit on the merged variant, same plan, no publish, no rejects.
        var prepA2 = _context.GetPreparedQueryCommand(SharedCmdA(), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan((BoundQueryInvocation<int>)prepA2).Should().BeSameAs(planA);
        prepA2.ToList(_context, new object[0]).Should().Equal(2, 3, 4, 5);
        var a2Delta = window.Delta();
        Obs(window.Slice("merged.A.hit"));
        a2Delta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        // B again with equal values: merged layout (one placeholder) — unified addressing
        // finds the shared merged variant (planA) regardless of search path and binds
        // through its binder by value equality.
        var prepB2 = _context.GetPreparedQueryCommand(DistinctCmdA(3, 3), false, true, CancellationToken.None);
        var planB2 = prepB2 is BoundQueryInvocation<int> boundB2 ? BoundQueryInvocation<int>.GetPlan(boundB2) : null;
        planB2.Should().BeSameAs(planA,
            "equal values hit the one merged canonical variant (round 10 unified addressing)");
        prepB2.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        var b2Delta = window.Delta();
        Obs(window.Slice("merged.B.hitEqual"));
        b2Delta.SlotRejects.Should().Be(0);
        b2Delta.BinderHits.Should().Be(0,
            "render-first hits bind from the rendered parameters of this preparation, not through the stored binder");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
        var prepB3 = _context.GetPreparedQueryCommand(DistinctCmdA(3, 3), false, true, CancellationToken.None);
        (prepB3 is BoundQueryInvocation<int> boundB3 ? BoundQueryInvocation<int>.GetPlan(boundB3) : null)
            .Should().BeSameAs(planA, "the merged repeat hits the same artifact");
        prepB3.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        var b3Delta = window.Delta();
        Obs(window.Slice("merged.B.hitEqualRepeat"));
        b3Delta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // B02-MERGED-LAYOUT-IDENTITY identification: the exact round-2 sequence
    // (shared-instance publish, distinct-equal, distinct-conflict) on final3.
    [Fact]
    public void MergedSlot_Round2SequenceOnFinal3()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> MakeLow(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        var shared = MakeLow(2);
        QueryCommand<int> SharedCmd() => _context.From<Row>()
            .Where(shared)
            .Where(shared)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        QueryCommand<int> DistinctCmd(int a, int b) => _context.From<Row>()
            .Where(MakeLow(a))
            .Where(MakeLow(b))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var prepShared = _context.GetPreparedQueryCommand(SharedCmd(), false, true, CancellationToken.None);
        var planShared = BoundQueryInvocation<int>.GetPlan((BoundQueryInvocation<int>)prepShared);
        prepShared.ToList(_context, new object[0]).Should().Equal(2, 3, 4, 5);
        Obs(window.Slice("r2seq.shared.miss"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);

        var prepEq = _context.GetPreparedQueryCommand(DistinctCmd(3, 3), false, true, CancellationToken.None);
        var planEq = prepEq is BoundQueryInvocation<int> boundEq ? BoundQueryInvocation<int>.GetPlan(boundEq) : null;
        prepEq.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 },
            "round-2 step 2 input (distinct equal) renders merged (one placeholder) on final3");
        var eqDelta = window.Delta();
        Obs(window.Slice("r2seq.distinctEqual"));
        eqDelta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "equal distinct instances hit the shared merged variant (unified addressing, round 10)");
        planEq.Should().BeSameAs(planShared,
            "one canonical merged variant regardless of search path (round 10)");
        planEq!.DbCommandParams.Count.Should().Be(1,
            "the equal rendering de-duplicated to one placeholder");

        var prepConflict = _context.GetPreparedQueryCommand(DistinctCmd(3, 5), false, true, CancellationToken.None);
        var planConflict = prepConflict is BoundQueryInvocation<int> boundConflict ? BoundQueryInvocation<int>.GetPlan(boundConflict) : null;
        planConflict.Should().NotBeNull("the split layout publishes its own variant");
        planConflict!.DbCommandParams.Count.Should().Be(2,
            "the split layout renders two placeholders");
        prepConflict.ToList(_context, new object[0]).Should().Equal(new[] { 5 },
            "round-2 step 3 input (distinct conflict) publishes its split variant on final3");
        var conflictDelta = window.Delta();
        Obs(window.Slice("r2seq.distinctConflict"));
        conflictDelta.SlotRejects.Should().Be(0,
            "no binder reject on final3 for the round-2 conflict input");
        conflictDelta.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the conflict layout is its own variant: miss+publish before lookup of any other cell");
        planConflict.Should().NotBeSameAs(planShared);

        // Repeat of the conflict input: hit on its own split variant, no publish/reject.
        var prepConflict2 = _context.GetPreparedQueryCommand(DistinctCmd(3, 5), false, true, CancellationToken.None);
        (prepConflict2 is BoundQueryInvocation<int> boundConflict2 ? BoundQueryInvocation<int>.GetPlan(boundConflict2) : null)
            .Should().BeSameAs(planConflict);
        prepConflict2.ToList(_context, new object[0]).Should().Equal(new[] { 5 });
        var repeatDelta = window.Delta();
        Obs(window.Slice("r2seq.distinctConflict.repeat"));
        repeatDelta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // B02-MERGED-LAYOUT-IDENTITY decisive alternation: three occurrences of one slot,
    // values [3,3,5] (renderer [0,0,1]) alternating with [3,5,3] (renderer [0,1,0])
    // at one structural fingerprint. Each layout publishes once and then hits its own
    // artifact with its own parameter values.
    [Fact]
    public void MergedSlot_Alternating335_353_EachLayoutOwnVariant()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> MakeOcc(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        List<int> Call(params int[] values)
        {
            var query = _context.From<Row>();
            foreach (var v in values)
                query = query.Where(MakeOcc(v));
            return query.OrderBy(x => x.Id).Select(x => x.Id).ToList();
        }

        Call(3, 3, 5).Should().Equal(new[] { 5 });
        Obs(window.Slice("occ335.first"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "[3,3,5] publishes its [0,0,1] variant once");

        Call(3, 5, 3).Should().Equal(new[] { 5 });
        Obs(window.Slice("occ353.first"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "[3,5,3] publishes its [0,1,0] variant once");

        Call(3, 3, 5).Should().Equal(new[] { 5 });
        var again335 = window.Delta();
        Obs(window.Slice("occ335.repeat"));
        again335.SlotRejects.Should().Be(0);
        again335.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "[3,3,5] repeat hits its own variant");

        Call(3, 5, 3).Should().Equal(new[] { 5 });
        var again353 = window.Delta();
        Obs(window.Slice("occ353.repeat"));
        again353.SlotRejects.Should().Be(0);
        again353.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "[3,5,3] repeat hits its own variant");
    }

    // B02-MERGED-LAYOUT-IDENTITY runtime confirmation (escalation): three occurrences
    // of one slot with values [3,3,5] — renderer groups [0,0,1] (2 placeholders) while
    // the claim-reconstructed binder groups [0,1,0]; the repeat call must hit its own
    // published variant without reject once layout assignment is the single source.
    [Fact]
    public void MergedSlot_ThreeOccurrences335_RepeatHitsOwnVariant()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> MakeLow335(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        List<int> Call335() => _context.From<Row>()
            .Where(MakeLow335(3))
            .Where(MakeLow335(3))
            .Where(MakeLow335(5))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        Call335().Should().Equal(new[] { 5 });
        Obs(window.Slice("occ335.first"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);

        Call335().Should().Equal(new[] { 5 });
        var second = window.Delta();
        Obs(window.Slice("occ335.repeat"));
        second.SlotRejects.Should().Be(0,
            "the repeat of [3,3,5] hits its own variant without binder reject");
        second.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // B02-VALUE-LIST-SOURCE-PARITY (one call, two sources, one slot): two value-list
    // sources from distinct instances of one holder class inside a single expression.
    [Fact]
    public void ValueListSource_TwoInstancesOneCall_BindsEachSource()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var ha = new ListHolder { Values = [1, 2] };
        var hb = new ListHolder { Values = [3, 4] };

        var rows = _context.From<Row>()
            .Where(x => ha.Values.Contains(x.Id) || hb.Values.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        Obs(window.Slice("vlsource.onecall"));
        rows.Should().Equal(new[] { 1, 2, 3, 4 },
            "each value-list source binds its own instance's elements");
    }

    private sealed class ListHolder
    {
        public List<int> Values { get; init; } = [];
    }

    // B02-VALUE-LIST-SOURCE-PARITY: a value-list source read from two distinct instances
    // of one holder class (same slot identity, different list contents). Each call must
    // bind its own instance's list (pair-verified against f168f38f).
    [Fact]
    public void ValueListSource_DistinctInstancesSameSlot_BindsEachCall()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var ha = new ListHolder { Values = [1, 2] };
        var hb = new ListHolder { Values = [3, 4] };

        List<int> Call(ListHolder holder) => _context.From<Row>()
            .Where(x => holder.Values.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        Call(ha).Should().Equal(1, 2);
        Obs(window.Slice("vlsource.a.miss"));

        Call(hb).Should().Equal(new[] { 3, 4 },
            "the second instance's list binds into its own slots on the hit");
        var hitDelta = window.Delta();
        Obs(window.Slice("vlsource.b.hit"));
        hitDelta.SlotRejects.Should().Be(0);

        Call(ha).Should().Equal(1, 2);
        Obs(window.Slice("vlsource.a2.hit"));
    }

    private enum ConvState
    {
        Closed,
        Active,
    }

    private sealed class EnumStringConverter : IPropertyValueConverter
    {
        public Type ProviderType => typeof(string);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model?.ToString();
        public object? ConvertFromProvider(object? provider)
            => provider is null ? null : Enum.Parse(typeof(ConvState), (string)provider);
    }

    [Table("b559c_conv")]
    private sealed class ConvEnumRow
    {
        public int Id { get; set; }

        [ValueConverter(typeof(EnumStringConverter))]
        public ConvState State { get; set; }
    }

    // B02-TRACE-MHU controlled pair: identical prepared scalar input in M, U and the
    // following H. The decoded variant is the same (same SQL/plan hash family); the
    // binding converter origin is visible in the *bind* window (BoundQueryInvocation
    // values are provider representations) before any execution, in all three modes.
    [Fact]
    public void TraceMhu_ConvertedEnumBind_MissUncachedHit()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b559c_conv (id integer primary key, state text); " +
                "insert into b559c_conv (id, state) values (1, 'Closed'), (2, 'Active'), (3, 'Closed');";
            setup.ExecuteNonQuery();
        }

        var captured = ConvState.Closed;
        QueryCommand<int> ConvCmd() => _context.From<ConvEnumRow>()
            .Where(x => x.State == captured)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        // M: lookup miss + publish; bind window (before execution) carries provider value.
        var missPrep = _context.GetPreparedQueryCommand(ConvCmd(), false, true, CancellationToken.None);
        var missBound = (BoundQueryInvocation<int>)missPrep;
        var missPlan = BoundQueryInvocation<int>.GetPlan(missBound)!;
        missBound.Values.Should().Equal(["Closed"],
            "miss binding converts the captured enum through the converter at bind time");
        Obs(window.Slice("traceMhu.missPrep"));
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(1);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);
        missPrep.ToList(_context, new object[0]).Should().Equal(1, 3);
        Obs(window.Slice("traceMhu.missExec"));

        // U: same input, no lookup/publish, same bind-converted values.
        var uncachedCmd = ConvCmd();
        var uncachedPrep = _context.GetPreparedQueryCommand(uncachedCmd, false, false, CancellationToken.None);
        ((DbPreparedQueryCommand<int>)uncachedPrep).DbCommandParams.Cast<System.Data.Common.DbParameter>().Select(pa => pa.Value)
            .Should().Equal(["Closed"],
            "uncached binding converts identically (only lookup/publish are excluded)");
        var uncachedPrepDelta = window.Delta();
        Obs(window.Slice("traceMhu.uncachedPrep"));
        uncachedPrepDelta.MapperHits.Should().Be(0,
            "U preparation performs no mapper-cache lookup (round 8: local build only)");
        uncachedPrepDelta.Builds.Should().BeGreaterThanOrEqualTo(1,
            "U preparation builds its mapper artifact locally without consulting the cache");
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        // U receipt (round 6): execute the uncached preparation to completion on the
        // same inputs/data as M and H; the store still holds the M plan afterwards and
        // the U artifact is a distinct instance with the same decoded hash.
        var uncachedPlan = (DbPreparedQueryCommand<int>)uncachedPrep;
        var uncachedRows = uncachedPrep.ToList(_context, new object[0]);
        var uncachedExecDelta = window.Delta();
        Obs(window.Slice("traceMhu.uncachedExec"));
        uncachedRows.Should().Equal(new[] { 1, 3 },
            "U execution returns the same receipt (values/types) as M and H");
        uncachedPlan.Should().NotBeSameAs(missPlan,
            "U materializes its own execution-local artifact instance");
        uncachedExecDelta.Builds.Should().Be(0,
            "U execution reuses the already-built materializer (no rebuild)");

        // H: same decoded variant -> same canonical plan; layout bind in prep window.
        var hitPrep = _context.GetPreparedQueryCommand(ConvCmd(), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan((BoundQueryInvocation<int>)hitPrep).Should().BeSameAs(missPlan,
            "M/U/H share one decoded variant; H reuses the published artifact");
        var hitDelta = window.Delta();
        ((BoundQueryInvocation<int>)hitPrep).Values.Should().Equal(["Closed"],
            "hit binding replays the converter's provider value from the slot");
        Obs(window.Slice("traceMhu.hitPrep"));
        hitDelta.MapperHits.Should().Be(0,
            "H preparation does not consult the mapper cache (stored delegate reused directly)");
        hitDelta.LayoutBinds.Should().BeGreaterThanOrEqualTo(1,
            "the hit binds through the slot layout in the preparation window, before execution");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
        hitPrep.ToList(_context, new object[0]).Should().Equal(1, 3);
        Obs(window.Slice("traceMhu.hitExec"));
    }

    [Table("b559c_parent_i")]
    private sealed class EagerParentInt
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public List<EagerChildInt> Children { get; set; } = [];
    }

    [Table("b559c_child_i")]
    private sealed class EagerChildInt
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
    }

    // B02-PAIR-EXCEPTIONS (supported eager conversion): split eager loading with
    // matching int keys succeeds with equal values (pair-verified on f168f38f).
    [Fact]
    public void EagerLoadSplit_MatchingKeys_ValuesEqual()
    {
        _context.From<EagerParentInt>(builder => builder
            .HasMany(parent => parent.Children, child => new { child.ParentId }, parent => new { parent.Id }));

        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b559c_parent_i (Id integer primary key, Name text); " +
                "create table b559c_child_i (Id integer primary key, ParentId integer); " +
                "insert into b559c_parent_i (Id, Name) values (1, 'p1'), (2, 'p2'); " +
                "insert into b559c_child_i (Id, ParentId) values (10, 1), (11, 1), (12, 2);";
            setup.ExecuteNonQuery();
        }

        var parents = _context.From<EagerParentInt>()
            .LoadWith(x => x.Children, EagerLoadMode.SplitQuery)
            .OrderBy(x => x.Id)
            .ToList();

        parents.Select(p => p.Children.Count).Should().Equal(new[] { 2, 1 },
            "split eager loading matches children to parents identically");
        parents.SelectMany(p => p.Children.Select(c => c.Id)).Should().Equal(10, 11, 12);
    }

    // B02-BINDER-REJECT characterization: a captured collection whose getter toggles
    // length per read. Shape evaluation folds the length into the plan key and hands
    // its snapshot partition to the binder, so each call binds its own snapshot as its
    // own variant (miss+publish on length change) — no within-call disagreement reaches
    // the binder, and no reject is manufactured.
    [Fact]
    public void ToggleCollectionGetter_SnapshotBindsLengthIsVariant()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var holder = new ToggleHolder();
        List<int> Call() => _context.From<Row>()
            .Where(x => holder.Values.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .ToList();

        Call().Should().Equal(1, 2);
        Obs(window.Slice("toggle.first"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);

        Call().Should().Equal(new[] { 1, 2, 3 },
            "the toggled length is a new variant bound from its own snapshot");
        var second = window.Delta();
        Obs(window.Slice("toggle.second"));
        second.SlotRejects.Should().Be(0);
        second.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the new length publishes as its own variant");
    }

    // B02-BINDER-REJECT pair cell: one shared QueryCommand instance prepared, then its
    // captured list mutated, then prepared again on the same instance. The refresh folds
    // the new length into identity, so the repeat is a new-variant miss with current
    // values — never a stale snapshot and never a binder reject.
    [Fact]
    public void SharedCommandCapturedListMutated_PreparesAsNewVariant()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var ids = new List<int> { 1, 2 };
        QueryCommand<int> Shared() => _context.From<Row>()
            .Where(x => ids.Contains(x.Id))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var command = Shared();
        var prep1 = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        prep1.ToList(_context, new object[0]).Should().Equal(1, 2);
        Obs(window.Slice("sharedmut.first"));

        ids.Add(3);
        var prep2 = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
        prep2.ToList(_context, new object[0]).Should().Equal(new[] { 1, 2, 3 },
            "the mutated capture binds its current elements as a new variant");
        var delta = window.Delta();
        Obs(window.Slice("sharedmut.second"));
        delta.SlotRejects.Should().Be(0);
        delta.BinderRejected.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the refreshed length publishes as its own variant");
    }

    [Table("b559c_parent")]
    private sealed class EagerParent
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public List<EagerChild> Children { get; set; } = [];
    }

    [Table("b559c_child")]
    private sealed class EagerChild
    {
        public int Id { get; set; }
        public long ParentId { get; set; }
    }

    // B02-PAIR-EXCEPTIONS (eager conversion): a mismatched int-key/long-FK relationship
    // is refused at metadata resolution with NotSupportedException — identical on
    // f168f38f and the candidate (pair run). The split-eager ConvertValue site itself now
    // delegates to the canonical RawValueConverter (round 1); its reachable conversions
    // (numeric/string/bool) keep the former ChangeType semantics via the shared fallback.
    [Fact]
    public void EagerLoadKeyConversion_MismatchedKeyTypesRefusedAtResolution()
    {
        _context.From<EagerParent>(builder => builder
            .HasMany(parent => parent.Children, child => new { child.ParentId }, parent => new { parent.Id }));

        FluentActions.Invoking(() => _context.From<EagerParent>()
                .LoadWith(x => x.Children, EagerLoadMode.SplitQuery)
                .ToList())
            .Should().Throw<NotSupportedException>(
                "mismatched principal/foreign key types are refused at resolution, before any SQL");
    }

    private sealed class UpperTrimConverter : IPropertyValueConverter
    {
        public Type ProviderType => typeof(string);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => (model as string)?.Trim().ToUpperInvariant();
        public object? ConvertFromProvider(object? provider) => provider;
    }

    [Table("b559c_norm")]
    private sealed class ConvNormRow
    {
        public int Id { get; set; }

        [ValueConverter(typeof(UpperTrimConverter))]
        public string? State { get; set; }
    }

    // B02-NORMALIZED-LAYOUT-PARITY: two occurrences of one slot whose RAW values differ
    // but whose converter-normalized provider values are equal (" closed " vs "CLOSED"
    // both normalize to "CLOSED"). The renderer de-duplicates by normalized value
    // (1 placeholder); the round-5 stamp groups by raw value equality (2 groups).
    // Equal-first order: call 1 publishes the 1-placeholder plan under the split stamp;
    // call 2 (genuinely distinct normalized values) must get its own variant.
    [Fact]
    public void NormalizedLayout_EqualFirstPoisonsSplitStamp()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b559c_norm (Id integer primary key, State text); " +
                "insert into b559c_norm (Id, State) values (1, 'CLOSED'), (2, 'CLOSED'), (3, 'OPEN');";
            setup.ExecuteNonQuery();
        }

        static Expression<Func<ConvNormRow, bool>> StateIs(string value)
        {
            var threshold = value;
            return x => x.State == threshold;
        }

        QueryCommand<int> DistinctCmd(string a, string b) => _context.From<ConvNormRow>()
            .Where(StateIs(a))
            .Where(StateIs(b))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var prepEq = _context.GetPreparedQueryCommand(DistinctCmd(" closed ", "CLOSED"), false, true, CancellationToken.None);
        var planEq = prepEq is BoundQueryInvocation<int> boundEq ? BoundQueryInvocation<int>.GetPlan(boundEq) : null;
        prepEq.ToList(_context, new object[0]).Should().Equal(new[] { 1, 2 },
            "both occurrences normalize to CLOSED and match the CLOSED rows");
        Obs(window.Slice("normproof.equalFirst"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);
        planEq!.DbCommandParams.Count.Should().Be(1,
            "renderer de-duplicated the normalized-equal occurrences to one placeholder");

        var prepConflict = _context.GetPreparedQueryCommand(DistinctCmd("closed", "open"), false, true, CancellationToken.None);
        var planConflict = prepConflict is BoundQueryInvocation<int> boundConflict ? BoundQueryInvocation<int>.GetPlan(boundConflict) : null;
        prepConflict.ToList(_context, new object[0]).Should().BeEmpty(
            "no row is both CLOSED and OPEN");
        var conflictDelta = window.Delta();
        Obs(window.Slice("normproof.conflict") +
            $" paramsEq={planEq.DbCommandParams.Count} paramsConflict={planConflict?.DbCommandParams.Count} samePlan={ReferenceEquals(planConflict, planEq)}" +
            $" conflictParamNames=[{string.Join(",", planConflict!.DbCommandParams.Cast<System.Data.Common.DbParameter>().Select(pa => pa.ParameterName))}]" +
            $" conflictSql=[{planConflict.CommandText}]");
        conflictDelta.SlotRejects.Should().Be(0,
            "the conflict layout must publish its own variant, not reject against the equal-first plan");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the conflict layout publishes its own two-placeholder variant");
        planConflict.Should().NotBeSameAs(planEq);
        planConflict!.CommandText.Should().Contain("threshold_1",
            "the conflict layout renders a second distinct placeholder");
        planEq.CommandText.Should().NotContain("threshold_1",
            "the normalized-equal layout renders one shared placeholder");

        // Repeat of the conflict input: hit on its own variant.
        var prepConflict2 = _context.GetPreparedQueryCommand(DistinctCmd("closed", "open"), false, true, CancellationToken.None);
        (prepConflict2 is BoundQueryInvocation<int> boundConflict2 ? BoundQueryInvocation<int>.GetPlan(boundConflict2) : null)
            .Should().BeSameAs(planConflict);
        var repeatDelta = window.Delta();
        Obs(window.Slice("normproof.conflictRepeat"));
        repeatDelta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);

        // Conflict-first order (fresh cache): conflict publishes the two-placeholder
        // variant; the normalized-equal input then publishes/hits the merged variant
        // without reject, and both repeats hit their own artifacts.
        ResetCaches();
        window.Reset();

        var prepConflictFirst = _context.GetPreparedQueryCommand(DistinctCmd("closed", "open"), false, true, CancellationToken.None);
        var planConflictFirst = prepConflictFirst is BoundQueryInvocation<int> boundCf ? BoundQueryInvocation<int>.GetPlan(boundCf) : null;
        prepConflictFirst.ToList(_context, new object[0]).Should().BeEmpty();
        Obs(window.Slice("normproof.conflictFirst"));
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1);
        planConflictFirst!.CommandText.Should().Contain("threshold_1",
            "conflict-first renders two distinct placeholders");

        var prepEqSecond = _context.GetPreparedQueryCommand(DistinctCmd(" closed ", "CLOSED"), false, true, CancellationToken.None);
        prepEqSecond.ToList(_context, new object[0]).Should().Equal(new[] { 1, 2 });
        var eqSecondDelta = window.Delta();
        Obs(window.Slice("normproof.equalSecond"));
        eqSecondDelta.SlotRejects.Should().Be(0,
            "normalized-equal after conflict-first must not reject against the split variant");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(1,
            "the merged (normalized-equal) layout publishes its own variant");

        var prepEqRepeat = _context.GetPreparedQueryCommand(DistinctCmd(" closed ", "CLOSED"), false, true, CancellationToken.None);
        prepEqRepeat.ToList(_context, new object[0]).Should().Equal(new[] { 1, 2 });
        var eqRepeatDelta = window.Delta();
        Obs(window.Slice("normproof.equalRepeat"));
        eqRepeatDelta.SlotRejects.Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "the normalized-equal repeat hits its own variant");
    }

    // B02-U-MAPPER-CACHE-LOOKUP: an uncached preparation neither looks up nor publishes
    // the mapper artifact — on a cold cache (U first: local build, nothing published, so
    // the following M builds again) and on a warm cache (U still builds locally with
    // mapperHits=0). The following H on the shared command still hits the M plan.
    [Fact]
    public void UncachedMapper_NoLookupNoPublish_ColdAndWarm()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        // Cold: U first — local build only, no mapper lookup, nothing published.
        var coldCmd = IdListCommand();
        coldCmd.Cache = false;
        var coldPrep = _context.GetPreparedQueryCommand(coldCmd, false, false, CancellationToken.None);
        var coldDelta = window.Delta();
        Obs(window.Slice("umapper.coldUPrep"));
        coldDelta.MapperHits.Should().Be(0, "cold U performs no mapper-cache lookup");
        coldDelta.Builds.Should().BeGreaterThanOrEqualTo(1, "cold U builds its mapper locally");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
        coldPrep.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("umapper.coldUExec"));

        // M after cold U: mapper cache is still cold (U published nothing) -> build again.
        var missPrep = _context.GetPreparedQueryCommand(IdListCommand(), false, true, CancellationToken.None);
        var missPlan = BoundQueryInvocation<int>.GetPlan(missPrep);
        var missDelta = window.Delta();
        Obs(window.Slice("umapper.missPrep"));
        missDelta.MapperHits.Should().Be(0, "cold U did not publish into the mapper cache");
        missDelta.Builds.Should().BeGreaterThanOrEqualTo(1, "M builds (and publishes) the mapper artifact");
        missPrep.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("umapper.missExec"));

        // Warm: U again — mapper cache warm from M, still no lookup (local build).
        var warmCmd = IdListCommand();
        warmCmd.Cache = false;
        var warmPrep = _context.GetPreparedQueryCommand(warmCmd, false, false, CancellationToken.None);
        var warmDelta = window.Delta();
        Obs(window.Slice("umapper.warmUPrep"));
        warmDelta.MapperHits.Should().Be(0,
            "warm U performs no mapper-cache lookup despite the warm cache");
        warmDelta.Builds.Should().BeGreaterThanOrEqualTo(1,
            "warm U builds its mapper locally");
        window.Stages(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(0);
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
        warmPrep.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("umapper.warmUExec"));

        // H on a fresh equivalent command still finds the M plan with current binding.
        var hitPrep = _context.GetPreparedQueryCommand(IdListCommand(), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan(hitPrep).Should().BeSameAs(missPlan);
        hitPrep.ToList(_context, new object[] { 4 }).Should().Equal(4, 5);
        Obs(window.Slice("umapper.hit"));
    }

    // B02-MERGED-LAYOUT-IDENTITY disposition (round 9): decoded identity components of
    // the three R2Seq variants (shared merged, distinct-equal, distinct-conflict) read
    // off the published plans via reflection — which key components actually differ.
    [Fact]
    public void R2SeqVariantIdentities_DiagnosticTable()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        static Expression<Func<Row, bool>> MakeLowDiag(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        var shared = MakeLowDiag(2);
        QueryCommand<int> SharedCmd() => _context.From<Row>()
            .Where(shared)
            .Where(shared)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        QueryCommand<int> DistinctCmd(int a, int b) => _context.From<Row>()
            .Where(MakeLowDiag(a))
            .Where(MakeLowDiag(b))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        static string Describe(QueryCommand cmd, string label)
        {
            cmd.PrepareCommand(false, CancellationToken.None);
            var analysis = cmd.EnsureAnalysis();
            var stamp = QueryPlan.ComputeLayout(analysis, cmd).Stamp;
            return $"{label}: stamp={stamp} captures={analysis.Captures.Length}";
        }

        static string PlanInfo(object plan)
        {
            var t = plan.GetType();
            object? Field(string name) => t.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(plan);
            var sql = Field("_sql");
            var stamp = Field("_layoutStamp");
            var rendered = Field("_renderedShape");
            var shape = Field("_shape");
            var fp = shape?.GetType().GetProperty("Fingerprint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(shape)
                ?? shape?.GetType().GetField("Fingerprint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(shape);
            return $"hash={plan.GetHashCode()} sql={(sql is null ? "<null>" : $"[{sql}]")} stamp={stamp} renderedShape={(rendered is null ? "null" : "present")} fingerprint={fp}";
        }

        static string CandidateInfo(QueryCommand cmd, string label)
        {
            cmd.PrepareCommand(false, CancellationToken.None);
            var candidate = cmd.GetOrCreatePlanKey(null);
            return $"{label}Candidate: {PlanInfo(candidate)}";
        }

        var prepShared = _context.GetPreparedQueryCommand(SharedCmd(), false, true, CancellationToken.None);
        var planShared = BoundQueryInvocation<int>.GetPlan(prepShared)!;
        prepShared.ToList(_context, new object[0]).Should().Equal(2, 3, 4, 5);
        Obs(window.Slice("diag.shared") + " " + Describe(SharedCmd(), "shared") + " | " + CandidateInfo(SharedCmd(), "shared") + " | " + PlanInfo(planShared) +
            $" | commandText=[{planShared.CommandText}] params=[{string.Join(",", planShared.DbCommandParams.Cast<System.Data.Common.DbParameter>().Select(pa => pa.ParameterName + "=" + pa.Value))}]");

        var prepEq = _context.GetPreparedQueryCommand(DistinctCmd(3, 3), false, true, CancellationToken.None);
        var planEq = BoundQueryInvocation<int>.GetPlan(prepEq);
        prepEq.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        Obs(window.Slice("diag.distinctEqual") + " " + Describe(DistinctCmd(3, 3), "distinctEqual") + " | " + CandidateInfo(DistinctCmd(3, 3), "distinctEqual") + " | " + PlanInfo(planEq!) +
            $" | commandText=[{planEq!.CommandText}] params=[{string.Join(",", planEq.DbCommandParams.Cast<System.Data.Common.DbParameter>().Select(pa => pa.ParameterName + "=" + pa.Value))}] sameAsShared={ReferenceEquals(planEq, planShared)}");

        var prepConflict = _context.GetPreparedQueryCommand(DistinctCmd(3, 5), false, true, CancellationToken.None);
        var planConflict = BoundQueryInvocation<int>.GetPlan(prepConflict);
        prepConflict.ToList(_context, new object[0]).Should().Equal(new[] { 5 });
        Obs(window.Slice("diag.distinctConflict") + " " + Describe(DistinctCmd(3, 5), "distinctConflict") + " | " + CandidateInfo(DistinctCmd(3, 5), "distinctConflict") + " | " + PlanInfo(planConflict!) +
            $" | commandText=[{planConflict!.CommandText}] params=[{string.Join(",", planConflict.DbCommandParams.Cast<System.Data.Common.DbParameter>().Select(pa => pa.ParameterName + "=" + pa.Value))}] sameAsShared={ReferenceEquals(planConflict, planShared)} sameAsEq={ReferenceEquals(planConflict, planEq)}");
    }

    private sealed class ThrowingHolder
    {
        public int Value => throw new InvalidOperationException("getter-boom");
    }

    // B02-TRACE-MHU throwing-getter parity: a capture getter that throws surfaces the
    // same exception type at preparation/render on f168 and the candidate (pair run in
    // the baseline export); stamp grouping never swallows it into a different stage.
    [Fact]
    public void ThrowingGetter_SurfacesAtPreparation()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var holder = new ThrowingHolder();
        FluentActions.Invoking(() => _context.From<Row>()
                .Where(x => x.Id >= holder.Value)
                .Select(x => x.Id)
                .ToList())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*getter-boom*");

        Obs(window.Slice("throwingGetter.candidate"));
        window.Stages(QueryIrDiagnostics.Stage.ExecutionStarted).Should().Be(0,
            "the getter throws during preparation/render, before any execution starts");
        window.Stages(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0);
    }

    // B-02.1 reverse warmup (round 11): distinctEqual FIRST from an empty store
    // (render-first publication), then the shared-instance form must find the SAME
    // canonical plan (BeSameAs) with no second publication and bind by equality.
    // Total PlanPublish across the whole sequence must be exactly 1.
    [Fact]
    public void MergedEqual_ReverseWarmup_OnePublicationSamePlan()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();
        var publishes = 0;

        static Expression<Func<Row, bool>> MakeLowRev(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        var shared = MakeLowRev(2);
        QueryCommand<int> SharedCmd() => _context.From<Row>()
            .Where(shared)
            .Where(shared)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        QueryCommand<int> DistinctCmd(int a, int b) => _context.From<Row>()
            .Where(MakeLowRev(a))
            .Where(MakeLowRev(b))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        // distinctEqual first: render-first publication of the merged layout.
        var prepEq = _context.GetPreparedQueryCommand(DistinctCmd(3, 3), false, true, CancellationToken.None);
        var planEq = BoundQueryInvocation<int>.GetPlan(prepEq);
        prepEq.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        var eqDelta = window.Delta();
        Obs(window.Slice("revwarm.distinctEqualFirst"));
        publishes += window.Stages(QueryIrDiagnostics.Stage.PlanPublish);
        eqDelta.SlotRejects.Should().Be(0);
        planEq!.DbCommandParams.Count.Should().Be(1,
            "distinct-equal renders one merged placeholder");

        // shared second: same canonical variant via the fingerprint path — hit, bind
        // by equality through the stored binder, current threshold (2) values win.
        var prepShared = _context.GetPreparedQueryCommand(SharedCmd(), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan(prepShared).Should().BeSameAs(planEq,
            "reverse warmup finds the one canonical merged plan regardless of search path");
        prepShared.ToList(_context, new object[0]).Should().Equal(new[] { 2, 3, 4, 5 },
            "shared form binds its current threshold (2), not the published 3");
        var sharedDelta = window.Delta();
        Obs(window.Slice("revwarm.sharedSecond"));
        publishes += window.Stages(QueryIrDiagnostics.Stage.PlanPublish);
        sharedDelta.SlotRejects.Should().Be(0);
        sharedDelta.BinderHits.Should().Be(0,
            "the fingerprint-hit on a rendered variant binds from this invocation's own render (no stored binder)");

        // Repeats of both forms: hit, still exactly one publication in total.
        var prepEq2 = _context.GetPreparedQueryCommand(DistinctCmd(3, 3), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan(prepEq2).Should().BeSameAs(planEq);
        prepEq2.ToList(_context, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        publishes += window.Stages(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("revwarm.distinctEqualRepeat"));

        var prepShared2 = _context.GetPreparedQueryCommand(SharedCmd(), false, true, CancellationToken.None);
        BoundQueryInvocation<int>.GetPlan(prepShared2).Should().BeSameAs(planEq);
        prepShared2.ToList(_context, new object[0]).Should().Equal(new[] { 2, 3, 4, 5 });
        publishes += window.Stages(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("revwarm.sharedRepeat"));

        publishes.Should().Be(1,
            "exactly one publication across the whole reverse-warmup sequence");
    }

    // B-02.1 concurrent boundary (round 11): barrier-synchronized first preparations
    // via both search paths (shared fingerprint-path vs distinctEqual render-first)
    // on an empty store converge on ONE retained publication; transient builds may
    // be two, retained plans must be one, and later calls via both paths hit it.
    [Fact]
    public async Task MergedEqual_ConcurrentFirstCalls_OneRetainedPlan()
    {
        ResetCaches();

        static Expression<Func<Row, bool>> MakeLowConc(int value)
        {
            var threshold = value;
            return x => x.Id >= threshold;
        }

        var shared = MakeLowConc(2);
        QueryCommand<int> SharedCmd(SqliteDataContext ctx) => ctx.From<Row>()
            .Where(shared)
            .Where(shared)
            .OrderBy(x => x.Id)
            .Select(x => x.Id);
        QueryCommand<int> DistinctCmd(SqliteDataContext ctx) => ctx.From<Row>()
            .Where(MakeLowConc(3))
            .Where(MakeLowConc(3))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        static (SqliteConnection Conn, SqliteDataContext Ctx) NewContext()
        {
            var conn = new SqliteConnection("Data Source=:memory:");
            conn.Open();
            using (var setup = conn.CreateCommand())
            {
                setup.CommandText =
                    "create table b559c_row (id integer primary key, value integer, name text); " +
                    "insert into b559c_row (id, value, name) values (1, 10, 'a'), (2, 20, null), (3, 30, 'c'), (4, 40, 'd'), (5, 50, 'e');";
                setup.ExecuteNonQuery();
            }
            return (conn, new SqliteDataContext(conn, new DataContextBuilder()));
        }

        var (connA, ctxA) = NewContext();
        var (connB, ctxB) = NewContext();
        using var _da = connA;
        using var _db = connB;
        using var ctxAOwner = ctxA;
        using var ctxBOwner = ctxB;

        var gate = new ManualResetEventSlim(false);
        var builds0 = RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

        (IPreparedQueryCommand<int> Prep, int Publishes) Run(string label, Func<IPreparedQueryCommand<int>> prepare)
        {
            var stages = new List<QueryIrDiagnostics.Stage>();
            using var scope = QueryIrDiagnostics.Observe(e => stages.Add(e.Stage));
            gate.Wait();
            var prep = prepare();
            Console.Out.WriteLine($"CONC[{label}] publishes={stages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish)} stages=[{string.Join(",", stages)}]");
            return (prep, stages.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish));
        }

        var taskA = Task.Run(() => Run("shared", () => ctxA.GetPreparedQueryCommand(SharedCmd(ctxA), false, true, CancellationToken.None)));
        var taskB = Task.Run(() => Run("distinctEqual", () => ctxB.GetPreparedQueryCommand(DistinctCmd(ctxB), false, true, CancellationToken.None)));
        gate.Set();
        var results = await Task.WhenAll(taskA, taskB);
        var transientBuilds = (RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds) - builds0;

        var planA = BoundQueryInvocation<int>.GetPlan(results[0].Prep);
        var planB = BoundQueryInvocation<int>.GetPlan(results[1].Prep);
        var totalPublishes = results[0].Publishes + results[1].Publishes;
        totalPublishes.Should().Be(1,
            $"concurrent first calls publish exactly one canonical plan (transient builds may be two; observed buildsΔ={transientBuilds})");
        planB.Should().BeSameAs(planA,
            "both concurrent paths converge on the same retained plan instance");

        // Subsequent calls via both paths hit the retained plan without new publication.
        var events = new List<QueryIrDiagnostics.Stage>();
        using (QueryIrDiagnostics.Observe(e => events.Add(e.Stage)))
        {
            var againA = ctxA.GetPreparedQueryCommand(SharedCmd(ctxA), false, true, CancellationToken.None);
            BoundQueryInvocation<int>.GetPlan(againA).Should().BeSameAs(planA);
            againA.ToList(ctxA, new object[0]).Should().Equal(2, 3, 4, 5);

            var againB = ctxB.GetPreparedQueryCommand(DistinctCmd(ctxB), false, true, CancellationToken.None);
            BoundQueryInvocation<int>.GetPlan(againB).Should().BeSameAs(planA);
            againB.ToList(ctxB, new object[0]).Should().Equal(new[] { 3, 4, 5 });
        }
        events.Count(s => s == QueryIrDiagnostics.Stage.PlanPublish).Should().Be(0,
            "no further publication after convergence");
    }

    private sealed class ToggleHolder
    {
        public int Reads;
        public List<int> Values => (++Reads % 2 == 1) ? new List<int> { 1, 2 } : new List<int> { 1, 2, 3 };
    }
}
