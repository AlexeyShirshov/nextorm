# MySQL provider

> Use `nextorm.mysql` for MySQL 8.x; it renders `@name` parameters, backtick-quoted identifiers, `concat(...)` concatenation, `limit`/`offset` paging and the standard-deviation/variance aggregate names.

**Prerequisites:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Two overloads are available on [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder)
(`src/nextorm.mysql/DI/MySqlDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MySql;

// From a connection string.
var builder = new DataSessionBuilder()
    .UseMySqlSession("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

// From an existing, caller-owned connection.
using var connection = new MySqlConnector.MySqlConnection("Server=localhost;Database=app");
var byConnection = new DataSessionBuilder().UseMySqlSession(connection);

using var session = builder.CreateDataSession();   // IDataSession
```

You can also construct the context directly (this is what the provider tests do):

```csharp
using NextORM.Core;
using NextORM.MySql;

using IDataSession session = new MySqlDataSession(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataSessionBuilder());
```

## String concatenation

The dialect translates C# string addition to `concat(...)`:

```csharp
var query = session.From<ISimpleEntity>().Select(x => new { Label = "id:" + x.Id });
```

The generated SQL is:

```sql
select concat('id:', id) as `Label`
 from simple_entity
```

## Paging

Use `Page` to set both the limit and offset, or `Offset` when you need an offset without a limit:

```csharp
session.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // limit 18446744073709551615 offset 10
```

## Overview

[`MySqlDataSession`](xref:NextORM.MySql.MySqlDataSession) (`src/nextorm.mysql/MySqlDataSession.cs`) wraps `MySqlConnector`. It creates a
`MySqlConnection` from the connection string and returns [`Instance`](xref:NextORM.MySql.MySqlDialect.Instance) from its `Dialect`
property. [`MySqlDialect`](xref:NextORM.MySql.MySqlDialect) (`src/nextorm.mysql/MySqlDialect.cs`) is the dialect:

### SQL syntax and functions

- parameter placeholder `@name`;
- identifiers and aliases are quoted with backticks;
- string concatenation uses the `concat(a, b, ...)` function — MySQL's infix `||` is a logical OR
  unless the `PIPES_AS_CONCAT` SQL mode is set, so the dialect never emits it;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) renders `coalesce(a, b)`;
- [`MakeStringLength`](xref:NextORM.Core.ISqlDialect.MakeStringLength(System.String)) renders `char_length(x)` (MySQL's `length()` counts bytes);
- [`MakeNow`](xref:NextORM.Core.ISqlDialect.MakeNow(System.Boolean)) renders `now()` for local time and `utc_timestamp()` for UTC;
- `stdev`/`stdevp`/`var`/`varp` map to `stddev_samp`/`stddev_pop`/`var_samp`/`var_pop` (`stddev` and
  `variance` are the *population* synonyms in MySQL);
- a CLR conversion is rendered with a MySQL `CAST` target (`signed`/`unsigned` for the integer types,
  `double`, `decimal`, `char`, `datetime`) rather than the ANSI `bigint`/`integer`;
- the integer ones-complement renders as `(-(x) - 1)`, because MySQL's `~` yields an unsigned 64-bit
  value that overflows the signed CLR integer;
- the `ESCAPE` character of a `LIKE` predicate is emitted as the mode-independent `_utf8mb4 X'5c'`
  token, so `NO_BACKSLASH_ESCAPES`, `ANSI_QUOTES` and the driver's `NoBackslashEscapes` cannot
  change its meaning;
- paging is `limit n` / `limit n offset m`; an offset without a limit becomes
  `limit 18446744073709551615 offset m`, because MySQL only accepts `offset` together with `limit`;
- the session/information family ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions)) renders
  `SqlFunctions.Sql.current_user`/`session_user`/`current_database`/`version` as `current_user()`/`session_user()`/
  `database()`/`version()` and `current_schema` as `schema()`;
