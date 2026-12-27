# Grouping and aggregates

> Group rows with [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})), filter groups with [`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})), and compute `count`, `min`, `max`, `avg`, `sum`, `stdev`, `var` and their `_distinct` variants through [`SqlFunctions.Sql`](xref:NextORM.Core.SqlFunctions.Sql).

**Prerequisites:** [Querying and projections](../engine/index.md) · [Filtering (WHERE)](03-filtering-where.md) · [Sorting and paging](06-sorting-and-paging.md)

## Overview

Use `EntityBuilder<T>.GroupBy(...)` to group rows by a key. Use `EntityBuilder<T>.Having(...)` to keep
only groups that match an aggregate condition. Both methods add SQL clauses to the same builder, so you
can combine them with [`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})),
[`OrderBy`](xref:NextORM.Core.EntityBuilder`1.OrderBy(System.Int32)), [`Limit`](xref:NextORM.Core.Paging.Limit)/[`Page`](xref:NextORM.Core.EntityBuilder`1.Page(System.Int32,System.Int32)), and a projection:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .ToList();
```

This query returns one row for each distinct `Int` value. `count()` gives the number of source rows in
each group.

Choose the query shape that matches your result:

- For one summary row per key, use [`GroupBy`](#groupby) and project the aggregate.
- To remove groups after aggregation, add [`Having`](#having).
- For one aggregate value over the whole source, omit `GroupBy`; see
  [Aggregates without grouping](#aggregates-without-grouping).
- To return the row with the greatest or smallest value, rather than a summary, see
  [Keeping the extreme row](#keeping-the-extreme-row-selectwheremax--selectwheremin).
- For provider-specific aggregates and syntax, see
  [Boolean, bitwise, statistical and ordered-set aggregates](#boolean-bitwise-statistical-and-ordered-set-aggregates)
  and [Provider differences](#provider-differences).

Aggregate functions are available through [`Sql`](xref:NextORM.Core.SqlFunctions.Sql). Use them in a
projection or a [`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) predicate:

| Function | Result | Function | Result |
|---|---|---|---|
| `count()` | `int` | `count_distinct(...)` | `int` |
| `count_big()` | `long` | `count_big_distinct(...)` | `long` |
| `min(x)` | same as `x` | `avg_distinct(x)` | same as `avg(x)` |
| `max(x)` | same as `x` | `sum_distinct(x)` | same as `x` |
| `avg(x)` | `double?` / `float?` / `decimal?` (by input type) | `stdev_distinct(x)` | same as `x` |
| `sum(x)` | same as `x` | `stdevp_distinct(x)` | same as `x` |
| `stdev(x)` | same as `x` | `var_distinct(x)` | same as `x` |
| `stdevp(x)` | same as `x` | `varp_distinct(x)` | same as `x` |
| `var(x)` | same as `x` | `varp(x)` | same as `x` |

Called with no arguments, `count()` / `count_big()` count rows (`count(*)`); called with one or more
expressions they count non-null values of those expressions. The other functions take an expression
argument. The `_distinct` suffix adds `distinct` inside the parentheses.

The common aggregates also have direct result-returning methods on `EntityBuilder<T>`:
[`Count`](xref:NextORM.Core.EntityBuilderExtensions.Count``1(NextORM.Core.EntityBuilder{``0})), `Min(x)`, `Max(x)`,
`Avg(x)`, `Sum(x)`, `Stdev(x)`, `Stdevp(x)`, `Var(x)`, and `Varp(x)`. These methods execute the query
and return an aggregate value. Each has a synchronous and an `...Async` overload, as well as an overload
that accepts positional parameters. Use [`Count`](xref:NextORM.Core.EntityBuilderExtensions.Count``1(NextORM.Core.EntityBuilder{``0})) to count rows. Use [`SqlFunctions.Sql`](xref:NextORM.Core.SqlFunctions.Sql) when you need an aggregate expression in a projection or `Having` predicate. Direct methods cover only a subset of SQL aggregates.

For sharded queries, `AcrossBuckets()` runs the query once per bucket and returns a separate result vector
for each bucket. `GroupBy` and the aggregates above are computed **inside** each bucket; the results are
not merged or re-aggregated across buckets. See
[Sharding and horizontal partitioning](35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets).

## GroupBy

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .ToList();
```

```sql
select nullableint as 'Int', count(*)
 from complex_entity group by nullableint
```

For a single grouping column the anonymous wrapper is optional: pass the scalar expression directly.
`GroupBy(e => e.Int)` and `GroupBy(e => new { e.Int })` produce the same SQL and share the same query
plan, so the two forms can be used interchangeably:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupBy(e => e.Int)
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .ToList();
```

The `Output:` tables below show the rows returned by each example against the integration-test seed data (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Output:

| Int | count |
|-----|-------|
| null | 1 |
| 1 | 2 |

## Having

[`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) filters groups after aggregation, where a [`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) filters rows before it:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Having(e => SqlFunctions.Sql.count() > 1)
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .ToList();
```

```sql
select nullableint as 'Int', count(*)
 from complex_entity group by nullableint having (count(*) > 1)
```

Output:

| Int | count |
|-----|-------|
| 1 | 2 |

[`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) and [`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) can be combined on the same query; the [`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) is applied before grouping:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Where(e => e.Int != null)
    .GroupBy(e => new { e.Int })
    .Having(e => SqlFunctions.Sql.count() > 1)
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .ToList();
```

Output:

| Int | count |
|-----|-------|
| 1 | 2 |

## Grouping with sort and limit

A grouped projection is sorted and paged like any other query. Ordering by the ordinal of a selected
column keeps the query provider-portable:

```csharp
// Order by the aggregate (never null), then take the first group.
var first = dataSession.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .OrderBy(2, OrderDirection.Asc)
    .First();
