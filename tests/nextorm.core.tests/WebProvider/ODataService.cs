using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OData;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Query.Expressions;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.OData;
using Microsoft.OData.ModelBuilder;
using Microsoft.OData.UriParser;

namespace NextORM.Core.Tests.WebProvider;

internal sealed class ODataService : IAsyncDisposable
{
    private readonly WebApplication _app;
    internal ConcurrentQueue<CapturedRead> Reads { get; } = new();
    internal Uri Root => new(_app.Urls.Single() + "/odata/");

    private ODataService(WebApplication app) => _app = app;

    internal static async Task<ODataService> Start(ITestOutputHelper output)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        var model = new ODataConventionModelBuilder();
        model.EntitySet<RemoteOrder>("Orders");
        model.EntitySet<RemoteOrder>("AutoPaged");
        model.EntitySet<RemoteLine>("Lines");
        model.EntitySet<RemoteProduct>("Products");
        builder.Services.AddControllers().AddApplicationPart(typeof(OrdersController).Assembly).AddOData(options => options
            .AddRouteComponents("odata", model.GetEdmModel(), ODataVersion.V4,
                services => services.AddSingleton<ISearchBinder, OrderSearchBinder>())
            .Select().Filter().OrderBy().Expand().Count().SetMaxTop(100));
        var app = builder.Build();
        var fixture = new ODataService(app);
        app.Use(async (ctx, next) =>
        {
            var request = ctx.Request;
            fixture.Reads.Enqueue(new(request.Method, request.Path.Value!, request.Query.ToDictionary(
                pair => pair.Key, pair => pair.Value.ToArray())));
            output.WriteLine($"{request.Method} {request.Path}{request.QueryString}");
            // Metadata is deliberately unavailable for every test.
            if (request.Path.Value!.EndsWith("/$metadata", StringComparison.Ordinal))
            {
                ctx.Response.StatusCode = 404;
                return;
            }
            if (request.Query["$search"] == "rejected")
            {
                ctx.Response.StatusCode = 422;
                return;
            }
            await next(ctx);
        });
        app.MapControllers();
        // Fault/paging endpoints model feeds with continuation payloads independently of the OData server's page policy.
        app.MapGet("/odata/Paged", () => Results.Text("""
            {"value":[{"Id":1,"Text":"red apple","Amount":10,"Lines":[{"Id":11,"Quantity":3,"Product":{"Id":111,"Name":"A"}}],"Lines@odata.nextLink":"ChildPage"}],"@odata.nextLink":"RootPage"}
            """, "application/json"));
        app.MapGet("/odata/RootPage", () => Results.Text("""
            {"value":[{"Id":2,"Text":"blue","Amount":20,"Lines":[]}]}
            """, "application/json"));
        app.MapGet("/odata/ChildPage", () => Results.Text("""
            {"value":[{"Id":12,"Quantity":6,"Product":{"Id":112,"Name":"B"}}]}
            """, "application/json"));
        app.MapGet("/odata/SlowPaged", async (CancellationToken cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            return Results.Text("""{"value":[{"Id":1}],"@odata.nextLink":"SlowNext"}""", "application/json");
        });
        app.MapGet("/odata/SlowNext", async (CancellationToken cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            return Results.Text("""{"value":[{"Id":2}]}""", "application/json");
        });
        app.MapGet("/odata/Buffered", () => Results.Text("""
            {"value":[{"Id":1,"Lines":[{"Id":10},{"Id":11}]},{"Id":2,"Lines":[]}]}
            """, "application/json"));
        app.MapGet("/odata/Broken", () => Results.Text("""{"value":[],"@odata.nextLink":"MissingPage"}""", "application/json"));
        app.MapGet("/odata/BrokenChild", () => Results.Text("""
            {"value":[{"Id":1,"Text":"red apple","Amount":10,"Lines":[],"Lines@odata.nextLink":"MissingPage"}]}
            """, "application/json"));
        app.MapGet("/odata/Foreign", () => Results.Text("""
            {"value":[],"@odata.nextLink":"https://www.example.invalid/odata/Orders"}
            """, "application/json"));
        app.MapGet("/odata/Outside", () => Results.Text("""{"value":[],"@odata.nextLink":"/outside"}""", "application/json"));
        app.MapGet("/odata/Redirect", () => Results.Redirect("/outside"));
        await app.StartAsync();
        return fixture;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

internal sealed record CapturedRead(string Method, string Path, Dictionary<string, string?[]> Options);

public sealed class OrdersController : ODataController
{
    [EnableQuery(MaxExpansionDepth = 2)]
    public IQueryable<RemoteOrder> Get() => new[]
    {
        new RemoteOrder { Id = 1, Amount = 10, Text = "red apple", Lines = [] },
        new RemoteOrder { Id = 2, Amount = 20, Text = "blue", Lines = [new RemoteLine { Id = 20, Quantity = 8 }] },
        new RemoteOrder { Id = 3, Amount = 30, Text = "red apple green", Lines = [
            new RemoteLine { Id = 30, Quantity = 15, Product = new RemoteProduct { Id = 300, Name = "Part" } }] },
        new RemoteOrder { Id = 4, Amount = 40, Text = "orange", Lines = [] }
    }.Reverse().AsQueryable();
}

public sealed class AutoPagedController : ODataController
{
    [EnableQuery(PageSize = 2)]
    public IQueryable<RemoteOrder> Get() => new OrdersController().Get();
}

public sealed class RemoteOrder
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public string Text { get; set; } = "";
    public List<RemoteLine> Lines { get; set; } = [];
}

public sealed class RemoteLine
{
    public int Id { get; set; }
    public int Quantity { get; set; }
    public RemoteProduct? Product { get; set; }
}

public sealed class RemoteProduct
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public RemoteProduct? Parent { get; set; }
}

internal sealed class OrderSearchBinder : ISearchBinder
{
    public Expression BindSearch(SearchClause searchClause, QueryBinderContext context)
    {
        Expression<Func<RemoteOrder, bool>> result = order => Matches(searchClause.Expression, order.Text);
        return result;
    }

    private static bool Matches(SingleValueNode node, string text) => node switch
    {
        SearchTermNode term => text.Contains(term.Text, StringComparison.OrdinalIgnoreCase),
        UnaryOperatorNode { OperatorKind: UnaryOperatorKind.Not } unary => !Matches(unary.Operand, text),
        BinaryOperatorNode { OperatorKind: BinaryOperatorKind.And } binary => Matches(binary.Left, text) && Matches(binary.Right, text),
        BinaryOperatorNode { OperatorKind: BinaryOperatorKind.Or } binary => Matches(binary.Left, text) || Matches(binary.Right, text),
        _ => throw new ODataException("Unsupported search node in fixture.")
    };
}
