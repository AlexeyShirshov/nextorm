# Interceptors

> Observe command execution and connection events, or enforce entity-level access for SQL operations, without deriving from `DataContext`.

**Prerequisites:** [Connections](01-connections.md) · [Query reuse](../engine/03-plan-cache-and-reuse.md) · [Dependency injection](../getting-started/04-dependency-injection.md).

## Overview

An interceptor is a small object registered on a context that receives callbacks around the work the context performs. These two interfaces observe ADO.NET operations:

The following table shows what each interface observes and which callbacks it receives:

 | Interface | Observes | Callbacks |
|---|---|---|
| [`IQueryInterceptor`](xref:NextORM.Core.IQueryInterceptor) | command execution | `CommandInitialized`, `CommandExecuting`, `CommandExecuted`, `CommandFailed` |
| [`IConnectionInterceptor`](xref:NextORM.Core.IConnectionInterceptor) | connection open | `ConnectionOpening`, `ConnectionOpened` |

Each callback receives an event payload ([`CommandEventData`](xref:NextORM.Core.CommandEventData) or
[`ConnectionEventData`](xref:NextORM.Core.ConnectionEventData)) and the ADO.NET object involved
(`DbCommand` or `DbConnection`). The context raises events while it executes commands or opens
connections; the command itself does not raise them. A `DbCommand` is a data structure and cannot log
or profile itself.

Typical uses are timing and metrics, structured logging of the executed SQL, and provider-specific command options (a command timeout, for example).

## Registering an interceptor

Register on the builder to apply an interceptor to every context the builder creates:

```csharp
using NextORM.Core;

var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddInterceptor(new TimingInterceptor());

using var ctx = builder.CreateDataContext();
```

Interceptors run in registration order. Because the interfaces use **default interface methods**, an implementation only overrides the callbacks it cares about - the rest stay no-ops. The same registrations work through dependency injection:

```csharp
services.AddNextOrmContext(o => o
    .UseSqlite(connectionString)
    .AddInterceptor(new TimingInterceptor()));
```

### Registering an interceptor from dependency injection

When the container builds the [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder) (the options path), a **type** or **generic** registration makes the builder resolve the interceptor from its own scope:

```csharp
services.AddScoped<TimingInterceptor>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<TimingInterceptor>()); // or .AddInterceptor(typeof(TimingInterceptor))
```

`AddInterceptor<T>()` and `AddInterceptor(Type)` resolve the service with `GetRequiredService` once
per context creation, from the scope that created the builder. Container lifetimes apply unchanged:
a scoped interceptor is reused within its scope but differs across scopes; a singleton is shared; and
a transient is resolved for each context. The container owns and disposes the interceptor. The builder
never disposes an instance resolved from the container.

The type must be a closed reference type that implements at least one of
[`IQueryInterceptor`](xref:NextORM.Core.IQueryInterceptor),
[`IConnectionInterceptor`](xref:NextORM.Core.IConnectionInterceptor), or
[`IQueryPreparationInterceptor`](xref:NextORM.Core.IQueryPreparationInterceptor).
The resolved object joins each pipeline for which it implements the interface. An open
generic type or a value-type `Type` is rejected immediately with `ArgumentException`; a `null`
argument is rejected with `ArgumentNullException`.

Registration is deduplicated by an exact key: `instance.GetType()` for an instance and the supplied
`Type` for a type entry. The first registration wins, even when instance and type entries are mixed.
Registering the same type twice therefore resolves and invokes it only once.

A type registration requires a builder created through dependency injection. With a standalone
`new DataContextBuilder()`, `CreateDataContext()` throws `InvalidOperationException`. If the service
isn't registered, the container throws its own `GetRequiredService` error. Both failures happen
**before** the context factory runs, so no context is partially constructed.

The EF Core bridge (`CreateNextOrmContext`) builds its context from a standalone builder, so it has no captured provider: registering an interceptor by type there fails at context creation with the same `InvalidOperationException`. Register an instance instead (`configure: builder => builder.AddInterceptor(new TimingInterceptor())`).

A context created from the builder can add more interceptors for its own lifetime:

```csharp
using var ctx = builder.CreateDataContext();
ctx.AddInterceptor(new AuditInterceptor());
```

`AddInterceptor` is available on [`DataContext`](xref:NextORM.Core.DataContext), not on the [`IDataContext`](xref:NextORM.Core.IDataContext) facade, so cast the context when you hold the interface.

## Authorize SQL operations on entities

Implement [`IEntityAccessInterceptor`](xref:NextORM.Core.IEntityAccessInterceptor)
to apply your application's access rules to mapped entities. The interface
extends `IQueryInterceptor`. Implement this method:

```csharp
bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext);
```

`entityType` is the mapped CLR entity type, not the table name or projection
type. `operation` is an [`EntityOperation`](xref:NextORM.Core.EntityOperation):
`Select`, `Insert`, `Update`, or `Delete`. Use `dataContext`, the context executing
the operation, to apply the current caller's permissions. Your application
identifies the caller; NextORM doesn't provide an access-control list.

Register an instance with `builder.AddInterceptor(instance)`. For a builder
created through dependency injection, register your implementation as a
service and use `AddInterceptor<T>()` or `AddInterceptor(Type)`. No separate
policy registration or flag is required.

NextORM checks each distinct required entity and operation pair at execution
time. For example, a query that joins two mapped entities requires `Select`
on both, and an insert from a query requires `Insert` on the target and
`Select` on its mapped sources. Return `true` to allow a pair or `false` to
deny it. If any pair is denied, NextORM throws `UnauthorizedAccessException`
before executing any part of the operation or emitting any results, including
for streamed results. NextORM checks again on each execution, even when it
reuses a prepared or cached plan. It doesn't cache authorization decisions.

With an entity access interceptor registered, NextORM rejects opaque SQL:
commands whose required pairs it can't determine, such as user-supplied SQL
or stored procedure calls. `BindEntity` doesn't exempt raw SQL from this
restriction. The [raw SQL prohibition](../guide/14-raw-sql.md) remains
independent: turning it off doesn't disable entity access checks, and an
interceptor's approval doesn't override it.

This policy applies only to SQL execution through NextORM. It doesn't affect
InMemory, File, or Web contexts, cover direct ADO.NET access, or replace
database row-level security. Without an entity access interceptor, existing
behavior is unchanged.

If you call `PrepareBuffered()` or `PrepareStreaming()` for a bulk-insert CTE
on a context without an entity access interceptor, NextORM snapshots the
synchronous `IEnumerable<T>` source at preparation time to preserve existing
behavior (so a custom `IEnumerable<T>` with side effects is enumerated during
preparation). When that prepared command later executes on a context with an
entity access interceptor, NextORM authorizes all required pairs, binds row
filters, and renders against the executing context before any database effect,
without re-enumerating the source.

## A query interceptor

This example logs the SQL before execution, the elapsed time after success, and the exception type after failure:

```csharp
using System.Data.Common;
using NextORM.Core;

public sealed class TimingInterceptor : IQueryInterceptor
{
    public void CommandExecuting(CommandEventData eventData, DbCommand command)
        => Console.WriteLine($"executing: {eventData.Sql}");

    public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
        => Console.WriteLine($"executed in {elapsed.TotalMilliseconds:F1} ms");

    public void CommandFailed(CommandEventData eventData, DbCommand command, Exception exception)
        => Console.WriteLine($"failed: {exception.GetType().Name}");
}
```

The lifecycle of a buffered terminal (`ToList`, `First`, `ExecuteScalar`, ...), a streaming terminal (`ToAsyncEnumerable`) and a DML statement (`Insert`, `Update`, `Delete`, `Merge`, `Truncate`) is:

```text
CommandInitialized -> CommandExecuting -> CommandExecuted
                                      \-> CommandFailed   (on a provider error)
```

* `CommandInitialized` fires when a command has been created and its parameters are bound. For a query this happens **once, when the plan is built** (a plan-cache hit does not fire it again); for a DML statement it fires on **every execution**, because mutation commands are not cached.
* `CommandExecuting` fires immediately before execution, with the fully bound command - an interceptor can read `command.Parameters` there.
* `CommandExecuted` carries the elapsed `TimeSpan`; `CommandFailed` carries the provider exception, which is then rethrown unchanged.

## A connection interceptor

This example logs the connection type and data source as the connection opens:

```csharp
public sealed class AuditConnectionInterceptor : IConnectionInterceptor
{
    public void ConnectionOpening(ConnectionEventData eventData)
        => Console.WriteLine($"opening {eventData.Connection.GetType().Name}");

    public void ConnectionOpened(ConnectionEventData eventData)
        => Console.WriteLine($"opened {eventData.Connection.DataSource}");
}
```

The connection is opened lazily and reused, so `ConnectionOpening`/`ConnectionOpened` fire only for the transition from closed to open - not on every query. Both the synchronous [`EnsureConnectionOpen`](xref:NextORM.Core.DataContext.EnsureConnectionOpen) and the asynchronous [`EnsureConnectionOpenAsync`](xref:NextORM.Core.DataContext.EnsureConnectionOpenAsync(System.Threading.CancellationToken)) paths raise them.

## Guarantees

* **Registration order** is preserved; every interceptor of a type receives every event, in the order it was added, after the builder-configured ones.
* **Thread safety**: if you register the same interceptor instance on independent contexts, its callbacks can run concurrently. Keep only one active operation per context and per connection. Interceptor registration uses a snapshot so it doesn't change the callbacks already selected for an event.
* **Zero cost when unused**: with no interceptor registered, the execution path takes a branch and calls the provider directly - no event objects, timestamps, delegates or async state machines are allocated.

## Limitations

* **Do not change `CommandText`.** NextORM can reuse the `DbCommand` on that connection. Rewriting its text can break later executions. Use `CommandInitialized` for options that don't alter the SQL, such as a command timeout.
* **Exception translation is out of scope.** There is no exception interceptor: wrap the explicit terminal call (or the repository method) in a `try`/`catch` to map a provider exception to a domain type. The one gap is deferred/streaming execution, where the failure surfaces during enumeration of an `IAsyncEnumerable` rather than at the call site.
* **No interceptors for the in-memory provider.** [`InMemoryDataContext`](xref:NextORM.Core.InMemoryDataContext) has no command or connection, so `AddInterceptor` only affects database-backed contexts.
* **`CommandInitialized` and the shared plan cache.** The executing context raises this event when NextORM creates a `DbCommand`, including on a connection's first use of a plan warmed on another connection. Reusing an existing command on the same connection doesn't raise it again. `CommandExecuting` runs for each execution and receives the command with that invocation's bound values.

## See also

* [Telemetry](06-telemetry.md)
* [Connections](01-connections.md)
* [Query reuse: cache vs `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
* [API reference](../advanced/api-reference.md)

---

Source: `src/nextorm.core/Interceptors/IQueryInterceptor.cs`,
`src/nextorm.core/Interceptors/IConnectionInterceptor.cs`,
`src/nextorm.core/DataContext/QueryExecutor.cs`,
`src/nextorm.core/DataContext/Infrastructure/DbConnectionManager.cs`,
`tests/nextorm.sqlite.tests/Interceptors/InterceptorTests.cs`.
## Query preparation diagnostics

Register an `IQueryPreparationInterceptor` on a `DataContextBuilder` with
`AddPreparationInterceptor(instance)`. With a DI-backed builder, register the
implementation in the service collection and call `AddInterceptor<T>()` in
the context configuration. The application aggregates and exports the events.

Select events with `Events` and request elapsed time separately with `TimedEvents`.
A successful preparation reports one logical result (`Hit`, `Miss`, or `Bypass`).
Physical probes and successful cache insertions have separate events, so they
need not have the same counts as logical results. A failed preparation does not
report a successful logical result. Subscriber failures do not replace query
results. Durations do not depend on tracing or trace sampling.

For tracing, subscribe to the `NextORM` activity source with `ActivityListener`
or OpenTelemetry `AddSource("NextORM")`. Tracing requires no interceptor or
context configuration. `IQueryInterceptor` still observes ordinary SQL
commands, not batch execution.

For supported native `DbBatch` and joined `DbCommand` transports,
`nextorm.batch.prepare` ends before sending the batch, and
`nextorm.batch.execute` spans one driver reader call, not row reads, result-set
navigation, or mapping. `Prepare` and `ToSql` do not send the batch. Repeated
execution of a prepared batch does not repeat preparation. There is no
per-command span or separate batch metrics registration.
