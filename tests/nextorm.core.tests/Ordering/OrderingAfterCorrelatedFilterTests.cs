using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

public class OrderingAfterCorrelatedFilterTests(InMemoryRepository repository)
{
    [Fact]
    public void UncachedOrdinaryDescendingOrderAfterCorrelatedFilterReturnsSortedRows()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        context.QueryCacheEnabled = false;
        var source = repository.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 3 },
        });

        var rows = source.Where(row => row.Id == source.Where(other => other.Id == row.Id)
                .Select(other => other.Id).First())
            .OrderByDescending(row => row.Id)
            .Select(row => row.Id)
            .ToList();

        rows.Should().Equal(3, 2, 1);
    }

    [Fact]
    public void SortingAfterCorrelatedFilterUsesCurrentCaptureAndInvocationCachePolicy()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 3 },
        });
        var proxy = DispatchProxy.Create<IDictionary<ExpressionKey, Delegate>, CorrelatedSortingCacheTests.LegacySelectorCache>();
        var selector = (CorrelatedSortingCacheTests.LegacySelectorCache)proxy;
        typeof(InMemoryDataContext).GetField("_sortingSelectorCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(context, proxy);
        var maximum = 3;
        var query = source.Where(row => row.Id == source.Where(other => other.Id == row.Id && other.Id <= maximum)
                .Select(other => other.Id).FirstOrDefault())
            .OrderByDescending(row => row.Id)
            .Select(row => row.Id);

        Execute("U-cold", false, 2, [2, 1], 0, 0);
        Execute("M", true, 3, [3, 2, 1], 1, 1);
        Execute("H", true, 2, [2, 1], 1, 0);
        Execute("U-warm", false, 3, [3, 2, 1], 0, 0);
        Execute("H-after-U", true, 2, [2, 1], 1, 0);

        void Execute(string cell, bool cache, int limit, int[] expected, int lookup, int publish)
        {
            maximum = limit;
            context.QueryCacheEnabled = cache;
            selector.Operations.Clear();
            var events = new List<QueryIrDiagnostics.Observation>();
            List<int> rows;
            using (QueryIrDiagnostics.Observe(events.Add))
                rows = query.ToList();
            var stages = events.Select(item => item.Stage).ToArray();
            Console.WriteLine($"Mixed-order {cell}: rows=[{string.Join(",", rows)}]; selector=[{string.Join(",", selector.Operations)}]; stages=[{string.Join(",", stages)}]");

            rows.Should().Equal(expected, cell);
            selector.Operations.Should().BeEmpty(cell);
            Count(QueryIrDiagnostics.Stage.InMemoryIndependentSortIrKey).Should().Be(3, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse).Should().Be(3, cell);
            Count(QueryIrDiagnostics.Stage.PlanLookup).Should().Be(lookup, cell);
            Count(QueryIrDiagnostics.Stage.PlanPublish).Should().Be(publish, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup).Should().Be(cache ? 3 : 0, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish).Should().Be(publish, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup).Should().Be(cache ? 3 : 0, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish).Should().Be(publish, cell);

            int Count(QueryIrDiagnostics.Stage stage) => stages.Count(item => item == stage);
        }
    }

    [Fact]
    public void MixedOrderingHitUsesCurrentReceiverAndPositionalInputWithoutReorderingGetters()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 3 },
        });
        var a = new Limits(2, 1);
        var b = new Limits(3, 2);
        var first = Build(a, OrderDirection.Desc);
        var second = Build(b, OrderDirection.Desc);
        first.ToList(1).Should().Equal(2, 1);
        a.Reads.Should().Equal("max", "max", "min", "max", "min");
        a.Reads.Clear();

        var trace = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(trace.Add))
            second.ToList(2).Should().Equal(3, 2);
        trace.Should().Contain(item => item.Stage == QueryIrDiagnostics.Stage.PlanLookup
            && ReferenceEquals(item.Command, second));
        trace.Should().NotContain(item => item.Stage == QueryIrDiagnostics.Stage.PlanPublish
            || item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish);
        trace.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryIndependentSortIrKey
            && ReferenceEquals(item.Command, second)).Should().Be(3);
        b.Reads.Should().Equal("max", "min", "max", "min");
        a.Reads.Should().BeEmpty("the structural hit must never consult the cache winner's receiver");

        first.ToList(2).Should().Equal(2);
        a.Reads.Should().Equal("max", "max", "min");

        trace.Clear();
        var ascending = Build(b, OrderDirection.Asc);
        using (QueryIrDiagnostics.Observe(trace.Add))
            ascending.ToList(2).Should().Equal(2, 3);
        trace.Should().Contain(item => item.Stage == QueryIrDiagnostics.Stage.PlanPublish
            && ReferenceEquals(item.Command, ascending), "a different sort direction is a distinct plan");

        QueryCommand<int> Build(Limits limits, OrderDirection direction)
            => source.Where(row => row.Id >= SqlFunctions.Parameter<int>(0)
                && row.Id == source.Where(other => other.Id == row.Id
                    && other.Id <= limits.Maximum && other.Id >= limits.Minimum)
                    .Select(other => other.Id).FirstOrDefault())
                .OrderBy(row => row.Id, direction)
                .Select(row => row.Id);
    }

    private sealed class Limits(int maximum, int minimum)
    {
        public List<string> Reads { get; } = [];
        public int Maximum { get { Reads.Add("max"); return maximum; } }
        public int Minimum { get { Reads.Add("min"); return minimum; } }
    }
}
