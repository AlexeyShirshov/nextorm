using FluentAssertions;
using NextORM.Core;

namespace NextORM.Integration.Tests;

/// <summary>
/// #554 corrective RC-1: the live SQL Server publication trio, named per log —
/// ordinary miss publishes (Set), the repeat hits without a second publication,
/// and an uncached call (storeInCache:false / Cache=false) publishes nothing,
/// each with a positive control in the same batch.
/// </summary>
[Collection("T201 cached preparation parity")]
public sealed class SqlServerPublishAdmission554Tests : ProviderTestSuite
{
    protected override ITestProvider Provider => SqlServerTestProvider.Instance;

    private static int LookupCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanLookup && ReferenceEquals(e.Command, command));

    private static int PublishCount(List<QueryIrDiagnostics.Observation> events, QueryCommand command)
        => events.Count(e => e.Stage == QueryIrDiagnostics.Stage.PlanPublish && ReferenceEquals(e.Command, command));

    private static void Observed(string fact) => Console.Out.WriteLine($"OBSERVED {fact}");

    [Fact]
    public void PublishTrio_MissPublishes_RepeatHits_UncachedStoreFalseDoesNotPublish()
    {
        var ctx = (DataContext)_sut.DataProvider;
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var miss = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554101).Select(x => x.Id);
        var hit = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554101).Select(x => x.Id);
        var uncached = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554102).Select(x => x.Id);
        var control = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554103).Select(x => x.Id);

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
        PublishCount(events, uncached).Should().Be(0, "storeInCache:false publishes nothing");
        LookupCount(events, control).Should().Be(1, "positive control after the uncached call still searches");
        PublishCount(events, control).Should().Be(1, "positive control: the subscriber is live and the per-call disable did not leak");
        uncached.Cache.Should().BeTrue("the per-call storeInCache:false must not mutate the sticky Cache flag");
        Observed($"sqlserver-trio missLookup={LookupCount(events, miss)} missPublish={PublishCount(events, miss)} hitLookup={LookupCount(events, hit)} hitPublish={PublishCount(events, hit)} uncachedLookup={LookupCount(events, uncached)} uncachedPublish={PublishCount(events, uncached)} controlLookup={LookupCount(events, control)} controlPublish={PublishCount(events, control)} cacheAfter={uncached.Cache}");
    }

    [Fact]
    public void CacheFalse_NoPublish_PositiveControlPublishes()
    {
        var ctx = (DataContext)_sut.DataProvider;
        var token = TestContext.Current.CancellationToken;
        ctx.PurgeQueryCache();

        var uncached = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554201).Select(x => x.Id);
        uncached.Cache = false;
        var control = (QueryCommand<int>)ctx.From<ISimpleEntity>().Where(x => x.Id > 554202).Select(x => x.Id);

        var events = new List<QueryIrDiagnostics.Observation>();
        using (QueryIrDiagnostics.Observe(events.Add))
        {
            _ = ctx.GetPreparedQueryCommand(uncached, false, true, token);
            _ = ctx.GetPreparedQueryCommand(control, false, true, token);
        }

        PublishCount(events, uncached).Should().Be(0, "Cache=false publishes nothing");
        PublishCount(events, control).Should().Be(1, "positive control: an ordinary call publishes in the same batch");
        Observed($"sqlserver-cachefalse publish={PublishCount(events, uncached)} controlPublish={PublishCount(events, control)} cacheAfter={uncached.Cache}");
    }
}
