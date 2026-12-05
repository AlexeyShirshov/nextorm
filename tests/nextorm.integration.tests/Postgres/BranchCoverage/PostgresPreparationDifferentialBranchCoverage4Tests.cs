using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;

namespace NextORM.Integration.Tests;

/// <summary>
/// PostgreSQL preparation differentials (cycle 4, cluster D1) executed against a live Testcontainers
/// server. Conservatively scoped: every form below already has a passing neighbour fact on this
/// provider, and each fact creates, seeds and drops its own <c>pg4_marker</c> table, so no assertion
/// depends on the shared seed totals or on test order.
///
/// <para>
/// Neighbours that prove every form (read and deliberately not repeated):
/// <c>PostgresDialectBranchCoverage3Tests.DistinctOn_OrderingVariants_ShouldKeepTheFirstRowPerKey</c>
/// (<c>DistinctOn</c> ordering matrix) and
/// <c>PostgresExtendedFunctionTests.LockWaitModes_ShouldExecute</c> (<c>ForUpdate</c>/<c>ForShare</c>
/// wait modes inside a transaction). This class adds the raw-descriptor differential
/// (<c>RawShape.Matches</c> <c>DistinctOn</c> 3727 and <c>RowLock</c> 3726) over class-owned rows, with
/// the live rows asserted before and after the one-dimension change.
/// </para>
///
/// <para>
/// Recorded (never fabricated): the descriptor comparison is asserted only in the DIFFERENCE direction.
/// <c>DistinctOnClause</c>/<c>LockClause</c> are records whose compared member is a
/// <c>LambdaExpression</c> (or a lock value built per command), so two separately built but
/// structurally identical clauses are never equal - the guard is deliberately conservative (a false
/// positive only forgoes a cache hit, it never reuses a wrong plan). The TRUE direction of those arms
/// therefore needs the identical clause instance and is not publicly reachable.
/// </para>
///
/// <para>
/// Dropped from this dispatch (recorded, never fabricated): <c>TABLESAMPLE</c> and the
/// <c>FOR SYSTEM_TIME</c> temporal form - no existing integration fact renders either - and the
/// source-level lock on a joined/derived source (the dialect capability is enforced at SQL assembly,
/// not in the compared descriptor).
/// </para>
/// </summary>
[Collection("Query plan cache")]
public sealed class PostgresPreparationDifferentialBranchCoverage4Tests : ProviderTestSuite
{
    protected override ITestProvider Provider => PostgresTestProvider.Instance;

    private IDataContext Context => _sut.DataProvider;

    private void Execute(string sql)
    {
        var context = (DataContext)Context;
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand(sql);
        command.ExecuteNonQuery();
    }

    private void CreateMarker()
    {
        Execute("drop table if exists pg4_marker");
        Execute("create table pg4_marker (id int not null primary key, num int null, label text null, grp int null)");
        Execute("insert into pg4_marker (id, num, label, grp) values (1, 10, 'one', 1), (2, 10, 'two', 2), (3, 20, 'three', 2), (4, 30, 'four', 1)");
    }

    private void DropMarker() => Execute("drop table if exists pg4_marker");

    /// <summary>Prepares through the requested cache mode, returning the plan holder.</summary>
    private IPreparedQueryCommand<TResult> Prepare<TResult>(QueryCommand<TResult> command, bool storeInCache)
        => ((DataContext)Context).GetPreparedQueryCommand(
            command,
            createEnumerator: false,
            storeInCache: storeInCache,
            CancellationToken.None);

    /// <summary>Executes an already prepared command against the live database.</summary>
    private List<TResult> Rows<TResult>(IPreparedQueryCommand<TResult> prepared) => Context.ToList(prepared);

    private static QueryCommand.RawShape? Shape<TResult>(QueryCommand<TResult> command)
        => QueryCommand.CaptureRawShape(command);

