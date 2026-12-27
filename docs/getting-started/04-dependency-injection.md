# Dependency injection

> Register a scoped NextORM session with `AddNextOrmSession`, or retain an existing `AddNextOrmContext` registration.

**Prerequisites:** [Installation](01-installation.md) · [Quickstart](02-quickstart.md).

## Register a session

For SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse, or in-memory,
use `AddNextOrmSession` to register a session. For an existing SQLite file:


```csharp
services.AddNextOrmSession(b => b.UseSqliteSession(databasePath));
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var session = scope.ServiceProvider.GetRequiredService<IDataSession>();
```

This route creates the builder inside the factory, calls `CreateDataSession()`,
and registers `IDataSession`, not `IDataSession` or a separate
`DataSessionBuilder`. For multiple sessions, use `AddKeyedNextOrmSession` and
resolve `IDataSession` with the same key. If the container can construct `T`,
`AddNextOrmSession<T>()` registers `T` and `IDataSession` as the same scoped
instance. Disposal of `T` must be idempotent.

The remaining sections describe the retained `AddNextOrmContext` API. Don't
mix its factory settings with the Session API; see
[Migrate to the Session API](06-data-session-migration.md).

## Overview

Use the options path to configure a SQL provider with `Use…`. Use the type path when the container can
construct the context directly, as it can with
[`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession). Both paths are available through
[`ServiceCollectionExtensions`](xref:NextORM.Core.ServiceCollectionExtensions) in
[`NextORM.Core`](xref:NextORM.Core), and work with any
`Microsoft.Extensions.DependencyInjection` container.

The options path registers a scoped [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) and an
[`IDataSession`](xref:NextORM.Core.IDataSession) factory. The factory calls
[`CreateDataSession`](xref:NextORM.Core.DataSessionBuilder.CreateDataSession). The type path registers
the concrete context as scoped and forwards `IDataSession` to that instance. The container constructs
`TContext`, so it must be able to resolve the context's constructor.

These registrations guarantee:

* a concrete context type is registered **once per scope**, and resolving the concrete type and
  [`IDataSession`](xref:NextORM.Core.IDataSession) yields the **same instance**;
* the options delegate is **mandatory** for factory-based registration - passing `null` throws
  `ArgumentNullException` at registration time, not at resolution time;
* the [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) itself is scoped, so every scope gets a fresh builder.

Keyed variants ([`AddKeyedNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddKeyedNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder},System.Object))) register the builder and [`IDataSession`](xref:NextORM.Core.IDataSession) under a service key,
so several differently-configured contexts can coexist.

## Registering a context

For a SQL provider, configure the builder in the options delegate:

```csharp
var services = new ServiceCollection();

services.AddNextOrmContext(builder => builder.UseSqlite("app.db"));

```

Use the `IServiceProvider` overload when the provider configuration needs another service, such as an
`ILoggerFactory`:

```csharp
services.AddNextOrmContext((sp, builder) =>
{
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
    builder
        .UseSqlServer(connectionString)
        .UseLoggerFactory(loggerFactory);
});
```

Use keyed registrations when an application needs multiple differently configured contexts:

```csharp
services.AddKeyedNextOrmContext(builder => builder.UsePostgres(reportingConnectionString), "reporting");
services.AddKeyedNextOrmContext<InMemoryDataSession>("audit"); // generic keyed type path
```

Build the provider after registering both contexts, then resolve a keyed context from a scope:

```csharp
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var reporting = scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("reporting");
```

The options path registers only [`IDataSession`](xref:NextORM.Core.IDataSession) and the scoped
[`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder). It does not register a concrete provider
type such as [`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession),
[`SqlServerDataSession`](xref:NextORM.SqlServer.SqlServerDataSession), or
[`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession). Resolve `IDataSession` from this
path.

For a context the container can construct directly, use the type path. Resolving the concrete type and
`IDataSession` in the same scope returns the same instance:

```csharp
var typeServices = new ServiceCollection();
typeServices.AddNextOrmContext<InMemoryDataSession>();

using var typeProvider = typeServices.BuildServiceProvider();
using var typeScope = typeProvider.CreateScope();

var viaInterface = typeScope.ServiceProvider.GetRequiredService<IDataSession>();
var viaConcrete = typeScope.ServiceProvider.GetRequiredService<InMemoryDataSession>();
// viaInterface and viaConcrete are the same instance
```

## DI-registered interceptors

An interceptor can be registered by its service type instead of a pre-built instance; the builder resolves it from the scope that created the builder:

```csharp
services.AddScoped<TimingInterceptor>();

services.AddNextOrmContext(builder => builder
    .UseSqlite("app.db")
    .AddInterceptor<TimingInterceptor>()); // or .AddInterceptor(typeof(TimingInterceptor))
```

Resolution happens once per context creation, so scoped, singleton and transient lifetimes are honoured and the container keeps ownership of disposal. A type registration requires a DI-backed builder - it fails at `CreateDataSession()` on a standalone builder, and a service that is not registered fails with the container's own `GetRequiredService` error before the context factory runs. See [Interceptors](../infrastructure/02-interceptors.md) for ordering, deduplication and the error contract.

## Configuring the builder directly

[`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) can also be used without a container - this is exactly what the DI factory calls:

```csharp
var builder = new DataSessionBuilder()
    .UseSqlite("app.db")
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(false);

using var dataSession = builder.CreateDataSession();
// Without a Use… call (or an assigned Factory) CreateDataSession() throws
// InvalidOperationException("Session is not set").
```

| Member | Purpose |
|---|---|
| [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory) | `Func<DataSessionBuilder, IDataSession>`; set by the `Use…` extensions, or assign your own to bypass providers. |
| `UseLoggerFactory(ILoggerFactory)` | Creates the context, command and enumerator loggers from the factory. |
| `LogSensitiveData(bool)` | Controls whether parameter values are written to the logs. |
| [`CreateDataSession`](xref:NextORM.Core.DataSessionBuilder.CreateDataSession) | Invokes [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory); throws `InvalidOperationException("Session is not set")` when no provider was configured. |

The provider extensions ([`UseSqlite`](xref:NextORM.Sqlite.SqliteDataSessionOptionsBuilderExtensions.UseSqlite(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection))/[`UseSqlServer`](xref:NextORM.SqlServer.SqlServerDataSessionOptionsBuilderExtensions.UseSqlServer(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection))/[`UsePostgres`](xref:NextORM.Postgres.PostgresDataSessionOptionsBuilderExtensions.UsePostgres(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)), in the provider packages) each accept
either a connection string or a `DbConnection`:

```csharp
builder.UseSqlite("app.db");              // context creates and owns the connection
builder.UseSqlite(connection);            // context reuses the supplied connection
builder.UseSqlServer("Server=localhost;Database=app;Trusted_Connection=True;");
builder.UsePostgres("Host=localhost;Database=app");
```

A context created from a supplied connection leaves that connection open when the context is disposed;
a context that created its own connection closes it. In `DEBUG` builds `UseSqlite(string)` also
verifies that the file exists.

## Lifetimes

| Registration | Service | Lifetime | Notes |
|---|---|---|---|
| [`AddNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder})) | `T` | scoped | once per scope |
| [`AddNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder})) | [`IDataSession`](xref:NextORM.Core.IDataSession) | scoped | forwards to the same `T` instance |
| `AddNextOrmContext(Action<…>)` | [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) | scoped | built fresh per scope |
| `AddNextOrmContext(Action<…>)` | [`IDataSession`](xref:NextORM.Core.IDataSession) | scoped | `builder.CreateDataSession()` |
| `AddKeyedNextOrmContext(…, key)` | keyed [`IDataSession`](xref:NextORM.Core.IDataSession) / [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) | scoped | resolved with the key |

Because [`IDataSession`](xref:NextORM.Core.IDataSession) is scoped and implements `IDisposable`/`IAsyncDisposable`, disposing the scope
disposes the context (and, for contexts that own it, the connection). Do not resolve contexts from the
root provider - always create a scope.

## Provider differences

[`UseLoggerFactory`](xref:NextORM.Core.DataSessionBuilder.UseLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory)) and [`LogSensitiveData`](xref:NextORM.Core.DataSessionBuilder.LogSensitiveData(System.Boolean)) behave identically across providers; only the `Use…` extension
that selects the provider differs.

| Provider | Extension | Overloads |
|---|---|---|
| SQLite | [`UseSqlite`](xref:NextORM.Sqlite.SqliteDataSessionOptionsBuilderExtensions.UseSqlite(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string filepath`, `DbConnection` |
| libSQL | [`UseLibSql`](xref:NextORM.LibSql.LibSqlDataSessionOptionsBuilderExtensions.UseLibSql(NextORM.Core.DataSessionBuilder,System.String)) | `string connectionString`, parameterless (routed/sharded) |
| SQL Server | [`UseSqlServer`](xref:NextORM.SqlServer.SqlServerDataSessionOptionsBuilderExtensions.UseSqlServer(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| PostgreSQL | [`UsePostgres`](xref:NextORM.Postgres.PostgresDataSessionOptionsBuilderExtensions.UsePostgres(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| MySQL | [`UseMySql`](xref:NextORM.MySql.MySqlDataSessionOptionsBuilderExtensions.UseMySql(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| MariaDB | [`UseMariaDb`](xref:NextORM.MariaDb.MariaDbDataSessionOptionsBuilderExtensions.UseMariaDb(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| ClickHouse | [`UseClickHouse`](xref:NextORM.ClickHouse.ClickHouseDataSessionOptionsBuilderExtensions.UseClickHouse(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| In-memory | none | register [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) directly or assign [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory) |

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DCX-002`](../features/index.md#dcx-002) | `IDataSession` registration with dependency injection |

## See also

* [Installation](01-installation.md)
* [Quickstart](02-quickstart.md)
* [Entities and metadata](03-entities-and-metadata.md)
* [Logging](../infrastructure/04-logging.md)
* [Documentation index](../index.md)

---

Source: `tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:13`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:43`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:58`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:71`;
`src/nextorm.core/DI/ServiceCollectionExtensions.cs:73`;
`src/nextorm.core/DI/DataSessionBuilder.cs:20`;
`src/nextorm.sqlite/DI/SqliteDataSessionOptionsBuilderExtensions.cs:8`;
`src/nextorm.sqlserver/DI/SqlServerDataSessionOptionsBuilderExtensions.cs:8`;
`src/nextorm.postgres/DI/PostgresDataSessionOptionsBuilderExtensions.cs:8`.