```

```sql
select nullableint as 'Int', count(*)
 from complex_entity group by nullableint order by 2 limit 1
```

Output:

| Int | count |
|-----|-------|
| null | 1 |

```csharp
var top = dataSession.From<IComplexEntity>()
    .Where(e => e.Int != null)
    .GroupBy(e => new { e.Int })
    .Select(e => new { e.Int, count = SqlFunctions.Sql.count() })
    .OrderBy(1, OrderDirection.Desc)
    .First();
```

Output:

| Int | count |
|-----|-------|
| 1 | 2 |

Note that `NULL` ordering differs between providers (PostgreSQL sorts `NULL`s first on a descending
sort, SQLite last), which is why the sort example excludes the `NULL` group.

## AVG result types and argument policy

`avg` does not return its input type: an integral column produces a fractional result, so `avg` over
`[1, 2]` is `1.5` instead of the integral value earlier versions returned (`2`; `1` on SQL Server,
where native integer `AVG` truncates). Where the provider supports `avg`, the result is nullable:
an empty or all-`NULL` input yields `null`. The MongoDB provider does not support aggregates.

| Input | `avg(x)` result |
|---|---|
| `byte`, `sbyte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong` and their nullable forms | `double?` |
| `float`, `float?` | `float?` |
| `double`, `double?` | `double?` |
| `decimal`, `decimal?` | `decimal?` |

The argument policy is per provider. SQL Server evaluates `AVG` over a non-floating argument as an
integer, so the argument is widened *inside* the aggregate; the other dialects keep the native
argument. The policy applies to `avg`, `avg_distinct` and the windowed `avg_over` alike:

| Provider | Rendered argument |
|---|---|
| SQLite, libSQL, PostgreSQL, MySQL, MariaDB, ClickHouse | `avg(id)` |
| SQL Server | `avg(cast(id as float))` |

The result is nullable: `Avg` returns `double?` (or `float?`/`decimal?` for those inputs). Keep the
nullable result or unwrap it explicitly; an integral target does not compile:

```csharp
int average = dataSession.From<ISimpleEntity>().Avg(e => e.Id);        // does not compile
var average = dataSession.From<ISimpleEntity>().Avg(e => e.Id);        // double?
var direct  = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.avg(e.Id)).First(); // double?
```

Let overload resolution pick the declaration from the selector type rather than naming the generic
arguments explicitly.

## Grouping inferred from the projection: SelectGroup

`SelectGroup` is shipped in the `NextORM.Extensions` package (`using NextORM.Extensions;`). It takes
the same projection lambda as `Select`, but instead of requiring an explicit
`GroupBy` it infers the grouping keys from that projection. Every row-dependent expression that
contains no aggregate becomes a key; the aggregate calls fold each group. The projection keeps its
exact shape - there is no client-side grouping, no dynamic type and no reflection-emit merging of a
flat result type. The projection is typed on the source entity: call it with both generic arguments
(`.SelectGroup<TEntity, TResult>(...)`) or omit them. A quarterly example:

```csharp
session.From<Product>()
   .SelectGroup(p => new
   {
       ProductID        = p.Item1.ProductId,
       ProductName      = p.Item3.Name,
       SalesQuarter     = SqlFunctions.Sql.date_trunc("quarter", p.Item2.OrderDate),
       QuarterlyRevenue = SqlFunctions.Sql.sum(p.Item1.LineTotal),
       QuarterlyQty     = SqlFunctions.Sql.sum(p.Item1.OrderQty),
   });
```

`ProductID`, `ProductName` and the whole `date_trunc('quarter', OrderDate)` call become `GROUP BY`
keys, while the two `sum` calls stay aggregates. Results and SQL are equivalent to the explicit
`GroupBy(...).Select(...)` form with the same keys. A compact example and its SQL:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .SelectGroup(e => new { e.Int, Total = SqlFunctions.Sql.sum(e.Id) })
    .ToList();
```

```sql
select nullableint as 'Int', sum(id) as 'Total'
 from complex_entity
 group by nullableint
```

The only key became `nullableint` while `sum(id)` stayed an aggregate - no explicit `GroupBy` is needed.

Inference rules:

* **Maximal row-dependent subexpressions.** The analyzer collects the largest aggregate-free
  subexpression of each output that depends on the current row, instead of descending to individual
  columns.
* **First-appearance order.** Keys are emitted in the order their expressions first appear in the
  projection, which makes the rendered `GROUP BY` deterministic.
* **Constants and captured values are not keys.** A literal or a captured local neither groups nor
  shifts the key order.
* **Duplicates collapse structurally.** Two structurally equal key expressions produce one key.
* **A whole scalar function stays one key.** `date_trunc('quarter', OrderDate)` is the key; the raw
  `OrderDate` is not added beside it.
* **Subexpression granularity is preserved.** `sum(Amount) + Adjustment` infers `Adjustment`;
  `sum(Amount) + Price * Qty` infers `Price * Qty`, not `Price` and `Qty` separately.
* **Aggregate calls are opaque.** The arguments of an aggregate, its `DISTINCT` input and its
  `FILTER` predicate never leak into the grouping keys.
* **The projection is preserved.** The original projection is rendered as written; no key is
  rewritten, no value is folded on the client and the result shape is unchanged.

Degenerate projections resolve without inventing a grouping:

* **Keys without aggregates** return the unique key combinations through `GROUP BY`; it is not a
  row-by-row select.
* **Aggregates without keys** is a global aggregation: no `GROUP BY`, exactly one row, and the
  provider's existing empty-input behaviour for `count`, `sum` and `NULL` is preserved.
* **A row-independent projection without aggregates** is DISTINCT-like: each distinct value is
  returned once and an empty source returns zero rows instead of an invalid empty `GROUP BY`.

