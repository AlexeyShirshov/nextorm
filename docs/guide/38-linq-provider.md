# LINQ provider (`IQueryable` queries)

NextORM ships its own LINQ provider. A mapped NextORM source becomes a standard
`IQueryable<T>` that `System.Linq.Queryable` composes, and the provider translates
that composition into the same `QueryCommand` the fluent builder produces — same
planner, plan cache, dialects, mapping, and global filters. Use this page to choose
between the provider and the fluent builder, find the right root, and see where the
detailed rules for each operator live.

This page does not cover the Entity Framework Core bridge; a `DbSet<T>` or an
EF Core `IQueryable<T>` becomes a NextORM builder through a separate adapter —
see [EF Core integration](../advanced/integration-efcore.md). The fluent builder
itself stays the primary API; the provider is an additional composition surface
over the same engine, not a replacement for it.

**Before you begin:** Map your entities and obtain an `IDataContext`
(see [Entities and metadata](../getting-started/03-entities-and-metadata.md) and
[Dependency injection](../getting-started/04-dependency-injection.md)). The
repository examples also assume an application context with mapped properties
such as `app.Orders` — see [Repositories and application context](37-repositories.md).

## Why use the LINQ provider

Use the LINQ provider when one of the following applies:

- A method or library accepts or returns `IQueryable<T>` and must not depend on
  `EntityBuilder<T>`.
- You write query syntax (`from` / `where` / `orderby` / `select`) instead of
  chained builder calls.
- You start from a repository property — an `IRepository<T>` is itself an
  `IQueryable<T>` root, with no `Query()` call to make first.
- You compose a query in stages in one layer and materialize it in another, or
  hand the composed query back to the fluent surface for async execution.