    /// <summary>The DISTINCT ON key expression is a descriptor dimension (RawShape 3727), live rows kept.</summary>
    [Fact]
    public void DistinctOnDifferential_KeyExpression_ShouldCompareAndKeepTheFirstRowPerKey()
    {
        CreateMarker();
        try
        {
            var byNum = Context.From<Pg4Marker>()
                .DistinctOn(x => x.Num)
                .OrderBy(x => x.Num)
                .OrderBy(x => x.Id)
                .Select(x => x.Id);
            var byLabel = Context.From<Pg4Marker>()
                .DistinctOn(x => x.Label)
                .OrderBy(x => x.Label)
                .OrderBy(x => x.Id)
                .Select(x => x.Id);

            Shape(byNum).Should().NotBeNull("a DISTINCT ON clause over a plain table is a describable graph");
            Shape(byLabel)!.Matches(Shape(byNum)!, byLabel).Should()
                .BeFalse("a different DISTINCT ON key expression is a different descriptor");

            Context.From<Pg4Marker>()
                .DistinctOn(x => x.Num)
                .OrderBy(x => x.Num)
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .ToList().Should().Equal(new[] { 1, 3, 4 }, "one row per distinct Num, the first by Id");

            Context.From<Pg4Marker>()
                .DistinctOn(x => x.Label)
                .OrderBy(x => x.Label)
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .ToList().Should().Equal(new[] { 4, 1, 3, 2 }, "one row per distinct Label, the first by Id");
        }
        finally
        {
            DropMarker();
        }
    }

    [Fact]
    public void NativeQueryableGroupsDistinctOnResultsAndExecutesTheExportedPlan()
    {
        CreateMarker();
        try
        {
            var input = Context.From<Pg4Marker>()
                .DistinctOn(row => row.Num)
                .OrderBy(row => row.Num)
                .OrderBy(row => row.Id)
                .Select(row => new { row.Id, row.Grp });
            var expected = Context.From(input).GroupBy(row => row.Grp)
                .Select(row => new { Key = row.Grp, Count = SqlFunctions.Sql.count() }).ToArray();
            expected.Should().BeEquivalentTo(new[] { new { Key = (int?)1, Count = 2 }, new { Key = (int?)2, Count = 1 } });

            var query = input.AsQueryable().GroupBy(row => row.Grp, (key, group) => new { Key = key, Count = group.Count() });
            query.ToArray().Should().BeEquivalentTo(expected);

            var prepared = Prepare(query.ToQueryCommand(), storeInCache: true);
            Rows(prepared).Should().BeEquivalentTo(expected);
            Rows(prepared).Should().BeEquivalentTo(expected);

            var orderedInput = Context.From<Pg4Marker>().DistinctOn(row => row.Num)
                .OrderBy(row => row.Num).OrderBy(row => row.Id)
                .Select(row => new { Number = row.Num, row.Id });
            var filtered = Context.From(orderedInput).Where(row => row.Id > 1)
                .Select(row => new { row.Number, row.Id });
            var orderedIds = Context.From(filtered).OrderBy(row => row.Number).OrderBy(row => row.Id)
                .Select(row => row.Id).ToArray();
            orderedIds.Should().NotBeEmpty();

            var reprojected = orderedInput.AsQueryable().Where(row => row.Id > 1).Select(row => row.Id);
            var preparedIds = Prepare(reprojected.ToQueryCommand(), storeInCache: true);
            Rows(preparedIds).Should().Equal(orderedIds);
            Rows(preparedIds).Should().Equal(orderedIds);
        }
        finally
        {
            DropMarker();
        }
    }

