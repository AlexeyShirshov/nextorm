using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Reflection;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

// #557 B2 contract probes drive cancellation with their own CancellationTokenSource
// and use CancellationToken.None in places where the token is not the variable under
// test, so xUnit1051's TestContext-token rule is not applicable in these files.
#pragma warning disable xUnit1051

/// <summary>
/// #557 B2 permanent contract coverage on live in-process SQLite: ready-plan binding per
/// mode, live results, affected rows, cancellation of a started streaming enumeration,
/// release at the ownership boundary, and no re-preparation/tree access after handoff.
/// </summary>
[Collection("Query plan cache")]
public sealed class Sqlite557ContractTests : IDisposable
{
    [Table("b557_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private sealed class CountingConnection(string connectionString) : SqliteConnection(connectionString)
    {
        public System.Collections.Concurrent.ConcurrentBag<CountingCommand> Created { get; } = new();

        protected override System.Data.Common.DbCommand CreateDbCommand()
        {
            var cmd = new CountingCommand(this);
            Created.Add(cmd);
            return cmd;
        }
    }

    private sealed class CountingCommand(SqliteConnection owner) : SqliteCommand(null, owner)
    {
        public int DisposeCount;

        protected override void Dispose(bool disposing)
        {
            Interlocked.Increment(ref DisposeCount);
            base.Dispose(disposing);
        }
    }

    private readonly CountingConnection _connection;
    private readonly ManualResetEventSlim _udfEntered = new(false);
    private readonly ManualResetEventSlim _udfRelease = new(false);
    private readonly SqliteDataContext _context;
    private readonly ITestOutputHelper _output;

    public Sqlite557ContractTests(ITestOutputHelper output)
    {
        _output = output;
        _connection = new CountingConnection("Data Source=:memory:");
        _connection.Open();
        _connection.CreateFunction("b557_wait", () =>
        {
            _udfEntered.Set();
            _udfRelease.Wait(TimeSpan.FromSeconds(60));
            return 4242;
        });
        using (var setup = _connection.CreateCommand())
        {
            setup.CommandText =
                "create table b557_row (id integer primary key, value integer, name text); " +
                "insert into b557_row (id, value, name) values " +
                "(1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c'), (4, 40, 'd'), (5, 50, 'e');";
            setup.ExecuteNonQuery();
        }

        _context = new SqliteDataContext(_connection, new DataContextBuilder());
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
    }

    public void Dispose()
    {
        _udfRelease.Set();
        _context.Dispose();
        _connection.Dispose();
        _udfEntered.Dispose();
        _udfRelease.Dispose();
    }

    private QueryCommand<int> IdGeCommand() => _context.From<Row>()
        .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
        .OrderBy(x => x.Id)
        .Select(x => x.Id);

    private IPreparedQueryCommand<int> PrepareIdGe()
        => _context.GetPreparedQueryCommand(IdGeCommand(), false, true, CancellationToken.None);

    private IPreparedStreamingQueryCommand<int> PrepareStreamingIdGe(PrepareOptions options = default)
        => IdGeCommand().PrepareStreaming(options, CancellationToken.None);

    private List<int> ValuesWhereId(int id) => _context.From<Row>()
        .Where(x => x.Id == id).Select(x => x.Value).ToList();

    private static object? Field(object instance, string name)
        => instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance);

    private static DbPreparedQueryCommand<int> PlanOf(object enumerator)
        => (DbPreparedQueryCommand<int>)Field(enumerator, "_compiledQuery")!;

    private static void AssertReaderReleased(DbDataReader reader)
    {
        var ex = FluentActions.Invoking(() => { reader.Read(); }).Should().Throw<Exception>().Which;
        ex.GetType().Name.Should().BeOneOf("ObjectDisposedException", "InvalidOperationException");
    }

    [Fact]
    public void C1_Sync_Prepared_LocalParams()
    {
        var prepared = PrepareIdGe();
        prepared.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
        prepared.ToList(_context, new object[] { 4 }).Should().Equal(4, 5);
    }

    [Fact]
    public async Task C1_Async_Prepared_LocalParams()
    {
        var prepared = PrepareIdGe();
        (await prepared.ToListAsync(_context, TestContext.Current.CancellationToken, new object[] { 3 }))
            .Should().Equal(3, 4, 5);
        (await prepared.ToListAsync(_context, TestContext.Current.CancellationToken, new object[] { 5 }))
            .Should().Equal(5);
    }

    [Fact]
    public async Task C1_Streaming_Prepared_LocalParams()
    {
        var prepared = PrepareStreamingIdGe();
        prepared.ToEnumerable(_context, new object[] { 4 }).ToList().Should().Equal(4, 5);

        var streamed = new List<int>();
        await foreach (var id in prepared.ToAsyncEnumerable(_context, CancellationToken.None, new object[] { 3 }))
            streamed.Add(id);
        streamed.Should().Equal(3, 4, 5);

        var streamed2 = new List<int>();
        await foreach (var id in prepared.ToAsyncEnumerable(_context, CancellationToken.None, new object[] { 5 }))
            streamed2.Add(id);
        streamed2.Should().Equal(5);
    }

    [Fact]
    public async Task C1_Scalar_Prepared_LocalParams()
    {
        var prepared = PrepareIdGe();
        prepared.ExecuteScalar(_context, throwIfNull: true, new object[] { 3 }).Should().Be(3);
        prepared.ExecuteScalar(_context, throwIfNull: true, new object[] { 4 }).Should().Be(4);
        (await prepared.ExecuteScalarAsync(_context, throwIfNull: true, TestContext.Current.CancellationToken, new object[] { 2 }))
            .Should().Be(2);
    }

    [Fact]
    public async Task C2b_Dml_AffectedRows()
    {
        _context.CreateUpdateBuilder<Row>().Set(r => r.Value, 400).Where(r => r.Id == 4).Update()
            .Should().Be(1);
        ValuesWhereId(4).Should().Equal(400);
        ValuesWhereId(5).Should().Equal(50);

        _context.CreateInsertBuilder<Row>()
            .Values([new Row { Id = 9, Value = 90, Name = "nine" }])
            .Insert().Should().Be(1);

        _context.CreateDeleteBuilder<Row>().Where(r => r.Id == 9).Delete().Should().Be(1);
        _context.CreateDeleteBuilder<Row>().Where(r => r.Id == 9).Delete().Should().Be(0);

        var asyncUpdated = await _context.CreateUpdateBuilder<Row>()
            .Set(r => r.Value, 111)
            .Where(r => r.Id == 1)
            .UpdateAsync(TestContext.Current.CancellationToken);
        asyncUpdated.Should().Be(1);
        ValuesWhereId(1).Should().Equal(111);
    }

    [Fact]
    public void C1_Batch_Prepared_LocalParams_And_C2b()
    {
        var preparedQuery = _context.CreateBatchBuilder()
            .Query(db => db.From<Row>()
                .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                .OrderBy(x => x.Id)
                .Select(x => x.Id))
            .Prepare();
        preparedQuery.ToList(2).Should().Equal(2);
        preparedQuery.ToList(4).Should().Equal(4);

        var preparedBatch = _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>()
                .Set(r => r.Value, 777)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(_context.From<Row>()
                .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                .Select(x => x.Value))
            .Prepare();

        preparedBatch.Execute(3).RecordsAffected.Should().Be(1);
        ValuesWhereId(3).Should().Equal(777);
        ValuesWhereId(4).Should().Equal(40);

        preparedBatch.Execute(4).RecordsAffected.Should().Be(1);
        ValuesWhereId(4).Should().Equal(777);
    }

    [Fact]
    public async Task C2c_Streaming_MidEnumerationCancel_Throws_And_ReleasesAtBoundary()
    {
        var prepared = PrepareStreamingIdGe();
        using var cts = new CancellationTokenSource();
        var received = new List<int>();
        var enumerator = prepared.ToAsyncEnumerable(_context, cts.Token, new object[] { 1 })
            .GetAsyncEnumerator();
        try
        {
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            received.Add(enumerator.Current);
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            received.Add(enumerator.Current);
            received.Should().Equal(1, 2);

            var plan = PlanOf(enumerator);
            var capturedReader = (DbDataReader)Field(enumerator, "_reader")!;
            capturedReader.Should().NotBeNull();
            plan.GetLeaseOwnerForTest(_connection).Should().NotBe(0);
            _output.WriteLine(
                $"STATE atCancel received=[{string.Join(",", received)}] enumerationCompleted=false rowsRemaining=3");
            cts.Cancel();

            var act = async () => await enumerator.MoveNextAsync();
            await act.Should().ThrowAsync<OperationCanceledException>();

            await enumerator.DisposeAsync();
            Field(enumerator, "_reader").Should().BeNull();
            Field(enumerator, "_lease").Should().BeNull();
            plan.GetLeaseOwnerForTest(_connection).Should().Be(0);
            AssertReaderReleased(capturedReader);

            PrepareIdGe().ToList(_context, new object[] { 1 }).Should().Equal(1, 2, 3, 4, 5);
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [Table("b557_big")]
    private sealed class BigRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private void EnsureBigTable()
    {
        ExecuteSqlite("create table if not exists b557_big (id integer primary key, value integer)");
        ExecuteSqlite("delete from b557_big");
        ExecuteSqlite("with recursive cnt(x) as (select 1 union all select x + 1 from cnt where x < 100000) insert into b557_big select x, x from cnt");
    }

    private void ExecuteSqlite(string sql)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // Deterministic started-state barrier on the real execution path: blocks inside the
    // operation (before execution, or after reader/scalar is ready but before delivery).
    // The barrier never throws cancellation itself; the test cancels while the operation
    // is provably in flight, then releases it.
    private sealed class ExecutionBarrierInterceptor(
        ManualResetEventSlim entered, ManualResetEventSlim release, bool blockAtExecuted) : IQueryInterceptor
    {
        private int _fired;

        public void CommandExecuting(CommandEventData eventData, DbCommand command)
        {
            if (!blockAtExecuted)
                MaybeBlock();
        }

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
        {
            if (blockAtExecuted)
                MaybeBlock();
        }

        private void MaybeBlock()
        {
            if (Interlocked.Exchange(ref _fired, 1) == 0)
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(60));
            }
        }
    }

    [Fact]
    public async Task C2c_AsyncList_BarrierStartedCancel_Throws()
    {
        EnsureBigTable();
        var prepared = _context.GetPreparedQueryCommand(
            _context.From<BigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
            false, true, CancellationToken.None);
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        _context.AddInterceptor(new ExecutionBarrierInterceptor(entered, release, blockAtExecuted: true));
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => prepared.ToListAsync(_context, cts.Token, new object[] { 1 }));
        try
        {
            entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("execution must reach the barrier in flight");
            task.IsCompleted.Should().BeFalse("started-state: reader created, list not yet returned");
            _output.WriteLine("STATE form=sqlite-async-list barrierEntered=true taskCompletedAtCancel=false");
            cts.Cancel();
        }
        finally
        {
            release.Set();
        }

        var act = async () => await task;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task C2c_AsyncScalar_BarrierStartedCancel_Throws()
    {
        EnsureBigTable();
        var prepared = _context.GetPreparedQueryCommand(
            _context.From<BigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
            false, true, CancellationToken.None);
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        _context.AddInterceptor(new ExecutionBarrierInterceptor(entered, release, blockAtExecuted: true));
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => prepared.ExecuteScalarAsync(_context, throwIfNull: true, cts.Token, new object[] { 1 }));
        try
        {
            entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("execution must reach the barrier in flight");
            task.IsCompleted.Should().BeFalse("started-state: scalar read, not yet returned");
            _output.WriteLine("STATE form=sqlite-async-scalar barrierEntered=true taskCompletedAtCancel=false");
            cts.Cancel();
        }
        finally
        {
            release.Set();
        }

        var act = async () => await task;
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task C2c_AsyncDml_BarrierStartedCancel_Throws_And_Unchanged()
    {
        EnsureBigTable();
        using var entered = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var before = _context.From<BigRow>().Where(x => x.Id == 1).Select(x => x.Value).First();
        _context.AddInterceptor(new ExecutionBarrierInterceptor(entered, release, blockAtExecuted: false));
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => _context.CreateUpdateBuilder<BigRow>()
            .Set(r => r.Value, r => r.Value + 1).Where(r => r.Id > 0).UpdateAsync(cts.Token));
        try
        {
            entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("execution must reach the barrier in flight");
            task.IsCompleted.Should().BeFalse("started-state: statement not yet executed");
            _output.WriteLine("STATE form=sqlite-async-dml barrierEntered=true taskCompletedAtCancel=false");
            cts.Cancel();
        }
        finally
        {
            release.Set();
        }

        var act = async () => await task;
        await act.Should().ThrowAsync<OperationCanceledException>();
        _context.From<BigRow>().Where(x => x.Id == 1).Select(x => x.Value).First().Should().Be(before);
    }