`Having` and an expression `OrderBy` are validated against the inferred keys: every row expression
they mention must be covered by an inferred key, be an aggregate, or be a captured/constant value.
An uncovered row member throws `QueryPreparationException` before the command reaches the database -
the grouping is never widened silently and functional dependencies are not inferred. A captured
threshold is therefore valid, a bare outer-row column is not. An `OrderBy` by ordinal keeps its
existing bounds validation and adds no keys. `Where` stays a pre-group filter and takes no part in
inference.

The following combinations throw `QueryPreparationException`:

* an existing explicit `GroupBy`, `GroupByRollup`, `GroupByCube`, `GroupByGroupingSets` or
  `WithTotals` - the two grouping mechanisms are never merged or overridden;
* window functions in the projection, `Having` or an expression `OrderBy`;
* scalar or correlated subqueries in those expressions, including inside aggregate arguments and
  inside a `FILTER` predicate. That rejection is unconditional and independent of key inference; a
  subquery in `Where` remains supported;
* a `SelectGroup` grouping key that contains a nested captured member such as `holder.Limit` -
  bind the nested value to a local variable first and group by that local instead. The same key
  shape under `SelectGroupHaving` keeps binding as it did before.

The in-memory provider is not supported: both operators throw `NotSupportedException` before any plan is built, so inferred grouping always runs on a real database.

### SelectGroupHaving

`SelectGroupHaving(projection, condition)` uses the same key inference as `SelectGroup` and ANDs
`condition` into the effective `HAVING`. `condition` is typed on the projection result (`TResult`),
never on the source entity: every member of the result is rebound to the projection expression that
produces it before validation, so `r => r.Rows > 1` becomes the same `HAVING` as the underlying
`count(...) > 1`, while a scalar projection makes the condition parameter the projected value itself
(`f => f > 5`). Keys are inferred **only** from `projection`; `condition` never adds a key.
An existing source `Having` is AND-ed with `condition` before validation. A condition member the
projection does not bind (or the result as a whole), and an uncovered row expression in `projection` or
in the effective `HAVING`, fail with `QueryPreparationException` before the database is reached. The
three outcomes (keyed grouping, global aggregation, constant projection) are the same as for
`SelectGroup`.

For example, `r => r.Count > 1` becomes a `HAVING` over the underlying `count(*)`, while the key is
still inferred from the projection only:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .SelectGroupHaving(
        e => new { e.Int, Count = SqlFunctions.Sql.count() },
        r => r.Count > 1)
    .ToList();
```

```sql
select nullableint as 'Int', count(*) as 'Count'
 from complex_entity
 group by nullableint
 having (count(*) > 1)
```

Over OData, both operators lower the inferred keys to the same `$apply` pipeline as explicit
`GroupBy(...)` with the same keys: `groupby((...),aggregate(...))`, and a `SelectGroupHaving`
condition is appended as a `filter(...)` after the groupby, so it filters groups rather than detail
rows. Only mapped scalar keys and the aggregates the OData translator supports (`count`, `sum`,
`avg`, `min`, `max`, `count_distinct`) can be sent to the service; a non-mapped key, an unsupported
aggregate, an invalid condition, or the constant (DISTINCT-like) projection is rejected before any
request is sent. Grouping is evaluated by the service — detail rows are never grouped on the client.

Both operators throw `NotSupportedException` (message contains `in-memory`) when executed against an
`InMemoryDataSession`.

The packaged operators are themselves ordinary query components built on the public
[`IQueryComponent`](xref:NextORM.Core.IQueryComponent) contract: a third-party package can add its own
structural operator the same way, without friend access, a registry or raw SQL. See
[Extending query construction with query components](../advanced/extensibility.md#extending-query-construction-with-query-components).

## ROLLUP and CUBE

`GroupByRollup(...)` and `GroupByCube(...)` attach the ANSI super-aggregate modifiers. `ROLLUP` adds
every prefix subtotal plus the grand total; `CUBE` adds every combination:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupByRollup(e => new { e.Int, e.Boolean })
    .Select(e => new { e.Int, e.Boolean, count = SqlFunctions.Sql.count() })
    .ToList();
```

```sql
-- SQL Server / PostgreSQL / SQLite
select nullableint as 'Int', b as 'Boolean', count(*)
 from complex_entity group by rollup (nullableint, b)
-- MySQL / MariaDB / ClickHouse
select nullableint as 'Int', b as 'Boolean', count(*)
 from complex_entity group by nullableint, b with rollup
```

`ROLLUP` is available on every SQL provider; `CUBE` is not available on MySQL/MariaDB. The in-memory
provider supports neither modifier and throws `NotSupportedException`.

## WITH TOTALS

In ClickHouse, call `.WithTotals()` after grouping to add `WITH TOTALS`
([`SupportsGroupByWithTotals`](xref:NextORM.Core.ISqlDialect.SupportsGroupByWithTotals)). The query returns the group rows plus a
row with totals across all groups. You can combine this option with `ROLLUP` or `CUBE`, but not with
`GROUPING SETS`. The official `ClickHouse.Driver` doesn't return the totals row through its API, so
nextorm adds the modifier to the SQL but reads back only the group rows.

## GROUPING SETS

`GroupByGroupingSets(...)` groups by an explicit list of subsets. The first argument declares the full
column list and each additional argument is a set of 0-based column indices; an empty set is the grand
total:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupByGroupingSets(e => new { e.Int, e.Boolean },
        new[] { 0, 1 },
        new[] { 0 },
        Array.Empty<int>())
    .Select(e => new { e.Int, e.Boolean, count = SqlFunctions.Sql.count() })
    .ToList();
```

```sql
select nullableint as 'Int', b as 'Boolean', count(*)
 from complex_entity group by grouping sets ((nullableint, b), (nullableint), ())
