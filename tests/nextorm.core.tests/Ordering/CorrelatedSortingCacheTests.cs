using System.Reflection;
using FluentAssertions;

namespace NextORM.Core.Tests;

public class CorrelatedSortingCacheTests(InMemoryRepository repository)
{
    public class LegacySelectorCache : DispatchProxy
    {
        public List<string> Operations { get; } = [];
        private readonly Dictionary<ExpressionKey, Delegate> _entries = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name is "TryGetValue" or "set_Item" or "Add")
                Operations.Add(targetMethod.Name);
            return targetMethod.Invoke(_entries, args);
        }
    }

    [Fact]
    public void CorrelatedOrderByRetainsCachePolicyAndReadsTheCurrentCapture()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 3 }, new SimpleEntity { Id = 1 } });
        var cacheProxy = DispatchProxy.Create<IDictionary<ExpressionKey, Delegate>, LegacySelectorCache>();
        var cacheReceipt = (LegacySelectorCache)cacheProxy;
        typeof(InMemoryDataContext).GetField("_sortingSelectorCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(context, cacheProxy);
        var sign = 1;
        var query = source.OrderBy(outer => source.Where(inner => inner.Id == outer.Id)
            .Select(inner => inner.Id * sign).First()).Select(outer => outer.Id);

        Execute("U-cold", false, -1, [3, 2, 1], lookup: false, publish: false);
        Execute("M", true, 1, [1, 2, 3], lookup: true, publish: true);
        Execute("H", true, -1, [3, 2, 1], lookup: true, publish: false);
        Execute("U-warm", false, 1, [1, 2, 3], lookup: false, publish: false);
        Execute("H-after-U", true, -1, [3, 2, 1], lookup: true, publish: false);

        void Execute(string cell, bool cache, int multiplier, int[] expected, bool lookup, bool publish)
        {
            sign = multiplier;
            context.QueryCacheEnabled = cache;
            cacheReceipt.Operations.Clear();
            var observations = new List<QueryIrDiagnostics.Observation>();
            List<int> rows;
            using (QueryIrDiagnostics.Observe(observations.Add))
                rows = query.ToList();
            var lookups = observations.Count(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.PlanLookup);
            var publishes = observations.Count(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.PlanPublish);
            Console.WriteLine($"Correlated sort {cell}: rows=[{string.Join(",", rows)}], lookups={lookups}, publishes={publishes}");
            var stages = observations.Where(eventInfo => eventInfo.Stage is
                QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey or
                QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup or
                QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish or
                QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanBuild or
                QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup or
                QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish or
                QueryIrDiagnostics.Stage.InMemoryOuterDescriptorBuild or
                QueryIrDiagnostics.Stage.InMemoryCorrelatedSortInnerIr or
                QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse).Select(eventInfo => eventInfo.Stage).ToArray();
            Console.WriteLine($"Correlated sort {cell} route: {string.Join(",", stages)}");
            rows.Should().Equal(expected, cell);
            cacheReceipt.Operations.Should().BeEmpty(cell);
            (lookups > 0).Should().Be(lookup, cell);
            (publishes > 0).Should().Be(publish, cell);
            stages.Count(stage => stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey).Should().Be(rows.Count, cell);
            stages.Count(stage => stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse).Should().Be(rows.Count, cell);
            stages.Count(stage => stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortInnerIr).Should().Be(rows.Count, cell);
            if (!cache)
            {
                stages.Should().NotContain(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup, cell);
                stages.Should().NotContain(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish, cell);
                stages.Should().NotContain(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup, cell);
                stages.Should().NotContain(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish, cell);
                stages.Count(stage => stage == QueryIrDiagnostics.Stage.InMemoryOuterDescriptorBuild).Should().Be(1, cell);
                stages.Count(stage => stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanBuild).Should().Be(1, cell);
            }
        }
    }

    [Fact]
    public void ReusedCorrelatedSortBindsNewReceiverAndPositionalArgument()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 3 }, new SimpleEntity { Id = 1 } });
        var a = new SortInput(1);
        var b = new SortInput(-1);
        var first = Build(a);
        var second = Build(b);
        first.ToList(0).Should().Equal(1, 2, 3);

        var stages = new List<QueryIrDiagnostics.Observation>();
        List<int> secondRows;
        using (QueryIrDiagnostics.Observe(stages.Add))
            secondRows = second.ToList(0);
        Console.WriteLine($"Receiver B: rows=[{string.Join(",", secondRows)}]; " +
            string.Join(",", stages.Select(item =>
                $"{item.Stage}:{(ReferenceEquals(item.Command, first) ? "A" : ReferenceEquals(item.Command, second) ? "B" : "other")}")));
        secondRows.Should().Equal(3, 2, 1);
        stages.Should().Contain(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.PlanLookup);
        stages.Should().NotContain(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        stages.Should().NotContain(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish,
            "a structural hit's temporary receiver graph must not escape into the context-wide inner cache");
        stages.Should().NotContain(eventInfo => eventInfo.Stage == QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup
            || eventInfo.Stage == QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish);
        second.ToList(1).Should().Equal(3, 2);
        first.ToList(1).Should().Equal(2, 3);

        QueryCommand<int> Build(SortInput input)
            => source.Where(outer => outer.Id > SqlFunctions.Parameter<int>(0))
                .OrderBy(outer => source.Where(inner => inner.Id == outer.Id)
                    .Select(inner => inner.Id * input.Sign).First())
                .Select(outer => outer.Id);
    }

    private sealed record SortInput(int Sign);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CorrelatedSortInterpretsReferenceScalarKeys(bool cache)
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        context.QueryCacheEnabled = cache;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } });
        var inner = context.From<SortLabel>().WithData(new[]
        {
            new SortLabel { Id = 1, Text = "z" },
            new SortLabel { Id = 2, Text = "a" },
        });
        var query = source.OrderBy(row => inner.Where(label => label.Id == row.Id)
            .Select(label => label.Text).First()).Select(row => row.Id);
        var stages = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(stages.Add))
            query.ToList().Should().Equal(2, 1);
        stages.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortInnerIr).Should().Be(2);
    }

    [Fact]
    public void CorrelatedSortRefusesAnAsyncOnlyInnerSourceBeforeEnumeration()
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } });
        var inner = repository.DataProvider.From<SortLabel>().WithAsyncData(new AsyncOnlyLabels());
        var query = source.OrderBy(row => inner.Where(label => label.Id == row.Id)
            .Select(label => label.Text).First()).Select(row => row.Id);
        FluentActions.Invoking(() => query.ToList()).Should().Throw<NotSupportedException>()
            .WithMessage("A correlated subquery over an async source is not supported by the in-memory provider.");
    }

    public sealed class SortLabel
    {
        public int Id { get; set; }
        public string Text { get; set; } = "";
    }

    private sealed class AsyncOnlyLabels : IAsyncEnumerable<SortLabel>
    {
        public IAsyncEnumerator<SortLabel> GetAsyncEnumerator(CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Async-only source must not be enumerated by correlated ORDER BY.");
    }

    [Fact]
    public void CorrelatedSortTreatsAnUnregisteredInnerSourceAsEmpty()
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 } });
        var absent = repository.DataProvider.From<SortLabel>();
        var required = source.OrderBy(row => absent.Where(label => label.Id == row.Id)
            .Select(label => label.Id).First()).Select(row => row.Id);
        var optional = source.OrderBy(row => absent.Where(label => label.Id == row.Id)
            .Select(label => label.Id).FirstOrDefault()).Select(row => row.Id);

        FluentActions.Invoking(() => required.ToList()).Should().Throw<InvalidOperationException>()
            .WithMessage("Sequence contains no elements");
        optional.ToList().Should().Equal(2, 1);
    }

    [Fact]
    public void CorrelatedOrderByUsesTheRowOfADerivedProjection()
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 3 } });
        var projection = source.Select(row => new { row.Id, Match = 10 + row.Id });
        var query = repository.DataProvider.From(projection)
            .OrderBy(row => source.Where(inner => 10 + inner.Id == row.Match).Select(inner => -inner.Id).First())
            .Select(row => row.Id);

        var stages = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(stages.Add))
            query.ToList().Should().Equal(3, 2, 1);
        stages.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey).Should().Be(3);
    }

    [Fact]
    public void DerivedCorrelatedOrderByBypassesSharedCachesOnlyForUncachedCalls()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 3 } });
        var projection = source.Select(row => new { row.Id, Match = 10 + row.Id });
        var sign = -1;
        var query = context.From(projection)
            .OrderBy(row => source.Where(inner => 10 + inner.Id == row.Match).Select(inner => inner.Id * sign).First())
            .Select(row => row.Id);
        var cache = DispatchProxy.Create<IDictionary<ExpressionKey, Delegate>, LegacySelectorCache>();
        var receipt = (LegacySelectorCache)cache;
        typeof(InMemoryDataContext).GetField("_sortingSelectorCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(context, cache);

        Execute("U-cold", false, -1, [3, 2, 1], 0, 0, 1);
        Execute("M", true, 1, [1, 2, 3], 3, 1, 1);
        Execute("H", true, -1, [3, 2, 1], 3, 0, 0);
        Execute("U-warm", false, 1, [1, 2, 3], 0, 0, 1);
        Execute("H-after-U", true, -1, [3, 2, 1], 3, 0, 0);

        void Execute(string cell, bool cacheEnabled, int multiplier, int[] expected, int lookups, int publishes, int builds)
        {
            sign = multiplier;
            context.QueryCacheEnabled = cacheEnabled;
            receipt.Operations.Clear();
            var events = new List<QueryIrDiagnostics.Observation>();
            List<int> rows;
            using (QueryIrDiagnostics.Observe(events.Add))
                rows = query.ToList();
            var stages = events.Select(item => item.Stage).ToArray();
            Console.WriteLine($"Derived {cell}: rows=[{string.Join(",", rows)}], selector=[{string.Join(",", receipt.Operations)}]; {string.Join(",", stages)}");
            rows.Should().Equal(expected, cell);
            receipt.Operations.Should().BeEmpty(cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey).Should().Be(3, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedSortInnerIr).Should().Be(3, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanLookup).Should().Be(lookups, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish).Should().Be(publishes, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanBuild).Should().Be(builds, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorLookup).Should().Be(lookups, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorPublish).Should().Be(publishes, cell);
            Count(QueryIrDiagnostics.Stage.InMemoryOuterDescriptorBuild).Should().Be(cacheEnabled ? 0 : 1, cell);

            int Count(QueryIrDiagnostics.Stage stage) => stages.Count(item => item == stage);
        }
    }

    [Fact]
    public void DerivedCorrelatedOrderByDoesNotReuseTheCacheWinnersReceiver()
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 3 } });
        var projection = source.Select(row => new { row.Id, Match = 10 + row.Id });
        var a = Build(new SortInput(1));
        var b = Build(new SortInput(-1));
        a.ToList().Should().Equal(1, 2, 3);

        var events = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(events.Add))
            b.ToList().Should().Equal(3, 2, 1);
        events.Should().Contain(item => item.Stage == QueryIrDiagnostics.Stage.PlanLookup
            && ReferenceEquals(item.Command, b));
        events.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortKey
            && ReferenceEquals(item.Command, b)).Should().Be(3);
        events.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedSortInnerIr).Should().Be(3);
        events.Should().NotContain(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedPlanPublish);
        events.Should().NotContain(item => item.Stage == QueryIrDiagnostics.Stage.PlanPublish);
        a.ToList().Should().Equal(1, 2, 3);

        QueryCommand<int> Build(SortInput receiver)
            => repository.DataProvider.From(projection)
                .OrderBy(row => source.Where(inner => 10 + inner.Id == row.Match).Select(inner => inner.Id * receiver.Sign).First())
                .Select(row => row.Id);
    }

    [Fact]
    public void CorrelatedOrderByPropagatesAnEmptyScalarFailureWithoutRetry()
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } });
        var query = source.OrderBy(row => source.Where(inner => inner.Id == row.Id + 10)
            .Select(inner => inner.Id).First()).Select(row => row.Id);

        var stages = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(stages.Add))
            FluentActions.Invoking(() => query.ToList()).Should().Throw<InvalidOperationException>()
                .WithMessage("Sequence contains no elements");
        stages.Count(item => item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse).Should().Be(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelledCorrelatedOrderByStreamDoesNotYieldRows(bool cancelBeforeExecution)
    {
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 2 } });
        var query = source.OrderBy(row => source.Where(inner => inner.Id == row.Id)
            .Select(inner => inner.Id).First()).Select(row => row.Id);
        using var tokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        if (cancelBeforeExecution)
            tokenSource.Cancel();
        var scalarUses = 0;
        using var trace = QueryIrDiagnostics.Observe(item =>
        {
            if (item.Stage == QueryIrDiagnostics.Stage.InMemoryCorrelatedScalarUse)
            {
                scalarUses++;
                if (!cancelBeforeExecution)
                    tokenSource.Cancel();
            }
        });
        await using var stream = query.ToAsyncEnumerable(tokenSource.Token)
            .GetAsyncEnumerator(TestContext.Current.CancellationToken);
        if (cancelBeforeExecution)
        {
            await FluentActions.Awaiting(async () => { await stream.MoveNextAsync(); })
                .Should().ThrowAsync<OperationCanceledException>();
            scalarUses.Should().Be(0);
        }
        else
        {
            (await stream.MoveNextAsync()).Should().BeFalse();
            scalarUses.Should().BeGreaterThan(0);
        }
        tokenSource.Token.IsCancellationRequested.Should().BeTrue();
        Console.WriteLine($"Correlated cancellation pre={cancelBeforeExecution}, scalar uses={scalarUses}");
    }

    [Fact]
    public async Task CorrelatedOrderByObservesCancellationOnTheMoveAfterTheFirstSourceRead()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var advances = 0;
        var disposals = 0;
        var source = repository.SimpleEntity;
        source.WithData(ReadOuter());
        var inner = repository.DataProvider.From<SortLabel>().WithData(new[] { new SortLabel { Id = 1 }, new SortLabel { Id = 2 } });
        var query = source.OrderBy(row => inner.Where(other => other.Id == row.Id)
            .Select(other => other.Id).First()).Select(row => row.Id);
        var rows = new List<int>();
        await using (var stream = query.ToAsyncEnumerable(cancellation.Token).GetAsyncEnumerator(TestContext.Current.CancellationToken))
        {
            advances.Should().Be(0);
            while (await stream.MoveNextAsync())
                rows.Add(stream.Current);
        }

        cancellation.Token.IsCancellationRequested.Should().BeTrue();
        rows.Should().Equal(1);
        advances.Should().Be(2);
        disposals.Should().Be(1);

        IEnumerable<SimpleEntity> ReadOuter()
        {
            try
            {
                advances++;
                cancellation.Cancel();
                yield return new SimpleEntity { Id = 2 };
                advances++;
                yield return new SimpleEntity { Id = 1 };
            }
            finally
            {
                disposals++;
            }
        }
    }

    [Fact]
    public void UncachedCorrelatedOrderByDoesNotPublishInnerPlans()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 2 }, new SimpleEntity { Id = 1 } });
        var plans = (System.Collections.IDictionary)typeof(InMemoryDataContext)
            .GetField("_correlatedPlans", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
        var before = plans.Count;
        context.QueryCacheEnabled = false;

        var query = source.OrderBy(outer => source.Where(inner => inner.Id == outer.Id).Select(inner => inner.Id).First())
            .Select(outer => outer.Id);

        query.ToList().Should().Equal(1, 2);
        plans.Count.Should().Be(before, "the correlated inner plan belongs to the uncached sort invocation");
    }

    [Fact]
    public void UncachedCorrelatedOrderByUsesTheCurrentOuterRowWithoutLegacySelectorOperations()
    {
        var context = (InMemoryDataContext)repository.DataProvider;
        var source = repository.SimpleEntity;
        source.WithData(new[] { new SimpleEntity { Id = 1 }, new SimpleEntity { Id = 3 }, new SimpleEntity { Id = 2 } });
        var cache = DispatchProxy.Create<IDictionary<ExpressionKey, Delegate>, LegacySelectorCache>();
        var receipt = (LegacySelectorCache)cache;
        typeof(InMemoryDataContext).GetField("_sortingSelectorCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(context, cache);

        context.QueryCacheEnabled = false;
        var query = source.OrderBy(outer => source.Where(inner => inner.Id == outer.Id).Select(inner => -inner.Id).First())
            .Select(outer => new { outer.Id });

        query.ToList().Select(row => row.Id).Should().Equal(3, 2, 1);
        receipt.Operations.Should().BeEmpty("uncached IR sorting must not consult or publish legacy selectors");
    }
}