    [Fact]
    public async Task C2c_Async_PreCancelled_Throws_And_DmlUnchanged()
    {
#pragma warning disable xUnit1051 // cancellation probes own their token by design
        var prepared = PrepareIdGe();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await prepared.ToListAsync(_context, cts.Token, new object[] { 1 });
        await act.Should().ThrowAsync<OperationCanceledException>();

        var dmlAct = () => _context.CreateUpdateBuilder<Row>()
            .Set(r => r.Value, 999)
            .Where(r => r.Id == 1)
            .UpdateAsync(cts.Token);
        await dmlAct.Should().ThrowAsync<OperationCanceledException>();
        ValuesWhereId(1).Should().Equal(10);
    }

    [Fact]
    public async Task C2d_StreamingCompletion_ReleasesReaderLeaseAndOwnedCommand()
    {
        var prepared = PrepareStreamingIdGe();
        var enumerator = prepared.ToAsyncEnumerable(_context, TestContext.Current.CancellationToken, new object[] { 1 })
            .GetAsyncEnumerator();
        try
        {
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            var plan = PlanOf(enumerator);
            var capturedReader = (DbDataReader)Field(enumerator, "_reader")!;
            plan.GetLeaseOwnerForTest(_connection).Should().NotBe(0);

            await enumerator.DisposeAsync();

            Field(enumerator, "_reader").Should().BeNull();
            Field(enumerator, "_lease").Should().BeNull();
            plan.GetLeaseOwnerForTest(_connection).Should().Be(0);
            AssertReaderReleased(capturedReader);
        }
        finally
        {
            await enumerator.DisposeAsync();
        }

        var nonePrepared = PrepareStreamingIdGe(new PrepareOptions { Cache = PreparedCommandCache.None });
        var noneEnumerator = nonePrepared.ToAsyncEnumerable(_context, TestContext.Current.CancellationToken, new object[] { 1 })
            .GetAsyncEnumerator();
        try
        {
            (await noneEnumerator.MoveNextAsync()).Should().BeTrue();
            var nonePlan = PlanOf(noneEnumerator);
            var disposedBefore = nonePlan.DisposedCommandCount;
            var ownedCommand = (DbCommand)Field(noneEnumerator, "_ownedCommand")!;
            ownedCommand.Should().NotBeNull();

            await noneEnumerator.DisposeAsync();

            nonePlan.DisposedCommandCount.Should().Be(disposedBefore + 1);
            Field(noneEnumerator, "_ownedCommand").Should().BeNull();
        }
        finally
        {
            await noneEnumerator.DisposeAsync();
        }
    }

