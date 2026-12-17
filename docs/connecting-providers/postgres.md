# PostgreSQL provider

> Use `nextorm.postgres` for PostgreSQL; it renders `@name` parameters, `limit`/`offset` paging, `coalesce`, `extract` date parts and `stddev`/`variance` aggregates, supports `INTERSECT ALL`/`EXCEPT ALL`, and requires double-quoted aliases.

**Before you begin:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Use a connection string when the context should create and own its connection:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var builder = new DataContextBuilder().UsePostgres(
    "Host=localhost;Database=app;Username=app;Password=secret");
using var ctx = builder.CreateDataContext();
```

To reuse a caller-owned connection, pass it to `UsePostgres`:

```csharp
using var connection = new Npgsql.NpgsqlConnection("Host=localhost;Database=app;...");
var builder = new DataContextBuilder().UsePostgres(connection);
using var ctx = builder.CreateDataContext();
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.Postgres;

using IDataContext ctx = new PostgresDataContext(
    "Host=localhost;Database=app;...", new DataContextBuilder());
```

## Overview

[`PostgresDataContext`](xref:NextORM.Postgres.PostgresDataContext) (`src/nextorm.postgres/PostgresDataContext.cs`) wraps `Npgsql`. It creates an
`NpgsqlConnection` and passes null parameter values as `DBNull` (Npgsql rejects a null parameter value).

[`PostgresDialect`](xref:NextORM.Postgres.PostgresDialect) (`src/nextorm.postgres/PostgresDialect.cs`) is the dialect:

- parameter placeholder `@name`;
- string concatenation with `||`;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) renders `coalesce(a, b)`;
- boolean literals are `true`/`false`;
- identifiers use double quotes ([`Escape`](xref:NextORM.Core.ISqlDialect.Escape(System.String)) returns `"name"`), and [`MakeColumnReference`](xref:NextORM.Core.ISqlDialect.MakeColumnReference(System.String)) quotes a name too
  so that a quoted alias survives when it is referenced from an outer query;
- derived tables and table-valued functions must be aliased ([`RequireSubqueryAlias`](xref:NextORM.Core.ISqlDialect.RequireSubqueryAlias) is `true`, and its
  consequence is that an alias is always emitted);
- `INTERSECT ALL` / `EXCEPT ALL` are supported ([`SupportsIntersectExceptAll`](xref:NextORM.Core.ISqlDialect.SupportsIntersectExceptAll) is `true`);
- arrays are supported ([`SupportsArrays`](xref:NextORM.Core.ISqlDialect.SupportsArrays) is `true`): array parameters with the `any`/`all` quantifiers
  and the array functions, with two per-name exceptions ([`SupportsArrayFunction`](xref:NextORM.Core.ISqlDialect.SupportsArrayFunction(System.String))):
  `array_reverse` is refused on every PostgreSQL version, and `array_sort` renders only from an
  explicit 18+;
- JSON/JSONB is supported ([`SupportsPostgresJsonSql`](xref:NextORM.Core.ISqlDialect.SupportsPostgresJsonSql) is `true`, PostgreSQL only; native `jsonb` storage is
  [`SupportsJson`](xref:NextORM.Core.ISqlDialect.SupportsJson)): the `json_agg`/`jsonb_agg` aggregates, the
  construction/access functions and the `->`/`->>`/`@>`/`?` operators, with `JsonDocument`/`JsonElement`/
  `JsonNode` parameters bound as `jsonb`;
- `greatest`/`least` and the aggregate `FILTER (WHERE ...)` clause are enabled ([`SupportsGreatestLeast`](xref:NextORM.Core.ISqlDialect.SupportsGreatestLeast) is `true` and
  [`AggregateFilterStyle`](xref:NextORM.Core.ISqlDialect.AggregateFilterStyle) is `AnsiFilter` when the configured server version is unset or 9.4+; on a version
  below 9.4 the dialect rejects filtered aggregates with `NotSupportedException`);
- `date_trunc` is enabled ([`SupportsDateTrunc`](xref:NextORM.Core.ISqlDialect.SupportsDateTrunc) is `true`);
- date arithmetic is enabled ([`SupportsDateArithmetic`](xref:NextORM.Core.ISqlDialect.SupportsDateArithmetic) is `true`): `SqlFunctions.Sql.date_add`/`end_of_month`
  and the `DateTime.Add*` methods render PostgreSQL interval arithmetic
  (`x + (n * interval '1 day')`, `date_trunc('month', x) + interval '1 month - 1 day'`);
- a `TimeSpan` column maps a PostgreSQL `interval` only for **zero-month** values: a returned interval
  carrying a non-zero month component (either sign) is rejected with `InvalidCastException` naming
  calendar months, zero-month days and microseconds convert exactly with checked arithmetic (an
  unrepresentable value fails with `OverflowException` instead of wrapping), `time`/`timetz`
  columns use the driver's `TimeSpan` accessor, and a mapped `TimeOnly` projection is
  supported for a `time` column (µs exact, with the day domain enforced);
- the `string_agg`/`array_agg` aggregates are enabled ([`SupportsStringArrayAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStringArrayAggregates) is `true`);
- full-text search is enabled ([`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText) is `true`): `SqlFunctions.Sql.contains` renders
  `to_tsvector(col) @@ plainto_tsquery(search)` and `freetext` `websearch_to_tsquery(search)`; ranking is
  available through the native `SqlFunctions.Postgres.ts_rank`/`ts_rank_cd`/`ts_headline` (gated by
  [`SupportsTextSearchFunctions`](xref:NextORM.Core.ISqlDialect.SupportsTextSearchFunctions));
- the extended scalar function library is enabled ([`SupportsExtendedScalarFunctions`](xref:NextORM.Core.ISqlDialect.SupportsExtendedScalarFunctions) is `true`):
  additional math (`asin`, `cbrt`, `mod`, ...), string (`split_part`, `lpad`,
  `initcap`, ...), POSIX regular expression (`regexp_replace`, `regexp_like`, ...), date/time
  (`make_interval`, `justify_days`, `justify_hours`, `to_char`, `to_date`, ...), `num_nulls`/`num_nonnulls`
  and the type helper `pg_typeof`;
- the session/information functions are enabled ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions) is `true`):
  `SqlFunctions.Sql.current_user`/`session_user`/`current_schema` render the key words and
  `current_database`/`version` render `current_database()`/`version()`;
- the UUID generators are enabled ([`UuidGenerators`](xref:NextORM.Core.ISqlDialect.UuidGenerators) is `true`):
  `SqlFunctions.Sql.gen_random_uuid()` renders `gen_random_uuid()` (PostgreSQL 13+), and
  `uuidv7()` renders `uuidv7()` only when the configured server version is an **explicit** 18 or later;
  below 18 and when the version is unset the call is refused at preparation with
  `NotSupportedException` and no v4 UUID is substituted;
- the boolean, bitwise, statistical and ordered-set aggregates are enabled
  ([`SupportsBooleanAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBooleanAggregates), [`SupportsBitAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBitAggregates), [`SupportsStatisticalAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStatisticalAggregates) and
  [`SupportsOrderedAggregates`](xref:NextORM.Core.ISqlDialect.SupportsOrderedAggregates) are `true`): `bool_and`/`bool_or`/`every`, `bit_and`/`bit_or`/`bit_xor`,
  `corr`/`covar_*`/`regr_*` and `percentile_cont`/`percentile_disc`/`mode` with `WITHIN GROUP`;
