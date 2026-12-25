using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// Construction contract for the supported public libSQL entries (issue #629, 629-S2-ENTRY /
/// 629-A2). These tests open no connection: a fake remote endpoint is enough because construction
/// never touches the network. The supported builder-only entry is the parameterless
/// <c>UseLibSql()</c>; the string entry keeps its exact previous behavior (including the
/// builder-alone gate when routing or sharding is configured, replica options or not), and
/// replica options on the builder-only entry are refused by name.
/// </summary>
public sealed class LibSqlRoutingConstructionTests
{
    private const string DirectA = "Data Source=http://127.0.0.1:19001";
    private const string DirectB = "Data Source=http://127.0.0.1:19002";
    private const string ReplicaA = "Data Source=http://127.0.0.1:19001;Replica Path=libsql-routing-construction.db;Sync Interval=0";

    [Fact]
    public void BuilderOnly_WithoutRouting_ShouldRefuseByName()
    {
        var builder = new DataContextBuilder().UseLibSql();

        FluentActions.Invoking(() => builder.CreateDataContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*builder-only libSQL context requires routing*UseLibSql(connectionString)*");
    }

    [Fact]
    public void BuilderOnly_WithRoutingAndDefault_ShouldConstructDirectContext()
    {
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));

        using var context = (LibSqlDataContext)builder.CreateDataContext();

        context.ConnectionString.Should().Be(DirectA);
    }

    [Fact]
    public void BuilderOnly_WithShardingAndDefault_ShouldConstructDirectContext()
    {
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("server-a", DirectA);
        topology.AddShard("server-b", DirectB);
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));

        using var context = builder.CreateDataContext();

        context.Should().BeOfType<LibSqlDataContext>();
    }

    [Fact]
    public void StringEntry_UnroutedDirect_ShouldKeepConstructing()
    {
        var builder = new DataContextBuilder().UseLibSql(DirectA);

        using var context = (LibSqlDataContext)builder.CreateDataContext();

        context.ConnectionString.Should().Be(DirectA);
    }

    [Fact]
    public void StringEntry_UnroutedReplica_ShouldKeepConstructing()
    {
        var builder = new DataContextBuilder().UseLibSql(ReplicaA);

        using var context = builder.CreateDataContext();

        context.Should().BeOfType<LibSqlDataContext>();
    }

    [Fact]
    public void StringEntry_WithRouting_ShouldKeepBuilderAloneGateForDirectString()
    {
        var builder = new DataContextBuilder()
            .UseLibSql(DirectA)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));

        FluentActions.Invoking(() => builder.CreateDataContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*created from the builder alone*UseDefaultTopology instead*");
    }

    // String entry keeps its exact pre-routing behavior (defect
    // 629-LIBSQL-STRING-ENTRY-REPLICA-DIAGNOSTIC): with routing configured the base
    // builder-alone gate throws before any replica validation, replica options or not.
    // The named replica refusal applies only to the builder-only entry below.
    [Fact]
    public void StringEntry_WithRoutingAndReplica_KeepsBuilderAloneGate()
    {
        var builder = new DataContextBuilder()
            .UseLibSql(ReplicaA)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));

        FluentActions.Invoking(() => builder.CreateDataContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*created from the builder alone*UseDefaultTopology instead*");
    }

    [Fact]
    public void ReplicaRouting_TopologyHostWithReplicaPath_ShouldBeRefusedAtConstruction()
    {
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseDataRouting(routing => routing.UseDefaultTopology("main", ReplicaA));

        FluentActions.Invoking(() => builder.CreateDataContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*libSQL replica routing is not supported in routed or sharded contexts*");
    }

    [Fact]
    public void ReplicaRouting_ShardWithReplicaPath_ShouldBeRefusedAtConstruction()
    {
        var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
        topology.AddShard("server-a", ReplicaA);
        topology.AddShard("server-b", DirectB);
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseSharding(topology)
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));

        FluentActions.Invoking(() => builder.CreateDataContext())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*libSQL replica routing is not supported in routed or sharded contexts*");
    }

    [Fact]
    public void ReplicaRouting_CustomTopologyHostWithReplicaPath_ShouldBeRefusedBeforeSql()
    {
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseDataRouting(routing => routing
                .AddTopology(new FixedTopology("main", ReplicaA))
                .UseDefaultTopology("main"));

        using var context = (LibSqlDataContext)builder.CreateDataContext();

        FluentActions.Invoking(() => context.EnsureConnectionOpen())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*libSQL replica routing is not supported in routed or sharded contexts*");
    }

    [Fact]
    public async Task ReplicaRouting_SyncOnRoutedDirectContext_ShouldBeRefusedByName()
    {
        var builder = new DataContextBuilder()
            .UseLibSql()
            .UseDataRouting(routing => routing.UseDefaultTopology("main", DirectA));
        using var context = (LibSqlDataContext)builder.CreateDataContext();

        await FluentActions.Awaiting(() => context.Sync())
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*libSQL replica routing is not supported*");
    }

    private sealed class FixedTopology(string name, string connectionString) : IHostTopology
    {
        public string Name { get; } = name;

        public bool TryGetHost(in TopologyContext context, out HostTarget host)
        {
            host = new HostTarget("host-1", connectionString);
            return true;
        }
    }
}
