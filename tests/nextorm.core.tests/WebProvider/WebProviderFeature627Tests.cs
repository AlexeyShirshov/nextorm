using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OData;
using NextORM.Core.Repositories;

namespace NextORM.Core.Tests.WebProvider;

/// <summary>
/// #627 OData arm: direct xUnit evidence for the QCC-002, QFN-002, QLN-001,
/// QLN-002, DCX-001 and DCX-002 pairs against the local HTTP OData service.
/// </summary>
public sealed class WebProviderFeature627Tests(ITestOutputHelper output)
{
    [Fact]
    public async Task Qcc002Odata_NullablePropertyCoalesceFilter_IsEvaluatedByTheService()
    {
        await using var service = await ODataService.Start(output, ODataVersion.V401);
        using var context = new DataContextBuilder().UseOData(service.Root, new Version(4, 1)).CreateDataContext();
        var token = TestContext.Current.CancellationToken;

        var titles = await context.From<ODataOrder>()
            .Where(order => (order.Title ?? "orange") == "orange")
            .Select(order => order.Key)
            .ToListAsync(token);
        titles.Should().Equal(4);

        var keys = await context.From<ODataOrder>()
            .Where(order => (order.Total ?? 40m) == 40m)
            .Select(order => order.Key)
            .ToListAsync(token);
        keys.Should().Equal(4);
    }

    [Fact]
    public async Task Qfn002Odata_AvgOnIntegerField_ReturnsAFractionalMean()
    {
        await using var service = await ODataService.Start(output);
        using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();

        var rows = await context.From<ODataOrder>()
            .Select(order => new { Avg = SqlFunctions.Sql.avg(order.Key) })
            .ToListAsync(TestContext.Current.CancellationToken);

        rows.Should().ContainSingle().Which.Avg.Should().Be(2.5d);
        service.Reads.Should().ContainSingle(read => read.Path == "/odata/Orders"
            && (read.Options["$apply"].Single() ?? "").Contains("Id with average"));
    }

    [Fact]
    public async Task Qln001Odata_AsQueryableWhereSelect_ProjectsMappedRows()
    {
        var service = await ODataService.Start(output);
        try
        {
            using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();

            var rows = context.From<ODataOrder>().AsQueryable()
                .Where(order => order.Total > 10m)
                .OrderBy(order => order.Key)
                .Select(order => order.Key)
                .ToList();

            rows.Should().Equal(2, 3, 4);
        }
        finally
        {
            await service.DisposeAsync();
        }
    }

    [Fact]
    public async Task Qln002Odata_RepositoryAsQueryableRoot_ProjectsMappedRows()
    {
        var service = await ODataService.Start(output);
        try
        {
            using var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
            var repository = new ODataRepository(context).Orders;

            repository.DataContext.Should().BeSameAs(context);
            var rows = ((IQueryable<ODataOrder>)repository)
                .Where(order => order.Key > 2)
                .OrderBy(order => order.Key)
                .Select(order => order.Title)
                .ToList();

            rows.Should().Equal("red apple green", "orange");
        }
        finally
        {
            await service.DisposeAsync();
        }
    }

    [Fact]
    public async Task Dcx001Odata_DisposedContext_RejectsFurtherQueries()
    {
        await using var service = await ODataService.Start(output);
        var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var token = TestContext.Current.CancellationToken;

        var before = await context.From<ODataOrder>()
            .Where(order => order.Key == 1)
            .Select(order => order.Title)
            .ToListAsync(token);
        before.Should().Equal("red apple");

        context.Dispose();
        var act = () => context.From<ODataOrder>().Select(order => order.Key).ToListAsync(token);

        await act.Should().ThrowAsync<ObjectDisposedException>();
        service.Reads.Should().ContainSingle();
        FluentActions.Invoking(context.Dispose).Should().NotThrow();
    }

    [Fact]
    public async Task Dcx001Odata_DisposeAsyncAsFirstCall_RejectsFurtherQueries()
    {
        await using var service = await ODataService.Start(output);
        var context = new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var token = TestContext.Current.CancellationToken;

        var before = await context.From<ODataOrder>()
            .Where(order => order.Key == 2)
            .Select(order => order.Title)
            .ToListAsync(token);
        before.Should().Equal("blue");

        await context.DisposeAsync();

        // WebContext's HttpClient is private and has no injection or
        // observation API (WebContext.cs), so its release on disposal is
        // observed only indirectly: the disposed context rejects queries
        // and sends no further HTTP reads.
        var act = () => context.From<ODataOrder>().Select(order => order.Key).ToListAsync(token);

        await act.Should().ThrowAsync<ObjectDisposedException>();
        service.Reads.Should().ContainSingle();
        FluentActions.Invoking(context.Dispose).Should().NotThrow();
        await context.DisposeAsync();
    }

    [Fact]
    public async Task Dcx002Odata_DiRegistration_ResolvesAScopedContextThatQueries()
    {
        await using var service = await ODataService.Start(output);
        var services = new ServiceCollection();
        services.AddNextOrmContext(builder => builder.UseOData(service.Root));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IDataContext>();

        scope.ServiceProvider.GetRequiredService<IDataContext>().Should().BeSameAs(context);
        var rows = await context.From<ODataOrder>()
            .Where(order => order.Key == 2)
            .Select(order => order.Title)
            .ToListAsync(TestContext.Current.CancellationToken);

        rows.Should().Equal("blue");
    }

    private sealed class ODataRepository(IDataContext context) : RepositoryContext(context)
    {
        public IRepository<ODataOrder> Orders => Repository<ODataOrder>();
    }

    [Table("Orders")]
    private sealed class ODataOrder
    {
        [Column("Id")] public int Key { get; set; }
        [Column("Text")] public string? Title { get; set; }
        [Column("Amount")] public decimal? Total { get; set; }
    }
}
