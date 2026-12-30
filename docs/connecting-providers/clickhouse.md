# ClickHouse provider

> Use `nextorm.clickhouse` for ClickHouse; it renders `@name` parameters (rewritten to `{name:Type}` by the driver), backtick-quoted identifiers, `concat(...)` concatenation, `limit`/`offset` paging and ClickHouse type names.

**Prerequisites:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Two overloads are available on [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder)
(`src/nextorm.clickhouse/DI/ClickHouseDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

var builder = new DataSessionBuilder()
    .UseClickHouseSession("Host=localhost;Port=8123;Username=default;Password=secret;Database=app");

using var session = builder.CreateDataSession();   // IDataSession
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

using IDataSession session = new ClickHouseDataSession(
    "Host=localhost;Username=default;Database=app", new DataSessionBuilder());
```

> **Extension methods.** The ClickHouse-only fluent members — `Final`, `PreWhere`, `Settings`,
> `Sample`, `LimitBy`, `WithTotals`, `ArrayJoin`/`LeftArrayJoin`/`ArrayJoinElement`/`LeftArrayJoinElement`,
> `SemiJoin`/`AntiJoin`/`PasteJoin` and `j => j.Global()` — are not part of the common `nextorm` builder
> API. They ship with the `nextorm.clickhouse` package as extension methods; add
> `using NextORM.ClickHouse;` and the fluent chains below compile unchanged.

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

## Overview

[`ClickHouseDataSession`](xref:NextORM.ClickHouse.ClickHouseDataSession) (`src/nextorm.clickhouse/ClickHouseDataSession.cs`) wraps the official
`ClickHouse.Driver` ADO.NET provider. It creates a `ClickHouseConnection` from the connection string
and returns [`Instance`](xref:NextORM.ClickHouse.ClickHouseDialect.Instance) from its `Dialect` property.

[`ClickHouseDialect`](xref:NextORM.ClickHouse.ClickHouseDialect) (`src/nextorm.clickhouse/ClickHouseDialect.cs`) renders:

### SQL syntax and scalar functions

- parameter placeholder `@name`; the driver rewrites these to ClickHouse's native
  `{name:Type}` form and infers the type from the .NET value;
- backtick-quoted identifiers and aliases, escaping an embedded backslash (`\` → `\\`) and an embedded
  backtick (`` ` `` → ``` `` ```). The correction is ClickHouse-specific: MySQL and MariaDB also quote
  with backticks but do not treat backslash as an identifier escape, so their quoting is unchanged;
- native `UInt64` columns and `ulong`/`ulong?` properties/projections materialise through the row
  reader's `DbDataReader.GetFieldValue<ulong>` accessor, so no SQL cast is needed (MySQL/MariaDB
  `BIGINT UNSIGNED` benefits from the same accessor);
- string concatenation with the `concat(a, b, ...)` function;
- `coalesce(a, b)`, `true`/`false` boolean literals and `lengthUTF8(x)` for string length;
- `trimBoth`/`trimLeft`/`trimRight` for the three trim kinds;
- `now()` for local time and `now('UTC')` for UTC;
- `stdev`/`stdevp`/`var`/`varp` as `stddevSamp`/`stddevPop`/`varSamp`/`varPop`;
- `date_trunc(field, x)` as `dateTrunc('field', x)` (the plural ANSI sub-second parts are singularised;
  `decade`/`century`/`millennium` throw), and `date_add`/`DateTime.Add*` as the dedicated
  `addYears`/`addQuarters`/…/`addSeconds` functions (`year`/`decade`/`century` promote the operand to
  `DateTime64(6)` and scale `addYears`, so the SQL result type of those units is `DateTime64(6)` while
  the CLR API is unchanged; `millennium` throws before execution — on pinned ClickHouse 25.8 the
  supported year-family results stay within 1900–2299, arithmetic outside that range is unsupported,
  and inputs are normalized to microseconds, discarding finer precision),
  `end_of_month` as `toLastDayOfMonth(x)`;
### Date conversion functions

- the date conversion/part surface `SqlFunctions.ClickHouse.to_*` (gated by
  [`DateConversion`](xref:NextORM.Core.ISqlDialect.DateConversion)):
  `to_date`/`to_date_time`/`to_date32` as `toDate`/`toDateTime`/`toDate32`, the `to_year`/`to_quarter`/
  `to_month`/`to_day_of_month`/`to_day_of_week`/`to_day_of_year`/`to_hour`/`to_minute`/`to_second`
  accessors (and the `DateTime.Year`/`Month`/… projections) as `toYear`/`toQuarter`/… wrapped in
  `toInt32(...)` (the native `UInt8`/`UInt16` cannot be read back otherwise), `to_start_of_*` as
  `toStartOfYear`/`toStartOfQuarter`/`toStartOfMonth`/`toStartOfWeek`/`toStartOfDay`/`toStartOfHour`/
  `toStartOfMinute`/`toStartOfSecond`, `to_monday` as `toMonday` (ISO Monday, whereas `toStartOfWeek`
  starts on Sunday), `to_yyyymm`/`to_yyyymmdd` as `toInt32(toYYYYMM(...))`/`toInt32(toYYYYMMDD(...))`
  and `to_unix_timestamp` as `toInt64(toUnixTimestamp(...))`;
### Aggregates and JSON functions

