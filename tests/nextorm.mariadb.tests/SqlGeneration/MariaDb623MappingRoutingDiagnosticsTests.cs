using System.Globalization;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.MariaDb.Tests;

/// <summary>
/// #623 unit lane for the MariaDB pairs that are observable without a server:
/// <c>DMP-002-MARIADB</c> (renamed source field), <c>DRT-002-MARIADB</c>
/// (<c>WithShardKey</c> SQL generation) and <c>DOB-004-MARIADB</c>
/// (<c>IQueryPreparationInterceptor</c> contract over the placeholder context).
/// </summary>
public sealed class MariaDb623MappingRoutingDiagnosticsTests
{
    private const string PlaceholderConnectionString =
        "Server=localhost;Port=3306;Database=nextorm;User ID=nextorm;Password=nextorm";

    // DMP-002-MARIADB: IComplexEntity.String is renamed to the physical column
    // `somestring` in Support/Entities.cs; the renamed name, not the CLR property
    // name, must be what MariaDB SQL generation renders in both predicate and projection.
    [Fact]
    public void Dmp002_RenamedSourceField_ShouldRenderPhysicalColumnInPredicateAndProjection()
    {
        using var ctx = MariaDbTestContext.Create();

        var query = ctx.From<IComplexEntity>()
            .Where(x => x.String == "renamed")
            .Select(x => x.String);
        var prepared = BoundQueryInvocation<string?>.GetPlan(ctx.GetPreparedQueryCommand(
            query, false, true, CancellationToken.None))!;
        var sql = prepared.DbCommand.CommandText;

        sql.Should().Contain("somestring");
        sql.Should().Contain("complex_entity");
    }

    // DRT-002-MARIADB: WithShardKey selects the bucket table for MariaDB, mirroring
    // the cross-dialect theory in the PostgreSQL tests (new MariaDB-only unit test;
    // the existing theory is unchanged).
    [Theory]
    [InlineData("east")]
    [InlineData("west")]
    public void Drt002_WithShardKey_ShouldRenderTheShardTableForMariaDb(string desiredShard)
    {
        var topology = CreateTopology();
        var (tenant, bucket) = FindTenant(topology, desiredShard);
        using var context = new MariaDbDataContext(new DataContextBuilder()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", PlaceholderConnectionString)));

        var query = context.From<MariaDb623ShardedRow>().WithShardKey(tenant).Select(row => row.Id);
        var prepared = BoundQueryInvocation<int>.GetPlan(context.GetPreparedQueryCommand(
            query, false, true, CancellationToken.None))!;

        prepared.DbCommand.CommandText.Should().Contain($"ShardedRow_{bucket}");
    }

    private sealed class TimedPreparationReceiver : IQueryPreparationInterceptor
    {
        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.Result;

        public List<QueryPreparationObservation> Observations { get; } = [];

        public void OnPreparation(in QueryPreparationObservation observation) => Observations.Add(observation);
    }

    private sealed class FaultingPreparationReceiver : IQueryPreparationInterceptor
    {
        public void OnPreparation(in QueryPreparationObservation observation)
            => throw new InvalidOperationException("Preparation receiver failed.");
    }

    // DOB-004-MARIADB: the preparation-interceptor contract on a MariaDB context —
    // one timed logical miss, publication observed, a faulting subscriber isolated.
    // Planning alone (GetPreparedQueryCommand) is the observable surface, so the
    // placeholder connection string is enough and no server is touched.
    [Fact]
    public void Dob004_PreparationInterceptor_ShouldObserveTimedMissAndIsolateFaultingSubscriber()
    {
        var receiver = new TimedPreparationReceiver();
        using var ctx = new MariaDbDataContext(PlaceholderConnectionString, new DataContextBuilder()
            .AddPreparationInterceptor(new FaultingPreparationReceiver())
            .AddPreparationInterceptor(receiver));
        ctx.PurgeQueryCache();

        var query = ctx.From<ISimpleEntity>().Select(x => x.Id);
        _ = ctx.GetPreparedQueryCommand(query, false, true, CancellationToken.None);

        var results = receiver.Observations.Where(x => x.Event == QueryPreparationEvents.Result);
        results.Should().ContainSingle().Which.Outcome.Should().Be(QueryPreparationOutcome.Miss);
        receiver.Observations[^1].Elapsed.Should().NotBeNull();
        receiver.Observations.Should().Contain(x => x.Event == QueryPreparationEvents.Publication);
        receiver.Observations.Where(x => x.Event != QueryPreparationEvents.Result)
            .Should().OnlyContain(x => x.Elapsed == null);
    }

    private static ShardTopology CreateTopology()
    {
        var topology = new ShardTopology(4096, BucketPlacementMode.TableSuffix);
        topology.AddShard("east", "Server=east");
        topology.AddShard("west", "Server=west");
        return topology;
    }

    private static (string Tenant, int Bucket) FindTenant(ShardTopology topology, string desiredShard)
    {
        var router = new ShardRouter(topology);
        for (var index = 0; index < 10_000; index++)
        {
            var tenant = $"tenant-{index}";
            var bucket = int.Parse(
                router.ResolveShard(typeof(MariaDb623ShardedRow), [tenant]).Key!,
                CultureInfo.InvariantCulture);
            if (router.GetShard(bucket) == desiredShard)
                return (tenant, bucket);
        }

        throw new InvalidOperationException($"No tenant mapped to shard '{desiredShard}'.");
    }

    [ShardKey(nameof(Tenant))]
    private sealed class MariaDb623ShardedRow
    {
        public int Id { get; set; }

        public string Tenant { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;
    }
}
