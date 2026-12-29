using FluentAssertions;

namespace NextORM.Core.Tests;

public class CorrelatedSubqueryCacheTests(InMemoryRepository repository)
{
    [Fact]
    public void UncachedCorrelatedProjectionBypassesBothSubordinateCaches()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 3 },
        });
        Func<List<int>> Build()
        {
            var query = source.Select(row => source.Where(other => other.Id == row.Id)
                .Select(other => other.Id).First());
            return () => query.ToList();
        }

        var cold = Observe("U-cold", false, Build());
        var cached = Build();
        var miss = Observe("M", true, cached);
        var hit = Observe("H", true, cached);
        var warm = Observe("U-warm", false, Build());

        miss.RootPublish.Should().BePositive();
        miss.PlanPublish.Should().BePositive();
        miss.DescriptorPublish.Should().BePositive();
        hit.RootLookup.Should().BePositive();
        hit.PlanLookup.Should().BePositive();
        hit.DescriptorLookup.Should().BePositive();
        (hit.RootPublish, hit.PlanPublish, hit.DescriptorPublish).Should().Be((0, 0, 0));

        var empty = new CacheOperations(0, 0, 0, 0, 0, 0);
        new[] { cold, warm }.Should().Equal([empty, empty], "U must bypass root and subordinate caches");

        CacheOperations Observe(string mode, bool cache, Func<List<int>> execute)
        {
            context.QueryCacheEnabled = cache;
            var events = new List<QueryIrDiagnostics.Observation>();
            List<int> rows;
            using (QueryIrDiagnostics.Observe(events.Add))
                rows = execute();
            var operations = new CacheOperations(
                Count(QueryIrDiagnostics.Stage.PlanLookup),
                Count(QueryIrDiagnostics.Stage.PlanPublish),
                Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup),
                Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish),
                Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup),
                Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish));
            var uses = Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse);
            Console.WriteLine($"{mode}: rows=[{string.Join(",", rows)}], correlated uses={uses}, {operations}");
            rows.Should().BeEquivalentTo(new[] { 1, 2, 3 }, mode);
            uses.Should().Be(3, mode);
            return operations;

            int Count(QueryIrDiagnostics.Stage stage) => events.Count(item => item.Stage == stage);
        }
    }

    private readonly record struct CacheOperations(int RootLookup, int RootPublish, int PlanLookup, int PlanPublish,
        int DescriptorLookup, int DescriptorPublish);
}