- `string_agg(x, delimiter)` as `arrayStringConcat(groupArray(x), delimiter)`;
- `bit_and`/`bit_or`/`bit_xor` as `groupBitAnd`/`groupBitOr`/`groupBitXor`, `covar_pop`/`covar_samp` as
  `covarPop`/`covarSamp`, `corr` as `corr`, `arg_min`/`arg_max` as `argMin`/`argMax`, and an aggregate
  filter as the `-If` combinator (`countIf`/`sumIf`/`avgIf`/`minIf`/`maxIf`, emitted for the shared
  `SqlFunctions.Sql.count`/`sum`/`avg`/`min`/`max` when they take a predicate); the distinct-count aggregates
  `uniq`/`uniq_exact`/`uniq_combined`/`uniq_hll12` as `uniq`/`uniqExact`/`uniqCombined`/`uniqHLL12` wrapped
  in `toInt64(...)` to normalise the native `UInt64` to the declared CLR `long`; the
  count aggregates (`count`/`count_distinct` and the filtered `countIf`, plus
  `count_big`/`count_big_distinct`) are cast
  the same way — to `toInt32(...)` for the `int`-returning variants and `toInt64(...)` for the 64-bit
  ones; the
  parameterised quantile aggregates `quantile(level)(value)`/`quantileExact`/`quantileTiming` and
  `median` wrapped in `toFloat64(...)` (so every variant materialises as a CLR `double`); `median` is a
  plain aggregate (one row per group), and the generic `SqlFunctions.ClickHouse.percentile` has no native
  spelling and throws `NotSupportedException` rather than aliasing `quantile`/`median`; the
  arbitrary-value aggregate `any_agg` as `any` (cross-provider: `ANY_VALUE(x)` on MySQL) and the
  last-row aggregate `any_last` as `anyLast`; the array-returning aggregates `group_array`/`group_uniq_array`
  as `groupArray`/`groupUniqArray` (materialised as a CLR `T[]`); the sequence/funnel aggregates
  `window_funnel`/`sequence_match`/`retention` as `windowFunnel`/`sequenceMatch`/`retention`
  (`windowFunnel`/`sequenceMatch` are wrapped in `toInt32(...)`; `retention` is normalised server-side to the
  declared `int[]`, and `top_k`, `top_k_weighted`, `group_array`, `group_uniq_array`, `array_map` and all
  three `range` overloads likewise return their declared CLR array type);
- the string-JSON extractors `json_extract_string`/`json_extract_int`/`json_extract_float`/
  `json_extract_bool`/`json_extract_raw`/`json_has`/`json_type` as `JSONExtractString`/`JSONExtractInt`/
  `JSONExtractFloat`/`JSONExtractBool`/`JSONExtractRaw`/`JSONHas`/`JSONType`, `json_length` as
  `toInt64(JSONLength(...))`, the array-returning `json_extract_keys`/`json_extract_array_raw`/
  `json_extract_keys_and_values` as `JSONExtractKeys`/`JSONExtractArrayRaw`/`JSONExtractKeysAndValues`
  (projecting as `string[]`/`Tuple<string, T>[]`; the value type of the last is a non-nullable generic),
  and the flat-JSON fast path `visit_param_extract_string`/`_int`/`_float`/
  `_bool`/`_raw` as `visitParamExtractString`/`visitParamExtractInt`/`visitParamExtractFloat`/
  `visitParamExtractBool`/`visitParamExtractRaw`; the JSONPath scalars `json_value`/`json_query`/
  `json_exists` as `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS` and the native-JSON functions `json_all_paths`/
  `json_all_paths_with_types`/`to_json_string` as `JSONAllPaths`/`JSONAllPathsWithTypes`/`toJSONString`
  (same [`SupportsJsonExtract`](xref:NextORM.Core.ISqlDialect.SupportsJsonExtract) gate);
  the dictionary functions `dict_get`/`dict_get_or_default`/
  `dict_has`/`dict_get_hierarchy`/`dict_get_children`/`dict_is_in` as
  `dictGet`/`dictGetOrDefault`/`dictHas`/`dictGetHierarchy`/`dictGetChildren`/`dictIsIn`;
### Query shape and table functions

- the super-aggregate `GROUP BY ... WITH TOTALS` modifier ([`SupportsGroupByWithTotals`](xref:NextORM.Core.ISqlDialect.SupportsGroupByWithTotals))
  via `EntityBuilder.WithTotals()`;
- ClickHouse type names in casts (`Int32`, `Int64`, `Float64`, `Decimal(38, 10)`, …);
- `limit n` / `limit n offset m` paging; an offset without a limit becomes
  `limit 18446744073709551615 offset m`, because ClickHouse only accepts `offset` together with `limit`;
- `LIMIT n BY expr` ([`LimitBy`](xref:NextORM.Core.ISqlDialect.LimitBy)) via
  `EntityBuilder.LimitBy(...)`: at most `n` rows per distinct key, emitted after `ORDER BY` and before the
  final `LIMIT`;
- the `numbers`/`numbers_mt` table functions via `SqlFunctions.ClickHouse.numbers(...)` (the `UInt64`
  `number` column is cast to `Int64` through a wrapping subquery so the row reader can materialise it)
  and the `zeros`/`zeros_mt` row-count table functions via `SqlFunctions.ClickHouse.zeros(...)`
  (`IZerosRow`, the `zero UInt8` column materialises directly as `byte`); the server/cluster table
  functions `url`/`s3`/`file`/`remote`/`remote_secure`/`cluster`/`cluster_all_replicas` are also
  pre-declared (the row shape is declared by the caller's generic `TRow` interface, which must match the
  `structure` argument or the target table); the `values` table function
  (`SqlFunctions.ClickHouse.values<TRow>(tuples)`) renders its `structure` from `TRow`
  ([`SupportsResultSchema(TableFunctionSchema)`](xref:NextORM.Core.ISqlDialect.SupportsResultSchema(NextORM.Core.TableFunctionSchema))) and takes the
  verbatim tuple list as its argument;
### Query modifiers and joins

