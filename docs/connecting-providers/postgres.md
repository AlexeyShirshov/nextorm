# PostgreSQL provider

> Use `nextorm.postgres` for PostgreSQL; it renders `@name` parameters, `limit`/`offset` paging, `coalesce`, `extract` date parts and `stddev`/`variance` aggregates, supports `INTERSECT ALL`/`EXCEPT ALL`, and requires double-quoted aliases.

**Before you begin:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Use a connection string when the context should create and own its connection:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var builder = new DataSessionBuilder().UsePostgresSession(
    "Host=localhost;Database=app;Username=app;Password=secret");
using var session = builder.CreateDataSession();
```

To reuse a caller-owned connection, pass it to `UsePostgresSession`:

```csharp
using var connection = new Npgsql.NpgsqlConnection("Host=localhost;Database=app;...");
var builder = new DataSessionBuilder().UsePostgresSession(connection);
using var session = builder.CreateDataSession();
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.Postgres;

using IDataSession session = new PostgresDataSession(
    "Host=localhost;Database=app;...", new DataSessionBuilder());
```

## Overview

[`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession) (`src/nextorm.postgres/PostgresDataSession.cs`) wraps `Npgsql`. It creates an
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
using var current = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder());

// Pin 9.3: the aggregate `FILTER (WHERE ...)` clause is rejected.
using var legacy = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(9, 3));

// Pin 17: array_sort() and uuidv7() are refused at preparation too; array_reverse is always refused.
using var pg17 = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(17, 0));

// Pin 18: array_sort() and uuidv7() render natively; array_reverse is still refused.
using var pg18 = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(18, 0));
```

The version is immutable and fixed per **concrete context type** for the process lifetime. Two contexts
of the same concrete type that request different versions throw `InvalidOperationException`; to run
against several versions in one process, declare a distinct context subclass per version:

```csharp
public sealed class Postgres93DataSession : PostgresDataSession
{
    public Postgres93DataSession(string connectionString, DataSessionBuilder builder)
        : base(connectionString, builder, new Version(9, 3)) { }
}
```

## Paging

```csharp
session.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // offset 10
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
var query = session.From<IComplexEntity>()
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
var stdev = session.From<IComplexEntity>().Select(x => SqlFunctions.Sql.stdev((double)x.Id));  // stddev(...)
var varp  = session.From<IComplexEntity>().Select(x => SqlFunctions.Sql.varp((double)x.Id));   // var_pop(...)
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

session.From<IComplexEntity>().Where(e => SqlFunctions.Postgres.any(e.Id, ids));      // (id = any(@p0))
session.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(ids));    // id = any(@p0)
session.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(SqlFunctions.Parameter<long[]>(0))); // id = any(@norm_p0)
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

session.From<IReservation>()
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

using var session = new PostgresDataSession(connectionString, new DataSessionBuilder());
session.From<IComplexEntity>()
    .Where(e => SqlFunctions.Postgres.json_get_text(SqlFunctions.Parameter<JsonDocument>(0), "name") == "Alice")
    .Select(e => e.Id)
    .ToList(document);

session.From<IComplexEntity>()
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
session.From<IComplexEntity>()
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

