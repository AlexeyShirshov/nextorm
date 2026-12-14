using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// T201 (#201) D201-4 — shared integration coverage for the cached-preparation recipe. A fact added
/// to this partial runs once per concrete provider subclass (<c>SqliteIntegrationTests</c>,
/// <c>PostgresIntegrationTests</c>, <c>SqlServerIntegrationTests</c>, <c>MySqlIntegrationTests</c>,
/// <c>MariaDbIntegrationTests</c>, <c>ClickHouseIntegrationTests</c>).
///
/// <para>
/// Every command prepares its IR before the cache probe, so each case asserts the prepared analysis
/// (<c>command.Prep!.Analysis</c>) on the very instance it built. Reuse is proven against the actual
/// published holder: an exact-key lookup (<c>QueryPlanStore.TryGet</c> over
/// <c>GetOrCreatePlanKey(null)</c>) must return the same holder instance for an equivalent fresh
/// command, and a different holder for a different graph. Each case is also a <b>differential
/// against ordinary preparation</b> (<c>storeInCache: false</c>): byte-identical SQL and identical
/// rows from the real database on both paths. The store is process-wide, so holder evidence is not
/// confined to the preparing thread and stays valid across awaits.
/// </para>
/// </summary>
public abstract partial class CommonTestSuite
{
    // -------------------------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------------------------

