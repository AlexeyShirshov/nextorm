# OData provider

Install `nextorm.odata` for read-only queries against an OData v4 service:

```bash
dotnet add package nextorm.odata
```

Import `NextORM.Core` and call `UseOData` on a `DataContextBuilder`. Pass the
base URL of a trusted service, preferably HTTPS, without an entity-set name,
credentials, query string, or fragment. Map models using the standard Nextorm
entity metadata.

If you used `WebContext` or `WebQuery<T>` from the core package, add
`nextorm.odata` and rebuild. These types keep the `NextORM.Core` namespace.

> **Legacy `nextorm.web` asset.** Binaries compiled against the former
> `nextorm.web` package (defining assembly `nextorm.web`, including the
> `ODataFunctions` identity) can bind to the restored `nextorm.web` asset,
> which ships alongside `nextorm.odata` and does not replace it. New code
> should reference `nextorm.odata`; do not reference both packages for the
> same types.

## OData

Nextorm speaks OData in both directions:

- **Query a service.** The `nextorm.odata` provider is a read-only OData v4 client that
  implements the protocol's query surface: you write typed Nextorm queries and it translates
  them into OData requests — `$filter`, `$orderby`, `$top`/`$skip`, `$select`, `$expand`,
  `$search`, `$apply`, `$compute`, batches and query bodies — and maps the JSON results back.
- **Serve your model.** The `nextorm.edm` package renders a Nextorm model's EDMX document
  (see the [EDM metadata package](../advanced/edm-metadata-package.md)); an OData service
  serves exactly this document as `$metadata`, and you can stream it from a web
  endpoint with `EdmMetadataGenerator.Generate`.

### Query an OData service

Use the OData provider to query data exposed by an OData v4 service. You write
typed Nextorm queries, and the service filters, sorts, and pages the data
before returning it. The provider is a read-only client for OData v4.

### Service roots, entity sets, and models

