using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Data.Common;
using FluentAssertions;

namespace NextORM.Integration.Tests;

/// <summary>
/// T298 (#298): live SQL Server contract for <c>WITH TIES</c> combined with a non-zero <c>OFFSET</c>.
/// T-SQL permits <c>WITH TIES</c> only in <c>TOP(n)</c>; the paged form
/// (<c>OFFSET n ROWS FETCH NEXT m ROWS WITH TIES</c>) is a syntax error. The accepted oracle is
/// fail-closed: a positive-offset <c>WithTies()</c> request must be refused while the command is
/// prepared — before any connection is opened, any statement is sent and any plan is stored — with the
/// pinned <see cref="NotSupportedException"/>. The no-offset <c>TOP … WITH TIES</c> form and ordinary
/// paging stay supported and are the control arms of this class.
/// </summary>
/// <remarks>
/// The refusal arms run against a freshly created context with no open connection, observed by a
/// query/connection interceptor, so "prepared but not executed" is measured rather than assumed. The
/// baseline (pre-fix) red is produced by the same arm: when preparation does not refuse, the prepared
/// statement is sent anyway and SQL Server's own syntax error surfaces in the failure text.
/// Overlap: <c>SqlServerFunctionExecutionTests.PagingWithTies_ShouldExecute</c> owns the executed
/// <c>TOP … WITH TIES</c> case; this class owns the tied fixture, the positive-offset refusal and the
/// paged control.
/// </remarks>
[Collection("SqlServer")]
public sealed class SqlServerOffsetWithTiesTests : ProviderTestSuite
{
    /// <summary>The refusal text pinned by the acceptance oracle; it names the supported alternative.</summary>
    private const string RefusalMessage =
        "SQL Server does not support WITH TIES with a non-zero OFFSET. Use WithTies() without OFFSET.";

    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    private void Execute(string sql)
    {
        var context = (DataContext)_sut.DataProvider;
        context.EnsureConnectionOpen();
        using var command = context.CreateCommand(sql);
        command.ExecuteNonQuery();
    }

    private void CreateFixture()
    {
        Execute("drop table if exists ss16_ties");
        Execute("create table ss16_ties (id int not null primary key, score int not null, label nvarchar(50) not null)");
        // score = 20 is a two-row tie group, so top(2) with ties has to expand past the second row and
        // offset 1 / fetch next 2 has a deterministic (score, id) window of ids 2 and 3.
        Execute("insert into ss16_ties (id, score, label) values "
                + "(1, 10, 'a'), (2, 20, 'b'), (3, 20, 'c'), (4, 30, 'd'), (5, 40, 'e'), (6, 50, 'f')");
    }

    private void DropFixture() => Execute("drop table if exists ss16_ties");

