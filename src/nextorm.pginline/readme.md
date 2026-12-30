# Nextorm embedded PostgreSQL provider

Install `nextorm.pginline` to run Nextorm queries on embedded PostgreSQL without Npgsql or `nextorm.postgres`:

```csharp
using var session = new DataSessionBuilder()
    .UsePgInline(dataDirectory)
    .CreateDataSession();

var rows = session.From<Item>().Where(x => x.Id == 42).ToList();
```

`UsePgInline(dataDirectory)` works exactly like `UseSqliteSession(filepath)`: the builder creates a `PgInlineDataSession` that owns the embedded engine for the data directory and executes the ordinary fluent query and mutation API against it. Contexts for the same directory in a process share the one embedded engine; disposing a context releases its share and the engine is disposed when the last sharing context is disposed.

Transactions use the ordinary context transaction API (`ITransactionManager.BeginTransaction()` / `BeginTransactionAsync()`, commit, rollback, savepoints). Results are buffered by the engine rather than streamed.

Existing consumers of `nextorm.postgres` can keep their package reference and existing source imports. The public PgInline types now live in `nextorm.pginline.dll` and are forwarded from `nextorm.postgres.dll`; reflection that enumerates only types defined in the old assembly will no longer list them.
