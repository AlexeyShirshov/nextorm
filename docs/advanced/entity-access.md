# Entity access authorization

Use access policies together with the process-wide raw SQL policy to enforce entity-level access rules across SQL operations before NextORM executes any command or returns any rows.

## Why you need entity access policies

Without access policies, anyone with a `DataSession` can read and write every mapped entity: NextORM translates and executes the SQL you build — it does not decide whether the operation should run. Authorization then has to be repeated at every call site, and is easily missed on less obvious paths such as joins, bulk inserts, batches, and eager loading. An entity access policy gives you one place to declare the rules by `(entityType, operation)`; NextORM enforces them before execution for all SQL issued through it, uniformly across providers and entry points. It complements database permissions and row-level security rather than replacing them. Inside NextORM, row-level restrictions are implemented with [global query filters](query-filters.md) — per-entity predicates injected into every query — while access policies decide whether an operation may run at all; the two mechanisms answer different questions and are typically used together. Database permissions and server-side row-level security remain the last line of defense.

## What an access policy is

An access policy is a *decision point*, not an event observer. Interceptors receive lifecycle notifications and observe execution; a policy answers one question for NextORM: must this operation on this entity be denied in this context?

```csharp
bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession);
```

* `entityType` is the mapped CLR entity type, not the table name or result projection type.
* `operation` is an [`EntityOperation`](xref:NextORM.Core.EntityOperation) value: `Select`, `Insert`, `Update`, or `Delete`.
* `dataSession` is the context executing the operation. Use it to read the current caller's permissions; NextORM doesn't provide a built-in access-control list.

Return `true` to deny the operation — a veto: any denying policy blocks execution — or `false` to let it proceed. If any required pair is denied, NextORM throws `UnauthorizedAccessException` before opening a connection, executing any part of the statement, or yielding any results (including streamed results).

Your implementation may be called concurrently and one instance may be shared by many contexts, so it must be thread-safe and rely on permissions already available to the application. Policies do not change how a statement is built or executed — they only allow or deny it.

## Two kinds of policies: static and dynamic

Both kinds implement the same `IEntityAccessPolicy` interface. They differ in *where the decision inputs come from*, and therefore in lifetime, registration, and how often NextORM asks:

| | Static policy | Dynamic policies |
|---|---|---|
| Scope | The whole process: every context sees the same decision | Contexts created by one builder |
| Depends on | Application configuration only | The executing context: current caller, tenant, request state |
| Registered | During startup, before the first context: `ConfigureEntityAccessPolicy(...)` (several) | On the builder: `AddEntityAccessPolicy(...)` |
| Asked | Once per prepared plan (memoized); on every execution of an uncached query | On every execution, including cache hits and prepared commands |
| Changed after start | Editable until the first SQL context freezes the set; never afterwards | Fixed for the context's lifetime |

Use a **static policy** for rules that are the same for every caller in the process — for example, a read-only deployment that denies all writes, or a hard ban on deleting a particular entity. Use **dynamic policies** when rights depend on who is calling — for example, admins modify orders while other users only read them.

The two kinds compose: a statement must pass the static policy (once per plan) and every dynamic policy registered on its context (on each execution). With no policy of either kind, NextORM collects no access requirements and performs no authorization work.

### Static policy (process-wide)

Register static policies during application startup, before creating any SQL context. Several policies compose — any one of them can veto — and different layers of the application may contribute their own from static constructors:

```csharp
NextORM.Core.DataSession.ConfigureEntityAccessPolicy(new NoDeletePolicy());
```

The registration set stays editable until the first SQL context is created; that context freezes it for the whole process (with no registrations, it freezes empty). Registering the same policy type twice is a no-op — to replace a registration, remove it first, the same way `RemoveAll` edits a DI service collection:

```csharp
DataSession.RemoveEntityAccessPolicies<NoDeletePolicy>();
DataSession.ClearEntityAccessPolicies();
DataSession.ConfigureEntityAccessPolicy(new ApplicationAccessPolicy());
```

After the freeze, registering, removing, or clearing throws `InvalidOperationException`.

The decision must not depend on mutable request state: the same instance serves every context and thread in the process. Because the policy is immutable, NextORM asks it once when a plan is prepared and memoizes the decision on the plan; reusing a cached or prepared plan does not call it again. An uncached query is checked on every execution.

```csharp
using System;
using NextORM.Core;

// Process-wide rule: Order rows are never deleted, whoever asks.
public sealed class NoDeletePolicy : IEntityAccessPolicy
{
    public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession)
        => entityType == typeof(Order) && operation == EntityOperation.Delete;
}
```

### Dynamic policies (per context)

Register dynamic policies on the builder; every context it creates carries the same read-only set for its whole lifetime. Policies cannot be added to an already-created context (`DataSession.AddInterceptor` registers event interceptors, not policies).

To apply an instance:

```csharp
var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .AddEntityAccessPolicy(new ReadOnlyOrderPolicy(session => /* check caller */ false));

using var session = builder.CreateDataSession();
```

To resolve policies from dependency injection (DI), register your implementation as a service and call `AddEntityAccessPolicy<T>()` or `AddEntityAccessPolicy(Type)`; the instance is resolved once per context creation:

