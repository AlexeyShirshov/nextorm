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
context. Ordinary queries, including `ToList()`, buffer their results.

## Read a large field in chunks

With `UsePgInline`, select one `bytea` or text column. Use `ToStream()` or
`ToStreamAsync(cancellationToken)` for binary data, and `ToTextReader()` or
`ToTextReaderAsync(cancellationToken)` for text. Read the field before issuing
another command on the same engine session. Dispose the stream or text reader
even if you stop reading early.

For example, to copy the binary field of one row to a caller-owned stream:

```csharp
using var field = await ctx.From("attachments")
    .Where(row => row.GetInt32("id") == attachmentId)
    .Select(row => row.GetBytes("content"))
    .ToStreamAsync(cancellationToken);
await field.CopyToAsync(destination, cancellationToken);
```

The stream is forward-only. A SQL `NULL` isn't an empty stream: the fluent
terminal rejects `NULL`, while an empty non-null value yields no bytes or
characters. With a sequential data reader, use `IsDBNull` before opening
the field. Dispose the reader after cancellation before using the session
again. Releasing a field reader doesn't commit, roll back, or dispose a
transaction owned by the caller.

For application code, use the fluent terminals in the `UsePgInline` example
above. The native executor's `Stream` and `StreamAsync` methods are internal
implementation details, not public entry points. The executor requires the
single streamed field to come last in projections that also contain scalar
columns. It doesn't retry unsupported shapes as buffered queries. Row
streaming without a LOB projection retains its ordinary behavior.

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

## Explicit xid8 parameters in raw SQL

On the raw routes (`ExecuteRaw`/`ExecuteProcedure` and their async forms), pass an
explicitly typed xid8 parameter from PgInline instead of replacing it with a plain
CLR value:

```csharp
using var result = session.ExecuteRaw(
    "select pg_typeof(@p)::text as t",
    new ProcedureParameter("p", PgInline.PgParameter.Xid8(42UL)));
```

- The argument carries its own type: it is transmitted as `pg_catalog.xid8`
  (OID 5069), determined by the argument itself, without a SQL cast or other
  typing context in your statement.
- A plain CLR `ulong` keeps its previous behaviour on the same routes and is
  still bound as xid8. It does not substitute for the explicit form.
- Only `PgInline.PgParameter.Xid8` is accepted this way. Any other
  `PgParameter` is still refused.
- `TypeName` is not accepted on this route and does not select the type;
  `DbType` does not choose the parameter type either.
- Passing an explicit xid8 parameter through `FromSql`/`WithSql` is not part
  of this support; it applies to raw binding.

## Limitations

PgInline `0.1.13` buffers ordinary query results before the context reads them.
`WriteJson` and `WriteCsv` export flat projections to an output stream, but
don't opt into sequential field reading. The context doesn't support
PostgreSQL bulk loading through `COPY`; use `Portable` mode for bulk inserts.

Use named `@name` parameters for the verified `FromSql` and `WithSql` forms. Direct positional `$n` parameters are outside the contract. Numeric `AVG` is supported; the pinned PostgreSQL 17.5 engine has no native `avg(timestamp)` overload.

Npgsql-specific stored procedure features aren't part of the PgInline contract. PgInline rejects unsupported parameter types. Don't assume an arbitrary PostgreSQL result type maps to the CLR type you need. Only one transaction can be active on the engine session at a time.

See the [feature matrix](../features/feature-matrix.md) for the verified forms. PgInline marks don't imply full parity with the Npgsql-based PostgreSQL provider.

## See also

- [PostgreSQL provider](postgres.md)
- [Provider overview](overview.md)
- [`PgInlineDataSession`](xref:NextORM.Postgres.PgInlineDataSession)
