using System.ComponentModel.DataAnnotations.Schema;
using System.Net.Http;
using System.Reflection;
using FluentAssertions;
using EntityMappingVariant = NextORM.Core.MappingVariant;

namespace NextORM.Core.Tests.WebProvider;

public sealed class WebContextTests(ITestOutputHelper output)
{
    [Fact]
    public async Task DataContextTranslatesStandardCommandsAndNestedEagerLoads()
    {
        await using var service = await ODataService.Start(output);
        using var context = (DataContext)new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var token = TestContext.Current.CancellationToken;
        var source = context.From<Order>();
        QueryCommand<int> command = source.Where(x => x.Total > 10m).OrderBy(x => x.Key)
            .Offset(1).Limit(1).Select(x => x.Key);
        (await command.PrepareBuffered(cancellationToken: token).ToListAsync(context, token)).Should().Equal(3);
        (await source.Where(x => x.Total > 20m).CountAsync(token)).Should().Be(2);
        (await source.Where(x => x.Key == 99).ToCommand().AnyAsync(token)).Should().BeFalse();
        var rows = await source.OrderBy(x => x.Key).LoadWith(x => x.Items, ctx => ctx.From<Line>().LoadWith(l => l.Part))
            .ToCommand().ToListAsync(token);
        rows[2].Items.Single().Part!.Label.Should().Be("Part");
        service.Reads.Select(read => read.Path).Should().Equal("/odata/Orders", "/odata/Orders/$count", "/odata/Orders", "/odata/Orders");
        service.Reads.First().Options["$select"].Should().Equal("Id");
        service.Reads.First().Options["$filter"].Should().Equal("(Amount gt 10)");
        service.Reads.Last().Options["$expand"].Should().Equal("Lines($expand=Product)");
    }

    [Fact]
    public async Task DataContextStreamsPagesAndReusesPreparedCommandsWithCurrentFilters()
    {
        await using var service = await ODataService.Start(output);
        using var context = (DataContext)new DataContextBuilder().UseOData(service.Root).CreateDataContext();
        var token = TestContext.Current.CancellationToken;
        var minimum = 0;
        const string search = "\"red apple\" OR blue";
        var orders = context.From<PagedOrder>(configEntity: mapping => mapping
            .Table("AutoPaged").Property(order => order.Key).HasColumnName("Id"));
        var command = orders.Where(x => x.Key > minimum).Search(search)
            .OrderBy(x => x.Key).Select(x => x.Key);
        var prepared = command.PrepareStreaming(cancellationToken: token);

        await foreach (var key in prepared.ToAsyncEnumerable(context, token))
        {
            key.Should().Be(1);
            break;
        }
        service.Reads.Should().ContainSingle();
        minimum = 2;
        var remaining = new List<int>();
        await foreach (var key in prepared.ToAsyncEnumerable(context, token))
            remaining.Add(key);
        remaining.Should().Equal(3);
        service.Reads.Last().Options["$filter"].Should().Equal("(Id gt 2)");
        service.Reads.Last().Options["$search"].Should().Equal(search);
    }

