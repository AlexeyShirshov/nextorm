# Extensions package (`nextorm.extensions`)

> `nextorm.extensions` is a separate package with two families of query-component operators: extreme-row selection (`SelectWhereMin` / `SelectWhereMax`) and grouping inferred from a projection (`SelectGroup` / `SelectGroupHaving`). Both use the public query-component layer.

**Prerequisites:** [Grouping and aggregates](../guide/05-grouping-and-aggregates.md) (including [keeping the extreme row](../guide/05-grouping-and-aggregates.md#keeping-the-extreme-row-selectwheremax--selectwheremin)) · [Extensibility: custom SQL dialects and renderers](extensibility.md) · [API quick reference](api-reference.md)

## Overview

`nextorm.extensions` is its own NuGet package. It references `nextorm.core` only: no provider package, no `InternalsVisibleTo`, no raw SQL and no global handler registration. Everything it does goes through the public query-component surface ([`IQueryComponent`](xref:NextORM.Core.IQueryComponent) and [`EntityBuilder<TEntity>.WithComponent`](xref:NextORM.Core.EntityBuilder`1.WithComponent(NextORM.Core.IQueryComponent))).

It exposes two families of ordinary extension methods on an entity builder, plus the component wiring they attach: the extreme-row filters `SelectWhereMin` / `SelectWhereMax`, and the inferred-grouping projections `SelectGroup` / `SelectGroupHaving`. The extreme-row pair is a **row filter, not an aggregate**: a surviving row keeps every column. The grouping pair is the opposite shape — an aggregate projection whose `GROUP BY` keys are inferred from the projection itself, so no explicit `GroupBy` call is needed.

## Install

```sh
dotnet add package nextorm.extensions
```

The package pulls in `nextorm.core`. Install your provider package, such as `nextorm.sqlite` or
`nextorm.postgres`. The extreme-row operators require a SQL provider. `SelectGroup` and
`SelectGroupHaving` work with SQL providers and over OData, where the inferred keys lower to the
same `$apply` groupby/aggregate pipeline as explicit `GroupBy`; for Valkey Search, see the
[grouping limits](#validation-and-rejection-boundaries).

## Extreme-row selection (`SelectWhereMin` / `SelectWhereMax`)

### Migrate from the built-in operators

If your SQL queries use the removed `SelectWhereMinOld` or `SelectWhereMaxOld` methods,
install `nextorm.extensions`, add `using NextORM.Extensions;`, and switch to `SelectWhereMin`
or `SelectWhereMax`. These methods don't support the in-memory provider. The built-in
operators' `IExtremeRowRenderer` hook and the corresponding dialect capability were also removed.

### API

All four overloads live in `NextORM.Extensions.ExtremeRowExtensions`:

| Overload | Returns | Purpose |
|---|---|---|
| `SelectWhereMin(source, valueSelector, ties = One, groupBy = null)` | `EntityBuilder<TEntity>` | Keep the row(s) with the smallest value; continue building the query. |
| `SelectWhereMax(source, valueSelector, ties = One, groupBy = null)` | `EntityBuilder<TEntity>` | Keep the row(s) with the greatest value; continue building the query. |
| `SelectWhereMin(source, valueSelector, projection, ties = One, groupBy = null)` | `QueryCommand<TResult>` | Same selection, with the projection applied to each surviving row. |
| `SelectWhereMax(source, valueSelector, projection, ties = One, groupBy = null)` | `QueryCommand<TResult>` | Same selection, with the projection applied to each surviving row. |

```csharp
using System.Linq.Expressions;
using NextORM.Core;

namespace NextORM.Extensions;

public static class ExtremeRowExtensions
{
    public static EntityBuilder<TEntity> SelectWhereMin<TEntity, TValue>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TValue>> valueSelector,
        ExtremeRowTies ties = ExtremeRowTies.One,
        Expression<Func<TEntity, object?>>? groupBy = null);

    public static EntityBuilder<TEntity> SelectWhereMax<TEntity, TValue>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TValue>> valueSelector,
        ExtremeRowTies ties = ExtremeRowTies.One,
        Expression<Func<TEntity, object?>>? groupBy = null);

    public static QueryCommand<TResult> SelectWhereMin<TEntity, TValue, TResult>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TValue>> valueSelector,
        Expression<Func<TEntity, TResult>> projection,
        ExtremeRowTies ties = ExtremeRowTies.One,
        Expression<Func<TEntity, object?>>? groupBy = null);

    public static QueryCommand<TResult> SelectWhereMax<TEntity, TValue, TResult>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TValue>> valueSelector,
        Expression<Func<TEntity, TResult>> projection,
        ExtremeRowTies ties = ExtremeRowTies.One,
        Expression<Func<TEntity, object?>>? groupBy = null);
}
```

The whole-entity overloads return the builder, so `.Select(...)`, `.Distinct()` and an outer `.OrderBy(...)` can follow. The projection overloads return a typed command whose terminal methods (`ToList`, `First`, …) execute it.

### One versus `All`

[`ExtremeRowTies`](xref:NextORM.Core.ExtremeRowTies) controls ties and is passed straight through:

- [`ExtremeRowTies.One`](xref:NextORM.Core.ExtremeRowTies.One) (the default) keeps exactly **one** row per partition — one row globally, or one row per group. Which row wins a tie is unspecified; there is no tie-break API.
- [`ExtremeRowTies.All`](xref:NextORM.Core.ExtremeRowTies.All) keeps **every** row tied on the extreme value — all of them globally, or all of them per group.

Ties are decided by the selector only: `All` returns the complete tied set, `One` returns one arbitrary member of it.

### Grouping and composite keys

Without `groupBy` the extremum is taken over the whole source. With `groupBy` the extreme row(s) are selected within each distinct group; a `null` group key is a group of its own.

A composite extreme key is written as an anonymous type (or a value tuple) and is compared **lexicographically**, component by component: `(9, 2)` beats `(8, 100)`. A composite group key partitions on the tuple as a whole. The same decomposition works for both tie policies:

```csharp
// One row per (TeamId, Season) with the greatest (Score, Assists).
var best = dataContext.From<Player>()
    .SelectWhereMax(p => new { p.Score, p.Assists }, ExtremeRowTies.One, p => new { p.TeamId, p.Season })
    .ToList();