```csharp
services.AddScoped<ReadOnlyOrderPolicy>();

services.AddNextOrmSession(b => b
    .UseSqliteSession(connectionString)
    .AddEntityAccessPolicy<ReadOnlyOrderPolicy>());
```

This example denies all operations except `Select` on `Order` for non-admin contexts:

```csharp
using System;
using NextORM.Core;

public sealed class ReadOnlyOrderPolicy(Func<IDataSession, bool> isAdmin) : IEntityAccessPolicy
{
    public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession)
        => !isAdmin(dataSession) && !(entityType == typeof(Order) && operation == EntityOperation.Select);
}
```

Dynamic decisions are deliberately **not** cached: NextORM stores only the required `(entityType, operation)` pairs on the plan and re-asks the dynamic policies on each execution — including cache hits and prepared commands executed later or on another context. The re-check needs no walk of the query tree, only the stored pairs.

For ordering, deduplication, and DI error rules for builder registrations, see [Registration rules](../infrastructure/02-interceptors.md#registration-rules).

## How NextORM checks access

NextORM collects every distinct `(entityType, operation)` pair required by the command:

* A query that joins two mapped entities requires `Select` on both.
* An insert from a query requires `Insert` on the target entity and `Select` on its mapped sources.

When checks run:

| Scenario | Static policy | Dynamic policies |
|---|---|---|
| Cache miss (plan built) | Checked before the plan is published | Checked |
| Cache hit | Not called: memoized on the plan | Checked on this execution |
| Explicitly prepared command | Checked at preparation | Checked on each execution |
| Uncached query | Checked on each execution | Checked on each execution |
| No policies at all | — | Nothing is collected or called |

To evaluate the same decision before executing — for example, to enable or disable a UI action — call `query.IsAllowed()` or `context.IsAllowed(query)`. Both follow the standard preparation flow (a miss builds and publishes the plan; a hit reuses the cached plan's requirements), execute no SQL, and return `false` instead of throwing when a policy denies; the command contributes only its required `(entityType, operation)` pairs, and each pair is decided by `context.IsAllowed(entityType, operation)`, which you can also call directly to check a single pair without a query. Execution still re-checks on every run.

### Prepared bulk-insert CTEs

If you call `PrepareBuffered()` or `PrepareStreaming()` for a bulk-insert CTE on a context without an access policy, NextORM snapshots the synchronous `IEnumerable<T>` source at preparation time to preserve side-effect semantics. When that prepared command later executes on a context with an access policy, NextORM authorizes all required pairs, binds row filters, and renders against the executing context before any database effect, without re-enumerating the source.

## Disable raw SQL at startup

Entity-level authorization is only complete when raw SQL is prohibited process-wide. Call `ConfigureRawSqlPolicy` once at application startup, before creating any NextORM SQL context:

```csharp
NextORM.Core.DataSession.ConfigureRawSqlPolicy(disallowRawSql: true);
```

This setting applies to every NextORM SQL context in the process (direct or DI-resolved) and rejects user-supplied SQL, unmapped SQL sources, and raw SQL inside prepared queries or batches. If you omit this call, the first SQL context fixes the policy at `false`, and any later call throws `InvalidOperationException`. See [Disable raw SQL execution](../guide/14-raw-sql.md#disable-raw-sql-execution) for details.

The flag is independent of the access policy: it neither enables nor disables `IEntityAccessPolicy`. The policy is demanded for every established `(entityType, operation)` pair in both modes; the flag only decides whether the remaining raw or opaque part may execute at all. With raw SQL allowed, that part runs without an access decision. With raw SQL prohibited, it is rejected even when every policy would allow the mapped part.

## Opaque SQL and raw SQL policy

Entity access only demands the pairs it can establish from mapped provenance. Where a command's provenance can't be established as entity operations (user-supplied raw SQL, stored procedure calls, name-only sources), entity access doesn't claim it: execution is governed solely by the process-wide raw SQL policy. Prohibit raw SQL with `ConfigureRawSqlPolicy(disallowRawSql: true)` if opaque commands must not run at all. Calling `BindEntity` doesn't create entity-access provenance for a raw source.

Both layers remain independent for mapped operations: disabling the raw SQL prohibition doesn't turn off entity access checks, and a policy returning `true` doesn't override `ConfigureRawSqlPolicy(disallowRawSql: true)`.

## Scope and limitations

* Entity access authorization applies only to SQL execution through NextORM.
* It doesn't affect `InMemoryDataSession`, `FileContext`, or `WebContext`.
* It doesn't govern direct ADO.NET access and doesn't replace row-level restrictions: use [global query filters](query-filters.md) for rows inside NextORM, and database permissions/RLS inside the server.
* Static policies are process-wide and frozen by the first SQL context; different contexts cannot carry different static policies. Caller-dependent rules belong in dynamic policies.
* Dynamic policies are fixed when the context is created; register them on the builder, not on the context instance.
* Without any registered policy, existing behavior is unchanged and no authorization work is performed.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DOB-005`](../features/index.md#dob-005) | Entity read policy with `IEntityAccessPolicy` |

## See also

* [Global query filters](query-filters.md)
* [Raw SQL](../guide/14-raw-sql.md)
* [Interceptors](../infrastructure/02-interceptors.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