```

Grouping sets are available on SQL Server, PostgreSQL, SQLite and ClickHouse
([`SupportsGroupingSets`](xref:NextORM.Core.ISqlDialect.SupportsGroupingSets)); MySQL/MariaDB and the in-memory provider throw
`NotSupportedException`. An out-of-range index throws [`BuildSqlCommandException`](xref:NextORM.Core.BuildSqlCommandException).

## `DISTINCT ON` — one row per key

PostgreSQL's `DISTINCT ON` is the row-picking counterpart of grouping: instead of collapsing each key
into aggregates, it keys the rows the way `GROUP BY` does but keeps one representative row per key,
chosen by `ORDER BY`. Use [`DistinctOn`](xref:NextORM.Postgres.PostgresEntityBuilderExtensions.DistinctOn``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})) instead of [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) when you need the row itself rather than an aggregate over it:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .DistinctOn(e => e.String)
    .OrderBy(e => e.String)
    .Select(e => new { e.Id, e.String })
    .ToList();
```

```sql
select distinct on (somestring) id, somestring
 from complex_entity order by somestring
```

The key may be an anonymous type to key on several columns; the leading `ORDER BY` expressions must
match it. [`DistinctOn`](xref:NextORM.Postgres.PostgresEntityBuilderExtensions.DistinctOn``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})) cannot be combined with [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct), and only PostgreSQL implements it — every
other provider rejects it at SQL build time. See [SELECT DISTINCT](09-distinct.md#distinct-on-postgresql)
for the full surface.

## Keeping the extreme row (`SelectWhereMax` / `SelectWhereMin`)

Use `SelectWhereMax` or `SelectWhereMin` from [`nextorm.extensions`](../advanced/extensions-package.md#install)
to keep rows with the highest or lowest value across a SQL source or within each group.
Omit the group key to select across the whole source. A `null` group key forms its own group.

```csharp
using NextORM.Extensions;

// Global: the single row with the greatest score.
var top = dataSession.From<ExtremaEntity>()
    .SelectWhereMax(e => e.Score)
    .ToList();

// Per group: one extreme row per category.
var perGroup = dataSession.From<ExtremaEntity>()
    .SelectWhereMax(e => e.Score, ExtremeRowTies.One, e => e.Category)
    .ToList();
```

By default, `ExtremeRowTies.One` keeps one row. Use `ExtremeRowTies.All` to keep every row tied
on the extreme value. Rows with a `null` component in the extreme key are excluded.
The projection overloads apply the projection to each selected row.

See [Extensions package](../advanced/extensions-package.md).

## The single extremal row (`MaxBy` / `MinBy`)

`MaxBy` and `MinBy` on [`EntityBuilder<T>`](xref:NextORM.Core.EntityBuilder`1.MaxBy``1(System.Linq.Expressions.Expression{System.Func{``0,``1}})) and
[`QueryCommand<T>`](xref:NextORM.Core.QueryCommand`1.MaxBy``1(System.Linq.Expressions.Expression{System.Func{``0,``1}})) keep the single row whose key is
greatest or smallest and return it as a normal one-row query (empty when the
source is empty). Unlike `SelectWhereMax`/`SelectWhereMin` with
`ExtremeRowTies.One`, the winner is fully pinned: keys compare with
`Comparer<TKey>.Default` semantics (`null` is the smallest key), and ties
resolve to the first row in source order — the query's existing ordering
first, then the mapped key columns for an unordered source. The native LINQ
provider maps `Queryable.MaxBy`/`MinBy` (and the `MaxByOrDefault` /
`MinByOrDefault` extensions) onto this operation; the comparer overloads
throw `NotSupportedException`.

```csharp
var top = dataSession.From<Order>()
    .Where(o => o.Total > 0)
    .MaxBy(o => o.Total)
    .First();
```

Applying `MaxBy`/`MinBy` to an already paged builder or command is rejected:
page the extremal result instead, or wrap the page as a derived source first.

## Aggregates without grouping

An aggregate over the whole table is a projection without [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})):

```csharp
var count = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.count()).First();
var sum   = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.sum(e.Id)).First();
var avg   = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.avg(e.Id)).First();
```

```sql
select count(*)
 from simple_entity
```

Output:

| Count |
|-------|
| 10 |

```sql
select sum(id)
 from simple_entity
```

Output:

| Sum |
|-----|
| 55 |

