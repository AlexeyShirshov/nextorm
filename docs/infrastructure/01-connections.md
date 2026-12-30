# Connections

> See how NextORM acquires, reuses and disposes the database connection, and how the connection-lifecycle role differs from the context itself.

**Prerequisites:** [Quickstart](../getting-started/02-quickstart.md) · [Dependency injection](../getting-started/04-dependency-injection.md) · [Query reuse](../engine/03-plan-cache-and-reuse.md).

## Session connection ownership

When you construct `SqliteDataSession` with a connection string, the session
owns the connection it creates. When you supply a `DbConnection`, you keep
ownership. Likewise, `UseSqliteSession` accepts a file path or borrowed
connection, and `CreateDataSession()` returns `IDataSession`. Dispose sessions
you create yourself. The DI scope disposes a session registered through
`AddNextOrmSession`. A `RepositoryContext` doesn't dispose its session.
The retained context API follows the same ownership rules.

## Overview

The SQL providers ([`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession), [`SqlServerDataSession`](xref:NextORM.SqlServer.SqlServerDataSession), and [`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession)) derive from [`DataSession`](xref:NextORM.Core.DataSession). `DataSession` implements both [`IDataSession`](xref:NextORM.Core.IDataSession) and [`IConnectionManager`](xref:NextORM.Core.IConnectionManager).

Choose how the context gets its connection based on ownership: when you pass a connection string, the
context creates and owns the connection; when you pass a `DbConnection`, you own it. The in-memory
provider implements only [`IDataSession`](xref:NextORM.Core.IDataSession) because it has no connection.

## Connection string vs supplied connection

Choose a connection string when the context should create and own the connection. Supply a
`DbConnection` when your code should own and manage it. Each SQL provider exposes both constructors,
and the `Use…` builder extensions wrap them:

```csharp
// A: the context creates and owns the connection from the string.
using var owned = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());

// B: the caller owns the connection; the context reuses this exact instance.
using var supplied = new SqliteConnection("Data Source=app.db");
using var reused = new SqliteDataSession(supplied, new DataSessionBuilder());

// Equivalent through the builder:
var builderA = new DataSessionBuilder().UseSqliteSession("app.db");
var builderB = new DataSessionBuilder().UseSqliteSession(supplied);
```

[`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString) returns the string the context was built with, or the supplied connection's own [`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString) when the context was built from a connection:

```csharp
using var session = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());
session.ConnectionString; // "Data Source=:memory:"

using var supplied = new SqliteConnection("Data Source=:memory:");
using var ctx2 = new SqliteDataSession(supplied, new DataSessionBuilder());
ctx2.ConnectionString; // supplied.ConnectionString
```

## Connection reuse

[`GetConnection`](xref:NextORM.Core.DataSession.GetConnection) creates the connection on first access and returns the **same** instance on every subsequent call. [`EnsureConnectionOpen`](xref:NextORM.Core.DataSession.EnsureConnectionOpen) opens it if it is closed; `EnsureConnectionOpenAsync(CancellationToken)` is the cancellable asynchronous form. For example, repeated calls return the same instance:

```csharp
using var session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());

session.EnsureConnectionOpen();

bool same = ReferenceEquals(session.GetConnection(), session.GetConnection()); // true
```

Because the connection is reused, a supplied connection is the way to keep a per-connection database alive. A SQLite `:memory:` database is scoped to its connection, so a table created through a supplied connection is visible to the context only because the context runs on that very connection:

```csharp
using var supplied = new SqliteConnection("Data Source=:memory:");
supplied.Open();

using (var setup = supplied.CreateCommand())
{
    setup.CommandText = "create table simple_entity (id integer primary key);" +
                        "insert into simple_entity (id) values (42);";
    setup.ExecuteNonQuery();
}

using var session = new SqliteDataSession(supplied, new DataSessionBuilder());
var rows = session.From<ISimpleEntity>().Select(x => x.Id).ToList(); // [42]
```

## Disposal rules

* An **owned** connection (created from a connection string) is disposed by `Dispose()` / `DisposeAsync()`. Cached prepared commands that were bound to it are reset so they rebind on the next use.
* A **supplied** connection is never disposed by the context - it is left in whatever state it was in. The caller owns it.

These examples show the disposal behavior for each ownership model:

```csharp
var owned = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());
var ownedConn = owned.GetConnection();
owned.EnsureConnectionOpen();
owned.Dispose();
// ownedConn.State == ConnectionState.Closed

using var supplied = new SqliteConnection("Data Source=:memory:");
supplied.Open();
using (var session = new SqliteDataSession(supplied, new DataSessionBuilder()))
{
    session.EnsureConnectionOpen();
}
// supplied.State == ConnectionState.Open
```

Because [`IDataSession`](xref:NextORM.Core.IDataSession) is registered as scoped in DI and implements `IDisposable`/`IAsyncDisposable`, disposing the scope disposes an owned connection automatically. See [Dependency injection](../getting-started/04-dependency-injection.md).

## [`IConnectionManager`](xref:NextORM.Core.IConnectionManager)

Connection lifecycle is a separate role, deliberately not part of [`IDataSession`](xref:NextORM.Core.IDataSession), so a provider without a connection (the in-memory context) is not forced to implement a no-op:

```csharp
public interface IConnectionManager
{
    DbConnection GetConnection();
    void EnsureConnectionOpen();
    Task EnsureConnectionOpenAsync(CancellationToken cancellationToken = default);
}
```