    private PreparedBatch PreparedUdfBatch() => _context.CreateBatchBuilder()
        .Raw("UPDATE b557_row SET value = b557_wait() WHERE id = 1")
        .AddQuery(_context.From<Row>().Where(x => x.Id == 1).Select(x => x.Value))
        .Prepare();

    [Fact]
    public async Task C2c_BatchUdf_StartedCancel_Throws()
    {
        var prepared = PreparedUdfBatch();
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => prepared.ExecuteAsync(new object?[] { }, cts.Token));
        var reached = _udfEntered.Wait(TimeSpan.FromSeconds(30));
        reached.Should().BeTrue("batch step must enter the UDF barrier inside real SQLite execution");
        var started = !task.IsCompleted;
        _output.WriteLine($"STATE form=sqlite-batch-udf udfEntered={reached} taskCompletedAtCancel={task.IsCompleted} started={started}");
        cts.Cancel();
        _udfRelease.Set();

        string outcome;
        BatchResult? result = null;
        try
        {
            result = await task;
            outcome = $"completed:recordsAffected={result.RecordsAffected}";
        }
        catch (OperationCanceledException ex)
        {
            outcome = $"OCE:{ex.GetType().Name}";
        }

        var valueAfter = ValuesWhereId(1);
        _output.WriteLine($"RESULT form=sqlite-batch-udf started={started} outcome={outcome} valueAfter=[{string.Join(",", valueAfter)}]");
        started.Should().BeTrue();
        // Contract outcome is cancellation; a normal completion here is a violation
        // that must stay visible as a failing probe (evidence round: no product fix).
        outcome.Should().StartWith("OCE:");
    }

    private PreparedBatch PreparedPlainBatch() => _context.CreateBatchBuilder()
        .Update(_context.CreateUpdateBuilder<Row>()
            .Set(r => r.Value, 555)
            .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
        .AddQuery(_context.From<Row>()
            .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
            .Select(x => x.Value))
        .Prepare();

    private (int Created, int Disposed) CommandCounts()
    {
        var created = 0;
        var disposed = 0;
        foreach (var cmd in _connection.Created)
        {
            created++;
            if (cmd.DisposeCount > 0)
                disposed++;
        }

        return (created, disposed);
    }

    [Fact]
    public async Task C2d_BatchLifecycle_Completion_RecyclesSameCommandInstance()
    {
        var prepared = PreparedPlainBatch();
        var before = CommandCounts();
        var result = await prepared.ExecuteAsync(new object?[] { 2 }, TestContext.Current.CancellationToken);
        var afterFirst = CommandCounts();
        result.RecordsAffected.Should().Be(1);
        _output.WriteLine(
            $"OBSERVED batch-lifecycle-completion createdDelta={afterFirst.Created - before.Created} " +
            $"disposedDelta={afterFirst.Disposed - before.Disposed} (beforeDisposed={before.Disposed})");

        // Second execution: recycled instances are reused (no new commands), disposed ones recreated.
        var result2 = await prepared.ExecuteAsync(new object?[] { 3 }, TestContext.Current.CancellationToken);
        var afterSecond = CommandCounts();
        result2.RecordsAffected.Should().Be(1);
        _output.WriteLine(
            $"OBSERVED batch-lifecycle-second createdDelta={afterSecond.Created - afterFirst.Created} " +
            $"disposedDelta={afterSecond.Disposed - afterFirst.Disposed}");
        (afterFirst.Created - before.Created).Should().Be(1, "one batch command created for the first completion boundary");
        (afterFirst.Disposed - before.Disposed).Should().Be(0,
            "completed execution returns its command to the cache instead of disposing it");
        (afterSecond.Created - afterFirst.Created).Should().Be(0,
            "the recycled same instance is reused without new creation");
        ValuesWhereId(2).Should().Equal(555);
    }

    [Fact]
    public async Task C2d_BatchLifecycle_Cancel_DisposesSameCommandInstance()
    {
        var prepared = PreparedUdfBatch();
        var before = CommandCounts();
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => prepared.ExecuteAsync(new object?[] { }, cts.Token));
        var reached = _udfEntered.Wait(TimeSpan.FromSeconds(30));
        reached.Should().BeTrue();
        var started = !task.IsCompleted;
        _output.WriteLine($"STATE form=sqlite-batch-lifecycle-cancel started={started}");
        cts.Cancel();
        _udfRelease.Set();

        string outcome;
        try
        {
            var r = await task;
            outcome = $"completed:recordsAffected={r.RecordsAffected}";
        }
        catch (OperationCanceledException ex)
        {
            outcome = $"OCE:{ex.GetType().Name}";
        }

        var after = CommandCounts();
        _output.WriteLine(
            $"OBSERVED batch-lifecycle-cancel outcome={outcome} createdDelta={after.Created - before.Created} " +
            $"disposedDelta={after.Disposed - before.Disposed}");
        started.Should().BeTrue();
        outcome.Should().StartWith("OCE:");
        (after.Created - before.Created).Should().Be(1, "one batch command was created for the cancelled call");
        (after.Disposed - before.Disposed).Should().Be(1,
            "the cancelled call's command is disposed at its boundary, before teardown");
    }
    private static string StageCounts(IEnumerable<QueryIrDiagnostics.Observation> events)
        => string.Join(",", events
            .GroupBy(e => e.Stage)
            .OrderBy(g => g.Key)
            .Select(g => $"{g.Key}={g.Count()}"));

    private static int SourceVisits(List<QueryIrDiagnostics.ExpressionVisit> visits)
        => visits.Count(v => v.Kind == QueryIrDiagnostics.ExpressionVisitKind.Source);

    [Fact]
    public async Task C3_GlobalWindows_NoReprepareOrTreeVisits_AfterHandoff()
    {
        var events = new List<QueryIrDiagnostics.Observation>();
        var visits = new List<QueryIrDiagnostics.ExpressionVisit>();
        using (QueryIrDiagnostics.Observe(events.Add))
        using (QueryIrDiagnostics.ObserveExpressionVisits(visits.Add))
        {
            var command = IdGeCommand();
            var prepared = _context.GetPreparedQueryCommand(command, false, true, CancellationToken.None);
            var streamingCommand = IdGeCommand();
            var streamingPrepared = streamingCommand.PrepareStreaming(default, CancellationToken.None);

            events.Should().Contain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && ReferenceEquals(e.Command, command));
            events.Should().Contain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, command));
            SourceVisits(visits).Should().BeGreaterThan(0);

            async Task AssertWindow(string mode, Func<Task> execute, QueryCommand<int> tracked)
            {
                events.Clear();
                visits.Clear();
                await execute();
                var winEvents = events.ToList();
                var winVisits = visits.ToList();
                _output.WriteLine(
                    $"WINDOW[{mode}] global=[{StageCounts(winEvents)}] tracked=[{StageCounts(winEvents.Where(e => ReferenceEquals(e.Command, tracked)))}] " +
                    $"sourceVisits={SourceVisits(winVisits)}");
                winEvents.Should().NotContain(
                    e => e.Stage == QueryIrDiagnostics.Stage.IrReady ||
                         e.Stage == QueryIrDiagnostics.Stage.PlanLookup ||
                         e.Stage == QueryIrDiagnostics.Stage.PlanPublish,
                    $"window[{mode}] is global: any command's re-preparation is rejected");
                SourceVisits(winVisits).Should().Be(0);
            }

            await AssertWindow("sync-list", () =>
            {
                prepared.ToList(_context, new object[] { 3 }).Should().Equal(3, 4, 5);
                return Task.CompletedTask;
            }, command);

            await AssertWindow("async-list", async () =>
            {
                (await prepared.ToListAsync(_context, TestContext.Current.CancellationToken, new object[] { 3 }))
                    .Should().Equal(3, 4, 5);
            }, command);

            await AssertWindow("scalar-sync", () =>
            {
                prepared.ExecuteScalar(_context, throwIfNull: true, new object[] { 4 }).Should().Be(4);
                return Task.CompletedTask;
            }, command);

            await AssertWindow("scalar-async", async () =>
            {
                (await prepared.ExecuteScalarAsync(_context, throwIfNull: true, TestContext.Current.CancellationToken, new object[] { 4 }))
                    .Should().Be(4);
            }, command);

            var deferred = streamingPrepared.ToAsyncEnumerable(_context, TestContext.Current.CancellationToken, new object[] { 3 });
            await AssertWindow("streaming-deferred", async () =>
            {
                var streamed = new List<int>();
                await foreach (var id in deferred)
                    streamed.Add(id);
                streamed.Should().Equal(3, 4, 5);
            }, streamingCommand);
        }
    }

    [Fact]
    public void C3_Batch_StrictWindow_NoReprepare()
    {
        var events = new List<QueryIrDiagnostics.Observation>();
        var visits = new List<QueryIrDiagnostics.ExpressionVisit>();
        using (QueryIrDiagnostics.Observe(events.Add))
        using (QueryIrDiagnostics.ObserveExpressionVisits(visits.Add))
        {
            var preparedBatch = _context.CreateBatchBuilder()
                .Update(_context.CreateUpdateBuilder<Row>()
                    .Set(r => r.Value, 555)
                    .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
                .AddQuery(_context.From<Row>()
                    .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                    .Select(x => x.Value))
                .Prepare();

            events.Should().Contain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady,
                "positive control: preparation emits IrReady");
            SourceVisits(visits).Should().BeGreaterThan(0, "positive control: preparation traverses trees");

            events.Clear();
            visits.Clear();
            var result = preparedBatch.Execute(2);
            var winEvents = events.ToList();
            var winVisits = visits.ToList();
            _output.WriteLine($"WINDOW[batch] global=[{StageCounts(winEvents)}] sourceVisits={SourceVisits(winVisits)}");

            winEvents.Should().NotContain(
                e => e.Stage == QueryIrDiagnostics.Stage.IrReady ||
                     e.Stage == QueryIrDiagnostics.Stage.PlanLookup ||
                     e.Stage == QueryIrDiagnostics.Stage.PlanPublish);
            SourceVisits(winVisits).Should().Be(0);
            result.RecordsAffected.Should().Be(1);
            ValuesWhereId(2).Should().Equal(555);
        }
    }
}
