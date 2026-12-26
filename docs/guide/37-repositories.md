# Repositories and application context

This guide shows how to set up an application context and use it to share named
repositories and reusable queries across your services.

## The context and repository session

`app.Session` and `app.Orders.Session` expose the same borrowed `IDataSession`.
Start an entity query with `app.Session.From<Order>()`. Explicit-provider
prepared execution and the repository and builder overloads of `From` still
require `app.DataContext`; see [Migrate to the Session API](../getting-started/06-data-session-migration.md).

## Why use a `RepositoryContext`?

In the code that reads and writes your application's data, you can use the
provider's `IDataSession` directly. Add a `RepositoryContext` subclass when several
services need the same named entry points and reusable queries. For example,
inject `AppRepositoryContext` so each service can start from `app.Orders` or call
`app.QueryUnpaidOrders()` without restating what makes an order unpaid.

NextORM provides the base class `NextORM.Core.Repositories.RepositoryContext`.
Write `AppRepositoryContext` by hand or [generate it from an existing
database](../getting-started/05-existing-database.md). The base class keeps the `IDataSession` you
pass in and provides the protected `Repository<T>()` method, which creates and
reuses the repository for an entity type. The provider still executes the queries.
Adding this layer doesn't create another connection or transaction.

An `IRepository<Order>` is the entry point for one entity type. The application
context groups entries such as `Orders` and `Customers` and is where you put
queries that callers share. You don't need to implement a repository class for
each entity. If `dataContext.From<Order>()` already meets your needs, use it
directly: both the application context and its repositories are optional.

## A named entry point for an entity

Both calls count orders using the same database context and its mapping and filters.
Use the cancellation token supplied by your caller here and in the following examples:

```csharp
var countFromContext = await dataContext.From<Order>()
    .CountAsync(cancellationToken);
var countFromRepository = await app.Orders.CountAsync(cancellationToken);
```

Here, `dataContext` is the same instance as `app.Session`. `app.Orders` has
type `IRepository<Order>`: it's neither a table nor a list of loaded orders.
Accessing the property doesn't read any rows. In this example, `CountAsync()` runs
the query.

A domain repository might expose a domain operation such as `FindUnpaidOrders`
and hide how it queries the database. NextORM's `IRepository<T>` doesn't define
such operations: the caller still chooses the query and its filters. It also
doesn't track entity changes or save them through `SaveChanges`.

**Before you begin:** Map `Order` and `Customer` to database tables with unique
`Id` values. The examples also use `Order.CustomerId`, `Order.IsArchived`, and
`Order.IsPaid`.
See [Entities and metadata](../getting-started/03-entities-and-metadata.md)
and [Dependency injection](../getting-started/04-dependency-injection.md).

## Set up the application context

1. Derive your application context from `RepositoryContext`.
   Expose mapped entities through properties and put reusable queries in methods
   such as `QueryUnpaidOrders()`:

   ```csharp
   using NextORM.Core;
   using NextORM.Core.Repositories;

   public sealed class AppRepositoryContext(IDataSession provider)
       : RepositoryContext(provider)
   {
       public IRepository<Order> Orders => Repository<Order>();
       public IRepository<Customer> Customers => Repository<Customer>();

       public EntityBuilder<Order> QueryUnpaidOrders() =>
           Orders.Query().Where(order => !order.IsPaid);
   }
   ```

2. After registering your provider as a scoped `IDataSession`, register the
   application context in the same service collection:

   ```csharp
   services.AddScoped<AppRepositoryContext>();
   ```

3. Inject `AppRepositoryContext` into a service resolved in that scope. To
   verify the setup, await `app.Orders.CountAsync(cancellationToken)`: it
   returns the number of orders visible through the provider's filters.

The application context borrows the provider. It neither executes commands itself
nor disposes the provider. Access the same `IDataSession` through `app.Session`.
Mapping, global filters, transactions, and caching still belong to the provider.

## Start independent queries

Start each query from the repository. For example, read active orders and then count
archived orders without carrying over the first query's filter:

```csharp
var activeOrders = await app.Orders.Query().Where(o => !o.IsArchived)
    .ToListAsync(cancellationToken);
var archivedCount = await app.Orders.Query().Where(o => o.IsArchived)
    .CountAsync(cancellationToken);
```

To read only order IDs with the fluent API, start with `Select` on `Query()`:

```csharp
var orderIds = await app.Orders.Query().Select(order => order.Id)
    .ToListAsync(cancellationToken);
```

You can also run aggregate queries directly on the repository. This example
assumes that `Order.Id` is numeric:

```csharp
var count = app.Orders.Count();
var highestId = app.Orders.Max(order => order.Id);
var averageId = await app.Orders.AvgAsync(order => order.Id, cancellationToken);
```