```

### NULL behaviour

The operators handle `null` as follows:

- a row whose extreme-key component is `null` never wins the extremum and never appears in the result;
- a group whose key values are all `null` yields no rows at all, and the global form returns nothing when every value is `null`;
- nullable **group** keys are preserved; a `null` group key forms its own group. An `All` selection over a nullable group key uses a partitioned rank window instead of the aggregate-and-join shape, so no null-safe join predicate is needed and those rows are kept on every provider, including ClickHouse. A floating-point value key keeps the same partitioned rank window, because ClickHouse's aggregate and ordering disagree about `NaN`;
- nullable payload columns are preserved unchanged.

### Projections, ordering and composition

- **Input `Where`** applied before the operator is kept and combined with the selection (captured and positional parameters included).
- **Projections** — entity rows, scalar, DTO or anonymous type — work both through the projection overloads and through a `.Select(...)` after the whole-entity overloads; the projection shapes the result only and never participates in winner selection.
- **Outer ordering** — `.OrderBy(...)` / `.ThenBy(...)` sorts the surviving rows; it never participates in winner selection.
- **`Distinct`** — duplicates of the projected tuple are removed by the shared builder after the reshape.
- **Multiple components** — an independent component (for example an additional filter) composes. The extreme-row operator occupies one stable slot: a second `SelectWhereMin`/`SelectWhereMax` on the same builder **replaces** it in place (`Min → Max`, `Max → Min`, no nesting), and a foreign component claiming the same exclusive reshape slot is rejected during preparation.
- **Hidden column names** — the component's internal helper column is a private alias (`__nextorm_ext_rn` and suffixes), chosen so it cannot collide with a user column of the same name (`rn`, `rank`, …). The alias never leaks into the result.

### Rejection boundaries

The component rejects the following shapes during query preparation or SQL generation:

| Rejected | Notes |
|---|---|
| paging (`Skip` / `Take` / `Page` / `Limit`) | The reshape wraps the source in a derived table; paging is rejected. |
| joins, `GroupBy`, `Having`, named windows, window functions in the select list | The component ranks source rows itself. |
| CTEs, set operations (`Union` / `Concat` / `Intersect` / `Except`) | Not expressible over the reshape. |
| `DistinctOn`, `LimitBy`, `ArrayJoin`, `PreWhere` | Provider row-shaping modifiers. |
| `TABLESAMPLE`, `FOR SYSTEM_TIME`, row locking, query/table/index/tables-in-scope hints | Statement-level modifiers. |
| `FINAL`, `SAMPLE`, `SETTINGS`, `FOR JSON` / `FOR XML` | Row/statement modifiers. |
| aggregates (`min`, `max`, `sum`, `avg`, `count`, …) in the select list | The hidden rank column would be aggregated over reshaped rows; rejected explicitly. |
| the in-memory provider | `NotSupportedException`; use a SQL provider. |

The whole-entity overloads require a **mapped entity source**, such as `From<TEntity>()`.

### Plan caching

The component builds SQL on a cache miss and reuses the prepared plan on a cache hit.

## Inferred grouping (`SelectGroup` / `SelectGroupHaving`)

`SelectGroup` and `SelectGroupHaving` ship in the same package. Like `Select`, they take a projection lambda, but infer the grouping keys from it instead of requiring an explicit `GroupBy`: every aggregate-free expression that depends on the current row becomes a key, and aggregate calls fold each group.

The projection keeps its exact shape. The operator does not group on the client, create a dynamic type, or use reflection emit to merge a flat result type. See [Grouping and aggregates](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) for the inference rules and a worked quarterly example.

### API

Both methods live in `NextORM.Extensions.SelectGroupExtensions`:

| Method | Returns | Purpose |
|---|---|---|
| `SelectGroup(source, projection)` | `QueryCommand<TResult>` | Infer the grouping keys from `projection` and project each group. |
| `SelectGroupHaving(source, projection, condition)` | `QueryCommand<TResult>` | Same inference, with `condition` AND-ed into the effective `HAVING`. |

```csharp
using System.Linq.Expressions;
using NextORM.Core;