`avg` returns a fractional nullable result for every numeric input (see
[AVG result types and argument policy](#avg-result-types-and-argument-policy)), so `[1, 2]` is `1.5`
on every provider, including SQL Server. The common aggregates also have methods on `EntityBuilder<T>`
that execute the query and return the result. `Sum`, `Avg`, `Min`, and `Max` are equivalent to
`Select(...)` followed by `First()`. `Count()` is equivalent to
`Select(e => SqlFunctions.Sql.count()).First()`:

```csharp
var sum   = dataSession.From<ISimpleEntity>().Sum(e => e.Id);            // SqlFunctions.Sql.sum
var avg   = dataSession.From<ISimpleEntity>().Avg(e => e.Id);            // SqlFunctions.Sql.avg
var min   = dataSession.From<ISimpleEntity>().Min(e => e.Id);            // SqlFunctions.Sql.min
var max   = await dataSession.From<ISimpleEntity>().MaxAsync(e => e.Id); // SqlFunctions.Sql.max
var count = dataSession.From<ISimpleEntity>().Count();                   // SqlFunctions.Sql.count
```

Each method has a synchronous and an `...Async` overload, plus an overload that accepts positional
parameters. See [Counting](#counting) for more about `Count()`.

## Counting

```csharp
var all       = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.count()).First();             // count(*)
var nonNull   = dataSession.From<IComplexEntity>().Select(e => SqlFunctions.Sql.count(e.Int)).First();       // count(nullableint)
var distinct  = dataSession.From<IComplexEntity>().Select(e => SqlFunctions.Sql.count_distinct(e.Int)).First();
var big       = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.count_big()).First();         // long
var bigDist   = dataSession.From<IComplexEntity>().Select(e => SqlFunctions.Sql.count_big_distinct(e.Int)).First();
```

```sql
select count(*)
 from simple_entity
select count(nullableint)
 from complex_entity
select count(distinct nullableint)
 from complex_entity
```

Output:

| Count |
|-------|
| 10 |

Output:

| Count |
|-------|
| 2 |

Output:

| Count |
|-------|
| 1 |

`count_big()` returns a 64-bit count. SQL Server has a distinct `count_big` function and emits
`count_big(...)`; SQLite and PostgreSQL already return a 64-bit integer from `count(...)`, so the
dialect emits `count(...)` for both. ClickHouse count aggregates return an unsigned `UInt64`, which
the row reader cannot materialise, so the dialect casts `count`/`count_distinct` (and the filtered
`countIf`) to `toInt32(...)` and `count_big`/`count_big_distinct` to `toInt64(...)`.

The builder-level shortcut `EntityBuilder<T>.Count()` is equivalent to
`Select(e => SqlFunctions.Sql.count())` followed by [`First`](xref:NextORM.Core.EntityBuilderExtensions.First``1(NextORM.Core.EntityBuilder{``0})):

```csharp
var count = dataSession.From<ISimpleEntity>().Count();
```

## min / max / avg / sum

```csharp
var min = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.min(e.Id)).First();
var max = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.max(e.Id)).First();
var avg = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.avg(e.Id)).First();
var sum = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.sum(e.Id)).First();
```

```sql
select min(id)
 from simple_entity
select max(id)
 from simple_entity
select avg(id)
 from simple_entity
select sum(id)
 from simple_entity
```

Output:

| Min |
|-----|
| 1 |

Output:

| Max |
|-----|
| 10 |

Output:

| Avg |
|-----|
| 5.5 |

Output:

| Sum |
|-----|
| 55 |

The `_distinct` forms add `distinct`:

```csharp
var avgDistinct = dataSession.From<IComplexEntity>().Select(e => SqlFunctions.Sql.avg_distinct(e.Int)).First();
var sumDistinct = dataSession.From<IComplexEntity>().Select(e => SqlFunctions.Sql.sum_distinct(e.Int)).First();
```

```sql
select avg(distinct nullableint)
 from complex_entity
select sum(distinct nullableint)
 from complex_entity
```

## stdev / stdevp / var / varp

```csharp
var stdev  = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.stdev(e.Id)).First();
var stdevp = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.stdevp(e.Id)).First();
var var    = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.var(e.Id)).First();
var varp   = dataSession.From<ISimpleEntity>().Select(e => SqlFunctions.Sql.varp(e.Id)).First();
```

```sql
select stdev(id)
 from simple_entity
select stdevp(id)
 from simple_entity
select var(id)
 from simple_entity
select varp(id)
 from simple_entity
```

Output:

| Stdev |
|-------|
| 3 |

Output:

| Stdevp |
|--------|
| 3 |

Output:

| Var |
|-----|
| 9 |

Output:

| Varp |
|------|
| 8 |

`stdev` is the sample standard deviation, `stdevp` is the population standard deviation, and `var`/`varp`
are the corresponding variances. Each function has a `_distinct` form (`stdev_distinct`,
`stdevp_distinct`, `var_distinct`, `varp_distinct`) and a direct method on `EntityBuilder<T>`:
[`Stdev`](xref:NextORM.Core.EntityBuilderExtensions.Stdev``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})), [`Stdevp`](xref:NextORM.Core.EntityBuilderExtensions.Stdevp``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})), [`Var`](xref:NextORM.Core.EntityBuilderExtensions.Var``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})), and [`Varp`](xref:NextORM.Core.EntityBuilderExtensions.Varp``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})). Each method has synchronous, `...Async`, and parameterized overloads:

```csharp
var sample = dataSession.From<ISimpleEntity>().Stdev(e => e.Id);
var asyncSample = await dataSession.From<ISimpleEntity>().VarAsync(e => e.Id);
var sumAfter5 = dataSession.From<ISimpleEntity>()
    .Where(e => e.Id > SqlFunctions.Parameter<int>(0))
    .Sum(e => e.Id, 5);
```

Cast the input to `double` before aggregation to avoid losing fractional precision:

```csharp
var variance = dataSession.From<ISimpleEntity>().Select(x => SqlFunctions.Sql.varp((double)x.Id)).First();
```

### Nullable results and cardinality

`Stdev`, `Stdevp`, `Var`, `Varp`, and the eight `Sql.stdev*`/`Sql.var*` facade forms return `T?`.
The number of contributing values is the count of non-null values after `DISTINCT`:

| Contributing values | `Stdev` / `Var` (sample) | `Stdevp` / `Varp` (population) |
|---|---|---|
| 0 | `null` | `null` |
| 1 | `null` | `0.0` |
| 2 or more | the established formula | the established formula |

A defined zero stays zero: two or more identical values return `0.0`, and a one-row population
result is `0.0`. Only an undefined result is `null` — it is never replaced by an invented zero.

The result has the C# nullable type `Nullable<T>`; keep it as `double?` or convert it explicitly after
checking for `null`. Assigning the result to a non-nullable `int` or `double` does not compile. Use
`?? 0` only when zero genuinely means "no spread"; otherwise, it replaces an undefined result with zero.

## Boolean, bitwise, statistical and ordered-set aggregates