    [Fact]
    public void NativeQueryablePagesAfterAWithTiesPage()
    {
        CreateMarker();
        try
        {
            var input = Context.From<Pg4Marker>().OrderBy(row => row.Num).Limit(1).WithTies()
                .Select(row => new { row.Num, row.Id });
            var tied = input.AsQueryable();
            var page = tied.Skip(1).Take(2).Select(row => row.Num);

            page.ToArray().Should().Equal(10);
            var prepared = Prepare(page.ToQueryCommand(), storeInCache: true);
            Rows(prepared).Should().Equal(10);
            Rows(prepared).Should().Equal(10);
            tied.Take(1).Count().Should().Be(1);
            tied.Count().Should().Be(2);

            var mixedRange = Context.From<Pg4Marker>().OrderBy(row => row.Num).Limit(1).WithTies()
                .Select(row => row.Num).AsQueryable().Take(^2..1);
            var preparedRange = Prepare(mixedRange.ToQueryCommand(), storeInCache: true);
            Rows(preparedRange).Should().Equal(10);
            Rows(preparedRange).Should().Equal(10);

            var namedRange = tied.OrderBy(row => row.Id).Take(^2..1).Select(row => row.Id);
            var preparedNamedRange = Prepare(namedRange.ToQueryCommand(), storeInCache: true);
            Rows(preparedNamedRange).Should().Equal(1);
            Rows(preparedNamedRange).Should().Equal(1);

            var hiddenNamedRange = tied.OrderByDescending(row => row.Id)
                .Select(row => new { Value = -row.Id }).Take(^2..1);
            var preparedHiddenRange = Prepare(hiddenNamedRange.ToQueryCommand(), storeInCache: true);
            Rows(preparedHiddenRange).Select(row => row.Value).Should().Equal(-2);
            Rows(preparedHiddenRange).Select(row => row.Value).Should().Equal(-2);

            var fallback = new { Num = (int?)99, Id = -1 };
            var absent = tied.Where(row => row.Id < 0);
            var defaulted = absent.DefaultIfEmpty(fallback);
            var selected = defaulted.Where(row => row.Num == 99).Select(row => row.Id);
            var preparedDefault = Prepare(selected.ToQueryCommand(), storeInCache: true);
            Rows(preparedDefault).Should().Equal(-1);
            Rows(preparedDefault).Should().Equal(-1);

            var mappedDefault = Context.From<Pg4Marker>().AsQueryable().Where(row => row.Id < 0)
                .DefaultIfEmpty(new Pg4Marker { Id = -1, Num = 99, Label = "fallback" })
                .Where(row => row.Num == 99);
            var preparedMappedDefault = Prepare(mappedDefault.ToQueryCommand(), storeInCache: true);
            Rows(preparedMappedDefault).Select(row => (row.Id, row.Num, row.Label, row.Grp))
                .Should().Equal((-1, (int?)99, "fallback", (int?)null));
            Rows(preparedMappedDefault).Select(row => row.Id).Should().Equal(-1);

            tied.ElementAt(1).Num.Should().Be(10);
            tied.ElementAt(^2).Num.Should().Be(10);
            tied.ElementAtOrDefault(2).Should().BeNull();
            FluentActions.Invoking(() => tied.Single()).Should().Throw<InvalidOperationException>();

            var hiddenSortKey = Context.From<Pg4Marker>().OrderBy(row => row.Num).Limit(1).WithTies()
                .Select(row => row.Id).AsQueryable();
            FluentActions.Invoking(() => hiddenSortKey.Single()).Should().Throw<InvalidOperationException>();

            var hiddenProjectedTies = Context.From<Pg4Marker>().OrderBy(row => row.Num).Limit(1).WithTies()
                .AsQueryable().Select(row => new { row.Id });
            hiddenProjectedTies.Skip(1).Take(1).ToQueryCommand().ToArray()
                .Should().ContainSingle(row => row.Id == 1 || row.Id == 2);
            hiddenProjectedTies.First().Id.Should().BeOneOf(1, 2);
            hiddenProjectedTies.ElementAt(1).Id.Should().BeOneOf(1, 2);
            hiddenProjectedTies.ElementAtOrDefault(2).Should().BeNull();
        }
        finally
        {
            DropMarker();
        }
    }