- the arbitrary-value aggregate [`SqlFunctions.Sql.any_agg`](xref:NextORM.Core.CommonFunctions.any_agg``1(``0)) renders as
  `ANY_VALUE(x)` ([`SupportsAnyValueAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyValueAggregate), MySQL 5.7+);
- the portable conditional [`SqlFunctions.Sql.iif`](xref:NextORM.Core.CommonFunctions.iif``1(System.Boolean,``0,``0)) renders as
  `if(condition, a, b)` ([`Iif`](xref:NextORM.Core.ISqlDialect.Iif), [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))).

### Aggregate semantics

The variability aggregates follow the shared cardinality contract: `Stdev`/`Var` are `null` for zero or
one contributing value, `Stdevp`/`Varp` are `null` for zero and `0.0` for one. One provider limitation is
independent of the nullable result: MySQL 8.4 rejects `DISTINCT` inside
`STDDEV_SAMP`/`STDDEV_POP`/`VAR_SAMP`/`VAR_POP` (`stddev_samp(distinct x)` fails with a syntax error).
The renderer keeps emitting that spelling for the `*_distinct` forms, so only the SQL text is guaranteed
and a live distinct variance query is not claimed as supported on MySQL 8.4.

## String literals and parameters

Every inline text value uses the mode-independent `_utf8mb4 X'…'` form, an uppercase UTF-8 hex
literal. This includes operands in grammar positions that accept only a literal, and makes the
meaning independent of `sql_mode`, `ANSI_QUOTES`, `NO_BACKSLASH_ESCAPES`, and the driver's
`NoBackslashEscapes` setting.

For an ORM-owned text **parameter slot** in a read query, the cached command keeps its `@name`
placeholder. At execution time, nextorm lowers that slot to the same `_utf8mb4 X'…'` literal and
omits the driver parameter for that execution. Before the next execution, it restores the command's
canonical text and bindings. Mutations (`INSERT`/`UPDATE`/`DELETE`) are never prepared, so nextorm
lowers their text values while rendering SQL and keeps no template.

`GROUP_CONCAT ... SEPARATOR` is a grammar-token position where the engine accepts only a text
literal. A **constant** separator is rendered as a bare apostrophe-doubled literal from the accepted
set `U+0020`–`U+007E` excluding the backslash; a non-constant, `null`, backslash-containing,
NUL-containing or otherwise non-printable-ASCII separator fails closed with `NotSupportedException`
naming MySQL/MariaDB — no placeholder, no invalid SQL, and the value is never echoed.

```csharp
var query = session.From<IComplexEntity>().Where(e => e.String == "O'Brien").Select(e => e.Id);
```

```sql
-- the text parameter slot is lowered to a literal for this execution
select `Id` as `Id`
 from complex_entity
 where `String` = _utf8mb4 X'4F27427269656E'
```

A constant `SEPARATOR` keeps the literal form:

```csharp
var names = session.From<IComplexEntity>().Select(e => SqlFunctions.Sql.string_agg(e.String, ","));
```

```sql
select group_concat(`String` separator ',')
 from complex_entity
```

## Bulk insert

The native path is `MySqlBulkCopy`, a `LOAD DATA LOCAL INFILE` load, and it needs **both** prerequisites:
`AllowLoadLocalInfile=true` on the connection string (client side) and `local_infile=1` as the server variable
`@@GLOBAL.local_infile`. The server value is read with a read-only preflight (`select @@global.local_infile`),
and nextorm never enables either one. Without them `Auto` falls back only when the portable path honours the
whole request and `Native` refuses by name; a runtime `LOAD` failure is never replayed through the SQL path.

- The source is read in bounded chunks (`MaxBatchSize`, default 10 000 rows); each chunk is one load.
- `KeepIdentity` writes the explicit identity column under a scoped `NO_AUTO_VALUE_ON_ZERO` guard, so an
  explicit `0` is not replaced by a generated value.
- `IgnoreDuplicates` maps to `ConflictOption.Ignore` on the native load and `INSERT IGNORE` on the portable
  statement.
- `KeepNulls=false` needs a default-equivalent shape; `CheckConstraints=false`, `TableLock` and `FireTriggers`
  are refused (MySQL always checks constraints), and `Returning*` is refused — read keys with
  `CreateInsertBuilder`.
- `DatabaseName` renders `db.table`; `ServerName` is refused (no rerouting). `Timeout` is one
  whole-invocation budget; an expired budget is a `TimeoutException` and cancellation wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

The following table summarizes MySQL's provider-specific behavior:

| Aspect | MySQL |
|---|---|
| Parameter placeholder | `@name` |
| Concat | `concat(a, b)` |
| Coalesce | `coalesce` |
| Boolean literal | `1` / `0` (aliases `true` / `false`) |
| Identifier quoting | backticks (`` as `t1` ``) |
| Derived table alias | required |
| TVF alias | required |
| `FULL JOIN` | not supported (right join is) |
| `*ALL` | not supported (MySQL 8.0.31 has `INTERSECT`/`EXCEPT`, but not the `ALL` variants) |
| Text JSON | `json_value`/`json_query`/`json_modify`/`isjson` (over `JSON_EXTRACT`/`JSON_UNQUOTE`/`JSON_SET`/`JSON_VALID`) |
| Session/info functions | `current_user()`, `session_user()`, `schema()`, `database()`, `version()` |
| Arbitrary-value aggregate | `ANY_VALUE(x)` |
| Conditional function | `iif(cond, a, b)` → `if(cond, a, b)` |
| Window percentiles | not supported: `percentile_cont`/`percentile_disc` on a window throw `NotSupportedException` (MySQL has neither the functions nor `WITHIN GROUP`; `PERCENTILE_CONT` is MariaDB-only) |
| Median (analytic) | not supported: `SqlFunctions.MySql.median(v).Over(...)` throws `NotSupportedException("The median function is not supported by MySQL.")` |
| Generic percentile | not supported: `SqlFunctions.MySql.percentile(fraction, v)` throws `NotSupportedException("The percentile function is not supported by MySQL.")` |
| LOB streaming (`ToStream`/`ToTextReader`) | `NotSupportedException` |

MySQL 8.0.31 and later support `INTERSECT`/`EXCEPT`; the dialect rejects the `*ALL` variants with a
`NotSupportedException`, matching the engine.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `MYSQL` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-mysql"></a>[`QCC-001-MYSQL`](#qcc-001-mysql) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-mysql"></a>[`QCC-002-MYSQL`](#qcc-002-mysql) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mysql"></a>[`QCC-003-MYSQL`](#qcc-003-mysql) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-mysql"></a>[`QCC-004-MYSQL`](#qcc-004-mysql) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mysql"></a>[`QCC-005-MYSQL`](#qcc-005-mysql) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mysql"></a>[`QCC-006-MYSQL`](#qcc-006-mysql) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-mysql"></a>[`QCC-007-MYSQL`](#qcc-007-mysql) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-mysql"></a>[`QCC-008-MYSQL`](#qcc-008-mysql) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-mysql"></a>[`QCC-010-MYSQL`](#qcc-010-mysql) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-mysql"></a>[`QCC-011-MYSQL`](#qcc-011-mysql) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-mysql"></a>[`QCC-012-MYSQL`](#qcc-012-mysql) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013-mysql"></a>[`QCC-013-MYSQL`](#qcc-013-mysql) | [Typed recursive CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014-mysql"></a>[`QCC-014-MYSQL`](#qcc-014-mysql) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-016-mysql"></a>[`QCC-016-MYSQL`](#qcc-016-mysql) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017-mysql"></a>[`QCC-017-MYSQL`](#qcc-017-mysql) | [Named windows (`WINDOW`)](../features/index.md#qcc-017) | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-019-mysql"></a>[`QCC-019-MYSQL`](#qcc-019-mysql) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-mysql"></a>[`QCC-020-MYSQL`](#qcc-020-mysql) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-mysql"></a>[`QCC-021-MYSQL`](#qcc-021-mysql) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-mysql"></a>[`QCC-022-MYSQL`](#qcc-022-mysql) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-mysql"></a>[`QCC-023-MYSQL`](#qcc-023-mysql) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-mysql"></a>[`QCC-024-MYSQL`](#qcc-024-mysql) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-mysql"></a>[`QEX-001-MYSQL`](#qex-001-mysql) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-mysql"></a>[`QEX-002-MYSQL`](#qex-002-mysql) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-mysql"></a>[`QEX-003-MYSQL`](#qex-003-mysql) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-mysql"></a>[`QEX-004-MYSQL`](#qex-004-mysql) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-mysql"></a>[`QEX-005-MYSQL`](#qex-005-mysql) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-mysql"></a>[`QFN-001-MYSQL`](#qfn-001-mysql) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-mysql"></a>[`QFN-002-MYSQL`](#qfn-002-mysql) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-mysql"></a>[`QFN-003-MYSQL`](#qfn-003-mysql) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mysql"></a>[`QFN-004-MYSQL`](#qfn-004-mysql) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mysql"></a>[`QFN-006-MYSQL`](#qfn-006-mysql) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-mysql"></a>[`QLN-001-MYSQL`](#qln-001-mysql) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-mysql"></a>[`QLN-002-MYSQL`](#qln-002-mysql) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-mysql"></a>[`QLN-003-MYSQL`](#qln-003-mysql) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-mysql"></a>[`QSL-001-MYSQL`](#qsl-001-mysql) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-mysql"></a>[`QSL-002-MYSQL`](#qsl-002-mysql) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-mysql"></a>[`QSL-003-MYSQL`](#qsl-003-mysql) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-mysql"></a>[`DCX-001-MYSQL`](#dcx-001-mysql) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-mysql"></a>[`DCX-002-MYSQL`](#dcx-002-mysql) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-mysql"></a>[`DCX-003-MYSQL`](#dcx-003-mysql) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004-mysql"></a>[`DCX-004-MYSQL`](#dcx-004-mysql) | [Application-supplied `DbConnection`](../features/index.md#dcx-004) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-mysql"></a>[`DMP-001-MYSQL`](#dmp-001-mysql) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-mysql"></a>[`DMP-002-MYSQL`](#dmp-002-mysql) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-mysql"></a>[`DMP-003-MYSQL`](#dmp-003-mysql) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-mysql"></a>[`DRT-001-MYSQL`](#drt-001-mysql) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-mysql"></a>[`DRT-002-MYSQL`](#drt-002-mysql) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-mysql"></a>[`DRT-003-MYSQL`](#drt-003-mysql) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-mysql"></a>[`DOB-001-MYSQL`](#dob-001-mysql) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-mysql"></a>[`DOB-002-MYSQL`](#dob-002-mysql) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-mysql"></a>[`DOB-003-MYSQL`](#dob-003-mysql) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-mysql"></a>[`DOB-004-MYSQL`](#dob-004-mysql) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-mysql"></a>[`DOB-005-MYSQL`](#dob-005-mysql) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-mysql"></a>[`DWR-001-MYSQL`](#dwr-001-mysql) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-mysql"></a>[`DWR-002-MYSQL`](#dwr-002-mysql) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-mysql"></a>[`DWR-003-MYSQL`](#dwr-003-mysql) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004-mysql"></a>[`DWR-004-MYSQL`](#dwr-004-mysql) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-mysql"></a>[`DWR-006-MYSQL`](#dwr-006-mysql) | [Update from a join (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| <a id="dwr-007-mysql"></a>[`DWR-007-MYSQL`](#dwr-007-mysql) | [Delete based on an `INNER JOIN`](../features/index.md#dwr-007) | [Delete based on a join](../guide/18-delete-statement.md#delete-based-on-a-join) |
| <a id="dwr-012-mysql"></a>[`DWR-012-MYSQL`](#dwr-012-mysql) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| <a id="dwr-013-mysql"></a>[`DWR-013-MYSQL`](#dwr-013-mysql) | [`Native` bulk insert](../features/index.md#dwr-013) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-001-mysql"></a>[`DSC-001-MYSQL`](#dsc-001-mysql) | [Materialize a query into a table (`ToTable`)](../features/index.md#dsc-001) | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-002-mysql"></a>[`DSC-002-MYSQL`](#dsc-002-mysql) | [Materialize a query into a temporary table (`ToTempTable`)](../features/index.md#dsc-002) | [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| <a id="dsc-005-mysql"></a>[`DSC-005-MYSQL`](#dsc-005-mysql) | [Truncate a table (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| <a id="dsc-006-mysql"></a>[`DSC-006-MYSQL`](#dsc-006-mysql) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-mysql"></a>[`DCM-001-MYSQL`](#dcm-001-mysql) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-002-mysql"></a>[`DCM-002-MYSQL`](#dcm-002-mysql) | [Call a stored procedure (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Stored procedures (ExecuteProcedure)](../guide/14-raw-sql.md#stored-procedures-executeprocedure) |
| <a id="dcm-003-mysql"></a>[`DCM-003-MYSQL`](#dcm-003-mysql) | [Table-valued parameter (`ProcedureParameter.Table`)](../features/index.md#dcm-003) | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| <a id="dcm-004-mysql"></a>[`DCM-004-MYSQL`](#dcm-004-mysql) | [SQL batch of read queries (`Batch`)](../features/index.md#dcm-004) | [Executing statements in one batch](../guide/25-sql-batch.md) |

### Transactions and savepoints

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dss-001-mysql"></a>[`DSS-001-MYSQL`](#dss-001-mysql) | [Start, commit, and roll back a transaction](../features/index.md#dss-001) | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| <a id="dss-002-mysql"></a>[`DSS-002-MYSQL`](#dss-002-mysql) | [Enlist a transaction from an application-supplied `DbConnection`](../features/index.md#dss-002) | [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction) |
| <a id="dss-003-mysql"></a>[`DSS-003-MYSQL`](#dss-003-mysql) | [Create a savepoint and roll back to it](../features/index.md#dss-003) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| <a id="dss-004-mysql"></a>[`DSS-004-MYSQL`](#dss-004-mysql) | [Release a savepoint on the server](../features/index.md#dss-004) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-mysql"></a>[`SPE-001-MYSQL`](#spe-001-mysql) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-mysql"></a>[`SPE-002-MYSQL`](#spe-002-mysql) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-mysql"></a>[`SPE-003-MYSQL`](#spe-003-mysql) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-mysql"></a>[`PEX-001-MYSQL`](#pex-001-mysql) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-mysql"></a>[`PEX-002-MYSQL`](#pex-002-mysql) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-mysql"></a>[`PEX-003-MYSQL`](#pex-003-mysql) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-001-mysql"></a>[`PIN-001-MYSQL`](#pin-001-mysql) | [EF Core bridge (`CreateNextOrmContext`)](../features/index.md#pin-001) | [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| <a id="pin-002-mysql"></a>[`PIN-002-MYSQL`](#pin-002-mysql) | [LINQPad driver in dynamic mode](../features/index.md#pin-002) | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003-mysql"></a>[`PIN-003-MYSQL`](#pin-003-mysql) | [LINQPad driver in static mode](../features/index.md#pin-003) | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004-mysql"></a>[`PIN-004-MYSQL`](#pin-004-mysql) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-mysql"></a>[`PIN-005-MYSQL`](#pin-005-mysql) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider overview](overview.md)
- [MySQL and MariaDB-specific SQL](../guide/provider-specific-sql/mysql.md)
- [MariaDB](mariadb.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.mysql/MySqlDialect.cs`, `src/nextorm.mysql/MySqlDataSession.cs`,
`src/nextorm.mysql/DI/MySqlDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.mysql.tests/Dialect/MySqlDialectTests.cs`, `tests/nextorm.mysql.tests/SqlGeneration/SqlGenerationTests.cs`.
