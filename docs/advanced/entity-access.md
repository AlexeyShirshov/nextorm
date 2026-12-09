# Entity access authorization

Use [`IEntityAccessPolicy`](xref:NextORM.Core.IEntityAccessPolicy) together with [`DataContext.ConfigureRawSqlPolicy`](xref:NextORM.Core.DataContext.ConfigureRawSqlPolicy(System.Boolean)) to enforce entity-level access rules across SQL operations before NextORM executes any command or returns any rows.

## Disable raw SQL at startup

Entity-level authorization is only complete when raw SQL is prohibited process-wide. Call `ConfigureRawSqlPolicy` once at application startup, before creating any NextORM SQL context:

```csharp
NextORM.Core.DataContext.ConfigureRawSqlPolicy(disallowRawSql: true);
```

This setting applies to every NextORM SQL context in the process (direct or DI-resolved) and rejects user-supplied SQL, unmapped SQL sources, and raw SQL inside prepared queries or batches. If you omit this call, the first SQL context fixes the policy at `false`, and any later call throws `InvalidOperationException`. See [Disable raw SQL execution](../guide/14-raw-sql.md#disable-raw-sql-execution) for details.

## Implement an access policy

Implement `IEntityAccessPolicy` and define its single authorization method:

```csharp
bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext);
```

* `entityType` is the mapped CLR entity type, not the table name or result projection type.
* `operation` is an [`EntityOperation`](xref:NextORM.Core.EntityOperation) value: `Select`, `Insert`, `Update`, or `Delete`.
* `dataContext` is the context executing the operation. Use it to read the current caller's permissions; NextORM doesn't provide a built-in access-control list.

Return `true` to allow the operation or `false` to deny it. Because NextORM doesn't cache authorization decisions and a single policy instance may be shared across contexts, make your implementation thread-safe and rely on permissions already available to the application.

This example denies all operations except `Select` on `Order` for non-admin contexts:

```csharp
using System;
using NextORM.Core;

public sealed class ReadOnlyOrderPolicy(Func<IDataContext, bool> isAdmin) : IEntityAccessPolicy
{
    public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        => isAdmin(dataContext) || (entityType == typeof(Order) && operation == EntityOperation.Select);
}
```

## Register the policy

Register the policy through the standard interceptor registration methods on `DataContextBuilder` — no separate flag or policy registration API is required.

To apply an instance to every context the builder creates, call `AddInterceptor`:

```csharp
var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddInterceptor(new ReadOnlyOrderPolicy(ctx => /* check caller */ false));

using var ctx = builder.CreateDataContext();
```

To resolve the policy from dependency injection (DI), register your implementation as a service and call `AddInterceptor<T>()` or `AddInterceptor(Type)`:

```csharp
services.AddScoped<ReadOnlyOrderPolicy>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<ReadOnlyOrderPolicy>());
```

For ordering, deduplication, and DI error rules, see [Registration rules](../infrastructure/02-interceptors.md#registration-rules).

## How NextORM checks access

At execution time, NextORM collects every distinct `(entityType, operation)` pair required by the command and calls `IsAllowed` for each pair:

* A query that joins two mapped entities requires `Select` on both.
* An insert from a query requires `Insert` on the target entity and `Select` on its mapped sources.

If `IsAllowed` returns `false` for any pair, NextORM throws `UnauthorizedAccessException` before opening a connection, executing any part of the statement, or yielding any results (including streamed results). NextORM re-runs the check on every execution, even when reusing a prepared or cached query plan.

### Prepared bulk-insert CTEs

If you call `PrepareBuffered()` or `PrepareStreaming()` for a bulk-insert CTE on a context without an entity access interceptor, NextORM snapshots the synchronous `IEnumerable<T>` source at preparation time to preserve side-effect semantics. When that prepared command later executes on a context with an entity access interceptor, NextORM authorizes all required pairs, binds row filters, and renders against the executing context before any database effect, without re-enumerating the source.

## Opaque SQL and raw SQL policy

Entity access only demands the pairs it can establish from mapped provenance. Where a command's provenance can't be established as entity operations (user-supplied raw SQL, stored procedure calls, name-only sources), entity access doesn't claim it: execution is governed solely by the process-wide raw SQL policy. Prohibit raw SQL with `ConfigureRawSqlPolicy(disallowRawSql: true)` if opaque commands must not run at all. Calling `BindEntity` doesn't create entity-access provenance for a raw source.

Both layers remain independent for mapped operations: disabling the raw SQL prohibition doesn't turn off entity access checks, and a policy returning `true` doesn't override `ConfigureRawSqlPolicy(disallowRawSql: true)`.

## Scope and limitations

* Entity access authorization applies only to SQL execution through NextORM.
* It doesn't affect `InMemoryDataContext`, `FileContext`, or `WebContext`.
* It doesn't govern direct ADO.NET access and doesn't replace database row-level security.
* Without a registered `IEntityAccessPolicy`, existing behavior is unchanged.

## Process-wide static policy

`IEntityAccessPolicy` is the per-context, per-request policy: it runs on every execution, including a cache hit, and receives the executing context.

A policy that never depends on request state can instead be configured once at startup and shared by every context:

```csharp
DataContext.ConfigureEntityAccessPolicy(new ApplicationAccessPolicy());
```

The static policy is checked once per prepared plan (the decision is memoized on the plan), so reusing a cached plan does not call it again. Uncached queries are checked on every execution. Configure it before creating any SQL context: like the raw SQL policy, it can be set only once per process; without an explicit setting the first SQL context locks in "none".

The static policy implements `IEntityAccessPolicy` and does not replace dynamic policies: a context-dependent decision is registered on the builder with `AddEntityAccessPolicy(...)`, is read-only for the context's lifetime and runs on every execution, including a cache hit. When the builder is backed by a service provider, `AddEntityAccessPolicy<T>()` or `AddEntityAccessPolicy(Type)` resolves the policy from DI once per context creation.

## See also

* [Global query filters](query-filters.md)
* [Raw SQL](../guide/14-raw-sql.md)
* [Interceptors](../infrastructure/02-interceptors.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
