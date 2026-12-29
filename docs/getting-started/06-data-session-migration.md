# Migrate to the Session API

If your application uses the `DataContext` API, use this guide to upgrade to
NextORM 1.3.1. The release removes the old type names and changes public
signatures. Update your source and rebuild dependent assemblies. The migration
doesn't change your database schema.

## Before you begin

Use matching core and provider packages that expose the Session API. Check how
your application registers the provider and who owns its connection or client.
Keep the same connection settings, scope, and owner during the migration.

## Choose the corresponding API

| Previous API | Session API |
|---|---|
| `IDataContext`, `DataContext` | `IDataSession`, `DataSession` |
| `DataContextBuilder` | `DataSessionBuilder` |
| `SqliteDataContext`, `PostgresDataContext`, `SqlServerDataContext` | `SqliteDataSession`, `PostgresDataSession`, `SqlServerDataSession` |
| `MySqlDataContext`, `MariaDbDataContext`, `ClickHouseDataContext` | `MySqlDataSession`, `MariaDbDataSession`, `ClickHouseDataSession` |
| `InMemoryDataContext` | `InMemoryDataSession` |
| `RepositoryContext.DataContext`, `IRepository<T>.DataContext` | `RepositoryContext.Session`, `IRepository<T>.Session` |
| `AddNextOrmContext`, `AddKeyedNextOrmContext` | `AddNextOrmSession`, `AddKeyedNextOrmSession` |
| `CreateDataContext` | `CreateDataSession` |

`RepositoryContext` keeps its name. Use `IDataSession` in method signatures
that accept a provider, including when you pass a session to a prepared command.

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

   Outside DI, use `new DataSessionBuilder().UseSqliteSession(databasePath).CreateDataSession()`.
   For other providers, see [Connecting to database providers](../connecting-providers/overview.md).
2. Change the application context constructor to take `IDataSession` and pass
   it to `base(session)`. Use `app.Session.From<Customer>()` or start from a
   named repository such as `app.Customers.Query()`.
3. Verify the migration in an active scope. Resolve `IDataSession`, check it
   is the same object as `app.Session` and `app.Customers.Session`, and run
   a representative read. The context and repositories borrow the session;
   the DI scope disposes it. If you create it yourself, dispose it yourself.

See [connection ownership](../infrastructure/01-connections.md) and
[dependency injection](04-dependency-injection.md) for lifetime details.
This change adds no change tracking or implicit unit of work.

## Compatibility and rollback

NextORM 1.3.1 is source- and binary-incompatible with the old API. Rebuild all
assemblies that reference it after updating the source. To roll back, restore
the previous package versions and their matching application code together.