    [Fact]
    public async Task NativeQueryableSelectManyAppliesALimitPerOuterRow()
    {
        CreateMarker();
        try
        {
            var source = Context.From<Pg4Marker>();
            var right = source.Select(row => new { row.Id }).AsQueryable();
            var query = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Skip(1).Take(2).DefaultIfEmpty(),
                    (left, row) => new { left.Id, Match = (int?)row!.Id });
            var expected = new[]
            {
                new { Id = 1, Match = (int?)3 }, new { Id = 1, Match = (int?)2 },
                new { Id = 2, Match = (int?)3 }, new { Id = 3, Match = (int?)null },
                new { Id = 4, Match = (int?)null },
            };

            query.ToArray().Should().Equal(expected);
            var command = query.ToQueryCommand();
            var prepared = Prepare(command, storeInCache: true);
            Rows(prepared).Should().Equal(expected);
            Rows(prepared).Should().Equal(expected);
            query.Count().Should().Be(expected.Length);

            var projected = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => new { Match = row.Id + left.Id }).Skip(1).Take(2),
                    (left, row) => new { left.Id, row.Match });
            projected.ToQueryCommand().ToArray().Should().Equal(
                new { Id = 1, Match = 4 }, new { Id = 1, Match = 3 }, new { Id = 2, Match = 5 });

            source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id + left.Id).Where(match => match != 5).Take(1))
                .ToArray().Should().Equal(4, 6, 7);

            var scalarDefaults = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id == left.Id + 1)
                    .Select(row => row.Id + left.Id).Take(1).DefaultIfEmpty(),
                    (left, match) => new { left.Id, Match = match });
            var defaulted = new[]
            {
                new { Id = 1, Match = 3 }, new { Id = 2, Match = 5 },
                new { Id = 3, Match = 7 }, new { Id = 4, Match = 0 },
            };
            scalarDefaults.ToArray().Should().Equal(defaulted);
            Rows(Prepare(scalarDefaults.ToQueryCommand(), storeInCache: true)).Should().Equal(defaulted);

            source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Skip(1).Take(1).Select(row => row.Id + left.Id).DefaultIfEmpty())
                .ToQueryCommand().ToArray().Should().Equal(4, 5, 0, 0);

            var ranked = source.AsQueryable().OrderBy(row => row.Id).Skip(1)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Take(2).Select(row => row.Id + left.Id).DefaultIfEmpty());
            ranked.ToArray().Should().Equal(6, 5, 7, 0);
            Rows(Prepare(ranked.ToQueryCommand(), storeInCache: true)).Should().Equal(6, 5, 7, 0);

            var explicitDefaults = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id == left.Id + 1)
                    .Select(row => row.Id == 3 ? (int?)null : row.Id).Take(1).DefaultIfEmpty(-left.Id));
            var preparedExplicit = Prepare(explicitDefaults.ToQueryCommand(), storeInCache: true);
            Rows(preparedExplicit).Should().Equal(2, null, 4, -4);
            Rows(preparedExplicit).Should().Equal(2, null, 4, -4);

            var range = 1..3;
            var ranged = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id + left.Id).Take(range).DefaultIfEmpty(-left.Id));
            var preparedRange = Prepare(ranged.ToQueryCommand(), storeInCache: true);
            Rows(preparedRange).Should().Equal(4, 3, 5, -3, -4);
            Rows(preparedRange).Should().Equal(4, 3, 5, -3, -4);

            var tail = ^3..^1;
            var independentTail = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.OrderByDescending(row => row.Id).Take(tail).Where(row => row.Id > left.Id),
                    (left, row) => left.Id * 10 + row.Id);
            var preparedTail = Prepare(independentTail.ToQueryCommand(), storeInCache: true);
            Rows(preparedTail).Should().Equal(13, 12, 23);

            var correlatedTail = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id == 3 ? (int?)null : row.Id).Take(tail).DefaultIfEmpty(-left.Id));
            var preparedCorrelatedTail = Prepare(correlatedTail.ToQueryCommand(), storeInCache: true);
            Rows(preparedCorrelatedTail).Should().Equal(4, null, 4, -3, -4);
            Rows(preparedCorrelatedTail).Should().Equal(4, null, 4, -3, -4);

            var trim = 1..^1;
            var trimmed = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id == 3 ? (int?)null : row.Id).Take(trim).DefaultIfEmpty(-left.Id));
            var preparedTrim = Prepare(trimmed.ToQueryCommand(), storeInCache: true);
            Rows(preparedTrim).Should().Equal(null, -2, -3, -4);
            Rows(preparedTrim).Should().Equal(null, -2, -3, -4);

            var ids = source.Select(row => row.Id).AsQueryable();
            var mixed = ^2..2;
            var mixedRange = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => ids.Where(id => id > left.Id).OrderByDescending(id => id)
                    .Select(id => id == 3 ? (int?)null : id).Take(mixed).DefaultIfEmpty(-left.Id));
            var preparedMixed = Prepare(mixedRange.ToQueryCommand(), storeInCache: true);
            Rows(preparedMixed).Should().Equal(null, 4, null, 4, -4);
            Rows(preparedMixed).Should().Equal(null, 4, null, 4, -4);

            var chained = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => ids.Where(id => id > left.Id).OrderByDescending(id => id)
                    .Take(2).Take(mixed).Skip(1).Take(1)
                    .Select(id => id == 3 ? (int?)null : id).DefaultIfEmpty(-left.Id));
            var preparedChain = Prepare(chained.ToQueryCommand(), storeInCache: true);
            Rows(preparedChain).Should().Equal(null, null, -3, -4);
            Rows(preparedChain).Should().Equal(null, null, -3, -4);

            var second = ^2..1;
            var slicedTwice = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => ids.Where(id => id > left.Id).OrderByDescending(id => id)
                    .Take(mixed).Take(second)
                    .Select(id => id == 3 ? (int?)null : id).DefaultIfEmpty(-left.Id));
            var preparedSlices = Prepare(slicedTwice.ToQueryCommand(), storeInCache: true);
            Rows(preparedSlices).Should().Equal(null, 4, 4, -4);
            Rows(preparedSlices).Should().Equal(null, 4, 4, -4);

            var namedDefaults = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => new { Value = row.Id == 3 ? (int?)null : row.Id })
                    .DefaultIfEmpty(new { Value = (int?)(-left.Id) }), (_, match) => match.Value);
            var preparedNamed = Prepare(namedDefaults.ToQueryCommand(), storeInCache: true);
            Rows(preparedNamed).Should().Equal(4, null, 2, 4, null, 4, -4);
            Rows(preparedNamed).Should().Equal(4, null, 2, 4, null, 4, -4);

            var missingNamed = source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => right.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => new { Value = row.Id == 3 ? (int?)null : row.Id })
                    .DefaultIfEmpty(), (left, match) => match == null ? -left.Id : match.Value);
            var preparedMissingNamed = Prepare(missingNamed.ToQueryCommand(), storeInCache: true);
            Rows(preparedMissingNamed).Should().Equal(4, null, 2, 4, null, 4, -4);
            Rows(preparedMissingNamed).Should().Equal(4, null, 2, 4, null, 4, -4);

            var absent = source.AsQueryable().Where(row => row.Id > 4).Select(row => new { row.Num })
                .DefaultIfEmpty().Where(row => row == null).Select(row => row == null ? -1 : row.Num);
            var preparedAbsent = Prepare(absent.ToQueryCommand(), storeInCache: true);
            Rows(preparedAbsent).Should().Equal(-1);
            Rows(preparedAbsent).Should().Equal(-1);

            var mapped = source.AsQueryable();
            var mappedDefaults = mapped.OrderBy(left => left.Id)
                .SelectMany(left => mapped.Where(row => row.Id == left.Id + 1)
                    .DefaultIfEmpty(new Pg4Marker { Id = -left.Id, Num = null, Label = null, Grp = null }),
                    (_, match) => match.Id);
            var preparedMapped = Prepare(mappedDefaults.ToQueryCommand(), storeInCache: true);
            Rows(preparedMapped).Should().Equal(2, 3, 4, -4);
            Rows(preparedMapped).Should().Equal(2, 3, 4, -4);

            var grouped = mapped.OrderBy(row => row.Id)
                .GroupJoin(mapped.Where(row => row.Id > 1).OrderByDescending(row => row.Id),
                    left => left.Id == 1 ? (int?)null : left.Id % 2, right => (int?)(right.Id % 2),
                    (left, matches) => new { left.Id, Matches = matches });
            var groupCommand = grouped.ToQueryCommand();
            var groups = await groupCommand.ToArrayAsync(TestContext.Current.CancellationToken);
            groups.Select(row => row.Id).Should().Equal(1, 2, 3, 4);
            groups[0].Matches.Should().BeEmpty();
            groups[1].Matches.Select(row => row.Id).Should().Equal(4, 2);
            groups[2].Matches.Select(row => row.Id).Should().Equal(3);
            groups[3].Matches.Select(row => row.Id).Should().Equal(4, 2);
            await FluentActions.Awaiting(() => groupCommand.ToListAsync(new CancellationToken(canceled: true)))
                .Should().ThrowAsync<OperationCanceledException>();

            var streamedIds = new List<int>();
            await foreach (var group in groupCommand.ToAsyncEnumerable(TestContext.Current.CancellationToken))
                streamedIds.Add(group.Id);

            streamedIds.Should().Equal(1, 2, 3, 4);
            using var cancelEnumeration = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            await using var enumerator = groupCommand.Pipeline().GetAsyncEnumerator(cancelEnumeration.Token);
            (await enumerator.MoveNextAsync()).Should().BeTrue();
            enumerator.Current.Matches.Should().BeEmpty();
            cancelEnumeration.Cancel();
            await FluentActions.Awaiting(async () => { await enumerator.MoveNextAsync(); })
                .Should().ThrowAsync<OperationCanceledException>();

            var countedGroups = grouped.Where(row => row.Matches.Any(match => match.Id > row.Id)
                && row.Matches.Count() == 2 && row.Matches.LongCount(match => match.Id >= row.Id) == 2L)
                .ToQueryCommand().ToArray();
            countedGroups.Should().ContainSingle().Which.Matches.Select(row => row.Id).Should().Equal(4, 2);

            var rankedGroups = grouped.OrderByDescending(row => row.Matches.LongCount(match => match.Id > row.Id))
                .ThenByDescending(row => row.Matches.Count()).Take(2).ToQueryCommand().ToArray();
            rankedGroups.Select(row => row.Id).Should().Equal(2, 4);
            rankedGroups.Should().OnlyContain(row => row.Matches.Select(match => match.Id).SequenceEqual(new[] { 4, 2 }));

            var scalarGroups = mapped.Select(row => row.Id).OrderByDescending(id => id)
                .GroupJoin(mapped.Where(row => row.Id > 1).OrderByDescending(row => row.Id),
                    id => id % 2, row => row.Id % 2, (id, matches) => new { Id = id, Matches = matches })
                .Where(row => row.Matches.LongCount(match => match.Id >= row.Id) == 1)
                .OrderByDescending(row => row.Matches.Count()).Take(2).ToQueryCommand().ToArray();
            scalarGroups.Select(row => row.Id).Should().Equal(4, 3);
            scalarGroups[0].Matches.Select(row => row.Id).Should().Equal(4, 2);
        }
        finally
        {
            DropMarker();
        }
    }

    /// <summary>The row-lock clause (mode/wait) is a descriptor dimension (RawShape 3726), live rows kept.</summary>
    [Fact]
    public void RowLockDifferential_WaitModes_ShouldCompareAndExecuteInsideATransaction()
    {
        CreateMarker();
        try
        {
            var forUpdate = Context.From<Pg4Marker>().Where(x => x.Id == 1).ForUpdate(LockWaitMode.NoWait).Select(x => x.Id);
            var forShare = Context.From<Pg4Marker>().Where(x => x.Id == 1).ForShare(LockWaitMode.SkipLocked).Select(x => x.Id);

            Shape(forUpdate).Should().NotBeNull("a row lock over a plain table is a describable graph");
            Shape(forShare)!.Matches(Shape(forUpdate)!, forShare).Should()
                .BeFalse("a different lock mode/wait is a different descriptor");

            using var transaction = ((ITransactionManager)Context).BeginTransaction();

            Context.From<Pg4Marker>().Where(x => x.Id == 1).ForUpdate(LockWaitMode.NoWait).Select(x => x.Id)
                .ToList().Should().Equal(new[] { 1 });

            Context.From<Pg4Marker>().Where(x => x.Id == 2).ForShare().Select(x => x.Id)
                .ToList().Should().Equal(new[] { 2 });

            Context.From<Pg4Marker>().Where(x => x.Id == 1).ForShare(LockWaitMode.SkipLocked).Select(x => x.Id)
                .ToList().Should().Equal(new[] { 1 }, "the first lock shape reads its own row again");
        }
        finally
        {
            DropMarker();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // 3. Data-modifying CTE: the PostgreSQL-only side-effecting preparation route
    // ---------------------------------------------------------------------------------------------
    /// <summary>
    /// PostgreSQL-only fact: a data-modifying CTE is a side-effecting statement. <c>HasDataModifyingCte</c>
    /// is true both for a flat declaration and for a mutation declared on a nested CTE body (the
    /// recursive probe, <c>QueryCommand.cs</c> :814-899), the raw descriptor is ineligible
    /// (<c>QueryPreparer.cs</c> :3912), the call-local cache is bypassed while the sticky
    /// <c>QueryCommand.Cache</c> flag stays untouched, and every run persists its own row.
    /// </summary>
    [Fact]
    public void DataModifyingCteDifferential_ShouldBypassThePlanCacheAndPersistEachRun()
    {
        CreateMarker();
        try
        {
            var insert = Context.With("pg4_ins", Context.CreateInsertBuilder<Pg4Marker>()
                .Value(x => x.Id, 5)
                .Value(x => x.Label, "five")
                .Value(x => x.Grp, 2)
                .Returning(x => new { x.Id }));
            var command = insert.From("pg4_ins").Select(r => r.Id);

            command.HasDataModifyingCte.Should().BeTrue("the scope declares an INSERT ... RETURNING body");
            Shape(command).Should().BeNull("a side-effecting data-modifying CTE is never a capturable raw shape");

            var first = Prepare(command, storeInCache: true);
            command.Cache.Should().BeTrue("the bypass is call-local; the sticky Cache flag is never mutated");
            Rows(first).Should().Equal(new[] { 5 });
            Prepare(command, storeInCache: true).PlanOf().Should()
                .NotBeSameAs(first.PlanOf(), "a data-modifying statement never shares its plan");

            var second = Context.With("pg4_ins_second", Context.CreateInsertBuilder<Pg4Marker>()
                    .Value(x => x.Id, 6)
                    .Value(x => x.Label, "six")
                    .Value(x => x.Grp, 1)
                    .Returning(x => new { x.Id }))
                .From("pg4_ins_second")
                .Select(r => r.Id);
            Rows(Prepare(second, storeInCache: true)).Should().Equal(new[] { 6 });

            Context.From<Pg4Marker>()
                .Where(x => x.Id >= 5)
                .OrderBy(x => x.Id)
                .Select(x => x.Id)
                .ToList()
                .Should().Equal(new[] { 5, 6 }, "both side-effecting runs persist their own row");

            var inner = Context.With("pg4_ins_inner", Context.CreateInsertBuilder<Pg4Marker>()
                .Value(x => x.Id, 7)
                .Value(x => x.Label, "seven")
                .Value(x => x.Grp, 1)
                .Returning(x => new { x.Id }));
            var body = inner.From("pg4_ins_inner").Select(r => r.Id);
            var nested = Context.With("pg4_ins_outer", body)
                .From("pg4_ins_outer")
                .Select(t => t.GetInt32("id"));

            nested.HasDataModifyingCte.Should()
                .BeTrue("a mutation declared on a nested CTE body is found by the recursive probe");
            Shape(nested).Should().BeNull("a nested side-effecting declaration is not capturable");
        }
        finally
        {
            DropMarker();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // 4. Same context, cached -> uncached -> cached, with a captured-list refresh
    // ---------------------------------------------------------------------------------------------
    /// <summary>
    /// One context and one captured list: a cached preparation, an uncached one
    /// (<c>storeInCache: false</c> — the local no-hash route) and a cached one again. The cached runs
    /// share one holder, the uncached run owns a call-local plan, every run agrees on the rows, and a
    /// grown list refreshes the parameters of the next cached run.
    /// </summary>
    [Fact]
    public void CachedUncachedCachedDifferential_ShouldAgreeAndRefreshCapturedParameters()
    {
        CreateMarker();
        try
        {
            var ids = new List<int> { 1, 2 };

            QueryCommand<int> Filtered() => Context.From<Pg4Marker>()
                .Where(x => ids.Contains(x.Id))
                .OrderBy(x => x.Id)
                .Select(x => x.Id);
            QueryCommand<int> Grouped() => Context.From<Pg4Marker>()
                .Where(x => x.Grp == 2)
                .OrderBy(x => x.Num)
                .OrderBy(x => x.Id)
                .Select(x => x.Id);

            var cached = Prepare(Filtered(), storeInCache: true);
            Rows(cached).Should().Equal(new[] { 1, 2 });

            var uncached = Prepare(Filtered(), storeInCache: false);
            uncached.PlanOf().Should().NotBeSameAs(cached.PlanOf(), "the uncached route builds a call-local plan");
            Rows(uncached).Should().Equal(new[] { 1, 2 }, "the uncached preparation reads the same rows");

            Prepare(Filtered(), storeInCache: true).PlanOf().Should()
                .BeSameAs(cached.PlanOf(), "the third, cached preparation reuses the first holder");

            ids.Add(3);
            Rows(Prepare(Filtered(), storeInCache: true)).Should()
                .Equal(new[] { 1, 2, 3 }, "a changed captured list refreshes the parameters of the next cached run");

            var groupedCached = Prepare(Grouped(), storeInCache: true);
            Rows(groupedCached).Should().Equal(new[] { 2, 3 });
            Rows(Prepare(Grouped(), storeInCache: false)).Should().Equal(new[] { 2, 3 });
            Prepare(Grouped(), storeInCache: true).PlanOf().Should().BeSameAs(groupedCached.PlanOf());
        }
        finally
        {
            DropMarker();
        }
    }

    /// <summary>Marker row of the class-owned <c>pg4_marker</c> table.</summary>
    [SqlTable("pg4_marker")]
    public sealed class Pg4Marker
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("num")]
        public int? Num { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("grp")]
        public int? Grp { get; set; }
    }
}