Beyond `count`/`min`/`max`/`sum`/`avg`/`stdev`/`var`, [`Sql`](xref:NextORM.Core.SqlFunctions.Sql) exposes several aggregate families,
with provider-specific functions on [`Postgres`](xref:NextORM.Core.SqlFunctions.Postgres) (boolean, bitwise, regression, and ordered-set) and
[`ClickHouse`](xref:NextORM.Core.SqlFunctions.ClickHouse) (`arg_min`/`arg_max`, the distinct-count
`uniq`/`uniq_exact`/`uniq_combined`/`uniq_hll12`, the parameterised quantile family
`quantile`/`quantile_exact`/`quantile_timing`/`quantiles`/`median`, the most-frequent `top_k`/`top_k_weighted`,
and the sequence/funnel
`window_funnel`/`sequence_match`/`retention`). Each family is gated by
its own dialect capability; PostgreSQL and ClickHouse opt into different subsets.

| Family | C# | SQL | Capability | Providers |
|---|---|---|---|---|
| Boolean | `SqlFunctions.Postgres.bool_and(x)`, `bool_or(x)`, `every(x)` | `bool_and(x)`, ... | [`SupportsBooleanAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBooleanAggregates) | PostgreSQL |
| Bitwise | `SqlFunctions.Postgres.bit_and(x)`, `bit_or(x)`, `bit_xor(x)` | `bit_and(x)` … / `groupBitAnd(x)` … | [`SupportsBitAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBitAggregates) | PostgreSQL, ClickHouse |
| Statistical | `SqlFunctions.Sql.corr(y, x)`, `covar_pop(y, x)`, `covar_samp(y, x)` | `corr(y, x)`, ... / `covarPop(y, x)`, ... | [`SupportsStatisticalAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStatisticalAggregates) | PostgreSQL, ClickHouse |
| Regression | `SqlFunctions.Postgres.regr_slope(y, x)`, `regr_intercept(y, x)`, `regr_r2(y, x)`, `regr_count(y, x)`, `regr_avgx(y, x)`, `regr_avgy(y, x)` | `regr_slope(y, x)`, ... | [`SupportsRegressionAggregates`](xref:NextORM.Core.ISqlDialect.SupportsRegressionAggregates) | PostgreSQL |
| ArgMin/ArgMax | `SqlFunctions.ClickHouse.arg_min(value, by)`, `arg_max(value, by)` | `argMin(value, by)`, `argMax(value, by)` | [`SupportsArgMinMax`](xref:NextORM.Core.ISqlDialect.SupportsArgMinMax) | ClickHouse |
| Distinct count | `SqlFunctions.ClickHouse.uniq(x)`, `uniq_exact(x)`, `uniq_combined(x)`, `uniq_hll12(x)` | `toInt64(uniq(x))`, `toInt64(uniqExact(x))`, ... | [`UniqAggregates`](xref:NextORM.Core.ISqlDialect.UniqAggregates) | ClickHouse |
| Quantile / median | `SqlFunctions.ClickHouse.quantile(0.5, x)`, `quantile_exact(0.9, x)`, `quantile_timing(0.5, x)`, `quantiles(new[] { 0.25, 0.5, 0.75 }, x)`, `median(x)` | `toFloat64(quantile(0.5)(x))`, `quantiles(0.25, 0.5, 0.75)(x)`, `toFloat64(median(x))`, ... | [`QuantileAggregates`](xref:NextORM.Core.ISqlDialect.QuantileAggregates) | ClickHouse |
| Most frequent (top-K) | `SqlFunctions.ClickHouse.top_k(3, x)`, `top_k_weighted(2, x, w)` | `topK(3)(x)`, `topKWeighted(2)(x, w)` | [`TopKAggregates`](xref:NextORM.Core.ISqlDialect.TopKAggregates) | ClickHouse |
| Arbitrary value | `SqlFunctions.Sql.any_agg(x)` | `ANY_VALUE(x)` / `any(x)` | [`SupportsAnyValueAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyValueAggregate) | MySQL, ClickHouse |
| Last row | `SqlFunctions.ClickHouse.any_last(x)` | `anyLast(x)` | [`SupportsAnyLastAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyLastAggregate) | ClickHouse |
| Filtered aggregate | `SqlFunctions.Sql.count(() => p)`, `sum(x, () => p)`, `avg(x, () => p)`, `min(x, () => p)`, `max(x, () => p)` | `count(*) filter (where p)`, ... / `countIf(p)`, `sumIf(x, p)`, ... | [`AggregateFilterStyle`](xref:NextORM.Core.ISqlDialect.AggregateFilterStyle) | PostgreSQL (9.4+), SQLite (ANSI `FILTER`), ClickHouse (`-If`) |
| Sequence / funnel | `SqlFunctions.ClickHouse.window_funnel(window, ts, c1, c2)` , `sequence_match(pattern, ts, c1, c2)`, `retention(c1, c2)` | `toInt32(windowFunnel(window)(ts, c1, c2))`, `toInt32(sequenceMatch(pattern)(ts, c1, c2))`, `retention(c1, c2)` | [`SequenceAggregates`](xref:NextORM.Core.ISqlDialect.SequenceAggregates) | ClickHouse |
| Ordered-set | `SqlFunctions.Postgres.percentile_cont(fraction, () => x)`, `percentile_disc(fraction, () => x)`, `median(() => x)`, `mode(() => x)` | `percentile_cont(f) within group (order by x)`, `percentile_cont(0.5) within group (order by x)`, ... | [`SupportsOrderedAggregates`](xref:NextORM.Core.ISqlDialect.SupportsOrderedAggregates) (`mode`), [`SupportsOrderedPercentiles`](xref:NextORM.Core.ISqlDialect.SupportsOrderedPercentiles) (percentiles, `median`) | PostgreSQL |

The MariaDB provider does **not** support `any_agg`: MariaDB 10.4–12.x has no `ANY_VALUE`, so [`SupportsAnyValueAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyValueAggregate) is `false` and the call is rejected with `NotSupportedException`.

