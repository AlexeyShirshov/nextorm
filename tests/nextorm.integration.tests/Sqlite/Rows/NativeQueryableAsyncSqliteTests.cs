using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Core;
using NextORM.Linq;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

[Collection("Sqlite")]
public sealed class NativeQueryableAsyncSqliteTests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqliteTestProvider.Instance;

    private IQueryable<int> OrderedIds() =>
        _sut.SimpleEntity.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);

    [Fact]
    public async Task RepeatedTerminalsOnTheSamePageMatchSyncAndPreserveRows()
    {
        var token = TestContext.Current.CancellationToken;
        var query = OrderedIds().Take(2);
        var expected = OrderedIds().Take(2).ToQueryCommand().ToArray();
        expected.Should().HaveCount(2);
        var first = expected[0];
        var last = expected[1];
        Expression<Func<int, bool>> predicate = id => id == last;
        Expression<Func<int, bool>> outside = id => id > last;

        (await query.FirstAsync(token)).Should().Be(query.First());
        (await query.AnyAsync(token)).Should().Be(query.Any());
        Func<Task> duplicate = () => query.SingleAsync(token);
        Func<Task> duplicateDefault = () => query.SingleOrDefaultAsync(token);
        await duplicate.Should().ThrowAsync<InvalidOperationException>();
        await duplicateDefault.Should().ThrowAsync<InvalidOperationException>();
        (await query.ToListAsync(token)).Should().Equal(expected);

        (await query.FirstOrDefaultAsync(token)).Should().Be(query.FirstOrDefault());
        (await query.LastAsync(token)).Should().Be(query.Last());
        (await query.LastOrDefaultAsync(token)).Should().Be(query.LastOrDefault());
        (await query.AnyAsync(predicate, token)).Should().Be(query.Any(predicate));
        (await query.AnyAsync(outside, token)).Should().BeFalse();
        (await query.FirstAsync(predicate, token)).Should().Be(query.First(predicate));
        (await query.FirstOrDefaultAsync(predicate, token)).Should().Be(query.FirstOrDefault(predicate));
        (await query.SingleAsync(predicate, token)).Should().Be(query.Single(predicate));
        (await query.SingleOrDefaultAsync(predicate, token)).Should().Be(query.SingleOrDefault(predicate));
        (await query.LastAsync(predicate, token)).Should().Be(query.Last(predicate));
        (await query.LastOrDefaultAsync(predicate, token)).Should().Be(query.LastOrDefault(predicate));
        var one = query.Take(1);
        (await one.SingleAsync(token)).Should().Be(first);
        (await one.SingleOrDefaultAsync(token)).Should().Be(first);
        (await query.ToArrayAsync(token)).Should().Equal(expected);
    }

    [Fact]
    public async Task EmptyUnorderedCancelledAndUnsupportedQueriesAreDistinguished()
    {
        var token = TestContext.Current.CancellationToken;
        var root = _sut.SimpleEntity.AsQueryable();
        var empty = root.Take(0);
        (await empty.AnyAsync(token)).Should().BeFalse();
        (await empty.FirstOrDefaultAsync(token)).Should().BeNull();
        (await empty.SingleOrDefaultAsync(token)).Should().BeNull();
        (await empty.LastOrDefaultAsync(token)).Should().BeNull();
        Func<Task> first = () => empty.FirstAsync(token);
        Func<Task> single = () => empty.SingleAsync(token);
        Func<Task> last = () => empty.LastAsync(token);
        Func<Task> unordered = () => root.LastAsync(token);
        await first.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no elements*");
        await single.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no elements*");
        await last.Should().ThrowAsync<InvalidOperationException>().WithMessage("*no elements*");
        await unordered.Should().ThrowAsync<NotSupportedException>().WithMessage("*explicit ordering*");

        var page = OrderedIds().Take(2);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Func<Task> preCancelled = () => page.FirstAsync(cancelled.Token);
        (await preCancelled.Should().ThrowAsync<OperationCanceledException>())
            .Which.CancellationToken.Should().Be(cancelled.Token);
        (await page.ToListAsync(token)).Should().Equal(page.ToQueryCommand().ToArray());
    }

    [Fact]
    public async Task CollectionsHonorComparersAndDictionaryDuplicateKeys()
    {
        var token = TestContext.Current.CancellationToken;
        var query = OrderedIds().Take(2);
        var expected = OrderedIds().Take(2).ToQueryCommand().ToArray();
        (await query.ToHashSetAsync(token)).Should().BeEquivalentTo(expected);
        (await query.ToHashSetAsync(new EqualIds(), token)).Should().ContainSingle().Which.Should().Be(expected[0]);
        (await query.ToDictionaryAsync(id => id, token)).Keys.Should().BeEquivalentTo(expected);
        var dictionary = await query.ToDictionaryAsync(id => $"id{id}", StringComparer.OrdinalIgnoreCase, token);
        dictionary[$"ID{expected[0]}"].Should().Be(expected[0]);
        Func<Task> duplicate = () => query.ToDictionaryAsync(_ => 0, token);
        await duplicate.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task RepeatedCollectionExecutionReusesThePublishedQueryPlan()
    {
        var token = TestContext.Current.CancellationToken;
        var floor = 0;
        var query = _sut.SimpleEntity.AsQueryable().Where(row => row.Id > floor)
            .OrderBy(row => row.Id).Select(row => row.Id);
        var command = query.ToQueryCommand();

        var rows = await query.ToListAsync(token);
        rows.Should().NotBeEmpty();
        var key = command.GetOrCreatePlanKey(null);
        QueryPlanStore.TryGet(typeof(SqliteDataContext), key, out var stored, out _).Should().BeTrue();
        stored.Should().NotBeNull();

        floor = rows[0];
        (await query.ToListAsync(token)).Should().Equal(rows.Skip(1));
        QueryPlanStore.TryGet(typeof(SqliteDataContext), key, out var reused, out _).Should().BeTrue();
        reused.Should().BeSameAs(stored);
    }

    private sealed class EqualIds : IEqualityComparer<int>
    {
        public bool Equals(int x, int y) => true;
        public int GetHashCode(int obj) => 0;
    }
}
