# Query an OData service

Use the web provider to query data exposed by an OData v4 service. You write
typed Nextorm queries, and the service filters, sorts, and pages the data
before returning it. The provider is a read-only client for OData v4.

## Service roots, entity sets, and models

Before running the examples, [install and configure the web provider](../connecting-providers/web.md).

Register each CLR model with
`Map<T>(entitySet)`, where the *entity set* is a named collection exposed by
the service, such as `Orders`.

Use a class with a public parameterless constructor. Mark the public writable
scalar properties and navigations you want to map with `JsonPropertyName`.
Use the exact service names, even if the CLR property names differ. The
provider uses this mapping and doesn't fetch `/$metadata`.

## Query an entity set

The following example requests the two smallest orders with an amount
greater than 10 and returns only their IDs and amounts:

```csharp
using System;
using System.Text.Json.Serialization;
using NextORM.Core;

using var context = new DataContextBuilder()
    .UseOData(new Uri("https://example.com/odata/"),
        options => options.Map<Order>("Orders"))
    .CreateDataContext();

var orders = context.From<Order>();
var rows = await orders
    .Where(order => order.Total > 10m)
    .OrderBy(order => order.Total)
    .Limit(2)
    .Select(order => new { order.Id, order.Total })
    .ToListAsync();

public sealed class Order
{
    [JsonPropertyName("OrderID")]
    public int Id { get; set; }

    [JsonPropertyName("Amount")]
    public decimal Total { get; set; }
}
```

Replace the example URL, set name, and field names with those of your service.
The result contains at most two rows and uses the CLR names `Id` and `Total`;
the HTTP request uses the service names `OrderID` and `Amount`.

## Search, page, and count

Use `Offset` and `Limit` for paging and order by a stable key, such as the
order ID. If the service supports `$search`, pass a complete OData search
expression to `Search` before applying paging. The service evaluates both
the search expression and the `Where` filter. For example, request the second
page of 10 matching orders and count all matching orders separately:

```csharp
var matches = orders
    .Search("\"red apple\" OR blue")
    .Where(order => order.Total > 10m);
var count = await matches.CountAsync();
var page = await matches.OrderBy(order => order.Id)
    .Offset(10).Limit(10).ToCommand().ToListAsync();
```

`CountAsync()` requests a scalar from `/$count` without materializing
entities. It doesn't accept paging or eager loading. `AnyAsync()` checks for
existence by requesting at most one matching item and doesn't accept eager
loading.

## Query related data

Map the related CLR types as well as the root type. For example, if the service
exposes `Lines` and `Products`, add `options.Map<Line>("Lines")` and
`options.Map<Product>("Products")` to the `UseOData` configuration. Use `Any()` or
`Any(predicate)` inside `Where` to filter by a mapped collection. For example,
`Where(order => order.Lines.Any(line => line.Quantity > 10))` filters the
orders without loading their lines.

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

The child configuration can request further expansions but can't filter,
sort, search, or page child results. `Select` accepts mapped scalar fields,
doesn't compute CLR expressions, and can't be combined with `LoadWith`.
For this example, the expansion sent to the service is
`$expand=Lines($expand=Product)` if the mapped names are `Lines` and `Product`.

## How the provider works

The provider translates supported query expressions into OData options:
`Where` becomes `$filter`, sorting becomes `$orderby`, and `Offset` and
`Limit` become `$skip` and `$top`. `Select`, `Search`, and `LoadWith` become
`$select`, `$search`, and `$expand`. Unsupported expressions are rejected
instead of being evaluated locally. When you reuse a prepared command, the
provider renders the filter again with the current values of captured variables.

The context owns an HTTP client and sends GET requests. It reads JSON pages
and maps the selected fields or entities to CLR results. It follows required
`@odata.nextLink` values for the root result and expanded collections, but
only on the same origin under the configured service root and on supported
paths. It doesn't send application credentials or cookies or follow
redirects. Dispose the context after using it.

## Read limits and failures

A page is limited to 16 MiB. One collection read has a 60-second deadline for
requests and materialization. Across the root result and expanded
collections, it can read up to 10,000 pages and 128 MiB of data and
materialize up to 10,000 items, including expanded entities.

If the service returns an HTTP error, a limit is exceeded, or a required
continuation fails, a buffered query fails rather than returning a partial
list. When enumerating with `ToAsyncEnumerable`, results already yielded
remain available and the enumeration throws when it reaches the failure.