`LongCount`, `Min`, `Sum`, `Stdev`, `Stdevp`, `Var`, and `Varp` also work
directly, with synchronous and asynchronous forms. See
[Grouping and aggregates](05-grouping-and-aggregates.md) for result types and
provider support.

You can also start with `Page` or `LeftJoin`, and execute a query directly
with methods such as `AnyAsync` or `ToArrayAsync`. Each call starts a fresh
query: the context caches the repository, not the builder. Use `Query()` to
access builder overloads or provider-specific methods that the repository
doesn't expose.

## Use a repository as a native LINQ source

`IRepository<T>` inherits `IQueryable<T>`, so a repository can be used directly
wherever `repository.Query().AsQueryable()` could be used before. For the
provider overview, roots, and execution rules, see
[LINQ provider](38-linq-provider.md). Accessing the
property still reads no rows: the native root is created lazily and delegates to
`Query().AsQueryable()`, with the same mapping, filters, and context ownership.
With `System.Linq` in scope, standard calls such as `Where`, `Select`,
`OrderBy`, and `GroupBy` bind to `System.Linq.Queryable` over that root, and
composition is deferred — no SQL runs until you materialize the query:

```csharp
IQueryable<Order> orders = app.Orders;

var unpaidIds = from o in app.Orders
                where o.Amount > 100
                orderby o.Id descending
                select o.Id;

// Add using NextORM.Linq; at the top of the file to opt in.
var rows = await unpaidIds.ToListAsync(cancellationToken);

// The fluent builder remains one explicit call away:
var fluentRows = await app.Orders.Query().Where(o => o.Amount > 100)
    .ToListAsync(cancellationToken);
```