On PostgreSQL, [`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0}))
and [`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) render
their SQL directly. See [support for the `All` variants on other providers](../guide/08-set-operations.md#intersectall-and-exceptall).

```csharp
var q = a.Select(x => x.Id).IntersectAll(b.Select(x => x.Id));   // ... intersect all ...
```

PostgreSQL treats `NULL` as the largest value, so `ORDER BY … DESC` puts the `NULL` group first. The
shared test suite avoids depending on this; the provider test pins it explicitly.

```csharp
var r = session.From<IComplexEntity>()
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
var r = session.From<IComplexEntity>()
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
await using var stream = session.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();          // opens the reader with CommandBehavior.SequentialAccess

using var reader = session.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();
```

The returned stream owns the reader and the per-call command until it is disposed or read to end-of-stream, which releases them automatically, and it does not close the context; the projection must be exactly one `byte[]`/`string` column (otherwise `InvalidOperationException`). MySQL/MariaDB, ClickHouse and the in-memory provider reject the terminals with `NotSupportedException`. See [Streaming large objects](../guide/28-large-objects.md).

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

## Supported features

In the [provider feature registry](../features/provider-registry.md), `PG` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-pg"></a>[`QCC-001-PG`](#qcc-001-pg) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-pg"></a>[`QCC-002-PG`](#qcc-002-pg) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-pg"></a>[`QCC-003-PG`](#qcc-003-pg) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-pg"></a>[`QCC-004-PG`](#qcc-004-pg) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-pg"></a>[`QCC-005-PG`](#qcc-005-pg) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-pg"></a>[`QCC-006-PG`](#qcc-006-pg) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-pg"></a>[`QCC-007-PG`](#qcc-007-pg) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-pg"></a>[`QCC-008-PG`](#qcc-008-pg) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009-pg"></a>[`QCC-009-PG`](#qcc-009-pg) | [`FULL JOIN`](../features/index.md#qcc-009) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-pg"></a>[`QCC-010-PG`](#qcc-010-pg) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-pg"></a>[`QCC-011-PG`](#qcc-011-pg) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-pg"></a>[`QCC-012-PG`](#qcc-012-pg) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013-pg"></a>[`QCC-013-PG`](#qcc-013-pg) | [Typed recursive CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014-pg"></a>[`QCC-014-PG`](#qcc-014-pg) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-015-pg"></a>[`QCC-015-PG`](#qcc-015-pg) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| <a id="qcc-016-pg"></a>[`QCC-016-PG`](#qcc-016-pg) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017-pg"></a>[`QCC-017-PG`](#qcc-017-pg) | [Named windows (`WINDOW`)](../features/index.md#qcc-017) | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-018-pg"></a>[`QCC-018-PG`](#qcc-018-pg) | [Nearest-vector search with `VectorSearch`](../features/index.md#qcc-018) | [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |
| <a id="qcc-019-pg"></a>[`QCC-019-PG`](#qcc-019-pg) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-pg"></a>[`QCC-020-PG`](#qcc-020-pg) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-pg"></a>[`QCC-021-PG`](#qcc-021-pg) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-pg"></a>[`QCC-022-PG`](#qcc-022-pg) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-pg"></a>[`QCC-023-PG`](#qcc-023-pg) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-pg"></a>[`QCC-024-PG`](#qcc-024-pg) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-pg"></a>[`QEX-001-PG`](#qex-001-pg) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-pg"></a>[`QEX-002-PG`](#qex-002-pg) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-pg"></a>[`QEX-003-PG`](#qex-003-pg) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-pg"></a>[`QEX-004-PG`](#qex-004-pg) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-pg"></a>[`QEX-005-PG`](#qex-005-pg) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-006-pg"></a>[`QEX-006-PG`](#qex-006-pg) | [Binary stream for one column with `ToStream`](../features/index.md#qex-006) | [Terminals](../guide/28-large-objects.md#terminals) |
| <a id="qex-007-pg"></a>[`QEX-007-PG`](#qex-007-pg) | [`ToDataReader` for multiple columns](../features/index.md#qex-007) | [Terminals](../guide/28-large-objects.md#terminals) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-pg"></a>[`QFN-001-PG`](#qfn-001-pg) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-pg"></a>[`QFN-002-PG`](#qfn-002-pg) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-pg"></a>[`QFN-003-PG`](#qfn-003-pg) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-pg"></a>[`QFN-004-PG`](#qfn-004-pg) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-005-pg"></a>[`QFN-005-PG`](#qfn-005-pg) | [Date truncation with `SqlFunctions.Sql.date_trunc`](../features/index.md#qfn-005) | [Date truncation (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#date-truncation-postgresql-sql-server-clickhouse) |
| <a id="qfn-006-pg"></a>[`QFN-006-PG`](#qfn-006-pg) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-pg"></a>[`QLN-001-PG`](#qln-001-pg) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-pg"></a>[`QLN-002-PG`](#qln-002-pg) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-pg"></a>[`QLN-003-PG`](#qln-003-pg) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-pg"></a>[`QSL-001-PG`](#qsl-001-pg) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-pg"></a>[`QSL-002-PG`](#qsl-002-pg) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-pg"></a>[`QSL-003-PG`](#qsl-003-pg) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-pg"></a>[`DCX-001-PG`](#dcx-001-pg) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-pg"></a>[`DCX-002-PG`](#dcx-002-pg) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-pg"></a>[`DCX-003-PG`](#dcx-003-pg) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004-pg"></a>[`DCX-004-PG`](#dcx-004-pg) | [Application-supplied `DbConnection`](../features/index.md#dcx-004) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-pg"></a>[`DMP-001-PG`](#dmp-001-pg) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-pg"></a>[`DMP-002-PG`](#dmp-002-pg) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-pg"></a>[`DMP-003-PG`](#dmp-003-pg) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-pg"></a>[`DRT-001-PG`](#drt-001-pg) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-pg"></a>[`DRT-002-PG`](#drt-002-pg) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-pg"></a>[`DRT-003-PG`](#drt-003-pg) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-pg"></a>[`DOB-001-PG`](#dob-001-pg) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-pg"></a>[`DOB-002-PG`](#dob-002-pg) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-pg"></a>[`DOB-003-PG`](#dob-003-pg) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-pg"></a>[`DOB-004-PG`](#dob-004-pg) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-pg"></a>[`DOB-005-PG`](#dob-005-pg) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-pg"></a>[`DWR-001-PG`](#dwr-001-pg) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-pg"></a>[`DWR-002-PG`](#dwr-002-pg) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-pg"></a>[`DWR-003-PG`](#dwr-003-pg) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004-pg"></a>[`DWR-004-PG`](#dwr-004-pg) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-005-pg"></a>[`DWR-005-PG`](#dwr-005-pg) | [Full `Merge` with match branches](../features/index.md#dwr-005) | [Full MERGE](../guide/21-merge-statement.md#full-merge) |
| <a id="dwr-006-pg"></a>[`DWR-006-PG`](#dwr-006-pg) | [Update from a join (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| <a id="dwr-007-pg"></a>[`DWR-007-PG`](#dwr-007-pg) | [Delete based on an `INNER JOIN`](../features/index.md#dwr-007) | [Delete based on a join](../guide/18-delete-statement.md#delete-based-on-a-join) |
| <a id="dwr-008-pg"></a>[`DWR-008-PG`](#dwr-008-pg) | [Return rows after insert (`Returning`)](../features/index.md#dwr-008) | [Returning the inserted rows](../guide/17-insert-statement.md#returning-the-inserted-rows) |
| <a id="dwr-009-pg"></a>[`DWR-009-PG`](#dwr-009-pg) | [Return rows after update (`Returning`)](../features/index.md#dwr-009) | [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| <a id="dwr-010-pg"></a>[`DWR-010-PG`](#dwr-010-pg) | [Return rows after delete (`Returning`)](../features/index.md#dwr-010) | [Returning the removed rows](../guide/18-delete-statement.md#returning-the-removed-rows) |
| <a id="dwr-012-pg"></a>[`DWR-012-PG`](#dwr-012-pg) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| <a id="dwr-013-pg"></a>[`DWR-013-PG`](#dwr-013-pg) | [`Native` bulk insert](../features/index.md#dwr-013) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-001-pg"></a>[`DSC-001-PG`](#dsc-001-pg) | [Materialize a query into a table (`ToTable`)](../features/index.md#dsc-001) | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-002-pg"></a>[`DSC-002-PG`](#dsc-002-pg) | [Materialize a query into a temporary table (`ToTempTable`)](../features/index.md#dsc-002) | [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| <a id="dsc-004-pg"></a>[`DSC-004-PG`](#dsc-004-pg) | [Temporary view for a bucket group (`CreateView`)](../features/index.md#dsc-004) | [Temporary views on SQLite and PostgreSQL](../guide/20-create-table-as.md#temporary-views-on-sqlite-and-postgresql) |
| <a id="dsc-005-pg"></a>[`DSC-005-PG`](#dsc-005-pg) | [Truncate a table (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| <a id="dsc-006-pg"></a>[`DSC-006-PG`](#dsc-006-pg) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-pg"></a>[`DCM-001-PG`](#dcm-001-pg) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-002-pg"></a>[`DCM-002-PG`](#dcm-002-pg) | [Call a stored procedure (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Stored procedures (ExecuteProcedure)](../guide/14-raw-sql.md#stored-procedures-executeprocedure) |
| <a id="dcm-003-pg"></a>[`DCM-003-PG`](#dcm-003-pg) | [Table-valued parameter (`ProcedureParameter.Table`)](../features/index.md#dcm-003) | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| <a id="dcm-004-pg"></a>[`DCM-004-PG`](#dcm-004-pg) | [SQL batch of read queries (`Batch`)](../features/index.md#dcm-004) | [Executing statements in one batch](../guide/25-sql-batch.md) |

### Transactions and savepoints

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dss-001-pg"></a>[`DSS-001-PG`](#dss-001-pg) | [Start, commit, and roll back a transaction](../features/index.md#dss-001) | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| <a id="dss-002-pg"></a>[`DSS-002-PG`](#dss-002-pg) | [Enlist a transaction from an application-supplied `DbConnection`](../features/index.md#dss-002) | [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction) |
| <a id="dss-003-pg"></a>[`DSS-003-PG`](#dss-003-pg) | [Create a savepoint and roll back to it](../features/index.md#dss-003) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| <a id="dss-004-pg"></a>[`DSS-004-PG`](#dss-004-pg) | [Release a savepoint on the server](../features/index.md#dss-004) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-pg"></a>[`SPE-001-PG`](#spe-001-pg) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-pg"></a>[`SPE-002-PG`](#spe-002-pg) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-pg"></a>[`SPE-003-PG`](#spe-003-pg) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-pg"></a>[`PEX-001-PG`](#pex-001-pg) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-pg"></a>[`PEX-002-PG`](#pex-002-pg) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-pg"></a>[`PEX-003-PG`](#pex-003-pg) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-001-pg"></a>[`PIN-001-PG`](#pin-001-pg) | [EF Core bridge (`CreateNextOrmContext`)](../features/index.md#pin-001) | [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| <a id="pin-002-pg"></a>[`PIN-002-PG`](#pin-002-pg) | [LINQPad driver in dynamic mode](../features/index.md#pin-002) | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003-pg"></a>[`PIN-003-PG`](#pin-003-pg) | [LINQPad driver in static mode](../features/index.md#pin-003) | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004-pg"></a>[`PIN-004-PG`](#pin-004-pg) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-pg"></a>[`PIN-005-PG`](#pin-005-pg) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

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
`src/nextorm.postgres/PostgresDialect.cs`, `src/nextorm.postgres/PostgresDataSession.cs`,
`src/nextorm.postgres/DI/PostgresDataSessionOptionsBuilderExtensions.cs`.

## Native JSON COPY export (PostgreSQL 19+)

To export a query with `Where` and `Select`, use the [`CopyJson` query extension](../guide/30-streaming-data.md#postgres-copy-json).

Call `PostgresDataSession.CopyJson` to stream a table directly through PostgreSQL `COPY TO STDOUT (FORMAT JSON)`. Pass schema and table as separate, unquoted names. A partitioned table exports its partitions directly; no client query or union is needed. With `forceArray: false`, PostgreSQL emits one JSON object per line. With `forceArray: true`, it emits a single JSON array.

```csharp
await context.CopyJson("public", "events", writer, forceArray: true, cancellationToken);
```

The caller owns the `TextWriter` and must flush or dispose it as needed. Do not use the same context concurrently while COPY is active. The connected server must be PostgreSQL 19 or later. This API is distinct from client-side `WriteJson` and `WriteCsv` and from `BulkInsert`, which imports using binary COPY. It does not import text or CSV.

## Native text and CSV COPY import (PostgreSQL 19+)

Pass a `TextReader` containing PostgreSQL COPY input to `PostgresDataSession.CopyText`. Pass the schema and table separately, without SQL quoting. Use `csv: false` for PostgreSQL text format (tabs and COPY escaping), or `csv: true` for CSV. PostgreSQL discards the specified number of leading headers; use `headerLines: 0` for input without headers.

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

## Forming PostgreSQL SQL without a driver (`nextorm.postgres.sql`)

The PostgreSQL dialect (`PostgresDialect`, the pgvector value types `PgVector`/`PgHalfVector`/`PgSparseVector`/`PgBit`, and the range type names) also ships in `nextorm.postgres.sql`, an Npgsql-free package over `nextorm.core` only. `nextorm.postgres` depends on it, so existing consumers keep the same types and behavior unchanged; the package split only removes the driver from the dependency graph of whoever needs just the SQL. Its `PostgresSqlDataSession` is planning-only: it renders parameterized PostgreSQL statements and never connects.

```csharp
using var session = new PostgresSqlDataSession(new DataSessionBuilder().UsePostgresSql());

var prepared = session.PrepareSqlQuery(
    session.From<Item>().Where(x => x.Id == 42 && x.Name == "alpha"),
    CancellationToken.None);

// prepared.Sql        -> parameterized PostgreSQL SELECT text (@name placeholders)
// prepared.Parameters -> parameter descriptors (name + CLR value) in placeholder order
```

`PrepareSqlQuery` (on every database context, core API) renders through the context dialect without creating any ADO.NET command or parameter object and without storing anything in the shared plan cache; shapes the neutral planner cannot represent — caller-owned raw SQL, temporary sources, data-modifying or deferred-bulk CTEs, JSON document mode — are refused with `NotSupportedException` instead of being approximated. The planning-only context likewise refuses to connect or create an ADO.NET parameter, loudly and before any I/O: execution against a server stays with `PostgresDataSession` from `nextorm.postgres`. Pass a server version (`UsePostgresSql(builder, version)` or the context constructor) so version-gated SQL forms render only for engines that support them. The dialect's driver-flavored capability flags (Npgsql batching, streaming LOB accessors, stored-procedure mapping) describe the connected provider and are not execution-mode promises of this SQL-only package.

## Embedded PostgreSQL with PgInline

Install `nextorm.pginline` instead of `nextorm.postgres` and configure the context with
`UsePgInline(dataDirectory)`, exactly like `UseSqliteSession(filepath)`: the context runs parameterized
Nextorm queries, inserts, updates and deletes (with or without `RETURNING`) and context
transactions on the embedded PostgreSQL engine in your own process, with no Npgsql connection.
Multiple contexts for one directory share the one engine; results are buffered by the engine.
For configuration, transactions, ownership, and limitations, see the
[PgInline provider](pginline.md).
