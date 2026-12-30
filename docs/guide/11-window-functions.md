# Window functions

> Compute ranking, neighbour values and running/windowed aggregates over a partition with the SQL
> `OVER` clause.

**Prerequisites:** [Querying and projections](../engine/index.md) · [Grouping and aggregates](05-grouping-and-aggregates.md) · [Sorting and paging](06-sorting-and-paging.md)

## Overview

Window functions in [`SqlFunctions.Sql`](xref:NextORM.Core.SqlFunctions.Sql) calculate a value for
each row over a partition, without replacing the rows with one aggregate result.

Each call returns a [`WindowFunction<T>`](xref:NextORM.Core.WindowFunction`1) marker. Complete it with
`.Over(...)` to specify the window. The expression visitor translates the marker; it never executes it.

In a query expression, the marker has the function's value type: `int` for
`row_number`/`rank`/`dense_rank`/`ntile`, `double` for `percent_rank`/`cume_dist`, and `T?` for
value and aggregate functions.

[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame))
with no arguments emits an empty specification (`over ()`). To specify ordering without a partition, use
the [`WindowOrder`](xref:NextORM.Core.WindowOrder) overload, such as
`Over(SqlFunctions.Sql.asc(() => e.Id))`. C# expression trees reject named arguments that skip a
preceding optional parameter, so `Over(orderBy: ...)` is not valid for this case. The helpers
`SqlFunctions.Sql.asc(expression)` and `SqlFunctions.Sql.desc(expression)` return a
[`WindowOrder`](xref:NextORM.Core.WindowOrder): an ordering key and its
[`OrderDirection`](xref:NextORM.Core.OrderDirection).

A window function call without
[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame))
is an error. The visitor throws `NotSupportedException` and mentions `Over` in the message.

## Row number over a partition

To number rows within a partition, pass the partition key and ordering key to `.Over(...)`:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        rn = SqlFunctions.Sql.row_number().Over(partitionBy: () => e.Int, orderBy: () => e.Id)
    })
    .OrderBy(1, OrderDirection.Asc)
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id) as 'rn'
 from complex_entity
```

The `Output:` tables below show the rows returned by each example against the integration-test seed data (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Output:

| Id | rn |
|----|----|
| 1 | 1 |
| 2 | 1 |
| 3 | 2 |

The seeded `complex_entity` has a singleton `nullableint` partition (`id` 1) and a two-row partition
(`id` 2, 3), so `rn` is 1, 1, 2.

## Functions

The following table lists the available functions and the SQL each one emits:

| Function | [`Sql`](xref:NextORM.Core.SqlFunctions.Sql) call | Emitted SQL |
|---|---|---|
| Row number | `row_number()` | `row_number()` |
| Rank (with gaps) | `rank()` | `rank()` |
| Dense rank | `dense_rank()` | `dense_rank()` |
| Relative rank | `percent_rank()` | `percent_rank()` |
| Cumulative distribution | `cume_dist()` | `cume_dist()` |
| Interpolated percentile | `percentile_cont(fraction, property)` | `percentile_cont(f) within group (order by expr) over (...)` |
| Discrete percentile | `percentile_disc(fraction, property)` | `percentile_disc(f) within group (order by expr) over (...)` |
| Median (analytic) | `SqlFunctions.SqlServer.median(property)` / `SqlFunctions.MySql.median(property)` | `percentile_cont(0.5) within group (order by expr) over (...)` |
| Buckets | `ntile(buckets)` | `ntile(n)` |
| Previous value | `lag(property[, offset[, defaultValue]])` | `lag(expr, offset[, default])` |
| Next value | `lead(property[, offset[, defaultValue]])` | `lead(expr, offset[, default])` |
| Previous value in frame (ClickHouse) | `SqlFunctions.ClickHouse.lag_in_frame(property[, offset[, defaultValue]])` | `lagInFrame(expr, offset[, default])` |
| Next value in frame (ClickHouse) | `SqlFunctions.ClickHouse.lead_in_frame(property[, offset[, defaultValue]])` | `leadInFrame(expr, offset[, default])` |
| First in frame | `first_value(property)` | `first_value(expr)` |
| Last in frame | `last_value(property)` | `last_value(expr)` |
| N-th in frame | `nth_value(property, n)` | `nth_value(expr, n)` |
| Windowed sum | `sum_over(property)` | `sum(expr)` |
| Windowed average | `avg_over(property)` | `avg(expr)` |
| Windowed minimum | `min_over(property)` | `min(expr)` |
| Windowed maximum | `max_over(property)` | `max(expr)` |
| Windowed count | `count_over()` / `count_over(property)` | `count(*)` / `count(expr)` |

The aggregate variants carry an `_over` suffix so they do not clash with the scalar aggregates `sum`,
`avg`, `min`, `max` and `count` that are used with [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})).

