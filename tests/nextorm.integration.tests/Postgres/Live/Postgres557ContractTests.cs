using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Reflection;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;
using Xunit;

namespace NextORM.Integration.Tests;

// #557 B2 contract probes drive cancellation with their own CancellationTokenSource
// and use CancellationToken.None in places where the token is not the variable under
// test, so xUnit1051's TestContext-token rule is not applicable in these files.
#pragma warning disable xUnit1051

/// <summary>
/// #557 B2 permanent contract coverage on live PostgreSQL through the external
/// <c>NEXTORM_POSTGRES_CONNECTION</c> route: ready-plan binding per mode, live results,
/// affected rows, cancellation of a started streaming enumeration, release at the
/// ownership boundary, and no re-preparation/tree access after the prepared handoff.
/// </summary>
public sealed class Postgres557ContractTests : IDisposable
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    [Table("b557_pg_row")]
    private sealed class Row
    {
        public int Id { get; set; }
        public int Value { get; set; }
        public string? Name { get; set; }
    }

    private readonly NpgsqlConnection _connection;
    private readonly PostgresDataContext _context;
    private readonly ITestOutputHelper _output;

    public Postgres557ContractTests(ITestOutputHelper output)
    {
        _output = output;
        var route = Environment.GetEnvironmentVariable("NEXTORM_POSTGRES_CONNECTION");
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(route),
            "Requires the external NEXTORM_POSTGRES_CONNECTION route (wslc live PostgreSQL).");
        Gate.Wait();
        _connection = new NpgsqlConnection(route);
        _connection.Open();
        _context = new PostgresDataContext(_connection, new DataContextBuilder());
        ExecuteRaw("drop table if exists b557_pg_row");
        ExecuteRaw("create table b557_pg_row (id integer primary key, value integer, name text)");
        ExecuteRaw("insert into b557_pg_row (id, value, name) values " +
                   "(1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c'), (4, 40, 'd'), (5, 50, 'e')");
        QueryPlanStore.Clear();
        _context.PurgeQueryCache();
    }

    public void Dispose()
    {
        try
        {
            ExecuteRaw("drop table if exists b557_pg_row");
        }
        finally
        {
            _context.Dispose();
            _connection.Dispose();
            Gate.Release();
        }
    }

    private void ExecuteRaw(string sql)
    {
        using var result = _context.ExecuteRaw(sql);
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

    // -----------------------------------------------------------------------------------------
    // C1/C2a/C2b binding and live outcomes per mode
    // -----------------------------------------------------------------------------------------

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

    // -----------------------------------------------------------------------------------------
    // C2c cancellation of a started operation; C2d release on the same instances
    // -----------------------------------------------------------------------------------------

    // #557 B2 defect 557-C2c-pg-streaming-cancel: cancelling a started streaming enumeration
    // must surface cancellation instead of delivering the buffered remainder.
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

            // Started-state carrier: enumeration is live with rows remaining at the request.
            var plan = PlanOf(enumerator);
            var capturedReader = (DbDataReader)Field(enumerator, "_reader")!;
            capturedReader.Should().NotBeNull();
            plan.GetLeaseOwnerForTest(_connection).Should().NotBe(0);
            _output.WriteLine(
                $"STATE atCancel received=[{string.Join(",", received)}] enumerationCompleted=false rowsRemaining=3");
            cts.Cancel();

            var act = async () => await enumerator.MoveNextAsync();
            await act.Should().ThrowAsync<OperationCanceledException>();

            // Boundary snapshot before any test teardown: this DisposeAsync is the
            // enumeration's own release action on the captured instances.
            await enumerator.DisposeAsync();
            Field(enumerator, "_reader").Should().BeNull();
            Field(enumerator, "_lease").Should().BeNull();
            plan.GetLeaseOwnerForTest(_connection).Should().Be(0);
            AssertReaderReleased(capturedReader);
            _output.WriteLine("OBSERVED postCancelRelease readerCleared=true leaseOwner=0 readerDisposed=check-passed");

            // Supplement only: the same context remains usable (not the release proof).
            PrepareIdGe().ToList(_context, new object[] { 1 }).Should().Equal(1, 2, 3, 4, 5);
        }
        finally
        {
            await enumerator.DisposeAsync();
        }
    }

    [Table("b557_pg_big")]
    private sealed class BigRow
    {
        public int Id { get; set; }
        public int Value { get; set; }
    }

    private void EnsureBigTable()
    {
        ExecuteRaw("drop table if exists b557_pg_big");
        ExecuteRaw("create table b557_pg_big (id integer primary key, value integer)");
        ExecuteRaw("insert into b557_pg_big select g, g from generate_series(1, 100000) g");
    }

    // Deterministic started-state barrier: blocks inside the real execution at
    // CommandExecuted (reader created / scalar value already read, nothing delivered
    // to the caller yet). The barrier never throws cancellation itself; the test
    // cancels the token while the operation is provably in flight, then releases it.
    private sealed class ExecutionBarrierInterceptor(
        ManualResetEventSlim entered, ManualResetEventSlim release) : IQueryInterceptor
    {
        private int _fired;

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
        {
            // One-shot: only the operation under test pauses; later queries pass through.
            if (Interlocked.Exchange(ref _fired, 1) == 0)
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(60));
            }
        }
    }

    // #557 round 2 defect (same class as 557-C2c-pg-streaming-cancel): a started PG async-list
    // cancelled after its reader was created (buffered branch) must surface cancellation
    // instead of returning the accumulated list.
    [Fact]
    public async Task C2c_AsyncList_StartedCancel_Throws_InBufferedReadBranch()
    {
        EnsureBigTable();
        try
        {
            var prepared = _context.GetPreparedQueryCommand(
                _context.From<BigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
                false, true, CancellationToken.None);
            using var entered = new ManualResetEventSlim(false);
            using var release = new ManualResetEventSlim(false);
            _context.AddInterceptor(new ExecutionBarrierInterceptor(entered, release));
            using var cts = new CancellationTokenSource();
            var task = Task.Run(() => prepared.ToListAsync(_context, cts.Token, new object[] { 1 }));
            try
            {
                entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("execution must reach the barrier with the operation in flight");
                task.IsCompleted.Should().BeFalse("started-state: reader created, list not yet returned at cancel time");
                _output.WriteLine("STATE form=async-list barrierEntered=true taskCompletedAtCancel=false");
                cts.Cancel();
            }
            finally
            {
                release.Set();
            }

            var act = async () => await task;
            await act.Should().ThrowAsync<OperationCanceledException>();

            // A completed result is not retroactively cancelled by a later Cancel().
            using var doneCts = new CancellationTokenSource();
            var doneRows = await PrepareIdGe().ToListAsync(_context, doneCts.Token, new object[] { 3 });
            doneCts.Cancel();
            doneRows.Should().Equal(3, 4, 5);
        }
        finally
        {
            ExecuteRaw("drop table if exists b557_pg_big");
        }
    }

    // #557 round 2 defect (same class): a started PG async-scalar cancelled after its
    // value was read but before return must surface cancellation instead of the value.
    [Fact]
    public async Task C2c_AsyncScalar_StartedCancel_Throws_InBufferedReadBranch()
    {
        EnsureBigTable();
        try
        {
            var prepared = _context.GetPreparedQueryCommand(
                _context.From<BigRow>().Where(x => x.Id >= SqlFunctions.Parameter<int>(0)).OrderBy(x => x.Id).Select(x => x.Id),
                false, true, CancellationToken.None);
            using var entered = new ManualResetEventSlim(false);
            using var release = new ManualResetEventSlim(false);
            _context.AddInterceptor(new ExecutionBarrierInterceptor(entered, release));
            using var cts = new CancellationTokenSource();
            var task = Task.Run(() => prepared.ExecuteScalarAsync(_context, throwIfNull: true, cts.Token, new object[] { 1 }));
            try
            {
                entered.Wait(TimeSpan.FromSeconds(30)).Should().BeTrue("execution must reach the barrier with the operation in flight");
                task.IsCompleted.Should().BeFalse("started-state: scalar read, not yet returned at cancel time");
                _output.WriteLine("STATE form=async-scalar barrierEntered=true taskCompletedAtCancel=false");
                cts.Cancel();
            }
            finally
            {
                release.Set();
            }

            var act = async () => await task;
            await act.Should().ThrowAsync<OperationCanceledException>();

            using var doneCts = new CancellationTokenSource();
            var doneValue = await PrepareIdGe().ExecuteScalarAsync(_context, throwIfNull: true, doneCts.Token, new object[] { 3 });
            doneCts.Cancel();
            doneValue.Should().Be(3);
        }
        finally
        {
            ExecuteRaw("drop table if exists b557_pg_big");
        }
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
        // Connection policy: lease held during enumeration, released at DisposeAsync.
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

        // None policy: the execution owns its command; disposal increments the plan counter.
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

    // -----------------------------------------------------------------------------------------
    // C2d batch lifecycle via the internal BatchExecutionDiagnostics observer (round 3):
    // same executable instance must be acquired and released/disposed before teardown.
    // -----------------------------------------------------------------------------------------

    private sealed class BatchEvents
    {
        public List<BatchExecutionDiagnostics.Observation> Events { get; } = new();

        public void Record(BatchExecutionDiagnostics.Observation observation)
        {
            lock (Events)
                Events.Add(observation);
        }

        public BatchExecutionDiagnostics.Observation[] Snapshot()
        {
            lock (Events)
                return Events.ToArray();
        }
    }

    [Fact]
    public async Task C2d_BatchLifecycle_Completion_ReleasesSameExecutableBeforeReturn()
    {
        var preparedBatch = _context.CreateBatchBuilder()
            .Update(_context.CreateUpdateBuilder<Row>()
                .Set(r => r.Value, 555)
                .Where(r => r.Id == SqlFunctions.Parameter<int>(0)))
            .AddQuery(_context.From<Row>()
                .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
                .Select(x => x.Value))
            .Prepare();

        var capture = new BatchEvents();
        using (BatchExecutionDiagnostics.Observe(capture.Record))
        {
            var result = await preparedBatch.ExecuteAsync(new object?[] { 2 }, TestContext.Current.CancellationToken);
            // Snapshot immediately on return, before any other observation or teardown.
            var events = capture.Snapshot();
            _output.WriteLine(
                $"OBSERVED pg-batch-lifecycle-completion events=[{string.Join(",", events.Select(e => $"{e.Stage}:recycled={e.Recycled}"))}]");
            result.RecordsAffected.Should().Be(1);
            var acquired = events.Where(e => e.Stage == BatchExecutionDiagnostics.Stage.Acquired).ToList();
            var released = events.Where(e => e.Stage == BatchExecutionDiagnostics.Stage.Released).ToList();
            acquired.Should().NotBeEmpty();
            released.Should().ContainSingle();
            acquired.Should().Contain(e => ReferenceEquals(e.Executable, released[0].Executable),
                "the released executable is the acquired instance of this call");
        }

        ValuesWhereId(2).Should().Equal(555);
    }

    [Fact]
    public async Task C2d_BatchLifecycle_StartedCancel_DisposesSameExecutableBeforeReturn()
    {
        EnsureBigTable();
        try
        {
            var preparedQuery = _context.CreateBatchBuilder()
                .Query(db => db.From<BigRow>()
                    .Where(x => x.Id >= SqlFunctions.Parameter<int>(0))
                    .OrderBy(x => x.Id)
                    .Select(x => x.Id))
                .Prepare();

            var sawStarted = false;
            BatchExecutionDiagnostics.Observation[]? startedEvents = null;
            string? startedOutcome = null;
            for (var attempt = 0; attempt < 10 && !sawStarted; attempt++)
            {
                var capture = new BatchEvents();
                using var cts = new CancellationTokenSource();
                using (BatchExecutionDiagnostics.Observe(capture.Record))
                {
                    var task = preparedQuery.ToListAsync(new object[] { 1 }, cts.Token);
                    sawStarted = !task.IsCompleted;
                    _output.WriteLine($"STATE form=pg-batch-cancel attempt={attempt} taskCompletedAtSample={task.IsCompleted}");
                    if (!sawStarted)
                        continue;
                    cts.Cancel();
                    try
                    {
                        await task;
                        startedOutcome = "completed-no-exception";
                    }
                    catch (OperationCanceledException ex)
                    {
                        startedOutcome = $"OCE:{ex.GetType().Name}";
                    }

                    // Snapshot on the cancel boundary, inside the scope, before teardown.
                    startedEvents = capture.Snapshot();
                }
            }

            sawStarted.Should().BeTrue("cancellation must land while the batch call is still running");
            startedOutcome.Should().StartWith("OCE:");
            startedEvents.Should().NotBeNull();
            var acquired = startedEvents!.Where(e => e.Stage == BatchExecutionDiagnostics.Stage.Acquired).ToList();
            var released = startedEvents.Where(e => e.Stage == BatchExecutionDiagnostics.Stage.Released).ToList();
            _output.WriteLine(
                $"OBSERVED pg-batch-lifecycle-cancel events=[{string.Join(",", startedEvents.Select(e => $"{e.Stage}:recycled={e.Recycled}"))}]");
            acquired.Should().NotBeEmpty();
            released.Should().ContainSingle();
            released[0].Recycled.Should().BeFalse("a cancelled execution is not recycled into the cache");
            acquired.Should().Contain(e => ReferenceEquals(e.Executable, released[0].Executable),
                "the disposed executable is the acquired instance of this call");
        }
        finally
        {
            ExecuteRaw("drop table if exists b557_pg_big");
        }
    }

    // -----------------------------------------------------------------------------------------
    // C3 global windows after the prepared handoff (incl. deferred enumeration, batch steps)
    // -----------------------------------------------------------------------------------------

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

            // Positive control: carriers demonstrably fire during preparation.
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

            // Deferred enumeration: the sequence is created before the window reset;
            // execution (and any tree access) would happen inside the window.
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