    /// <summary>
    /// Renders the SQL a command is prepared with, without executing it and without opening a
    /// connection, so it is safe on a placeholder-free integration provider. Preparation runs on
    /// the passed instance, so its <c>Prep</c> payload is populated by this call.
    /// </summary>
    private static string CachedPreparationSql<TResult>(IDataContext ctx, QueryCommand<TResult> command, bool storeInCache)
    {
        var prepared = (DbPreparedQueryCommand<TResult>)((DataContext)ctx)
            .GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: storeInCache, CancellationToken.None);
        return prepared.DbCommand.CommandText.Replace("\r\n", "\n");
    }

    /// <summary>
    /// The holder published under <paramref name="command"/>'s exact plan key, or <see langword="null"/>
    /// when the store holds nothing for that key. This is the same lookup the planner probes, so a
    /// non-null result is the published plan the next equivalent fresh command is served by.
    /// </summary>
    private static IDbCommandHolder? CachedPreparationHolder(IDataContext ctx, QueryCommand command)
    {
        return QueryPlanStore.TryGet(ctx.GetType(), command.GetOrCreatePlanKey(null), out var holder, out _)
            ? holder
            : null;
    }

    /// <summary>The seeded <c>simple_entity</c> ids (1..10) that are greater than <paramref name="threshold"/>.</summary>
    private static int[] CachedPreparationIdsAbove(int threshold)
        => Enumerable.Range(1, 10).Where(id => id > threshold).ToArray();

    // -------------------------------------------------------------------------------------------
    // 1. Cached-plan reuse vs ordinary preparation: IR, holder, SQL, state and real results
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void CachedPreparation_ReuseMatchesOrdinaryPreparation()
    {
        var ctx = _sut.DataProvider;

        var firstCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull("every command prepares its IR before the cache probe");
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull("the prepared command published its holder under its exact plan key");

        var secondCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        var second = CachedPreparationSql(ctx, secondCommand, storeInCache: true);
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder,
            "the equivalent fresh command is served by the published holder, not by a re-preparation");
        second.Should().Be(first, "the reused preparation renders byte-identical SQL");

        // Ordinary preparation of the same shape is the differential oracle. IR is prepared for it
        // too; only the plan store is bypassed.
        var ordinaryCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id);
        var ordinary = CachedPreparationSql(ctx, ordinaryCommand, storeInCache: false);
        ordinaryCommand.Prep!.Analysis.Should().NotBeNull("IR is prepared even when the plan is not stored");
        ordinary.Should().Be(first);

        // ...and the real database read is unchanged.
        ctx.From<ISimpleEntity>().Where(x => x.Id > 5).Select(x => x.Id).ToList()
            .Should().Equal(CachedPreparationIdsAbove(5));
    }

    [Fact]
    public void CachedPreparation_DifferentRawGraphIsNotReused()
    {
        var ctx = _sut.DataProvider;

        var firstCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 11).Select(x => x.Id);
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull();
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        // Same projection, different predicate literal: a different exact key, so the published
        // holder must not alias this command.
        var otherCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 12).Select(x => x.Id);
        var other = CachedPreparationSql(ctx, otherCommand, storeInCache: true);
        otherCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, otherCommand).Should().NotBeSameAs(firstHolder,
            "a different graph is a different exact key and never matches the stored holder");
        other.Should().NotBe(first);
    }

    /// <summary>
    /// The strongest differential: the cached read, a second cached read of the same shape, an
    /// explicit <c>storeInCache:false</c> ordinary preparation, and a fresh invocation whose captured
    /// threshold changed must all return exactly the rows their own binding calls for from the real
    /// database — the changed invocation rebinds to the same holder instead of re-preparing.
    /// </summary>
    [Fact]
    public void CachedPreparation_ResultsMatchBetweenCachedAndOrdinaryPaths()
    {
        var ctx = _sut.DataProvider;
        QueryCommand<int> Build() => ctx.From<ISimpleEntity>().Where(x => x.Id > 6).Select(x => x.Id);

        var firstCommand = Build();
        var cachedFirst = ctx.ToList(((DataContext)ctx).GetPreparedQueryCommand(firstCommand, false, true, CancellationToken.None));
        firstCommand.Prep!.Analysis.Should().NotBeNull();
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        var secondCommand = Build();
        var cachedSecond = ctx.ToList(((DataContext)ctx).GetPreparedQueryCommand(secondCommand, false, true, CancellationToken.None));
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder,
            "the second cached read is served by the first read's holder");

        var ordinaryCommand = Build();
        var ordinary = ctx.ToList(((DataContext)ctx).GetPreparedQueryCommand(ordinaryCommand, false, false, CancellationToken.None));
        ordinaryCommand.Prep!.Analysis.Should().NotBeNull("the uncached path also prepares IR for its command");

        cachedFirst.Should().Equal(CachedPreparationIdsAbove(6));
        cachedSecond.Should().Equal(cachedFirst);
        ordinary.Should().Equal(cachedFirst);

        // Fresh invocation binding: the captured threshold changes between invocations. The shape
        // and its holder are reused; the values bound to them are the current invocation's.
        var threshold = 6;
        QueryCommand<int> Fresh() => ctx.From<ISimpleEntity>().Where(x => x.Id > threshold).Select(x => x.Id);

        var freshFirst = Fresh();
        freshFirst.ToList().Should().Equal(CachedPreparationIdsAbove(6));
        freshFirst.Prep!.Analysis.Should().NotBeNull();
        var freshHolder = CachedPreparationHolder(ctx, freshFirst);
        freshHolder.Should().NotBeNull();

        threshold = 8;
        var freshSecond = Fresh();
        freshSecond.ToList().Should().Equal(CachedPreparationIdsAbove(8),
            "the changed captured value is bound fresh, not read from the first invocation");
        freshSecond.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, freshSecond).Should().BeSameAs(freshHolder,
            "changing the captured value rebinds the invocation; it does not re-prepare a new plan");
    }

    // -------------------------------------------------------------------------------------------
    // 2. Streaming / non-streaming, cancellation, partial enumeration and disposal
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task CachedPreparation_StreamingAndNonStreamingResultsMatch()
    {
        var ctx = _sut.DataProvider;

        var bufferedCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 7).Select(x => x.Id);
        var buffered = bufferedCommand.ToList();
        bufferedCommand.Prep!.Analysis.Should().NotBeNull("the buffered terminal prepares IR for its command");
        var bufferedHolder = CachedPreparationHolder(ctx, bufferedCommand);
        bufferedHolder.Should().NotBeNull("the buffered terminal published its holder under its exact key");

        var streamedCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 7).Select(x => x.Id);
        var streamed = new List<int>();
        await foreach (var id in streamedCommand.ToAsyncEnumerable(TestContext.Current.CancellationToken))
        {
            streamed.Add(id);
        }

        streamedCommand.Prep!.Analysis.Should().NotBeNull("the streaming terminal prepares IR for its command");
        CachedPreparationHolder(ctx, streamedCommand).Should().BeSameAs(bufferedHolder,
            "the streaming terminal is served by the holder the buffered terminal published");
        buffered.Should().Equal(CachedPreparationIdsAbove(7));
        streamed.Should().Equal(buffered, "the enumerator terminal observes the same rows as the buffered terminal");
    }

    [Fact]
    public async Task CachedPreparation_CancellationBeforeExecutionKeepsThePathUsable()
    {
        var ctx = _sut.DataProvider;

        var act = () => ctx.From<ISimpleEntity>().Where(x => x.Id > 8).Select(x => x.Id)
            .ToListAsync(new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();

        // The cancelled attempt must not have poisoned the path: the same shape still reads correctly.
        var rowsCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 8).Select(x => x.Id);
        var rows = await rowsCommand.ToListAsync(TestContext.Current.CancellationToken);
        rowsCommand.Prep!.Analysis.Should().NotBeNull();
        rows.Should().Equal(CachedPreparationIdsAbove(8));
    }

    [Fact]
    public async Task CachedPreparation_PartialEnumerationThenFullReadKeepsThePathUsable()
    {
        var ctx = _sut.DataProvider;

        var rows = 0;
        await foreach (var _ in ctx.From<ISimpleEntity>().Where(x => x.Id > 9).Select(x => x.Id)
                           .ToAsyncEnumerable(TestContext.Current.CancellationToken))
        {
            rows++;
            break; // dispose mid-enumeration
        }

        rows.Should().Be(1);

        var fullCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 9).Select(x => x.Id);
        fullCommand.ToList()
            .Should().Equal(CachedPreparationIdsAbove(9), "a partially enumerated and disposed read leaves the path usable");
        fullCommand.Prep!.Analysis.Should().NotBeNull();
    }

    // -------------------------------------------------------------------------------------------
    // 3. Shared terminal route: the actual shared AnyCommand instance and later ordinary cache hits
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void CachedPreparation_LaterCacheHitAfterSharedTerminalRoute()
    {
        var ctx = _sut.DataProvider;

        // The shared terminal route reuses ONE command instance per context (QueryCache.AnyCommand).
        _sut.SimpleEntity.Where(x => x.Id > 900_000).Any().Should().BeFalse();
        _sut.SimpleEntity.Where(x => x.Id > 5).Any().Should().BeTrue();

        // A later cacheable query must keep its cache behaviour (no sticky Cache/_dontCache mutation).
        var firstCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull();
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        var secondCommand = ctx.From<ISimpleEntity>().Where(x => x.Id > 10).Select(x => x.Id);
        var second = CachedPreparationSql(ctx, secondCommand, storeInCache: true);
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        second.Should().Be(first, "a later cacheable query still hits its plan");
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder);
    }

    // -------------------------------------------------------------------------------------------
    // 4. Whole-graph differentials at database level: CTE / recursive CTE / set operations / Distinct
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void CachedPreparation_CteWholeGraphMatchesOrdinaryPreparation()
    {
        var ctx = _sut.DataProvider;

        QueryCommand<int> Build()
        {
            var body = _sut.ComplexEntity.Where(c => c.Id > 1).Select(c => new { c.Id, c.RequiredString });
            return ctx.With("cached_prep_recent", body)
                .From("cached_prep_recent")
                .Join(_sut.SimpleEntity, (c, s) => c["id"].AsInt == s.Id)
                .Where(p => p.Item2.Id > 0)
                .Select(p => p.Item1["id"].AsInt);
        }

        var firstCommand = Build();
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull("the whole CTE graph prepares IR for its command");
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        var secondCommand = Build();
        CachedPreparationSql(ctx, secondCommand, storeInCache: true).Should().Be(first);
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder,
            "the equivalent whole CTE graph reuses the published holder");

        var ordinaryCommand = Build();
        CachedPreparationSql(ctx, ordinaryCommand, storeInCache: false).Should().Be(first);
        ordinaryCommand.Prep!.Analysis.Should().NotBeNull();

        Build().ToList().OrderBy(id => id).Should().Equal(2, 3);
    }

    [Fact]
    public void CachedPreparation_RecursiveCteWholeGraphMatchesOrdinaryPreparation()
    {
        var ctx = _sut.DataProvider;

        QueryCommand<CteNumberRow> Build()
        {
            var anchor = _sut.SimpleEntity.Where(s => s.Id == 1).Select(s => new CteNumberRow { n = s.Id });
            var step = ctx.From("cached_prep_nums").Where(t => t["n"].AsInt < 5).Select(t => new CteNumberRow { n = t["n"].AsInt + 1 });
            return ctx.WithRecursive("cached_prep_nums", anchor.UnionAll(step))
                .From("cached_prep_nums")
                .Select(t => new CteNumberRow { n = t["n"].AsInt });
        }

        var firstCommand = Build();
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull("the recursive CTE graph prepares IR for its command");
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        var secondCommand = Build();
        CachedPreparationSql(ctx, secondCommand, storeInCache: true).Should().Be(first);
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder,
            "the equivalent recursive CTE graph reuses the published holder");

        var ordinaryCommand = Build();
        CachedPreparationSql(ctx, ordinaryCommand, storeInCache: false).Should().Be(first);
        ordinaryCommand.Prep!.Analysis.Should().NotBeNull();

        Build().ToList().Select(r => r.n).OrderBy(n => n).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public void CachedPreparation_SetOperationsWholeGraphMatchesOrdinaryPreparation()
    {
        var ctx = _sut.DataProvider;

        QueryCommand<int> BuildExcept()
        {
            var left = _sut.SimpleEntity.Select(it => it.Id);
            var right = _sut.ComplexEntity.Select(it => (int)it.Id);
            return left.Except(right);
        }

        QueryCommand<int> BuildIntersect()
        {
            var left = _sut.SimpleEntity.Select(it => it.Id);
            var right = _sut.ComplexEntity.Select(it => (int)it.Id);
            return left.Intersect(right);
        }

        var exceptCommand = BuildExcept();
        var exceptSql = CachedPreparationSql(ctx, exceptCommand, storeInCache: true);
        exceptCommand.Prep!.Analysis.Should().NotBeNull("the set operation prepares IR for its command");
        var exceptHolder = CachedPreparationHolder(ctx, exceptCommand);
        exceptHolder.Should().NotBeNull();
        var exceptAgainCommand = BuildExcept();
        CachedPreparationSql(ctx, exceptAgainCommand, storeInCache: true).Should().Be(exceptSql);
        exceptAgainCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, exceptAgainCommand).Should().BeSameAs(exceptHolder,
            "the equivalent set-operation graph reuses the published holder");
        var exceptOrdinaryCommand = BuildExcept();
        CachedPreparationSql(ctx, exceptOrdinaryCommand, storeInCache: false).Should().Be(exceptSql);
        exceptOrdinaryCommand.Prep!.Analysis.Should().NotBeNull();
        BuildExcept().ToList().OrderBy(id => id).Should().Equal(4, 5, 6, 7, 8, 9, 10);

        var intersectCommand = BuildIntersect();
        var intersectSql = CachedPreparationSql(ctx, intersectCommand, storeInCache: true);
        intersectCommand.Prep!.Analysis.Should().NotBeNull();
        var intersectHolder = CachedPreparationHolder(ctx, intersectCommand);
        intersectHolder.Should().NotBeNull();
        var intersectAgainCommand = BuildIntersect();
        CachedPreparationSql(ctx, intersectAgainCommand, storeInCache: true).Should().Be(intersectSql);
        intersectAgainCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, intersectAgainCommand).Should().BeSameAs(intersectHolder,
            "the equivalent set-operation graph reuses the published holder");
        var intersectOrdinaryCommand = BuildIntersect();
        CachedPreparationSql(ctx, intersectOrdinaryCommand, storeInCache: false).Should().Be(intersectSql);
        intersectOrdinaryCommand.Prep!.Analysis.Should().NotBeNull();
        BuildIntersect().ToList().OrderBy(id => id).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void CachedPreparation_DistinctWholeGraphMatchesOrdinaryPreparation()
    {
        var ctx = _sut.DataProvider;
        QueryCommand<int> Build() => _sut.SimpleEntity.Select(it => it.Id).Distinct();

        var firstCommand = Build();
        var first = CachedPreparationSql(ctx, firstCommand, storeInCache: true);
        firstCommand.Prep!.Analysis.Should().NotBeNull("the DISTINCT projection prepares IR for its command");
        var firstHolder = CachedPreparationHolder(ctx, firstCommand);
        firstHolder.Should().NotBeNull();

        var secondCommand = Build();
        CachedPreparationSql(ctx, secondCommand, storeInCache: true).Should().Be(first);
        secondCommand.Prep!.Analysis.Should().NotBeNull();
        CachedPreparationHolder(ctx, secondCommand).Should().BeSameAs(firstHolder,
            "the equivalent DISTINCT graph reuses the published holder");

        var ordinaryCommand = Build();
        CachedPreparationSql(ctx, ordinaryCommand, storeInCache: false).Should().Be(first);
        ordinaryCommand.Prep!.Analysis.Should().NotBeNull();

        Build().ToList().OrderBy(id => id).Should().Equal(CachedPreparationIdsAbove(0));
        first.Should().Contain("distinct", Exactly.Once(), "DISTINCT must survive the reuse");
    }
}