namespace NextORM.Extensions;

public static class SelectGroupExtensions
{
    public static QueryCommand<TResult> SelectGroup<TEntity, TResult>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TResult>> projection);

    public static QueryCommand<TResult> SelectGroupHaving<TEntity, TResult>(
        this EntityBuilder<TEntity> source,
        Expression<Func<TEntity, TResult>> projection,
        Expression<Func<TResult, bool>> condition);
}
```

Both return a typed command whose terminal methods (`ToList`, `First`, …) execute it, so `Where`, `Having` and an outer `OrderBy` composed before the terminal call still apply. The projection is typed on the source entity: name both generic arguments (`.SelectGroup<TEntity, TResult>(...)`) or omit them.

### The three outcomes

| Projection | SQL | Result |
|---|---|---|
| keys and aggregates | `GROUP BY` the inferred keys | one row per distinct key combination |
| aggregates only, no keys | a global aggregation, no `GROUP BY` | exactly one row, with the provider's empty-input behaviour for `count`, `sum` and `NULL` |
| no keys, no aggregates | `DISTINCT`-like | each distinct value once; an empty source returns zero rows |

`SelectGroupHaving(projection, condition)` uses the same inference and ANDs `condition` into the effective `HAVING`. The `condition` parameter is typed on the projection result (`TResult`), not on the source entity. Before validation, nextorm rebinds each result member to the projection expression that produces it. For example, `r => r.Rows > 1` becomes the same `HAVING` as the underlying `count(...) > 1`; with a scalar projection, the condition parameter is the projected value (`f => f > 5`).

Keys are inferred **only** from `projection`; an existing source `Having` is AND-ed with `condition` before validation. If the projection does not bind a referenced member, or the condition uses the result as a whole, nextorm throws `QueryPreparationException` before producing SQL.

### Validation and rejection boundaries

`Having` and an expression `OrderBy` are validated against the inferred keys: every row expression they mention must be covered by an inferred key, be an aggregate, or be a captured/constant value. An uncovered row member throws `QueryPreparationException` before the command reaches the database — the grouping is never widened silently and functional dependencies are not inferred. `Where` stays a pre-group filter and takes no part in inference.

These shapes are rejected with `QueryPreparationException`:

| Rejected | Notes |
|---|---|
| an existing explicit `GroupBy`, `GroupByRollup`, `GroupByCube`, `GroupByGroupingSets`, `WithTotals` | The two grouping mechanisms are never merged or overridden. |
| window functions in the projection, `Having` or an expression `OrderBy` | Not expressible inside an inferred grouping. |
| scalar or correlated subqueries in those expressions | Includes aggregate arguments and `FILTER` predicates; a subquery in `Where` stays supported. |
| the in-memory provider | `NotSupportedException`; inferred grouping needs a real database. |

For Valkey Search, use a mapped scalar `NUMERIC` or single-valued `TAG` field as the key and
`SqlFunctions.Sql.count()` as the aggregate. A comparison of the count in `SelectGroupHaving`
has the same limits as [an explicit `Having` clause](../connecting-providers/valkey.md#query-and-consistency-limits).

Over OData, the inferred keys are sent to the service as `$apply` `groupby((...),aggregate(...))`
(the same pipeline as explicit `GroupBy`), and a `SelectGroupHaving` condition becomes a `filter(...)`
after the groupby. Only mapped scalar keys and the aggregates the OData translator supports
(`count`, `sum`, `avg`, `min`, `max`, `count_distinct`) can be sent; a non-mapped key, an unsupported
aggregate, an invalid condition, or the constant (DISTINCT-like) projection is rejected before any
request is sent, and grouping is never evaluated on the client.

### Relation to explicit `GroupBy`

`GroupBy(...).Select(...)` with the same keys and aggregates produces the same SQL and the same rows; the difference is only who writes the key list. The operator is an ordinary query component on the public [`IQueryComponent`](xref:NextORM.Core.IQueryComponent) contract, which is exactly what lets a third-party package add its own structural operator without a core change — see [Extensibility](extensibility.md#extending-query-construction-with-query-components).

## Complete example

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Extensions;
using NextORM.Sqlite;

[SqlTable("players")]
public sealed class Player
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("team_id")]
    public int TeamId { get; set; }

    [Column("season")]
    public int Season { get; set; }

    [Column("score")]
    public int Score { get; set; }

    [Column("assists")]
    public int? Assists { get; set; }
}

using var db = new SqliteDataContext("Data Source=app.db", new DataContextBuilder());

// Whole-entity rows: global top scorer (one row; ties resolved by the provider).
var top = db.From<Player>()
    .Where(p => p.Season == 2026)
    .SelectWhereMax(p => p.Score)
    .OrderByDescending(p => p.Score)
    .ToList();

// Projection overload: every row tied on the best (Score, Assists) in each (TeamId, Season),
// projected to the columns the caller needs.
var captains = db.From<Player>()
    .SelectWhereMax(
        p => new { p.Score, p.Assists },
        p => new { p.Id, p.TeamId, p.Season, p.Score },
        ExtremeRowTies.All,
        p => new { p.TeamId, p.Season })
    .OrderBy(p => p.TeamId)
    .ThenBy(p => p.Season)
    .ToList();

// The whole-entity builder form composes with the rest of the fluent API.
var ids = db.From<Player>()
    .SelectWhereMin(p => p.Score)
    .Select(p => p.Id)
    .Distinct()
    .ToList();

// Inferred grouping: no explicit GroupBy - the row-dependent parts of the projection become keys
// and the aggregate calls fold each group.
var byTeam = db.From<Player>()
    .Where(p => p.Season == 2026)
    .SelectGroup(p => new { p.TeamId, TotalScore = SqlFunctions.Sql.sum(p.Score) })
    .ToList();
```

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`PEX-003`](../features/index.md#pex-003) | `SelectWhereMin` / `SelectWhereMax` for a single key |

## See also

- [Keeping the extreme row (`SelectWhereMax` / `SelectWhereMin`)](../guide/05-grouping-and-aggregates.md#keeping-the-extreme-row-selectwheremax--selectwheremin) — the shared result contract
- [Grouping and aggregates](../guide/05-grouping-and-aggregates.md) — the inference rules behind `SelectGroup` / `SelectGroupHaving`
- [Extensibility: custom SQL dialects and renderers](extensibility.md)
- [API quick reference](api-reference.md)
