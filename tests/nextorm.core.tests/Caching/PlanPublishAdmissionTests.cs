using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Postgres;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Core.Tests;

/// <summary>
/// #554 (IR/J): publication admission forced cells — exceptions before/after the plan lookup and
/// cancellation before/in the lookup-to-Set window, each with a positive control in the same batch.
/// OBSERVED lines put lookup/publish counts into the log tail.
/// </summary>
[Collection("Query cache controls")]
public sealed class PlanPublishAdmissionTests
{
    private sealed class ProbeEntity
    {
        public int Id { get; set; }
        public int? Age { get; set; }
    }

    private sealed class AgeHolder
    {
        public int Age;
    }

    private sealed class ThrowingBox
    {
        public bool Throw;
        public int Value => Throw ? throw new InvalidOperationException("probe-boom") : 3;
    }

    private sealed class StreamEntity
    {
        public int Id { get; set; }
        public Stream? Data { get; set; }
        public string? Name { get; set; }
    }

    private sealed class StreamPairDto
    {
        public Stream? Data { get; set; }
        public string? Name { get; set; }
    }

    private sealed class ProbeDto
    {
        public int Id { get; set; }
        public int? Age { get; set; }
    }

    private sealed class PartDto
    {
        public int? Value { get; set; }
    }

    private sealed class OuterDto
    {
        public int Id { get; set; }
        public PartDto Part { get; set; } = new();
    }

    private static class ProbeMethods
    {
        public static bool Unknown(int id) => id > 0;
    }

    private static SqliteDataContext CreateSqlite()
        => new("Data Source=:memory:", new DataContextBuilder());

    private static List<QueryIrDiagnostics.Observation> Capture(out IDisposable scope)
    {
        var events = new List<QueryIrDiagnostics.Observation>();
        scope = QueryIrDiagnostics.Observe(events.Add);
        return events;
    }

