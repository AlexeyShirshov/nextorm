# PgInline provider

> Use `nextorm.pginline` to run Nextorm queries and mutations on embedded PostgreSQL in your process, without Npgsql or an external server.

**Before you begin:** [Provider overview](overview.md) · [PostgreSQL provider](postgres.md) · [Quickstart](../getting-started/02-quickstart.md)

## Install the provider

Install `nextorm.pginline` instead of `nextorm.postgres` when you want an embedded
PostgreSQL engine without Npgsql:

```sh
dotnet add package nextorm.pginline
```

## Configure the context

`UsePgInline(dataDirectory)` works exactly like `UseSqliteSession(filepath)` for SQLite: pass the
embedded engine's data directory (created when missing) to the builder, and the created
[`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession) executes the ordinary fluent
API against the embedded engine in your process. No separate executor object and no
`PostgresSqlDataSession` planning context are involved. The database schema must exist before
you execute a mapped query.

```csharp
using var session = new DataSessionBuilder()
    .UsePgInline(dataDirectory)
    .CreateDataSession();

var rows = session.From<Item>().Where(x => x.Id == 42).ToList();
```

The statement text and parameter values come through the same PostgreSQL planner as the Npgsql
path, but execution reaches only the PgInline engine API — no Npgsql connection participates,
and `nextorm.core` has no PgInline dependency. Queries, terminals (`Any`, `Count`, `First`,
`Single`), inserts, updates and deletes — with or without `RETURNING` — all run through the
context, and results are buffered by the engine rather than streamed.

## Insert, update and delete with RETURNING

```csharp
var names = session.CreateInsertBuilder<Item>()
    .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
    .Returning(x => x.Name)
    .ToList();

var updatedNames = session.CreateUpdateBuilder<Item>()
    .Set(x => x.Name, newName)
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();

var deletedNames = session.CreateDeleteBuilder<Item>()
    .Where(x => x.Id == targetId)
    .Returning(x => x.Name)
    .ToList();
```

## Transactions

Transactions are the ordinary context transactions on the engine session owned by the context:

```csharp
var transactions = (ITransactionManager)session;
using (var transaction = transactions.BeginTransaction())
{
    session.CreateInsertBuilder<Item>()
        .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
        .Insert();

    var seen = session.From<Item>().Where(x => x.Id == 44).ToList(); // sees the uncommitted row
    transaction.Commit(); // or transaction.Rollback()
}
```

Savepoints use the same transaction manager (`CreateSavepoint(name)`,
`RollbackToSavepoint(name)`, `ReleaseSavepoint(name)`). The asynchronous forms mirror them:
`await transactions.BeginTransactionAsync()`, `await ... .ToListAsync(cancellationToken)`, and
`await transaction.CommitAsync(cancellationToken)` / `RollbackAsync(cancellationToken)`. One
transaction is active at a time on the context; beginning a second one while it is active is
refused.

## Ownership and engine lifetime

Contexts for one data directory in a process share one embedded engine: creating a second
context reuses the live engine, and disposing a context releases its share — the engine is
disposed when the last sharing context is disposed, after which a later context can reopen the
same directory in the same process. All sharing contexts execute on the one engine session, so
commands are dispatched sequentially by the engine and at most one transaction is active on the
shared session at a time.

## Limitations

Results are buffered (no streaming or LOB streaming), and the surface is the ordinary context API
over the buffered engine results: `COPY` bulk paths and stored-procedure-specific driver features
of the Npgsql provider are not part of it. Parameter binding covers the scalar value types
(integral, floating-point, decimal, boolean, string, Guid, date/time, `byte[]` and JSON values);
unsupported parameter or result types fail loudly instead of being silently converted. One
transaction is active at a time; nested or concurrent transactions are refused.

## See also

- [PostgreSQL provider](postgres.md)
- [Provider overview](overview.md)
- [`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession)