- the query modifiers `FINAL`/`SAMPLE`/`PREWHERE`/`SETTINGS` via `Final()`, `Sample(ratio[, offset])`,
  `PreWhere(predicate)` and `Settings(("key", "value"), ...)`
  ([`SupportsFinal`](xref:NextORM.Core.ISqlDialect.SupportsFinal)/[`SupportsSample`](xref:NextORM.Core.ISqlDialect.SupportsSample)/[`SupportsPreWhere`](xref:NextORM.Core.ISqlDialect.SupportsPreWhere)/[`SupportsSettings`](xref:NextORM.Core.ISqlDialect.SupportsSettings));
  `FINAL`/`PREWHERE` need a table engine that supports them (the `Memory` engine rejects both);
- the portable conditional `iif` as `if(condition, a, b)` ([`Iif`](xref:NextORM.Core.ISqlDialect.Iif),
  [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))), the ClickHouse-only multi-branch `multiIf` built with
  `when(...)`/`otherwise(...)` ([`MultiIf`](xref:NextORM.Core.ISqlDialect.MultiIf),
  [`IMultiIfRenderer.Render`](xref:NextORM.Core.IMultiIfRenderer.Render(System.Collections.Generic.IReadOnlyList{System.String},System.Type))), and the `percent_rank()`/`cume_dist()`,
  `nth_value(expr, n)` and frame-respecting `lagInFrame(value[, offset[, default]])`/`leadInFrame(...)`
  window functions ([`SupportsPercentRankCumeDist`](xref:NextORM.Core.ISqlDialect.SupportsPercentRankCumeDist),
  [`SupportsNthValue`](xref:NextORM.Core.ISqlDialect.SupportsNthValue),
  [`SupportsInFrameWindowFunctions`](xref:NextORM.Core.ISqlDialect.SupportsInFrameWindowFunctions));
- the distributed `GLOBAL IN` predicate via
  [`SqlFunctions.ClickHouse.global_in`](xref:NextORM.Core.ClickHouseFunctions.global_in``1(``0,NextORM.Core.QueryCommand{``0})) (over a subquery or a
  value list, [`SupportsGlobalPredicates`](xref:NextORM.Core.ISqlDialect.SupportsGlobalPredicates));
  negate with C# `!` for `GLOBAL NOT IN`;
- the join strictness/kind modifiers `ANY`/`ALL`/`ASOF` via
  [`JoinOptions.WithStrictness`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.WithStrictness(NextORM.Core.JoinOptions,NextORM.Core.JoinStrictness)) in a join's trailing lambda
  ([`SupportsJoinStrictness`](xref:NextORM.Core.ISqlDialect.SupportsJoinStrictness),
  [`MakeJoinKeyword`](xref:NextORM.Core.ISqlDialect.MakeJoinKeyword(NextORM.Core.JoinType,NextORM.Core.JoinStrictness,System.Boolean,NextORM.Core.KeywordCase)), enum `JoinStrictness`).
  `LEFT ANY JOIN` keeps a single right-hand row per left-hand row, `ALL` keeps every match and
  `ASOF` needs one equi-join column plus a final inequality. The `SEMI`/`ANTI`/`PASTE` kinds have
  dedicated builder methods: [`SemiJoin`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.SemiJoin``2(NextORM.Core.EntityBuilder{``0},NextORM.Core.EntityBuilder{``1},System.Linq.Expressions.Expression{System.Func{``0,``1,System.Boolean}},System.Action{NextORM.Core.JoinOptions}))/`AntiJoin` return only the
  left-hand columns for left rows that do (respectively do not) have a match, and `PasteJoin` pairs the
  two sources by row position with no `ON` (yielding as many rows as the shorter side). They are gated
  by [`SupportsSemiAntiJoin`](xref:NextORM.Core.ISqlDialect.SupportsSemiAntiJoin)/`SupportsPasteJoin`.
  The `GLOBAL` variant (resolved once and broadcast for distributed queries) is set with
  [`JoinOptions.Global`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.Global(NextORM.Core.JoinOptions)) and combines with strictness
  (`global left any join`, [`SupportsGlobalJoin`](xref:NextORM.Core.ISqlDialect.SupportsGlobalJoin)).

The declared contract for the variability aggregates is the shared one: `Stdev`/`Var` are `null` for
zero or one contributing value, `Stdevp`/`Varp` are `null` for zero and `0.0` for one. For this change the
ClickHouse arm was verified at SQL generation only (`stddevSamp`/`stddevPop`/`varSamp`/`varPop` above),
not against a live server: no live result is claimed and no NaN/Inf normalization is implied. The live
arms of this change were SQLite and PostgreSQL.

The `avg` result follows the SQL-standard contract on ClickHouse: over an empty input or an input whose
values are all `NULL` it is SQL `NULL`, not ClickHouse's native `nan`. The dialect restores that with a
row-eligibility check around the aggregate — `if(count(x)=0, cast(null as Nullable(Float64)), avg(x))`,
`if(countIf(isNotNull(x) AND p)=0, ..., avgIf(x, p))` for a filtered AVG and the same `count(x) over (...)`
check for a window AVG (with the identical partition/order/frame). No `nan`/`isFinite` test is involved:
the check counts eligible rows, not the result, so a genuine `NaN` or ±infinity produced by non-empty
data is returned unchanged. This applies to ordinary, `DISTINCT`, filtered and window AVG alike.

ClickHouse has no recursive CTE support, so the dialect declares every CTE with plain `with`.

### Declaring the server version

The server version is a caller declaration, never probed: without one the provider keeps the pinned
25.8 baseline and refuses every function introduced later. When the deployment provably runs a newer
server, declare it through the versioned constructor (the connection-string and caller-connection
overloads both accept it):

