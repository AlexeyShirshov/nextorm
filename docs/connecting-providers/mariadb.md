# MariaDB provider

> Use `nextorm.mariadb` for MariaDB 10.4+; it reuses the MySQL rendering and adds the `INTERSECT ALL`/`EXCEPT ALL` set-operation variants.

**Prerequisites:** [Provider overview](overview.md) · [MySQL](mysql.md)

## Registering the provider

Two overloads are available on [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder)
(`src/nextorm.mariadb/DI/MariaDbDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MariaDb;

var builder = new DataSessionBuilder()
    .UseMariaDbSession("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

using var session = builder.CreateDataSession();   // IDataSession
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.MariaDb;

using IDataSession session = new MariaDbDataSession(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataSessionBuilder());
```

## Overview

[`MariaDbDataSession`](xref:NextORM.MariaDb.MariaDbDataSession) (`src/nextorm.mariadb/MariaDbDataSession.cs`) derives from [`MySqlDataSession`](xref:NextORM.MySql.MySqlDataSession), so it uses
the same `MySqlConnector` driver and the same connection and parameter handling. It returns
[`Instance`](xref:NextORM.MariaDb.MariaDbDialect.Instance) from its `Dialect` property.

[`MariaDbDialect`](xref:NextORM.MariaDb.MariaDbDialect) (`src/nextorm.mariadb/MariaDbDialect.cs`) derives
from [`MySqlDialect`](xref:NextORM.MySql.MySqlDialect). It changes these capabilities:

- MariaDB 10.4 and later support `INTERSECT ALL` and `EXCEPT ALL`, so
  [`SupportsIntersectExceptAll`](xref:NextORM.Core.ISqlDialect.SupportsIntersectExceptAll) is `true`.
- MariaDB 10.3 and later render the window percentiles `percentile_cont` and `percentile_disc` as
  `... within group (order by ...) over (...)`, so
  [`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow) is `true`.
  The same analytic shape backs `SqlFunctions.MySql.median(value).Over(...)`: it renders
  `percentile_cont(0.5) within group (order by value) over (...)`, returns one row per input row, and
  supports a partition-only window. The generic `SqlFunctions.MySql.percentile` has no MariaDB spelling
  and throws `NotSupportedException`.
- `UPDATE ... RETURNING` is enabled only when you explicitly configure server version 13.0 or later
  ([`SupportsUpdateReturning`](xref:NextORM.Core.ISqlDialect.SupportsUpdateReturning)).
- Vector search is enabled only when you explicitly configure server version 11.7 or later
  ([`SupportsVectorSearch`](xref:NextORM.Core.ISqlDialect.SupportsVectorSearch)): `Euclidean` and
  `Cosine` map to `vec_distance_euclidean`/`vec_distance_cosine` over native `VECTOR` columns, while
  `DotProduct` is refused by name. See [Vector search](#vector-search).
- The arbitrary-value aggregate `any_agg` is disabled. MariaDB 10.4–12.x does not provide `ANY_VALUE`.

MariaDB inherits the remaining behavior from MySQL: parameters, quoting, `concat`, `coalesce`, paging,
aggregate names, and the `if(...)` spelling of portable `iif`.

## Server version

The dialect can be pinned to the server version, which gates `UPDATE ... RETURNING`, the bulk
`Returning*` terminals, and vector search (11.7 or later). Configuration is **explicit** — nextorm never probes the live server. Pass the
version with the context constructor's `Version` parameter. Unlike PostgreSQL, an **unset** version does
**not** enable the feature: without an explicit 13.0+ the `Returning()` terminal of an `UPDATE` and a bulk
`Returning*` call reject with `NotSupportedException`. The provider rejects `RETURNING` on single-row inserts and deletes. Bulk `Returning*` is supported on 13.0+ and refused below; the live certification runs on
`mariadb:11.4`, so it covers the refusal arm.

```csharp
// Explicit 13.0+: `UPDATE ... RETURNING` is enabled.
using var session = new MariaDbDataSession(
    "Server=localhost;Database=app;...", new DataSessionBuilder(), new Version(13, 0));
```

The same explicit version also gates the native functions MariaDB added after 11.4. Each is emitted only at or
above its own minimum; an **unversioned** context (the two-argument constructor) refuses it with
`NotSupportedException` at translation/preparation rather than emitting SQL the server rejects:

| Member | Native form | Minimum |
|---|---|---|
| `SqlFunctions.MySql.months_between(a, b)` | `months_between(...)` | 12.2.1 |
| `SqlFunctions.MySql.to_date(value, format)` | `to_date(...)` | 12.3 |
| `SqlFunctions.MySql.to_number(value, format)` | `to_number(...)` | 12.2 family, enforced 12.2.1 |
| `SqlFunctions.Sql.gen_random_uuid()` | `uuid_v4()` | 11.7 |
| `SqlFunctions.Sql.uuidv7()` | `uuid_v7()` | 11.7 |

These are **function** minima, not a raised provider floor: the package still supports MariaDB 10.4+ and
`add_months`/`to_char`/the rest of the catalogue keep their own availability. The MariaDB-11.4 baseline names
(`add_months`, `to_char`, `nvl`, the JSON family, sequences) are not version-gated.

Unlike PostgreSQL, MariaDB imposes **no** one-version-per-concrete-context-type guard: each context carries
its own dialect instance and capability predicate, so the same concrete context type may be built with
different versions. A strongly typed subclass is still a convenient way to pin one version:

```csharp
public sealed class MariaDb130DataSession : MariaDbDataSession
{
    public MariaDb130DataSession(string connectionString, DataSessionBuilder builder)
        : base(connectionString, builder, new Version(13, 0)) { }
}
```

## Vector search

MariaDB 11.7 and later stores vectors in native `VECTOR(n)` columns (one packed float32 per
dimension) and indexes them with a `VECTOR INDEX`. nextorm binds `Vector` values in that packed form
and maps `VECTOR` columns back to `Vector` with dimensions and ordered values preserved;
compile-time constant operands render as packed hex literals (`X'...'`), because MariaDB rejects the
text form `'[1,2,3]'` for `VECTOR` operands.

Configure the MariaDB version explicitly with the context constructor (see [Server version](#server-version)):
an unversioned context or a version below 11.7 refuses vector functions with `NotSupportedException`
before any SQL is emitted. `VectorDistanceMetric.Euclidean` and `Cosine` render as
`vec_distance_euclidean`/`vec_distance_cosine`; `DotProduct` is refused by name, because MariaDB has
no dot-product distance function and nextorm does not substitute another metric.

`VectorSearchMode.Exact` wraps the distance in `cast(... as double)`, so the ordering cannot engage
a VECTOR index and the returned `topK` rows are always the true nearest neighbors.
`VectorSearchMode.Approximate` emits the bare `ORDER BY vec_distance_*(...) LIMIT` form for every
request on a gate-passing context; the optimizer can serve that form from a VECTOR index whose
distance matches the metric (a table has at most one VECTOR index), which is the condition for the
index-backed path. nextorm does not guarantee that the optimizer selects the index: without a
matching index MariaDB executes the same form with a scan and sort and still returns the true nearest
rows (in MariaDB 12.2.2 probing, a filtered query on the probed table likewise missed the index);
no index participation or recall level is promised for that path. See
[exact and approximate search by provider](../guide/36-ai-and-vector-search.md#exact-and-approximate-search-by-provider).

```sql
create table document (
  id int not null primary key,
  embedding vector(3) not null,
  vector index idx_embedding (embedding)
);
```

The table, column, and index DDL above is application-managed; nextorm does not generate it.

## Set operations

```csharp
session.From<ISimpleEntity>().Select(x => x.Id).IntersectAll(session.From<ISimpleEntity>().Select(x => x.Id));
session.From<ISimpleEntity>().Select(x => x.Id).ExceptAll(session.From<ISimpleEntity>().Select(x => x.Id));
```

```sql
select id
 from simple_entity
 intersect all
select id
 from simple_entity
```

## Bulk insert

MariaDB shares the MySQL implementation, so the native path is `MySqlBulkCopy` (a `LOAD DATA LOCAL INFILE`
load) and it needs `AllowLoadLocalInfile=true` on the connection string plus the server variable
`@@GLOBAL.local_infile=1`, read with a read-only preflight. nextorm never enables either one; without them
`Auto` falls back only when the portable path honours the whole request and `Native` refuses by name.

- Identity and duplicates follow MySQL: `KeepIdentity` writes the explicit identity column under a scoped
  `NO_AUTO_VALUE_ON_ZERO` guard, and `IgnoreDuplicates` is `ConflictOption.Ignore` on the native load or
  `INSERT IGNORE` on the portable statement.
- `CheckConstraints=false` is honoured through scoped session controls, snapshotted and restored on the same
  session even when the load fails; `TableLock` and `FireTriggers` stay refused.
- `KeepNulls=false` needs a default-equivalent shape.
- **`Returning*` on the bulk path is version-gated.** MariaDB honours it at an explicitly configured 13.0+
  and refuses it below (unset or older) with a named `NotSupportedException`; single-row insert and delete
  `RETURNING` stay refused at every version, so read keys with `CreateInsertBuilder` there. The live
  certification runs on `mariadb:11.4`, so it exercises the refusal arm; the 13.0+ arm is certified offline
  for the rendered `INSERT ... RETURNING` SQL only.
- `DatabaseName` renders `db.table`; `ServerName` is refused (no rerouting). `Timeout` is one
  whole-invocation budget; an expired budget is a `TimeoutException` and cancellation wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

MariaDB differs from [MySQL](mysql.md) in its set-operation capability, window percentiles,
version-gated `UPDATE ... RETURNING`, and arbitrary-value aggregate.

The following table summarizes those differences and the inherited behavior:

| Aspect | MariaDB |
|---|---|
| Parameter placeholder | `@name` |
| Concat | `concat(a, b)` |
| Coalesce | `coalesce` |
| Identifier quoting | backticks (`` as `t1` ``) |
| Derived table alias | required |
| `*ALL` | supported (MariaDB 10.4+) |
| `UPDATE ... RETURNING` | enabled only with an explicit server version 13.0+ (`SupportsUpdateReturning`); otherwise `NotSupportedException` |
| Server version | configured explicitly via the context `Version` |
| Text JSON | inherited from MySQL (`JSON_EXTRACT`/`JSON_SET`) |
| Session/info functions | inherited from MySQL (`current_user()`, `session_user()`, `schema()`, `database()`, `version()`) |
| Arbitrary-value aggregate | not supported (no `ANY_VALUE` in 10.4–12.x; pending MDEV-10426, targeted for 13.2) |
| Conditional function | inherited from MySQL (`iif(cond, a, b)` → `if(cond, a, b)`) |
| Window percentiles | `percentile_cont`/`percentile_disc` as `... within group (order by x) over (...)` (MariaDB 10.3+); analytic: one row per input row |
| Median (analytic) | `SqlFunctions.MySql.median(v).Over(...)` → `percentile_cont(0.5) within group (order by v) over (...)`: one row per input row; partition-only `OVER` (window `ORDER BY`/frame refused) |
| Generic percentile | not supported: `SqlFunctions.MySql.percentile(fraction, v)` throws `NotSupportedException("The percentile function is not supported by MariaDB.")` |
| Percentile fraction | `double` in `[0, 1]` (not a percentage), validated before rendering; an out-of-range or non-finite value throws `ArgumentOutOfRangeException` |
| Native functions | the `SqlFunctions.MySql` surface inherited from MySQL **minus** `uuid_to_bin`/`bin_to_uuid`, **plus** the MariaDB-only names (extended regexp, `nvl`/`nvl2`, `add_months`/`months_between`, `to_char`/`to_date`/`to_number`, `kdf`, `xxh3`/`xxh32`, `json_detailed`/`json_compact`, sequence access). `months_between`/`to_date`/`to_number` (12.2.1 / 12.3 / 12.2.1) and `xxh3`/`xxh32` (13.1) are version-gated: an unversioned context, or a server below the minimum, refuses them with `NotSupportedException` before any SQL is emitted |
| LOB streaming (`ToStream`/`ToTextReader`) | `NotSupportedException` |

## Supported features

In the [provider feature registry](../features/provider-registry.md), `MARIADB` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-mariadb"></a>[`QCC-001-MARIADB`](#qcc-001-mariadb) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-mariadb"></a>[`QCC-002-MARIADB`](#qcc-002-mariadb) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mariadb"></a>[`QCC-003-MARIADB`](#qcc-003-mariadb) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-mariadb"></a>[`QCC-004-MARIADB`](#qcc-004-mariadb) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mariadb"></a>[`QCC-005-MARIADB`](#qcc-005-mariadb) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mariadb"></a>[`QCC-006-MARIADB`](#qcc-006-mariadb) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-mariadb"></a>[`QCC-007-MARIADB`](#qcc-007-mariadb) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-mariadb"></a>[`QCC-008-MARIADB`](#qcc-008-mariadb) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-mariadb"></a>[`QCC-010-MARIADB`](#qcc-010-mariadb) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-mariadb"></a>[`QCC-011-MARIADB`](#qcc-011-mariadb) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-mariadb"></a>[`QCC-012-MARIADB`](#qcc-012-mariadb) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013-mariadb"></a>[`QCC-013-MARIADB`](#qcc-013-mariadb) | [Typed recursive CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014-mariadb"></a>[`QCC-014-MARIADB`](#qcc-014-mariadb) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-015-mariadb"></a>[`QCC-015-MARIADB`](#qcc-015-mariadb) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| <a id="qcc-016-mariadb"></a>[`QCC-016-MARIADB`](#qcc-016-mariadb) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017-mariadb"></a>[`QCC-017-MARIADB`](#qcc-017-mariadb) | [Named windows (`WINDOW`)](../features/index.md#qcc-017) | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-018-mariadb"></a>[`QCC-018-MARIADB`](#qcc-018-mariadb) | [Nearest-vector search with `VectorSearch`](../features/index.md#qcc-018) | [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |
| <a id="qcc-019-mariadb"></a>[`QCC-019-MARIADB`](#qcc-019-mariadb) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-mariadb"></a>[`QCC-020-MARIADB`](#qcc-020-mariadb) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-mariadb"></a>[`QCC-021-MARIADB`](#qcc-021-mariadb) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-mariadb"></a>[`QCC-022-MARIADB`](#qcc-022-mariadb) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-mariadb"></a>[`QCC-023-MARIADB`](#qcc-023-mariadb) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-mariadb"></a>[`QCC-024-MARIADB`](#qcc-024-mariadb) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-mariadb"></a>[`QEX-001-MARIADB`](#qex-001-mariadb) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-mariadb"></a>[`QEX-002-MARIADB`](#qex-002-mariadb) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-mariadb"></a>[`QEX-003-MARIADB`](#qex-003-mariadb) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-mariadb"></a>[`QEX-004-MARIADB`](#qex-004-mariadb) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-mariadb"></a>[`QEX-005-MARIADB`](#qex-005-mariadb) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-mariadb"></a>[`QFN-001-MARIADB`](#qfn-001-mariadb) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-mariadb"></a>[`QFN-002-MARIADB`](#qfn-002-mariadb) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-mariadb"></a>[`QFN-003-MARIADB`](#qfn-003-mariadb) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mariadb"></a>[`QFN-004-MARIADB`](#qfn-004-mariadb) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mariadb"></a>[`QFN-006-MARIADB`](#qfn-006-mariadb) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-mariadb"></a>[`QLN-001-MARIADB`](#qln-001-mariadb) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-mariadb"></a>[`QLN-002-MARIADB`](#qln-002-mariadb) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-mariadb"></a>[`QLN-003-MARIADB`](#qln-003-mariadb) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-mariadb"></a>[`QSL-001-MARIADB`](#qsl-001-mariadb) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-mariadb"></a>[`QSL-002-MARIADB`](#qsl-002-mariadb) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-mariadb"></a>[`QSL-003-MARIADB`](#qsl-003-mariadb) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-mariadb"></a>[`DCX-001-MARIADB`](#dcx-001-mariadb) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-mariadb"></a>[`DCX-002-MARIADB`](#dcx-002-mariadb) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-mariadb"></a>[`DCX-003-MARIADB`](#dcx-003-mariadb) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004-mariadb"></a>[`DCX-004-MARIADB`](#dcx-004-mariadb) | [Application-supplied `DbConnection`](../features/index.md#dcx-004) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-mariadb"></a>[`DMP-001-MARIADB`](#dmp-001-mariadb) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-mariadb"></a>[`DMP-002-MARIADB`](#dmp-002-mariadb) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-mariadb"></a>[`DMP-003-MARIADB`](#dmp-003-mariadb) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-mariadb"></a>[`DRT-001-MARIADB`](#drt-001-mariadb) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-mariadb"></a>[`DRT-002-MARIADB`](#drt-002-mariadb) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-mariadb"></a>[`DRT-003-MARIADB`](#drt-003-mariadb) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-mariadb"></a>[`DOB-001-MARIADB`](#dob-001-mariadb) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-mariadb"></a>[`DOB-002-MARIADB`](#dob-002-mariadb) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-mariadb"></a>[`DOB-003-MARIADB`](#dob-003-mariadb) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-mariadb"></a>[`DOB-004-MARIADB`](#dob-004-mariadb) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-mariadb"></a>[`DOB-005-MARIADB`](#dob-005-mariadb) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-mariadb"></a>[`DWR-001-MARIADB`](#dwr-001-mariadb) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-mariadb"></a>[`DWR-002-MARIADB`](#dwr-002-mariadb) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-mariadb"></a>[`DWR-003-MARIADB`](#dwr-003-mariadb) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004-mariadb"></a>[`DWR-004-MARIADB`](#dwr-004-mariadb) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-mariadb"></a>[`DWR-006-MARIADB`](#dwr-006-mariadb) | [Update from a join (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| <a id="dwr-007-mariadb"></a>[`DWR-007-MARIADB`](#dwr-007-mariadb) | [Delete based on an `INNER JOIN`](../features/index.md#dwr-007) | [Delete based on a join](../guide/18-delete-statement.md#delete-based-on-a-join) |
| <a id="dwr-009-mariadb"></a>[`DWR-009-MARIADB`](#dwr-009-mariadb) | [Return rows after update (`Returning`)](../features/index.md#dwr-009) | [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| <a id="dwr-012-mariadb"></a>[`DWR-012-MARIADB`](#dwr-012-mariadb) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| <a id="dwr-013-mariadb"></a>[`DWR-013-MARIADB`](#dwr-013-mariadb) | [`Native` bulk insert](../features/index.md#dwr-013) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-001-mariadb"></a>[`DSC-001-MARIADB`](#dsc-001-mariadb) | [Materialize a query into a table (`ToTable`)](../features/index.md#dsc-001) | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-002-mariadb"></a>[`DSC-002-MARIADB`](#dsc-002-mariadb) | [Materialize a query into a temporary table (`ToTempTable`)](../features/index.md#dsc-002) | [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| <a id="dsc-005-mariadb"></a>[`DSC-005-MARIADB`](#dsc-005-mariadb) | [Truncate a table (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| <a id="dsc-006-mariadb"></a>[`DSC-006-MARIADB`](#dsc-006-mariadb) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-mariadb"></a>[`DCM-001-MARIADB`](#dcm-001-mariadb) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-002-mariadb"></a>[`DCM-002-MARIADB`](#dcm-002-mariadb) | [Call a stored procedure (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Stored procedures (ExecuteProcedure)](../guide/14-raw-sql.md#stored-procedures-executeprocedure) |
| <a id="dcm-003-mariadb"></a>[`DCM-003-MARIADB`](#dcm-003-mariadb) | [Table-valued parameter (`ProcedureParameter.Table`)](../features/index.md#dcm-003) | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| <a id="dcm-004-mariadb"></a>[`DCM-004-MARIADB`](#dcm-004-mariadb) | [SQL batch of read queries (`Batch`)](../features/index.md#dcm-004) | [Executing statements in one batch](../guide/25-sql-batch.md) |

### Transactions and savepoints

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dss-001-mariadb"></a>[`DSS-001-MARIADB`](#dss-001-mariadb) | [Start, commit, and roll back a transaction](../features/index.md#dss-001) | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| <a id="dss-002-mariadb"></a>[`DSS-002-MARIADB`](#dss-002-mariadb) | [Enlist a transaction from an application-supplied `DbConnection`](../features/index.md#dss-002) | [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction) |
| <a id="dss-003-mariadb"></a>[`DSS-003-MARIADB`](#dss-003-mariadb) | [Create a savepoint and roll back to it](../features/index.md#dss-003) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| <a id="dss-004-mariadb"></a>[`DSS-004-MARIADB`](#dss-004-mariadb) | [Release a savepoint on the server](../features/index.md#dss-004) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-mariadb"></a>[`SPE-001-MARIADB`](#spe-001-mariadb) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-mariadb"></a>[`SPE-002-MARIADB`](#spe-002-mariadb) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-mariadb"></a>[`SPE-003-MARIADB`](#spe-003-mariadb) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-mariadb"></a>[`PEX-001-MARIADB`](#pex-001-mariadb) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-mariadb"></a>[`PEX-002-MARIADB`](#pex-002-mariadb) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-mariadb"></a>[`PEX-003-MARIADB`](#pex-003-mariadb) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-001-mariadb"></a>[`PIN-001-MARIADB`](#pin-001-mariadb) | [EF Core bridge (`CreateNextOrmContext`)](../features/index.md#pin-001) | [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| <a id="pin-002-mariadb"></a>[`PIN-002-MARIADB`](#pin-002-mariadb) | [LINQPad driver in dynamic mode](../features/index.md#pin-002) | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003-mariadb"></a>[`PIN-003-MARIADB`](#pin-003-mariadb) | [LINQPad driver in static mode](../features/index.md#pin-003) | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004-mariadb"></a>[`PIN-004-MARIADB`](#pin-004-mariadb) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-mariadb"></a>[`PIN-005-MARIADB`](#pin-005-mariadb) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider overview](overview.md)
- [MySQL and MariaDB-specific SQL](../guide/provider-specific-sql/mysql.md)
- [MySQL](mysql.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.mariadb/MariaDbDialect.cs`, `src/nextorm.mariadb/MariaDbDataSession.cs`,
`src/nextorm.mariadb/DI/MariaDbDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.mariadb.tests/SqlGeneration/SqlGenerationTests.cs`.