## Rank, dense rank, and `asc`/`desc`

`rank()` leaves a gap after a tie, `dense_rank()` does not. Both use the [`WindowOrder`](xref:NextORM.Core.WindowOrder) overload here:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.rank().Over(SqlFunctions.Sql.asc(() => e.Id)),
        dr = SqlFunctions.Sql.dense_rank().Over(SqlFunctions.Sql.asc(() => e.Id))
    })
    .ToList();
```

```sql
select id, rank() over (order by id) as 'r', dense_rank() over (order by id) as 'dr'
 from complex_entity
```

A descending key is written with `SqlFunctions.Sql.desc`. When several keys (or a mix of directions) are needed,
use the `WindowOrder[]` overload; partitions are supplied through the array overload:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.row_number().Over(
            partitionBy: new Expression<Func<object?>>[] { () => e.Int },
            orderBy: new[] { SqlFunctions.Sql.desc(() => e.Id) })
    })
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id desc) as 'r'
 from complex_entity
```

For a **single** partition expression and a **single** ordering key the arrays are unnecessary: pass the
partition expression and the `WindowOrder` directly as the first two arguments, with an optional frame as
the third. The generated SQL is identical to the one-element array form above:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.row_number().Over(
            () => e.Int,
            SqlFunctions.Sql.desc(() => e.Id)),
        running = SqlFunctions.Sql.sum_over(e.Id).Over(
            () => e.Int,
            SqlFunctions.Sql.asc(() => e.Id),
            frame: WindowFrame.RowsUnboundedPrecedingToCurrentRow)
    })
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id desc) as 'r', sum(id) over (partition by nullableint order by id rows between unbounded preceding and current row) as 'running'
 from complex_entity
```

## `lag` and `lead` with offset and default

`lag`/`lead` accept an optional offset and default. The default only fills a **missing row** at the
boundary; a `null` value in an existing row is returned unchanged:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        prev = SqlFunctions.Sql.lag(e.Id, 1, 0L).Over(SqlFunctions.Sql.asc(() => e.Id)),
        next = SqlFunctions.Sql.lead(e.Int, 2, 0).Over(SqlFunctions.Sql.asc(() => e.Id))
    })
    .ToList();
```

```sql
select id, lag(id, 1, 0) over (order by id) as 'prev', lead(nullableint, 2, 0) over (order by id) as 'next'
 from complex_entity
```

### `lagInFrame` / `leadInFrame` (ClickHouse)

ClickHouse's [`lagInFrame`](xref:NextORM.Core.ClickHouseFunctions.lag_in_frame``1(``0))/[`leadInFrame`](xref:NextORM.Core.ClickHouseFunctions.lead_in_frame``1(``0)) are the frame-respecting
counterparts of `lag`/`lead`, exposed as `SqlFunctions.ClickHouse.lag_in_frame`/`lead_in_frame`
([`SupportsInFrameWindowFunctions`](xref:NextORM.Core.ISqlDialect.SupportsInFrameWindowFunctions)). The
standard `lag`/`lead` look at the whole partition and, on ClickHouse, reject an explicit frame with
`BAD_ARGUMENTS`; the in-frame variants are evaluated within the ordered frame, so a partial frame can
yield the default where the standard function would return a partition row:

