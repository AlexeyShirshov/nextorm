using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using System.Text;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Issue #533 (IR/A) live DB evidence: every affected entry point obtains its prepared IR before a plan
/// lookup or execution on a real SQLite database, including nested commands, cache-off preparation,
/// DML sources, batches, streaming and explicit prepare. The order is observed through the internal
/// preparation boundary seam.
/// </summary>
[Collection("Query plan cache")]
public sealed class SqliteIrEntryPointLiveTests : IDisposable
{
    private const string RowsTable = "ir533_rows";
    private const string TargetTable = "ir533_target";

    public SqliteIrEntryPointLiveTests() => QueryPlanStore.Clear();

    public void Dispose() => QueryPlanStore.Clear();

    private static SqliteConnection OpenSeededConnection()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                create table {RowsTable} (id integer not null primary key, name text not null);
                create table {TargetTable} (id integer not null primary key, name text not null);
                insert into {RowsTable} (id, name) values (1, 'a'), (2, 'b'), (3, 'c');
                """;
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteDataContext CreateContext(SqliteConnection connection)
        => new(connection, new DataContextBuilder());

    private static List<QueryIrDiagnostics.Observation> Capture(out IDisposable scope)
    {
        var events = new List<QueryIrDiagnostics.Observation>();
        scope = QueryIrDiagnostics.Observe(events.Add);
        return events;
    }

    private static void AssertIrReady(QueryCommand command)
    {
        command.IsPrepared.Should().BeTrue("preparation must complete before the command is usable");
        command.Prep.Should().NotBeNull();
        var analysis = command.Prep!.Analysis;
        analysis.Should().NotBeNull("every prepared command carries its IR analysis");
        analysis!.Shape.Should().NotBeNull("the packed IR stream is the identity of the command");
        analysis.Handles.Should().NotBeNull();
        analysis.Captures.Should().NotBeNull();
    }

    private static int IndexOf(List<QueryIrDiagnostics.Observation> events,
        QueryIrDiagnostics.Stage stage, QueryCommand? command = null)
        => command is null
            ? events.FindIndex(e => e.Stage == stage)
            : events.FindIndex(e => e.Stage == stage && ReferenceEquals(e.Command, command));

    private static int MutationReadyIndex(List<QueryIrDiagnostics.Observation> events)
        => events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Mutation is not null);

    private static void AssertNoIrOrExecutionBoundaries(List<QueryIrDiagnostics.Observation> events)
        => events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
            || e.Stage == QueryIrDiagnostics.Stage.PlanLookup
            || e.Stage == QueryIrDiagnostics.Stage.PlanPublish
            || e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted,
            "stopped preparation must not issue IR, plan or execution boundaries");

    private static void AssertPreparedBeforeLookup(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command);
        ready.Should().BeGreaterThanOrEqualTo(0, "the command's IR must be recorded as ready");
        events[ready].Analysis.Should().NotBeNull().And.BeSameAs(command.Prep!.Analysis);

        var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command);
        lookup.Should().BeGreaterThanOrEqualTo(0, "a cacheable command looks up its prepared plan");
        lookup.Should().BeGreaterThan(ready, "the plan lookup must happen after IR readiness");

        var publish = IndexOf(events, QueryIrDiagnostics.Stage.PlanPublish, command);
        if (publish >= 0)
            publish.Should().BeGreaterThan(ready, "publication must happen after IR readiness");
    }

    private static void AssertPreparedBeforeExecution(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        AssertIrReady(command);
        var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command);
        ready.Should().BeGreaterThanOrEqualTo(0);
        var execution = IndexOf(events, QueryIrDiagnostics.Stage.ExecutionStarted);
        execution.Should().BeGreaterThan(ready, "execution starts only after the command's IR is ready");
    }

    private static void AssertAnyPreparedBeforeExecution(List<QueryIrDiagnostics.Observation> events)
    {
        var ready = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null);
        ready.Should().BeGreaterThanOrEqualTo(0, "the command must record its IR before execution");
        AssertIrReady(events[ready].Command!);
        var execution = IndexOf(events, QueryIrDiagnostics.Stage.ExecutionStarted);
        execution.Should().BeGreaterThan(ready, "execution starts only after a command IR is ready");
    }

    private static void AssertNoLookupOrPublish(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        events.Should().NotContain(e => ReferenceEquals(e.Command, command)
            && (e.Stage == QueryIrDiagnostics.Stage.PlanLookup || e.Stage == QueryIrDiagnostics.Stage.PlanPublish),
            "cache-off preparation must skip only lookup and publication");
    }

    [Fact]
    public void Select_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var min = 1;
        var command = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);

        var events = Capture(out var scope);
        using (scope)
        {
            command.ToList().Should().Equal(2, 3);
            AssertPreparedBeforeLookup(events, command);
            AssertPreparedBeforeExecution(events, command);
        }
    }

    [Fact]
    public void Any_Count_LongCount_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var min = 1;

        var builder = ctx.From<IrRow>().Where(x => x.Id > min);
        var events = Capture(out var scope);
        using (scope)
        {
            builder.Any().Should().BeTrue();
            ctx.AnyCommand.Should().NotBeNull();
            var any = ctx.AnyCommand!.Value;
            AssertPreparedBeforeLookup(events, any);
            any.ReferencedQueries.Should().ContainSingle();
            AssertIrReady(any.ReferencedQueries[0]);
            AssertPreparedBeforeExecution(events, any);
        }

        events = Capture(out scope);
        using (scope)
        {
            ctx.From<IrRow>().Where(x => x.Id > min).Count().Should().Be(2);
            AssertAnyPreparedBeforeLookupAndExecution(events);
        }

        events = Capture(out scope);
        using (scope)
        {
            ctx.From<IrRow>().Where(x => x.Id > min).LongCount().Should().Be(2L);
            AssertAnyPreparedBeforeLookupAndExecution(events);
        }
    }

    [Fact]
    public void RawSql_WithSqlAndPrepareFromSql_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var token = TestContext.Current.CancellationToken;
        var min = 1;

        var raw = ctx.From<IrRow>().Select(x => x.Id);
        raw.WithSql("select id from ir533_rows where id > @min order by id", new { min });
        var events = Capture(out var scope);
        using (scope)
        {
            raw.ToList().Should().Equal(2, 3);
            AssertPreparedBeforeLookup(events, raw);
            AssertPreparedBeforeExecution(events, raw);
        }

        var rawMin = 2;
        var rawCommand = ctx.From<IrRow>().Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var prepared = rawCommand.PrepareFromSql(
                "select id from ir533_rows where id > @min order by id", new { min = rawMin }, PrepareFromSqlMode.StoreInCache, token);
            prepared.ToList(ctx).Should().Equal(3);
            AssertPreparedBeforeLookup(events, rawCommand);
            AssertPreparedBeforeExecution(events, rawCommand);
        }
    }

    [Fact]
    public void FromSqlSource_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var min = 1;
        var command = ctx.From(RowsTable)
            .Where(t => t["id"].AsInt > min)
            .Select(t => t["id"].AsInt);

        var events = Capture(out var scope);
        using (scope)
        {
            command.ToList().Should().BeEquivalentTo(new[] { 2, 3 });
            AssertPreparedBeforeLookup(events, command);
            AssertPreparedBeforeExecution(events, command);
        }
    }

    [Fact]
    public void PlainProjection_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var plain = ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            plain.ToList().Should().Equal(1, 2, 3);
            AssertPreparedBeforeLookup(events, plain);
            AssertPreparedBeforeExecution(events, plain);
        }

        // A second fresh command with the same plain shape takes the program match only after its own
        // IR, hash and slots are complete; the first factual search is traced between IR ready and the hit.
        var repeated = ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            repeated.ToList().Should().Equal(1, 2, 3);
            AssertIrReady(repeated);
            var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, repeated);
            ready.Should().BeGreaterThanOrEqualTo(0);
            var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, repeated);
            lookup.Should().BeGreaterThan(ready,
                "the first factual search (including program match) runs only after IR ready with hash and slots");
            events[lookup].Analysis.Should().NotBeNull().And.BeSameAs(repeated.Prep!.Analysis);
            events[lookup].Analysis!.Shape.Should().NotBeNull();
            events[lookup].Analysis!.Shape!.Fingerprint.Should().Be(repeated.GetOrCreatePlanKey(null).GetHashCode());
            events[lookup].Analysis!.Captures.Should().NotBeNull();
            events[lookup].Analysis!.Handles.Should().NotBeNull();
            events[lookup].Analysis!.SlotSources.Should().NotBeNull();
            events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                && ReferenceEquals(e.Command, repeated)).Should().Be(1,
                "the warm path performs exactly one factual plan search");
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish
                && ReferenceEquals(e.Command, repeated));
            var execution = IndexOf(events, QueryIrDiagnostics.Stage.ExecutionStarted);
            execution.Should().BeGreaterThan(lookup);
        }
    }

    [Fact]
    public void CacheOff_ShouldPrepareIrAndExecuteWithoutLookupOrPublish()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        ctx.QueryCacheEnabled = false;
        var min = 1;
        var command = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);

        var events = Capture(out var scope);
        using (scope)
        {
            command.ToList().Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, command);
            AssertNoLookupOrPublish(events, command);
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                || e.Stage == QueryIrDiagnostics.Stage.PlanPublish,
                "cache-off skips only lookup and publication");
        }
    }

    [Fact]
    public void NestedQueries_SubqueryCteAndUnion_ShouldPrepareInnerIrBeforeExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var min = 1;

        var existsInner = ctx.From<IrRow>().Where(x => x.Id > min).Select(x => x.Id);
        var existsOuter = ctx.From<IrRow>()
            .Where(x => x.Id == 1 && SqlFunctions.Sql.exists(existsInner))
            .Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            existsOuter.ToList().Should().Equal(1);
            var innerReady = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, existsInner);
            var outerReady = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, existsOuter);
            var outerLookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, existsOuter);
            var execution = IndexOf(events, QueryIrDiagnostics.Stage.ExecutionStarted);
            innerReady.Should().BeGreaterThanOrEqualTo(0);
            outerReady.Should().BeGreaterThan(innerReady, "nested IR is part of the parent's preparation");
            outerLookup.Should().BeGreaterThan(outerReady);
            execution.Should().BeGreaterThan(outerLookup);
            AssertIrReady(existsOuter);
            AssertIrReady(existsInner);
        }

        var innerRows = ctx.From<IrRow>().Where(x => x.Id > min).Select(x => x.Id);
        var fromSubquery = ctx.From(innerRows).Select(x => x);
        events = Capture(out scope);
        using (scope)
        {
            fromSubquery.ToList().Should().BeEquivalentTo(new[] { 2, 3 });
            AssertPreparedBeforeExecution(events, fromSubquery);
            AssertIrReady(innerRows);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, innerRows)
                .Should().BeLessThan(IndexOf(events, QueryIrDiagnostics.Stage.IrReady, fromSubquery));
        }

        var cteInner = ctx.From<IrRow>().Where(x => x.Id > min).Select(x => new { x.Id });
        var cte = cteInner.AsCte("ir533_recent");
        var fromCte = ctx.From(cte).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            fromCte.ToList().Should().BeEquivalentTo(new[] { 2, 3 });
            AssertPreparedBeforeExecution(events, fromCte);
            AssertIrReady(cteInner);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, cteInner)
                .Should().BeLessThan(IndexOf(events, QueryIrDiagnostics.Stage.IrReady, fromCte));
        }

        var left = ctx.From<IrRow>().Where(x => x.Id <= 2).Select(x => x.Id);
        var right = ctx.From<IrRow>().Where(x => x.Id > min).Select(x => x.Id);
        var union = left.Union(right);
        events = Capture(out scope);
        using (scope)
        {
            union.ToList().Should().BeEquivalentTo(new[] { 1, 2, 3 });
            AssertPreparedBeforeExecution(events, union);
            AssertIrReady(union.UnionQuery!);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, union.UnionQuery!)
                .Should().BeLessThan(IndexOf(events, QueryIrDiagnostics.Stage.IrReady, union));
        }
    }

    [Fact]
    public void Dml_UpdateDeleteAndInsertSelect_ShouldPrepareIrBeforeExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        ctx.CreateInsertBuilder<IrRow>().Values(new IrRow { Id = 4, Name = "d" }).Insert().Should().Be(1);

        var events = Capture(out var scope);
        using (scope)
        {
            ctx.CreateUpdateBuilder<IrRow>().Set(x => x.Name, "updated").Where(x => x.Id == 2).Update().Should().Be(1);
            AssertAnyPreparedBeforeExecution(events);
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Name).ToList().Should().Equal("a", "updated", "c", "d");

        events = Capture(out scope);
        using (scope)
        {
            ctx.CreateDeleteBuilder<IrRow>().Where(x => x.Id == 4).Delete().Should().Be(1);
            AssertAnyPreparedBeforeExecution(events);
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2, 3);

        var limit = 2;
        var source = ctx.From<IrRow>().Where(x => x.Id <= limit);
        events = Capture(out scope);
        using (scope)
        {
            ctx.CreateInsertBuilder<IrTarget>()
                .Values(source, s => new IrTarget { Id = s.Id, Name = s.Name })
                .Insert()
                .Should().Be(2);
            AssertAnyPreparedBeforeExecution(events);
        }
        ctx.From<IrTarget>().OrderBy(x => x.Id).Select(x => x.Name).ToList().Should().Equal("a", "updated");
    }

    [Fact]
    public void Dml_DeleteAllAndInsertValues_ShouldPrepareMutationIrBeforeResultAndExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);

        var insertEvents = Capture(out var insertScope);
        using (insertScope)
        {
            ctx.CreateInsertBuilder<IrRow>().Values(new IrRow { Id = 4, Name = "d" }).Insert().Should().Be(1);

            var ready = MutationReadyIndex(insertEvents);
            ready.Should().BeGreaterThanOrEqualTo(0, "the VALUES insert command itself must obtain mutation IR");
            insertEvents[ready].MutationAnalysis.Should().NotBeNull();
            insertEvents[ready].MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Insert);
            insertEvents[ready].MutationAnalysis!.Roots.EntityType.Should().Be(typeof(IrRow));
            insertEvents[ready].MutationAnalysis!.Roots.FilterKind.Should().Be("values");
            insertEvents[ready].MutationAnalysis!.Roots.HasEmbeddedQuery.Should().BeFalse();
            insertEvents.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command != null);
            var execution = IndexOf(insertEvents, QueryIrDiagnostics.Stage.ExecutionStarted);
            execution.Should().BeGreaterThan(ready, "the insert executes only after its mutation IR is ready");
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2, 3, 4);

        var deleteEvents = Capture(out var deleteScope);
        using (deleteScope)
        {
            ctx.CreateDeleteBuilder<IrRow>().All().Delete().Should().Be(4);

            var ready = MutationReadyIndex(deleteEvents);
            ready.Should().BeGreaterThanOrEqualTo(0, "the full-table DELETE command itself must obtain mutation IR");
            deleteEvents[ready].MutationAnalysis.Should().NotBeNull();
            deleteEvents[ready].MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Delete);
            deleteEvents[ready].MutationAnalysis!.Roots.EntityType.Should().Be(typeof(IrRow));
            deleteEvents[ready].MutationAnalysis!.Roots.FilterKind.Should().Be("all");
            deleteEvents[ready].MutationAnalysis!.Roots.HasEmbeddedQuery.Should().BeFalse();
            deleteEvents.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command != null);
            var execution = IndexOf(deleteEvents, QueryIrDiagnostics.Stage.ExecutionStarted);
            execution.Should().BeGreaterThan(ready, "the delete executes only after its mutation IR is ready");
        }
        ctx.From<IrRow>().ToList().Should().BeEmpty();

        var bulkEvents = Capture(out var bulkScope);
        using (bulkScope)
        {
            ctx.CreateBulkInsertBuilder<IrRow>()
                .Values([new IrRow { Id = 1, Name = "x" }, new IrRow { Id = 2, Name = "y" }])
                .BulkInsert()
                .Should().Be(2);

            var ready = bulkEvents.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
                && e.BulkInsert != null);
            ready.Should().BeGreaterThanOrEqualTo(0, "the bulk insert command itself must obtain mutation IR");
            bulkEvents[ready].MutationAnalysis.Should().NotBeNull();
            bulkEvents[ready].MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Insert);
            bulkEvents[ready].MutationAnalysis!.Roots.EntityType.Should().Be(typeof(IrRow));
            bulkEvents[ready].MutationAnalysis!.Roots.FilterKind.Should().Be("bulk");
            bulkEvents[ready].MutationAnalysis!.Roots.HasEmbeddedQuery.Should().BeFalse();
            var execution = IndexOf(bulkEvents, QueryIrDiagnostics.Stage.ExecutionStarted);
            execution.Should().BeGreaterThan(ready, "bulk execution starts only after bulk IR is ready");
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public async Task Dml_DeleteAllAndInsertValues_CanceledPreparation_ShouldEmitNoResultOrExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var canceled = new CancellationToken(true);

        var insertEvents = Capture(out var insertScope);
        using (insertScope)
        {
            Func<Task> act = () => ctx.CreateInsertBuilder<IrRow>()
                .Values(new IrRow { Id = 4, Name = "d" })
                .InsertAsync(canceled);
            await act.Should().ThrowAsync<OperationCanceledException>();
            AssertNoIrOrExecutionBoundaries(insertEvents);
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2, 3);

        var deleteEvents = Capture(out var deleteScope);
        using (deleteScope)
        {
            Func<Task> act = () => ctx.CreateDeleteBuilder<IrRow>().All().DeleteAsync(canceled);
            await act.Should().ThrowAsync<OperationCanceledException>();
            AssertNoIrOrExecutionBoundaries(deleteEvents);
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2, 3);

        var bulkEvents = Capture(out var bulkScope);
        using (bulkScope)
        {
            Func<Task> act = () => ctx.CreateBulkInsertBuilder<IrRow>()
                .Values([new IrRow { Id = 4, Name = "d" }])
                .BulkInsertAsync(canceled);
            await act.Should().ThrowAsync<OperationCanceledException>();
            AssertNoIrOrExecutionBoundaries(bulkEvents);
        }
        ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Batch_ExecuteAndPrepare_ShouldPrepareStepIrBeforeExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var min = 1;

        var first = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        var second = ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Name);
        var events = Capture(out var scope);
        using (scope)
        {
            var result = ctx.CreateBatchBuilder().AddQuery(first).AddQuery(second).Execute();
            result.ResultSetCount.Should().Be(2);
            result.Read<int>().Should().Equal(2, 3);
            result.Read<string>().Should().Equal("a", "b", "c");
            AssertIrReady(first);
            AssertIrReady(second);
            var firstReady = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, first);
            var secondReady = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, second);
            var execution = IndexOf(events, QueryIrDiagnostics.Stage.ExecutionStarted);
            firstReady.Should().BeGreaterThanOrEqualTo(0);
            secondReady.Should().BeGreaterThanOrEqualTo(0);
            execution.Should().BeGreaterThan(firstReady).And.BeGreaterThan(secondReady);
        }

        var preparedQuery = ctx.From<IrRow>().Where(x => x.Id == 2).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var prepared = ctx.CreateBatchBuilder().Query(preparedQuery).Prepare();
            prepared.ToList().Should().Equal(2);
            AssertPreparedBeforeExecution(events, preparedQuery);
        }

        var preparedMany = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var prepared = ctx.CreateBatchBuilder().AddQuery(preparedMany).Prepare();
            prepared.Execute().Read<int>().Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, preparedMany);
        }
    }

    [Fact]
    public async Task Streaming_AsyncEnumerableCsvAndReader_ShouldPrepareIrBeforeExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var token = TestContext.Current.CancellationToken;
        var min = 1;

        var asyncQuery = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var rows = new List<int>();
            await foreach (var row in asyncQuery.ToAsyncEnumerable(token))
                rows.Add(row);
            rows.Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, asyncQuery);
        }

        var enumerableQuery = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            enumerableQuery.ToEnumerable().Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, enumerableQuery);
        }

        var csvQuery = ctx.From<IrRow>().OrderBy(x => x.Id).ToCommand();
        events = Capture(out scope);
        using (scope)
        {
            using var destination = new MemoryStream();
            csvQuery.WriteCsv(destination, new CsvStreamOptions(), token);
            var csv = Encoding.UTF8.GetString(destination.ToArray());
            csv.Should().Be("Id,Name\r\n1,a\r\n2,b\r\n3,c\r\n");
            AssertPreparedBeforeExecution(events, csvQuery);
        }

        var readerQuery = ctx.From<IrRow>().OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            using DbDataReader reader = readerQuery.ToDataReader();
            var readerRows = new List<int>();
            while (reader.Read())
                readerRows.Add(reader.GetInt32(0));
            readerRows.Should().Equal(1, 2, 3);
            AssertPreparedBeforeExecution(events, readerQuery);
        }
    }

    [Fact]
    public async Task ExplicitPrepare_BufferedStreamingAndRaw_ShouldPrepareIrBeforeExecution()
    {
        using var connection = OpenSeededConnection();
        using var ctx = CreateContext(connection);
        var token = TestContext.Current.CancellationToken;
        var min = 1;

        var bufferedQuery = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var buffered = bufferedQuery.PrepareBuffered(cancellationToken: token);
            buffered.ToList(ctx).Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, bufferedQuery);
            AssertNoLookupOrPublish(events, bufferedQuery);
        }

        var streamingQuery = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var streaming = streamingQuery.PrepareStreaming(cancellationToken: token);
            var rows = new List<int>();
            await foreach (var row in streaming.ToAsyncEnumerable(ctx, token))
                rows.Add(row);
            rows.Should().Equal(2, 3);
            AssertPreparedBeforeExecution(events, streamingQuery);
            AssertNoLookupOrPublish(events, streamingQuery);
        }

        var rawQuery = ctx.From<IrRow>().Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var preparedRaw = rawQuery.PrepareFromSql(
                "select id from ir533_rows where id > @min order by id", new { min }, PrepareFromSqlMode.StoreInCache, token);
            preparedRaw.ToList(ctx).Should().Equal(2, 3);
            AssertPreparedBeforeLookup(events, rawQuery);
            AssertPreparedBeforeExecution(events, rawQuery);
        }

        var directQuery = ctx.From<IrRow>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            directQuery.PrepareCommand(false, token);
            AssertIrReady(directQuery);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, directQuery).Should().BeGreaterThanOrEqualTo(0);
            AssertNoLookupOrPublish(events, directQuery);
        }
        directQuery.ToList().Should().Equal(2, 3);
    }

    private static void AssertAnyPreparedBeforeLookupAndExecution(List<QueryIrDiagnostics.Observation> events)
    {
        var ready = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null);
        ready.Should().BeGreaterThanOrEqualTo(0, "the command must record its IR before lookup");
        AssertIrReady(events[ready].Command!);
        var lookup = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup);
        lookup.Should().BeGreaterThan(ready, "the plan lookup must happen after IR readiness");
        var execution = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);
        execution.Should().BeGreaterThan(lookup, "execution starts only after plan lookup and IR readiness");
    }

    [SqlTable(RowsTable)]
    public sealed class IrRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;
    }

    [SqlTable(TargetTable)]
    public sealed class IrTarget
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;
    }
}