    private static int LookupCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, command));

    private static int PublishCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish && ReferenceEquals(e.Command, command));

    private void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    private static QueryCommand<int> NormalCommand(SqliteDataContext ctx, int threshold)
        => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

    [Fact]
    public void ExcPost_RenderThrow_Lookup1Publish0_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        // The captured getter is first read while rendering values after the miss lookup:
        // the exception lands in the post-lookup window, before any Set.
        var box = new ThrowingBox { Throw = true };
        var failed = (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > box.Value).Select(x => x.Id);
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(failed, false, true, token))
                .Should().Throw<InvalidOperationException>().WithMessage("probe-boom");
            box.Throw = false;
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, failed).Should().Be(1, "the miss lookup already happened when the render throw lands");
        PublishCount(events, failed).Should().Be(0, "an exception before Set publishes nothing");
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live in the same batch");
        Observed($"excpost-render lookup={LookupCount(events, failed)} publish={PublishCount(events, failed)} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void ExcPost_ProjectorThrow_Lookup1Publish0_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        // Streaming member in a multi-column projection: the projector rejects the Stream
        // member while rendering values, after the miss lookup (post-lookup site).
        var failed = ctx.From<StreamEntity>().Select(x => new { x.Data, x.Name });
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            FluentActions.Invoking(() => ctx.GetStreamingRowsQueryCommand(failed, token))
                .Should().Throw<NotSupportedException>().WithMessage("*not supported*");
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, failed).Should().Be(1, "the miss lookup already happened when the projector throw lands");
        PublishCount(events, failed).Should().Be(0, "an exception before Set publishes nothing");
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live in the same batch");
        Observed($"excpost-projector lookup={LookupCount(events, failed)} publish={PublishCount(events, failed)} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void ExcPost_OriginResolvedBinder_Lookup1Publish1_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        // Two distinct captures with the same leaf name "Age". #559 B-02 corrective: slots
        // resolve by origin occurrence (canonical capture order against canonical
        // parameter order) when both descriptors carry slot identity, so the plan is
        // provable, publishes once, and the hit binds each occurrence's current value.
        var a = new AgeHolder { Age = 20 };
        var b = new AgeHolder { Age = 40 };
        QueryCommand<int> Build(AgeHolder lo, AgeHolder hi) => (QueryCommand<int>)ctx.From<ProbeEntity>()
            .Where(x => x.Age > lo.Age && x.Age < hi.Age).Select(x => x.Id);
        var command = Build(a, b);
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        BoundQueryInvocation<int> second;
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
            second = (BoundQueryInvocation<int>)ctx.GetPreparedQueryCommand(
                Build(new AgeHolder { Age = 25 }, new AgeHolder { Age = 45 }), false, true, token);
        }

        LookupCount(events, command).Should().Be(1, "the miss lookup happened before the provability gate");
        PublishCount(events, command).Should().Be(1,
            "origin-resolved same-name slots publish exactly once (#559 B-02)");
        PublishCount(events, control).Should().Be(1, "positive control: an ordinary miss publishes in the same batch");
        second.Values.Should().Equal([25, 45],
            "the hit binds each occurrence's current value into its own slot");
        Observed($"excpost-unprovable lookup={LookupCount(events, command)} publish={PublishCount(events, command)} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void CancelPre_PreCancelled_ZeroLookupPublish_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        ctx.PurgeQueryCache();

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        // Member-init projection: the preparer's bindings loop checks the token during
        // preparation, before any plan search.
        var command = (QueryCommand<ProbeDto>)ctx.From<ProbeEntity>()
            .Select(x => new ProbeDto { Id = x.Id, Age = x.Age });
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(command, false, true, cts.Token))
                .Should().Throw<OperationCanceledException>();
            _ = ctx.GetPreparedQueryCommand(control, false, true, TestContext.Current.CancellationToken);
        }

        LookupCount(events, command).Should().Be(0, "cancelled preparation never reaches the plan search");
        PublishCount(events, command).Should().Be(0);
        PublishCount(events, control).Should().Be(1, "positive control: the uncancelled call publishes");
        Observed($"cancelpre lookup={LookupCount(events, command)} publish={PublishCount(events, command)} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void CancelPost_CancelInLookupWindow_NoPublish()
    {
        using var ctx = CreateSqlite();
        ctx.PurgeQueryCache();

        using var cts = new CancellationTokenSource();
        var command = NormalCommand(ctx, 3);
        var events = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(obs =>
        {
            events.Add(obs);
            if (obs.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(obs.Command, command))
                cts.Cancel();
        }))
        {
            FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(command, false, true, cts.Token))
                .Should().Throw<OperationCanceledException>();
        }

        LookupCount(events, command).Should().Be(1, "the lookup happened; cancellation lands in the lookup-to-Set window");
        PublishCount(events, command).Should().Be(0, "a cancelled-before-Set invocation must not publish");
        Observed($"cancelpost lookup={LookupCount(events, command)} publish={PublishCount(events, command)}");
    }

    // --- #554 round 3 (554-rc4-cell-controls остаток): A1/A2 probes whose
    // OBSERVED lines carry publish=0 explicitly (the predecessor admission
    // lines carry lookup/control only; their form is not edited). ---

    [Fact]
    public void A1_CacheFalse_ZeroLookupPublish_StickyIntact_ControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 11);
        command.Cache = false;
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, true, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "Cache=false performs no search");
        PublishCount(events, command).Should().Be(0, "Cache=false publishes nothing");
        PublishCount(events, control).Should().Be(1, "positive control: an ordinary call publishes in the same batch");
        command.Cache.Should().BeFalse("the sticky flag is the caller's own setting and stays untouched");
        Observed($"a1-cachefalse lookup={LookupCount(events, command)} publish={PublishCount(events, command)} cacheAfter={command.Cache} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void A2_StoreFalse_CacheTrue_ZeroLookupPublish_ReturnControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var command = NormalCommand(ctx, 12);
        command.Cache.Should().BeTrue();
        var control = NormalCommand(ctx, 12);
        var events = Capture(out var scope);
        using (scope)
        {
            _ = ctx.GetPreparedQueryCommand(command, false, false, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, command).Should().Be(0, "storeInCache:false performs no search");
        PublishCount(events, command).Should().Be(0, "storeInCache:false publishes nothing");
        LookupCount(events, control).Should().BeGreaterThanOrEqualTo(1, "the next ordinary call searches again; the per-call disable is not inherited");
        PublishCount(events, control).Should().Be(1, "positive control: publication returns in the same batch");
        command.Cache.Should().BeTrue("the per-call storeInCache:false must not mutate the sticky Cache flag");
        Observed($"a2-storefalse lookup={LookupCount(events, command)} publish={PublishCount(events, command)} cacheAfter={command.Cache} controlPublish={PublishCount(events, control)}");
    }

    // --- #554 corrective round (CHECK b2): the two named EXC-PRE sites, the A3
    // positive CTE-read control, and the forced-collision publication cell. ---

    [Fact]
    public void ExcPre_PreparationThrow_ValueTuple_ZeroLookupPublish_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        // Preparation site (QueryPlanner PrepareCommand/EnsureAnalysis, before Search):
        // a top-level ValueTuple.Create projection is rejected by the preparer itself.
        var failed = (QueryCommand<(int, int?)>)ctx.From<ProbeEntity>()
            .Select(x => ValueTuple.Create(x.Id, x.Age));
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            FluentActions.Invoking(() => ctx.GetPreparedQueryCommand(failed, false, true, token))
                .Should().Throw<NotSupportedException>().WithMessage("*ValueTuple projection*is not supported*");
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, failed).Should().Be(0, "preparation throws before the first factual plan search");
        PublishCount(events, failed).Should().Be(0);
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live in the same batch");
        Observed($"excpre-prep lookup={LookupCount(events, failed)} publish={PublishCount(events, failed)} controlPublish={PublishCount(events, control)}");
    }

    [Fact]
    public void ExcPre_StreamingValidation_NotLast_ZeroLookupPublish_PositiveControlPublishes()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        // Streaming-validation site (QueryPlanner ValidateStreamingColumns, before Search):
        // a live AsStream column that is not the last projected column is rejected there.
        var failed = (QueryCommand<StreamPairDto>)ctx.From("lob_probe")
            .Select(t => new StreamPairDto { Data = t["payload"].AsStream, Name = t["name"].AsString });
        var control = NormalCommand(ctx, 3);
        var events = Capture(out var scope);
        using (scope)
        {
            FluentActions.Invoking(() => ctx.GetStreamingRowsQueryCommand(failed, token))
                .Should().Throw<NotSupportedException>().WithMessage("*must be the last projected column*");
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, failed).Should().Be(0, "streaming validation throws before the first factual plan search");
        PublishCount(events, failed).Should().Be(0);
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live in the same batch");
        Observed($"excpre-stream lookup={LookupCount(events, failed)} publish={PublishCount(events, failed)} controlPublish={PublishCount(events, control)}");
    }

    private sealed class Pg554Slot
    {
        public int Id { get; set; }
    }

    [Fact]
    public void A3_PgDataCte_ZeroLookupPublish_CteReadControlPublishesThenHits()
    {
        // Prepare-only against a placeholder endpoint (no execution), the A3 form:
        // the data-modifying CTE disables search+publish locally, while an ordinary
        // CTE read in the SAME batch publishes and then hits.
        using var pg = new PostgresDataContext(
            "Host=localhost;Database=nextorm;Username=nextorm;Password=nextorm", new DataContextBuilder());
        var token = TestContext.Current.CancellationToken;
        pg.PurgeQueryCache();

        QueryCommand<int> DataCte()
        {
            var insert = pg.With("ins", pg.CreateInsertBuilder<Pg554Slot>()
                .Value(x => x.Id, 5)
                .Returning(x => new { x.Id }));
            return (QueryCommand<int>)insert.From("ins").Select(r => r.Id);
        }

        QueryCommand<int> CteRead()
        {
            var body = pg.From<Pg554Slot>().Where(x => x.Id > 3).Select(x => x.Id);
            return (QueryCommand<int>)pg.With("recent", body).From("recent").Select(t => t["id"].AsInt);
        }

        var dataCte = DataCte();
        var dataCte2 = DataCte();
        var read1 = CteRead();
        var read2 = CteRead();
        var events = Capture(out var scope);
        object? plan1;
        object? plan2;
        using (scope)
        {
            _ = pg.GetPreparedQueryCommand(dataCte, false, true, token);
            plan1 = BoundQueryInvocation<int>.GetPlan(pg.GetPreparedQueryCommand(read1, false, true, token));
            plan2 = BoundQueryInvocation<int>.GetPlan(pg.GetPreparedQueryCommand(read2, false, true, token));
            _ = pg.GetPreparedQueryCommand(dataCte2, false, true, token);
        }

        dataCte.HasDataModifyingCte.Should().BeTrue();
        LookupCount(events, dataCte).Should().Be(0, "data-modifying CTE disables the search before IR");
        PublishCount(events, dataCte).Should().Be(0);
        LookupCount(events, dataCte2).Should().Be(0, "the local disable is re-derived per call, never published");
        PublishCount(events, dataCte2).Should().Be(0);
        dataCte.Cache.Should().BeTrue("the local storeInCache reset must not leak into the sticky Cache flag");
        LookupCount(events, read1).Should().Be(1);
        PublishCount(events, read1).Should().Be(1, "positive control: an ordinary CTE read publishes in the same batch");
        LookupCount(events, read2).Should().Be(1);
        PublishCount(events, read2).Should().Be(0, "the repeat CTE read hits without a second publication");
        plan2.Should().BeSameAs(plan1, "the repeat read reuses the published plan");
        Observed($"a3-pg-datacte lookup={LookupCount(events, dataCte)} publish={PublishCount(events, dataCte)} hasDataCte={dataCte.HasDataModifyingCte} cache={dataCte.Cache} controlPublish={PublishCount(events, read1)}");
        Observed($"a3-pg-cteread lookup1={LookupCount(events, read1)} publish1={PublishCount(events, read1)} lookup2={LookupCount(events, read2)} publish2={PublishCount(events, read2)} samePlan={ReferenceEquals(plan2, plan1)}");
    }

    private sealed class Stub554Holder : IDbCommandHolder
    {
        public void ResetConnection(System.Data.Common.DbConnection conn, IDataContext dbContext) { }
        public void EvictConnection(System.Data.Common.DbConnection conn) { }
        public void OnCommandDisposed() { }
    }

    [Fact]
    public void ForcedCollision_PublishesOnlyOwnForm_PerFormPublishCounters()
    {
        using var ctx = CreateSqlite();
        var token = TestContext.Current.CancellationToken;
        QueryPlanStore.Clear();

        QueryCommand<int> BuildA() => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 1).Select(x => x.Id);
        QueryCommand<int> BuildB() => (QueryCommand<int>)ctx.From<SimpleEntity>().Where(x => x.Id > 2).Select(x => x.Id);

        var cmdA = BuildA(); cmdA.PrepareCommand(false, token);
        var cmdA2 = BuildA(); cmdA2.PrepareCommand(false, token);
        var cmdB = BuildB(); cmdB.PrepareCommand(false, token);
        var cmdB2 = BuildB(); cmdB2.PrepareCommand(false, token);

        const int forcedHash = 0x554_554;
        var contextType = typeof(PlanPublishAdmissionTests);
        var holderA = new Stub554Holder();
        var holderB = new Stub554Holder();
        var planA = new QueryPlan(cmdA, null, forcedHash);
        var planA2 = new QueryPlan(cmdA2, null, forcedHash);
        var planB = new QueryPlan(cmdB, null, forcedHash);
        var planB2 = new QueryPlan(cmdB2, null, forcedHash);

        planA.Equals(planA2).Should().BeTrue();
        planA.Equals(planB).Should().BeFalse("same forced hash, different IR: hash chooses only the bucket");
        planA.GetHashCode().Should().Be(forcedHash);
        planB.GetHashCode().Should().Be(forcedHash);

        var (_, setHolderA) = QueryPlanStore.Set(contextType, planA, holderA, out var publishA);
        setHolderA.Should().BeSameAs(holderA);
        QueryPlanStore.TryGet(contextType, planB, out var alienHolder, out _).Should().BeFalse(
            "form B is not found before its own publication, even under the forced hash");
        alienHolder.Should().BeNull();
        var (_, setHolderB) = QueryPlanStore.Set(contextType, planB, holderB, out var publishB);
        setHolderB.Should().BeSameAs(holderB);
        var (_, setHolderA2) = QueryPlanStore.Set(contextType, planA2, new Stub554Holder(), out var publishA2);
        setHolderA2.Should().BeSameAs(holderA, "form A repeat Set returns its own holder, never B's");

        QueryPlanStore.TryGet(contextType, planA2, out var foundA, out _).Should().BeTrue();
        foundA.Should().BeSameAs(holderA, "form A repeat hit finds its own plan");
        QueryPlanStore.TryGet(contextType, planB2, out var foundB, out _).Should().BeTrue();
        foundB.Should().BeSameAs(holderB, "form B repeat hit finds its own plan");
        Observed($"forced-publish publishA={(publishA ? 1 : 0)} publishB={(publishB ? 1 : 0)} publishA2={(publishA2 ? 1 : 0)} alienHit={alienHolder is not null} hitA={ReferenceEquals(foundA, holderA)} hitB={ReferenceEquals(foundB, holderB)} equalsAB={planA.Equals(planB)} equalsAA2={planA.Equals(planA2)}");
    }

    // --- #554 round 2 (554-grd-numbers): point measurements of the mandatory
    // predecessor numbers only (#552 HITOBS deltas; #553 fallback/origin/HIT
    // counters), seeded exactly like the predecessor probes. ---

    [SqlTable("Person")]
    private sealed class GrdPerson
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public int? Age { get; set; }
        public int CityId { get; set; }
    }

    private sealed class Fallback554Dto
    {
        public Fallback554Dto() { }
        public Fallback554Dto(int id, string name) { Id = id; Name = name + "-L"; }

        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class Ctor554Dto
    {
        public Ctor554Dto(int id, string name) { Id = id; Name = name; Origin = "A(int,string)"; }
        public Ctor554Dto(string name, int id) { Id = id; Name = name; Origin = "B(string,int)"; }
        public Ctor554Dto() { Origin = "P()"; }

        public int Id { get; set; }
        public string? Name { get; set; }
        public string Origin { get; set; }
    }

    private sealed class Setter554Dto
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private static SqliteDataContext CreateSeeded(out string path)
    {
        path = Path.Combine(Path.GetTempPath(), "nextorm-grd554-" + Guid.NewGuid().ToString("N") + ".db");
        using (var conn = new SqliteConnection($"Data Source={path}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE Person (Id INTEGER, Name TEXT, Age INTEGER, CityId INTEGER);
                INSERT INTO Person VALUES (1,'Ann',25,1),(2,'Bob',35,1),(3,'Cy',45,2),(4,'Dee',NULL,2);
                CREATE TABLE City (Id INTEGER, Name TEXT);
                INSERT INTO City VALUES (1,'Riga'),(2,'Oslo');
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

    [Fact]
    public void Grd552_Hitobs_OwnerChange_LayoutHitCounters()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            var holder = new AgeHolder { Age = 25 };
            QueryCommand<int> AgeEq() => (QueryCommand<int>)ctx.From<GrdPerson>()
                .Where(x => x.Age >= holder.Age && x.Age <= holder.Age).Select(x => x.Id);
            _ = ctx.ToList(ctx.GetPreparedQueryCommand(AgeEq(), false, true, token), default(ReadOnlySpan<object?>));
            holder.Age = 35;
            _ = ctx.ToList(ctx.GetPreparedQueryCommand(AgeEq(), false, true, token), default(ReadOnlySpan<object?>));
            var layout0 = ParameterBindingCounters.LayoutHitBinds;
            var lookup0 = ParameterBindingCounters.LookupHitBinds;
            var baked0 = ParameterBindingCounters.BakedRuntimeBinds;
            holder.Age = 45;
            var rows = ctx.ToList(ctx.GetPreparedQueryCommand(AgeEq(), false, true, token), default(ReadOnlySpan<object?>));
            var dLayout = ParameterBindingCounters.LayoutHitBinds - layout0;
            var dLookup = ParameterBindingCounters.LookupHitBinds - lookup0;
            var dBaked = ParameterBindingCounters.BakedRuntimeBinds - baked0;
            rows.Should().Equal(3);
            dLayout.Should().Be(1, "the second bind after the owner change is a layout hit (#552 HITOBS)");
            dLookup.Should().Be(0);
            dBaked.Should().Be(0);
            Observed($"HITOBS rows=[{string.Join(",", rows)}] dLayout={dLayout} dLookup={dLookup} dBaked={dBaked}");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    [Fact]
    public void Grd553_CtorFallback_LongestConstructorSuffix()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var rows = ctx.FromSql("select Id, Name from Person where Id = 2")
                .BindEntity<Fallback554Dto>(["Id", "Name"]).Select(x => x).ToList();
            var r = rows[0];
            r.Id.Should().Be(2);
            r.Name.Should().Be("Bob-L", "the parameterless layout keeps the longest-constructor fallback (#553 CTORFALLBACK)");
            Observed($"CTORFALLBACK Id=[{r.Id}] Name=[{r.Name}]");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    [Fact]
    public void Grd553_StripCtor_PinnedConstructorSurvivesStrip()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            var cmd = (QueryCommand<Ctor554Dto>)ctx.From<GrdPerson>().Where(x => x.Id == 3)
                .Select(x => new Ctor554Dto(x.Name!, x.Id));
            var prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
            var stripped = 0;
            foreach (var col in cmd.SelectList!)
            {
                col.Expression = null!;
                stripped++;
            }
            MapperCache.Clear();
            var rows = ctx.ToList(prep, default(ReadOnlySpan<object?>));
            var r = rows[0];
            stripped.Should().Be(2);
            r.Origin.Should().Be("B(string,int)", "the pinned constructor survives the strip (#553 STRIPCTOR)");
            r.Id.Should().Be(3);
            r.Name.Should().Be("Cy");
            Observed($"STRIPCTOR stripped=[{stripped}] Origin=[{r.Origin}] Id=[{r.Id}] Name=[{r.Name}]");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }

    [Fact]
    public void Grd553_MaterializerHitCounters_BuildHitRebuild()
    {
        var ctx = CreateSeeded(out var path);
        try
        {
            var token = TestContext.Current.CancellationToken;
            string RunSetterPrep()
            {
                var cmd = (QueryCommand<Setter554Dto>)ctx.From<GrdPerson>().Where(x => x.Age > 40).OrderBy(x => x.Id)
                    .Select(x => new Setter554Dto { Id = x.Id, Name = x.Name });
                var prep = ctx.GetPreparedQueryCommand(cmd, false, true, token);
                return string.Join(";", ctx.ToList(prep, default(ReadOnlySpan<object?>)).Select(r => $"{r.Id}:{r.Name}"));
            }

            ctx.PurgeQueryCache();
            MapperCache.Clear();
            var b0 = RowMaterializerCounters.Builds;
            var h0 = RowMaterializerCounters.Hits;
            var r0 = RowMaterializerCounters.Rebuilds;
            var buildRows = RunSetterPrep();
            var dBuilds = RowMaterializerCounters.Builds - b0;
            ctx.PurgeQueryCache();
            var hitRows = RunSetterPrep();
            var dHits = RowMaterializerCounters.Hits - h0;
            var dBuildsHit = RowMaterializerCounters.Builds - b0 - dBuilds;
            MapperCache.Clear();
            ctx.PurgeQueryCache();
            var rebuildRows = RunSetterPrep();
            var dRebuilds = RowMaterializerCounters.Rebuilds - r0;
            buildRows.Should().Be("3:Cy");
            hitRows.Should().Be("3:Cy");
            rebuildRows.Should().Be("3:Cy");
            dBuilds.Should().Be(1, "first prepare builds the materializer once (#553 HIT)");
            dHits.Should().BeGreaterThanOrEqualTo(1, "the factory-hit prepare reuses it");
            dBuildsHit.Should().Be(0, "no second build on the hit");
            dRebuilds.Should().Be(1, "clearing the mapper cache rebuilds exactly once");
            Observed($"HIT buildRows=[{buildRows}] hitRows=[{hitRows}] rebuildRows=[{rebuildRows}] dBuilds=[{dBuilds}] dHits=[{dHits}] dBuildsOnHit=[{dBuildsHit}] dRebuildsAfterClear=[{dRebuilds}]");
        }
        finally
        {
            ctx.Dispose();
            DeleteDb(path);
        }
    }
}
