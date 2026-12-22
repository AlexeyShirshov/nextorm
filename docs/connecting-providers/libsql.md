# Connect to libSQL

Use `nextorm.libsql` to run SQL against a remote libSQL service or to work on a local replica that you synchronize explicitly. This guide shows how to choose a mode, verify the connection, and publish a committed local write.

**Before you begin:** [Quickstart](../getting-started/02-quickstart.md) · A reachable SQL endpoint for direct mode or a compatible sync endpoint for replica mode.

## Choose a connection mode

The connection string selects where queries run:

| Mode | Connection string | Where SQL runs | Synchronization |
|---|---|---|---|
| Direct | `Data Source` without `Replica Path` | On the remote `sqld` server | No local database; `Sync` and `Push` throw `InvalidOperationException` without connecting |
| Replica | `Data Source` plus `Replica Path` | In a local replica file | Explicit downloads with `Sync` and uploads with `Push` |

A sync endpoint isn't necessarily the endpoint that accepts direct SQL. A plain `sqld` endpoint serves direct SQL; for a replica, point `Data Source` to a compatible sync server, such as one running `tursodb --sync-server`.

## Register the provider

Install `nextorm.libsql` and import `NextORM.LibSql`. `UseLibSql` configures a `LibSqlDataContext` using the Turso ADO.NET driver. You don't need `UseSqlite` or a Turso Cloud account. For a standalone SQLite file without a remote endpoint, use the [SQLite provider](sqlite.md).

If you use [dependency injection](../getting-started/04-dependency-injection.md), register `services.AddNextOrmContext(builder => builder.UseLibSql(connectionString))` and resolve `IDataContext` from the scope. For `Sync` and `Push`, cast that context to `LibSqlDataContext`.

## Run SQL directly against sqld

To verify the connection without creating a table, use a parameterized `FromSql` query:

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataContext();

var value = db.FromSql("select @value as value", new { value = "connected" })
    .Select(row => row.GetString("value"))
    .Single();
```

Replace the example address with your SQL endpoint. Confirm that `value` is `"connected"`.

## Use a local replica

Use an empty test sync database and a new local replica file for this example. Open the replica first so that any initial download happens before `Push`. Pull remote changes, commit a local write, then publish it:

```csharp
using NextORM.Core;
using NextORM.LibSql;

const string settings = "Data Source=http://127.0.0.1:8081;"
    + "Replica Path=./replica.db;Sync Interval=0";
await using var replica = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql(settings)
    .CreateDataContext();

await replica.EnsureConnectionOpenAsync(default);
await replica.Sync();

await using (await replica.ExecuteRawAsync(
    "create table sync_markers (id text primary key)"))
{
}

using (var transaction = ((ITransactionManager)replica).BeginTransaction())
{
    await using (await replica.ExecuteRawAsync(
        "insert into sync_markers values ($id)", [new("$id", "from-local")],
        default))
    {
    }
    transaction.Commit();
}

await replica.Push();
```

Replace the example address with your sync endpoint. To verify publication, open a second replica with a different local path, run `Sync`, and query `sync_markers` for `from-local`.

`Sync` downloads changes without uploading local writes. `Push` uploads committed changes from an open replica without downloading. The driver handles conflicts with a last-write-wins policy on push. Use one context at a time per replica file.

## Connection settings

Set these keys in the connection string passed to `UseLibSql`:

| Key | Where to use it |
|---|---|
| `Data Source` | Required in both modes. Use an absolute URL for the remote endpoint. |
| `Auth Token` | Use in either mode if the endpoint requires a token. |
| `Replica Path` | Selects replica mode and names a local file. `:memory:` isn't accepted. |
| `Sync Interval` | Replica only. Omit it or set it to `0`; NextORM doesn't schedule synchronization. |
| `Read Your Writes`, `TLS` | Accepted in direct mode only. |

## SQL support and differences from SQLite

The provider uses SQLite-family SQL: `LIMIT`/`OFFSET` for paging, native `NULLS FIRST`/`NULLS LAST`, and `ON CONFLICT` for key upserts. It supports insert `RETURNING` and transactions through `ITransactionManager`. Generated SQL uses `$name` parameter markers. In replica mode, use `$name` in `FromSql`; for raw command descriptors, supply the exact prefix if it differs from `$`.

The libSQL provider doesn't install SQLite client-side regex, variance, or full-text search ranking functions. It doesn't expose SQLite's emulated table-valued parameters or SQLite-specific table-function rendering.

The query builders use the libSQL dialect's capability checks. For example, `CreateUpdateJoinBuilder` doesn't generate `UPDATE ... FROM` for libSQL. If your endpoint accepts a statement that the builders don't generate, you can send it with `ExecuteRaw`. Execution then depends on the endpoint and driver. Raw SQL doesn't register the client-side functions supplied by `nextorm.sqlite`.

## Troubleshoot the connection

Use the error message to check the selected mode and endpoint:

| Symptom | What to check |
|---|---|
| `Sync` or `Push` reports that it requires a local replica | Set `Replica Path` and point `Data Source` to a sync endpoint. |
| `Push` reports that the replica must be open | Call `EnsureConnectionOpenAsync` before `Push`. |
| Opening the replica fails with a driver error | Check endpoint compatibility, reachability, and authentication. NextORM surfaces the original error without switching to direct mode. |
| Context creation rejects the connection settings | Check for a remote URL, a valid replica path if set, and keys accepted in the selected mode. |

## Supported features

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-009`](../features/index.md#qcc-009), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-016`](../features/index.md#qcc-016), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Query functions | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL in queries | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Diagnostics and access policies | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Data writes | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-008`](../features/index.md#dwr-008), [`DWR-009`](../features/index.md#dwr-009), [`DWR-010`](../features/index.md#dwr-010), [`DWR-012`](../features/index.md#dwr-012) |
| Commands and batches | [`DCM-001`](../features/index.md#dcm-001) |
| Transactions and savepoints | [`DSS-001`](../features/index.md#dss-001) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Extension package operators | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Integrations and tools | [`PIN-005`](../features/index.md#pin-005) |

## See also

- [Provider support matrix](overview.md#support-matrix)
- [Raw SQL](../guide/14-raw-sql.md)
- [Transactions](../guide/23-transactions.md)
