# Logging

> Wire an `ILoggerFactory` to the [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) to capture the executed SQL, parameter values and connection lifecycle messages.

**Prerequisites:** [Connections](01-connections.md) · [Dependency injection](../getting-started/04-dependency-injection.md) · [Query reuse](../engine/03-plan-cache-and-reuse.md).

## Overview

Logging is configured per context through the [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder): `UseLoggerFactory(ILoggerFactory)` enables it, and `LogSensitiveData(bool)` decides whether parameter values may appear in the output. The `Use…` provider extensions and the options-based DI registration both return the same builder, so logging configuration is provider-independent.

## Wiring an `ILoggerFactory`

Set a factory on the [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder); the context creates its loggers in the constructor.

```csharp
using Microsoft.Extensions.Logging;

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.AddConsole().SetMinimumLevel(LogLevel.Debug);
});

var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(false);

using var session = builder.CreateDataSession();
```

## The three loggers

The factory creates three loggers. The following table shows each logger's category and purpose:

| Member | Category | Purpose |
|---|---|---|
| [`Logger`](xref:NextORM.Core.QueryCommand.Logger) | the context type (for example `nextorm.sqlite.SqliteDataSession`) | connection and command messages. Exposed on [`IContextEnvironment`](xref:NextORM.Core.IContextEnvironment). |
| `CommandLogger` | the [`QueryCommand`](xref:NextORM.Core.QueryCommand) type | attached to the commands built by [`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)) / `From(...)`. Exposed on [`IContextEnvironment`](xref:NextORM.Core.IContextEnvironment). |
| [`ResultSetEnumeratorLogger`](xref:NextORM.Core.InMemoryDataSession.ResultSetEnumeratorLogger) | `NextORM.Core.ResultSetEnumerator` | streaming lifecycle messages (`Trace` on `MoveNext`, `Debug` when opening the connection or disposing the reader). Internal. |

## [`LogSensitiveData`](xref:NextORM.Core.DataSessionBuilder.LogSensitiveData(System.Boolean))

`LogSensitiveData(bool)` controls whether parameter values and the connection string are written. It defaults to `false`:

* the SQL is logged at `Debug` as `Executing query: {sql}`;
* with `LogSensitiveData(false)`, a parameterised query additionally logs `Use LogSensitiveData to see param values`;
* with `LogSensitiveData(true)`, every parameter name and value is logged, and connection creation logs `Creating connection with {connStr}` instead of just `Creating connection`.

Turn it on only when the log sink is trusted: parameter values may contain personal data.

## Command logging

Buffered terminals ([`ToList`](xref:NextORM.Core.EntityBuilderExtensions.ToList``1(NextORM.Core.EntityBuilder{``0},System.ReadOnlySpan{System.Object})), [`First`](xref:NextORM.Core.EntityBuilderExtensions.First``1(NextORM.Core.EntityBuilder{``0})), [`ExecuteScalar`](xref:NextORM.Core.QueryCommand`1.ExecuteScalar(System.ReadOnlySpan{System.Object})), ...) log the command through [`Logger`](xref:NextORM.Core.QueryCommand.Logger) before executing it. Streaming terminals use [`ResultSetEnumeratorLogger`](xref:NextORM.Core.InMemoryDataSession.ResultSetEnumeratorLogger), which also emits `Move next` at `Trace`. Both paths are at `Debug`, so the log level of the configured factory must allow `Debug` for anything to appear:

```csharp
var builder = new DataSessionBuilder()
    .UseSqlServerSession(connectionString)
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(true); // includes parameter values in the output
```

## Provider differences

Logging behaves the same across every provider; only the connection type differs. See
[Connections: provider differences](01-connections.md#provider-differences).

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DOB-001`](../features/index.md#dob-001) | Log executed SQL commands |

## See also

* [Telemetry](06-telemetry.md)

* [Connections](01-connections.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
* [Query reuse: plan cache and `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
* [Documentation index](../index.md)

---

Source: `src/nextorm.core/DI/DataSessionBuilder.cs:20` ([`UseLoggerFactory`](xref:NextORM.Core.DataSessionBuilder.UseLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory))).
