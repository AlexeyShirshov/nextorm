# Migrate to the Session API

If your application already uses NextORM, use this guide to move provider
registration and repository access to the Session API. This migration doesn't
change your database schema.

## Before you begin

Use matching core and provider packages that expose the Session API. Check how
your application registers the provider and who owns its connection or client.
Keep the same connection settings, scope, and owner during the migration.

## Choose the corresponding API

| Compatibility API | Session API |
|---|---|
| `IDataContext`, `DataContext` | `IDataSession`, `DataSession` |
| `SqliteDataContext`, `PostgresDataContext`, `SqlServerDataContext` | `SqliteDataSession`, `PostgresDataSession`, `SqlServerDataSession` |
| `MySqlDataContext`, `MariaDbDataContext`, `ClickHouseDataContext` | `MySqlDataSession`, `MariaDbDataSession`, `ClickHouseDataSession` |
| `InMemoryDataContext` | `InMemoryDataSession` |
| `RepositoryContext.DataContext`, `IRepository<T>.DataContext` | `RepositoryContext.Session`, `IRepository<T>.Session` |
| `AddNextOrmContext`, `AddKeyedNextOrmContext` | `AddNextOrmSession`, `AddKeyedNextOrmSession` |
| `CreateDataContext` | `CreateDataSession` |

`RepositoryContext` and `DataContextBuilder` keep their names. The table
describes corresponding entry points, not interchangeable signatures:
`IDataSession` exposes entity query entry through `From<T>()`; extensions
requiring `IDataContext`, such as prepared-command execution with an explicit
provider argument, still take `IDataContext`.

## Migrate registration and calls

1. For SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse, or in-memory,
   change the registration and builder selection together. For example, with
   an existing SQLite file, replace:

   ```csharp
   services.AddNextOrmContext(b => b.UseSqlite(databasePath));
   ```

   With:

   ```csharp
   services.AddNextOrmSession(b => b.UseSqliteSession(databasePath));
   ```

   Outside DI, pair `UseSqliteSession(databasePath)` with `CreateDataSession()`.
   Don't combine a legacy `Use…` with `CreateDataSession`: the two creation
   methods read different factory slots. For MongoDB and Valkey, see
   [compatible provider registration](../connecting-providers/overview.md#compatible-provider-registration).
2. Change the application context constructor to take `IDataSession` and pass
   it to `base(session)`. Use `app.Session.From<Customer>()` or start from a
   named repository such as `app.Customers.Query()`. Keep a compatibility
   `DataContext` access for operations that still require the old contract.
3. Verify the migration in an active scope. Resolve `IDataSession`, check it
   is the same object as `app.Session` and `app.Customers.Session`, and run
   a representative read. The context and repositories borrow the session;
   the DI scope disposes it. If you create it yourself, dispose it yourself.

See [connection ownership](../infrastructure/01-connections.md) and
[dependency injection](04-dependency-injection.md) for lifetime details.
This change adds no change tracking or implicit unit of work.

## Compatibility and rollback

This layer is additive. Existing source can keep the old registrations,
constructors, and properties; existing binaries can continue to bind to
those members. The layer doesn't change wire protocols, stored data, or
schema and doesn't require a breaking-version increment by itself.
`PublicAPI.Unshipped.txt` records API additions; it doesn't announce a
release or assign a version. No removal of the compatibility API is scheduled
by this change.

To roll back the application migration, restore your old registration and
provider arguments together. Don't register both paths expecting them to
share one instance: `IDataContext` and `IDataSession` are different service
keys, and independently registering both paths can create two providers.