```csharp
var stats = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        AllTrue = SqlFunctions.Postgres.bool_and(e.Boolean),
        Xor = SqlFunctions.Postgres.bit_xor(e.Id),
        Correlation = SqlFunctions.Sql.corr(e.Id, e.Int),
        Median = SqlFunctions.Postgres.percentile_cont(0.5, () => e.Id)
    })
    .First();
```

```sql
select bool_and(b), bit_xor(id), corr(id, nullableint), percentile_cont(0.5) within group (order by id)
 from complex_entity
```

On ClickHouse the same families render with their own spellings — `groupBitAnd`, `covarPop`,
`argMin`/`argMax` — while the boolean aggregates and the `regr_*` family
are not available (ClickHouse has neither `bool_and` nor `regr_*`, and the dialect rejects them with
`NotSupportedException`):

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        Bits = SqlFunctions.Postgres.bit_and(e.Id),
        Cov = SqlFunctions.Sql.covar_pop(e.Id, e.Int),
        FirstByMax = SqlFunctions.ClickHouse.arg_max(e.String, e.Id)
    })
    .First();
```

```sql
-- ClickHouse
select groupBitAnd(id), covarPop(id, nullableint), argMax(somestring, id)
 from complex_entity
```

The ordered-set aggregates take the ordering key as a quoted lambda that closes over the query
parameter; the key becomes `order by <key>`. Calling one on a provider without the capability throws
`NotSupportedException`.

On PostgreSQL the median is not a server function: `SqlFunctions.Postgres.median(() => x)` renders
`percentile_cont(0.5) within group (order by x)` and is an **aggregate** (one row per group), gated by
[`SupportsOrderedPercentiles`](xref:NextORM.Core.ISqlDialect.SupportsOrderedPercentiles). The continuous
forms interpolate and return `double precision`, so `percentile_cont` and `median` require a floating-point
sort expression — an integer/numeric key is refused with
`The percentile_cont function on PostgreSQL requires a floating-point sort expression.` —
while `percentile_disc` keeps the sort expression's type. A fraction is a `double` in `[0, 1]`, not a
percentage; it must be finite and constant (a literal or a captured variable), and a row-dependent fraction
is refused at SQL generation. The generic `SqlFunctions.Postgres.percentile(fraction, () => x)` is refused:
it never becomes an alias of the continuous form.

The ClickHouse sequence/funnel aggregates take the conditions as inline boolean expressions (the
`timestamp` column first). `window_funnel` returns the longest consecutive chain in a sliding window,
`sequence_match` returns `1`/`0` for the pattern; both materialise as a CLR `int` (the dialect casts
the native unsigned result with `toInt32(...)`). `retention` returns a `UInt8` mask that the dialect
normalises to the declared `int[]` (project it directly or use it inside another array function):

```csharp
var funnel = dataSession.From<IEventEntity>()
    .Select(e => new
    {
        Level = SqlFunctions.ClickHouse.window_funnel(600, e.Timestamp, e.Event == 1, e.Event == 2),
        Matched = SqlFunctions.ClickHouse.sequence_match("(?1).*(?2)", e.Timestamp, e.Event == 1, e.Event == 2),
        Mask = SqlFunctions.ClickHouse.array_string_concat(
            SqlFunctions.ClickHouse.retention(e.Event == 1, e.Event == 2), ",")
    })
    .First();
```

```sql
-- ClickHouse
select toInt32(windowFunnel(600)(ts, (event = 1), (event = 2))) as `Level`,
       toInt32(sequenceMatch('(?1).*(?2)')(ts, (event = 1), (event = 2))) as `Matched`,
       arrayStringConcat(cast(retention((event = 1), (event = 2)) as Array(Int32)), ',') as `Mask`
 from event_entity
```

Array-returning aggregates follow the **declared CLR element type**, not the server-inferred one:
`top_k`/`top_k_weighted`/`group_array`/`group_uniq_array` declare a nullable element type when the input is
nullable (`int?[]` → `Array(Nullable(Int32))`), while `retention` stays `int[]` and `array_map`/`range`
follow their own declared types (`int[]`, `long[]`). Nullability describes the **result type** only:
ClickHouse still elides `NULL` aggregate **inputs**, so `group_array`/`group_uniq_array` over a nullable
column omit the nulls instead of retaining them — the declared element type is nullable, the aggregate does
not keep nulls.

## Filtered aggregates

An aggregate can carry a row filter by passing a predicate as an extra argument. The same API works
across providers; the dialect picks the spelling through
[`AggregateFilterStyle`](xref:NextORM.Core.ISqlDialect.AggregateFilterStyle). PostgreSQL and SQLite
render the ANSI `filter (where ...)` clause, ClickHouse renders its `-If` combinator; MySQL/MariaDB
and SQL Server reject the call with `NotSupportedException` because they have neither. On PostgreSQL the
ANSI form requires server version 9.4 or later: a dialect configured with an older `Version` rejects the
call with `NotSupportedException`, while an unset version assumes 9.4+ (see
[PostgreSQL provider](../connecting-providers/postgres.md#server-version)).

```csharp
var rows = dataSession.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new
    {
        e.Int,
        Big = SqlFunctions.Sql.count(() => e.Id > 10L),
        Total = SqlFunctions.Sql.sum(e.Id, () => e.Boolean == true)
    })
    .ToList();
```

```sql
select nullableint, count(*) filter (where (id > 10)) as "Big", sum(id) filter (where (b = true)) as "Total"
 from complex_entity group by nullableint
```

The same query on ClickHouse renders the `-If` combinator instead:

```sql
-- ClickHouse
select nullableint, toInt32(countIf((id > 10))) as `Big`, sumIf(id, (b = true)) as `Total`
 from complex_entity group by nullableint