    [Fact]
    public async Task Filter_order_and_take_are_executed_by_service_without_metadata()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = await web.From<Order>().Where(x => x.Total > 10m).OrderBy(x => x.Total).Take(2).ToList(TestContext.Current.CancellationToken);
        rows.Select(x => x.Key).Should().Equal(2, 3);
        var read = Single(service, "/odata/Orders");
        read.Options["$filter"].Should().Equal("(Amount gt 10)");
        read.Options["$orderby"].Should().Equal("Amount");
        read.Options["$top"].Should().Equal("2");
    }

    [Fact]
    public async Task Projection_and_paging_use_mapped_fields()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = await web.From<Order>().OrderBy(x => x.Key).Skip(1).Take(2)
            .Select(x => new { x.Key, x.Total }).ToList(TestContext.Current.CancellationToken);
        rows.Select(x => (x.Key, x.Total)).Should().Equal((2, 20m), (3, 30m));
        var read = Single(service, "/odata/Orders");
        read.Options["$select"].Should().Equal("Id,Amount");
        read.Options["$skip"].Should().Equal("1");
        read.Options["$top"].Should().Equal("2");
    }

    [Fact]
    public async Task Count_reads_the_server_scalar_for_plain_and_filtered_sources()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = web.From<Order>();
        (await rows.Count(TestContext.Current.CancellationToken)).Should().Be(4);
        (await rows.Where(x => x.Total > 20m).Count(TestContext.Current.CancellationToken)).Should().Be(2);
        service.Reads.Select(r => (r.Method, r.Path)).Should().Equal(("GET", "/odata/Orders/$count"), ("GET", "/odata/Orders/$count"));
        service.Reads.First().Options.Should().BeEmpty();
        service.Reads.Last().Options["$filter"].Should().Equal("(Amount gt 20)");
    }

    [Fact]
    public async Task Navigation_any_checks_empty_and_matching_collections_server_side()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = web.From<Order>().OrderBy(x => x.Key);
        var nonempty = await rows.Where(x => x.Items.Any()).ToList(TestContext.Current.CancellationToken);
        var matching = await rows.Where(x => x.Items.Any(line => line.Units > 10)).ToList(TestContext.Current.CancellationToken);
        var noMatch = await rows.Where(x => x.Items.Any(line => line.Units > 99)).ToList(TestContext.Current.CancellationToken);
        nonempty.Select(x => x.Key).Should().Equal(2, 3);
        matching.Select(x => x.Key).Should().Equal(3);
        noMatch.Should().BeEmpty();
        service.Reads.Select(r => r.Path).Should().Equal("/odata/Orders", "/odata/Orders", "/odata/Orders");
        service.Reads.Select(r => r.Options["$filter"].Single()).Should().Equal("Lines/any()", "Lines/any(n0:(n0/Quantity gt 10))", "Lines/any(n0:(n0/Quantity gt 99))");
        service.Reads.Should().OnlyContain(r => !r.Options.ContainsKey("$expand"));
    }

    [Fact]
    public async Task Terminal_any_is_bounded_and_take_zero_does_not_send_a_request()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = web.From<Order>();
        (await rows.Any(TestContext.Current.CancellationToken)).Should().BeTrue();
        (await rows.Where(x => x.Key == 1).Any(TestContext.Current.CancellationToken)).Should().BeTrue();
        (await rows.Where(x => x.Key == 99).Any(TestContext.Current.CancellationToken)).Should().BeFalse();
        (await rows.Take(0).Any(TestContext.Current.CancellationToken)).Should().BeFalse();
        service.Reads.Should().HaveCount(3).And.OnlyContain(r => r.Path == "/odata/Orders" && r.Options["$top"].Single() == "1");
    }

    [Theory]
    [InlineData("\"red apple\" OR blue", 2, 3)]
    [InlineData("(\"red apple\" OR blue) AND NOT green", 2)]
    public async Task Search_arrives_as_one_value_and_composes_with_filter(string search, params int[] expected)
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = await web.From<Order>().Search(search).Where(x => x.Total > 10m).OrderBy(x => x.Key)
            .ToList(TestContext.Current.CancellationToken);
        rows.Select(x => x.Key).Should().Equal(expected);
        var read = Single(service, "/odata/Orders");
        read.Options["$search"].Should().Equal(search);
        read.Options["$filter"].Should().Equal("(Amount gt 10)");
    }

    [Fact]
    public async Task Search_rejection_is_surfaced_without_fallback()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var act = () => web.From<Order>().Search("rejected").ToList(TestContext.Current.CancellationToken);
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be((System.Net.HttpStatusCode)422);
        Single(service, "/odata/Orders").Options["$search"].Should().Equal("rejected");
    }

    [Fact]
    public async Task Mapped_nested_expansion_materializes_reference_collection_and_missing_reference()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var rows = await web.From<Order>().OrderBy(x => x.Key).LoadWith(x => x.Items, child => child.LoadWith(l => l.Part))
            .ToList(TestContext.Current.CancellationToken);
        rows[0].Items.Should().BeEmpty();
        rows[1].Items.Single().Part.Should().BeNull();
        rows[2].Items.Single().Part!.Label.Should().Be("Part");
        Single(service, "/odata/Orders").Options["$expand"].Should().Equal("Lines($expand=Product)");
    }

    [Fact]
    public async Task Continuation_pages_complete_root_and_expansion_and_take_still_completes_children()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service, "Paged");
        var query = web.From<Order>().LoadWith(x => x.Items, child => child.LoadWith(l => l.Part));
        var all = await query.ToList(TestContext.Current.CancellationToken);
        all.Select(x => x.Key).Should().Equal(1, 2);
        all[0].Items.Select(x => x.Part!.Label).Should().Equal("A", "B");
        var limited = await query.Take(1).ToList(TestContext.Current.CancellationToken);
        limited.Single().Items.Should().HaveCount(2);
        service.Reads.Select(r => r.Path).Should().Equal("/odata/Paged", "/odata/ChildPage", "/odata/RootPage", "/odata/Paged", "/odata/ChildPage");
        service.Reads.ElementAt(3).Options["$top"].Should().Equal("1");
    }

    [Fact]
    public async Task Typical_server_issued_next_link_preserves_original_order_and_limit()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service, "AutoPaged");
        var rows = await web.From<Order>().OrderBy(x => x.Key).Take(3).ToList(TestContext.Current.CancellationToken);
        rows.Select(x => x.Key).Should().Equal(1, 2, 3);
        service.Reads.Select(r => r.Path).Should().Equal("/odata/AutoPaged", "/odata/AutoPaged");
        service.Reads.Last().Options["$top"].Should().Equal("1");
        service.Reads.Last().Options["$skip"].Should().Equal("2");
    }

    [Theory]
    [InlineData("Broken")]
    [InlineData("BrokenChild")]
    public async Task Broken_continuation_fails_instead_of_returning_partial_rows(string set)
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service, set);
        var act = () => web.From<Order>().LoadWith(x => x.Items).ToList(TestContext.Current.CancellationToken);
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);
        service.Reads.Select(r => r.Path).Should().Equal("/odata/" + set, "/odata/MissingPage");
    }

    [Theory]
    [InlineData("Outside", "outside the configured service root")]
    [InlineData("Foreign", "outside the configured service root")]
    [InlineData("Redirect", "HTTP 302")]
    public async Task Destinations_outside_the_service_are_not_requested(string set, string reason)
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service, set);
        var act = () => web.From<Order>().ToList(TestContext.Current.CancellationToken);
        if (set == "Redirect")
            (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(System.Net.HttpStatusCode.Redirect);
        else
            (await act.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain(reason);
        Single(service, "/odata/" + set);
    }

    [Fact]
    public async Task Unsupported_shapes_and_unmapped_navigations_fail_before_http_and_surface_is_read_only()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var query = web.From<Order>();
        FluentActions.Invoking(() => query.Select(x => x.Key + 1)).Should().Throw<NotSupportedException>().WithMessage("*mapped scalar fields*");
        FluentActions.Invoking(() => query.LoadWith(x => x.Unmapped)).Should().Throw<NotSupportedException>().WithMessage("*not a mapped OData property or navigation*");
        FluentActions.Invoking(() => query.Take(1).Where(x => x.Key > 1)).Should().Throw<NotSupportedException>().WithMessage("*after paging*");
        typeof(WebContext).GetMethods().Concat(query.GetType().GetMethods()).Select(m => m.Name)
            .Should().NotIntersectWith(["Insert", "Update", "Delete", "SaveChanges", "Execute", "SubmitChanges"]);
        service.Reads.Should().BeEmpty();
    }

    [Fact]
    public async Task Service_expansion_depth_rejection_does_not_trigger_fallback_reads()
    {
        await using var service = await ODataService.Start(output);
        using var web = Client(service);
        var query = web.From<Order>().LoadWith(x => x.Items, lines => lines.LoadWith(x => x.Part, parts => parts.LoadWith(x => x.Parent)));
        var act = () => query.ToList(TestContext.Current.CancellationToken);
        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
        Single(service, "/odata/Orders").Options["$expand"].Should().Equal("Lines($expand=Product($expand=Parent))");
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public async Task Materialization_budget_counts_root_and_children_before_construction(bool expand, int limit)
    {
        await using var service = await ODataService.Start(output);
        using var web = new WebContext(service.Root, TimeSpan.FromSeconds(30), limit);
        var query = web.From<BudgetRow>();
        if (expand)
            query = query.LoadWith(x => x.Lines);

        var probe = new MaterializationProbe();
        BudgetProbe.Value = probe;
        try
        {
            var atLimit = await query.Take(expand ? 1 : 2).ToList(TestContext.Current.CancellationToken);
            atLimit.Should().HaveCount(expand ? 1 : 2);
            probe.Created.Should().Be(limit);
            using var smaller = new WebContext(service.Root, TimeSpan.FromSeconds(30), limit - 1);
            var bounded = smaller.From<BudgetRow>();
            if (expand)
                bounded = bounded.LoadWith(x => x.Lines).Take(1);
            probe.Created = 0;
            var act = () => bounded.ToList(TestContext.Current.CancellationToken);
            (await act.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain("materialization limit");
            probe.Created.Should().Be(limit - 1);
        }
        finally
        {
            BudgetProbe.Value = null;
        }
    }

    [Fact]
    public async Task Continuation_uses_the_deadline_of_the_whole_read()
    {
        await using var service = await ODataService.Start(output);
        using var web = new WebContext(service.Root, TimeSpan.FromSeconds(1.7), 10)
        {
            MetadataProvider = new TestMetadataProvider<BudgetRow>("SlowPaged"),
        };
        var act = () => web.From<BudgetRow>().ToList(TestContext.Current.CancellationToken);
        (await act.Should().ThrowAsync<TimeoutException>()).Which.Message.Should().Contain("OData read deadline");
        service.Reads.Select(r => r.Path).Should().Equal("/odata/SlowPaged", "/odata/SlowNext");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_during_buffered_materialization_stops_before_the_next_entity(bool expand)
    {
        await using var service = await ODataService.Start(output);
        using var web = new WebContext(service.Root);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var query = web.From<BudgetRow>();
        if (expand)
            query = query.LoadWith(x => x.Lines);
        var probe = new MaterializationProbe { OnCreated = n => { if (n == (expand ? 2 : 1)) cancellation.Cancel(); } };
        BudgetProbe.Value = probe;
        try
        {
            var act = () => query.ToList(cancellation.Token);
            (await act.Should().ThrowAsync<OperationCanceledException>()).Which.CancellationToken.Should().Be(cancellation.Token);
            probe.Created.Should().Be(expand ? 2 : 1);
        }
        finally
        {
            BudgetProbe.Value = null;
        }
    }

    private static readonly AsyncLocal<MaterializationProbe?> BudgetProbe = new();

    private sealed class MaterializationProbe
    {
        public int Created { get; set; }
        public Action<int>? OnCreated { get; init; }
        public void Create()
        {
            Created++;
            OnCreated?.Invoke(Created);
        }
    }

    [Table("Buffered")]
    public sealed class BudgetRow
    {
        public BudgetRow() => BudgetProbe.Value?.Create();
        public int Id { get; set; }
        public ICollection<BudgetChild> Lines { get; set; } = [];
    }

    public sealed class BudgetChild
    {
        public BudgetChild() => BudgetProbe.Value?.Create();
        public int Id { get; set; }
    }

    private static CapturedRead Single(ODataService service, string path)
    {
        var read = service.Reads.Should().ContainSingle().Which;
        read.Method.Should().Be("GET");
        read.Path.Should().Be(path);
        return read;
    }

    private static WebContext Client(ODataService service, string? set = null)
    {
        return set is null ? new WebContext(service.Root) : new WebContext(service.Root)
        {
            MetadataProvider = new TestMetadataProvider<Order>(set),
        };
    }

    private sealed class TestMetadataProvider<TEntity>(string table) : IEntityMetadataProvider
    {
        private readonly DefaultEntityMetadataProvider _defaults = new();
        private readonly IEntityMetadata _metadata = new EntityMetadataBuilder<TEntity>().Table(table).Build();

        public IEntityMetadata GetMetadata(Type entityType, in EntityMappingVariant variant)
            => entityType == typeof(TEntity) ? _metadata : _defaults.GetMetadata(entityType, variant);

        public string GetColumnName(PropertyInfo property, in EntityMappingVariant variant, INamingConvention? convention)
            => _defaults.GetColumnName(property, variant, convention);
    }

    [Table("Orders")]
    public sealed class Order
    {
        [Column("Id")] public int Key { get; set; }
        [Column("Text")] public string Title { get; set; } = "";
        [Column("Amount")] public decimal Total { get; set; }
        [Column("Lines")] public ICollection<Line> Items { get; set; } = [];
        public Product? Unmapped => null;
    }

    public sealed class PagedOrder
    {
        public int Key { get; set; }
    }

    public sealed class Line
    {
        [Column("Id")] public int Key { get; set; }
        [Column("Quantity")] public int Units { get; set; }
        [Column("Product")] public Product? Part { get; set; }
    }

    public sealed class Product
    {
        [Column("Id")] public int Key { get; set; }
        [Column("Name")] public string Label { get; set; } = "";
        public Product? Parent { get; set; }
    }
}
