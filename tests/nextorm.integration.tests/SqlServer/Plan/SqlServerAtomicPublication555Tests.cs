using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// #555 B2 RC-1: the live SQL Server publication trio, named per log —
/// ordinary miss publishes (SQLS-MISS), the repeat hits without a second
/// publication (SQLS-HIT), and a per-call uncached call publishes nothing
/// with the sticky Cache flag intact plus a positive control (SQLS-UNCACHED).
/// </summary>
[Collection("T201 cached preparation parity")]
public sealed class SqlServerAtomicPublication555Tests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    private static int LookupCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, command));

    private static int PublishCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish && ReferenceEquals(e.Command, command));

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    [Fact]
    public void PublicationTrio_MissPublishes_RepeatHits_UncachedStoreFalseDoesNotPublish()
    {
        var ctx = (DataContext)_sut.DataProvider;
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var miss = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 555101).Select(x => x.Id);
        var hit = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 555101).Select(x => x.Id);
        var uncached = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 555102).Select(x => x.Id);
        var control = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 555103).Select(x => x.Id);

        var events = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(events.Add))
        {
            _ = ctx.GetPreparedQueryCommand(miss, false, true, token);
            _ = ctx.GetPreparedQueryCommand(hit, false, true, token);
            _ = ctx.GetPreparedQueryCommand(uncached, false, false, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        LookupCount(events, miss).Should().Be(1, "the first preparation searches and misses");
        PublishCount(events, miss).Should().Be(1, "an ordinary miss publishes its plan (Set)");
        LookupCount(events, hit).Should().Be(1, "the repeat searches again");
        PublishCount(events, hit).Should().Be(0, "the repeat hits: no second publication");
        LookupCount(events, uncached).Should().Be(0, "storeInCache:false performs no search");
        PublishCount(events, uncached).Should().Be(0, "storeInCache:false publishes nothing");
        LookupCount(events, control).Should().Be(1, "positive control after the uncached call still searches");
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live and the per-call disable did not leak");
        uncached.Cache.Should().BeTrue("the per-call storeInCache:false must not mutate the sticky Cache flag");
        Observed($"sqls-miss lookup={LookupCount(events, miss)} publish={PublishCount(events, miss)}");
        Observed($"sqls-hit lookup={LookupCount(events, hit)} publish={PublishCount(events, hit)}");
        Observed($"sqls-uncached lookup={LookupCount(events, uncached)} publish={PublishCount(events, uncached)} cacheAfter={uncached.Cache} controlLookup={LookupCount(events, control)} controlPublish={PublishCount(events, control)}");
    }
}
