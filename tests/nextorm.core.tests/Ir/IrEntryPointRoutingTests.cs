using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;

namespace NextORM.Core.Tests;

/// <summary>
/// Issue #533 (IR/A): every entry point obtains the prepared IR before a plan can be looked up, published
/// or executed — including nested commands, cache-disabled preparation and the in-memory provider.
/// The tests observe the preparation boundary trace and the command's own <c>Prep.Analysis</c>.
/// </summary>
[Collection("Query cache controls")]
public sealed class IrEntryPointRoutingTests
{
    private static SqliteDataContext CreateSqlContext()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static PostgresDataContext CreatePostgresContext()
        => new("Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());

    private static InMemoryDataContext CreateMemoryContext()
    {
        var context = new InMemoryDataContext();
        context.Data[typeof(SimpleEntity)] = new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        };
        return context;
    }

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
        QueryIrDiagnostics.Stage stage, QueryCommand command)
        => events.FindIndex(e => e.Stage == stage && ReferenceEquals(e.Command, command));

    private static void AssertIrReadyBeforeLookup(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command);
        ready.Should().BeGreaterThanOrEqualTo(0, "the command's IR must be recorded as ready");
        events[ready].Analysis.Should().NotBeNull().And.BeSameAs(command.Prep!.Analysis);
        events[ready].Analysis!.Shape.Should().NotBeNull();

        var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command);
        lookup.Should().BeGreaterThanOrEqualTo(0, "a cacheable command looks up its prepared plan");
        lookup.Should().BeGreaterThan(ready, "the first factual plan search must happen after IR readiness");
        events[lookup].Analysis.Should().NotBeNull().And.BeSameAs(command.Prep!.Analysis);
        events[lookup].Analysis!.Shape.Should().NotBeNull("the search boundary carries the completed IR shape and hash");
        events[lookup].Analysis!.Captures.Should().NotBeNull();
        events[lookup].Analysis!.Handles.Should().NotBeNull();
        events[lookup].Analysis!.SlotSources.Should().NotBeNull();

        var publish = IndexOf(events, QueryIrDiagnostics.Stage.PlanPublish, command);
        if (publish >= 0)
            publish.Should().BeGreaterThan(ready, "publication must happen after IR readiness");
    }

    private static void AssertNoLookupOrPublish(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
    {
        events.Should().NotContain(e => ReferenceEquals(e.Command, command)
            && (e.Stage == QueryIrDiagnostics.Stage.PlanLookup || e.Stage == QueryIrDiagnostics.Stage.PlanPublish),
            "cache-off preparation must skip only lookup and publication");
    }

    [Fact]
    public void Select_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var threshold = 5;
        var command = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

            AssertIrReady(command);
            command.Prep!.Analysis!.Captures.Should().HaveCount(1, "the captured threshold is one slot");
            command.Prep.Analysis.Handles.Should().HaveCount(1);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
            AssertIrReadyBeforeLookup(events, command);
        }
    }

    [Fact]
    public void NativePlainProjection_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From<SimpleEntity>().OrderBy(x => x.Id).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

            AssertIrReady(command);
            AssertIrReadyBeforeLookup(events, command);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void WarmPlanReuse_ShouldStillPrepareIrBeforeExecution()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;
        var first = ctx.From<SimpleEntity>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        var firstPrepared = ctx.GetPreparedQueryCommand(first, false, true, token);
        var firstPlan = BoundQueryInvocation<int>.GetPlan(firstPrepared);

        var second = ctx.From<SimpleEntity>().Where(x => x.Id > min).OrderBy(x => x.Id).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var secondPrepared = ctx.GetPreparedQueryCommand(second, false, true, token);

            AssertIrReady(second);
            var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, second);
            ready.Should().BeGreaterThanOrEqualTo(0);
            var lookup = IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, second);
            lookup.Should().BeGreaterThan(ready,
                "the first factual search (including program match) runs only after IR ready with hash and slots");
            events[lookup].Analysis.Should().NotBeNull().And.BeSameAs(second.Prep!.Analysis);
            events[lookup].Analysis!.Shape.Should().NotBeNull();
            events[lookup].Analysis!.Shape!.Fingerprint.Should().Be(second.GetOrCreatePlanKey(null).GetHashCode());
            events[lookup].Analysis!.Captures.Should().NotBeNull();
            events[lookup].Analysis!.Handles.Should().NotBeNull();
            events[lookup].Analysis!.SlotSources.Should().NotBeNull();
            events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, second))
                .Should().Be(1, "the warm path performs exactly one factual plan search");
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish
                && ReferenceEquals(e.Command, second));
            BoundQueryInvocation<int>.GetPlan(secondPrepared).Should().BeSameAs(firstPlan);
        }
    }

    [Fact]
    public void Select_CacheOff_ShouldPrepareIrAndSkipLookupAndPublish()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var threshold = 5;
        var command = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, false, token);

            AssertIrReady(command);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command).Should().BeGreaterThanOrEqualTo(0);
            AssertNoLookupOrPublish(events, command);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
            IndexOf(events, QueryIrDiagnostics.Stage.PlanLookup, command).Should().Be(-1);
        }

        // The sticky Cache flag variant must not take the old path either.
        var sticky = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        sticky.Cache = false;
        events = Capture(out scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(sticky, false, true, token);
            AssertIrReady(sticky);
            AssertNoLookupOrPublish(events, sticky);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void EnsureAnalysis_OnUnpreparedCommand_ShouldPrepareIrInsteadOfEmptyRebuild()
    {
        using var ctx = CreateSqlContext();
        var threshold = 5;
        var command = ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            command.IsPrepared.Should().BeFalse();
            var analysis = command.EnsureAnalysis();

            command.IsPrepared.Should().BeTrue("the IR analysis path must route unprepared commands through preparation");
            AssertIrReady(command);
            analysis.Shape.Should().NotBeNull();
            analysis.Captures.Should().HaveCount(1);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command).Should().BeGreaterThanOrEqualTo(0);
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                || e.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        }
    }

    [Fact]
    public void Any_ShouldPrepareWrapperAndSourceIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;
        var builder = ctx.From<SimpleEntity>().Where(x => x.Id > min);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = EntityBuilderExtensions.PrepareAnyInvocation(builder, token);

            ctx.AnyCommand.Should().NotBeNull();
            var any = ctx.AnyCommand!.Value;
            AssertIrReady(any);
            any.ReferencedQueries.Should().ContainSingle();
            var source = any.ReferencedQueries[0];
            AssertIrReady(source);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, source).Should()
                .BeLessThan(IndexOf(events, QueryIrDiagnostics.Stage.IrReady, any),
                    "the nested source must obtain its IR before the EXISTS wrapper finishes");
            AssertIrReadyBeforeLookup(events, any);
            BoundQueryInvocation<bool>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void Count_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var min = 1;
        var command = ctx.From<SimpleEntity>().Where(x => x.Id > min).SelectParent(e => SqlFunctions.Sql.count());
        command.SingleRow = true;
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);

            AssertIrReady(command);
            AssertIrReadyBeforeLookup(events, command);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void LongCount_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var min = 1;
        var command = ctx.From<SimpleEntity>().Where(x => x.Id > min).SelectParent(e => SqlFunctions.Sql.count_big());
        command.SingleRow = true;
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, TestContext.Current.CancellationToken);

            AssertIrReady(command);
            AssertIrReadyBeforeLookup(events, command);
            BoundQueryInvocation<long>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void RawSqlOverride_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;
        var command = ctx.From<SimpleEntity>().Select(x => x.Id);
        command.WithSql("select id from simple_entity where id > @min", new { min });
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

            AssertIrReady(command);
            command.Prep!.Analysis!.Shape.Should().NotBeNull();
            AssertIrReadyBeforeLookup(events, command);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void RawSqlOverride_CacheOffAndPrepareFromSqlNone_ShouldStillPrepareIr()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;
        var command = ctx.From<SimpleEntity>().Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = command.PrepareFromSql(
                "select id from simple_entity where id > @min", new { min }, PrepareFromSqlMode.None, token);
            AssertIrReady(command);
            AssertNoLookupOrPublish(events, command);
            var plan = BoundQueryInvocation<int>.GetPlan((IPreparedQueryCommand<int>)prepared);
            plan.Should().NotBeNull();
            plan!.CommandText.Should().Contain("select id from simple_entity");
        }
    }

    [Fact]
    public void FromSqlSource_ShouldPrepareIrBeforePlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var command = ctx.From("simple_entity").Where(t => t["id"].AsInt > 1).Select(t => t["id"].AsInt);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

            AssertIrReady(command);
            AssertIrReadyBeforeLookup(events, command);
            BoundQueryInvocation<int>.GetPlan(prepared).Should().NotBeNull();
        }
    }

    [Fact]
    public void Dml_UpdateDeleteAndInsertSelect_ShouldPrepareEmbeddedIrBeforeSqlRender()
    {
        using var ctx = CreateSqlContext();
        var min = 1;

        // UPDATE predicate: the source command carries the embedded WHERE and must have IR ready.
        List<QueryIrDiagnostics.Observation> events;
        IDisposable scope;
        events = Capture(out scope);
        using (scope)
        {
            ctx.CreateUpdateBuilder<SimpleEntity>().Set(x => x.Id, 7).Where(x => x.Id > min).ToSql()
                .Should().ContainEquivalentOf("update SimpleEntity");
            var ready = events.Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null)
                .Select(e => e.Command!)
                .ToArray();
            ready.Should().NotBeEmpty("the UPDATE predicate query must prepare its IR");
            foreach (var command in ready)
                AssertIrReady(command);
        }

        // DELETE predicate.
        events = Capture(out scope);
        using (scope)
        {
            ctx.CreateDeleteBuilder<SimpleEntity>().Where(x => x.Id > min).ToSql()
                .Should().ContainEquivalentOf("delete from SimpleEntity");
            var ready = events.Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null)
                .Select(e => e.Command!)
                .ToArray();
            ready.Should().NotBeEmpty("the DELETE predicate query must prepare its IR");
            foreach (var command in ready)
                AssertIrReady(command);
        }

        // INSERT ... SELECT source.
        events = Capture(out scope);
        using (scope)
        {
            var source = ctx.From<SimpleEntity>().Where(x => x.Id > min);
            ctx.CreateInsertBuilder<SimpleEntity>().Values(source, s => new { s.Id }).ToSql()
                .Should().ContainEquivalentOf("insert into SimpleEntity");
            // The builder Source command is the command handed to Values; it must prepare its IR.
            var ready = events.Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null)
                .Select(e => e.Command!)
                .ToArray();
            ready.Should().NotBeEmpty("the INSERT source query must prepare its IR");
            foreach (var command in ready)
                AssertIrReady(command);
        }
    }

    [Fact]
    public void Dml_DeleteAllAndInsertValues_ShouldPrepareMutationIrBeforeSqlRender()
    {
        using var ctx = CreateSqlContext();

        var deleteEvents = Capture(out var deleteScope);
        using (deleteScope)
        {
            ctx.CreateDeleteBuilder<SimpleEntity>().All().ToSql()
                .Should().ContainEquivalentOf("delete from SimpleEntity");
        }
        var deleteReady = deleteEvents.Should().ContainSingle(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
            && e.Mutation != null).Subject;
        deleteReady.MutationAnalysis.Should().NotBeNull();
        deleteReady.MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Delete);
        deleteReady.MutationAnalysis.Roots.EntityType.Should().Be(typeof(SimpleEntity));
        deleteReady.MutationAnalysis.Roots.FilterKind.Should().Be("all");
        deleteReady.MutationAnalysis.Roots.HasEmbeddedQuery.Should().BeFalse();
        deleteEvents.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);

        var insertEvents = Capture(out var insertScope);
        using (insertScope)
        {
            ctx.CreateInsertBuilder<SimpleEntity>().Values(new SimpleEntity { Id = 7 }).ToSql()
                .Should().ContainEquivalentOf("insert into SimpleEntity");
        }
        var insertReady = insertEvents.Should().ContainSingle(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
            && e.Mutation != null).Subject;
        insertReady.MutationAnalysis.Should().NotBeNull();
        insertReady.MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Insert);
        insertReady.MutationAnalysis.Roots.EntityType.Should().Be(typeof(SimpleEntity));
        insertReady.MutationAnalysis.Roots.FilterKind.Should().Be("values");
        insertReady.MutationAnalysis.Roots.HasEmbeddedQuery.Should().BeFalse();
        insertEvents.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);

        var bulkEvents = Capture(out var bulkScope);
        using (bulkScope)
        {
            ctx.CreateBulkInsertBuilder<SimpleEntity>()
                .Values([new SimpleEntity { Id = 8 }])
                .ToSql()
                .Should().ContainEquivalentOf("insert into SimpleEntity");
        }
        var bulkReady = bulkEvents.Should().ContainSingle(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
            && e.BulkInsert != null).Subject;
        bulkReady.MutationAnalysis.Should().NotBeNull();
        bulkReady.MutationAnalysis!.Roots.StatementType.Should().Be(SqlStatementType.Insert);
        bulkReady.MutationAnalysis.Roots.EntityType.Should().Be(typeof(SimpleEntity));
        bulkReady.MutationAnalysis.Roots.FilterKind.Should().Be("bulk");
        bulkReady.MutationAnalysis.Roots.HasEmbeddedQuery.Should().BeFalse();
        bulkEvents.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);
    }

    [Fact]
    public async Task Dml_DeleteAllAndInsertValues_CanceledPreparation_ShouldEmitNoIrReadyOrExecution()
    {
        using var ctx = CreateSqlContext();
        var canceled = new CancellationToken(true);

        var deleteEvents = Capture(out var deleteScope);
        using (deleteScope)
        {
            Func<Task> act = () => ctx.CreateDeleteBuilder<SimpleEntity>().All().DeleteAsync(canceled);
            await act.Should().ThrowAsync<OperationCanceledException>();
            AssertNoBoundaries(deleteEvents);
        }

        var insertEvents = Capture(out var insertScope);
        using (insertScope)
        {
            Func<Task> act = () => ctx.CreateInsertBuilder<SimpleEntity>()
                .Values(new SimpleEntity { Id = 7 })
                .InsertAsync(canceled);
            await act.Should().ThrowAsync<OperationCanceledException>();
            AssertNoBoundaries(insertEvents);
        }

        static void AssertNoBoundaries(List<QueryIrDiagnostics.Observation> events)
            => events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
                || e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                || e.Stage == QueryIrDiagnostics.Stage.PlanPublish
                || e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted,
                "stopped preparation must not issue IR, plan or execution boundaries");
    }

    [Fact]
    public void Dml_JoinedUpdateAndDelete_ShouldPrepareSourceIrBeforeSqlRender()
    {
        using var ctx = CreateSqlContext();
        var min = 1;
        var events = Capture(out var scope);
        using (scope)
        {
            var sql = ctx.From<SimpleEntity>()
                .Join(ctx.From<SimpleEntity>(), (a, b) => a.Id == b.Id)
                .CreateUpdateJoinBuilder()
                .Set(p => p.Item1.Id, 7)
                .Where(p => p.Item1.Id > min)
                .ToSql();
            sql.Should().NotBeNullOrWhiteSpace();
            // The rendered builder's source command must have prepared its IR.
            var readySources = events
                .Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null)
                .Select(e => e.Command!)
                .ToArray();
            readySources.Should().NotBeEmpty();
            foreach (var command in readySources)
                AssertIrReady(command);
        }

        using var postgres = CreatePostgresContext();
        events = Capture(out scope);
        using (scope)
        {
            var deleteSql = postgres.From<SimpleEntity>()
                .Join(postgres.From<SimpleEntity>(), (a, b) => a.Id == b.Id && b.Id > min)
                .CreateDeleteJoinBuilder()
                .Returning(p => new { p.Item1.Id })
                .ToSql();
            deleteSql.Should().NotBeNullOrWhiteSpace();
            var readySources = events
                .Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null)
                .Select(e => e.Command!)
                .ToArray();
            readySources.Should().NotBeEmpty();
            foreach (var command in readySources)
                AssertIrReady(command);
        }
    }

    [Fact]
    public void NestedQueryInJoinCondition_ShouldPrepareItsIrWithTheParent()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var command = ctx.From<SimpleEntity>()
            .Join(ctx.From<SimpleEntity>(), (a, b) => a.Id == b.Id && SqlFunctions.Sql.exists(inner))
            .Select(p => p.Item1.Id);

        var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

        AssertIrReady(command);
        AssertIrReady(inner);
        BoundQueryInvocation<int>.GetPlan(prepared)!.CommandText.Should().ContainEquivalentOf("exists");
    }

    [Fact]
    public void NestedQueryInGrouping_ShouldPrepareItsIrWithTheParent()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var command = ctx.From<SimpleEntity>()
            .GroupBy(x => new { x.Id, Present = SqlFunctions.Sql.exists(inner) })
            .Select(x => new { x.Id, Count = SqlFunctions.Sql.count() });

        var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

        AssertIrReady(command);
        AssertIrReady(inner);
        prepared.Should().NotBeNull();
    }

    [Fact]
    public void NestedSqlAll_ShouldPrepareInnerIrBeforeParentPlanLookup()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var command = ctx.From<SimpleEntity>()
            .Where(x => x.Id == SqlFunctions.Sql.all(inner))
            .Select(x => x.Id);

        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = ctx.GetPreparedQueryCommand(command, false, true, token);

            AssertIrReady(command);
            AssertIrReady(inner);
            AssertIrReadyBeforeLookup(events, command);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, inner)
                .Should().BeLessThan(IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command),
                    "the nested ALL subquery must obtain its IR before the parent finishes preparation");
            BoundQueryInvocation<int>.GetPlan(prepared)!.CommandText.Should().ContainEquivalentOf("all");
        }
    }

    [Fact]
    public void NestedQueryInWhere_ShouldPrepareItsIrWithTheParent()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var command = ctx.From<SimpleEntity>()
            .Where(x => x.Id > 0 && SqlFunctions.Sql.exists(inner))
            .Select(x => x.Id);

        command.PrepareCommand(false, token);

        AssertIrReady(command);
        AssertIrReady(inner);
    }

    [Fact]
    public void NestedQueryInSubquerySourceCteAndSetOperation_ShouldPrepareInnerIr()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var innerRows = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => new { x.Id });
        var fromSubquery = ctx.From(innerRows).Select(x => x.Id);
        var cte = innerRows.AsCte("recent");
        var fromCte = ctx.From(cte).Select(x => x.Id);
        var unionInner = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        var union = ctx.From<SimpleEntity>().Select(x => x.Id).Union(unionInner);

        fromSubquery.PrepareCommand(false, token);
        fromCte.PrepareCommand(false, token);
        union.PrepareCommand(false, token);

        AssertIrReady(fromSubquery);
        AssertIrReady(fromCte);
        AssertIrReady(union);
        AssertIrReady(innerRows);
        AssertIrReady(unionInner);
        AssertIrReady(union.UnionQuery!);
    }

    [Fact]
    public void Batch_ToSqlAndPrepare_ShouldPrepareStepIr()
    {
        using var ctx = CreateSqlContext();
        var min = 1;
        var first = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var second = ctx.From<SimpleEntity>().Select(x => x.Id);

        var events = Capture(out var scope);
        using (scope)
        {
            var sql = ctx.CreateBatchBuilder().AddQuery(first).AddQuery(second).ToSql();
            sql.Should().ContainEquivalentOf("select Id");
            AssertIrReady(first);
            AssertIrReady(second);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, first).Should().BeGreaterThanOrEqualTo(0);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, second).Should().BeGreaterThanOrEqualTo(0);
        }

        var q1 = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var preparedBatch = ctx.CreateBatchBuilder().AddQuery(q1).Prepare();
        preparedBatch.ToSql().Should().ContainEquivalentOf("select Id");
        AssertIrReady(q1);

        var q2 = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var preparedQuery = ctx.CreateBatchBuilder().Query(q2).Prepare();
        preparedQuery.ToSql().Should().ContainEquivalentOf("select Id");
        AssertIrReady(q2);

        var mutationEvents = Capture(out var mutationScope);
        using (mutationScope)
        {
            var batchWithMutation = ctx.CreateBatchBuilder()
                .Insert(ctx.CreateInsertBuilder<SimpleEntity>().Values(new SimpleEntity { Id = 9 }))
                .AddQuery(ctx.From<SimpleEntity>().Select(x => x.Id))
                .ToSql();
            batchWithMutation.Should().ContainEquivalentOf("insert into SimpleEntity");
        }
        mutationEvents.Should().Contain(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
            && e.Mutation != null && e.MutationAnalysis != null);
    }

    [Fact]
    public void ExplicitPrepare_BufferedStreamingAndRaw_ShouldPrepareIr()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;

        var buffered = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var events = Capture(out var scope);
        using (scope)
        {
            var prepared = buffered.PrepareBuffered(cancellationToken: token);
            prepared.Should().NotBeNull();
            AssertIrReady(buffered);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, buffered).Should().BeGreaterThanOrEqualTo(0);
            AssertNoLookupOrPublish(events, buffered);
        }

        var streaming = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var prepared = streaming.PrepareStreaming(cancellationToken: token);
            prepared.Should().NotBeNull();
            AssertIrReady(streaming);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, streaming).Should().BeGreaterThanOrEqualTo(0);
            AssertNoLookupOrPublish(events, streaming);
        }

        var raw = ctx.From<SimpleEntity>().Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            var prepared = raw.PrepareFromSql(
                "select id from simple_entity where id > @min", new { min }, PrepareFromSqlMode.StoreInCache, token);
            prepared.Should().NotBeNull();
            AssertIrReady(raw);
            AssertIrReadyBeforeLookup(events, raw);
        }

        var direct = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        events = Capture(out scope);
        using (scope)
        {
            direct.PrepareCommand(false, token);
            AssertIrReady(direct);
            IndexOf(events, QueryIrDiagnostics.Stage.IrReady, direct).Should().BeGreaterThanOrEqualTo(0);
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                || e.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        }
    }

    [Fact]
    public void InMemory_SelectAnyCountLongCount_ShouldPrepareIrBeforeLookupAndExecution()
    {
        using var ctx = CreateMemoryContext();

        foreach (var cacheEnabled in new[] { true, false })
        {
            ctx.QueryCacheEnabled = cacheEnabled;
            var min = 1;
            var command = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
            var events = Capture(out var scope);
            using (scope)
            {
                var rows = command.ToList();
                rows.Should().Equal(2, 3);
                AssertIrReady(command);
                var ready = IndexOf(events, QueryIrDiagnostics.Stage.IrReady, command);
                ready.Should().BeGreaterThanOrEqualTo(0);
                var execution = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);
                execution.Should().BeGreaterThan(ready, "execution starts only after the command's IR is ready");
                if (cacheEnabled)
                {
                    AssertIrReadyBeforeLookup(events, command);
                }
                else
                {
                    AssertNoLookupOrPublish(events, command);
                }
            }
        }

        ctx.QueryCacheEnabled = true;
        ctx.From<SimpleEntity>().Where(x => x.Id > 1).Any().Should().BeTrue();
        ctx.From<SimpleEntity>().Where(x => x.Id > 1).Count().Should().Be(2);
        ctx.From<SimpleEntity>().Where(x => x.Id > 1).LongCount().Should().Be(2);
    }

    [Fact]
    public void InMemory_CacheOffTerminal_ShouldStillNotifyIrReadyBeforeExecution()
    {
        using var ctx = CreateMemoryContext();
        ctx.QueryCacheEnabled = false;
        var events = Capture(out var scope);
        using (scope)
        {
            var any = ctx.From<SimpleEntity>().Where(x => x.Id > 1).Any();

            any.Should().BeTrue();
            var ready = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.IrReady && e.Command is not null);
            ready.Should().BeGreaterThanOrEqualTo(0);
            var execution = events.FindIndex(e => e.Stage == QueryIrDiagnostics.Stage.ExecutionStarted);
            execution.Should().BeGreaterThan(ready);
            events.Should().NotContain(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup
                || e.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        }
    }

    [Fact]
    public void InMemory_NestedCommands_ShouldPrepareTheirIr()
    {
        using var ctx = CreateMemoryContext();
        var min = 1;

        var inner = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var fromSubquery = ctx.From(inner).Select(x => x);
        fromSubquery.ToList().Should().Equal(2, 3);
        AssertIrReady(fromSubquery);
        AssertIrReady(inner);

        var inner2 = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var outer = ctx.From<SimpleEntity>().Where(x => x.Id <= 2).Select(x => x.Id);
        var except = outer.Except(inner2);
        except.ToList().Should().Equal(1);
        AssertIrReady(except);
        AssertIrReady(inner2);
        AssertIrReady(except.UnionQuery!);

        var existsInner = ctx.From<SimpleEntity>().Where(x => x.Id > min).ToCommand();
        var correlated = ctx.From<SimpleEntity>()
            .Where(x => x.Id == 2 && SqlFunctions.Sql.exists(existsInner))
            .Select(x => x.Id);
        correlated.ToList().Should().Equal(2);
        AssertIrReady(correlated);
        AssertIrReady(existsInner);
    }

    [Fact]
    public void InMemory_LinqSourceNestedCommands_ShouldPrepareIrWithTheOuterCommand()
    {
        using var ctx = CreateMemoryContext();
        var outerQuery = ctx.From<SimpleEntity>().SelectMany(x => Enumerable.Range(0, x.Id)).Select(x => x);
        var result = outerQuery.ToList();
        result.Should().Equal(0, 0, 1, 0, 1, 2);
        AssertIrReady(outerQuery);
        var linqSource = outerQuery.From?.LinqSource;
        linqSource.Should().NotBeNull();
        AssertIrReady(linqSource!.OuterCommand);
    }

    [Fact]
    public async Task InMemory_ExplicitPrepareAndStreaming_ShouldPrepareIr()
    {
        using var ctx = CreateMemoryContext();
        var token = TestContext.Current.CancellationToken;
        var min = 1;

        var buffered = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        buffered.PrepareBuffered(cancellationToken: token).Should().NotBeNull();
        AssertIrReady(buffered);

        var streaming = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        streaming.PrepareStreaming(cancellationToken: token).Should().NotBeNull();
        AssertIrReady(streaming);

        var enumerable = ctx.From<SimpleEntity>().Where(x => x.Id > min).Select(x => x.Id);
        var rows = new List<int>();
        await foreach (var row in enumerable.ToAsyncEnumerable(token))
            rows.Add(row);
        rows.Should().Equal(2, 3);
        AssertIrReady(enumerable);
    }

    [Fact]
    public void PrepareCommand_ShouldProduceHashAndSlotsInOneAnalysisPass()
    {
        using var ctx = CreateSqlContext();
        var token = TestContext.Current.CancellationToken;
        var threshold = 5;
        var command = ctx.From<SimpleEntity>()
            .Where(x => x.Id > threshold)
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, Threshold = threshold });
        var events = Capture(out var scope);
        using (scope)
        {
            command.PrepareCommand(false, token);

            AssertIrReady(command);
            var analysis = command.Prep!.Analysis!;
            var readyEvents = events.Where(e => e.Stage == QueryIrDiagnostics.Stage.IrReady
                && ReferenceEquals(e.Command, command)).ToArray();
            readyEvents.Should().ContainSingle("one preparation pass emits the IR, its hash and its slots together");
            readyEvents[0].Analysis.Should().BeSameAs(analysis);
            analysis.Shape!.Fingerprint.Should().Be(
                command.GetOrCreatePlanKey(null).GetHashCode(),
                "the plan hash comes from the fingerprint computed while emitting the IR");
            analysis.Captures.Should().NotBeEmpty();
            analysis.Handles.Should().HaveCount(analysis.Captures.Length);
            command.EnsureAnalysis().Should().BeSameAs(analysis, "no second analysis pass is triggered after preparation");
        }
    }
}