```

`count`/`count_big`/`min`/`max`/`avg`/`sum` and `string_agg` take the filter. On ClickHouse
`string_agg` becomes `arrayStringConcat(groupArrayIf(value, predicate), delimiter)`. MySQL/MariaDB
and SQL Server have no filtered-aggregate form; the in-memory provider evaluates the filtered
`string_agg` form in process (only rows passing the predicate contribute).

`string_agg`/`array_agg` take a filter as well; `string_agg` is available on PostgreSQL, SQL Server
2017+ and ClickHouse (as `arrayStringConcat(groupArray(x), delimiter)`) and is evaluated in process
by the in-memory provider, while `array_agg` is
PostgreSQL-only (SQL Server has no array type). Both results are array columns, materialised by the
row reader as a CLR `T[]`. ClickHouse additionally exposes its native array-returning aggregates
`group_array`/`group_uniq_array` (`groupArray`/`groupUniqArray`).
See [Scalar functions](../scalar-functions/05-aggregates.md#aggregate-filter) for the full surface.

## Provider differences

| Provider | `count_big` | Aggregate names | Integer `AVG` | `var` / `varp` |
|---|---|---|---|---|
| SQLite | emits `count(*)` (already 64-bit) | kept as written; `stdev`/`var` come from the custom aggregates registered by the provider | fractional (5.5 stays 5.5) | supported through those custom aggregates |
| libSQL | emits `count(*)` (already 64-bit) | kept as written; `stdev`/`var` are not registered by the provider | fractional (5.5 stays 5.5) | not supported (no custom aggregates are registered) |
| SQL Server | emits `count_big(...)` | kept as written; `stdev`/`var` are native | fractional; the argument is widened (`avg(cast(id as float))`) | native |
| PostgreSQL | emits `count(*)` (already 64-bit) | `stdev` → `stddev`, `stdevp` → `stddev_pop`, `var` → `variance`, `varp` → `var_pop` | fractional | native |
| MySQL | emits `count(*)` (already 64-bit) | `stdev` → `stddev_samp`, `stdevp` → `stddev_pop`, `var` → `var_samp`, `varp` → `var_pop` | fractional | native (`var_samp` / `var_pop`) |
| MariaDB | emits `count(*)` (already 64-bit) | same mapping as MySQL (`stddev_samp` / `stddev_pop` / `var_samp` / `var_pop`) | fractional | native (`var_samp` / `var_pop`) |
| ClickHouse | casts `count`/`count_distinct` (and the filtered `countIf`) to `toInt32(...)` and `count_big`/`count_big_distinct` to `toInt64(...)` (native `UInt64` is not materialisable) | `stdev` → `stddevSamp`, `stdevp` → `stddevPop`, `var` → `varSamp`, `varp` → `varPop`, `covar_*` → `covarPop`/`covarSamp`, `bit_*` → `groupBit*`, an aggregate filter → the `<fn>If` combinator (`sumIf`, `countIf`) | fractional | `varSamp` / `varPop` |
| In-memory | not covered by the in-memory test suite | not covered | fractional (`double?` for integral inputs) | not covered |

Group ordering is not defined by SQL; assert by group key, not by position. PostgreSQL and SQLite
differ on `NULL` ordering (PostgreSQL first, SQLite last).

`GROUP BY ROLLUP (...)`/`CUBE (...)` is emitted in the ANSI form by SQL Server, PostgreSQL and SQLite,
and as the trailing `... WITH ROLLUP`/`WITH CUBE` by MySQL/MariaDB and ClickHouse. MySQL/MariaDB have
no `CUBE`, so [`GroupByCube`](xref:NextORM.Core.EntityBuilder`1.GroupByCube``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) throws there; the in-memory provider rejects both modifiers.
`GROUP BY GROUPING SETS (...)` is available on SQL Server, PostgreSQL, SQLite and ClickHouse, but not on
MySQL/MariaDB or the in-memory provider. `WITH TOTALS` is ClickHouse-only; the in-memory provider rejects
it as well as `ROLLUP`/`CUBE`.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`PEX-001`](../features/index.md#pex-001) | `SelectGroup` by property with `count()` |
| [`PEX-002`](../features/index.md#pex-002) | `SelectGroupHaving` with a count comparison |
| [`QCC-011`](../features/index.md#qcc-011) | Group by a field and count rows in each group |
| [`QFN-001`](../features/index.md#qfn-001) | `SqlFunctions.Sql.count()` without `GroupBy` or pagination |
| [`QFN-002`](../features/index.md#qfn-002) | `SqlFunctions.Sql.avg(x)` on a numeric field |
| [`QFN-003`](../features/index.md#qfn-003) | Standard deviation with `SqlFunctions.Sql.stdev(x)` |
| [`QFN-004`](../features/index.md#qfn-004) | Variance with `SqlFunctions.Sql.var(x)` |

## See also

- [Sorting and paging](06-sorting-and-paging.md) - [`OrderBy`](xref:NextORM.Core.EntityBuilder`1.OrderBy(System.Int32)) by expression or ordinal.
- [Joins](04-joins.md) - aggregate over a joined projection.
- [SELECT DISTINCT](09-distinct.md) - `DISTINCT` and PostgreSQL `DISTINCT ON`.
- [Querying and projections](../engine/index.md)

---

Source: `tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.GroupBy.cs:9`,
`tests/nextorm.integration.tests/CommonTestSuite/Functions/CommonTestSuite.Aggregates.cs:9`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:185`,
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:240`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:181`,
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.SelectWhereExtrema.cs:41`,
`tests/nextorm.sqlite.tests/SqlGeneration/Sources/T302ExtremeRowAllSqlGenerationTests.cs:27`,
`tests/nextorm.integration.tests/ClickHouse/Integration/ClickHouseIntegrationTests.cs:1353`.