For explicit command control, use `unpaidIds.ToQueryCommand().ToListAsync(cancellationToken)`.
See [async terminals and EF Core coexistence](38-linq-provider.md#async-terminals).
Even the bare root exports its command without executing:
`((IQueryable<Order>)app.Orders).ToQueryCommand()`. Independent chains do not
share state, and an unmaterialized query can be enumerated repeatedly, exactly
like the `.Query().AsQueryable()` control. Queries still execute on the
database through the existing native provider; there is no client-side fallback
for unsupported shapes — they are rejected where the control rejects them.

## Use a queryable as a server-side source

The *static* type of a source argument decides how NextORM consumes it — the
runtime value cannot change that choice:

| Static source type | Handling |
|---|---|
| `IQueryable<T>` (including a repository or a native query) | Server-side: SQL subquery, `MERGE ... USING (<select>)`, or `INSERT ... SELECT`, with no extra standalone `SELECT` for the source |
| `EntityBuilder<T>` / `QueryCommand<T>` | Server-side through the existing builder/command routes |
| `IEnumerable<T>` / `IList<T>` / arrays / lists | Client-side value lists or batches, even if the runtime object is a native query |

```csharp
IQueryable<Order> query = app.Orders.Where(o => o.IsPaid);
IEnumerable<Order> values = query;

merge.Using(query);   // server-side query source
merge.Using(values);  // alternative: client-side batch
```

The same static-type rule applies to `SqlFunctions.Sql.@in` / `not_in` and to
mapped `InsertBuilder.Values(source, mapping)`. `AsEnumerable()` selects the
client-side route and by itself fetches no rows; later enumeration runs the
source query. Keep the queryable static type for a SQL source, and type a
sequence as a collection when you want client consumption. Non-native or
different-context queryables on a server-side route are rejected before any
rows are read.

## Migration: what changed for existing code

This is a **breaking source change**, recorded as required by the repositories
work; it is not presented as generally backward compatible:

- `IRepository<TEntity>` now inherits `IQueryable<TEntity>`. External
  implementations of the interface must supply the inherited members (or stop
  implementing the interface directly and use the built-in repository).
- With `System.Linq` in scope, calls that used to start a fluent builder —
  `Where`, `Select`, `SelectMany`, single-key `GroupBy`, `Distinct`,
  expression `OrderBy`/`OrderByDescending`, and the synchronous `Any`,
  `Count`, `LongCount`, `First`, `FirstOrDefault`, `Single`,
  `SingleOrDefault`, `Min`, `Max`, and `Sum` — now bind to
  `System.Linq.Queryable` over the native root. Use `repository.Query()` to
  keep builder semantics, e.g. `repository.Query().OrderBy(...).Limit(...)`.
- Review `var` declarations: `var ids = rows.Select(r => r.Id)` now infers
  `IQueryable<int>` instead of `QueryCommand<int>`, and a repeated `OrderBy`
  is secondary ordering over the native root rather than a builder restart.
- Each retired starter remains as an ordinary static forwarder,
  `RepositoryExtensions.Where(repository, predicate)` and so on, for explicit
  calls and binaries compiled against the earlier release. That forwarding
  scope is not a general compatibility guarantee for recompiled source,
  reflection, or third-party implementations.
- A selector with no matching `Queryable` overload — for example
  `Expression<Func<Row, short>>` passed to `Sum` — no longer resolves to the
  repository extension. Use `rows.Query().Sum(selector)` or the static
  `RepositoryExtensions.Sum(rows, selector)` forwarder.

Non-conflicting NextORM operations (predicate joins, custom sort options,
aliases, `Page`/`Limit`, mapping options, DML, and the async helpers) keep
their existing calls.

`Repository<T>(configure)` follows the same first-registration-per-process
rule as `From<T>(configure)`.

## Reuse and extend a query from your context

Put a condition in a context method when several callers need it but need to
finish the query differently. `QueryUnpaidOrders()` returns a fresh
`EntityBuilder<Order>` with the unpaid-order condition. It doesn't run SQL or
load orders. For example, add a customer filter to list one customer's unpaid
orders, or reuse the same method to count all unpaid orders:

```csharp
var orders = await app.QueryUnpaidOrders()
    .Where(order => order.CustomerId == customerId)
    .ToListAsync(cancellationToken);

var unpaidCount = await app.QueryUnpaidOrders().CountAsync(cancellationToken);
```

`customerId` is the ID of the customer whose orders you want to list. The list
query applies both conditions. The count runs a separate query and doesn't
inherit the customer filter. Execute both within the scope that owns the
provider context.

Return `EntityBuilder<Order>` when callers need to compose the query before
executing it. To hide the data-access API from callers, execute the query
inside your method and return data instead of the builder.

## Share a prepared query across context instances

When you run the same query with different parameter values, you can prepare it
once and keep it in a static field. Add these members to `AppRepositoryContext`
and import `System.Collections.Generic`, `System.Threading`, and
`System.Threading.Tasks`:

```csharp
private static IPreparedBufferedQueryCommand<Order>? _unpaidByCustomerPrepared;
private static object? _prepareLock;

public Task<List<Order>> FindUnpaidByCustomer(
    int customerId, CancellationToken cancellationToken)
{
    var prepared = LazyInitializer.EnsureInitialized(
        ref _unpaidByCustomerPrepared,
        ref _prepareLock,
        () => QueryUnpaidOrders()
            .Where(o => o.CustomerId == SqlFunctions.Parameter<int>(0))
            .PrepareBuffered(cancellationToken: cancellationToken));

    return prepared.ToListAsync(this.DataContext, cancellationToken, customerId);
}
```

On the first call, `LazyInitializer` prepares the query under a lock. Later calls,
including calls from other dependency injection scopes, reuse the query and bind
`customerId` to parameter `0`. The static field stores neither results nor a
context. `this.DataContext` is the property inherited from `RepositoryContext`. It
returns the compatible `IDataContext` of the session passed to the constructor. Pass that provider to `ToListAsync`, not `AppRepositoryContext`.
The method forwards the cancellation token to the initial preparation and to
every execution.

Share the field only across instances with the same provider and the same mapping
and query shape. If tenants use different schemas or tables, prepare a separate
query for each mapping. Run the same prepared query sequentially on a single
connection. For details, see [Query plan cache and reuse](../engine/03-plan-cache-and-reuse.md).

## Use a repository in `From` or `Join`

Pass a repository to use its mapped table directly. For example, join orders to
customers without wrapping either table in a derived query:

```csharp
var withCustomers = app.DataContext.From(app.Orders)
    .Join(app.Customers, (order, customer) => order.CustomerId == customer.Id);
```

Both `From` and `Join` reject a repository backed by a different `IDataContext`
instance. To use the result of a filtered query as a derived source, pass its
builder instead:

```csharp
var archived = app.Orders.Query().Where(o => o.IsArchived);
var fromArchived = app.DataContext.From(archived);
```

## Change data through a repository

To delete an archived order by ID, call `DeleteAsync()` on the filtered query:

```csharp
var deleted = await app.Orders.Query().Where(o => o.Id == orderId && o.IsArchived)
    .DeleteAsync(cancellationToken);
```

On providers that report affected-row counts, `deleted` is `1` if the order
matches and is visible through the active filters, or `0` otherwise. The command
uses the same provider and participates in its active transaction, if any.

`MakeInsert()`, `MakeUpdate()`, and `MakeDelete()` each create a fresh builder.
Use `MakeDelete()` when you need a builder method such as `ToSql()`, `Returning(...)`,
or `All()`. To clear the mapped table on a provider that supports `TRUNCATE TABLE`,
call `app.Orders.Truncate()` or `await app.Orders.TruncateAsync(cancellationToken)`.
For limits, provider restrictions, and batch cleanup, see
[Data modification (DELETE)](18-delete-statement.md).
