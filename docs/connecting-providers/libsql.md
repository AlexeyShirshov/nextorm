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

Install `nextorm.libsql` and import `NextORM.LibSql`. `UseLibSql` configures a `LibSqlDataSession` using the Turso ADO.NET driver. You don't need `UseSqlite` or a Turso Cloud account. For a standalone SQLite file without a remote endpoint, use the [SQLite provider](sqlite.md).

If you use [dependency injection](../getting-started/04-dependency-injection.md), register `services.AddNextOrmContext(builder => builder.UseLibSql(connectionString))` and resolve `IDataSession` from the scope. For `Sync` and `Push`, cast that context to `LibSqlDataSession`.

## Run SQL directly against sqld

To verify the connection without creating a table, use a parameterized `FromSql` query:

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = new DataSessionBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataSession();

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
await using var replica = (LibSqlDataSession)new DataSessionBuilder()
    .UseLibSql(settings)
    .CreateDataSession();

await replica.EnsureConnectionOpenAsync(default);
await replica.Sync();

await using (await replica.ExecuteRawAsync(
    "create table sync_markers (id text primary key)"))
{
}

using (var transaction = ((ITransactionManager)replica).BeginTransaction())
{
    await replica.CreateInsertBuilder<SyncMarker>()
        .Value(x => x.Id, "from-local")
        .InsertAsync();
    transaction.Commit();
}

await replica.Push();

[SqlTable("sync_markers")]
public sealed class SyncMarker
{
    public string Id { get; set; } = string.Empty;
}
```

Replace the example address with your sync endpoint. To verify publication, open a second replica with a different local path, run `Sync`, and query `sync_markers` for `from-local`.

`Sync` downloads changes without uploading local writes. `Push` uploads committed changes from an open replica without downloading. The driver handles conflicts with a last-write-wins policy on push. Use one context at a time per replica file.

## Route and shard direct connections

For [topology routing](../guide/34-routing-data-to-topologies.md#route-by-structure) and [sharding](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row), register the provider without a connection string and let the topology supply one direct connection string per host or shard:

```csharp
using NextORM.Core;
using NextORM.LibSql;

var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
topology.AddShard("server-a", "Data Source=http://127.0.0.1:8080");
topology.AddShard("server-b", "Data Source=http://127.0.0.1:8081");

await using var db = new DataSessionBuilder()
    .UseLibSql()
    .UseSharding(topology)
    .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=http://127.0.0.1:8080"))
    .CreateDataSession();