```csharp
var startingFrame = WindowFrame.Rows(WindowFrameBound.CurrentRow, WindowFrameBound.Following(1));

var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        prev = SqlFunctions.Sql.lag(e.Id, 1, 0L).Over(SqlFunctions.Sql.asc(() => e.Id)),
        prevInFrame = SqlFunctions.ClickHouse.lag_in_frame(e.Id, 1, 0L)
            .Over(SqlFunctions.Sql.asc(() => e.Id), startingFrame)
    })
    .ToList();
```

```sql
-- ClickHouse: the frame [current row, 1 following] has no preceding row, so prevInFrame is always 0
select id,
       lag(id, 1, 0) over (order by id) as `prev`,
       lagInFrame(id, 1, 0) over (order by id rows between current row and 1 following) as `prevInFrame`
 from complex_entity
```

## Windowed aggregates

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        total = SqlFunctions.Sql.sum_over(e.Id).Over(partitionBy: () => e.Int),
        n = SqlFunctions.Sql.count_over().Over(partitionBy: () => e.Int)
    })
    .ToList();
```

```sql
select id, sum(id) over (partition by nullableint) as 'total', count(*) over (partition by nullableint) as 'n'
 from complex_entity
```

`avg_over` inherits the grouped `avg` contract: an integral property yields `double?` and SQL Server
widens the argument inside the aggregate (`avg(cast(id as float)) over (...)`), while the other
dialects keep the native argument — exactly as described in
[AVG result types and argument policy](05-grouping-and-aggregates.md#avg-result-types-and-argument-policy).
A running average therefore never loses the fraction:

```csharp
var rows = dataSession.From<ISimpleEntity>()
    .Select(e => new
    {
        e.Id,
        runningAvg = SqlFunctions.Sql.avg_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.RowsUnboundedPrecedingToCurrentRow)
    })
    .ToList();
```

```sql
select id, avg(id) over (order by id rows between unbounded preceding and current row) as 'runningAvg'
 from simple_entity
```

Output for the rows with `id` 1, 2, 3 (`[1, 2, 3]`):

| Id | runningAvg |
|----|----|
| 1 | 1 |
| 2 | 1.5 |
| 3 | 2 |

## Frames

A frame restricts the rows an aggregate sees. [`WindowFrame`](xref:NextORM.Core.WindowFrame) has factory methods for both SQL frame
units and [`WindowFrameBound`](xref:NextORM.Core.WindowFrameBound) has the boundaries:

| Factory | Renders |
|---|---|
| [`Rows`](xref:NextORM.Core.WindowFrame.Rows(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `rows between <start> and <end>` |
| [`Range`](xref:NextORM.Core.WindowFrame.Range(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `range between <start> and <end>` |
| [`Groups`](xref:NextORM.Core.WindowFrame.Groups(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `groups between <start> and <end>` (peer groups) |
| [`Rows`](xref:NextORM.Core.WindowFrame.Rows(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `rows between <preceding> preceding and <following> following` |
| [`RowsUnboundedPrecedingToCurrentRow`](xref:NextORM.Core.WindowFrame.RowsUnboundedPrecedingToCurrentRow) | `rows between unbounded preceding and current row` |
| [`RangeUnboundedPrecedingToCurrentRow`](xref:NextORM.Core.WindowFrame.RangeUnboundedPrecedingToCurrentRow) | `range between unbounded preceding and current row` |

| Boundary | Renders |
|---|---|
| [`UnboundedPreceding`](xref:NextORM.Core.WindowFrameBound.UnboundedPreceding) | `unbounded preceding` |
| [`Preceding`](xref:NextORM.Core.WindowFrameBound.Preceding(System.Int32)) | `<n> preceding` |
| [`CurrentRow`](xref:NextORM.Core.WindowFrameBound.CurrentRow) | `current row` |
| [`Following`](xref:NextORM.Core.WindowFrameBound.Following(System.Int32)) | `<n> following` |
| [`UnboundedFollowing`](xref:NextORM.Core.WindowFrameBound.UnboundedFollowing) | `unbounded following` |

A framed running aggregate and a sliding window:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        running = SqlFunctions.Sql.sum_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.RowsUnboundedPrecedingToCurrentRow),
        sliding = SqlFunctions.Sql.sum_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.Rows(1, 1))
    })
    .ToList();
```

