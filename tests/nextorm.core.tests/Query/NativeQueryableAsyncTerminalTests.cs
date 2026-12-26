using System.Collections;
using System.Linq.Expressions;
using FluentAssertions;
using NextORM.Linq;

namespace NextORM.Core.Tests;

public sealed class NativeQueryableAsyncTerminalTests(InMemoryRepository repository)
{
    [Fact]
    public async Task InMemoryProjectionUsesTheSameNativeTerminals()
    {
        repository.SimpleEntity.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 } });
        var query = repository.SimpleEntity.AsQueryable().OrderBy(row => row.Id).Select(row => row.Id);
        var token = TestContext.Current.CancellationToken;
        (await query.FirstAsync(token)).Should().Be(query.First());
        var syncFailure = FluentActions.Invoking(() => query.LastOrDefault(id => id < 2))
            .Should().Throw<NotSupportedException>().Which;
        Func<Task> asyncLast = () => query.LastOrDefaultAsync(id => id < 2, token);
        (await asyncLast.Should().ThrowAsync<NotSupportedException>()).Which.Message.Should().Be(syncFailure.Message);
        (await query.AnyAsync(id => id > 1, token)).Should().Be(query.Any(id => id > 1));
        (await query.ToListAsync(token)).Should().Equal(1, 2);
    }

    [Fact]
    public async Task ForeignQueryIsRejectedWithoutTouchingProviderExpressionOrEnumerator()
    {
        var foreign = new ForeignQuery();
        var operations = new Func<Task>[]
        {
            () => foreign.AnyAsync(row => row == 1),
            () => foreign.FirstAsync(),
            () => foreign.ToListAsync(),
        };
        foreach (var operation in operations)
            (await operation.Should().ThrowAsync<ArgumentException>()).Which.ParamName.Should().Be("source");
    }

    [Fact]
    public async Task ValidationReportsTheRequiredParameter()
    {
        IQueryable<int> source = new ForeignQuery();
        Func<Task> nullSource = () => NextormQueryableAsyncExtensions.ToListAsync<int>(null!);
        Func<Task> nullPredicate = () => source.AnyAsync((Expression<Func<int, bool>>)null!);
        Func<Task> nullKey = () => source.ToDictionaryAsync<int, int>(null!);

        (await nullSource.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("source");
        (await nullPredicate.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("predicate");
        (await nullKey.Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("keySelector");
    }

    private sealed class ForeignQuery : IQueryable<int>
    {
        public Type ElementType => throw new InvalidOperationException(nameof(ElementType));
        public Expression Expression => throw new InvalidOperationException(nameof(Expression));
        public IQueryProvider Provider => throw new InvalidOperationException(nameof(Provider));
        public IEnumerator<int> GetEnumerator() => throw new InvalidOperationException(nameof(GetEnumerator));
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