    /// <summary>Runs only the preparation path: renders, binds and stores the plan, never executes.</summary>
    private static void Prepare<TResult>(DataContext context, QueryCommand<TResult> command)
        => context.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, CancellationToken.None);

    /// <summary>
    /// Prepares through the public path and, only if preparation let the statement through, executes it
    /// so the baseline red records the server's own T-SQL rejection instead of a silent pass. A fixed
    /// build throws inside preparation and never reaches the execution or the connection.
    /// </summary>
    private static void PrepareThenExpose<TResult>(DataContext context, QueryCommand<TResult> command)
    {
        var prepared = context.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, CancellationToken.None);
        var sql = (prepared as DbPreparedQueryCommand<TResult>)?.DbCommand.CommandText;

        Console.WriteLine($"[T298] preparation did not refuse; statement sent to SQL Server:{Environment.NewLine}{sql}");

        try
        {
            context.ToList(prepared);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[T298] server rejection: {ex.GetType().FullName}: {ex.Message}");
            throw;
        }
    }

    /// <summary>Both call orders of a positive-offset tied page must refuse during preparation.</summary>
    [Fact]
    public void PositiveOffset_ShouldRejectBeforeExecution()
    {
        CreateFixture();
        try
        {
            AssertRefusedAtPreparation(
                "Page(2, 1).WithTies()",
                context => context.From<Ss16Tie>().OrderBy(x => x.Score).Page(2, 1).WithTies().Select(x => x.Id));

            AssertRefusedAtPreparation(
                "Offset(1).Limit(2).WithTies()",
                context => context.From<Ss16Tie>().OrderBy(x => x.Score).Offset(1).Limit(2).WithTies().Select(x => x.Id));
        }
        finally
        {
            DropFixture();
        }
    }

    /// <summary>Control: the same page request without ties keeps paging normally and returns the second page.</summary>
    [Fact]
    public void OrdinaryPaging_ShouldReturnRequestedRows()
    {
        CreateFixture();
        try
        {
            var rows = _sut.DataProvider.From<Ss16Tie>()
                .OrderBy(x => x.Score)
                .OrderBy(x => x.Id)
                .Page(2, 1)
                .Select(x => x.Id)
                .ToList();

            rows.Should().Equal(new[] { 2, 3 }, "offset 1 / fetch next 2 over (score, id) selects the second page");

            // Control cache seam: an ordinary paged query still publishes and reuses its prepared plan,
            // so the refusal above is a property of the rejected shape, not a disabled plan cache.
            var context = (DataContext)_sut.DataProvider;
            context.PurgeQueryCache();
            var first = PrepareOrdinaryPage(context);
            var second = PrepareOrdinaryPage(context);

            second.Should().BeSameAs(first, "ordinary paging must still cache and reuse its prepared plan");
        }
        finally
        {
            DropFixture();
        }
    }

    private static object PrepareOrdinaryPage(DataContext context)
        => context.GetPreparedQueryCommand(
            context.From<Ss16Tie>().OrderBy(x => x.Score).OrderBy(x => x.Id).Page(2, 1).Select(x => x.Id),
            createEnumerator: false,
            storeInCache: true,
            CancellationToken.None);

    /// <summary>Control: a no-offset tied page stays on the TOP path and keeps the whole tie group.</summary>
    [Fact]
    public void TopWithTies_ShouldStillExecute()
    {
        CreateFixture();
        try
        {
            var rows = _sut.DataProvider.From<Ss16Tie>()
                .OrderBy(x => x.Score)
                .Limit(2)
                .WithTies()
                .Select(x => x.Id)
                .ToList();

            rows.OrderBy(x => x).Should().Equal(new[] { 1, 2, 3 }, "top(2) with ties keeps every row tied with the second row (score = 20)");
        }
        finally
        {
            DropFixture();
        }
    }

    [Fact]
    public void NativeQueryableGroupsTheWholeTiedPage()
    {
        CreateFixture();
        try
        {
            var context = _sut.DataProvider;
            var command = context.From<Ss16Tie>().OrderBy(row => row.Score).Limit(2).WithTies()
                .Select(row => new { row.Score, row.Id });
            var expected = context.From(command).GroupBy(row => row.Score)
                .Select(row => new { row.Score, Count = SqlFunctions.Sql.count() }).ToArray();
            expected.Should().BeEquivalentTo(new[] { new { Score = 10, Count = 1 }, new { Score = 20, Count = 2 } });

            var scores = context.From(command).OrderBy(row => row.Score).Select(row => row.Score).ToArray();
            scores.Should().Equal(10, 20, 20);
            command.AsQueryable().Select(row => row.Score).ToQueryCommand().ToArray().Should().Equal(scores);
            command.AsQueryable().OrderByDescending(row => row.Id).ToArray().Select(row => row.Id)
                .Should().Equal(3, 2, 1);

            var tied = command.AsQueryable();
            tied.Skip(2).Take(1).ToQueryCommand().ToArray().Select(row => row.Score).Should().Equal(20);
            tied.Take(2).ToArray().Select(row => row.Score).Should().Equal(10, 20);
            tied.Skip(3).Count().Should().Be(0);
            tied.Count().Should().Be(3);
            tied.First().Score.Should().Be(10);
            tied.Last().Score.Should().Be(20);
            tied.ElementAt(2).Score.Should().Be(20);
            tied.ElementAt(^3).Score.Should().Be(10);
            tied.ElementAtOrDefault(^4).Should().BeNull();
            FluentActions.Invoking(() => tied.SingleOrDefault()).Should().Throw<InvalidOperationException>();
            tied.Take(^2..).Select(row => row.Score).ToQueryCommand().ToArray().Should().Equal(20, 20);
            context.From<Ss16Tie>().OrderBy(row => row.Score).Limit(2).WithTies()
                .Select(row => row.Score).AsQueryable().Take(^2..2).ToArray().Should().Equal(20);

            var page = context.From<Ss16Tie>().AsQueryable().OrderBy(row => row.Id).Skip(1).Take(3);
            page.Take(^2..2).ToQueryCommand().ToArray().Select(row => row.Id).Should().Equal(3);
            page.Select(row => new { Value = -row.Id }).Take(^2..2).Where(row => row.Value < -2)
                .ToQueryCommand().ToArray().Select(row => row.Value).Should().Equal(-3);
            var sqlRows = context.From<Ss16Tie>().AsQueryable();
            var summary = sqlRows.Where(row => row.Id <= 3).OrderBy(row => row.Id).GroupJoin(sqlRows,
                row => new { row.Score, Bucket = row.Id / 4 }, row => new { row.Score, Bucket = row.Id / 4 },
                (row, matches) => matches.LongCount());
            summary.ToArray().Should().Equal(1L, 2L, 2L);
            var namedFallback = new { Id = -1, Score = -2 };
            sqlRows.Where(row => row.Id < 0).Select(row => new { row.Id, row.Score })
                .DefaultIfEmpty(namedFallback).ToQueryCommand().ToArray().Should().Equal(namedFallback);
            var mappedFallback = new Ss16Tie { Id = -1, Score = -2, Label = "fallback" };
            page.Skip(3).DefaultIfEmpty(mappedFallback).ToQueryCommand().ToArray()
                .Select(row => (row.Id, row.Score, row.Label)).Should().Equal((-1, -2, "fallback"));
            page.Reverse().Select(row => row.Id).ToArray().Should().Equal(4, 3, 2);
            page.ElementAt(^2).Id.Should().Be(3);
            page.Select(row => row.Id * 2).Where(value => value != 6)
                .ToQueryCommand().ToArray().Should().Equal(4, 8);
            var hiddenKeyPage = page.Select(row => row.Id * 2);
            hiddenKeyPage.OrderByDescending(value => value).ToQueryCommand().ToArray().Should().Equal(8, 6, 4);
            hiddenKeyPage.Reverse().ToArray().Should().Equal(8, 6, 4);
            hiddenKeyPage.Last().Should().Be(8);

            var unpaged = context.From<Ss16Tie>().Select(row => new { row.Score, row.Id })
                .AsQueryable().OrderBy(row => row.Id).Select(row => row.Score);
            unpaged.Count().Should().Be(6);
            unpaged.Any(score => score == 20).Should().BeTrue();
            unpaged.Min().Should().Be(10);
            unpaged.GroupBy(score => score).Count().Should().Be(5);
            unpaged.GroupBy(score => score, (score, group) => new { Score = score, Count = group.Count() })
                .ToArray().Should().ContainSingle(row => row.Score == 20 && row.Count == 2);

            var grouped = command.AsQueryable().GroupBy(row => row.Score);
            grouped.Select(group => new { Score = group.Key, Count = group.Count() })
                .ToQueryCommand().ToArray().Should().BeEquivalentTo(expected);
            grouped.Count().Should().Be(2);
            grouped.Any(group => group.Count() == 2).Should().BeTrue();

            var composite = command.AsQueryable().GroupBy(row => new { row.Score, Bucket = row.Id / 4 }).ToArray();
            composite.Select(group => group.Key).Should().Equal(new { Score = 10, Bucket = 0 }, new { Score = 20, Bucket = 0 });
            composite[1].Select(row => row.Id).Should().BeEquivalentTo([2, 3]);
        }
        finally
        {
            DropFixture();
        }
    }

    [Fact]
    public void NativeQueryableSelectManyUsesCrossApplyForACorrelatedPage()
    {
        CreateFixture();
        try
        {
            var context = (DataContext)_sut.DataProvider;
            var source = context.From<Ss16Tie>();
            var inner = source.Select(row => new { row.Id }).AsQueryable();
            var query = source.AsQueryable().OrderBy(row => row.Id).Take(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(2),
                    (left, right) => new { left.Id, Match = right.Id });
            var expected = new[]
            {
                new { Id = 1, Match = 6 }, new { Id = 1, Match = 5 },
                new { Id = 2, Match = 6 }, new { Id = 2, Match = 5 },
                new { Id = 3, Match = 6 }, new { Id = 3, Match = 5 },
            };

            var prepared = context.GetPreparedQueryCommand(query.ToQueryCommand(), createEnumerator: false,
                storeInCache: true, CancellationToken.None);
            context.ToList(prepared).Should().Equal(expected);
            context.ToList(prepared).Should().Equal(expected);
            query.Count().Should().Be(expected.Length);

            var projected = source.AsQueryable().OrderBy(row => row.Id).Take(3).SelectMany(
                left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(2)
                    .Select(row => left.Id * 10 + row.Id));
            projected.ToQueryCommand().ToArray().Should().Equal(16, 15, 26, 25, 36, 35);
            projected.Count().Should().Be(expected.Length);

            source.AsQueryable().OrderBy(row => row.Id).Take(3).SelectMany(
                left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => left.Id * 10 + row.Id).Take(3).Skip(1))
                .ToArray().Should().Equal(15, 14, 25, 24, 35, 34);

            source.AsQueryable().OrderBy(row => row.Id)
                .SelectMany(left => inner.Where(row => row.Id == left.Id + 1)
                    .Select(row => (int?)(left.Id * 10 + row.Id)).DefaultIfEmpty())
                .ToArray().Should().Equal(12, 23, 34, 45, 56, null);

            source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id).Take(2).DefaultIfEmpty(),
                    (left, value) => new { left.Id, Match = value })
                .ToArray().Should().Equal(new { Id = 4, Match = 6 }, new { Id = 4, Match = 5 },
                    new { Id = 5, Match = 6 }, new { Id = 6, Match = 0 });

            source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id + left.Id).Take(2).DefaultIfEmpty(),
                    (left, value) => new { left.Id, Match = value + 100 })
                .ToQueryCommand().ToArray().Should().Equal(new { Id = 4, Match = 110 }, new { Id = 4, Match = 109 },
                    new { Id = 5, Match = 111 }, new { Id = 6, Match = 100 });

            source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => row.Id == 6 ? (int?)null : row.Id).Take(2).DefaultIfEmpty(-left.Id))
                .ToQueryCommand().ToArray().Should().Equal(null, 5, null, -6);

            var captured = source.Select(row => new { row.Id, Value = row.Id == 6 ? (int?)null : row.Id }).AsQueryable();
            var capturedDefaults = source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => captured.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(2)
                    .DefaultIfEmpty(new { Id = -left.Id, Value = (int?)(-left.Id) }), (_, match) => match.Value);
            var capturedPlan = context.GetPreparedQueryCommand(capturedDefaults.ToQueryCommand(), createEnumerator: false,
                storeInCache: true, CancellationToken.None);
            context.ToList(capturedPlan).Should().Equal(null, 5, null, -6);

            source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => new { Value = row.Id == 6 ? (int?)null : row.Id }).Take(2).DefaultIfEmpty())
                .ToQueryCommand().ToArray()
                .Should().Equal(new { Value = (int?)null }, new { Value = (int?)5 }, new { Value = (int?)null }, null);

            inner.Where(row => row.Id > 6).OrderBy(row => row.Id).Select(row => new { row.Id })
                .DefaultIfEmpty().Where(row => row == null).Select(row => row == null ? -1 : row.Id)
                .ToQueryCommand().ToArray().Should().Equal(-1);

            var groups = source.AsQueryable().OrderBy(row => row.Id).Take(3)
                .GroupJoin(inner.OrderByDescending(row => row.Id).Take(2),
                    left => left.Id % 3, right => right.Id % 3, (left, matches) => new { left.Id, Matches = matches })
                .ToArray();
            groups.Select(row => row.Id).Should().Equal(1, 2, 3);
            groups[0].Matches.Should().BeEmpty();
            groups[1].Matches.Select(row => row.Id).Should().Equal(5);
            groups[2].Matches.Select(row => row.Id).Should().Equal(6);

            var namedOuter = source.AsQueryable().Select(row => new { row.Id, Key = row.Id % 3 })
                .OrderByDescending(row => row.Id).Take(3);
            var scalarInner = inner.Select(row => row.Id).OrderByDescending(value => value).Take(2);
            var projectedQuery = namedOuter.GroupJoin(scalarInner, row => row.Key, value => value % 3,
                (row, matches) => new { Row = row, Matches = matches });
            var projectedGroups = projectedQuery.ToQueryCommand().ToArray();
            projectedGroups.Select(row => row.Row.Id).Should().Equal(6, 5, 4);
            projectedGroups[0].Matches.Should().Equal(6);
            projectedGroups[1].Matches.Should().Equal(5);
            projectedGroups[2].Matches.Should().BeEmpty();
            var projectedPage = projectedQuery.Where(row => row.Row.Id >= 4).OrderBy(row => row.Row.Id)
                .ThenByDescending(row => row.Row.Key).Skip(1).Take(1).ToArray();
            projectedPage.Should().ContainSingle().Which.Matches.Should().Equal(5);
            projectedQuery.Where(row => row.Matches.Any(value => value == row.Row.Id))
                .ToQueryCommand().ToArray().Select(row => row.Row.Id).Should().Equal(6, 5);
            projectedQuery.Where(row => row.Matches.All(value => value < 6))
                .ToArray().Select(row => row.Row.Id).Should().Equal(5, 4);
            projectedQuery.Where(row => row.Matches.Count() == 1 && row.Matches.LongCount(value => value <= row.Row.Id) == 1L)
                .ToQueryCommand().ToArray().Select(row => row.Row.Id).Should().Equal(6, 5);
            projectedQuery.OrderBy(row => row.Matches.Count())
                .ThenByDescending(row => row.Matches.LongCount(value => value < 6))
                .Take(2).ToQueryCommand().ToArray().Select(row => row.Row.Id).Should().Equal(4, 5);
            projectedQuery.OrderBy(row => row.Matches.Any()).ToArray()
                .Select(row => row.Row.Id).Should().Equal(4, 6, 5);
            namedOuter.GroupJoin(scalarInner.Take(0), row => row.Key, value => value % 3,
                    (row, matches) => new { row.Id, Matches = matches })
                .OrderBy(row => row.Matches.Count()).ToArray()
                .Select(row => row.Id).Should().Equal(6, 5, 4);
            var scalarGroups = source.AsQueryable().Select(row => row.Id).OrderByDescending(id => id).Take(3)
                .GroupJoin(scalarInner, id => id % 3, value => value % 3, (id, matches) => new { Id = id, Matches = matches })
                .Where(row => row.Matches.Any(value => value == row.Id))
                .OrderBy(row => row.Matches.LongCount(value => value < 6)).ToQueryCommand().ToArray();
            scalarGroups.Select(row => row.Id).Should().Equal(6, 5);
            scalarGroups[0].Matches.Should().Equal(6);

            var range = 1..;
            source.AsQueryable().OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(range),
                    (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(45);

            var tail = ^3..^1;
            source.AsQueryable().OrderBy(row => row.Id).Take(2)
                .SelectMany(left => inner.OrderByDescending(row => row.Id).Take(tail).Where(row => row.Id > left.Id),
                    (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(13, 12, 23);

            source.AsQueryable().OrderBy(row => row.Id).Skip(2)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Take(tail).DefaultIfEmpty(), (left, row) => new { left.Id, Match = (int?)row!.Id })
                .ToArray().Should().Equal(
                    new { Id = 3, Match = (int?)6 }, new { Id = 3, Match = (int?)5 },
                    new { Id = 4, Match = (int?)6 }, new { Id = 5, Match = (int?)null },
                    new { Id = 6, Match = (int?)null });

            var openTail = ^2..;
            source.AsQueryable().OrderBy(row => row.Id).Take(2)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(openTail),
                    (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(13, 12, 24, 23);

            var trim = 1..^1;
            source.AsQueryable().OrderBy(row => row.Id).Take(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(trim),
                    (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(15, 14, 13, 25, 24, 35);

            var mixed = ^3..3;
            var mapped = source.AsQueryable();
            mapped.OrderBy(row => row.Id).Take(3)
                .SelectMany(left => mapped.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id).Take(mixed),
                    (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(14, 25, 24, 36, 35, 34);

            mapped.OrderBy(row => row.Id).Take(3)
                .SelectMany(left => mapped.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Skip(1).Take(3).Take(tail).Skip(1).Take(1), (left, row) => left.Id * 10 + row.Id)
                .ToQueryCommand().ToArray().Should().Equal(14, 24);

            mapped.OrderBy(row => row.Id).Take(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Take(4).Take(trim).Skip(1), (left, row) => left.Id * 10 + row.Id)
                .ToArray().Should().Equal(14, 24);

            var second = ^2..2;
            mapped.OrderBy(row => row.Id).Take(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Take(mixed).Take(second), (left, row) => left.Id * 10 + row.Id)
                .ToArray().Should().Equal(14, 25, 24, 35);

            mapped.OrderBy(row => row.Id).Skip(3)
                .SelectMany(left => inner.Where(row => row.Id > left.Id).OrderByDescending(row => row.Id)
                    .Select(row => new { Value = row.Id == 6 ? (int?)null : row.Id }).Take(2)
                    .DefaultIfEmpty(new { Value = (int?)(-left.Id) }), (_, match) => match.Value)
                .ToQueryCommand().ToArray().Should().Equal(null, 5, null, -6);
        }
        finally
        {
            DropFixture();
        }
    }

    /// <summary>
    /// Builds a fresh context with an unopened connection, then runs two attempts of the same request
    /// shape. Both must refuse with the pinned message; the second attempt proves no rejected plan was
    /// stored (a stored plan would be reused instead of re-prepared). Zero commands executed and zero
    /// connection opens prove the refusal is preparation-time.
    /// </summary>
    private void AssertRefusedAtPreparation<TResult>(string because, Func<DataContext, QueryCommand<TResult>> build)
    {
        using var context = (DataContext)Provider.CreateContext();
        var observer = new PreparationObserver();
        context.AddInterceptor((IQueryInterceptor)observer);
        context.AddInterceptor((IConnectionInterceptor)observer);

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            var command = build(context);

            FluentActions.Invoking(() => PrepareThenExpose(context, command))
                .Should().Throw<NotSupportedException>($"{because}, attempt {attempt}, must refuse during preparation")
                .WithMessage("*non-zero OFFSET*")
                .Which.Message.Should().Be(RefusalMessage, "the refusal text is pinned by the acceptance oracle");
        }

        observer.Executing.Should().Be(0, $"{because}: a refused page request must never be executed");
        observer.Opened.Should().Be(0, $"{because}: a refused page request must not open a connection");
        context.GetConnection().State.Should().Be(ConnectionState.Closed, $"{because}: preparation must not touch the server");

        // Store seam: the normalized plan key the refused shape would be stored under must still be absent
        // after both attempts — a stored holder would have been returned instead of re-preparing.
        var probe = build(context);
        var planKey = probe.GetOrCreatePlanKey(null);
        QueryPlanStore.TryGet(context.GetType(), planKey, out var cachedPlan, out _)
            .Should().BeFalse($"{because}: a refused page request must not store a prepared plan");
        cachedPlan.Should().BeNull();
    }

    /// <summary>Counts executions and connection opens on the context that owns a refusal arm.</summary>
    private sealed class PreparationObserver : IQueryInterceptor, IConnectionInterceptor
    {
        private int _executing;
        private int _opened;

        public int Executing => Volatile.Read(ref _executing);

        public int Opened => Volatile.Read(ref _opened);

        public void CommandExecuting(CommandEventData eventData, DbCommand command) => Interlocked.Increment(ref _executing);

        public void ConnectionOpened(ConnectionEventData eventData) => Interlocked.Increment(ref _opened);
    }

    [SqlTable("ss16_ties")]
    public sealed class Ss16Tie
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("score")]
        public int Score { get; set; }

        [Column("label")]
        public string Label { get; set; } = string.Empty;
    }
}
