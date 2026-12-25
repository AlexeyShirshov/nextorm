using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Extensions;
using Order = NextORM.Core.Tests.WebProvider.WebContextTests.Order;

namespace NextORM.Core.Tests.WebProvider;

/// <summary>
/// Issue #633: <c>SelectGroup</c> / <c>SelectGroupHaving</c> over the OData provider. The inferred
/// grouping must lower to the same <c>$apply</c> groupby/aggregate/filter pipeline the explicit
/// <c>GroupBy</c> path uses, with the service doing the grouping; non-translatable shapes must fail
/// before any HTTP request for that invocation instead of grouping detail rows locally.
/// </summary>
public sealed class SelectGroupODataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SelectGroupUsesServerGroupingAndMaterializesGroupedRows()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();

        var rows = await context.From<Order>().Where(order => order.Key > 1)
            .SelectGroup(order => new { order.Title, Total = SqlFunctions.Sql.sum(order.Total) })
            .ToListAsync(TestContext.Current.CancellationToken);

        rows.Select(row => (row.Title, row.Total)).Should().BeEquivalentTo(new[]
        {
            ("blue", 20m), ("red apple green", 30m), ("orange", 40m)
        });
        SingleApply(service).Should()
            .Be("filter((Id gt 1))/groupby((Text),aggregate(Amount with sum as NextormAggregate0))");
    }

    [Fact]
    public async Task SelectGroupHavingFiltersGroupsAfterGrouping()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();

        var rows = await context.From<Order>()
            .SelectGroupHaving(
                order => new { order.Title, Total = SqlFunctions.Sql.sum(order.Total) },
                row => row.Total > 15m)
            .ToListAsync(TestContext.Current.CancellationToken);

        // Only qualifying groups materialize: the "red apple" group sums to 10 and is filtered out
        // after grouping, never by dropping its detail row before the groupby.
        rows.Select(row => (row.Title, row.Total)).Should().BeEquivalentTo(new[]
        {
            ("blue", 20m), ("red apple green", 30m), ("orange", 40m)
        });
        var apply = SingleApply(service);
        apply.Should().Be(
            "groupby((Text),aggregate(Amount with sum as NextormAggregate0))/filter((NextormAggregate0 gt 15))");
        apply.IndexOf("/filter(", StringComparison.Ordinal)
            .Should().BeGreaterThan(apply.IndexOf("groupby(", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SelectGroupGlobalAggregateUsesApplyWithoutGroupBy()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();

        var rows = await context.From<Order>()
            .SelectGroup(order => new { Total = SqlFunctions.Sql.sum(order.Total) })
            .ToListAsync(TestContext.Current.CancellationToken);

        rows.Select(row => row.Total).Should().Equal(100m);
        SingleApply(service).Should().Be("aggregate(Amount with sum as NextormAggregate0)");
    }

    [Fact]
    public async Task SelectGroupNonMappedKeyFailsBeforeAnyHttpRequest()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var query = context.From<GhostOrder>()
            .SelectGroup(order => new { order.Ghost, Total = SqlFunctions.Sql.sum(order.Total) });

        var act = () => query.ToListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<NotSupportedException>()).Which.Message
            .Should().Contain("not a mapped OData property");
        service.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectGroupUnsupportedAggregateFailsBeforeAnyHttpRequest()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var query = context.From<Order>()
            .SelectGroup(order => new { order.Title, Spread = SqlFunctions.Sql.stdev(order.Total) });

        var act = () => query.ToListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<NotSupportedException>()).Which.Message
            .Should().Contain("does not support the requested query shape");
        service.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectGroupHavingInvalidConditionFailsBeforeAnyHttpRequest()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var query = context.From<Order>()
            .SelectGroupHaving(
                order => new HavingRow { Title = order.Title, Total = SqlFunctions.Sql.sum(order.Total) },
                row => row.Extra > 0);

        var act = () => query.ToListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<QueryPreparationException>()).Which.Message
            .Should().Contain("not part of the projection");
        service.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task SelectGroupConstantProjectionFailsBeforeAnyHttpRequest()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var query = context.From<Order>().SelectGroup(order => new { Value = 1 });

        var act = () => query.ToListAsync(TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<NotSupportedException>()).Which.Message
            .Should().Contain("does not support the requested query shape");
        service.Reads.Should().BeEmpty();
    }

    private static string SingleApply(ODataService service)
    {
        var read = service.Reads.Should().ContainSingle().Which;
        read.Method.Should().Be("GET");
        read.Path.Should().Be("/odata/Orders");
        return read.Options["$apply"].Single()!;
    }

    private sealed class HavingRow
    {
        public string Title { get; set; } = "";
        public decimal Total { get; set; }
        public int Extra { get; set; }
    }

    [Table("Orders")]
    private sealed class GhostOrder
    {
        [Column("Id")] public int Key { get; set; }
        [Column("Text")] public string Title { get; set; } = "";
        [Column("Amount")] public decimal Total { get; set; }

        // Get-only scalar: not a mapped OData property, so it can never become a $apply key.
        public string Ghost => Title;
    }
}