Before running the examples, [install and configure the OData provider](#odata-provider).

Use a class with a public parameterless constructor and public writable
properties. The OData provider uses the standard Nextorm entity metadata for
names. Use `[Table]` to specify the *entity set*, a named collection such as
`Orders`, and `[Column]` for mapped properties whose service names differ
from their CLR names. You can also configure these names using fluent mapping.

### Query an entity set

The following example requests the two smallest orders with an amount
greater than 10 and returns only their IDs and amounts:

```csharp
using System;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

using var context = new DataContextBuilder()
    .UseOData(new Uri("https://example.com/odata/"))
    .CreateDataContext();

var orders = context.From<Order>();
var rows = await orders
    .Where(order => order.Total > 10m)
    .OrderBy(order => order.Total)
    .Limit(2)
    .Select(order => new { order.Id, order.Total })
    .ToListAsync();

[Table("Orders")]
public sealed class Order
{
    [Column("OrderID")]
    public int Id { get; set; }

    [Column("Amount")]
    public decimal Total { get; set; }
}
```

Replace the example URL, set name, and field names with those of your service.
The result contains at most two rows and uses the CLR names `Id` and `Total`;
the HTTP request uses the service names `OrderID` and `Amount`.

When you execute the query, the provider translates its `QueryCommand` into
this OData request. The GET examples show query option values before URL
encoding:

```text
GET /odata/Orders?$filter=(Amount gt 10)&$orderby=Amount&$top=2&$select=OrderID,Amount
```

### Search, page, and count

If the `Orders` entity set supports `$search`, use `Search` to pass an OData
search expression to the service. The service decides which fields to search
and applies both `$search` and the `Where` filter. This example searches for
the phrase `express delivery` or the term `pickup` in orders over 10, counts
the matches, and retrieves the second page of up to 10 orders, sorted by ID:

```csharp
var matches = orders
    .Search("\"express delivery\" OR pickup")
    .Where(order => order.Total > 10m);

var count = await matches.CountAsync();
var page = await matches
    .OrderBy(order => order.Id)
    .Offset(10)
    .Limit(10)
    .ToListAsync();
```

The two calls send separate requests. The count uses the same filter and search
as the page, without the sort or paging options:

```text
GET /odata/Orders/$count?$filter=(Amount gt 10)&$search="express delivery" OR pickup
GET /odata/Orders?$filter=(Amount gt 10)&$search="express delivery" OR pickup&$orderby=OrderID&$skip=10&$top=10
```

`CountAsync()` requests a scalar from `/$count` without materializing
entities. It doesn't accept paging or eager loading. `AnyAsync()` checks for
existence by requesting at most one matching item and doesn't accept eager
loading.

To request the rows and the total in the same collection response, use
`ToListWithCount()`:

```csharp
var (rows, totalCount) = await matches
    .OrderBy(order => order.Id)
    .Offset(10)
    .Limit(10)
    .ToListWithCount();
```

The provider sends `$count=true`. The total reflects the filter and search
before pagination. The rows can still span multiple response pages.
The initial request is:

```text
GET /odata/Orders?$filter=(Amount gt 10)&$search="express delivery" OR pickup&$orderby=OrderID&$skip=10&$top=10&$count=true
```

### Query related data

Use the same metadata mapping for properties of related types. The names in
`$expand` come from the navigation properties on the parent model. Use `Any()`
or `Any(predicate)` inside `Where` to filter by a mapped collection. For example,
`Where(order => order.Lines.Any(line => line.Quantity > 10))` filters the
orders without loading their lines. With the mapped names `Lines` and
`Quantity`, the request is:

```text
GET /odata/Orders?$filter=Lines/any(n0:(n0/Quantity gt 10))
```

Use `LoadWith` to load a mapped reference or collection with each result.
If the model has an `Order.Lines` collection and each `Line` has a `Product`
reference, request both levels:

```csharp
var withLines = await orders
    .LoadWith(order => order.Lines,
        ctx => ctx.From<Line>().LoadWith(line => line.Product))
    .ToCommand()
    .ToListAsync();
```

With the mapped names `Lines` and `Product`, the request is:

```text
GET /odata/Orders?$expand=Lines($expand=Product)
```

For a collection navigation, you can also use `Where`, `OrderBy`, `Search`,
and paging in the child query if the service supports those options. Use
`SelectFields` inside `LoadWith` to choose the child's scalar properties.
Properties you omit keep their CLR defaults. You can also use `SelectFields`
on the root query; `Select` creates a separate result shape and can't be
combined with `LoadWith`.

### Compute and aggregate on the service

Use `Select` to return mapped fields and scalar computations in one result:

```csharp
var adjusted = await orders
    .Select(order => new { order.Id, Adjusted = order.Total * 1.05m })
    .ToListAsync();
```

The provider defines the calculation with `$compute` and includes its
generated alias in `$select`. The result exposes that value as `Adjusted`:

```text
GET /odata/Orders?$select=OrderID,NextormComputed0&$compute=(Amount mul 1.05) as NextormComputed0
```

To group by mapped scalar fields, use `GroupBy` and common aggregates such as
`SqlFunctions.Sql.sum`, `avg`, `min`, or `max` in the projection. The provider
translates the grouping and aggregates to `$apply`. For example, grouping by
a mapped `CustomerId` property and summing `Total` produces this request:

```text
GET /odata/Orders?$apply=groupby((CustomerId),aggregate(Amount with sum as NextormAggregate0))
```

The `NextORM.Extensions` operators `SelectGroup` and `SelectGroupHaving` lower to the same
`$apply` pipeline: the grouping keys are inferred from the projection instead of an explicit
`GroupBy`, and a `SelectGroupHaving` condition is appended as a `filter(...)` after the groupby,
so it filters the grouped rows on the service. Only mapped scalar keys and supported aggregates
(`count`, `sum`, `avg`, `min`, `max`, `count_distinct`) are sent; anything else is rejected before
the request, never grouped locally. See
[SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup).

For an explicit OData transformation pipeline, use
`web.From<Order>().Apply<TResult>(pipeline)`
with a `WebContext`. Map the result type's JSON names to the aliases returned
by the service.

### Use service-specific OData features

The context targets OData 4.0 by default. Pass `new Version(4, 1)` to
`UseOData` or the `WebContext` constructor to send OData `4.01` headers and
use 4.01 expression syntax, such as `in` for collection membership. Query
options and functions still depend on the service's capabilities.

To call a function with mapped fields and captured values, use
`ODataFunctions.Call<TResult>` in a scalar expression. Pass arguments with
`ODataFunctions.Parameter` when a service-defined function expects names.
Use `ODataFunctions.CallBound<TResult>` for a function bound to a mapped
resource, or use a canonical function name such as `geo.distance` with `Call`.
Use `ODataFunctions.Expression<TResult>` for trusted OData syntax that has
no direct C# translation.

For enum comparisons and `HasFlag`, annotate the CLR enum with
`[ODataTypeName("ServiceNamespace.TypeName")]` using its qualified EDM name.

For resource paths such as a key lookup, a function import, or `/$ref`, use
`WebContext.ReadResource` to read the response body or `ReadCollection<TResult>`
to stream the items of a JSON collection. Pass a service-relative path and a
dictionary of unescaped option values. For example, if the service exposes
`Orders`, you can read a nested count annotation:

```csharp
using var web = new WebContext(new Uri("https://example.com/odata/"));
var options = new Dictionary<string, string> { ["$expand"] = "Lines($count=true)" };
await foreach (var item in web.ReadCollection<System.Text.Json.JsonElement>(
    "Orders", options))
{
    Console.WriteLine(item);
}
```

Use trusted OData syntax for the path and option expressions. For typed
collection items, use the service's JSON property names.

### How the provider works

The provider translates supported query expressions into OData options:
`Where` becomes `$filter`, sorting becomes `$orderby`, and `Offset` and
`Limit` become `$skip` and `$top`. Scalar projections, `Search`, and
`LoadWith` use `$select`, `$search`, and `$expand`. Use standard C# expressions for supported
functions. For example, if `Order` has a mapped `Description` field, use
`order.Description.Contains("pickup")` for a substring filter or
`order.Description.Length` as a sort key. Use `Any` or `All` to
filter by a mapped collection. The provider rejects unsupported expressions
instead of evaluating them locally. When you reuse a prepared command, filters
and computed projections use the current values of captured variables.

The context owns an HTTP client. It reads JSON pages
and maps the selected fields or entities to CLR results. It follows required
`@odata.nextLink` values for the root result and expanded collections, but
only on the same origin under the configured service root and on supported
paths. It doesn't send application credentials or cookies or follow
redirects. Dispose the context after using it.

### Send query options in the request body

If your OData 4.01 service supports `/$query`, opt in to send the initial
query options in a `text/plain` POST body. Use this when a filter or other
option is too long for a URL:

```csharp
using var context = new DataContextBuilder()
    .UseOData(serviceRoot, new Version(4, 1), useQueryBody: true)
    .CreateDataContext();

var rows = await context.From<Order>()
    .Where(order => order.Total > 10m)
    .ToListAsync();
```

The initial request puts the encoded `$filter` option in the body:

```http
POST /odata/Orders/$query
Content-Type: text/plain; charset=utf-8

$filter=%28Amount%20gt%2010%29
```

For a standalone `WebContext`, set `UseQueryBody = true` when you create it.
Continuation requests still use GET with the link supplied by the service.

Use `WithQueryBody()` to send only a specific query as POST. You can call it
on an entity query, a command returned by `Select`, or a `WebQuery` before
projection. Use `WithQueryBody(false)` to send a specific query as GET even
when the context defaults to POST.

### Batch multiple reads

Use `CreateBatchBuilder` with `AddQuery` and `ExecuteAsync` to send multiple
reads in a single `POST /$batch`:

```csharp
var orders = context.From<Order>();
var result = await context.CreateBatchBuilder()
    .AddQuery(orders.Where(order => order.Total > 10m).Select(order => order.Id))
    .AddQuery(orders.Where(order => order.Total <= 10m).Select(order => order.Id))
    .ExecuteAsync();

var largerOrders = result.Read<int>();
var smallerOrders = result.Read<int>();
```

Matching result sets are returned in query order. OData 4.0 uses multipart
batches; 4.01 uses JSON batches. Batch operations use GET by default. On
OData 4.01, add `WithQueryBody()` to a command before `AddQuery` to send
that operation as `POST /$query` inside the batch. The service must support
`/$query` within JSON batches.
If an operation fails, the batch throws with the operation's HTTP status.
The provider follows continuation links separately when a result set spans
multiple pages. OData batches support asynchronous buffered reads, including
the single-result terminal `Query(...).ToListAsync()`.

### Read limits and failures

A page is limited to 16 MiB. One collection read has a 60-second deadline for
requests and materialization. Across the root result and expanded
collections, it can read up to 10,000 pages and 128 MiB of data and
materialize up to 10,000 items, including expanded entities.

If the service returns an HTTP error, a limit is exceeded, or a required
continuation fails, a buffered query fails rather than returning a partial
list. When enumerating with `ToAsyncEnumerable`, results already yielded
remain available and the enumeration throws when it reaches the failure.

### Serve your model's EDM as `$metadata`

The `nextorm.edm` package renders a Nextorm model's EDMX document — the document an OData
service exposes at `$metadata` (see the
[EDM metadata package](../advanced/edm-metadata-package.md) for naming rules, the type
mapping and failures). To serve it from a web endpoint, pass the response body stream to
`Generate`: the document is written through an `XmlWriter` straight into the stream, with no
intermediate document string, and the stream stays open (flushed, not closed — it remains
the caller's to dispose):

```csharp
app.MapGet("/$metadata", (HttpContext context) =>
{
    context.Response.ContentType = "application/edmx+xml";
    EdmMetadataGenerator.Generate("MyShop", context.Response.Body, typeof(Order), typeof(Line));
    return Task.CompletedTask;
});
```

The model is fully resolved and validated before the first byte is written, so a model error
leaves the response body untouched. The same destination overloads exist on `EdmModelBuilder`
(`Generate(Stream)`, `Generate(TextWriter)`, `Generate(XmlWriter)`); the parameterless
`Generate()` returning a `string` remains as a convenience for callers that already hold the
document as text. Note the boundary: `nextorm.edm` renders the EDM document — hosting the
service and implementing the data operations behind `$metadata` remains the host's job.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `ODATA` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-odata"></a>[`QCC-001-ODATA`](#qcc-001-odata) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-odata"></a>[`QCC-002-ODATA`](#qcc-002-odata) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-odata"></a>[`QCC-003-ODATA`](#qcc-003-odata) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-odata"></a>[`QCC-004-ODATA`](#qcc-004-odata) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-odata"></a>[`QCC-005-ODATA`](#qcc-005-odata) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-011-odata"></a>[`QCC-011-ODATA`](#qcc-011-odata) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-odata"></a>[`QEX-001-ODATA`](#qex-001-odata) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-odata"></a>[`QEX-002-ODATA`](#qex-002-odata) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-odata"></a>[`QEX-003-ODATA`](#qex-003-odata) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-odata"></a>[`QFN-001-ODATA`](#qfn-001-odata) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-odata"></a>[`QFN-002-ODATA`](#qfn-002-odata) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-odata"></a>[`QLN-001-ODATA`](#qln-001-odata) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-odata"></a>[`QLN-002-ODATA`](#qln-002-odata) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-odata"></a>[`DCX-001-ODATA`](#dcx-001-odata) | [`IDataContext` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-odata"></a>[`DCX-002-ODATA`](#dcx-002-odata) | [`IDataContext` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-odata"></a>[`DCX-003-ODATA`](#dcx-003-odata) | [Data source configuration with `DataContextBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-odata"></a>[`DMP-001-ODATA`](#dmp-001-odata) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-odata"></a>[`DMP-002-ODATA`](#dmp-002-odata) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-005-odata"></a>[`DCM-005-ODATA`](#dcm-005-odata) | [Read-only OData request batch (`$batch`)](../features/index.md#dcm-005) | [Batch multiple reads](odata.md#batch-multiple-reads) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-odata"></a>[`SPE-001-ODATA`](#spe-001-odata) | [`IDataContext` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-odata"></a>[`PEX-001-ODATA`](#pex-001-odata) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-odata"></a>[`PEX-002-ODATA`](#pex-002-odata) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-odata"></a>[`PIN-005-ODATA`](#pin-005-odata) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |
