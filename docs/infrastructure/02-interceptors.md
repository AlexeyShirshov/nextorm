# Interceptors

Use interceptors to observe SQL query preparation, command execution, or connection opening without deriving from `DataSession`.

## Overview

Choose an interceptor based on what you want to observe:

| Interface | Observes | Callbacks |
|---|---|---|
| [`IQueryPreparationInterceptor`](xref:NextORM.Core.IQueryPreparationInterceptor) | [Query preparation](#query-preparation-diagnostics) | `OnPreparation` |
| [`IQueryInterceptor`](xref:NextORM.Core.IQueryInterceptor) | [Command execution](#a-query-interceptor) | `CommandInitialized`, `CommandExecuting`, `CommandExecuted`, `CommandFailed` |
| [`IConnectionInterceptor`](xref:NextORM.Core.IConnectionInterceptor) | [Connection opening](#a-connection-interceptor) | `ConnectionOpening`, `ConnectionOpened` |

## Query preparation diagnostics

Use `IQueryPreparationInterceptor` to count plan cache hits, misses, and bypasses or to measure stages of query preparation, such as cache key construction and SQL generation. Your application aggregates and exports these observations independently of trace sampling.

### Implement the preparation callback

NextORM calls `OnPreparation(in QueryPreparationObservation observation)` at the end of preparation for each recorded event selected by `Events`. Set `TimedEvents` to request durations for selected events. By default, `Events` includes all event kinds and `TimedEvents` includes none.

Read `observation.Event` to identify the event. `observation.Elapsed` is `null` unless you request timing for that event. The `Outcome` property is set for events that report a cache or preparation outcome.

A successful preparation produces one logical result: `Hit`, `Miss`, or `Bypass`. Cache probes and successful cache insertions are separate events; their counts can differ from the number of logical results. A failed preparation doesn't produce a successful result, and an exception thrown by the interceptor doesn't change the query outcome.

This example subscribes to `Result` events and prints the outcome:

```csharp
using System;
using NextORM.Core;

public sealed class PreparationLogger : IQueryPreparationInterceptor
{
    public QueryPreparationEvents Events => QueryPreparationEvents.Result;

    public void OnPreparation(in QueryPreparationObservation observation)
        => Console.WriteLine($"Query preparation: {observation.Outcome}");
}
```

### Register a query preparation interceptor

To register an instance, call `AddPreparationInterceptor` on the builder before creating the context:

```csharp
var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .AddPreparationInterceptor(new PreparationLogger());

using var session = builder.CreateDataSession();
```

To resolve the interceptor from dependency injection (DI), register the implementation as a service and call `AddInterceptor<T>()` in the context configuration:

```csharp
services.AddScoped<PreparationLogger>();

services.AddNextOrmSession(b => b
    .UseSqliteSession(connectionString)
    .AddInterceptor<PreparationLogger>());
```

Both registrations apply to the contexts the builder creates. An existing `DataSession` has no method for adding a preparation interceptor.

## A query interceptor

Use `IQueryInterceptor` to log executed SQL, measure command duration, record provider errors, or set provider-specific command options such as a timeout. Its callbacks cover ordinary SQL commands, including mutations, and don't observe SQL batch execution. For batches, see [Trace SQL batches](06-telemetry.md#trace-sql-batches).

### Implement the command callbacks

Each command callback receives [`CommandEventData`](xref:NextORM.Core.CommandEventData) and the `DbCommand`. The interface provides default no-op implementations, so you only need to implement the callbacks you use:

| Callback | When NextORM calls it |
|---|---|
| `CommandInitialized` | After creating a command and binding its parameters. This includes the first use on a connection of a plan cached on another connection. Reusing a command on the same connection doesn't trigger it; an uncached mutation command triggers it on each execution. |
| `CommandExecuting` | Immediately before each execution, with the parameter values bound for that invocation. |
| `CommandExecuted` | After the provider executes the command successfully. The callback receives the elapsed `TimeSpan`. For reader commands, this ends when the provider returns the reader, before rows are consumed. |
| `CommandFailed` | When execution throws. The callback receives the provider exception, which NextORM then rethrows unchanged. |

Use `CommandInitialized` for settings such as a timeout. Don't change `CommandText`: NextORM can reuse the command on the same connection.

This example prints the SQL before execution, the elapsed time on success, and the exception type on failure:

```csharp
using System;
using System.Data.Common;
using NextORM.Core;

public sealed class TimingInterceptor : IQueryInterceptor
{
    public void CommandExecuting(CommandEventData eventData, DbCommand command)
        => Console.WriteLine($"executing: {eventData.Sql}");

    public void CommandExecuted(
        CommandEventData eventData, DbCommand command, TimeSpan elapsed)
        => Console.WriteLine($"executed in {elapsed.TotalMilliseconds:F1} ms");

    public void CommandFailed(
        CommandEventData eventData, DbCommand command, Exception exception)
        => Console.WriteLine($"failed: {exception.GetType().Name}");
}
```

### Register a query interceptor

To apply an instance to every context the builder creates, call `AddInterceptor` on the builder:

```csharp
var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .AddInterceptor(new TimingInterceptor());

using var session = builder.CreateDataSession();
```

To resolve the interceptor from DI, register its type and use `AddInterceptor<T>()`:

```csharp
services.AddScoped<TimingInterceptor>();

services.AddNextOrmSession(b => b
    .UseSqliteSession(connectionString)
    .AddInterceptor<TimingInterceptor>());
```

To register an instance for one existing context, call `session.AddInterceptor(new TimingInterceptor())` on a `DataSession`. This method isn't part of `IDataSession`.

## A connection interceptor

Use `IConnectionInterceptor` to observe when the context opens its connection, for example to log the data source or count connection opens.

### Implement the connection callbacks

NextORM calls `ConnectionOpening` immediately before opening the connection and `ConnectionOpened` after a successful open. Both receive [`ConnectionEventData`](xref:NextORM.Core.ConnectionEventData), whose `Connection` property is the `DbConnection`. Both have default no-op implementations.

The callbacks apply to synchronous and asynchronous opens. They don't fire for queries that reuse an already open connection.

This example prints the connection type before opening and the data source after opening:

```csharp
using System;
using NextORM.Core;

public sealed class AuditConnectionInterceptor : IConnectionInterceptor
{
    public void ConnectionOpening(ConnectionEventData eventData)
        => Console.WriteLine($"opening {eventData.Connection.GetType().Name}");

    public void ConnectionOpened(ConnectionEventData eventData)
        => Console.WriteLine($"opened {eventData.Connection.DataSource}");
}
```

### Register a connection interceptor

To apply an instance to every context the builder creates, call `AddInterceptor` on the builder:

```csharp
var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .AddInterceptor(new AuditConnectionInterceptor());

using var session = builder.CreateDataSession();
```

To resolve the interceptor from DI, register its type and use `AddInterceptor<T>()`:

```csharp
services.AddScoped<AuditConnectionInterceptor>();

services.AddNextOrmSession(b => b
    .UseSqliteSession(connectionString)
    .AddInterceptor<AuditConnectionInterceptor>());
```

To register an instance for one existing context, call `session.AddInterceptor(new AuditConnectionInterceptor())` on a `DataSession`. This method isn't part of `IDataSession`.

## Registration rules

`AddInterceptor<T>()` and `AddInterceptor(Type)` require a DI-backed builder. The builder resolves the supplied service type once per context creation from its own scope. The container controls the interceptor's lifetime and disposes it.

The supplied type must be a closed reference type implementing at least one interceptor interface. An open generic or value type throws `ArgumentException`; a `null` type throws `ArgumentNullException`. A resolved instance joins every pipeline for which it implements the interface.

The builder deduplicates instances by their runtime type and type registrations by the supplied service type. The first registration for a given key wins, even when you mix instance and type registrations. Within each pipeline, NextORM calls the interceptors in registration order. Interceptors added directly to a context run after the builder-configured interceptors.

With a standalone builder, a type registration causes `CreateDataSession()` to throw `InvalidOperationException` before it invokes the context factory. This also applies to the EF Core bridge (`CreateNextOrmContext`): pass an instance to the builder in `configure`. With a DI-backed builder, an unregistered service type fails during service resolution, also before the factory runs.

If you share one interceptor instance across contexts, its callbacks can run concurrently. Keep only one active operation per context and per connection. Adding a command or connection interceptor to a context doesn't change the callbacks already selected for an event.

## Limitations

* These interceptors apply to SQL contexts. `InMemoryDataSession` doesn't invoke them.
* Command callbacks don't observe SQL batch execution. See [Trace SQL batches](06-telemetry.md#trace-sql-batches).
* There is no exception translation interceptor. To map a provider exception to an application exception, handle it around the terminal operation. For a streaming query, handle it during enumeration.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DOB-002`](../features/index.md#dob-002) | Intercept commands with `IQueryInterceptor` |
| [`DOB-003`](../features/index.md#dob-003) | Intercept connection opening with `IConnectionInterceptor` |
| [`DOB-004`](../features/index.md#dob-004) | Observe query preparation with `IQueryPreparationInterceptor` |

## See also

* [Entity access authorization](../advanced/entity-access.md)
* [Telemetry and tracing](06-telemetry.md)
* [Connections](01-connections.md)
* [Plan cache and query reuse](../engine/03-plan-cache-and-reuse.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
* [API reference](../advanced/api-reference.md)