```csharp
using var session = new ClickHouseDataSession(
    new Version(25, 9),
    "Host=localhost;Username=default;Database=app",
    new DataSessionBuilder());
```

A declared version of 25.9 or later enables the native `arrayExcept` behind
`SqlFunctions.ClickHouse.array_except`; the two-array call renders as `arrayExcept(...)` (the native
function takes exactly two arrays, so any other arity is refused before SQL). A context without an explicit version rejects the call. If you declare an older version (for example
`25.8`), the
`NotSupportedException` names both the required `25.9` and the declared version and is thrown before
any SQL is emitted.

A concrete context type carries one immutable declaration, because the plan cache is keyed by the
context type. Declare each version through its own subclass:

```csharp
// One context type = one immutable declaration.
public sealed class Declared25Context : ClickHouseDataSession
{
    public Declared25Context(string connectionString, DataSessionBuilder optionsBuilder)
        : base(new Version(25, 9), connectionString, optionsBuilder)
    {
    }
}

var builder = new DataSessionBuilder();
builder.SessionFactory = b => new Declared25Context(connectionString, b);   // the DI path
```

A second, different declaration for the same type throws `InvalidOperationException` before any query
is prepared. The client and data-source constructors are unversioned: they always create the
pinned-baseline dialect.

## Vector search

The shared `VectorSearch` API (`QCC-018-CH`) maps the shared `Vector` value to a native
`Array(Float32)` column: parameters bind as `Array(Float32)` and stored values read back as `Vector`.
Metrics use the native `cosineDistance` (Cosine), `L2Distance` (Euclidean) and negated `dotProduct`
(DotProduct, so the emitted distance is the negative inner product and lower is nearer, as on every
provider). `SqlFunctions.VectorDistance` uses the same native forms.

`Exact` wraps the native call in `toFloat64(...)`, so its ordering cannot engage a
`vector_similarity` index: an exact search always returns the true topK among the filtered rows,
even when an ANN index is present. `Approximate` keeps the bare `cosineDistance`/`L2Distance` call,
the form a matching `vector_similarity('hnsw', ...)` index can serve, and is supported only for an
unfiltered direct-table query. A filtered approximate request and a `DotProduct` approximate request
are refused naming the metric and mode (ClickHouse would post-filter or brute-force pre-filter, and
the 25.8 index supports only `cosineDistance` and `L2Distance`); use `Exact` there. Table and index
DDL are application-managed:

```sql
CREATE TABLE documents
(
    id Int32,
    embedding Array(Float32),
    INDEX idx_embedding embedding TYPE vector_similarity('hnsw', 'cosineDistance', 3)
)
ENGINE = MergeTree
ORDER BY id;
```