- the ordered-set percentile surface adds the `median` composition
  (`SqlFunctions.Postgres.median(() => x)` → `percentile_cont(0.5) within group (order by x)`, an
  **aggregate**: one row per group) under the separate
  [`SupportsOrderedPercentiles`](xref:NextORM.Core.ISqlDialect.SupportsOrderedPercentiles) flag. The
  continuous form interpolates, so `percentile_cont` and `median` require a floating-point sort
  expression and refuse an integer/numeric one
  (`The percentile_cont function on PostgreSQL requires a floating-point sort expression.`);
  `percentile_disc` keeps the sort expression's type. A fraction is a `double` in `[0, 1]`, not a
  percentage, and is validated before rendering; the generic `SqlFunctions.Postgres.percentile` has no
  native spelling and throws `NotSupportedException`;
- aggregate names are remapped: `stdev`→`stddev`, `stdevp`→`stddev_pop`, `var`→`variance`,
  `varp`→`var_pop`;
- `Math.Log` maps to `ln(...)` (PostgreSQL's `log()` is base 10);
- `SqlFunctions.Postgres.log(base, x)` renders `log((base)::numeric, (x)::numeric)`: the only
  two-argument overload is `log(numeric, numeric)`, so both operands are cast, and a null operand
  yields SQL `NULL`;
- `Math.Round(x, digits)` casts a `double`/`float` first argument to `numeric`
  (`round((x)::numeric, digits)`): PostgreSQL has no `round(double precision, integer)`;
- `SqlFunctions.Postgres.setseed(seed)` renders `setseed(seed)` (gated by
  [`SupportsRandomSeed`](xref:NextORM.Core.ISqlDialect.SupportsRandomSeed)); PostgreSQL's `setseed`
  returns `void`, so a projected value is always `null`;
- `DateTime.Now` renders `now()`, `DateTime.UtcNow` renders `now() at time zone 'utc'`;
- date parts render as `extract(part from value)`; `SqlFunctions.Sql.extract(part, value)` covers
  `quarter`/`week` (ISO)/`dow`/`isodow` and `SqlFunctions.Sql.date_part("epoch", value)` renders
  `cast(extract(epoch from value) as double precision)`;
- paging is `limit n` / `limit n offset m`; an offset-only query emits `offset m` alone.

The variability aggregates follow the shared cardinality contract: `Stdev`/`Var` are `null` for zero or
one contributing value, `Stdevp`/`Varp` are `null` for zero and `0.0` for one. The result is a real
`Nullable<T>`, so a sample over an empty or single-row set materializes as `null`.

## Server version

The dialect can be pinned to the server version, which gates version-dependent syntax. Configuration is
**explicit** — nextorm never probes the live server. Pass the version with the context constructor's
`Version` parameter; leaving it unset assumes PostgreSQL 9.4 or later,
so the ANSI aggregate `FILTER (WHERE ...)` clause stays enabled. A version below 9.4 disables it: a
filtered aggregate rejects with `NotSupportedException`.

The per-name array and UUID functions are a deliberate exception to that permissive unset default.
PostgreSQL provides no `array_reverse` in any current release and added `array_sort` and `uuidv7` only
in 18, so an unset version **refuses all three at preparation** instead of assuming a version.
An explicit 18+ enables `array_sort`/`uuidv7`; `array_reverse` stays refused on every version. No other
unset-version gate changes, and no fallback (`NULL`, an unchanged array, a v4 UUID) is substituted.

```csharp
// Unset: filtered aggregates are enabled (assumed 9.4+), while array_reverse, array_sort and uuidv7 are refused.
using var current = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder());

// Pin 9.3: the aggregate `FILTER (WHERE ...)` clause is rejected.
using var legacy = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(9, 3));

// Pin 17: array_sort() and uuidv7() are refused at preparation too; array_reverse is always refused.
using var pg17 = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(17, 0));

// Pin 18: array_sort() and uuidv7() render natively; array_reverse is still refused.
using var pg18 = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(18, 0));
```

The version is immutable and fixed per **concrete context type** for the process lifetime. Two contexts
of the same concrete type that request different versions throw `InvalidOperationException`; to run
against several versions in one process, declare a distinct context subclass per version:

```csharp
public sealed class Postgres93DataContext : PostgresDataContext
{
    public Postgres93DataContext(string connectionString, DataContextBuilder builder)
        : base(connectionString, builder, new Version(9, 3)) { }
}
```

## Paging

```csharp
ctx.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
ctx.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // offset 10
```

```sql
select id
 from simple_entity limit 5 offset 10
select id
 from simple_entity offset 10
```

`OFFSET` may appear on its own, but `LIMIT` must come first when both are present. Because PostgreSQL
does not require an injected sort, no `ORDER BY` is added.

## Coalesce, date parts and aggregates

```csharp
var query = ctx.From<IComplexEntity>()
    .Select(x => new
    {
        Fallback = x.String ?? "",
        Year = x.Datetime!.Value.Year,
    });
```

```sql
select coalesce(somestring, '') as "Fallback", extract(year from dt) as "Year"
 from complex_entity
```

```csharp
var stdev = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.stdev((double)x.Id));  // stddev(...)
var varp  = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.varp((double)x.Id));   // var_pop(...)
```

`count` and `count_big` both render `count(*)`, because PostgreSQL's `count` already returns a 64-bit
integer.

## Arrays

PostgreSQL is the only supported provider with native arrays, and the array surface lives on
[`Postgres`](xref:NextORM.Core.SqlFunctions.Postgres) ([`Sql`](xref:NextORM.Core.SqlFunctions.Sql) stays cross-provider). An array operand is passed as a single parameter, so
`column = any(@array)` works with a runtime parameter or a captured array, and the SQL does not depend
on the number of elements:

```csharp
var ids = new long[] { 1, 2, 3 };

ctx.From<IComplexEntity>().Where(e => SqlFunctions.Postgres.any(e.Id, ids));      // (id = any(@p0))
ctx.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(ids));    // id = any(@p0)
ctx.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(SqlFunctions.Parameter<long[]>(0))); // id = any(@norm_p0)
```

```sql
select id
 from complex_entity where (id = any(@p0))
```

The array functions (`cardinality`, `array_length`, `array_position`, ...) and the `@>`/`&&` operators
are documented in [Scalar functions](../scalar-functions/06-arrays.md#arrays-postgresql). Two names are
refused at preparation even on PostgreSQL: `array_reverse` (no release provides it) and `array_sort`
below an explicit 18+. Other providers reject the array surface with `NotSupportedException`.

## pgvector

The provider owns four pgvector value types: `NextORM.Postgres.PgVector` (`vector`), `PgHalfVector`
(`halfvec`), `PgSparseVector` (`sparsevec`) and `PgBit` (`bit`). Each is a `readonly struct` with finite
coordinates (`PgBit` holds bits), `Dimensions` (or `Length`), a zero-based indexer, `ToArray()`, the
PostgreSQL text form in `ToString()` and `Parse(string)`; `PgVector` also implements element-wise
`+`/`-`/`*`, scaling by `float` and `Normalize()`. Values travel as PostgreSQL text, so no `UseVector()`
data-source plugin is needed. Arrays of these types map to `vector[]`, `halfvec[]`, `sparsevec[]` and
`bit[]`, and nullable forms map database `NULL` to `null`.

The marker methods in `SqlFunctions.Postgres` translate the distance operators `<->`, `<=>`, `<#>`,
`<+>`, `<~>` and `<%>`, the element-wise `+`/`-`/`*`/`||` operators and the functions `vector_dims`,
`vector_norm`, `l2_norm`, `l2_normalize`, `subvector`, `binary_quantize`, `hamming_distance` and
`jaccard_distance` from LINQ expressions in `SELECT`, `WHERE` and `ORDER BY … Take(k)`. They are
PostgreSQL-only and are refused during preparation on every other provider. Distance operations require
equal dimensions and `bit` operations equal lengths; PostgreSQL raises the error otherwise. The pgvector
extension, the columns and the indexes are managed by the application, not nextorm.

See [PostgreSQL-specific SQL](../guide/provider-specific-sql/postgresql.md#pgvector-values).

### Unified nearest-neighbor API

The core `EntityBuilder<TEntity>.VectorSearch(...)` API accepts the shared `Vector` value and existing
PostgreSQL `PgVector`, `PgHalfVector` and `PgSparseVector` values when the query-vector type matches the
mapped property (`PgBit` remains for the PostgreSQL-only bit-distance markers). It returns
each entity together with `Distance`; lower values are nearer. The shared metrics are cosine,
Euclidean/L2 and dot product (negative inner product). The PostgreSQL-specific `SqlFunctions.Postgres`
markers and pgvector types remain available, including their additional L1, Hamming and Jaccard
operations.

`Exact` uses pgvector's distance-function form (`cosine_distance`, `l2_distance` or
`negative_inner_product`) for both the projected `Distance` and ordering, guaranteeing exact
nearest neighbors for the filtered source rows. These functions cannot use HNSW/IVFFlat
distance-operator indexes, so exact nearest-neighbor search evaluates the distance without ANN index
ordering and may be slower. `Approximate` uses pgvector's distance operators
(`<=>`, `<->` or `<#>`), which are eligible for a matching HNSW or IVFFlat index; PostgreSQL's planner
still decides whether to use an eligible index. SQL Server behavior is unchanged: exact search uses
`VECTOR_DISTANCE`, and approximate search uses the explicitly selected `VECTOR_SEARCH` grammar.
Install pgvector, create a compatible vector column and provision any ANN index in application-managed
DDL. See the
[unified API and PostgreSQL SQL details](../guide/provider-specific-sql/postgresql.md#unified-nearest-neighbor-api).

## Range types

PostgreSQL is the only supported provider with native range types (`int4range`, `int8range`,
`numrange`, `tsrange`, `tstzrange`, `daterange`). Use the provider-agnostic
[`Range<T>`](xref:NextORM.Core.Range`1) for a column or parameter; the provider binds it through Npgsql
and reads it back preserving unbounded sides and the `empty` range. The PostgreSQL-only range surface
(`overlaps`, `range_contains`/`range_contained_by`, `range_union`, `lower`/`upper`/`isempty`, the
constructors and `empty_range<T>()`) lives on
[`Postgres`](xref:NextORM.Core.SqlFunctions.Postgres) and is gated by
[`SupportsRanges`](xref:NextORM.Core.ISqlDialect.SupportsRanges):

```csharp
var window = new Range<int>(15, 25);   // [15,25)

ctx.From<IReservation>()
    .Where(e => SqlFunctions.Postgres.overlaps(e.During, window))
    .Select(e => e.Id)
    .ToList();                          // (during && @p0)
```

Multirange types (`int4multirange`…`datemultirange`) map to `Range<T>[]` and use the same operator names
overloaded for multiranges, plus `multirange`, `range_merge` and the `range_agg`/`range_intersect_agg`
aggregates. See [PostgreSQL-specific SQL](../guide/provider-specific-sql/postgresql.md#multiranges) for the
full surface.

The in-memory provider evaluates the whole range and multirange surface with the same semantics; every
other provider rejects it with `NotSupportedException`.
See [PostgreSQL-specific SQL](../guide/provider-specific-sql/postgresql.md#range-types) for the full table.

## JSON and JSONB

PostgreSQL is the only supported provider with `json`/`jsonb`. A `[JsonColumn]` property maps a CLR object
to a native `jsonb` column on read and write (`Auto` storage; `Native` forces `jsonb`, `Text` forces text),
so the object round-trips through insert, update and `RETURNING`. Passing a `JsonDocument`, `JsonElement`
or `JsonNode` parameter binds it as `jsonb`, so the access operators and functions work directly:

```csharp
using System.Text.Json;

var document = JsonDocument.Parse("""{"name":"Alice","tags":["a","b"]}""");

using var ctx = new PostgresDataContext(connectionString, new DataContextBuilder());
ctx.From<IComplexEntity>()
    .Where(e => SqlFunctions.Postgres.json_get_text(SqlFunctions.Parameter<JsonDocument>(0), "name") == "Alice")
    .Select(e => e.Id)
    .ToList(document);

ctx.From<IComplexEntity>()
    .Select(e => SqlFunctions.Postgres.jsonb_agg(e.String));   // jsonb_agg(somestring)
```

Provider parameter binding: a plain JSON string parameter is bound as `text`. The six
`json_get`/`json_get_text`/`json_get_path`/`json_get_path_text` accessors (string-key and integer-index
overloads) are translator-local — they apply **contextual SQL typing** to a raw client document value
(literal, captured value or explicit parameter) and parse it as `jsonb` in the generated SQL, and they type
the key/index/path operand as `text`/`integer`/`text[]`. A native `json`/`jsonb` column or a server-side JSON
expression is emitted uncast, so its operand and result types are unchanged. Use
`SqlFunctions.Postgres.json_cast(value)` to parse a plain string for any other JSON function. A
bare `JsonNode`/`JsonNode?` property (declared exactly `JsonNode`, not `JsonObject`/`JsonArray`) reads a
native `json`/`jsonb` column: the column text is read and parsed for object, array and scalar roots, in both
scalar (`Select(x => x.Data)`) and composite projections. A SQL `NULL` and a JSON literal `null` both
materialize as CLR `null`. Declared `JsonObject`/`JsonArray` properties and a bare
`JsonDocument`/`JsonElement` *scalar* projection are outside this support (map them with `[JsonColumn]`, or
project a `JsonDocument`/`JsonElement` in a named shape). `[JsonColumn]` mapping and JSON parameter binding
are unchanged, and nextorm generates no column DDL. The full
surface (`json_agg`, `jsonb_build_object`, `->`, `->>`, `#>`, `@>`, `?`, `?|`, `?&`, ...) is documented
in [Scalar functions](../scalar-functions/07-json-and-xml.md#json-and-jsonb-postgresql). Other providers
reject it with `NotSupportedException`.

`SqlFunctions.Sql.base64_encode` and `base64_decode` use the core `encode(value, 'base64')` /
`decode(value, 'base64')` pair (the encode result has its trailing newline removed explicitly).
`SqlFunctions.Sql.crypt_gen_random` calls `gen_random_bytes` from the **`pgcrypto`** extension: the
extension must be installed on the server (`CREATE EXTENSION pgcrypto`). nextorm neither installs it
nor detects its absence — a missing extension surfaces as the provider's native error.

## Additional function surface

PostgreSQL also opts into `greatest`/`least`, `date_trunc`, the `string_agg`/`array_agg` aggregates, the
aggregate `FILTER (WHERE ...)` clause, the portable `iif` (rendered `case when ... then ... else ... end`),
the `percent_rank`/`cume_dist`/`nth_value` window functions and the built-in set-returning table
functions `generate_series`, `unnest`, `regexp_matches`, `regexp_split_to_table`,
`jsonb_array_elements(_text)`, `jsonb_each(_text)`, `jsonb_object_keys`, `jsonb_path_query`,
`ts_stat` and the record functions `jsonb_to_record`/`jsonb_to_recordset`
([`SqlFunctions.Postgres.jsonb_to_record<TRow>(json)`](xref:NextORM.Core.PostgresFunctions), whose
result schema is rendered as the alias column-definition list from the caller's `TRow` under
[`SupportsResultSchema(TableFunctionSchema)`](xref:NextORM.Core.ISqlDialect.SupportsResultSchema(NextORM.Core.TableFunctionSchema))):

```csharp
ctx.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new
    {
        e.Int,
        Names = SqlFunctions.Sql.string_agg(e.String, ","),
        Big = SqlFunctions.Sql.count(() => e.Id > 10L)
    });   // string_agg(somestring, ',') ... count(*) filter (where (id > 10))
```

These are documented in
[Scalar functions](../scalar-functions/05-aggregates.md#string-and-array-aggregates). SQLite also
accepts the `FILTER` clause; the other functions are PostgreSQL-only.

## `*ALL` set operations and null ordering

PostgreSQL is the only supported relational provider that implements `INTERSECT ALL` and `EXCEPT ALL`,
so [`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0}))/[`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) render their SQL directly.

```csharp
var q = a.Select(x => x.Id).IntersectAll(b.Select(x => x.Id));   // ... intersect all ...
```

PostgreSQL treats `NULL` as the largest value, so `ORDER BY … DESC` puts the `NULL` group first. The
shared test suite avoids depending on this; the provider test pins it explicitly.

```csharp
var r = ctx.From<IComplexEntity>()
    .OrderByDescending(it => it.Int)
    .Select(it => new { it.Id })
    .ToList();
// r[0].Id == 1 (the row whose Int is NULL)
```

## Explicit NULL placement

PostgreSQL has native `NULLS FIRST`/`NULLS LAST`, so [`NullsPosition`](xref:NextORM.Core.NullsPosition)
`First`/`Last` render the modifier directly and [`ISqlDialect.SupportsNullsOrdering`](xref:NextORM.Core.ISqlDialect.SupportsNullsOrdering)
is `true`:

```csharp
var r = ctx.From<IComplexEntity>()
    .OrderBy(it => it.Int, NullsPosition.Last)
    .Select(it => new { it.Id })
    .ToList();
// order by nullableint NULLS LAST
```

Placement is independent of direction: `First`/`Last` keep their group even when the key is descending
(`order by nullableint desc NULLS FIRST`). `NullsPosition.Default` emits no clause and keeps the PostgreSQL
default, which is direction-aware and opposite to SQLite/SQL Server/MySQL/MariaDB: ascending puts nulls
**last** and descending puts them **first** (null sorts as the largest value). Because the modifier is
native, the key is emitted once, `DISTINCT`/`DISTINCT ON` need no special handling, and a parameterized key
binds once. See [Sorting and paging](../guide/06-sorting-and-paging.md#null-ordering-and-placement).

## Large objects (LOB streaming)

A single `byte[]` or `string` column can be read as a `Stream`/`TextReader` without loading the value into managed memory. Npgsql implements `GetStream`/`GetTextReader` for `bytea` and `text`, so PostgreSQL is one of the three providers that support the LOB terminals in this release (alongside SQL Server and SQLite):

```csharp
await using var stream = ctx.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();          // opens the reader with CommandBehavior.SequentialAccess

using var reader = ctx.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();
```

The returned stream owns the reader and the per-call command until it is disposed, and it does not close the context; the projection must be exactly one `byte[]`/`string` column (otherwise `InvalidOperationException`). MySQL/MariaDB, ClickHouse and the in-memory provider reject the terminals with `NotSupportedException`. See [Streaming large objects](../guide/28-large-objects.md).

PostgreSQL also supports the multi-column `ToDataReader`/`ToDataReaderAsync` terminal: it hands the same sequential-access command over as a caller-owned `DbDataReader`, so the caller can read every column and row (or several LOB columns in order) without materialising the result. SQLite supports it too, but via a buffered, locator-free reader (no `rowid`, no `SequentialAccess`, so no chunked LOB); MySQL/MariaDB, ClickHouse and the in-memory provider have no sequential-access support and reject it.

## Aliases

Derived tables and table-valued functions must be aliased with double quotes:

```sql
select t1.value, t2.somestring as "String"
 from all_rows() as "t1"
 join complex_entity as "t2" on t1.id = t2.id
```

## Bulk insert

The native path is binary `COPY ... FROM STDIN (FORMAT BINARY)` through `NpgsqlBinaryImporter` on the
context's own connection; `Auto` selects it for a compatible request, `Native` refuses by name instead of
falling back, and `Portable` writes `INSERT ... VALUES` (the only path for `Returning*`).

- Rows stream into one importer; a finite `MaxBatchSize` starts one importer per bounded chunk, `Complete`d on
  success and disposed on error or cancellation.
- `KeepIdentity` keeps the explicit identity column in the `COPY` column list; the portable statement adds
  `OVERRIDING SYSTEM VALUE`.
- `IgnoreDuplicates` is portable-only (`ON CONFLICT DO NOTHING`). `TableLock`, `FireTriggers` and
  `CheckConstraints=false` are refused by name; `KeepNulls=false` needs a default-equivalent shape (every
  written column nullable with a NULL/absent SQL default).
- `DatabaseName` addresses only the connection's current database — naming it is a no-op, another database is
  refused by name; `ServerName` is refused (no rerouting).
- `Timeout` is one whole-invocation budget feeding the importer timeout and the linked token; an expired budget
  is a `TimeoutException`, and a caller cancellation always wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

| Aspect | PostgreSQL |
|---|---|
| Parameter placeholder | `@name` |
| Paging | `limit n` / `limit n offset m` / `offset m` |
| Injected sort when paging | none |
| Concat | `||` |
| Unified vector nearest-neighbor search | shared API; exact uses pgvector distance functions (not ANN-indexable), approximate uses distance operators eligible for HNSW/IVFFlat |
| Coalesce | `coalesce` |
| Boolean literal | `true` / `false` |
| Identifier quoting | double quotes (`as "t1"`) |
| Derived table / TVF alias | required |
| `*ALL` | supported |
| Arrays | supported (`any(@array)`, `cardinality`, ...) |
| JSON/JSONB | supported (`json_agg`, `->`, ...; native `json`/`jsonb` columns via `[JsonColumn]`; `JsonDocument`/`JsonElement`/`JsonNode` params bind as `jsonb`) |
| LOB streaming (`ToStream`/`ToTextReader`, `ToDataReader`) | supported (`SequentialAccess`; single `byte[]`/`string` column, or a multi-column caller-owned reader) |
| `greatest` / `least` / `date_trunc` | supported (`greatest`/`least` ignore NULL arguments) |
| Conditional function | `iif(cond, a, b)` → `case when cond then a else b end` |
| Window functions | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` supported |
| `date_add` / `end_of_month` / `DateTime.Add*` | interval arithmetic (`x + (n * interval '1 day')`) |
| `string_agg` / `array_agg` / aggregate `filter` | supported (aggregate `filter` requires 9.4+; unset assumes ≥9.4) |
| Median / percentiles | `SqlFunctions.Postgres.median(() => x)` → `percentile_cont(0.5) within group (order by x)` (aggregate, one row per group; floating-point sort only); `percentile_cont`/`percentile_disc` ordered-set; generic `percentile` throws (`SupportsOrderedPercentiles`) |
| Server version | configured explicitly via the context `Version` |
| Session/info functions | `current_user`, `session_user`, `current_schema`, `current_database()`, `version()` |
| Table functions | `generate_series`, `unnest`, `regexp_matches`, `regexp_split_to_table`, `jsonb_array_elements(_text)`, `jsonb_each(_text)`, `jsonb_object_keys`, `jsonb_path_query`, `ts_stat` |
| Recursive CTE | `with recursive` (no max-recursion option) |
| `stdev` / `stdevp` | `stddev` / `stddev_pop` |
| `var` / `varp` | `variance` / `var_pop` |
| `DateTime.Now` / `UtcNow` | `now()` / `now() at time zone 'utc'` |
| `ORDER BY` null placement (default) | nulls sort as the largest value, so `DESC` puts them first and `ASC` last |
| Explicit NULL placement (`NullsPosition`) | native `NULLS FIRST`/`NULLS LAST` ([`SupportsNullsOrdering`](xref:NextORM.Core.ISqlDialect.SupportsNullsOrdering)) |

## See also

- [Provider overview](overview.md)
- [SQLite](sqlite.md)
- [SQL Server](sqlserver.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `tests/nextorm.postgres.tests/Dialect/PostgresDialectTests.cs:21,27,41,49`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:117,130,139,151,160,172,199,211,223,248,788,976`,
`tests/nextorm.integration.tests/Postgres/PostgresSpecificTests.cs:15,24`,
`src/nextorm.postgres/PostgresDialect.cs`, `src/nextorm.postgres/PostgresDataContext.cs`,
`src/nextorm.postgres/DI/PostgresDataContextOptionsBuilderExtensions.cs`.

## Native JSON COPY export (PostgreSQL 19+)

To export a query with `Where` and `Select`, use the [`CopyJson` query extension](../guide/30-streaming-data.md#postgres-copy-json).

Call `PostgresDataContext.CopyJson` to stream a table directly through PostgreSQL `COPY TO STDOUT (FORMAT JSON)`. Pass schema and table as separate, unquoted names. A partitioned table exports its partitions directly; no client query or union is needed. With `forceArray: false`, PostgreSQL emits one JSON object per line. With `forceArray: true`, it emits a single JSON array.

```csharp
await context.CopyJson("public", "events", writer, forceArray: true, cancellationToken);
```

The caller owns the `TextWriter` and must flush or dispose it as needed. Do not use the same context concurrently while COPY is active. The connected server must be PostgreSQL 19 or later. This API is distinct from client-side `WriteJson` and `WriteCsv` and from `BulkInsert`, which imports using binary COPY. It does not import text or CSV.

## Native text and CSV COPY import (PostgreSQL 19+)

Pass a `TextReader` containing PostgreSQL COPY input to `PostgresDataContext.CopyText`. Pass the schema and table separately, without SQL quoting. Use `csv: false` for PostgreSQL text format (tabs and COPY escaping), or `csv: true` for CSV. PostgreSQL discards the specified number of leading headers; use `headerLines: 0` for input without headers.

```csharp
await context.CopyText("public", "events", reader, csv: true, headerLines: 2,
    setNullOnConversionError: true, cancellationToken);
```

`setNullOnConversionError: true` requests `ON_ERROR SET_NULL`: a field that fails type conversion becomes SQL NULL, and the server keeps processing the row. It does not make malformed input or constraint violations valid. With `false`, PostgreSQL stops at a conversion error. You own the reader. Do not use the same context concurrently while COPY is active.

On PostgreSQL 18 or later, use `CopyTextWithRejectLimit(schema, table, source, csv, rejectLimit)` to skip rows with type conversion errors during native text or CSV import. Pass a positive `rejectLimit`. PostgreSQL uses `ON_ERROR ignore` and `REJECT_LIMIT`: the COPY succeeds at the limit and fails if one more row is rejected. This does not turn malformed input or constraint violations into skippable conversion errors. This method does not change the PostgreSQL 19 `CopyText` path.

This imports from the client via native text/CSV `COPY FROM STDIN`; it is not `WriteJson`, `WriteCsv`, JSON COPY export, or the binary `BulkInsert` path.

## PostgreSQL 19 `oid8` and `regdatabase` with Npgsql 10.0.3

NextORM does not provide native CLR mappings for these types with Npgsql 10.0.3. The driver rejects reading an uncast `oid8` as `ulong` or `string`, and an uncast `regdatabase` as `uint` or `string`. It also rejects the corresponding numeric or string parameters when their `DataTypeName` is set directly to `oid8` or `regdatabase`. A mapping for ordinary `oid` does not imply support for either of these types.

Those direct Npgsql observations are separate from the following NextORM results on PostgreSQL 19.0
(`server_version_num` 190000), with Npgsql 10.0.3 loaded in the same process:

| Type | Native field via `ExecuteRaw` and `ProcedureResult.Read<T>()` | Input via `ExecuteRaw` with a default `ProcedureParameter` |
| --- | --- | --- |
| `oid8` | `Read<ulong>()` failed with `InvalidCastException`: the driver reported that reading the field as `System.Object` isn't supported. | `4294967297UL` was rejected without `NpgsqlDbType` or `DataTypeName`. No server parameter type was observed. |
| `regdatabase` | `Read<uint>()` failed with `InvalidCastException`: the driver reported that reading the field as `System.Object` isn't supported. | `5U` reached PostgreSQL as `xid` with value `5`, not as `regdatabase`. |

The read queries explicitly produced fields of the two native SQL types. The input queries inspected
the type PostgreSQL received without casting the input to either target type. These results describe
only the calls and descriptors shown, not other mapping or parameter APIs.

At the SQL boundary, cast the result to `text` to read it as a string. For input, bind a normal string parameter and cast it on the server. For example, use `CAST(@value AS text)::oid8` with a decimal string such as `4294967297`, or `CAST(@value AS text)::regdatabase` with a database name such as `postgres`. The server still validates the input; these casts do not add native type mappings.

## Stored plan advice (PostgreSQL 19)

PostgreSQL's [`pg_stash_advice`](https://www.postgresql.org/docs/19/pgstashadvice.html) stores plan
advice by query identifier. Before using it, have your database administrator make the module and
its `pg_plan_advice` dependency available, create the extension in the database used to manage
stashes, and confirm that query identifiers are enabled. The module must be loaded in each
session that applies stashed advice. Use a role authorized to manage the stash.
NextORM does not install the modules or manage the stash for you. `Hint()` for `pg_hint_plan` is
separate.

Use the same PostgreSQL session to select the stash (`pg_stash_advice.stash_name`) and execute
caller-written SQL through NextORM's `ExecuteRaw`. Determine the query identifier from
`EXPLAIN (VERBOSE)` and verify that the plan reports matched advice without a failure. Do not assume
that changing the selected stash replans a prepared statement. In a PostgreSQL 19.0 test, the
existing server-prepared statement retained an index-only scan after stash selection. Deallocating
and preparing the same SQL again produced the requested sequential scan with matched advice.
This verifies the raw SQL path for that case, not NextORM-generated SQL or its query cache.

## Tuple ID accessors (PostgreSQL 19+)

On a context configured for PostgreSQL 19 or later, pass a `PgTid` to `SqlFunctions.Postgres.tid_block` and `tid_offset`. They return `long?` and `int?`, respectively; a NULL tuple identifier returns NULL. The zero-based block and normally one-based line-pointer number are stored fields, not byte offsets. These functions do not validate whether the location represents an existing row. A physical tuple identifier can change after updates or table rewrites; do not use it as a stable key.

```csharp
var address = new PgTid(42, 7);
var query = context.From<SomeRow>().Select(_ => new
{
    Block = SqlFunctions.Postgres.tid_block(address),
    Offset = SqlFunctions.Postgres.tid_offset(address)
});
```

## Rejecting SQL NULL (PostgreSQL 19+)

In a query on a context configured for PostgreSQL 19+, use `SqlFunctions.Postgres.error_on_null(row.Amount)` to return a typed operand unchanged or raise PostgreSQL error `22004` if it is SQL NULL. Use an operand with a known PostgreSQL type, such as a typed column: an untyped NULL cannot resolve the polymorphic server signature. The function checks the operand itself, not individual fields within a composite value.

## Embedded PostgreSQL query, insert, update and delete path (PgInline, first slices)

[`PgInlinePostgresExecutor`](xref:NextORM.Postgres.PgInlinePostgresExecutor) runs a parameterized Nextorm query through the standalone PgInline engine: an embedded PostgreSQL server in your own process, reached only through the PgInline API. The statement and parameter values come from the same PostgreSQL planner as the Npgsql path, but no Npgsql connection and no ADO.NET objects participate in execution or materialization, and `nextorm.core` has no PgInline dependency. This is a first slice, not a parity claim: buffered `ToList` queries, simple single-row `INSERT … RETURNING`, simple single-table `UPDATE … WHERE … RETURNING` with a parameterized value and an explicit predicate, and simple single-table `DELETE … WHERE … RETURNING` with an explicit predicate only.

```csharp
using var executor = new PgInlinePostgresExecutor(dataDirectory);
using var ctx = new PostgresSqlDataContext(new DataContextBuilder().UsePostgresSql());

var rows = executor.ToList<Item>(ctx, ctx.From<Item>().Where(x => x.Id == 42));
```

A simple parameterized single-row insert built through the ordinary insert builder executes on the same engine and returns the typed value of the mutation itself, materialized from its `RETURNING` clause:

```csharp
var names = executor.ExecuteInsertReturning(
    ctx.CreateInsertBuilder<Item>()
        .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
        .Returning(x => x.Name));
```

A simple parameterized single-table update with an explicit predicate executes on the same engine, changes only the rows matching the predicate, and returns the typed value of that same mutation, materialized from its `RETURNING` clause:

```csharp
var updatedNames = executor.ExecuteUpdateReturning(
    ctx.CreateUpdateBuilder<Item>()
        .Set(x => x.Name, newName)
        .Where(x => x.Id == targetId)
        .Returning(x => x.Name));
```

A simple parameterized single-table delete with an explicit predicate executes on the same engine, deletes only the rows matching the predicate, and returns the typed value of that same mutation, materialized from its `RETURNING` clause; when no row matches, nothing is deleted and no row is returned:

```csharp
var deletedNames = executor.ExecuteDeleteReturning(
    ctx.CreateDeleteBuilder<Item>()
        .Where(x => x.Id == targetId)
        .Returning(x => x.Name));
```

The insert above can also run inside a consumer-owned native transaction on the same session. You begin it explicitly, run the insert through the transactional overload, materialize the typed `RETURNING` value from that same mutation, and choose the outcome: `Commit()` persists the insert, `Rollback()` (or disposing the handle without ending it) undoes it. The same transaction also runs the parameterized query overload (`ToList(context, query, transaction)`): it executes on the transaction's session and sees the still-uncommitted insert before any commit, returning the buffered typed result through the ordinary materialization; reading does not end the transaction, so a later rollback still undoes the insert. The transactional query entry runs a simple single-table `SELECT` only: `JOIN`/multi-source (including self-join), `WITH`/CTE (including read-only CTEs), `UNION` and derived-table source shapes are refused before dispatch with the transaction left unchanged. The same transaction also runs the simple parameterized single-table update above through its transactional overload (`ExecuteUpdateReturning(update, transaction)`): it changes only the rows matching the explicit predicate, returns the typed value from that same mutation's `RETURNING` clause, and does not end the transaction — `Commit()` persists the new value and `Rollback()` (or disposing the handle) restores the previous one. The same transaction also runs the simple parameterized single-table delete above through its transactional overload (`ExecuteDeleteReturning(delete, transaction)`): it deletes only the rows matching the explicit predicate, returns the typed value from that same mutation's `RETURNING` clause (empty when nothing matches), and does not end the transaction — `Commit()` persists the deletion and `Rollback()` (or disposing the handle) restores the deleted row. The same transaction also supports one named savepoint: `CreateSavepoint(name)` records the savepoint after the work done so far, and `RollbackToSavepoint(name)` with the same exact name undoes only the work done after it — the pre-savepoint change stays, the post-savepoint change is reverted, and the transaction remains active, so a normal `Commit()` persists only the pre-savepoint change, while `Rollback()` (or disposing the handle) still cancels the whole transaction. Before any rollback-to, `ReleaseSavepoint(name)` with the same exact name instead releases the savepoint: it is removed, so it can no longer be rolled back to or released again, but the work done before and after it stays in the still-active transaction — releasing neither commits nor ends it, further work can be done inside the transaction afterwards, a normal `Commit()` then persists all of that work, and `Rollback()` (or disposing the handle) still cancels the whole transaction. One savepoint creation and one rollback-to per transaction: a second `CreateSavepoint` (including after a release — releasing does not allow creating another savepoint in the same transaction), an unknown name, a repeated `RollbackToSavepoint`, a repeated `ReleaseSavepoint`, a `RollbackToSavepoint` of a released savepoint, a `ReleaseSavepoint` after a rollback-to, and savepoint calls on an already completed transaction are refused before any database I/O of that call, without changing data or the transaction. A savepoint name is 1–63 UTF-16 code units (the .NET string length), starting with a letter or underscore and then letters, digits, underscores or dollar signs. Letters and digits must lie in the Basic Multilingual Plane (BMP): a character outside the BMP occupies a surrogate pair of UTF-16 code units and fails this validation. Async savepoint forms are not supported in this slice. After either normal ending the session accepts further supported work. The transaction is local and synchronous, with the default isolation, on the executor's single engine lifetime; there is one active transaction at a time — beginning a second one while it is active is refused. While it is active, any other executor call (the non-transactional query and insert/update/delete overloads) is refused loudly before any database I/O instead of implicitly joining, auto-committing or ending it, and the refused call does not change its outcome. An open ADO.NET transaction on the builder's context, a transaction from another executor, an already completed transaction, unsupported insert/update/delete shapes, and entity-access policies are likewise refused before any data is changed; the existing ADO.NET transaction path (`ITransactionManager`) is unchanged and is not enlisted here.

```csharp
using (var transaction = executor.BeginNativeTransaction())
{
    var names = executor.ExecuteInsertReturning(insert, transaction);
    var seen = executor.ToList<Item>(ctx, ctx.From<Item>().Where(x => x.Id == insertedId), transaction);
    transaction.Commit(); // or transaction.Rollback()
}
```

The same insert, the same parameterized query, the same parameterized single-table `UPDATE … WHERE … RETURNING` and the same parameterized single-table `DELETE … WHERE … RETURNING` can also run inside a consumer-owned native transaction begun asynchronously on the already-open engine: `await executor.BeginNativeTransactionAsync()`, then `await executor.ExecuteInsertReturningAsync(insert, transaction)`, then `await transaction.CommitAsync()` to persist it or `await transaction.RollbackAsync()` to undo it (disposing the handle without an explicit ending still rolls it back synchronously; no async dispose is offered on the transaction handle). The typed `RETURNING` value is materialized from that same mutation before you choose the outcome, and after either normal ending the session accepts further supported work. The async query overload (`ToListAsync(context, query, transaction)`) executes on the transaction's session and sees the still-uncommitted async insert before any commit, returning the buffered typed result through the ordinary materialization; reading does not end the transaction, so a later async rollback still undoes the insert. The async transactional query entry runs a simple single-table `SELECT` only, with the same pre-dispatch refusals as the synchronous transactional query (`JOIN`/multi-source, `WITH`/CTE, `UNION` and derived-table source shapes, an open ADO.NET transaction on the context, a transaction from another executor or an already completed transaction, entity-access policies), leaving the active transaction unchanged. The async update overload (`ExecuteUpdateReturningAsync(update, transaction)`) executes on the transaction's session, changes only the rows matching its explicit parameterized predicate, and returns the buffered typed value from that same mutation's `RETURNING`; updating does not end the transaction, so async commit persists the new value and async rollback restores the previous one. Within the async update entry, the same pre-write refusals as the synchronous transactional update apply (no explicit predicate, unsupported update/projection/mapping shapes, an open ADO.NET transaction on the builder's context, a transaction from another executor or an already completed transaction, a synchronously begun transaction, entity-access policies), leaving the active transaction and its data unchanged. The async delete overload (`ExecuteDeleteReturningAsync(delete, transaction)`) executes on the transaction's session, deletes only the rows matching its explicit parameterized predicate, and returns the buffered typed value from that same mutation's `RETURNING` (empty when nothing matches); deleting does not end the transaction, so async commit persists the deletion and async rollback (or disposing the handle) restores the deleted row. Within the async delete entry, the same pre-write refusals as the synchronous transactional delete apply (no explicit predicate, `All()`, `Limit()`/ordering, key-only and other unsupported delete/projection/mapping shapes, an open ADO.NET transaction on the builder's context, a transaction from another executor or an already completed transaction, a synchronously begun transaction, entity-access policies), leaving the active transaction and its data unchanged. Opening the engine itself stays synchronous — the transaction begins on the executor you already constructed. Synchronous and asynchronous calls never mix inside one transaction: while an asynchronously begun transaction is active, the synchronous insert/query/update/delete overloads, synchronous `Commit()`/`Rollback()` and the synchronous savepoint methods are refused before any database I/O without joining, auto-committing or ending it, and conversely the async insert/query/update/delete overloads and `CommitAsync()`/`RollbackAsync()` refuse a synchronously begun transaction. Within the async insert entry, the same pre-write refusals as the synchronous transactional insert apply (unsupported insert shapes, an open ADO.NET transaction on the builder's context, a transaction from another executor or an already completed transaction, entity-access policies) and leave the active transaction unchanged. In an asynchronously begun transaction, `await transaction.CreateSavepointAsync(name)` creates its one named savepoint and `await transaction.RollbackToSavepointAsync(name)` rolls back to it once, using the same exact, case-sensitive name and name rules as the synchronous methods. Work before the savepoint remains in the active transaction; work after it is undone. `CommitAsync()` then persists the earlier work; `RollbackAsync()` still undoes it. Invalid or mismatched names, rollback before creation, a second creation, a repeated rollback-to, and calls on a completed transaction are refused before database I/O, without changing data or transaction state. The async savepoint methods refuse a synchronously begun transaction. `await transaction.ReleaseSavepointAsync(name)` releases the savepoint before any rollback to it, keeping all work in the active transaction until commit or rollback. The same release guards as in a synchronous transaction apply. Cancellation is not supported; the transaction is local, with the default isolation, on the executor's single engine lifetime, and only one transaction — of either mode — is active at a time.

```csharp
using (var transaction = await executor.BeginNativeTransactionAsync())
{
    var names = await executor.ExecuteInsertReturningAsync(insert, transaction);
    var seen = await executor.ToListAsync<Item>(ctx, ctx.From<Item>().Where(x => x.Id == insertedId), transaction);
    var updated = await executor.ExecuteUpdateReturningAsync(update, transaction);
    var deleted = await executor.ExecuteDeleteReturningAsync(delete, transaction);
    await transaction.CommitAsync(); // or await transaction.RollbackAsync()
}
```

Ownership: the executor opens the engine for its data directory and owns it; disposing the executor disposes the engine. `PostgresSqlDataContext` supplies the dialect and planning and does not need a connection string. PgInline 0.1.10 closed [pginline#80](https://github.com/AlexeyShirshov/pginline/issues/80) upstream (2026-12-15): after a clean disposal a further engine lifetime may start sequentially in the same process with a different data directory, while reopening the same data directory in-process and concurrent engines remain outside that guarantee. Sequential lifetimes through this executor are not yet verified for Nextorm consumers (including on every RID), so create one executor per process until those checks exist.

Out of scope for this slice (refused loudly with `NotSupportedException`, before any data is changed, instead of silently changing meaning): other DML (`DELETE` without an explicit predicate, with `All()`, with `Limit()`/ordering, key-only, or with a join/CTE, upsert/merge, `UPDATE` with a join or without an explicit limiting predicate), multi-row and bulk inserts, `INSERT … SELECT`, `OUTPUT … INTO` and the identity terminals (`ReturningIdentity`/`ReturningKey`), conflict clauses, dynamic columns, and column-reference or value-expression assignments in an update; multiple savepoints, repeated rollback-to, non-default-isolation transactions, nested or concurrent transactions, external enlistment, and transactional forms beyond the consumer-owned insert/query/update/delete and async insert/query/update/delete transactions with the single-savepoint support described above, streaming and LOB columns, batches and temporary sources, `COPY`, procedures, routing variants, and entity-access policies. Column materialization (including a `RETURNING` or written column) does not apply value converters yet. Column materialization covers the integral, floating-point, decimal, boolean, string, Guid, date/time, `byte[]` and `JsonElement` types; a prepared plan is made per call and is not stored in the shared plan cache.

## Forming PostgreSQL SQL without a driver (`nextorm.postgres.sql`)

The PostgreSQL dialect (`PostgresDialect`, the pgvector value types `PgVector`/`PgHalfVector`/`PgSparseVector`/`PgBit`, and the range type names) also ships in `nextorm.postgres.sql`, an Npgsql-free package over `nextorm.core` only. `nextorm.postgres` depends on it, so existing consumers keep the same types and behavior unchanged; the package split only removes the driver from the dependency graph of whoever needs just the SQL. Its `PostgresSqlDataContext` is planning-only: it renders parameterized PostgreSQL statements and never connects.

```csharp
using var ctx = new PostgresSqlDataContext(new DataContextBuilder().UsePostgresSql());

var prepared = ctx.PrepareSqlQuery(
    ctx.From<Item>().Where(x => x.Id == 42 && x.Name == "alpha"),
    CancellationToken.None);

// prepared.Sql        -> parameterized PostgreSQL SELECT text (@name placeholders)
// prepared.Parameters -> parameter descriptors (name + CLR value) in placeholder order
```

`PrepareSqlQuery` (on every database context, core API) renders through the context dialect without creating any ADO.NET command or parameter object and without storing anything in the shared plan cache; shapes the neutral planner cannot represent — caller-owned raw SQL, temporary sources, data-modifying or deferred-bulk CTEs, JSON document mode — are refused with `NotSupportedException` instead of being approximated. The planning-only context likewise refuses to connect or create an ADO.NET parameter, loudly and before any I/O: execution against a server stays with `PostgresDataContext` from `nextorm.postgres`. Pass a server version (`UsePostgresSql(builder, version)` or the context constructor) so version-gated SQL forms render only for engines that support them. The dialect's driver-flavored capability flags (Npgsql batching, streaming LOB accessors, stored-procedure mapping) describe the connected provider and are not execution-mode promises of this SQL-only package.

## Embedded PostgreSQL with PgInline

Install `nextorm.pginline` instead of `nextorm.postgres` when you want an embedded
PostgreSQL engine without Npgsql:

```sh
dotnet add package nextorm.pginline
```

Use `PostgresSqlDataContext` to build a query and pass the context and query to
`PgInlinePostgresExecutor.ToList`. Both types are in `NextORM.Postgres`. The
context only plans SQL; the executor runs it and owns the engine for the supplied
data directory. The database schema must exist before you execute a mapped query.

For native transactions, call `BeginNativeTransaction()` or
`BeginNativeTransactionAsync()` on that same executor, pass the transaction to
the matching query or `RETURNING` overload, and commit or roll back explicitly.
Transactional reads support simple single-table queries. Results are buffered.

Existing `nextorm.postgres` consumers can keep their package and imports. The two
PgInline types are forwarded to `nextorm.pginline.dll`; they are no longer
defined in `nextorm.postgres.dll`. Keep using `nextorm.postgres` with Npgsql for
connections to an external PostgreSQL server.
