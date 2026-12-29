using FluentAssertions;

namespace NextORM.Core.Tests;

public class UncachedCorrelatedRowPathTests
{
    [Fact]
    public async Task AsyncOuterRowsBypassSharedCachesForFilterAndProjection()
    {
        using var context = new InMemoryDataContext { QueryCacheEnabled = false };
        var outer = context.From<OuterRow>().WithAsyncData(ReadRows());
        var inner = context.From<InnerRow>().WithData(new[] { new InnerRow { Id = 1 }, new InnerRow { Id = 3 } });
        var query = outer
            .Where(row => inner.Where(item => item.Id == row.Id).Any())
            .Select(row => inner.Where(item => item.Id == row.Id).Select(item => item.Id).First());

        var events = new List<QueryIrDiagnostics.Observation>();
        int[] rows;
        using (QueryIrDiagnostics.Observe(events.Add))
            rows = await query.ToArrayAsync();

        rows.Should().Equal(1, 3);
        events.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse).Should().Be(2);
        events.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanBuild).Should().Be(2);
        events.Should().NotContain(item => item.Stage == QueryIrDiagnostics.Stage.PlanLookup
            || item.Stage == QueryIrDiagnostics.Stage.PlanPublish
            || item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup
            || item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish
            || item.Stage == QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup
            || item.Stage == QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish);
    }

    private static async IAsyncEnumerable<OuterRow> ReadRows()
    {
        await Task.Yield();
        yield return new OuterRow { Id = 2 };
        yield return new OuterRow { Id = 1 };
        yield return new OuterRow { Id = 3 };
    }

    private sealed class OuterRow
    {
        public int Id { get; init; }
    }

    private sealed class InnerRow
    {
        public int Id { get; init; }
    }
}