```sql
select id, sum(id) over (order by id rows between unbounded preceding and current row) as 'running', sum(id) over (order by id rows between 1 preceding and 1 following) as 'sliding'
 from complex_entity
```

A frame may also exclude rows around the current one with
[`WindowFrame.WithExclusion`](xref:NextORM.Core.WindowFrame.WithExclusion(NextORM.Core.WindowFrameExclusion)) and a
[`WindowFrameExclusion`](xref:NextORM.Core.WindowFrameExclusion):

| Exclusion | Renders |
|---|---|
| [`NoOthers`](xref:NextORM.Core.WindowFrameExclusion.NoOthers) | `exclude no others` (the default) |
| [`CurrentRow`](xref:NextORM.Core.WindowFrameExclusion.CurrentRow) | `exclude current row` |
| [`Group`](xref:NextORM.Core.WindowFrameExclusion.Group) | `exclude group` (current row and its peers) |
| [`Ties`](xref:NextORM.Core.WindowFrameExclusion.Ties) | `exclude ties` (peers only) |

## Named windows

A window specification can be declared once on the query and reused by several window functions,
rendering a single SQL `WINDOW` clause. Declare it with
`EntityBuilder<TEntity>.Window(name, partitionBy, orderBy, frame)` and reference it with
`Over("name")`; build the `ORDER BY` keys with the builder's `Asc`/`Desc` helpers.

```csharp
var e = dataSession.From<IComplexEntity>();

var rows = e
    .Window("w", partitionBy: [x => x.Int], orderBy: [e.Asc(x => x.Id)])
    .Select(x => new
    {
        x.Id,
        rn = SqlFunctions.Sql.row_number().Over("w"),
        total = SqlFunctions.Sql.sum_over(x.Id).Over("w")
    })
    .ToList();
```

```sql
select id, row_number() over w as 'rn', sum(id) over w as 'total'
 from complex_entity window w as (partition by nullableint order by id)
```

The name must be a plain SQL identifier. A repeated name on the same query, an invalid name, or
`Window` before a later `Join` is rejected. NextORM enables named windows on PostgreSQL, MySQL, MariaDB,
ClickHouse, and SQLite ([`SupportsNamedWindows`](xref:NextORM.Core.ISqlDialect.SupportsNamedWindows)).
The SQL Server and libSQL providers reject named windows with `NotSupportedException`.

## PostgreSQL 19 window null treatment

Call `IgnoreNulls()` or `RespectNulls()` before `Over(...)` on `lag`, `lead`,
`first_value`, `last_value`, or `nth_value`. `IgnoreNulls()` skips null values;
`RespectNulls()` retains them. Omitting the modifier preserves the existing SQL
and server behavior.

```csharp
var inline = e.Select(x =>
    SqlFunctions.Sql.lag(x.Int).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)));
var named = e.Window("w", orderBy: [e.Asc(x => x.Id)]).Select(x =>
    SqlFunctions.Sql.lag(x.Int).RespectNulls().Over("w"));
```

Configure the `PostgresDataSession` with the server version (for example,
`new Version(19, 0)` for PostgreSQL 19.0). Explicit modifiers are rejected
on older or unconfigured PostgreSQL versions and on other providers.

## Provider differences

Window functions are ANSI and every SQL provider nextorm targets supports the `ROWS` and `RANGE` frame
units, so most SQL is the same apart from identifier quoting (single quotes, brackets or double quotes
for the alias; see [Provider overview](../connecting-providers/overview.md)). The `percent_rank()`/`cume_dist()`
pair is supported by every provider
([`SupportsPercentRankCumeDist`](xref:NextORM.Core.ISqlDialect.SupportsPercentRankCumeDist)).
The only non-portable value function is `nth_value`: SQL Server has no `NTH_VALUE`, so
[`SupportsNthValue`](xref:NextORM.Core.ISqlDialect.SupportsNthValue) makes it reject the call with
`NotSupportedException`, while PostgreSQL, MySQL/MariaDB, SQLite and ClickHouse render `nth_value(expr, n)`.

