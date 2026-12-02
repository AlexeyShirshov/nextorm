# Connect to libSQL

Install `nextorm.libsql` and import `NextORM.LibSql`. `UseLibSql` configures a `LibSqlDataContext` using the Turso ADO.NET driver. You don't need `UseSqlite` or a Turso Cloud account.

## Run SQL directly against sqld

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataContext();
```

This mode runs SQL on the remote server. It does not create a local database, and `Sync` and `Push` throw `InvalidOperationException` without connecting.

## Use a local replica

Point `Data Source` to a **compatible sync server**, not necessarily the same server that accepts direct SQL. Add `Replica Path` to select replica mode. The first open can bootstrap a new file; it does not schedule automatic synchronization.

```csharp
await using var replica = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8081;Replica Path=./replica.db;Sync Interval=0")
    .CreateDataContext();

await replica.EnsureConnectionOpenAsync(cancellationToken);
await replica.Sync(cancellationToken); // Download changes only.
// Make and commit any local changes before publishing them.
await replica.Push(cancellationToken); // Upload committed changes only.
```

Open the replica before calling `Push`, so publishing cannot trigger the initial download. Omit `Sync Interval` or set it to `0`. Use `Auth Token` if the endpoint requires a token. Use one context at a time per replica file. The driver handles conflicts; its push policy is last-write-wins. If the endpoint is incompatible or unreachable, opening fails with the original driver error and does not switch modes.

Use `$name` placeholders with `FromSql` in replica mode. For raw command descriptors, supply the exact prefix if it differs from `$`.

The libSQL provider doesn't install SQLite client-side regex, variance, or FTS ranking functions and doesn't expose SQLite's emulated table-valued parameters. Use a separate sync server (for example, `tursodb --sync-server`) for replica operations; a plain `sqld` endpoint is for direct SQL.