```

The parameterless `UseLibSql()` overload creates the context from the builder alone. Register a topology with `UseDataRouting` (or shards with `UseSharding`) and select a default topology with `UseDefaultTopology` before creating the context; commands served by the default topology use its host connection string. The connection-string overload `UseLibSql(connectionString)` keeps its unrouted behavior for direct and replica contexts.

Replica mode isn't available in a routed or sharded context. On a context built with the parameterless `UseLibSql()`, a host or shard connection string with `Replica Path` and `Sync` or `Push` on a routed context are refused with an error that names libSQL replica routing as unsupported, before any SQL runs. Passing a connection string to `UseLibSql(connectionString)` together with routing or sharding keeps the usual builder-alone error instead. Use direct host connection strings for routed and sharded contexts, or an unrouted replica context for `Sync` and `Push`.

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

In the [provider feature registry](../features/provider-registry.md), `LIBSQL` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-libsql"></a>[`QCC-001-LIBSQL`](#qcc-001-libsql) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-libsql"></a>[`QCC-002-LIBSQL`](#qcc-002-libsql) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-libsql"></a>[`QCC-003-LIBSQL`](#qcc-003-libsql) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-libsql"></a>[`QCC-004-LIBSQL`](#qcc-004-libsql) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-libsql"></a>[`QCC-005-LIBSQL`](#qcc-005-libsql) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-libsql"></a>[`QCC-006-LIBSQL`](#qcc-006-libsql) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-libsql"></a>[`QCC-007-LIBSQL`](#qcc-007-libsql) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-libsql"></a>[`QCC-008-LIBSQL`](#qcc-008-libsql) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009-libsql"></a>[`QCC-009-LIBSQL`](#qcc-009-libsql) | [`FULL JOIN`](../features/index.md#qcc-009) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-libsql"></a>[`QCC-010-LIBSQL`](#qcc-010-libsql) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-libsql"></a>[`QCC-011-LIBSQL`](#qcc-011-libsql) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-libsql"></a>[`QCC-012-LIBSQL`](#qcc-012-libsql) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013-libsql"></a>[`QCC-013-LIBSQL`](#qcc-013-libsql) | [Typed recursive CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014-libsql"></a>[`QCC-014-LIBSQL`](#qcc-014-libsql) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-016-libsql"></a>[`QCC-016-LIBSQL`](#qcc-016-libsql) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-019-libsql"></a>[`QCC-019-LIBSQL`](#qcc-019-libsql) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-libsql"></a>[`QCC-020-LIBSQL`](#qcc-020-libsql) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-libsql"></a>[`QCC-021-LIBSQL`](#qcc-021-libsql) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-libsql"></a>[`QCC-022-LIBSQL`](#qcc-022-libsql) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-libsql"></a>[`QCC-023-LIBSQL`](#qcc-023-libsql) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-libsql"></a>[`QCC-024-LIBSQL`](#qcc-024-libsql) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-libsql"></a>[`QEX-001-LIBSQL`](#qex-001-libsql) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-libsql"></a>[`QEX-002-LIBSQL`](#qex-002-libsql) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-libsql"></a>[`QEX-003-LIBSQL`](#qex-003-libsql) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-libsql"></a>[`QEX-004-LIBSQL`](#qex-004-libsql) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-libsql"></a>[`QEX-005-LIBSQL`](#qex-005-libsql) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-libsql"></a>[`QFN-001-LIBSQL`](#qfn-001-libsql) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-libsql"></a>[`QFN-002-LIBSQL`](#qfn-002-libsql) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-libsql"></a>[`QLN-001-LIBSQL`](#qln-001-libsql) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-libsql"></a>[`QLN-002-LIBSQL`](#qln-002-libsql) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-libsql"></a>[`QLN-003-LIBSQL`](#qln-003-libsql) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-libsql"></a>[`QSL-001-LIBSQL`](#qsl-001-libsql) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-libsql"></a>[`QSL-002-LIBSQL`](#qsl-002-libsql) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-libsql"></a>[`QSL-003-LIBSQL`](#qsl-003-libsql) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-libsql"></a>[`DCX-001-LIBSQL`](#dcx-001-libsql) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-libsql"></a>[`DCX-002-LIBSQL`](#dcx-002-libsql) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-libsql"></a>[`DCX-003-LIBSQL`](#dcx-003-libsql) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-libsql"></a>[`DMP-001-LIBSQL`](#dmp-001-libsql) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-libsql"></a>[`DMP-002-LIBSQL`](#dmp-002-libsql) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-libsql"></a>[`DMP-003-LIBSQL`](#dmp-003-libsql) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-libsql"></a>[`DRT-001-LIBSQL`](#drt-001-libsql) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-libsql"></a>[`DRT-002-LIBSQL`](#drt-002-libsql) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-libsql"></a>[`DRT-003-LIBSQL`](#drt-003-libsql) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

Routing and sharding use direct connections. Replica options in a routed or sharded context are refused by name; see [Route and shard direct connections](#route-and-shard-direct-connections).

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-libsql"></a>[`DOB-001-LIBSQL`](#dob-001-libsql) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-libsql"></a>[`DOB-002-LIBSQL`](#dob-002-libsql) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-libsql"></a>[`DOB-003-LIBSQL`](#dob-003-libsql) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-libsql"></a>[`DOB-004-LIBSQL`](#dob-004-libsql) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-libsql"></a>[`DOB-005-LIBSQL`](#dob-005-libsql) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-libsql"></a>[`DWR-001-LIBSQL`](#dwr-001-libsql) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-libsql"></a>[`DWR-002-LIBSQL`](#dwr-002-libsql) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-libsql"></a>[`DWR-003-LIBSQL`](#dwr-003-libsql) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004-libsql"></a>[`DWR-004-LIBSQL`](#dwr-004-libsql) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-008-libsql"></a>[`DWR-008-LIBSQL`](#dwr-008-libsql) | [Return rows after insert (`Returning`)](../features/index.md#dwr-008) | [Returning the inserted rows](../guide/17-insert-statement.md#returning-the-inserted-rows) |
| <a id="dwr-009-libsql"></a>[`DWR-009-LIBSQL`](#dwr-009-libsql) | [Return rows after update (`Returning`)](../features/index.md#dwr-009) | [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| <a id="dwr-010-libsql"></a>[`DWR-010-LIBSQL`](#dwr-010-libsql) | [Return rows after delete (`Returning`)](../features/index.md#dwr-010) | [Returning the removed rows](../guide/18-delete-statement.md#returning-the-removed-rows) |
| <a id="dwr-012-libsql"></a>[`DWR-012-LIBSQL`](#dwr-012-libsql) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-006-libsql"></a>[`DSC-006-LIBSQL`](#dsc-006-libsql) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-libsql"></a>[`DCM-001-LIBSQL`](#dcm-001-libsql) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |

### Transactions and savepoints

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dss-001-libsql"></a>[`DSS-001-LIBSQL`](#dss-001-libsql) | [Start, commit, and roll back a transaction](../features/index.md#dss-001) | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-libsql"></a>[`SPE-001-LIBSQL`](#spe-001-libsql) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-libsql"></a>[`SPE-002-LIBSQL`](#spe-002-libsql) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-libsql"></a>[`SPE-003-LIBSQL`](#spe-003-libsql) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-libsql"></a>[`PEX-001-LIBSQL`](#pex-001-libsql) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-libsql"></a>[`PEX-002-LIBSQL`](#pex-002-libsql) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-libsql"></a>[`PEX-003-LIBSQL`](#pex-003-libsql) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-004-libsql"></a>[`PIN-004-LIBSQL`](#pin-004-libsql) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-libsql"></a>[`PIN-005-LIBSQL`](#pin-005-libsql) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider support matrix](overview.md#support-matrix)
- [Raw SQL](../guide/14-raw-sql.md)
- [Transactions](../guide/23-transactions.md)