The newer pieces are gated individually:

- **Named windows** ([`SupportsNamedWindows`](xref:NextORM.Core.ISqlDialect.SupportsNamedWindows)) -
  see [`QCC-017` in the feature matrix](../features/feature-matrix.md#qcc-017).
- **`GROUPS` frame unit** ([`SupportsWindowFrameGroups`](xref:NextORM.Core.ISqlDialect.SupportsWindowFrameGroups)) -
  PostgreSQL (11+), ClickHouse and SQLite (3.28+); SQL Server, MySQL and MariaDB reject it.
- **Frame `EXCLUDE`** ([`SupportsWindowFrameExclusion`](xref:NextORM.Core.ISqlDialect.SupportsWindowFrameExclusion)) -
  PostgreSQL and SQLite; SQL Server, MySQL, MariaDB and ClickHouse reject it.

The window percentiles are another exception: `percentile_cont`/`percentile_disc` are not portable as
window functions. SQL Server and MariaDB render them as
`percentile_cont(f) within group (order by x) over (...)` under
[`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow); PostgreSQL expresses
percentiles as an ordered-set **aggregate** instead
([`SqlFunctions.Postgres.percentile_cont`](xref:NextORM.Core.PostgresFunctions.percentile_cont``1(System.Double,System.Linq.Expressions.Expression{System.Func{``0}}))), and
MySQL, SQLite and ClickHouse reject the window form with `NotSupportedException`.

The median has no spelling of its own on SQL Server or MariaDB: `SqlFunctions.SqlServer.median(value)` and
`SqlFunctions.MySql.median(value)` are the same analytic composition with the fraction fixed at `0.5`
(`percentile_cont(0.5) within group (order by value) over (...)`), so they must be completed with
[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame)) just like the window percentiles.
These forms are **analytic**, not aggregates: they keep one row per input row, whereas an aggregate collapses
each group to a single row. Only a partition-only window is supported (`.Over(partitionBy: ...)`, or the empty
`over ()`); a window `ORDER BY` or a frame is refused, because the ordering comes from the value argument.
The fraction of `percentile_cont`/`percentile_disc` is a `double` in `[0, 1]`, not a percentage, and must be
finite and row-independent (a literal or a captured variable); a row-dependent fraction is refused at SQL
generation. PostgreSQL's ordered-set aggregates never take `OVER`, and the generic `percentile(fraction, value)`
member is refused by every provider — it never aliases the continuous form.

| Provider | Behaviour |
|---|---|
| SQLite | Full `OVER` support, named windows, `GROUPS` and `EXCLUDE`; column aliases single-quoted (`as 'rn'`). |
| libSQL | Full `OVER` support, named windows, `GROUPS` and `EXCLUDE`; column aliases single-quoted (`as 'rn'`). |
| SQL Server | Full `OVER` support; no named windows, no `GROUPS`, no `EXCLUDE`, no `nth_value`; aliases bracket-quoted (`as [rn]`). |
| PostgreSQL | Full `OVER` support, named windows, `GROUPS` (11+) and `EXCLUDE`; aliases double-quoted (`as "rn"`). |
| MySQL | `OVER` support and named windows; no `GROUPS`, no `EXCLUDE`; column aliases backtick-quoted (`` as `rn` ``). |
| MariaDB | `OVER` support and named windows; no `GROUPS`, no `EXCLUDE`; aliases backtick-quoted. |
| ClickHouse | `OVER` support, named windows and `GROUPS`; no `EXCLUDE`; aliases backtick-quoted. |
| In-memory | Not applicable: window functions are rendered by the SQL dialects and are not part of the in-memory provider. |

## Positional numbering

`Index()` turns an ordered source into a numbered sequence: each row carries its 1-based position over
the source's final ordering. `SelectIndexed`/`WhereIndexed` expose that position to a projection or
predicate; the engine renders it as `row_number() over (order by ...)` over a derived source.

```csharp
var numbered = session.From<Invoice>().OrderBy(i => i.DueDate).Index().ToList();
// numbered[0].Item is the first invoice; numbered[0].Index == 1

// Page before numbering: the page is the logical sequence, so it is renumbered from 1.
var pageFirst = session.From<Invoice>().OrderBy(i => i.DueDate).Page(3, 2)
    .SelectIndexed((i, position) => new { i.Id, Position = position }).ToList();
// ids 3,4,5 -> positions 1,2,3

// Page after numbering: the positions stay those of the full ordered sequence.
var pageLast = session.From<Invoice>().OrderBy(i => i.DueDate).Index().Page(3, 2).ToList();
// ids 3,4,5 -> positions 3,4,5
```

The numbering point is the operator's place in the logical sequence the caller wrote: `OrderBy` must
already be applied, and `Skip`/`Take` or a set operation applied before the numbering step is part of
the numbered sequence, so paging before `Index()` numbers the page from 1. Paging applied after
numbering keeps the assigned positions.

Set operations follow the same placement rule: a whole-element set-operation result that is ordered
before the numbering step is the numbered sequence and is numbered as a whole; the tested case is
`left.Union(right).OrderBy(...).Index()`. The numbering engine adds no set-operation support of its
own: a command shape that still carries a set operation at the numbering command boundary is refused
with a typed `NotSupportedException` and a reason, as are the other unsupported shapes below. Do not
infer arbitrary set-operation composition from the union case.

An empty source yields no rows; the first row of a non-empty source is always 1. An unordered source is
refused with `NotSupportedException`: without `ORDER BY` a row has no defined position. The step is available on the fluent builder
(`EntityBuilder<TEntity>.Index()`, `SelectIndexed(...)`, `WhereIndexed(...)`) and on an entity
`QueryCommand`. The in-memory provider is not supported, and shapes the derived source
cannot express (grouping, joins, `DISTINCT`, an explicit NULL placement or string comparison on an
order key) are refused with a reason.

The native LINQ provider maps indexed `Queryable.Select`, indexed `Queryable.Where` and
`Queryable.Index()` onto the engine step. The CLR operators are 0-based, so the provider reports
`enginePosition - 1`: `Index()` returns the `(int Index, T Item)` tuple with a 0-based index, and the
indexed overloads receive a 0-based `i`.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`QCC-016`](../features/index.md#qcc-016) | `ROW_NUMBER()` with an `OVER` clause |
| [`QCC-017`](../features/index.md#qcc-017) | Named windows (`WINDOW`) |

## See also

* [Grouping and aggregates](05-grouping-and-aggregates.md) - the scalar aggregates that `_over` variants shadow.
* [Sorting and paging](06-sorting-and-paging.md) - ordering the outer query that selects window columns.
* [Provider overview](../connecting-providers/overview.md) - alias quoting and provider capability flags.

---

Source: `src/nextorm.core/Query/Windows/WindowFunctions.cs` ([`WindowFunction<T>`](xref:NextORM.Core.WindowFunction`1), [`WindowOrder`](xref:NextORM.Core.WindowOrder), frame enums, [`WindowFrameBound`](xref:NextORM.Core.WindowFrameBound), [`WindowFrame`](xref:NextORM.Core.WindowFrame)); `src/nextorm.core/Query/Windows/WindowDefinition.cs` ([`WindowDefinition`](xref:NextORM.Core.WindowDefinition), [`NamedWindowOrderKey`](xref:NextORM.Core.NamedWindowOrderKey)); `src/nextorm.core/Query/SqlFunctions/SqlFunctions.cs` (`asc`/`desc`, functions);
`src/nextorm.core/Visitors/Windows/WindowFunctionTranslator.cs`, `src/nextorm.core/Visitors/Windows/WindowSql.cs`;
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.Window.cs`, `tests/nextorm.integration.tests/Postgres/PostgresSpecificTests.cs` (named windows/`GROUPS`/`EXCLUDE`);
`tests/nextorm.core.tests/SqlRendering/WindowFunctionMarkerTests.cs`;
generated SQL: `tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs`, `tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs`.