[`DataSession`](xref:NextORM.Core.DataSession) implements it, so casting a context yields the same connection as the public [`GetConnection`](xref:NextORM.Core.DataSession.GetConnection):

```csharp
using var session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());
bool same = ReferenceEquals(((IConnectionManager)session).GetConnection(), session.GetConnection()); // true
```

## Transactions

A transaction is a separate role too, so a context without a connection (the in-memory one) does not
implement it. [`DataSession`](xref:NextORM.Core.DataSession) implements
[`ITransactionManager`](xref:NextORM.Core.ITransactionManager): start a transaction with
`BeginTransaction*`, or enlist in an existing ADO.NET transaction with `UseTransaction`.
Savepoints (`CreateSavepoint*`/`RollbackToSavepoint*`/`ReleaseSavepoint*`) run on the active transaction or
on one enlisted with `UseTransaction`, and never change its ownership.
SQLite, PostgreSQL, SQL Server and MySQL/MariaDB support it; ClickHouse rejects it and the in-memory
provider does not implement it. See [Transactions](../guide/23-transactions.md) for the full guide.

## Command timeout

Every command nextorm executes exposes the ADO.NET `DbCommand.CommandTimeout` (seconds). The default is the provider's: nextorm does not touch the property unless you configure a timeout.

Set a context-wide default with [`UseCommandTimeout`](xref:NextORM.Core.DataSessionBuilder.UseCommandTimeout(System.Int32)); it applies to every `SELECT`, DML and `ExecuteScalar` command of the contexts the builder creates:

```csharp
using var session = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .UseCommandTimeout(15)
    .CreateDataSession();
```

Override it for a single query with `WithCommandTimeout(seconds)` on the builder or on the built command ([`EntityBuilder<TEntity>`](xref:NextORM.Core.EntityBuilder`1), [`EntityBuilder`](xref:NextORM.Core.EntityBuilder) and [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1)):

```csharp
var ids = session.From<ISimpleEntity>()
    .WithCommandTimeout(5)          // this query only
    .Select(x => x.Id)
    .ToList();

var slowIds = session.From<ISimpleEntity>()
    .Select(x => x.Id)
    .WithCommandTimeout(120)        // on QueryCommand<T> too
    .ToList();
```

Notes:

* No call (`null`) and a value of zero or less keep the provider default; the property is not changed, so there is no cost when the setting is unused. `WithCommandTimeout(0)` clears the per-query override and inherits the context default.
* The resolved value is part of the plan-cache key, so two otherwise identical queries with different timeouts do not share a cached command and the timeout never leaks from one query to the next. Contexts with different [`UseCommandTimeout`](xref:NextORM.Core.DataSessionBuilder.UseCommandTimeout(System.Int32)) values do not share a cached plan either.
* The per-query override is available on read queries; DML commands and batches always use the context default.
* The in-memory context has no command and ignores the setting.
* Provider caveat: `ClickHouse.Driver` 1.4.0 exposes the inherited property, but an HTTP request is bounded by the connection `Timeout` (default two minutes), not `CommandTimeout`; the value has no effect there. See [Limitations](../advanced/limitations.md).

## Provider differences

The following table summarizes the connection type and provider-specific behavior:

| Provider | Connection type | Notes |
|---|---|---|
| SQLite | `SqliteConnection` | `OnConnectionCreated` registers the custom aggregate functions (`stdev`, `stdevp`, `var`, `varp`) for both created and supplied connections. |
| SQL Server | `SqlConnection` | No connection callback; a null parameter value is sent as `DBNull`. |
| PostgreSQL | `NpgsqlConnection` | No connection callback; a null parameter value is sent as `DBNull`. |
| MySQL | `MySqlConnection` | No connection callback; a null parameter value is sent as `DBNull`. |
| MariaDB | `MySqlConnection` | Uses the MySQL driver and dialect; a null parameter value is sent as `DBNull`. |
| ClickHouse | `ClickHouseConnection` | Parameters are sent as HTTP query parameters; a null value cannot have its ClickHouse type inferred, so set an explicit driver-level parameter type. |
| In-memory | none | [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) implements [`IDataSession`](xref:NextORM.Core.IDataSession) only and does not expose [`GetConnection`](xref:NextORM.Core.DataSession.GetConnection)/[`IConnectionManager`](xref:NextORM.Core.IConnectionManager). |

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DCX-001`](../features/index.md#dcx-001) | `IDataSession` and resource disposal |

## See also

* [Logging](04-logging.md)
* [Query reuse: plan cache and `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
* [Dependency injection](../getting-started/04-dependency-injection.md)
* [Quickstart](../getting-started/02-quickstart.md)
* [Documentation index](../index.md)

---

Source: `tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:24` (created connection),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:32` (stable across calls),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:40` (supplied instance),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:49` (supplied stays open),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:63` (owned is disposed),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:76` / `:84` ([`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString)),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:93` ([`IConnectionManager`](xref:NextORM.Core.IConnectionManager)),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:101` (SQLite functions on a supplied connection),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:116` (queries use the supplied connection);
`src/nextorm.core/DataSession/Roles/IConnectionManager.cs:10`,
`src/nextorm.core/DataSession/Roles/IContextEnvironment.cs:8`,
`src/nextorm.core/DataSession/DataSession.cs:106` ([`GetConnection`](xref:NextORM.Core.DataSession.GetConnection)),
`src/nextorm.core/DataSession/DataSession.cs:176` ([`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString)).