Vector-search support is scoped to ClickHouse 25.8: the undeclared dialect keeps the pinned 25.8
baseline and supports vector search; a dialect declaring a server version older than 25.8 refuses it. Verify index participation with
`EXPLAIN indexes = 1` (a `Skip` entry naming the `vector_similarity` index). See
[exact and approximate search by provider](../guide/36-ai-and-vector-search.md#exact-and-approximate-search-by-provider)
for the mode requirements and limits.

## Table-valued parameters

ClickHouse emulates a table-valued parameter with a native array bound through `ProcedureParameter.Table<T>` ([`SupportsTableValuedParameters`](xref:NextORM.Core.ISqlDialect.SupportsTableValuedParameters) is `true`): a scalar row type binds as `Array(T)` and an entity row type as `Array(Tuple(col1, col2, ...))`, and the server expands the array with `arrayJoin`. The provider sets the driver's explicit `ClickHouseType` (wrapping a nullable column in `Nullable(...)`) because the driver infers a non-nullable type from a CLR value and would otherwise fail to serialize a null element or an empty array. A `decimal` column binds as the declared `Decimal(p, s)` (from `[DecimalPrecision(p, s)]` or the fluent mapping) or `Decimal(38, 10)` when none is declared.

```csharp
using var session = new ClickHouseDataSession(
    "Host=localhost;Username=default;Database=app", new DataSessionBuilder());

// scalar set -> typed arrayJoin source over the captured array
var ids = new[] { 3, 1, 2 };
var values = session.FromArrayJoin(() => ids)
    .OrderBy(r => r.Value)
    .Select(r => r.Value)
    .ToList();   // [1, 2, 3]

// entity set -> select t.1, t.2 from (select arrayJoin(@rows) as t)
using var entity = session.ExecuteRaw(
    "select t.1 as Id, t.2 as Name from (select arrayJoin(@rows) as t) order by Id",
    [ProcedureParameter.Table("rows", new[]
    {
        new TvpRow { Id = 2, Name = "beta" },
        new TvpRow { Id = 1, Name = null },
    })]);
var rows = entity.Read<TvpRow>();

public sealed class TvpRow
{
    public int Id { get; set; }
    public string? Name { get; set; }
}
```

The `format(JSONEachRow, ...)`, `values()` and `input()` forms are **not** used for a bound parameter — `format`/`values` require a literal structure and `input` is valid only in `INSERT ... SELECT`, so the array form is the supported emulation. ClickHouse has **no stored procedures** ([`SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures) is `false`, and `ExecuteProcedure` throws `NotSupportedException`), so an entity parameter is consumed by `ExecuteRaw`/`ExecuteRawAsync` SQL that calls `arrayJoin` itself, while a scalar set can use the typed [`FromArrayJoin`](xref:NextORM.ClickHouse.ClickHouseTvfExtensions.FromArrayJoin``1(NextORM.Core.IDataSession,System.Linq.Expressions.Expression{System.Func{``0[]}})) source over the captured array instead. `TypeName` is SQL Server only and is rejected with `ArgumentException`. An empty set binds an empty array, and null elements, nullable columns and empty sets are covered by the provider tests. Only CLR types with a ClickHouse mapping are supported — the scalar column set (the integer types, `float`/`double`, `decimal` as the declared `Decimal(p, s)` or `Decimal(38, 10)`, `bool`, `string`/`char`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`, an enum as its underlying number; `TimeOnly` as `String` formatted invariantly as `HH:mm:ss.fffffff`, `TimeSpan` as `Int64` in its mapped duration unit (ticks by default), and `byte[]` as `String`); any other column type throws `NotSupportedException`. A `byte[]` column is bound as `String`, so the row reader returns a `string`, not a `byte[]` — do not rely on a `byte[]` round-trip. The set is sent as one array parameter, not streamed or copied, so use the driver's binary insert API for very large sets. See [Raw SQL: table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters).

## Bulk insert

The native path is `ClickHouseClient.InsertBinaryAsync` through the context's own client, so it needs a
`ClickHouse.Driver` client (`ClickHouseClient`/`ClickHouseDataSource` — the `UseClickHouse` overloads). Client
settings are copied for the insert; the caller's settings object and the connection's settings are never
mutated.

The native path goes through the regular bulk insert builder; the `ClickHouse(...)` group sets parallelism
and session:

```csharp
var written = session.CreateBulkInsertBuilder<IOrder>(o => o.ClickHouse(new ClickHouseBulkInsertOptions
    {
        MaxDegreeOfParallelism = 4,
    }))
    .Values(new[]
    {
        new Order { CustomerId = 1, Total = 10m },
        new Order { CustomerId = 2, Total = 20m },
    })
    .BulkInsert();
// written == 2
```

- `ClickHouse(new ClickHouseBulkInsertOptions { ... })` carries `MaxDegreeOfParallelism` and `UseSession`:
  `null` preserves the configured value/session, `true` requires an actual session id, and `false` explicitly
  requests a sessionless non-temporary insert. A parallelism above one cannot be combined with a session
  (ClickHouse allows one concurrent query per session) and is refused by name; a non-positive parallelism is an
  argument error.
- The adapter reads the source in bounded chunks (`MaxBatchSize`, default 10 000 rows), awaits every driver
  call before pulling the next chunk, and reports progress only after a chunk completes.
- Only ordinary and `DEFAULT` columns are writable: a mapped ALIAS or MATERIALIZED column is refused by name
  (the catalog is read once per target). `KeepIdentity` writes the explicit value.
- `IgnoreDuplicates`, `Returning*`, `TableLock`, `FireTriggers` and `CheckConstraints=false` are refused;
  `KeepNulls=false` needs a default-equivalent shape.
- `DatabaseName` renders `db.table`; `ServerName` is refused (no rerouting). `Timeout` is one
  whole-invocation budget with a linked cancellation; an expired budget is a `TimeoutException` and
  cancellation wins.

`ClickHouse.Driver` 1.4.0's `ClickHouseBulkCopy` class is **not** obsolete — only its `InitAsync` method is —
so the class is not why nextorm uses `InsertBinaryAsync`: the binary insert API is what carries the
per-insert settings copy and the session/parallelism contract. See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

The following table summarizes the dialect's behavior:

| Aspect | ClickHouse |
|---|---|
| Parameter placeholder | `@name` (driver rewrites to `{name:Type}`) |
| Table-valued parameters | bound `Array(T)` (scalar) / `Array(Tuple(...))` (entity) expanded with `arrayJoin(@p)`; `TypeName` rejected, no stored procedures |
| Concat | `concat(a, b)` |
| Coalesce | `coalesce` |
| Boolean literal | `true` / `false` |
| Identifier quoting | backticks (`` as `t1` ``); embedded `\` and backtick escaped |
| Derived table alias | required |
| TVF alias | required |
| `*ALL` | supported |
| Recursive CTE | not supported (the `recursive` modifier is omitted) |
| `date_trunc` | `dateTrunc('field', x)` |
| Date arithmetic | `addDays(x, n)` … `addYears(x, (n) * 10)`; `toLastDayOfMonth(x)` |
| Date conversion / parts | `toDate`/`toDateTime`/`toDate32`, `toYear`/… (as `toInt32(...)`), `toStartOf*`, `toMonday`, `toInt32(toYYYYMM(...))`/`toInt32(toYYYYMMDD(...))`, `toInt64(toUnixTimestamp(...))` |
| `string_agg` | `arrayStringConcat(groupArray(x), delimiter)` (no `array_agg`) |
| Bit / statistical aggregates | `groupBitAnd`/`groupBitOr`/`groupBitXor`; `corr`/`covarPop`/`covarSamp` |
| Regression aggregates | not supported (`regr_*` is PostgreSQL-only) |
| Boolean aggregates | not supported (`bool_and`/`bool_or`/`every` are PostgreSQL-only) |
| Filtered aggregate | the `-If` combinator `countIf`/`sumIf`/`avgIf`/`minIf`/`maxIf`, emitted from the shared filter API (no ANSI `filter (where ...)`) |
| ArgMin / ArgMax | `argMin`/`argMax` |
| quantile / median | `quantile(0.5)(x)`, `quantileExact(0.9)(x)`, `quantileTiming(0.5)(x)`, `median(x)` (as `toFloat64(...)`, aggregate: one row per group); generic `percentile` and the window `percentile_cont`/`percentile_disc` throw `NotSupportedException` |
| any_agg (arbitrary value) | `any(x)` (cross-provider; `ANY_VALUE(x)` on MySQL) |
| any_last (last row) | `anyLast(x)` |
| Conditional function | `iif(cond, a, b)` → `if(cond, a, b)`; `multi_if(when(c1, v1), ..., otherwise(v))` → `multiIf(c1, v1, ..., v)` |
| Window functions | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` supported; `lag_in_frame`/`lead_in_frame` → `lagInFrame`/`leadInFrame` (frame-respecting; the plain `lag`/`lead` reject an explicit frame on ClickHouse) |
| String JSON | `JSONExtractString`, `JSONExtractInt`, `JSONExtractFloat`, `JSONExtractBool`, `JSONExtractRaw`, `JSONHas`, `toInt64(JSONLength(...))`, `JSONType`, `JSONExtractKeys`/`JSONExtractArrayRaw` (`string[]`), `JSONExtractKeysAndValues` (`Tuple<string, T>[]`), `visitParamExtract*`, `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS` (JSONPath) |
| Native JSON functions | `json_all_paths` → `JSONAllPaths` (projects as `string[]`), `json_all_paths_with_types` → `JSONAllPathsWithTypes` (native `Map(String, String)` surfaced as `Dictionary<string, string>`; `mapKeys`/`mapValues` bridge to a collection), `to_json_string` → `toJSONString`; all take a native `JSON` value (`CAST(col AS JSON)` for a `String` column), while a native `JSON` *column type* maps only as a bare `JsonObject` |
| Dictionaries | `dictGet`, `dictGetOrDefault`, `dictHas`, `dictGetHierarchy`, `dictGetChildren`, `dictIsIn` (needs a configured `CREATE DICTIONARY`) |
| Session/info functions | `currentUser()`, `currentDatabase()`, `version()` (`session_user`/`current_schema` are not available) |
| `GROUP BY ... WITH TOTALS` | `with totals` (the extra totals row is not surfaced by `ClickHouse.Driver`) |
| `LIMIT n BY expr` | `limit [offset, ]n by col1, col2` (before the final `LIMIT`) |
| Query modifiers | `final`, `sample r [offset o]`, `prewhere`, `settings k = v` (`FINAL`/`PREWHERE` need a supporting table engine) |
| Table functions | `numbers`/`numbers_mt` (the `UInt64 number` column is cast to `Int64`), `zeros`/`zeros_mt` (`zero UInt8`), `generateRandom` (the built-in `generate_random()`/`generate_random(seed)` fix the structure `id UInt64, value Float64, name String` and cast `id` to `Int64`), and the server/cluster functions `url(url, format, structure)`, `s3(url, format, structure)`, `file(path, format, structure)`, `remote(addresses, db, table)`, `remote_secure(...)`, `cluster(cluster, db, table)`, `cluster_all_replicas(...)` (the row shape is the caller's `TRow` interface) |
| Array functions | over `Array(T)` columns/expressions: `length`, `has`, `indexOf`, `hasAny`, `hasAll`, `startsWith`, `endsWith`, `hasSubstr`, `arrayStringConcat`, `splitByChar`, `arraySort`, `arrayReverse`, `arrayDistinct`, `range`, `arrayEnumerate`, `arrayCumSum`, `arraySlice`, `arrayPushBack`; the CLR `string.Split` renders as `splitByChar(separator, value)` under [`StringSplit`](xref:NextORM.Core.ISqlDialect.StringSplit) (one-character separator only); `arrayJoin(array)` expands one row per element, and `EntityBuilder.ArrayJoin`/`LeftArrayJoin` render the `[left ]array join expr, ...` clause. `EntityBuilder.ArrayJoinElement`/`LeftArrayJoinElement` additionally bind the expanded element to `ArrayJoinProjection<TEntity, TElement>.Element` (with the original entity at `.Item1`); the clause expression is aliased and `p.Element` references that alias (see [`ClickHouseFunctions`](xref:NextORM.Core.ClickHouseFunctions), [`ArrayJoinKind`](xref:NextORM.Core.ArrayJoinKind), [`ArrayJoinProjection`](xref:NextORM.Core.ArrayJoinProjection`2)) |
| Tuple surface | a native `Tuple(...)` column/expression projects as `System.Tuple<...>` (arity 1–7); `Tuple.Create(a, b, ...)` renders `tuple(a, b, ...)` and `System.Tuple<...>.ItemN` renders `tupleElement(t, n)`, both under [`SupportsTupleFunctions`](xref:NextORM.Core.ISqlDialect.SupportsTupleFunctions); `untuple` is not supported (it changes the result column set) |
| Native JSON column type | a native object-rooted `JSON` type: a `[JsonColumn]` property (`Auto`/`Native`: object-root POCO/`JsonObject`/`JsonDocument`/`JsonElement`) and a bare `JsonObject`/`JsonDocument`/`JsonElement` property (read and parameter) map to it; arrays/scalar roots fail closed. A bare top-level scalar `Select(x => x.Doc)` is not handled by the core projection classifier — use an anonymous type or a DTO. `Text` keeps a `String` column; a bare `string` and the legacy `Object('json')` alias are not supported. See [JSON support](../guide/16-json.md#map-a-clr-object-to-a-native-json-column) |
| LOB streaming (`ToStream`/`ToTextReader`) | `NotSupportedException` (the driver exposes no streaming getters) |

### String literals and LIKE escapes

An inline string literal is single-quoted with apostrophes and backslashes doubled and the other C0
characters written as `\xNN`. An `ESCAPE` clause is **never** emitted: the engine rejects every
spelling of it, and the `LIKE` pattern literal already carries `\%`/`\_`. A custom `LIKE` escape
character (the third argument of `SqlFunctions.Sql.like`) therefore fails closed with
`NotSupportedException` naming ClickHouse.

```sql
select `Id` as `Id`
 from simple_entity
 where `Name` like 'a\%b'
```

## Notes and limitations

- The native `arrayExcept` exists only from ClickHouse 25.9. `SqlFunctions.ClickHouse.array_except`
  stays in the public API: an undeclared context keeps the pinned 25.8 refusal
  (`NotSupportedException` at translation time, no SQL), a context declaring 25.9 or later renders
  `arrayExcept(...)`, and a context declaring an older version refuses with a message naming the
  required `25.9` and the declared version. See
  [Declaring the server version](#declaring-the-server-version).
- `GROUP BY ... WITH TOTALS` renders correctly, but the official `ClickHouse.Driver` returns the totals
  row in a separate response block it does not expose through `IDataReader`, so only the group rows are
  materialised. Use it if your driver surfaces totals; nextorm itself only emits the modifier.
- ClickHouse parameters are sent as HTTP query parameters. A bulk insert should use the provider's native
  binary path (see [Bulk insert](#bulk-insert)), which the query builder exposes through
  `CreateBulkInsertBuilder`; an `INSERT ... VALUES` statement remains the portable fallback
  (`Mode.Portable`).
- Null parameter values cannot have their ClickHouse type inferred from the CLR value alone. When a
  query binds a `null` parameter, set an explicit parameter type at the driver level (for example with
  a custom resolver) or cast the placeholder in SQL.
- ClickHouse rejects an explicit window frame on the standard `lag`/`lead` (and other non-frame-aware
  window functions) with `BAD_ARGUMENTS`. Use `SqlFunctions.ClickHouse.lag_in_frame`/`lead_in_frame`
  when the calculation must respect the frame; their `lag`/`lead` spelling is frame-agnostic.
- `multi_if` returns the common supertype ClickHouse infers for its branches. When `TResult` is a
  numeric CLR type the whole call is cast to it (`cast(multiIf(...) as Int64)`, `Float64`, ...), because
  ClickHouse would otherwise materialise the common type (for example `UInt8` for small integer
  literals), which would not match the declared CLR `TResult`; non-numeric results (string, date) are
  not cast, so choose a `TResult` matching the branches for those.
- The native-JSON functions (`json_value`/`json_query`/`json_exists`, `json_all_paths`/
  `json_all_paths_with_types`/`to_json_string`) are gated by `SupportsJsonExtract`. The `JSONAllPaths`
  pair takes a native `JSON` value (cast a `String` column with `CAST(col AS JSON)`); `json_all_paths`
  projects as `string[]`, and `json_all_paths_with_types` surfaces the native `Map(String, String)` as
  `Dictionary<string, string>` (`mapKeys`/`mapValues` bridge it to a collection). The native `JSON` *column*
  type is object-rooted and backs a `[JsonColumn]` property (`Auto`/`Native`: object-root POCO/`JsonObject`/
  `JsonDocument`/`JsonElement`) as well as a bare `JsonObject`/`JsonDocument`/`JsonElement` projection and
  parameter; project through an anonymous type or a DTO because a bare top-level scalar `Select(x => x.Doc)`
  is not handled by the core projection classifier. An empty `{}` stays a non-null value and SQL `NULL` in
  `Nullable(JSON)` stays distinct from it. Arrays/scalar roots fail closed with `NotSupportedException`; a
  bare `string` read over a `JSON` column and the legacy `Object('json')` alias are not supported — the
  alias needs a connection-level `allow_experimental_object_type` (which nextorm never sets) and even then
  reads materialize as `Tuple<SByte,String>`, not through the native `JsonObject` transport
  ([JSON support](../guide/16-json.md#map-a-clr-object-to-a-native-json-column)).
- `hits_v1` and similar wide tables have far more columns than an entity interface declares. Rather
  than mapping every column, project the extra ones by name with
  [`SqlFunctions.Column<T>`](xref:NextORM.Core.SqlFunctions.Column``1(System.Object,System.String)) (see
  [Querying and projections](../guide/02-projections.md#columns-by-name)); the name is a raw name,
  always safely quoted by the dialect (independently of the
  [`UseQuotedIdentifiers`](xref:NextORM.Core.DataSessionBuilder.UseQuotedIdentifiers(System.Boolean))
  option).
- The LOB streaming terminals (`ToStream`/`ToTextReader`) are rejected with `NotSupportedException`:
  `ClickHouse.Driver` exposes no streaming getters (see
  [Streaming large objects](../guide/28-large-objects.md)).

## Supported features

In the [provider feature registry](../features/provider-registry.md), `CH` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-ch"></a>[`QCC-001-CH`](#qcc-001-ch) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-ch"></a>[`QCC-002-CH`](#qcc-002-ch) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-ch"></a>[`QCC-003-CH`](#qcc-003-ch) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-ch"></a>[`QCC-004-CH`](#qcc-004-ch) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-ch"></a>[`QCC-005-CH`](#qcc-005-ch) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-ch"></a>[`QCC-006-CH`](#qcc-006-ch) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-ch"></a>[`QCC-007-CH`](#qcc-007-ch) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-ch"></a>[`QCC-008-CH`](#qcc-008-ch) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009-ch"></a>[`QCC-009-CH`](#qcc-009-ch) | [`FULL JOIN`](../features/index.md#qcc-009) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-ch"></a>[`QCC-010-CH`](#qcc-010-ch) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-ch"></a>[`QCC-011-CH`](#qcc-011-ch) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-ch"></a>[`QCC-012-CH`](#qcc-012-ch) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-014-ch"></a>[`QCC-014-CH`](#qcc-014-ch) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-015-ch"></a>[`QCC-015-CH`](#qcc-015-ch) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| <a id="qcc-016-ch"></a>[`QCC-016-CH`](#qcc-016-ch) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017-ch"></a>[`QCC-017-CH`](#qcc-017-ch) | [Named windows (`WINDOW`)](../features/index.md#qcc-017) | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-018-ch"></a>[`QCC-018-CH`](#qcc-018-ch) | [Nearest-vector search with `VectorSearch`](../features/index.md#qcc-018) | [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |
| <a id="qcc-019-ch"></a>[`QCC-019-CH`](#qcc-019-ch) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-ch"></a>[`QCC-020-CH`](#qcc-020-ch) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-ch"></a>[`QCC-021-CH`](#qcc-021-ch) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-ch"></a>[`QCC-022-CH`](#qcc-022-ch) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-ch"></a>[`QCC-023-CH`](#qcc-023-ch) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-ch"></a>[`QCC-024-CH`](#qcc-024-ch) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-ch"></a>[`QEX-001-CH`](#qex-001-ch) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-ch"></a>[`QEX-002-CH`](#qex-002-ch) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-ch"></a>[`QEX-003-CH`](#qex-003-ch) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-ch"></a>[`QEX-004-CH`](#qex-004-ch) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-ch"></a>[`QEX-005-CH`](#qex-005-ch) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-ch"></a>[`QFN-001-CH`](#qfn-001-ch) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-ch"></a>[`QFN-002-CH`](#qfn-002-ch) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-ch"></a>[`QFN-003-CH`](#qfn-003-ch) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-ch"></a>[`QFN-004-CH`](#qfn-004-ch) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-005-ch"></a>[`QFN-005-CH`](#qfn-005-ch) | [Date truncation with `SqlFunctions.Sql.date_trunc`](../features/index.md#qfn-005) | [Date truncation (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#date-truncation-postgresql-sql-server-clickhouse) |
| <a id="qfn-006-ch"></a>[`QFN-006-CH`](#qfn-006-ch) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-ch"></a>[`QLN-001-CH`](#qln-001-ch) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-ch"></a>[`QLN-002-CH`](#qln-002-ch) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-ch"></a>[`QLN-003-CH`](#qln-003-ch) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-ch"></a>[`QSL-001-CH`](#qsl-001-ch) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-ch"></a>[`QSL-002-CH`](#qsl-002-ch) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-ch"></a>[`QSL-003-CH`](#qsl-003-ch) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-ch"></a>[`DCX-001-CH`](#dcx-001-ch) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-ch"></a>[`DCX-002-CH`](#dcx-002-ch) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-ch"></a>[`DCX-003-CH`](#dcx-003-ch) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004-ch"></a>[`DCX-004-CH`](#dcx-004-ch) | [Application-supplied `DbConnection`](../features/index.md#dcx-004) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-ch"></a>[`DMP-001-CH`](#dmp-001-ch) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-ch"></a>[`DMP-002-CH`](#dmp-002-ch) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-ch"></a>[`DMP-003-CH`](#dmp-003-ch) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-ch"></a>[`DRT-001-CH`](#drt-001-ch) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-ch"></a>[`DRT-002-CH`](#drt-002-ch) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-ch"></a>[`DRT-003-CH`](#drt-003-ch) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-ch"></a>[`DOB-001-CH`](#dob-001-ch) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-ch"></a>[`DOB-002-CH`](#dob-002-ch) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-ch"></a>[`DOB-003-CH`](#dob-003-ch) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-ch"></a>[`DOB-004-CH`](#dob-004-ch) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-ch"></a>[`DOB-005-CH`](#dob-005-ch) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-ch"></a>[`DWR-001-CH`](#dwr-001-ch) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-ch"></a>[`DWR-002-CH`](#dwr-002-ch) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-ch"></a>[`DWR-003-CH`](#dwr-003-ch) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-012-ch"></a>[`DWR-012-CH`](#dwr-012-ch) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| <a id="dwr-013-ch"></a>[`DWR-013-CH`](#dwr-013-ch) | [`Native` bulk insert](../features/index.md#dwr-013) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-001-ch"></a>[`DSC-001-CH`](#dsc-001-ch) | [Materialize a query into a table (`ToTable`)](../features/index.md#dsc-001) | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-005-ch"></a>[`DSC-005-CH`](#dsc-005-ch) | [Truncate a table (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| <a id="dsc-006-ch"></a>[`DSC-006-CH`](#dsc-006-ch) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-ch"></a>[`DCM-001-CH`](#dcm-001-ch) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-003-ch"></a>[`DCM-003-CH`](#dcm-003-ch) | [Table-valued parameter (`ProcedureParameter.Table`)](../features/index.md#dcm-003) | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-ch"></a>[`SPE-001-CH`](#spe-001-ch) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-ch"></a>[`SPE-002-CH`](#spe-002-ch) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-ch"></a>[`SPE-003-CH`](#spe-003-ch) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-ch"></a>[`PEX-001-CH`](#pex-001-ch) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-ch"></a>[`PEX-002-CH`](#pex-002-ch) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-ch"></a>[`PEX-003-CH`](#pex-003-ch) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-002-ch"></a>[`PIN-002-CH`](#pin-002-ch) | [LINQPad driver in dynamic mode](../features/index.md#pin-002) | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003-ch"></a>[`PIN-003-CH`](#pin-003-ch) | [LINQPad driver in static mode](../features/index.md#pin-003) | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004-ch"></a>[`PIN-004-CH`](#pin-004-ch) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-ch"></a>[`PIN-005-CH`](#pin-005-ch) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider overview](overview.md)
- [MySQL](mysql.md)
- [MariaDB](mariadb.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.clickhouse/ClickHouseDialect.cs`, `src/nextorm.clickhouse/ClickHouseDataSession.cs`,
`src/nextorm.clickhouse/DI/ClickHouseDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.clickhouse.tests/Dialect/ClickHouseDialectTests.cs`, `tests/nextorm.clickhouse.tests/SqlGeneration/SqlGenerationTests.cs`.
