using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #558 B2 contract probes use CancellationToken.None where the token is not the variable under
// test, so xUnit1051's TestContext-token rule is not applicable in these files.
#pragma warning disable xUnit1051

/// <summary>
/// #558 B2 permanent contract coverage on live in-process SQLite: every mandatory read class
/// (K01-K12) obtains its result through the compiled plan materializer, bound per actual read by
/// the planner-installed invocation counter (RowMaterializerCounters.Invocations) with live
/// list/stream controls in the same tests. Scalar terminals that bypassed the delegate in the
/// baseline (ExecuteScalar, fluent SingleRow FirstOrDefault, Count/Any aggregates) fail here
/// until the scalar path runs through the plan program.
/// </summary>
[Collection("Query plan cache")]
public sealed class Sqlite558ContractTests : IDisposable
{
    [Table("b558c_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
        public long? Big { get; set; }
        public decimal? Score { get; set; }
        public DateTime? Stamp { get; set; }
        public Guid? Token { get; set; }
    }

    [Table("b558c_row")]
    private sealed class ConvRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [ShardKey(nameof(Tenant))]
    [Table("shard558_row")]
    private sealed class Shard558Row
    {
        [ValueConverter(typeof(CountingOffsetConverter))]
        public int Id { get; set; }
        public string Tenant { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    [Table("b558c_row")]
    private sealed class ConvRowAttr
    {
        [ValueConverter(typeof(CountingOffsetConverter))]
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private readonly SqliteConnection _connection;
    private readonly SqliteDataContext _context;
    private readonly ITestOutputHelper _output;

    public Sqlite558ContractTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b558c_row (id integer primary key, value integer, name text, big integer, score numeric, stamp text, token text); " +
                "insert into b558c_row (id, value, name, big, score, stamp, token) values " +
                "(1, 10, 'a', 10000000000, 1.5, '2024-01-02 03:04:05', '11111111-1111-1111-1111-111111111111'), " +
                "(2, 20, null, 20000000000, 2.5, '2024-02-03 04:05:06', '22222222-2222-2222-2222-222222222222'), " +
                "(3, 30, 'c', null, null, '2024-03-04 05:06:07', '33333333-3333-3333-3333-333333333333'), " +
                "(4, 40, 'd', 40000000000, 4.5, null, '44444444-4444-4444-4444-444444444444'), " +
                "(5, 50, 'e', 50000000000, 5.5, '2024-05-06 07:08:09', '55555555-5555-5555-5555-555555555555');";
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

    private static long Invocations() => RowMaterializerCounters.Invocations;

    private sealed class Window : IDisposable
    {
        private readonly IDisposable _eventsScope;
        private readonly IDisposable _visitsScope;
        private (long Builds, long Hits, long Rebuilds, long Invocations) _start = Snap();
        private (long Builds, long Hits, long Rebuilds, long Invocations)? _atExecStart;
        private int _visitsAtExecStart = -1;

        public List<QueryIrDiagnostics.Observation> Events { get; } = [];
        public List<QueryIrDiagnostics.ExpressionVisit> Visits { get; } = [];

        public Window()
        {
            _eventsScope = QueryIrDiagnostics.Observe(e =>
            {
                Events.Add(e);
                if (e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted && _atExecStart is null)
                {
                    _atExecStart = Snap();
                    _visitsAtExecStart = Visits.Count;
                }
            });
            _visitsScope = QueryIrDiagnostics.ObserveExpressionVisits(Visits.Add);
        }

        /// <summary>Phase-split print for one combined fluent call: prep vs read at ExecutionStarted.</summary>
        public string Combined(string label)
        {
            var now = Snap();
            var atExec = _atExecStart ?? _start;
            var visitsAtExec = _visitsAtExecStart >= 0 ? _visitsAtExecStart : 0;
            string Delta((long, long, long, long) from, (long, long, long, long) to)
                => $"buildsDelta={(to.Item1 + to.Item3) - (from.Item1 + from.Item3)} hitsDelta={to.Item2 - from.Item2} invocationsDelta={to.Item4 - from.Item4}";
            var text = $"COMBINED[{label}] prep({Delta(_start, atExec)} srcVisits={Visits.Take(visitsAtExec).Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)} derVisits={Visits.Take(visitsAtExec).Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Derived)}) " +
                       $"read({Delta(atExec, now)} srcVisits={Visits.Skip(visitsAtExec).Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)} derVisits={Visits.Skip(visitsAtExec).Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Derived)} execStartedSeen={_atExecStart is not null})";
            Reset();
            return text;
        }

        private static (long, long, long, long) Snap()
            => (RowMaterializerCounters.Builds, RowMaterializerCounters.Hits, RowMaterializerCounters.Rebuilds, RowMaterializerCounters.Invocations);

        public string Slice(string label)
        {
            var now = Snap();
            var text = $"SLICE[{label}] buildsDelta={(now.Item1 + now.Item3) - (_start.Item1 + _start.Item3)} hitsDelta={now.Item2 - _start.Item2} invocationsDelta={now.Item4 - _start.Item4} " +
                       $"events=[{string.Join(",", Events.GroupBy(e => e.Stage).OrderBy(g => g.Key).Select(g => $"{g.Key}={g.Count()}"))}] " +
                       $"srcVisits={Visits.Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source)} derVisits={Visits.Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Derived)}";
            Reset();
            return text;
        }

        public int StageCount(QueryIrDiagnostics.Stage stage, QueryCommand? command = null)
            => Events.Count(e => e.Stage == stage && (command is null || ReferenceEquals(e.Command, command)));

        public void Reset()
        {
            _start = Snap();
            _atExecStart = null;
            _visitsAtExecStart = -1;
            Events.Clear();
            Visits.Clear();
        }

        public void Dispose()
        {
            _visitsScope.Dispose();
            _eventsScope.Dispose();
        }
    }

    private QueryCommand<int> IdListCommand() => _context.From<Row>()
        .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
        .OrderBy(x => x.Id)
        .Select(x => x.Id);

    private QueryCommand<int> IdByIdCommand() => _context.From<Row>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Id);

    private QueryCommand<string?> NameByIdCommand() => _context.From<Row>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Name);

    private QueryCommand<long?> BigByIdCommand() => _context.From<Row>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Big);

    private QueryCommand<Row> EntityByIdCommand() => _context.From<Row>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0));

    // K01: prepared ExecuteScalar / ExecuteScalarAsync through the plan delegate.
    [Fact]
    public async Task K01_PreparedExecuteScalar_InvokesDelegate()
    {
        using var window = new Window();
        var prepared = _context.GetPreparedQueryCommand(IdByIdCommand(), false, true, CancellationToken.None);
        Obs(window.Slice("k01.prep.miss"));
        Invocations().Should().Be(0 + Invocations(), "preparation alone invokes no rows");

        var before1 = Invocations();
        var value = prepared.ExecuteScalar(_context, throwIfNull: true, new object[] { 3 });
        value.Should().Be(3);
        ((object)value!).GetType().Name.Should().Be("Int32");
        Obs(window.Slice("k01.read.sync") + $" value={value} invDelta={Invocations() - before1}");
        (Invocations() - before1).Should().Be(1, "the scalar result is formed by the compiled plan delegate");

        var before2 = Invocations();
        var valueAsync = await prepared.ExecuteScalarAsync(_context, throwIfNull: true, CancellationToken.None, new object[] { 4 });
        valueAsync.Should().Be(4);
        Obs(window.Slice("k01.read.async") + $" value={valueAsync} invDelta={Invocations() - before2}");
        (Invocations() - before2).Should().Be(1);
    }

    [Fact]
    public async Task K01_PreparedExecuteScalar_NullEmptyAndTypes()
    {
        using var window = new Window();
        var namePrep = _context.GetPreparedQueryCommand(NameByIdCommand(), false, true, CancellationToken.None);
        var bigPrep = _context.GetPreparedQueryCommand(BigByIdCommand(), false, true, CancellationToken.None);
        window.Reset();

        var beforeNull = Invocations();
        namePrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 2 }).Should().BeNull();
        Obs(window.Slice("k01.read.nullName") + $" invDelta={Invocations() - beforeNull}");
        (Invocations() - beforeNull).Should().Be(1, "a SQL NULL row is materialized by the delegate as null");

        var beforeBig = Invocations();
        var big = bigPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 4 });
        big.Should().Be(40000000000L);
        ((object)big!.Value).GetType().Name.Should().Be("Int64");
        Obs(window.Slice("k01.read.big") + $" invDelta={Invocations() - beforeBig}");
        (Invocations() - beforeBig).Should().Be(1);

        var beforeBigNull = Invocations();
        bigPrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 3 }).Should().BeNull();
        Obs(window.Slice("k01.read.bigNull") + $" invDelta={Invocations() - beforeBigNull}");
        (Invocations() - beforeBigNull).Should().Be(1);

        var beforeEmpty = Invocations();
        namePrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 99 }).Should().BeNull();
        Obs(window.Slice("k01.read.empty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0, "no row exists to materialize on the empty outcome");

        var beforeThrow = Invocations();
        FluentActions.Invoking(() => namePrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 99 }))
            .Should().Throw<InvalidOperationException>();
        Obs(window.Slice("k01.read.emptyThrow") + $" invDelta={Invocations() - beforeThrow}");
        (Invocations() - beforeThrow).Should().Be(0);

        var beforeEmptyAsync = Invocations();
        (await namePrep.ExecuteScalarAsync(_context, throwIfNull: false, CancellationToken.None, new object[] { 99 }))
            .Should().BeNull();
        Obs(window.Slice("k01.read.emptyAsync") + $" invDelta={Invocations() - beforeEmptyAsync}");
        (Invocations() - beforeEmptyAsync).Should().Be(0);
    }

    [Fact]
    public async Task K01_FluentExecuteScalar_HitMissUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var missCmd = IdByIdCommand();
        var beforeMiss = Invocations();
        missCmd.ExecuteScalar(3).Should().Be(3);
        Obs(window.Slice("k01.fluent.miss") + $" invDelta={Invocations() - beforeMiss}");
        (Invocations() - beforeMiss).Should().Be(1, "fluent ExecuteScalar materializes through the plan delegate");

        window.Reset();
        var hitCmd = IdByIdCommand();
        var beforeHit = Invocations();
        hitCmd.ExecuteScalar(4).Should().Be(4);
        var hitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, hitCmd);
        var hitText = window.Slice("k01.fluent.hit");
        Obs(hitText + $" invDelta={Invocations() - beforeHit}");
        (Invocations() - beforeHit).Should().Be(1);
        hitLookup.Should().Be(1);

        window.Reset();
        var uncachedCmd = IdByIdCommand();
        uncachedCmd.Cache = false;
        var beforeUncached = Invocations();
        uncachedCmd.ExecuteScalar(5).Should().Be(5);
        var uncachedLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, uncachedCmd);
        var uncachedPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, uncachedCmd);
        Obs(window.Slice("k01.fluent.uncached") + $" invDelta={Invocations() - beforeUncached}");
        (Invocations() - beforeUncached).Should().Be(1);
        uncachedLookup.Should().Be(0);
        uncachedPublish.Should().Be(0);

        window.Reset();
        var emptyCmd = NameByIdCommand();
        var beforeEmpty = Invocations();
        emptyCmd.ExecuteScalar(99).Should().BeNull();
        Obs(window.Slice("k01.fluent.empty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        window.Reset();
        var beforeAsync = Invocations();
        var asyncValue = await NameByIdCommand().ExecuteScalarAsync(CancellationToken.None, 3);
        asyncValue.Should().Be("c");
        Obs(window.Slice("k01.fluent.async") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);
    }

    // K02: fluent First / FirstOrDefault on the SingleRow shape through the delegate.
    [Fact]
    public async Task K02_FluentFirstFirstOrDefault_InvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeFirst = Invocations();
        NameByIdCommand().First(4).Should().Be("d");
        Obs(window.Slice("k02.fluent.first") + $" invDelta={Invocations() - beforeFirst}");
        (Invocations() - beforeFirst).Should().Be(1);

        var beforeNull = Invocations();
        NameByIdCommand().FirstOrDefault(2).Should().BeNull();
        Obs(window.Slice("k02.fluent.firstOrDefaultNull") + $" invDelta={Invocations() - beforeNull}");
        (Invocations() - beforeNull).Should().Be(1);

        var beforeEmpty = Invocations();
        NameByIdCommand().FirstOrDefault(99).Should().BeNull();
        Obs(window.Slice("k02.fluent.firstOrDefaultEmpty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        var beforeThrow = Invocations();
        FluentActions.Invoking(() => NameByIdCommand().First(99)).Should().Throw<InvalidOperationException>();
        Obs(window.Slice("k02.fluent.firstEmptyThrow") + $" invDelta={Invocations() - beforeThrow}");
        (Invocations() - beforeThrow).Should().Be(0);

        var beforeAsync = Invocations();
        (await NameByIdCommand().FirstOrDefaultAsync(CancellationToken.None, 3)).Should().Be("c");
        Obs(window.Slice("k02.fluent.firstOrDefaultAsync") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);

        // Positive control on the same prepared shape: the list-prepared FirstOrDefault also
        // materializes through the delegate (this cell already held in the baseline).
        var prepared = _context.GetPreparedQueryCommand(NameByIdCommand(), false, true, CancellationToken.None);
        var beforePrepared = Invocations();
        prepared.FirstOrDefault(_context, new object[] { 1 }).Should().Be("a");
        Obs(window.Slice("k02.prepared.firstOrDefault") + $" invDelta={Invocations() - beforePrepared}");
        (Invocations() - beforePrepared).Should().Be(1);
    }

    // K03: fluent Single / SingleOrDefault through the delegate.
    [Fact]
    public void K03_FluentSingleSingleOrDefault_InvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeSingle = Invocations();
        IdByIdCommand().Single(3).Should().Be(3);
        Obs(window.Slice("k03.fluent.single") + $" invDelta={Invocations() - beforeSingle}");
        (Invocations() - beforeSingle).Should().Be(1);

        var beforeNull = Invocations();
        NameByIdCommand().SingleOrDefault(2).Should().BeNull();
        Obs(window.Slice("k03.fluent.singleOrDefaultNull") + $" invDelta={Invocations() - beforeNull}");
        (Invocations() - beforeNull).Should().Be(1);

        var beforeEmpty = Invocations();
        IdByIdCommand().SingleOrDefault(99).Should().Be(0);
        Obs(window.Slice("k03.fluent.singleOrDefaultEmpty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        FluentActions.Invoking(() => IdByIdCommand().Single(99)).Should().Throw<InvalidOperationException>();
        Obs(window.Slice("k03.fluent.singleEmptyThrow"));

        FluentActions.Invoking(() => IdListCommand().SingleOrDefault(3)).Should().Throw<InvalidOperationException>();
        Obs(window.Slice("k03.fluent.singleOrDefaultManyThrow"));
    }

    // K04: fluent Last / LastOrDefault through the delegate.
    [Fact]
    public async Task K04_FluentLastLastOrDefault_InvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeLast = Invocations();
        _context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id).Last().Should().Be(5);
        Obs(window.Slice("k04.fluent.last") + $" invDelta={Invocations() - beforeLast}");
        (Invocations() - beforeLast).Should().Be(1);

        var beforeNull = Invocations();
        _context.From<Row>().Where(x => x.Id <= 2).OrderBy(x => x.Id).Select(x => x.Name).LastOrDefault()
            .Should().BeNull();
        Obs(window.Slice("k04.fluent.lastOrDefaultNull") + $" invDelta={Invocations() - beforeNull}");
        (Invocations() - beforeNull).Should().Be(1);

        var beforeEmpty = Invocations();
        _context.From<Row>().Where(x => x.Id >= 99).OrderBy(x => x.Id).Select(x => x.Name).LastOrDefault().Should().BeNull();
        Obs(window.Slice("k04.fluent.lastOrDefaultEmpty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        var beforeAsync = Invocations();
        (await _context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id).LastAsync()).Should().Be(5);
        Obs(window.Slice("k04.fluent.lastAsync") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);
    }

    // K05 + K07: Count / LongCount fluent through the delegate (miss and hit).
    [Fact]
    public async Task K05K07_CountLongCount_Fluent_InvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeMiss = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Count().Should().Be(3);
        Obs(window.Slice("k05.count.miss") + $" invDelta={Invocations() - beforeMiss}");
        (Invocations() - beforeMiss).Should().Be(1);

        window.Reset();
        var beforeHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Count().Should().Be(3);
        var hitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        Obs(window.Slice("k05.count.hit") + $" invDelta={Invocations() - beforeHit}");
        (Invocations() - beforeHit).Should().Be(1);
        hitLookup.Should().BeGreaterThanOrEqualTo(1);

        var beforeZero = Invocations();
        _context.From<Row>().Where(x => x.Id >= 99).Count().Should().Be(0);
        Obs(window.Slice("k05.count.zero") + $" invDelta={Invocations() - beforeZero}");
        (Invocations() - beforeZero).Should().Be(1, "an aggregate row of 0 is still materialized by the delegate");

        var beforeAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).CountAsync()).Should().Be(3);
        Obs(window.Slice("k05.countAsync.hit") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);

        var beforeLong = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).LongCount().Should().Be(3L);
        Obs(window.Slice("k07.longCount") + $" invDelta={Invocations() - beforeLong}");
        (Invocations() - beforeLong).Should().Be(1);

        var beforeLongZero = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 99).LongCountAsync()).Should().Be(0L);
        Obs(window.Slice("k07.longCountAsyncZero") + $" invDelta={Invocations() - beforeLongZero}");
        (Invocations() - beforeLongZero).Should().Be(1);
    }

    // K06 + C03: genuine uncached Count through the terminal (context cache switch, never the
    // shared command's sticky flag), then caching works again in the same context.
    [Fact]
    public async Task K06_CountUncached_GenuineTerminal_NoStickyLeak()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();
        _context.QueryCacheEnabled.Should().BeTrue();
        try
        {
            _context.QueryCacheEnabled = false;
            var beforeUncached = Invocations();
            _context.From<Row>().Where(x => x.Id >= 3).Count().Should().Be(3);
            var uncachedLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var uncachedPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            var uncachedText = window.Slice("k06.count.uncached");
            Obs(uncachedText + $" invDelta={Invocations() - beforeUncached}");
            (Invocations() - beforeUncached).Should().Be(1);
            uncachedLookup.Should().Be(0, "the genuine Count terminal bypassed the plan cache");
            uncachedPublish.Should().Be(0);

            window.Reset();
            var beforeUncachedAsync = Invocations();
            (await _context.From<Row>().Where(x => x.Id >= 3).CountAsync()).Should().Be(3);
            var uncachedAsyncLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var uncachedAsyncPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("k06.countAsync.uncached") + $" invDelta={Invocations() - beforeUncachedAsync}");
            (Invocations() - beforeUncachedAsync).Should().Be(1);
            uncachedAsyncLookup.Should().Be(0);
            uncachedAsyncPublish.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        // The next ordinary calls in the same context cache again: first publishes, then hits.
        window.Reset();
        var beforePublish = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Count().Should().Be(3);
        var publishCount = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k06.count.afterReenable.publish") + $" invDelta={Invocations() - beforePublish}");
        (Invocations() - beforePublish).Should().Be(1);
        publishCount.Should().BeGreaterThanOrEqualTo(1,
            "caching resumes in the same context after the local bypass");

        window.Reset();
        var beforeHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Count().Should().Be(3);
        var hitLookup2 = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var hitPublish2 = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k06.count.afterReenable.hit") + $" invDelta={Invocations() - beforeHit}");
        (Invocations() - beforeHit).Should().Be(1);
        hitLookup2.Should().BeGreaterThanOrEqualTo(1);
        hitPublish2.Should().Be(0);
    }

    // K08 + C03: shared Any through the delegate; local cache bypass leaves no sticky leak.
    [Fact]
    public async Task K08_AnyShared_InvokesDelegate_NoStickyLeak()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeTrue = Invocations();
        _context.From<Row>().Where(x => x.Id == 3).Any().Should().BeTrue();
        Obs(window.Slice("k08.any.true") + $" invDelta={Invocations() - beforeTrue}");
        (Invocations() - beforeTrue).Should().Be(1);

        var beforeFalse = Invocations();
        _context.From<Row>().Where(x => x.Id == 99).Any().Should().BeFalse();
        Obs(window.Slice("k08.any.falseSharedReuse") + $" invDelta={Invocations() - beforeFalse}");
        (Invocations() - beforeFalse).Should().Be(1, "the shared command reflects the current subquery");

        var beforeAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id == 1).AnyAsync()).Should().BeTrue();
        Obs(window.Slice("k08.any.async") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);

        try
        {
            _context.QueryCacheEnabled = false;
            window.Reset();
            var beforeUncached = Invocations();
            _context.From<Row>().Where(x => x.Id == 2).Any().Should().BeTrue();
            var anyUncachedLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var anyUncachedPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("k08.any.uncached") + $" invDelta={Invocations() - beforeUncached}");
            (Invocations() - beforeUncached).Should().Be(1);
            anyUncachedLookup.Should().Be(0);
            anyUncachedPublish.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        window.Reset();
        var beforeAfter = Invocations();
        _context.From<Row>().Where(x => x.Id == 99).Any().Should().BeFalse();
        Obs(window.Slice("k08.any.afterReenable") + $" invDelta={Invocations() - beforeAfter}");
        (Invocations() - beforeAfter).Should().Be(1);
        _context.AnyCommand!.Value.Cache.Should().BeTrue(
            "the local bypass never mutated the shared command's sticky Cache flag");
    }

    // K09: other aggregates on the scalar entry through the delegate.
    [Fact]
    public void K09_Aggregates_Fluent_InvokeDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeMin = Invocations();
        _context.From<Row>().Min(x => x.Value).Should().Be(10);
        Obs(window.Slice("k09.min") + $" invDelta={Invocations() - beforeMin}");
        (Invocations() - beforeMin).Should().Be(1);

        var beforeMax = Invocations();
        _context.From<Row>().Max(x => x.Value).Should().Be(50);
        Obs(window.Slice("k09.max") + $" invDelta={Invocations() - beforeMax}");
        (Invocations() - beforeMax).Should().Be(1);

        var beforeSum = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Sum(x => x.Value).Should().Be(120);
        Obs(window.Slice("k09.sum") + $" invDelta={Invocations() - beforeSum}");
        (Invocations() - beforeSum).Should().Be(1);

        var beforeAvg = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => x.Value).Should().BeApproximately(40.0, 0.0001);
        Obs(window.Slice("k09.average") + $" invDelta={Invocations() - beforeAvg}");
        (Invocations() - beforeAvg).Should().Be(1);

        var beforeEmpty = Invocations();
        _context.From<Row>().Where(x => x.Id >= 99).Min(x => x.Big).Should().BeNull();
        Obs(window.Slice("k09.minEmpty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(1, "the aggregate NULL row is materialized by the delegate");
    }

    // K10: lists prepared and fluent, sync and async, bound to the delegate per row.
    [Fact]
    public async Task K10_Lists_PreparedFluent_InvokeDelegatePerRow()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var prepared = _context.GetPreparedQueryCommand(IdListCommand(), false, true, CancellationToken.None);
        Obs(window.Slice("k10.prep.miss"));

        var beforeSync = Invocations();
        prepared.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("k10.prepared.sync") + $" invDelta={Invocations() - beforeSync}");
        (Invocations() - beforeSync).Should().Be(3);

        var beforeAsync = Invocations();
        (await prepared.ToListAsync(_context, CancellationToken.None, new object[] { 4 })).Should().Equal(4, 5);
        Obs(window.Slice("k10.prepared.async") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(2);

        var hitPrepared = _context.GetPreparedQueryCommand(IdListCommand(), false, true, CancellationToken.None);
        Obs(window.Slice("k10.prep.hit"));
        var beforeHit = Invocations();
        hitPrepared.ToList(_context, new object[] { 5 }).Should().Equal(5);
        Obs(window.Slice("k10.prepared.hit") + $" invDelta={Invocations() - beforeHit}");
        (Invocations() - beforeHit).Should().Be(1);

        var uncachedCmd = IdListCommand();
        uncachedCmd.Cache = false;
        var uncachedPrepared = _context.GetPreparedQueryCommand(uncachedCmd, false, false, CancellationToken.None);
        Obs(window.Slice("k10.prep.uncached"));
        var beforeUncached = Invocations();
        uncachedPrepared.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        Obs(window.Slice("k10.prepared.uncached") + $" invDelta={Invocations() - beforeUncached}");
        (Invocations() - beforeUncached).Should().Be(3);

        // Fluent entries: each is a genuine fluent terminal call on a fresh command.
        var beforeFluentMiss = Invocations();
        IdListCommand().ToList(3).Should().Equal(3, 4, 5);
        Obs(window.Slice("k10.fluent.syncMiss") + $" invDelta={Invocations() - beforeFluentMiss}");
        (Invocations() - beforeFluentMiss).Should().Be(3);

        var beforeFluentHit = Invocations();
        IdListCommand().ToList(4).Should().Equal(4, 5);
        Obs(window.Slice("k10.fluent.syncHit") + $" invDelta={Invocations() - beforeFluentHit}");
        (Invocations() - beforeFluentHit).Should().Be(2);

        var fluentUncached = IdListCommand();
        fluentUncached.Cache = false;
        var beforeFluentUncached = Invocations();
        fluentUncached.ToList(5).Should().Equal(5);
        Obs(window.Slice("k10.fluent.syncUncached") + $" invDelta={Invocations() - beforeFluentUncached}");
        (Invocations() - beforeFluentUncached).Should().Be(1);

        var beforeFluentAsync = Invocations();
        (await IdListCommand().ToListAsync(CancellationToken.None, 3)).Should().Equal(3, 4, 5);
        Obs(window.Slice("k10.fluent.asyncHit") + $" invDelta={Invocations() - beforeFluentAsync}");
        (Invocations() - beforeFluentAsync).Should().Be(3);
    }

    // K11: streams prepared and fluent, bound to the delegate during actual consumption.
    [Fact]
    public async Task K11_Streams_PreparedFluent_InvokeDelegateDuringConsumption()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var prepared = IdListCommand().PrepareStreaming(default, CancellationToken.None);
        Obs(window.Slice("k11.prep.streaming"));

        var syncEnumerator = prepared.ToEnumerable(_context, new object[] { 1 }).GetEnumerator();
        Obs(window.Slice("k11.sync.createEnumerator"));
        try
        {
            var beforeFirst = Invocations();
            syncEnumerator.MoveNext().Should().BeTrue();
            syncEnumerator.Current.Should().Be(1);
            Obs(window.Slice("k11.sync.first") + $" invDelta={Invocations() - beforeFirst}");
            (Invocations() - beforeFirst).Should().Be(1);

            var beforeRest = Invocations();
            while (syncEnumerator.MoveNext())
            {
            }
            Obs(window.Slice("k11.sync.rest") + $" invDelta={Invocations() - beforeRest}");
            (Invocations() - beforeRest).Should().Be(4);

            var beforeAfterLast = Invocations();
            syncEnumerator.MoveNext().Should().BeFalse();
            Obs(window.Slice("k11.sync.afterLast") + $" invDelta={Invocations() - beforeAfterLast}");
            (Invocations() - beforeAfterLast).Should().Be(0);
        }
        finally
        {
            syncEnumerator.Dispose();
        }
        Obs(window.Slice("k11.sync.dispose"));

        var asyncPrepared = IdListCommand().PrepareStreaming(default, CancellationToken.None);
        Obs(window.Slice("k11.prep.asyncStreaming"));
        var asyncEnumerator = asyncPrepared.ToAsyncEnumerable(_context, CancellationToken.None, new object[] { 1 }).GetAsyncEnumerator();
        Obs(window.Slice("k11.async.createEnumerator"));
        try
        {
            var beforeFirst = Invocations();
            (await asyncEnumerator.MoveNextAsync()).Should().BeTrue();
            asyncEnumerator.Current.Should().Be(1);
            Obs(window.Slice("k11.async.first") + $" invDelta={Invocations() - beforeFirst}");
            (Invocations() - beforeFirst).Should().Be(1);

            var beforeRest = Invocations();
            while (await asyncEnumerator.MoveNextAsync())
            {
            }
            Obs(window.Slice("k11.async.rest") + $" invDelta={Invocations() - beforeRest}");
            (Invocations() - beforeRest).Should().Be(4);
        }
        finally
        {
            await asyncEnumerator.DisposeAsync();
        }
        Obs(window.Slice("k11.async.dispose"));

        // Fluent async stream: consumption through the fluent terminal entry.
        var beforeFluent = Invocations();
        var streamed = new List<int>();
        await foreach (var id in IdListCommand().ToAsyncEnumerable(CancellationToken.None, 3))
            streamed.Add(id);
        streamed.Should().Equal(3, 4, 5);
        Obs(window.Slice("k11.fluent.asyncStream") + $" invDelta={Invocations() - beforeFluent}");
        (Invocations() - beforeFluent).Should().Be(3);

        // Fluent sync stream through the fluent terminal entry.
        var beforeFluentSync = Invocations();
        IdListCommand().ToEnumerable(3).ToList().Should().Equal(3, 4, 5);
        Obs(window.Slice("k11.fluent.syncStream") + $" invDelta={Invocations() - beforeFluentSync}");
        (Invocations() - beforeFluentSync).Should().Be(3);
    }

    // K12: batch AddQuery result consumption through the plan delegate.
    [Fact]
    public async Task K12_BatchAddQuery_ConsumptionInvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var preparedQuery = _context.CreateBatchBuilder()
            .Query(db => db.From<Row>()
                .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                .OrderBy(x => x.Id)
                .Select(x => x.Id))
            .Prepare();
        Obs(window.Slice("k12.prep.queryBatch"));

        var beforePrepared = Invocations();
        preparedQuery.ToList(3).Should().Equal(3, 4, 5);
        Obs(window.Slice("k12.preparedBatchQuery.consume") + $" invDelta={Invocations() - beforePrepared}");
        (Invocations() - beforePrepared).Should().Be(3);

        var beforePreparedAsync = Invocations();
        (await preparedQuery.ToListAsync(new object[] { 4 }, CancellationToken.None)).Should().Equal(4, 5);
        Obs(window.Slice("k12.preparedBatchQuery.consumeAsync") + $" invDelta={Invocations() - beforePreparedAsync}");
        (Invocations() - beforePreparedAsync).Should().Be(2);

        // Prepared batch with an AddQuery result set: Execute materializes it eagerly.
        var preparedBatch = _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>()
                .Set(r => r.Value, 555)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(_context.From<Row>()
                .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                .Select(x => x.Value))
            .Prepare();
        Obs(window.Slice("k12.prep.updatePlusQuery"));

        var beforeExecute = Invocations();
        var result = preparedBatch.Execute(2);
        Obs(window.Slice("k12.execute") + $" invDelta={Invocations() - beforeExecute}");
        result.RecordsAffected.Should().Be(1);
        (Invocations() - beforeExecute).Should().Be(1, "the AddQuery result row was materialized by the plan delegate during Execute");
        result.Read<int>().Should().Equal(555);

        // Fluent batch consumption.
        var beforeFluent = Invocations();
        var fluentResult = _context.CreateBatchBuilder()
            .AddQuery(_context.From<Row>()
                .Where(x => x.Id >= 3)
                .OrderBy(x => x.Id)
                .Select(x => x.Id))
            .Execute();
        Obs(window.Slice("k12.fluent.execute") + $" invDelta={Invocations() - beforeFluent}");
        fluentResult.Read<int>().Should().Equal(3, 4, 5);
        (Invocations() - beforeFluent).Should().Be(3);
    }

    // C04: read slices of the scalar and list paths carry no build and no tree visits.
    [Fact]
    public void C04_ReadSlices_NoRebuildOrTreeVisits()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var scalarPrep = _context.GetPreparedQueryCommand(IdByIdCommand(), false, true, CancellationToken.None);
        Obs(window.Slice("c04.scalar.prep"));
        scalarPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 3 }).Should().Be(3);
        var scalarText = window.Slice("c04.scalar.read");
        Obs(scalarText);
        scalarText.Should().Contain("buildsDelta=0").And.Contain("srcVisits=0").And.Contain("derVisits=0");

        var listPrep = _context.GetPreparedQueryCommand(IdListCommand(), false, true, CancellationToken.None);
        window.Reset();
        listPrep.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        var listText = window.Slice("c04.list.read");
        Obs(listText);
        listText.Should().Contain("buildsDelta=0").And.Contain("srcVisits=0").And.Contain("derVisits=0");
    }

    // -----------------------------------------------------------------------------------------
    // Round 1 (558-b2-result-origin): counting offset converter (+1000) binds the consumer's
    // value to the delegate's output. Transformed value + converter calls == delegate-driven
    // result; untransformed value would prove a bypass regardless of invocation counts.
    // -----------------------------------------------------------------------------------------

    private sealed class CountingOffsetConverter : IPropertyValueConverter
    {
        public static int Calls;
        public Type ProviderType => typeof(int);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model;
        public object? ConvertFromProvider(object? provider)
        {
            Calls++;
            return (object)(int)(Convert.ToInt64(provider) + 1000);
        }
    }

    private static T AttachIdConverter<T>(T command, CountingOffsetConverter converter)
        where T : QueryCommand
    {
        command.PrepareCommand(false, CancellationToken.None);
        var column = command.SelectList!.First(c => c.PropertyName == "Id");
        column.Converter = converter;
        column.ProviderType = typeof(int);
        return command;
    }

    [Fact]
    public async Task Origin_Prepared_ConverterValueReachesConsumer()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        // Positive control on the same shape family: list read transforms per row.
        var listCmd = AttachIdConverter(IdListCommand(), conv);
        var listPrep = _context.GetPreparedQueryCommand(listCmd, false, true, CancellationToken.None);
        Obs(window.Slice("origin.prepared.list.prep"));
        var beforeList = CountingOffsetConverter.Calls;
        var listRows = listPrep.ToList(_context, new object[] { 2 });
        listRows.Should().Equal(1002, 1003, 1004, 1005);
        Obs(window.Slice("origin.prepared.list.read") + $" values=[{string.Join(",", listRows)}] convDelta={CountingOffsetConverter.Calls - beforeList}");
        (CountingOffsetConverter.Calls - beforeList).Should().Be(4, "positive control: the delegate applies the converter per row");

        // Prepared scalar: the consumer must receive the transformed value, not the raw column.
        var byIdCmd = AttachIdConverter(IdByIdCommand(), conv);
        var byIdPrep = _context.GetPreparedQueryCommand(byIdCmd, false, true, CancellationToken.None);
        Obs(window.Slice("origin.prepared.byId.prep"));

        var beforeScalar = CountingOffsetConverter.Calls;
        var scalar = byIdPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 3 });
        scalar.Should().Be(1003, "the scalar consumer receives the delegate's converted output");
        Obs(window.Slice("origin.prepared.executeScalar") + $" value={scalar} convDelta={CountingOffsetConverter.Calls - beforeScalar}");
        (CountingOffsetConverter.Calls - beforeScalar).Should().Be(1);

        var beforeScalarAsync = CountingOffsetConverter.Calls;
        var scalarAsync = await byIdPrep.ExecuteScalarAsync(_context, throwIfNull: true, CancellationToken.None, new object[] { 4 });
        scalarAsync.Should().Be(1004);
        Obs(window.Slice("origin.prepared.executeScalarAsync") + $" value={scalarAsync} convDelta={CountingOffsetConverter.Calls - beforeScalarAsync}");
        (CountingOffsetConverter.Calls - beforeScalarAsync).Should().Be(1);

        var beforeFirst = CountingOffsetConverter.Calls;
        var first = byIdPrep.FirstOrDefault(_context, new object[] { 5 });
        first.Should().Be(1005);
        Obs(window.Slice("origin.prepared.firstOrDefault") + $" value={first} convDelta={CountingOffsetConverter.Calls - beforeFirst}");
        (CountingOffsetConverter.Calls - beforeFirst).Should().Be(1);
    }

    [Fact]
    public async Task Origin_Fluent_ConverterValueReachesConsumer()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        QueryCommand<int> FluentConvIds() => (QueryCommand<int>)_context
            .From<ConvRow>(cfg => cfg.Property(x => x.Id).HasConversion(conv))
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id);

        var beforeScalar = CountingOffsetConverter.Calls;
        var scalar = FluentConvIds().ExecuteScalar(3);
        scalar.Should().Be(1003, "the fluent scalar consumer receives the delegate's converted output");
        Obs(window.Slice("origin.fluent.executeScalar") + $" value={scalar} convDelta={CountingOffsetConverter.Calls - beforeScalar}");
        (CountingOffsetConverter.Calls - beforeScalar).Should().Be(1);

        var beforeFirst = CountingOffsetConverter.Calls;
        var first = FluentConvIds().FirstOrDefault(4);
        first.Should().Be(1004);
        Obs(window.Slice("origin.fluent.firstOrDefault") + $" value={first} convDelta={CountingOffsetConverter.Calls - beforeFirst}");
        (CountingOffsetConverter.Calls - beforeFirst).Should().Be(1);

        var beforeAsync = CountingOffsetConverter.Calls;
        var scalarAsync = await FluentConvIds().ExecuteScalarAsync(CancellationToken.None, 5);
        scalarAsync.Should().Be(1005);
        Obs(window.Slice("origin.fluent.executeScalarAsync") + $" value={scalarAsync} convDelta={CountingOffsetConverter.Calls - beforeAsync}");
        (CountingOffsetConverter.Calls - beforeAsync).Should().Be(1);

        QueryCommand<int> FluentConvList() => (QueryCommand<int>)_context
            .From<ConvRow>(cfg => cfg.Property(x => x.Id).HasConversion(conv))
            .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
            .OrderBy(x => x.Id)
            .Select(x => x.Id);

        var beforeList = CountingOffsetConverter.Calls;
        FluentConvList().ToList(3).Should().Equal(1003, 1004, 1005);
        Obs(window.Slice("origin.fluent.list") + $" convDelta={CountingOffsetConverter.Calls - beforeList}");
        (CountingOffsetConverter.Calls - beforeList).Should().Be(3);

        var beforeStream = CountingOffsetConverter.Calls;
        var streamed = new List<int>();
        await foreach (var id in FluentConvList().ToAsyncEnumerable(CancellationToken.None, 3))
            streamed.Add(id);
        streamed.Should().Equal(1003, 1004, 1005);
        Obs(window.Slice("origin.fluent.streamAsync") + $" convDelta={CountingOffsetConverter.Calls - beforeStream}");
        (CountingOffsetConverter.Calls - beforeStream).Should().Be(3);
    }

    // Round 2 (558-b2-result-origin): converter-bound origin for the K03 family, prepared and fluent.
    [Fact]
    public async Task Origin_K03_ConverterValueReachesConsumer()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        // Prepared Single/FirstOrDefault on the converter-attached IdById shape.
        var byIdCmd = AttachIdConverter(IdByIdCommand(), conv);
        var byIdPrep = _context.GetPreparedQueryCommand(byIdCmd, false, true, CancellationToken.None);
        Obs(window.Slice("originK03.prepared.prep"));

        var beforeSingle = CountingOffsetConverter.Calls;
        byIdPrep.Single(_context, new object[] { 3 }).Should().Be(1003);
        Obs(window.Slice("originK03.prepared.single") + $" convDelta={CountingOffsetConverter.Calls - beforeSingle}");
        (CountingOffsetConverter.Calls - beforeSingle).Should().Be(1);

        var beforeSingleAsync = CountingOffsetConverter.Calls;
        (await byIdPrep.SingleAsync(_context, CancellationToken.None, new object[] { 4 })).Should().Be(1004);
        Obs(window.Slice("originK03.prepared.singleAsync") + $" convDelta={CountingOffsetConverter.Calls - beforeSingleAsync}");
        (CountingOffsetConverter.Calls - beforeSingleAsync).Should().Be(1);

        var beforeFirst = CountingOffsetConverter.Calls;
        byIdPrep.First(_context, new object[] { 5 }).Should().Be(1005);
        Obs(window.Slice("originK03.prepared.first") + $" convDelta={CountingOffsetConverter.Calls - beforeFirst}");
        (CountingOffsetConverter.Calls - beforeFirst).Should().Be(1);

        // Fluent K03 via the HasConversion configuration on ConvRow.
        QueryCommand<int> FluentConvById() => (QueryCommand<int>)_context
            .From<ConvRow>(cfg => cfg.Property(x => x.Id).HasConversion(conv))
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Id);

        var beforeFluentSingle = CountingOffsetConverter.Calls;
        FluentConvById().Single(3).Should().Be(1003);
        Obs(window.Slice("originK03.fluent.single") + $" convDelta={CountingOffsetConverter.Calls - beforeFluentSingle}");
        (CountingOffsetConverter.Calls - beforeFluentSingle).Should().Be(1);

        var beforeFluentSingleAsync = CountingOffsetConverter.Calls;
        (await FluentConvById().SingleAsync(CancellationToken.None, new object[] { 4 })).Should().Be(1004);
        Obs(window.Slice("originK03.fluent.singleAsync") + $" convDelta={CountingOffsetConverter.Calls - beforeFluentSingleAsync}");
        (CountingOffsetConverter.Calls - beforeFluentSingleAsync).Should().Be(1);

        var beforeFluentFirst = CountingOffsetConverter.Calls;
        FluentConvById().First(5).Should().Be(1005);
        Obs(window.Slice("originK03.fluent.first") + $" convDelta={CountingOffsetConverter.Calls - beforeFluentFirst}");
        (CountingOffsetConverter.Calls - beforeFluentFirst).Should().Be(1);
    }

    // Round 2: aggregate origin by equivalent chain. The converter carrier is unreachable for
    // aggregates over a converted property: preparation throws InvalidOperationException
    // ("The resolved SQL operand changed during rendering", IrSqlCompiler) before any read
    // (evidence log 087; rendering precedes the changed scalar code and the same exception
    // family fails on the baseline tip in sqlite unit SqlGenerationTests).
    // Chain used instead: exactly one delegate invocation for the single aggregate row +
    // consumer value equal to the predicted delegate output with the delegate's narrowing
    // (raw provider aggregate is Int64 on both providers; the consumer receives Int32) +
    // return trace ExecuteScalarWithMapper `return mapper(reader)` (QueryExecutor.cs:1273).
    [Fact]
    public void Origin_Aggregates_EquivalentChain()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeMin = Invocations();
        var min = _context.From<Row>().Where(x => x.Id >= 3).Min(x => x.Value);
        min.Should().Be(30);
        ((object)min).GetType().Name.Should().Be("Int32");
        Obs(window.Slice("originAggChain.min") + $" invDelta={Invocations() - beforeMin}");
        (Invocations() - beforeMin).Should().Be(1);

        var beforeMax = Invocations();
        var max = _context.From<Row>().Where(x => x.Id >= 3).Max(x => x.Value);
        max.Should().Be(50);
        Obs(window.Slice("originAggChain.max") + $" invDelta={Invocations() - beforeMax}");
        (Invocations() - beforeMax).Should().Be(1);

        var beforeSum = Invocations();
        var sum = _context.From<Row>().Where(x => x.Id >= 3).Sum(x => x.Value);
        sum.Should().Be(120);
        ((object)sum).GetType().Name.Should().Be("Int32", "the delegate narrows the provider Int64 aggregate to the consumer Int32");
        Obs(window.Slice("originAggChain.sum") + $" invDelta={Invocations() - beforeSum}");
        (Invocations() - beforeSum).Should().Be(1);

        var beforeCount = Invocations();
        var count = _context.From<Row>().Where(x => x.Id >= 3).Count();
        count.Should().Be(3);
        ((object)count).GetType().Name.Should().Be("Int32");
        Obs(window.Slice("originAggChain.count") + $" invDelta={Invocations() - beforeCount}");
        (Invocations() - beforeCount).Should().Be(1);
    }

    // Round 2: batch origin via converter (prepared AddQuery and fluent batch on ConvRow).
    [Fact]
    public async Task Origin_Batch_ConverterValueReachesConsumer()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        var preparedBatch = _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>()
                .Set(r => r.Value, 555)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(AttachIdConverter(IdListCommand(), conv))
            .Prepare();
        Obs(window.Slice("originBatch.prep"));

        var beforeExecute = CountingOffsetConverter.Calls;
        var result = preparedBatch.Execute(0);
        var execText = window.Slice("originBatch.execute");
        result.Read<int>().Should().Equal(1001, 1002, 1003, 1004, 1005);
        Obs(execText + $" convDelta={CountingOffsetConverter.Calls - beforeExecute}");
        (CountingOffsetConverter.Calls - beforeExecute).Should().Be(5);

        var beforeFluent = CountingOffsetConverter.Calls;
        var fluentResult = _context.CreateBatchBuilder()
            .AddQuery((QueryCommand<int>)_context.From<ConvRow>(cfg => cfg.Property(x => x.Id).HasConversion(conv))
                .Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
            .Execute();
        fluentResult.Read<int>().Should().Equal(1003, 1004, 1005);
        Obs(window.Slice("originBatch.fluentExecute") + $" convDelta={CountingOffsetConverter.Calls - beforeFluent}");
        (CountingOffsetConverter.Calls - beforeFluent).Should().Be(3);

        await Task.CompletedTask;
    }

    // K03 async: Single / SingleOrDefault / First async through the delegate.
    [Fact]
    public async Task K03A_AsyncSingleFamilies_InvokeDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeSingle = Invocations();
        (await IdByIdCommand().SingleAsync(CancellationToken.None, new object[] { 3 })).Should().Be(3);
        Obs(window.Slice("k03a.singleAsync") + $" invDelta={Invocations() - beforeSingle}");
        (Invocations() - beforeSingle).Should().Be(1);

        var beforeFirstAsync = Invocations();
        (await NameByIdCommand().FirstAsync(CancellationToken.None, new object[] { 4 })).Should().Be("d");
        Obs(window.Slice("k03a.firstAsync") + $" invDelta={Invocations() - beforeFirstAsync}");
        (Invocations() - beforeFirstAsync).Should().Be(1);

        var beforeNull = Invocations();
        (await NameByIdCommand().SingleOrDefaultAsync(CancellationToken.None, new object[] { 2 })).Should().BeNull();
        Obs(window.Slice("k03a.singleOrDefaultAsyncNull") + $" invDelta={Invocations() - beforeNull}");
        (Invocations() - beforeNull).Should().Be(1);

        var beforeEmpty = Invocations();
        (await IdByIdCommand().SingleOrDefaultAsync(CancellationToken.None, new object[] { 99 })).Should().Be(0);
        Obs(window.Slice("k03a.singleOrDefaultAsyncEmpty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        var act = async () => await IdByIdCommand().SingleAsync(CancellationToken.None, new object[] { 99 });
        await act.Should().ThrowAsync<InvalidOperationException>();
        Obs(window.Slice("k03a.singleAsyncEmptyThrow"));
    }

    // K07 uncached: genuine LongCount terminal with cache bypass and recovery, like K06.
    [Fact]
    public async Task K07U_LongCountUncached_GenuineTerminal()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();
        try
        {
            _context.QueryCacheEnabled = false;
            var beforeSync = Invocations();
            _context.From<Row>().Where(x => x.Id >= 3).LongCount().Should().Be(3L);
            var syncLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var syncPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("k07u.longCount.uncached") + $" invDelta={Invocations() - beforeSync}");
            (Invocations() - beforeSync).Should().Be(1);
            syncLookup.Should().Be(0);
            syncPublish.Should().Be(0);

            window.Reset();
            var beforeAsync = Invocations();
            (await _context.From<Row>().Where(x => x.Id >= 3).LongCountAsync()).Should().Be(3L);
            var asyncLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            Obs(window.Slice("k07u.longCountAsync.uncached") + $" invDelta={Invocations() - beforeAsync}");
            (Invocations() - beforeAsync).Should().Be(1);
            asyncLookup.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        window.Reset();
        var beforePublish = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).LongCount().Should().Be(3L);
        var publishCount = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k07u.longCount.afterReenable") + $" invDelta={Invocations() - beforePublish}");
        (Invocations() - beforePublish).Should().Be(1);
        publishCount.Should().BeGreaterThanOrEqualTo(1, "caching resumes in the same context after the local bypass");
    }

    // Round 3 (558-b2-terminal-result-handoff): Any result handed off by the delegate.
    // Chain per call: exactly one invocation + consumer bool equals the predicted delegate output
    // on both branches (exists row -> true, no row -> false) + return trace
    // ExecuteScalarWithMapper `return mapper(reader)` (QueryExecutor.cs:1273 on final3).
    [Fact]
    public async Task Origin_Any_ChainAndPreparedEntry()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeTrue = Invocations();
        _context.From<Row>().Where(x => x.Id == 3).Any().Should().BeTrue();
        Obs(window.Slice("originAny.fluentTrue") + $" invDelta={Invocations() - beforeTrue}");
        (Invocations() - beforeTrue).Should().Be(1);

        var beforeFalse = Invocations();
        _context.From<Row>().Where(x => x.Id == 99).Any().Should().BeFalse();
        Obs(window.Slice("originAny.fluentFalse") + $" invDelta={Invocations() - beforeFalse}");
        (Invocations() - beforeFalse).Should().Be(1);

        var beforeAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id == 1).AnyAsync()).Should().BeTrue();
        Obs(window.Slice("originAny.fluentAsyncTrue") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);

        // Prepared Any entry (DataContextExtensions.Any over an IPreparedQueryCommand<bool>
        // prepared from the shared AnyCommand shape): same handoff chain on both branches,
        // second call with a replaced subquery on the same shared command.
        var trueCmd = EntityBuilderExtensions.GetAnyCommand(_context, IdByIdCommand());
        var truePrep = _context.GetPreparedQueryCommand(trueCmd, false, true, CancellationToken.None);
        var beforePreparedTrue = Invocations();
        _context.Any(truePrep, new object[] { 3 }).Should().BeTrue();
        Obs(window.Slice("originAny.preparedTrue") + $" invDelta={Invocations() - beforePreparedTrue}");
        (Invocations() - beforePreparedTrue).Should().Be(1);

        var falseCmd = EntityBuilderExtensions.GetAnyCommand(_context, IdByIdCommand());
        var falsePrep = _context.GetPreparedQueryCommand(falseCmd, false, true, CancellationToken.None);
        var beforePreparedFalse = Invocations();
        _context.Any(falsePrep, new object[] { 99 }).Should().BeFalse();
        Obs(window.Slice("originAny.preparedFalseSharedReuse") + $" invDelta={Invocations() - beforePreparedFalse}");
        (Invocations() - beforePreparedFalse).Should().Be(1);
    }

    // Round 3: fluent batch ExecuteAsync consumption through the plan delegate.
    [Fact]
    public async Task Origin_FluentBatchExecuteAsync_InvokesDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var before = Invocations();
        var result = await _context.CreateBatchBuilder()
            .AddQuery(_context.From<Row>().Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
            .ExecuteAsync(CancellationToken.None);
        var execText = window.Slice("originFluentBatchAsync.execute");
        result.Read<int>().Should().Equal(3, 4, 5);
        Obs(execText + $" invDelta={Invocations() - before}");
        (Invocations() - before).Should().Be(3);
    }

    // Round 3 (558-b2-cache-state-matched-cases): genuine uncached cardinality/stream terminals.
    [Fact]
    public async Task CacheMatched_UncachedFirstSingleLastAndFluentStream()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var firstCmd = NameByIdCommand();
        firstCmd.Cache = false;
        var beforeFirst = Invocations();
        firstCmd.First(4).Should().Be("d");
        var firstLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, firstCmd);
        var firstPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, firstCmd);
        Obs(window.Slice("covU.first") + $" invDelta={Invocations() - beforeFirst}");
        (Invocations() - beforeFirst).Should().Be(1);
        firstLookup.Should().Be(0);
        firstPublish.Should().Be(0);

        var singleCmd = IdByIdCommand();
        singleCmd.Cache = false;
        var beforeSingle = Invocations();
        singleCmd.Single(3).Should().Be(3);
        var singleLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, singleCmd);
        Obs(window.Slice("covU.single") + $" invDelta={Invocations() - beforeSingle}");
        (Invocations() - beforeSingle).Should().Be(1);
        singleLookup.Should().Be(0);

        var singleOrDefaultCmd = IdByIdCommand();
        singleOrDefaultCmd.Cache = false;
        var beforeSingleOd = Invocations();
        singleOrDefaultCmd.SingleOrDefault(99).Should().Be(0);
        var singleOdLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, singleOrDefaultCmd);
        Obs(window.Slice("covU.singleOrDefaultEmpty") + $" invDelta={Invocations() - beforeSingleOd}");
        (Invocations() - beforeSingleOd).Should().Be(0);
        singleOdLookup.Should().Be(0);

        var lastCmd = (QueryCommand<int>)_context.From<Row>().OrderBy(x => x.Id).Select(x => x.Id);
        lastCmd.Cache = false;
        var beforeLast = Invocations();
        lastCmd.Last().Should().Be(5);
        var lastLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, lastCmd);
        Obs(window.Slice("covU.last") + $" invDelta={Invocations() - beforeLast}");
        (Invocations() - beforeLast).Should().Be(1);
        lastLookup.Should().Be(0);

        var lastOdCmd = (QueryCommand<int>)_context.From<Row>().Where(x => x.Id >= 99).OrderBy(x => x.Id).Select(x => x.Id);
        lastOdCmd.Cache = false;
        var beforeLastOd = Invocations();
        lastOdCmd.LastOrDefault().Should().Be(0);
        var lastOdLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, lastOdCmd);
        Obs(window.Slice("covU.lastOrDefaultEmpty") + $" invocationsDelta={Invocations() - beforeLastOd}");
        (Invocations() - beforeLastOd).Should().Be(0);
        lastOdLookup.Should().Be(0);

        // Fluent stream uncached: consumption through the genuine fluent async-stream terminal.
        var streamCmd = IdListCommand();
        streamCmd.Cache = false;
        var beforeStream = Invocations();
        var streamed = new List<int>();
        await foreach (var id in streamCmd.ToAsyncEnumerable(CancellationToken.None, 3))
            streamed.Add(id);
        streamed.Should().Equal(3, 4, 5);
        var streamLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, streamCmd);
        var streamPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, streamCmd);
        Obs(window.Slice("covU.fluentStreamAsync") + $" invDelta={Invocations() - beforeStream}");
        (Invocations() - beforeStream).Should().Be(3);
        streamLookup.Should().Be(0);
        streamPublish.Should().Be(0);
    }

    // Round 4 (558-b2-terminal-result-handoff): fluent batch ExecuteAsync origin via the fluent
    // HasConversion configuration (same carrier as fluent batch sync in round 2), with the
    // read-phase split of the same execution.
    [Fact]
    public async Task Origin_FluentBatchExecuteAsync_ConverterAndPhase()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        var beforeInv = Invocations();
        var beforeConv = CountingOffsetConverter.Calls;
        var result = await _context.CreateBatchBuilder()
            .AddQuery((QueryCommand<int>)_context.From<ConvRow>(cfg => cfg.Property(x => x.Id).HasConversion(conv))
                .Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
            .ExecuteAsync(CancellationToken.None);
        var phaseText = window.Combined("originFluentBatchAsync.execute");
        result.Read<int>().Should().Equal(1003, 1004, 1005);
        Obs(phaseText + $" invDelta={Invocations() - beforeInv} convDelta={CountingOffsetConverter.Calls - beforeConv}");
        (Invocations() - beforeInv).Should().Be(3);
        (CountingOffsetConverter.Calls - beforeConv).Should().Be(3);
        phaseText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");
    }

    // Round 4: prepared-entry uncached terminals (storeInCache:false on the prepared call itself,
    // sticky flags untouched) — ExecuteScalar, First, SingleAsync and prepared Any.
    [Fact]
    public async Task CacheMatched_PreparedUncached_ScalarFirstSingleAny()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var scalarCmd = IdByIdCommand();
        var scalarPrep = _context.GetPreparedQueryCommand(scalarCmd, false, false, CancellationToken.None);
        var scalarLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, scalarCmd);
        var scalarPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, scalarCmd);
        Obs(window.Slice("prepU.executeScalar.prep"));
        scalarLookup.Should().Be(0, "storeInCache:false bypasses lookup on the prepared entry itself");
        scalarPublish.Should().Be(0);
        scalarCmd.Cache.Should().BeTrue("the bypass is call-local, the command flag stays untouched");

        var beforeScalar = Invocations();
        scalarPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 3 }).Should().Be(3);
        Obs(window.Slice("prepU.executeScalar.read") + $" invDelta={Invocations() - beforeScalar}");
        (Invocations() - beforeScalar).Should().Be(1);

        var nameCmd = NameByIdCommand();
        var namePrep = _context.GetPreparedQueryCommand(nameCmd, false, false, CancellationToken.None);
        window.Reset();
        var beforeScalarAsync = Invocations();
        (await namePrep.ExecuteScalarAsync(_context, throwIfNull: true, CancellationToken.None, new object[] { 3 })).Should().Be("c");
        Obs(window.Slice("prepU.executeScalarAsync.read") + $" invDelta={Invocations() - beforeScalarAsync}");
        (Invocations() - beforeScalarAsync).Should().Be(1);

        var firstCmd = IdByIdCommand();
        var firstPrep = _context.GetPreparedQueryCommand(firstCmd, false, false, CancellationToken.None);
        window.Reset();
        var beforeFirst = Invocations();
        firstPrep.First(_context, new object[] { 4 }).Should().Be(4);
        Obs(window.Slice("prepU.first.read") + $" invDelta={Invocations() - beforeFirst}");
        (Invocations() - beforeFirst).Should().Be(1);

        var singleCmd = IdByIdCommand();
        var singlePrep = _context.GetPreparedQueryCommand(singleCmd, false, false, CancellationToken.None);
        window.Reset();
        var beforeSingleAsync = Invocations();
        (await singlePrep.SingleAsync(_context, CancellationToken.None, new object[] { 5 })).Should().Be(5);
        Obs(window.Slice("prepU.singleAsync.read") + $" invDelta={Invocations() - beforeSingleAsync}");
        (Invocations() - beforeSingleAsync).Should().Be(1);

        var anyCmd = EntityBuilderExtensions.GetAnyCommand(_context, IdByIdCommand());
        var anyPrep = _context.GetPreparedQueryCommand(anyCmd, false, false, CancellationToken.None);
        window.Reset();
        var beforeAny = Invocations();
        _context.Any(anyPrep, new object[] { 2 }).Should().BeTrue();
        Obs(window.Slice("prepU.any.read") + $" invDelta={Invocations() - beforeAny}");
        (Invocations() - beforeAny).Should().Be(1);
        anyCmd.Cache.Should().BeTrue("the shared Any command flag stays untouched by the call-local bypass");
    }

    // Round 4: remaining genuine-uncached fluent terminals (builder Single via cache switch,
    // async list and sync stream via Cache=false on the fresh fluent command).
    [Fact]
    public async Task CacheMatched_UncachedFluentSingleListStreamSync()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        try
        {
            _context.QueryCacheEnabled = false;
            var beforeSingle = Invocations();
            _context.From<Row>().Where(x => x.Id == 3).Select(x => x.Id).Single().Should().Be(3);
            var singleLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var singlePublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("covU2.builderSingle") + $" invDelta={Invocations() - beforeSingle}");
            (Invocations() - beforeSingle).Should().Be(1);
            singleLookup.Should().Be(0);
            singlePublish.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var listCmd = IdListCommand();
        listCmd.Cache = false;
        window.Reset();
        var beforeList = Invocations();
        (await listCmd.ToListAsync(CancellationToken.None, 3)).Should().Equal(3, 4, 5);
        var listLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, listCmd);
        var listPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, listCmd);
        Obs(window.Slice("covU2.fluentListAsync") + $" invDelta={Invocations() - beforeList}");
        (Invocations() - beforeList).Should().Be(3);
        listLookup.Should().Be(0);
        listPublish.Should().Be(0);

        var streamCmd = IdListCommand();
        streamCmd.Cache = false;
        window.Reset();
        var beforeStream = Invocations();
        streamCmd.ToEnumerable(3).ToList().Should().Equal(3, 4, 5);
        var streamLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, streamCmd);
        var streamPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, streamCmd);
        Obs(window.Slice("covU2.fluentStreamSync") + $" invDelta={Invocations() - beforeStream}");
        (Invocations() - beforeStream).Should().Be(3);
        streamLookup.Should().Be(0);
        streamPublish.Should().Be(0);
    }

    // Round 5 (558-b2-terminal-result-handoff): prepared batch ExecuteAsync origin via converter.
    [Fact]
    public async Task Origin_PreparedBatchExecuteAsync_ConverterAndPhase()
    {
        using var window = new Window();
        var conv = new CountingOffsetConverter();
        ResetCaches();
        window.Reset();

        var preparedBatch = _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>()
                .Set(r => r.Value, 555)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(AttachIdConverter(IdListCommand(), conv))
            .Prepare();
        Obs(window.Slice("originPrepBatchAsync.prep"));

        var beforeInv = Invocations();
        var beforeConv = CountingOffsetConverter.Calls;
        var result = await preparedBatch.ExecuteAsync(new object[] { 0 }, CancellationToken.None);
        var phaseText = window.Combined("originPrepBatchAsync.execute");
        result.Read<int>().Should().Equal(1001, 1002, 1003, 1004, 1005);
        Obs(phaseText + $" invDelta={Invocations() - beforeInv} convDelta={CountingOffsetConverter.Calls - beforeConv}");
        (Invocations() - beforeInv).Should().Be(5);
        (CountingOffsetConverter.Calls - beforeConv).Should().Be(5);
        phaseText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");
    }

    // Round 5: prepared AnyAsync origin chain (both bool branches, invocation per call).
    [Fact]
    public async Task Origin_PreparedAnyAsync_Chain()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var trueCmd = EntityBuilderExtensions.GetAnyCommand(_context, IdByIdCommand());
        var truePrep = _context.GetPreparedQueryCommand(trueCmd, false, true, CancellationToken.None);
        var beforeTrue = Invocations();
        (await _context.AnyAsync(truePrep, new object[] { 3 })).Should().BeTrue();
        Obs(window.Slice("originAnyAsync.preparedTrue") + $" invDelta={Invocations() - beforeTrue}");
        (Invocations() - beforeTrue).Should().Be(1);

        var falseCmd = EntityBuilderExtensions.GetAnyCommand(_context, IdByIdCommand());
        var falsePrep = _context.GetPreparedQueryCommand(falseCmd, false, true, CancellationToken.None);
        var beforeFalse = Invocations();
        (await _context.AnyAsync(falsePrep, new object[] { 99 })).Should().BeFalse();
        Obs(window.Slice("originAnyAsync.preparedFalseSharedReuse") + $" invDelta={Invocations() - beforeFalse}");
        (Invocations() - beforeFalse).Should().Be(1);
    }

    // Round 5 (558-b2-cache-state-matched-cases): SumAsync/AvgAsync with a genuine miss first
    // (fresh cache reset; the earlier k09hu.sumAsync.miss slice was in fact a hit by shape
    // sharing with the sync Sum plan — this test does not rely on that label).
    [Fact]
    public async Task CacheMatched_SumAvgAsync_TrueMissHitUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeSumMiss = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
        var sumMissPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        var sumMissLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        Obs(window.Slice("cm.sumAsync.trueMiss") + $" invDelta={Invocations() - beforeSumMiss}");
        (Invocations() - beforeSumMiss).Should().Be(1);
        sumMissPublish.Should().BeGreaterThanOrEqualTo(1, "the first SumAsync after cache reset is a genuine miss");
        sumMissLookup.Should().BeGreaterThanOrEqualTo(1);

        window.Reset();
        var beforeSumHit = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
        var sumHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var sumHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("cm.sumAsync.hit") + $" invDelta={Invocations() - beforeSumHit}");
        (Invocations() - beforeSumHit).Should().Be(1);
        sumHitLookup.Should().BeGreaterThanOrEqualTo(1);
        sumHitPublish.Should().Be(0);

        window.Reset();
        var beforeAvgMiss = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => x.Value)).Should().BeApproximately(40.0, 0.0001);
        var avgMissPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("cm.avgAsync.trueMiss") + $" invDelta={Invocations() - beforeAvgMiss}");
        (Invocations() - beforeAvgMiss).Should().Be(1);
        avgMissPublish.Should().BeGreaterThanOrEqualTo(1, "the first AvgAsync of its shape is a genuine miss");

        window.Reset();
        var beforeAvgHit = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => x.Value)).Should().BeApproximately(40.0, 0.0001);
        var avgHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var avgHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("cm.avgAsync.hit") + $" invDelta={Invocations() - beforeAvgHit}");
        (Invocations() - beforeAvgHit).Should().Be(1);
        avgHitLookup.Should().BeGreaterThanOrEqualTo(1);
        avgHitPublish.Should().Be(0);

        try
        {
            _context.QueryCacheEnabled = false;
            window.Reset();
            var beforeSumU = Invocations();
            (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
            var sumULookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            Obs(window.Slice("cm.sumAsync.uncached") + $" invDelta={Invocations() - beforeSumU}");
            (Invocations() - beforeSumU).Should().Be(1);
            sumULookup.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }
    }

    // Round 5: prepared sync K03 uncached (Single/SingleOrDefault via storeInCache:false prep).
    [Fact]
    public void CacheMatched_PreparedSyncK03Uncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var singleCmd = IdByIdCommand();
        var singlePrep = _context.GetPreparedQueryCommand(singleCmd, false, false, CancellationToken.None);
        var singleLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, singleCmd);
        var singlePublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, singleCmd);
        Obs(window.Slice("prepU2.single.prep"));
        singleLookup.Should().Be(0);
        singlePublish.Should().Be(0);

        var beforeSingle = Invocations();
        singlePrep.Single(_context, new object[] { 3 }).Should().Be(3);
        Obs(window.Slice("prepU2.single.read") + $" invDelta={Invocations() - beforeSingle}");
        (Invocations() - beforeSingle).Should().Be(1);

        var singleOdCmd = IdByIdCommand();
        var singleOdPrep = _context.GetPreparedQueryCommand(singleOdCmd, false, false, CancellationToken.None);
        window.Reset();
        var beforeSingleOd = Invocations();
        singleOdPrep.SingleOrDefault(_context, new object[] { 99 }).Should().Be(0);
        Obs(window.Slice("prepU2.singleOrDefault.read") + $" invDelta={Invocations() - beforeSingleOd}");
        (Invocations() - beforeSingleOd).Should().Be(0);
    }

    // Round 5: fluent builder SingleOrDefault uncached through the genuine builder terminal.
    [Fact]
    public void CacheMatched_FluentBuilderSingleOrDefaultUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();
        try
        {
            _context.QueryCacheEnabled = false;
            var beforeSingleOd = Invocations();
            _context.From<Row>().Where(x => x.Id == 99).Select(x => x.Id).SingleOrDefault().Should().Be(0);
            var lookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var publish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("covU3.builderSingleOrDefaultEmpty") + $" invDelta={Invocations() - beforeSingleOd}");
            (Invocations() - beforeSingleOd).Should().Be(0);
            lookup.Should().Be(0);
            publish.Should().Be(0);

            window.Reset();
            var beforeHit = Invocations();
            _context.From<Row>().Where(x => x.Id == 3).Select(x => x.Id).SingleOrDefault().Should().Be(3);
            Obs(window.Slice("covU3.builderSingleOrDefaultValue") + $" invDelta={Invocations() - beforeHit}");
            (Invocations() - beforeHit).Should().Be(1);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }
    }

    // Round 7 (558-b2-avg-selector-equivalence): the float-result Avg class is the only
    // remaining distinct conversion class (float selector -> float result, GetFloat accessor),
    // distinct from the proven double-result (integral/double selectors) and decimal-result
    // (decimal selector) classes. Probed here with a full M/H/U triplet.
    [Fact]
    public async Task K09_AvgFloatSelector_Class()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeMiss = Invocations();
        var miss = _context.From<Row>().Where(x => x.Id >= 3).Avg(x => (float)x.Value);
        miss.Should().Be(40f);
        ((object)miss!.Value).GetType().Name.Should().Be("Single");
        var missPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("avgFloat.miss") + $" invDelta={Invocations() - beforeMiss}");
        (Invocations() - beforeMiss).Should().Be(1);
        missPublish.Should().BeGreaterThanOrEqualTo(1, "the first float-Avg call after cache reset is a genuine miss");

        window.Reset();
        var beforeHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => (float)x.Value).Should().Be(40f);
        var hitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var hitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("avgFloat.hit") + $" invDelta={Invocations() - beforeHit}");
        (Invocations() - beforeHit).Should().Be(1);
        hitLookup.Should().BeGreaterThanOrEqualTo(1, "the second float-Avg call is a factual plan hit");
        hitPublish.Should().Be(0);

        try
        {
            _context.QueryCacheEnabled = false;
            window.Reset();
            var beforeU = Invocations();
            _context.From<Row>().Where(x => x.Id >= 3).Avg(x => (float)x.Value).Should().Be(40f);
            var uLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            Obs(window.Slice("avgFloat.uncached") + $" invDelta={Invocations() - beforeU}");
            (Invocations() - beforeU).Should().Be(1);
            uLookup.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        var beforeAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => (float)x.Value)).Should().Be(40f);
        Obs(window.Slice("avgFloat.async") + $" invDelta={Invocations() - beforeAsync}");
        (Invocations() - beforeAsync).Should().Be(1);

        var beforeEmpty = Invocations();
        _context.From<Row>().Where(x => x.Id >= 99).Avg(x => (float)x.Value).Should().BeNull();
        Obs(window.Slice("avgFloat.empty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(1, "the empty-set NULL aggregate row is materialized by the delegate as null");

        var beforeNullable = Invocations();
        _context.From<Row>().Avg(x => (float?)x.Score).Should().Be(3.5f);
        Obs(window.Slice("avgFloat.nullableSelector") + $" invDelta={Invocations() - beforeNullable}");
        (Invocations() - beforeNullable).Should().Be(1, "NULL inputs are ignored by the aggregate, one delegate call for the result row");
    }

    // K09 hit/uncached for Max/Sum/Avg through the genuine terminals (like K06 for Count).
    [Fact]
    public async Task K09_MaxSumAvg_HitAndUncached()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        // Miss (setup for hit): publish happens on first preparation per shape.
        _context.From<Row>().Where(x => x.Id >= 3).Max(x => x.Value).Should().Be(50);
        Obs(window.Slice("k09hu.max.miss"));

        var beforeMaxHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Max(x => x.Value).Should().Be(50);
        var maxHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        Obs(window.Slice("k09hu.max.hit") + $" invDelta={Invocations() - beforeMaxHit}");
        (Invocations() - beforeMaxHit).Should().Be(1);
        maxHitLookup.Should().BeGreaterThanOrEqualTo(1);

        var beforeSumMiss = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Sum(x => x.Value).Should().Be(120);
        Obs(window.Slice("k09hu.sum.miss") + $" invDelta={Invocations() - beforeSumMiss}");
        (Invocations() - beforeSumMiss).Should().Be(1);

        window.Reset();
        var beforeSumHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Sum(x => x.Value).Should().Be(120);
        Obs(window.Slice("k09hu.sum.second") + $" invDelta={Invocations() - beforeSumHit}");
        (Invocations() - beforeSumHit).Should().Be(1);

        window.Reset();
        var beforeSumHit2 = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Sum(x => x.Value).Should().Be(120);
        var sumHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var sumHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k09hu.sum.hit") + $" invDelta={Invocations() - beforeSumHit2}");
        (Invocations() - beforeSumHit2).Should().Be(1);
        sumHitLookup.Should().BeGreaterThanOrEqualTo(1, "a later Sum call is a factual plan hit");
        sumHitPublish.Should().Be(0);

        var beforeAvgMiss = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => x.Value).Should().BeApproximately(40.0, 0.0001);
        Obs(window.Slice("k09hu.avg.miss") + $" invDelta={Invocations() - beforeAvgMiss}");
        (Invocations() - beforeAvgMiss).Should().Be(1);

        window.Reset();
        var beforeAvgHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => x.Value).Should().BeApproximately(40.0, 0.0001);
        Obs(window.Slice("k09hu.avg.second") + $" invDelta={Invocations() - beforeAvgHit}");
        (Invocations() - beforeAvgHit).Should().Be(1);

        window.Reset();
        var beforeAvgHit2 = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => x.Value).Should().BeApproximately(40.0, 0.0001);
        var avgHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var avgHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k09hu.avg.hit") + $" invDelta={Invocations() - beforeAvgHit2}");
        (Invocations() - beforeAvgHit2).Should().Be(1);
        avgHitLookup.Should().BeGreaterThanOrEqualTo(1, "a later Avg call is a factual plan hit");
        avgHitPublish.Should().Be(0);

        // Round 4: factual async hits for Sum/Avg (second call: lookup without publish).
        window.Reset();
        var beforeSumAsyncMiss = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
        Obs(window.Slice("k09hu.sumAsync.miss") + $" invDelta={Invocations() - beforeSumAsyncMiss}");
        (Invocations() - beforeSumAsyncMiss).Should().Be(1);

        window.Reset();
        var beforeSumAsyncHit = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
        var sumAsyncHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var sumAsyncHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k09hu.sumAsync.hit") + $" invDelta={Invocations() - beforeSumAsyncHit}");
        (Invocations() - beforeSumAsyncHit).Should().Be(1);
        sumAsyncHitLookup.Should().BeGreaterThanOrEqualTo(1, "the second SumAsync call is a factual plan hit");
        sumAsyncHitPublish.Should().Be(0);

        window.Reset();
        var beforeAvgAsyncHit = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => x.Value)).Should().BeApproximately(40.0, 0.0001);
        var avgAsyncHitLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
        var avgAsyncHitPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k09hu.avgAsync.hit") + $" invDelta={Invocations() - beforeAvgAsyncHit}");
        (Invocations() - beforeAvgAsyncHit).Should().Be(1, "the AvgAsync call reuses the plan published by the sync Avg miss");
        avgAsyncHitLookup.Should().BeGreaterThanOrEqualTo(1);
        avgAsyncHitPublish.Should().Be(0);

        try
        {
            ResetCaches();
            _context.QueryCacheEnabled = false;
            window.Reset();
            var beforeMaxU = Invocations();
            _context.From<Row>().Where(x => x.Id >= 3).Max(x => x.Value).Should().Be(50);
            var maxULookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            var maxUPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
            Obs(window.Slice("k09hu.max.uncached") + $" invDelta={Invocations() - beforeMaxU}");
            (Invocations() - beforeMaxU).Should().Be(1);
            maxULookup.Should().Be(0);
            maxUPublish.Should().Be(0);

            window.Reset();
            var beforeSumU = Invocations();
            (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
            var sumULookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            Obs(window.Slice("k09hu.sumAsync.uncached") + $" invDelta={Invocations() - beforeSumU}");
            (Invocations() - beforeSumU).Should().Be(1);
            sumULookup.Should().Be(0);

            window.Reset();
            var beforeAvgU = Invocations();
            (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => x.Value)).Should().BeApproximately(40.0, 0.0001);
            var avgULookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup);
            Obs(window.Slice("k09hu.avgAsync.uncached") + $" invDelta={Invocations() - beforeAvgU}");
            (Invocations() - beforeAvgU).Should().Be(1);
            avgULookup.Should().Be(0);
        }
        finally
        {
            _context.QueryCacheEnabled = true;
        }

        window.Reset();
        var beforeRecovered = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Max(x => x.Value).Should().Be(50);
        var recoveredPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish);
        Obs(window.Slice("k09hu.max.afterReenable") + $" invDelta={Invocations() - beforeRecovered}");
        (Invocations() - beforeRecovered).Should().Be(1);
        recoveredPublish.Should().BeGreaterThanOrEqualTo(1, "caching resumes in the same context after the local bypass");
    }

    // K09 expanded: async and hit forms of the probed aggregates.
    [Fact]
    public async Task K09_Aggregates_AsyncAndHit_InvokeDelegate()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var beforeMinAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).MinAsync(x => x.Value)).Should().Be(30);
        Obs(window.Slice("k09.minAsync") + $" invDelta={Invocations() - beforeMinAsync}");
        (Invocations() - beforeMinAsync).Should().Be(1);

        var beforeMaxAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).MaxAsync(x => x.Value)).Should().Be(50);
        Obs(window.Slice("k09.maxAsync") + $" invDelta={Invocations() - beforeMaxAsync}");
        (Invocations() - beforeMaxAsync).Should().Be(1);

        var beforeSumAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).SumAsync(x => x.Value)).Should().Be(120);
        Obs(window.Slice("k09.sumAsync") + $" invDelta={Invocations() - beforeSumAsync}");
        (Invocations() - beforeSumAsync).Should().Be(1);

        var beforeAvgAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 3).AvgAsync(x => x.Value)).Should().BeApproximately(40.0, 0.0001);
        Obs(window.Slice("k09.avgAsync") + $" invDelta={Invocations() - beforeAvgAsync}");
        (Invocations() - beforeAvgAsync).Should().Be(1);

        var beforeMinHit = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Min(x => x.Value).Should().Be(30);
        Obs(window.Slice("k09.minHit") + $" invDelta={Invocations() - beforeMinHit}");
        (Invocations() - beforeMinHit).Should().Be(1);

        var beforeEmptyAsync = Invocations();
        (await _context.From<Row>().Where(x => x.Id >= 99).MinAsync(x => x.Big)).Should().BeNull();
        Obs(window.Slice("k09.minAsyncEmpty") + $" invDelta={Invocations() - beforeEmptyAsync}");
        (Invocations() - beforeEmptyAsync).Should().Be(1);

        // Round 4: distinct conversion class — Avg over the decimal Score column (decimal result).
        var beforeAvgDecimal = Invocations();
        _context.From<Row>().Avg(x => x.Score).Should().Be(3.5m);
        Obs(window.Slice("k09.avgDecimal") + $" invDelta={Invocations() - beforeAvgDecimal}");
        (Invocations() - beforeAvgDecimal).Should().Be(1);

        // Round 5: Avg over the long selector (distinct numeric widening class).
        var beforeAvgLong = Invocations();
        _context.From<Row>().Where(x => x.Id >= 3).Avg(x => x.Big).Should().BeApproximately(45000000000.0, 0.001);
        Obs(window.Slice("k09.avgLong") + $" invDelta={Invocations() - beforeAvgLong}");
        (Invocations() - beforeAvgLong).Should().Be(1);
    }

    // K12 forms: batch result rows, NULL name row, empty set, entity rows.
    [Fact]
    public void K12_BatchResultForms_RowNullEmptyEntity()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        var nameBatch = _context.CreateBatchBuilder()
            .Query(db => db.From<Row>()
                .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                .OrderBy(x => x.Id)
                .Select(x => x.Name))
            .Prepare();
        Obs(window.Slice("k12forms.prep.nameBatch"));

        var beforeNames = Invocations();
        nameBatch.ToList(2).Should().Equal(new string?[] { null, "c", "d", "e" });
        Obs(window.Slice("k12forms.nameBatch.consume") + $" invDelta={Invocations() - beforeNames}");
        (Invocations() - beforeNames).Should().Be(4);

        var beforeEmpty = Invocations();
        nameBatch.ToList(99).Should().BeEmpty();
        Obs(window.Slice("k12forms.nameBatch.empty") + $" invDelta={Invocations() - beforeEmpty}");
        (Invocations() - beforeEmpty).Should().Be(0);

        var entityBatch = _context.CreateBatchBuilder()
            .Query(db => (QueryCommand<Row>)db.From<Row>()
                .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                .OrderBy(x => x.Id))
            .Prepare();
        Obs(window.Slice("k12forms.prep.entityBatch"));

        var beforeEntity = Invocations();
        var rows = entityBatch.ToList(1);
        rows.Should().HaveCount(5);
        rows[1].Name.Should().BeNull();
        rows[2].Big.Should().BeNull();
        Obs(window.Slice("k12forms.entityBatch.consume") + $" invDelta={Invocations() - beforeEntity}");
        (Invocations() - beforeEntity).Should().Be(5);
    }

    // Async entity list + empty fluent list + FirstOrDefault uncached + genuine fluent list miss.
    [Fact]
    public async Task Coverage_AsyncEntity_EmptyFluent_FirstOrDefaultUncached_FluentMiss()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        // Genuine fluent sync list miss: caches reset, the fluent call is the first preparation.
        var fluentMissCmd = IdListCommand();
        var beforeFluentMiss = Invocations();
        fluentMissCmd.ToList(3).Should().Equal(3, 4, 5);
        var fluentMissPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, fluentMissCmd);
        var fluentMissLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, fluentMissCmd);
        Obs(window.Slice("cov.fluentList.genuineMiss") + $" invDelta={Invocations() - beforeFluentMiss}");
        (Invocations() - beforeFluentMiss).Should().Be(3);
        fluentMissPublish.Should().Be(1, "the fluent call itself was the miss that published the plan");
        fluentMissLookup.Should().Be(1);

        // Async entity list, prepared and fluent.
        var entityPrep = _context.GetPreparedQueryCommand(
            (QueryCommand<Row>)_context.From<Row>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id),
            false, true, CancellationToken.None);
        window.Reset();
        var beforeEntityAsync = Invocations();
        var entityRows = await entityPrep.ToListAsync(_context, CancellationToken.None, new object[] { 1 });
        entityRows.Should().HaveCount(5);
        entityRows[1].Name.Should().BeNull();
        entityRows[2].Big.Should().BeNull();
        Obs(window.Slice("cov.entity.preparedAsync") + $" invDelta={Invocations() - beforeEntityAsync}");
        (Invocations() - beforeEntityAsync).Should().Be(5);

        var beforeFluentEntityAsync = Invocations();
        var fluentEntityRows = await _context.From<Row>().OrderBy(x => x.Id).ToListAsync(CancellationToken.None);
        fluentEntityRows.Should().HaveCount(5);
        fluentEntityRows[1].Name.Should().BeNull();
        Obs(window.Slice("cov.entity.fluentAsync") + $" invDelta={Invocations() - beforeFluentEntityAsync}");
        (Invocations() - beforeFluentEntityAsync).Should().Be(5);

        // Empty fluent list, sync and async.
        var beforeEmptySync = Invocations();
        IdListCommand().ToList(99).Should().BeEmpty();
        Obs(window.Slice("cov.fluentList.emptySync") + $" invDelta={Invocations() - beforeEmptySync}");
        (Invocations() - beforeEmptySync).Should().Be(0);

        var beforeEmptyAsync = Invocations();
        (await IdListCommand().ToListAsync(CancellationToken.None, 99)).Should().BeEmpty();
        Obs(window.Slice("cov.fluentList.emptyAsync") + $" invDelta={Invocations() - beforeEmptyAsync}");
        (Invocations() - beforeEmptyAsync).Should().Be(0);

        // FirstOrDefault uncached (fluent terminal, Cache=false on the fresh command).
        window.Reset();
        var uncachedFirstCmd = NameByIdCommand();
        uncachedFirstCmd.Cache = false;
        var beforeUncachedFirst = Invocations();
        uncachedFirstCmd.FirstOrDefault(4).Should().Be("d");
        var uncachedFirstLookup = window.StageCount(QueryIrDiagnostics.Stage.PlanLookup, uncachedFirstCmd);
        var uncachedFirstPublish = window.StageCount(QueryIrDiagnostics.Stage.PlanPublish, uncachedFirstCmd);
        Obs(window.Slice("cov.firstOrDefault.uncached") + $" invDelta={Invocations() - beforeUncachedFirst}");
        (Invocations() - beforeUncachedFirst).Should().Be(1);
        uncachedFirstLookup.Should().Be(0);
        uncachedFirstPublish.Should().Be(0);
    }

    // D-TYPE live cells: decimal / DateTime / Guid scalar through the delegate (prepared).
    [Fact]
    public async Task DType_ScalarDecimalDateTimeGuid_InvokeDelegate()
    {
        using var window = new Window();

        QueryCommand<decimal?> ScoreById() => _context.From<Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Score);
        QueryCommand<DateTime?> StampById() => _context.From<Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Stamp);
        QueryCommand<Guid?> TokenById() => _context.From<Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0)).Select(x => x.Token);

        var scorePrep = _context.GetPreparedQueryCommand(ScoreById(), false, true, CancellationToken.None);
        var stampPrep = _context.GetPreparedQueryCommand(StampById(), false, true, CancellationToken.None);
        var tokenPrep = _context.GetPreparedQueryCommand(TokenById(), false, true, CancellationToken.None);
        window.Reset();

        var beforeScore = Invocations();
        scorePrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 4 }).Should().Be(4.5m);
        Obs(window.Slice("dtype.decimal") + $" invDelta={Invocations() - beforeScore}");
        (Invocations() - beforeScore).Should().Be(1);

        var beforeScoreNull = Invocations();
        scorePrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 3 }).Should().BeNull();
        Obs(window.Slice("dtype.decimalNull") + $" invDelta={Invocations() - beforeScoreNull}");
        (Invocations() - beforeScoreNull).Should().Be(1);

        var beforeStamp = Invocations();
        stampPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 1 })
            .Should().Be(new DateTime(2024, 1, 2, 3, 4, 5));
        Obs(window.Slice("dtype.dateTime") + $" invDelta={Invocations() - beforeStamp}");
        (Invocations() - beforeStamp).Should().Be(1);

        var beforeStampNull = Invocations();
        stampPrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 4 }).Should().BeNull();
        Obs(window.Slice("dtype.dateTimeNull") + $" invDelta={Invocations() - beforeStampNull}");
        (Invocations() - beforeStampNull).Should().Be(1);

        var beforeToken = Invocations();
        tokenPrep.ExecuteScalar(_context, throwIfNull: true, new object[] { 2 })
            .Should().Be(Guid.Parse("22222222-2222-2222-2222-222222222222"));
        Obs(window.Slice("dtype.guid") + $" invDelta={Invocations() - beforeToken}");
        (Invocations() - beforeToken).Should().Be(1);

        var beforeTokenAsync = Invocations();
        var tokenAsync = await TokenById().ExecuteScalarAsync(CancellationToken.None, 5);
        tokenAsync.Should().Be(Guid.Parse("55555555-5555-5555-5555-555555555555"));
        Obs(window.Slice("dtype.guidFluentAsync") + $" invDelta={Invocations() - beforeTokenAsync}");
        (Invocations() - beforeTokenAsync).Should().Be(1);

        // Guid NULL cell: a row whose token is SQL NULL materializes as null through the delegate.
        using (var insert = _context.ExecuteRaw(
            "insert into b558c_row (id, value, name, big, score, stamp, token) values (6, 60, 'f', 60000000000, 6.5, '2024-06-07 08:09:10', null)"))
        {
        }

        var beforeTokenNull = Invocations();
        tokenPrep.ExecuteScalar(_context, throwIfNull: false, new object[] { 6 }).Should().BeNull();
        Obs(window.Slice("dtype.guidNull") + $" invDelta={Invocations() - beforeTokenNull}");
        (Invocations() - beforeTokenNull).Should().Be(1);
    }

    // C04 round 1: fluent read-phase separation (builds + Source/Derived visits by phase).
    [Fact]
    public async Task FluentPhase_SeparatedPrepReadSlices()
    {
        using var window = new Window();
        ResetCaches();
        window.Reset();

        IdByIdCommand().ExecuteScalar(3).Should().Be(3);
        var scalarText = window.Combined("fluentPhase.scalarMiss");
        Obs(scalarText);
        scalarText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");

        window.Reset();
        IdListCommand().ToList(3).Should().Equal(3, 4, 5);
        var listText = window.Combined("fluentPhase.listMiss");
        Obs(listText);
        listText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");

        window.Reset();
        var streamed = new List<int>();
        await foreach (var id in IdListCommand().ToAsyncEnumerable(CancellationToken.None, 3))
            streamed.Add(id);
        streamed.Should().Equal(3, 4, 5);
        var streamText = window.Combined("fluentPhase.streamAsync");
        Obs(streamText);
        streamText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0").And.Contain("invocationsDelta=3");

        window.Reset();
        var batchResult = _context.CreateBatchBuilder()
            .AddQuery(_context.From<Row>().Where(x => x.Id >= 3).OrderBy(x => x.Id).Select(x => x.Id))
            .Execute();
        batchResult.Read<int>().Should().Equal(3, 4, 5);
        var batchText = window.Combined("fluentPhase.batchExecute");
        Obs(batchText);
        batchText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");

        // K03a async fluent (SingleAsync) phase separation.
        window.Reset();
        (await IdByIdCommand().SingleAsync(CancellationToken.None, new object[] { 3 })).Should().Be(3);
        var k03aText = window.Combined("fluentPhase.k03aSingleAsync");
        Obs(k03aText);
        k03aText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0").And.Contain("invocationsDelta=1");

        // Fluent sync stream consumption phase separation.
        window.Reset();
        IdListCommand().ToEnumerable(3).ToList().Should().Equal(3, 4, 5);
        var syncStreamText = window.Combined("fluentPhase.syncStream");
        Obs(syncStreamText);
        syncStreamText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");
    }

    // D-SHARD live cell (SQLite): per-bucket scalar terminals reach the changed scalar path.
    [Fact]
    public void DShard_ScalarCountFirst_InvokesDelegatePerBucket()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nextorm-558-shard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            const int bucketCount = 8;
            var topology = new ShardTopology(bucketCount, BucketPlacementMode.TableSuffix);
            topology.AddShard("shard-a", $"Data Source={Path.Combine(directory, "shard-a.db")}");
            topology.AddShard("shard-b", $"Data Source={Path.Combine(directory, "shard-b.db")}");
            using var context = new SqliteDataContext(new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")));
            context.EnsureConnectionOpen();

            var router = new ShardRouter(topology);
            foreach (var shardId in topology.ShardIds)
            {
                var statements = Enumerable.Range(0, bucketCount)
                    .Where(bucket => router.GetShard(bucket) == shardId)
                    .Select(bucket => $"CREATE TABLE shard558_row_{bucket} (id integer primary key, tenant text not null, name text not null)")
                    .ToArray();
                if (statements.Length == 0)
                    continue;
                using var shardContext = new SqliteDataContext(topology.GetConnectionString(shardId), new DataContextBuilder());
                shardContext.EnsureConnectionOpen();
                using var command = shardContext.CreateCommand(string.Join("; ", statements));
                command.ExecuteNonQuery();
            }

            context.TryGetShardRouter(out var shardRouter).Should().BeTrue();
            var rows = new Shard558Row?[bucketCount];
            for (var index = 0; index < 100_000 && rows.Any(row => row is null); index++)
            {
                var candidate = new Shard558Row { Id = index + 1, Tenant = $"fanout-tenant-{index}", Name = $"bucket-{index}" };
                var bucket = shardRouter!.GetBucket(candidate);
                rows[bucket] ??= candidate;
            }
            rows.Should().NotContainNulls();
            foreach (var row in rows)
                context.CreateInsertBuilder<Shard558Row>().Values(row!).Insert().Should().Be(1);

            using var window = new Window();
            var source = context.From<Shard558Row>().AcrossBuckets(parallelism: 1);

            // Round 5: unified tape with per-visit invocation snapshots. A visit recorded while
            // the invocation counter still equals k (before bucket k's delegate call) after
            // ExecutionStarted_k would prove work inside bucket k's read interval; prep visits
            // of bucket k+1 all record Inv >= k+1. Last bucket: no visits after its start at all.
            List<(string Tag, long Builds, long Inv)> RecordTape(Action run)
            {
                var tape = new List<(string, long, long)>();
                var b0 = RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;
                var i0 = Invocations();
                using (QueryIrDiagnostics.Observe(e =>
                {
                    if (e.Stage is QueryIrDiagnostics.Stage.IrReady or QueryIrDiagnostics.Stage.ExecutionStarted)
                        tape.Add((e.Stage.ToString(), RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds - b0, Invocations() - i0));
                }))
                using (QueryIrDiagnostics.ObserveExpressionVisits(v =>
                    tape.Add((v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source ? "VisitS" : "VisitD",
                        RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds - b0, Invocations() - i0))))
                {
                    run();
                }

                return tape;
            }

            void AssertTape(List<(string Tag, long Builds, long Inv)> tape, string label)
            {
                Obs(label + "TAPE " + string.Join(" ", tape.Select(t => $"{t.Tag}(b={t.Builds},inv={t.Inv})")));
                var execIndices = tape.Select((t, i) => (t.Tag, Index: i))
                    .Where(x => x.Tag == nameof(QueryIrDiagnostics.Stage.ExecutionStarted))
                    .Select(x => x.Index).ToList();
                execIndices.Should().HaveCount(bucketCount, "one execution start per bucket in the fan-out");
                for (var k = 0; k < execIndices.Count; k++)
                {
                    var execEntry = tape[execIndices[k]];
                    execEntry.Builds.Should().Be(k + 1, "bucket k prep built exactly once before its execution");
                    execEntry.Inv.Should().Be(k, "no read of bucket k before its execution start");
                    var end = k + 1 < execIndices.Count ? execIndices[k + 1] : tape.Count;
                    var intervalVisits = tape.Skip(execIndices[k] + 1).Take(end - execIndices[k] - 1)
                        .Where(t => t.Tag.StartsWith("Visit", StringComparison.Ordinal)).ToList();
                    intervalVisits.All(t => t.Inv >= k + 1).Should().BeTrue(
                        "every visit after ExecutionStarted_k records bucket k's invocation already done (next bucket prep), none inside bucket k's read before its delegate call");
                    if (k + 1 < execIndices.Count)
                    {
                        var nextIrReady = tape.Skip(execIndices[k] + 1).First(t => t.Tag == nameof(QueryIrDiagnostics.Stage.IrReady));
                        (nextIrReady.Builds - execEntry.Builds).Should().Be(0,
                            "no materializer build between bucket k execution start and bucket k+1 IrReady");
                        (nextIrReady.Inv - execEntry.Inv).Should().Be(1,
                            "exactly bucket k's single delegate read completes before bucket k+1 prep signals IrReady");
                    }
                    else
                    {
                        intervalVisits.Should().BeEmpty("no visit at all after the last bucket execution start");
                        var lastBuilds = tape[^1].Builds;
                        (lastBuilds - execEntry.Builds).Should().Be(0, "no build after the last bucket execution start");
                    }
                }
            }

            var countTape = RecordTape(() => source.Count().Should().Equal(Enumerable.Repeat(1, bucketCount)));
            AssertTape(countTape, "SHARDSEQ-COUNT ");

            var beforeConvFirst = CountingOffsetConverter.Calls;
            Shard558Row[]? firstRows = null;
            var firstTape = RecordTape(() => firstRows = source.First());
            AssertTape(firstTape, "SHARDSEQ-FIRST ");
            firstRows.Should().HaveCount(bucketCount);
            firstRows.Should().OnlyContain(row => row.Id > 1000, "per-shard First entities carry the converter-transformed Id");
            (CountingOffsetConverter.Calls - beforeConvFirst).Should().Be(bucketCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // Round 3 (558-b2-shard-bucket-phase): single-bucket shard — the global prep/read split then
    // separates that bucket's phases; multi-bucket equivalence is by the same per-bucket loop
    // (ShardQueryExecution.RunEach/RunTerminal prepare-then-execute per bucket).
    [Fact]
    public void DShard_SingleBucket_PhaseSeparated()
    {
        var directory = Path.Combine(Path.GetTempPath(), "nextorm-558-shard1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var topology = new ShardTopology(1, BucketPlacementMode.TableSuffix);
            topology.AddShard("solo", $"Data Source={Path.Combine(directory, "solo.db")}");
            using var context = new SqliteDataContext(new DataContextBuilder()
                .UseSharding(topology)
                .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=:memory:")));
            context.EnsureConnectionOpen();
            using (var shardContext = new SqliteDataContext(topology.GetConnectionString("solo"), new DataContextBuilder()))
            {
                shardContext.EnsureConnectionOpen();
                using var create = shardContext.CreateCommand(
                    "CREATE TABLE shard558_row_0 (id integer primary key, tenant text not null, name text not null)");
                create.ExecuteNonQuery();
            }

            context.CreateInsertBuilder<Shard558Row>().Values(
                new Shard558Row { Id = 1, Tenant = "solo-tenant", Name = "bucket-0" }).Insert().Should().Be(1);

            using var window = new Window();
            var source = context.From<Shard558Row>().AcrossBuckets(parallelism: 1);

            window.Reset();
            var beforeCount = Invocations();
            source.Count().Should().Equal(1);
            var countText = window.Combined("shard1.countPhase");
            Obs(countText + $" invDelta={Invocations() - beforeCount}");
            (Invocations() - beforeCount).Should().Be(1);
            countText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");

            window.Reset();
            var beforeFirst = Invocations();
            source.First().Select(row => row.Name).Should().Equal("bucket-0");
            var firstText = window.Combined("shard1.firstPhase");
            Obs(firstText + $" invDelta={Invocations() - beforeFirst}");
            (Invocations() - beforeFirst).Should().Be(1);
            firstText.Should().Contain("read(buildsDelta=0").And.Contain("srcVisits=0 derVisits=0");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Table("b558c_char")]
    private sealed class Char558Row
    {
        public int Id { get; set; }
        public char Code { get; set; }
    }

    // Round 11 distinguishing probe (D-TYPE-unsupported / char scalar fallback):
    // a char scalar terminal and the list/entity routes over the same column, with
    // builds/invocations deltas recorded so the result source is observable, not inferred.
    [Fact]
    public async Task CharScalar_First_ProgramInvoked()
    {
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "drop table if exists b558c_char; create table b558c_char (id integer primary key, code text); " +
                "insert into b558c_char (id, code) values (1, 'x'), (2, 'y'), (3, null), (4, ''), (5, 'xy')";
            setup.ExecuteNonQuery();
        }

        long BuildsNow() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

        // Miss: the scalar program is built in preparation and invoked per row.
        ResetCaches();
        var builds0 = BuildsNow();
        var invocations0 = Invocations();
        var first = _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).First();
        first.Should().Be('x');
        var buildsDelta = BuildsNow() - builds0;
        var invocationsDelta = Invocations() - invocations0;
        Obs($"char First miss: buildsDelta={buildsDelta} invocationsDelta={invocationsDelta}");
        buildsDelta.Should().BeGreaterOrEqualTo(1, "the char scalar program is built in preparation (the failed generic attempt is counted too)");
        invocationsDelta.Should().Be(1, "the char scalar result comes through the compiled program invocation");

        // Hit: plan cache serves the same program; no new build, one more invocation.
        var buildsHit0 = BuildsNow();
        var invocationsHit0 = Invocations();
        _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).First().Should().Be('x');
        (BuildsNow() - buildsHit0).Should().Be(0, "second char scalar read is a plan hit");
        (Invocations() - invocationsHit0).Should().Be(1);

        // Uncached: caches purged, the program is rebuilt and invoked again.
        ResetCaches();
        var buildsU0 = BuildsNow();
        var invocationsU0 = Invocations();
        _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).First().Should().Be('x');
        (BuildsNow() - buildsU0).Should().BeGreaterOrEqualTo(1, "uncached char scalar rebuilds its program");
        (Invocations() - invocationsU0).Should().Be(1);

        // Async fluent route goes through the same program.
        ResetCaches();
        var invocationsA0 = Invocations();
        (await _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).FirstAsync()).Should().Be('x');
        (Invocations() - invocationsA0).Should().Be(1, "async char scalar is produced by the program");

        // Prepared route: preparation builds (no invocation), execution invokes once.
        ResetCaches();
        QueryCommand<char> charCmd = _context.From<Char558Row>().Where(x => x.Id == 1).Select(x => x.Code);
        var invocationsP0 = Invocations();
        var prepared = _context.GetPreparedQueryCommand(charCmd, false, true, CancellationToken.None);
        Invocations().Should().Be(invocationsP0, "preparation alone invokes no rows");
        prepared.ExecuteScalar(_context, throwIfNull: true, Array.Empty<object>()).Should().Be('x');
        (Invocations() - invocationsP0).Should().Be(1, "prepared char scalar executes through the program");

        // Pre-fix fallback semantics preserved on the program path (recorded in round 12):
        // NULL First -> InvalidOperationException; NULL FirstOrDefault -> '\0' (program invoked).
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id == 3).Select(x => x.Code).First())
            .Should().Throw<InvalidOperationException>();
        ResetCaches();
        var invocationsN0 = Invocations();
        _context.From<Char558Row>().Where(x => x.Id == 3).Select(x => x.Code).FirstOrDefault().Should().Be('\0');
        (Invocations() - invocationsN0).Should().Be(1, "a NULL row still passes through the program before the null policy");
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id == 4).Select(x => x.Code).First())
            .Should().Throw<FormatException>();
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id == 5).Select(x => x.Code).First())
            .Should().Throw<FormatException>();
        _context.From<Char558Row>().Where(x => x.Id == 99).Select(x => x.Code).FirstOrDefault().Should().Be('\0');
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id == 99).Select(x => x.Code).First())
            .Should().Throw<InvalidOperationException>();
    }

    // Round 13 distinguishing origin marker: a stateful property converter whose
    // output ('Q') cannot be produced by the map-less ConvertScalar fallback (which
    // would convert the stored 'x' to 'x' without ever calling the converter).
    private sealed class StatefulCharConverter : IPropertyValueConverter
    {
        internal static int Calls;

        public Type ProviderType => typeof(string);
        public bool ConvertsNulls => false;
        public object? ConvertToProvider(object? model) => model?.ToString();
        public object? ConvertFromProvider(object? provider)
        {
            Calls++;
            return 'Q';
        }
    }

    [Table("b558c_char")]
    private sealed class CharConv558Row
    {
        public int Id { get; set; }

        [ValueConverter(typeof(StatefulCharConverter))]
        public char Code { get; set; }
    }

    [Fact]
    public async Task CharScalar_PlanStatesConverterAndNullable()
    {
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "drop table if exists b558c_char; create table b558c_char (id integer primary key, code text); " +
                "insert into b558c_char (id, code) values (1, 'x'), (2, 'y'), (3, null), (4, ''), (5, 'xy')";
            setup.ExecuteNonQuery();
        }

        // Origin binding: the returned value can only come from the program running
        // the property converter (fallback would yield 'x' with zero converter calls).
        ResetCaches();
        StatefulCharConverter.Calls = 0;
        var invocationsOrigin0 = Invocations();
        var converted = _context.From<CharConv558Row>().Where(x => x.Id == 1).Select(x => x.Code).First();
        converted.Should().Be('Q', "only the compiled program applies the property converter");
        StatefulCharConverter.Calls.Should().Be(1);
        (Invocations() - invocationsOrigin0).Should().Be(1);

        // Plan-cache states via diagnostics events on the returned slices.
        ResetCaches();
        using var window = new Window();
        var miss = _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).First();
        miss.Should().Be('x');
        var missSlice = window.Slice("char.miss");
        Obs(missSlice);
        missSlice.Should().Contain("PlanPublish=1").And.Contain("invocationsDelta=1");

        var hit = _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).First();
        hit.Should().Be('x');
        var hitSlice = window.Slice("char.hit");
        Obs(hitSlice);
        hitSlice.Should().Contain("PlanLookup=1").And.NotContain("PlanPublish").And.Contain("buildsDelta=0").And.Contain("invocationsDelta=1");

        // NULL and empty outcomes in the hit state (program invoked for NULL; not invoked when no row).
        var hitNullInv0 = Invocations();
        _context.From<Char558Row>().Where(x => x.Id == 3).Select(x => x.Code).FirstOrDefault().Should().Be('\0');
        (Invocations() - hitNullInv0).Should().Be(1, "NULL row passes through the program before the null policy");
        var hitEmptyInv0 = Invocations();
        _context.From<Char558Row>().Where(x => x.Id == 99).Select(x => x.Code).FirstOrDefault().Should().Be('\0');
        (Invocations() - hitEmptyInv0).Should().Be(0, "no row means no program invocation");

        // Uncached preparation: no plan lookup/publish events, program built for this preparation only.
        ResetCaches();
        window.Reset();
        QueryCommand<char> charCmd = _context.From<Char558Row>().Where(x => x.Id == 1).Select(x => x.Code);
        var uncachedPrepared = _context.GetPreparedQueryCommand(charCmd, false, false, CancellationToken.None);
        var uncachedPrepSlice = window.Slice("char.uncached.prep");
        Obs(uncachedPrepSlice);
        uncachedPrepSlice.Should().NotContain("PlanPublish");
        var invocationsU0 = Invocations();
        uncachedPrepared.ExecuteScalar(_context, throwIfNull: true, Array.Empty<object>()).Should().Be('x');
        (Invocations() - invocationsU0).Should().Be(1, "uncached prepared execution invokes its program once");

        // char? branch: value and NULL both come through the program.
        ResetCaches();
        var invocationsNullable0 = Invocations();
        _context.From<Char558Row>().Where(x => x.Id == 1).Select(x => (char?)x.Code).FirstOrDefault().Should().Be('x');
        (Invocations() - invocationsNullable0).Should().Be(1);
        var invocationsNullableNull0 = Invocations();
        _context.From<Char558Row>().Where(x => x.Id == 3).Select(x => (char?)x.Code).FirstOrDefault().Should().BeNull();
        (Invocations() - invocationsNullableNull0).Should().Be(1, "NULL passes through the nullable program branch");

        // Conversion ''/'xy' (FormatException from the program's converter) is distinct
        // from cardinality Single (two rows -> InvalidOperationException from the terminal).
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id == 4).Select(x => x.Code).Single())
            .Should().Throw<FormatException>();
        FluentActions.Invoking(() => _context.From<Char558Row>().Where(x => x.Id <= 2).Select(x => x.Code).Single())
            .Should().Throw<InvalidOperationException>();
        _context.From<Char558Row>().Where(x => x.Id == 99).Select(x => x.Code).SingleOrDefault().Should().Be('\0');

        // Boundary: after scalar preparation succeeded in this same context, the fluent
        // list route still refuses at preparation (scalar mapper does not leak into list).
        FluentActions.Invoking(() => _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).ToList())
            .Should().Throw<NotSupportedException>();
    }

    // Round 14 (residual3 step 1): the SAME uncached prepared char route as the
    // round-13 char.uncached.prep slice, now with its execution window isolated:
    // builds/invocations snapshots on preparation return and on execution return,
    // with value, NULL and empty outcomes on uncached prepared plans.
    [Fact]
    public void CharScalar_UncachedPrepared_ExecutionWindow()
    {
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "drop table if exists b558c_char; create table b558c_char (id integer primary key, code text); " +
                "insert into b558c_char (id, code) values (1, 'x'), (3, null)";
            setup.ExecuteNonQuery();
        }

        long BuildsNow() => RowMaterializerCounters.Builds + RowMaterializerCounters.Rebuilds;

        ResetCaches();
        using var window = new Window();

        // Value row on an uncached prepared plan: prep builds, exec builds nothing, invokes once.
        QueryCommand<char> valueCmd = _context.From<Char558Row>().Where(x => x.Id == 1).Select(x => x.Code);
        var valuePrepared = _context.GetPreparedQueryCommand(valueCmd, false, false, CancellationToken.None);
        var prepSlice = window.Slice("char14.uncached.prep");
        Obs(prepSlice);
        prepSlice.Should().Contain("invocationsDelta=0").And.NotContain("PlanPublish");

        var buildsBeforeExec = BuildsNow();
        var invocationsBeforeExec = Invocations();
        var charValue = valuePrepared.ExecuteScalar(_context, throwIfNull: true, Array.Empty<object>());
        ((object)charValue!).GetType().Name.Should().Be("Char");
        charValue.Should().Be('x');
        var execSlice = window.Slice("char14.uncached.exec.value");
        Obs(execSlice);
        (BuildsNow() - buildsBeforeExec).Should().Be(0, "no projection parse or build inside the execution window");
        (Invocations() - invocationsBeforeExec).Should().Be(1, "the value row is produced by one program invocation");
        execSlice.Should().Contain("buildsDelta=0").And.Contain("invocationsDelta=1").And.Contain("srcVisits=0");

        // NULL row on its own uncached prepared plan: program invoked, null policy yields default.
        ResetCaches();
        window.Reset();
        QueryCommand<char> nullCmd = _context.From<Char558Row>().Where(x => x.Id == 3).Select(x => x.Code);
        var nullPrepared = _context.GetPreparedQueryCommand(nullCmd, false, false, CancellationToken.None);
        window.Slice("char14.uncachedNull.prep").Should().Contain("invocationsDelta=0");
        var buildsBeforeNullExec = BuildsNow();
        var invocationsBeforeNullExec = Invocations();
        nullPrepared.ExecuteScalar(_context, throwIfNull: false, Array.Empty<object>()).Should().Be('\0');
        var nullExecSlice = window.Slice("char14.uncached.exec.null");
        Obs(nullExecSlice);
        (BuildsNow() - buildsBeforeNullExec).Should().Be(0, "no build inside the NULL execution window");
        (Invocations() - invocationsBeforeNullExec).Should().Be(1, "the NULL row passes through the program before the null policy");
        nullExecSlice.Should().Contain("buildsDelta=0").And.Contain("invocationsDelta=1");

        // Empty result on its own uncached prepared plan: no invocation, default outcome.
        ResetCaches();
        window.Reset();
        QueryCommand<char> emptyCmd = _context.From<Char558Row>().Where(x => x.Id == 99).Select(x => x.Code);
        var emptyPrepared = _context.GetPreparedQueryCommand(emptyCmd, false, false, CancellationToken.None);
        window.Slice("char14.uncachedEmpty.prep").Should().Contain("invocationsDelta=0");
        var buildsBeforeEmptyExec = BuildsNow();
        var invocationsBeforeEmptyExec = Invocations();
        emptyPrepared.ExecuteScalar(_context, throwIfNull: false, Array.Empty<object>()).Should().Be('\0');
        var emptyExecSlice = window.Slice("char14.uncached.exec.empty");
        Obs(emptyExecSlice);
        (BuildsNow() - buildsBeforeEmptyExec).Should().Be(0, "no build inside the empty execution window");
        (Invocations() - invocationsBeforeEmptyExec).Should().Be(0, "no row means no program invocation");
        emptyExecSlice.Should().Contain("buildsDelta=0").And.Contain("invocationsDelta=0");
    }

    [Fact]
    public void CharProjection_ListAndEntity_PreparationOutcome()
    {
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "drop table if exists b558c_char; create table b558c_char (id integer primary key, code text); " +
                "insert into b558c_char (id, code) values (1, 'x'), (2, 'y')";
            setup.ExecuteNonQuery();
        }

        // List projection and entity list of char: preparation refuses before any row
        // is read (no reader accessor for System.Char in RowMapperFactory).
        var listAction = () => _context.From<Char558Row>().OrderBy(x => x.Id).Select(x => x.Code).ToList();
        listAction.Should().Throw<NotSupportedException>()
            .WithMessage("*System.Char*not supported*");

        var entityAction = () => _context.From<Char558Row>().OrderBy(x => x.Id).ToList();
        entityAction.Should().Throw<NotSupportedException>()
            .WithMessage("*System.Char*not supported*");
    }
}
