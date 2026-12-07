using FluentAssertions;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class SearchWindowTests
{
    private static readonly SearchRequest Query = new("documents", "*", 0, 0, Scores: false, NoContent: true);
    private static readonly SearchRow Row = new(new byte[] { 1 }, null, new Dictionary<string, object?>());

    [Fact]
    public async Task UnboundedWindowsAdvanceByActualRows()
    {
        var requests = new List<int>();
        ValueTask<SearchPage> Execute(SearchRequest request, CancellationToken token)
        {
            requests.Add(request.Offset);
            return ValueTask.FromResult(new SearchPage(3, [Row]));
        }

        var rows = await SearchWindows.Read(Query, 0, 2, 10, null, Execute, TestContext.Current.CancellationToken);

        rows.Should().HaveCount(3);
        requests.Should().Equal(0, 1, 2);
    }

    [Fact]
    public async Task UnboundedWindowsRefuseServerCapInsteadOfReturningPartialRows()
    {
        var read = async () => await SearchWindows.Read(Query, 0, 2, 1, null,
            (_, _) => ValueTask.FromResult(new SearchPage(2, [Row])), TestContext.Current.CancellationToken);

        await read.Should().ThrowAsync<NotSupportedException>().WithMessage("*server result window*");
    }

    [Fact]
    public async Task NearestWindowClampsToRemainingKAndDoesNotReadBeyondK()
    {
        var requests = new List<SearchRequest>();
        ValueTask<SearchPage> Execute(SearchRequest request, CancellationToken token)
        {
            requests.Add(request);
            return ValueTask.FromResult(new SearchPage(100, [Row]));
        }

        var token = TestContext.Current.CancellationToken;
        var rows = await SearchWindows.Read(Query with { Offset = 2 }, 0, 10, 100, 3, Execute, token);
        var empty = await SearchWindows.Read(Query with { Offset = 3 }, 0, 10, 100, 3, Execute, token);

        rows.Should().ContainSingle();
        empty.Should().BeEmpty();
        requests.Should().ContainSingle().Which.Count.Should().Be(1);
    }
}