Composition is deferred: building the query runs no SQL. Enumeration or a
terminal operator executes the translated command. A shape the provider does
not translate fails closed with `NotSupportedException`; NextORM does not fall
back to in-memory evaluation — see [Execution rules and boundaries](#execution-rules-and-boundaries).

## Start from a mapped source

A provider query starts from one of three roots:

| Root | Start with | Keeps |
|---|---|---|
| Mapped table | `db.From<Product>().AsQueryable()` | Mapping, global filters, and context ownership of the builder |
| Built command | `command.AsQueryable()` on a `QueryCommand<T>` | The existing query shape of the command |
| Repository | `app.Orders` (`IRepository<T>` inherits `IQueryable<T>`) | The same mapping and filters as `Query().AsQueryable()`; the root is created lazily on first access |

The following example filters and projects a mapped root through the provider:

```csharp
using NextORM.Core;

var root = db.From<Product>().AsQueryable();
var query = root.Where(product => product.Id > 0)
    .Select(product => new { product.Id });
var rows = query.ToArray();
```

Creating `query` reads no rows. `ToArray()` executes the translated command.
The [`NextormQueryableExtensions`](xref:NextORM.Core.NextormQueryableExtensions)
type provides the `AsQueryable()` and `ToQueryCommand()` conversions.

## Compose with standard operators

With `System.Linq` in scope, standard `Queryable` operators and query syntax
bind to the provider over any of the roots in
[Start from a mapped source](#start-from-a-mapped-source). The following example
uses query syntax on a repository root and executes the query asynchronously:

```csharp
IQueryable<Order> orders = app.Orders;

var unpaidIds = from o in app.Orders
                where o.Amount > 100
                orderby o.Id descending
                select o.Id;

// Add using NextORM.Linq; at the top of the file to opt in.
var rows = await unpaidIds.ToListAsync(cancellationToken);
```

Predicates and projections follow the same translation rules as the fluent
`Where` and `Select`: an expression the fluent translator supports works here,
and an unsupported expression is rejected here too. Each operator family keeps
its detailed semantics on its topical page:

| Operators | Detailed rules in |
|---|---|
| `Where`, predicates | [Filtering (WHERE)](03-filtering-where.md) |
| `Select`, projections, terminals | [Projections](02-projections.md#project-through-iqueryable) |
| `OrderBy`/`ThenBy`, `Skip`, `Take` and ranges | [Sorting and paging](06-sorting-and-paging.md) |
| `Distinct` | [SELECT DISTINCT](09-distinct.md) |
| `GroupBy` and grouped results | [Grouping and aggregates](05-grouping-and-aggregates.md) |
| `Join` and other joins | [Joins](04-joins.md) |
| `Union`, `Concat`, `Intersect`, `Except` | [Set operations](08-set-operations.md) |
| Window functions in expressions | [Window functions](11-window-functions.md) |
| Scalar functions inside expressions | [Scalar function reference](../scalar-functions/index.md) |

`CountBy` and `DistinctBy` also translate: `CountBy` becomes grouping with a
count projection, and `DistinctBy` becomes `DISTINCT ON` where the dialect
supports it and first-occurrence `ROW_NUMBER` emulation otherwise. Custom
comparer overloads throw `NotSupportedException`.

## Return to the fluent builder

`ToQueryCommand()` exports the command for the composed query without executing
it. Call it to reach the fluent surface: async terminals, streaming output, and
the translated window and paging semantics of the builder. You can also start
from a built command and continue composing through LINQ — for example, build a
distinct projection natively, then call `OrderBy` and `Take` through LINQ:

```csharp
var page = db.From<Product>().AsQueryable()
    .Select(product => new { product.Id })
    .Distinct()
    .OrderBy(row => row.Id)
    .Take(10);

var rows = await page.ToQueryCommand().ToListAsync(cancellationToken);
```

Builder-only operations stay on the builder: on a repository, reach them
through `Query()` (for example `Page`/`Limit`, custom sort options, and data
modification). See [Migration: what changed for existing code](37-repositories.md#migration-what-changed-for-existing-code)
for the binding differences between the two surfaces.

## Choose the provider or the fluent builder

Choose by the surface your code already speaks:

| Situation | Use |
|---|---|
| Generic code passes an `IQueryable<T>` between layers | The LINQ provider |
| Query syntax, or a repository property used directly as a query | The LINQ provider |
| `Page`/`Limit`, query hints, custom sort options, or data modification statements | The fluent builder (`Query()` on a repository) |
| An empty-tolerant extremum: `Queryable.MaxBy` throws on an empty source | The provider extensions `MaxByOrDefault`/`MinByOrDefault` on `IQueryable<T>` (see [Projections](02-projections.md#project-through-iqueryable)) |

One binding difference matters on repositories: with `System.Linq` in scope,
calls such as `Where`, `Select`, and `OrderBy` on an `IRepository<T>` bind to
`System.Linq.Queryable` over the native root — a repeated `OrderBy` is secondary
ordering, not a builder restart. Call `repository.Query()` to keep builder
semantics. See the migration notes in
[Repositories and application context](37-repositories.md#migration-what-changed-for-existing-code).

## Async terminals

Import `NextORM.Linq` to run a native `IQueryable<T>` asynchronously. Available
materializers are `ToListAsync`, `ToArrayAsync`, `ToHashSetAsync`, and
`ToDictionaryAsync`. `AnyAsync`, `FirstAsync`, `SingleAsync`, `LastAsync`, and
the three row `OrDefaultAsync` variants also accept an expression predicate.
The predicate applies to the whole query, including any existing paging.
Use explicit ordering for `LastAsync` on a nonempty query. All overloads accept
an optional cancellation token; sets and dictionaries also accept comparers.

Foreign query providers are rejected rather than evaluated on the client. For
explicit command control, call `ToQueryCommand()` and use the command's async
methods. If you import both `NextORM.Linq` and `Microsoft.EntityFrameworkCore`,
disambiguate calls such as `NextormQueryableAsyncExtensions.ToListAsync(unpaidIds, cancellationToken)`.

## Execution rules and boundaries

The provider follows these rules for every root:

- Composition runs no SQL. Enumeration or a terminal operator (`ToArray`,
  `Count`, `First`, and the other `Queryable` terminals) executes the command.
- Standard `Queryable` terminals are synchronous. Use the opt-in
  [async terminals](#async-terminals) for asynchronous execution.
- Independent chains do not share state. Enumerate the same composed query
  again to run it again.
- Operands of joins, set operations, and subqueries must be native NextORM
  queries from the same data context.
- A shape the provider does not translate — a custom comparer, for example —
  throws `NotSupportedException`. There is no LINQ-to-Objects fallback.
- Dialect requirements follow the underlying operation: forms that need window
  functions or `APPLY`/`LATERAL` work only where the dialect provides them.
  See [Limitations](../advanced/limitations.md) for the provider-by-provider
  boundaries.

The static type of a source also decides how NextORM consumes it: an
`IQueryable<T>` source argument is a server-side SQL source, while the same
runtime query typed as `IEnumerable<T>` routes to client-side values. See
[Use a queryable as a server-side source](37-repositories.md#use-a-queryable-as-a-server-side-source).

## What the provider needed from the engine

The provider translates `Queryable` operators onto `QueryCommand` operations;
it runs no SQL engine of its own. Where the engine had no operation for an
operator family, the operation was added to the engine —
`EntityBuilder<T>`/`QueryCommand<T>` and the SQL renderers — and the provider
maps the `Queryable` calls onto it. The fluent surface gained the same
operations:

- **Extremum by key.** `MaxBy`/`MinBy` are engine operations on the builder
  and the command; the provider maps `Queryable.MaxBy`/`MinBy` onto them. See
  [Grouping and aggregates](05-grouping-and-aggregates.md).
- **Keyed set operations.** `UnionBy`/`IntersectBy`/`ExceptBy` exist on
  `QueryCommand` and `EntityBuilder<T>` in SQL and in-memory execution; the
  provider maps the `Queryable` forms onto them. See
  [Set operations](08-set-operations.md).
- **Positional numbering.** Indexed `Select`/`Where` and the `Index()` element
  use engine `ROW_NUMBER` numbering; the provider maps the indexed overloads
  onto it. See [Window functions](11-window-functions.md).
- **Type selection.** `OfType`/`Cast` are engine-backed over mapped sources;
  the provider maps `Queryable.OfType`/`Cast` onto them, and narrowing to a
  derived target is refused with a typed error. See
  [Inheritance and derived entities](32-inheritance-and-derived-entities.md).
- **Repository root.** `IRepository<T>` itself is the `IQueryable<T>` root.
  See [Use a repository as a native LINQ source](37-repositories.md#use-a-repository-as-a-native-linq-source).

Two provider-side behaviors complete the picture:

- **LoadWith and collection slots.** Eager loading through the provider runs
  the declared `LoadWith` loaders over the translated parents, and a direct
  LINQ chain over a collection navigation binds to the same slot operations as
  the adapter form. Unsupported shapes — a projection after `LoadWith`, an
  eager load on a `QueryCommand` root, `JoinInto` — refuse with
  `NotSupportedException` before any SQL runs. See
  [Collection projection](../relationships/collection-projection.md).
- **Remaining refusals.** `SkipLast`/`TakeLast` are not translated and throw
  `NotSupportedException`, as do custom comparer overloads.

## What's next

- Deep operator semantics for provider queries:
  [Project through `IQueryable`](02-projections.md#project-through-iqueryable).
- Repository roots, rebinding rules, and migration from builder starters:
  [Repositories and application context](37-repositories.md).
- Provider boundaries and unsupported shapes:
  [Limitations](../advanced/limitations.md).
- Queries that start in Entity Framework Core:
  [EF Core integration](../advanced/integration-efcore.md).

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`QCC-014`](../features/index.md#qcc-014) | `Union` of two compatible queries |
| [`QCC-015`](../features/index.md#qcc-015) | `INTERSECT ALL` / `EXCEPT ALL` |
| [`QCC-019`](../features/index.md#qcc-019) | `UnionAll` |
| [`QCC-020`](../features/index.md#qcc-020) | `Intersect` |
| [`QCC-021`](../features/index.md#qcc-021) | `Except` |
| [`QCC-022`](../features/index.md#qcc-022) | `UnionBy` |
| [`QCC-023`](../features/index.md#qcc-023) | `IntersectBy` |
| [`QCC-024`](../features/index.md#qcc-024) | `ExceptBy` |
| [`QLN-001`](../features/index.md#qln-001) | `AsQueryable().Where().Select()` with a simple projection |
| [`QLN-002`](../features/index.md#qln-002) | `IRepository<T>` as the source of a simple LINQ query |
| [`QLN-003`](../features/index.md#qln-003) | LINQ `Join` on keys from two mapped sources |
