# Set operations

> Combine two query results, choosing whether to remove duplicates, keep only shared rows, or exclude rows found on the right.

**Prerequisites:** [Querying and projections](../engine/index.md) · [Subqueries](07-subqueries.md) · [SELECT DISTINCT](09-distinct.md)

## Overview

Every [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1) exposes six methods that combine its
result with another command and return a new command. Choose an operation by the result you need:

* Use `Union` to combine both results and remove duplicates; use `UnionAll` to keep duplicates.
* Use `Intersect` to keep rows present on both sides; use `Except` to keep rows found only on the left.
* Add `All` to `Intersect` or `Except` when you need to preserve duplicate counts.

| Method | SQL keyword | Keeps duplicates | Right side by selector |
|---|---|---|---|
| `Union(query)` / `Union<TEntity>(selector)` | `union` | no | `Union<TEntity>(selector)` |
| `UnionAll(query)` / `UnionAll<TEntity>(selector)` | `union all` | yes | `UnionAll<TEntity>(selector)` |
| `Intersect(query)` / `Intersect<TEntity>(selector)` | `intersect` | no | `Intersect<TEntity>(selector)` |
| `IntersectAll(query)` / `IntersectAll<TEntity>(selector)` | `intersect all` | yes | `IntersectAll<TEntity>(selector)` |
| `Except(query)` / `Except<TEntity>(selector)` | `except` | no | `Except<TEntity>(selector)` |
| `ExceptAll(query)` / `ExceptAll<TEntity>(selector)` | `except all` | yes | `ExceptAll<TEntity>(selector)` |

The right-hand command may project a different element type if the two result shapes line up. For
example, `SimpleEntity.Select(it => it.Id).Union(ComplexEntity.Select(it => (int)it.Id))` combines
the two ID projections.

The selector overloads (`Union<TEntity>(selector)` and friends) project the right-side `TEntity` to the
left-side `TResult`. Use the explicit `Union<T>(QueryCommand<T>)` overload when the right side needs a
different CLR type.

The result is itself a [`QueryCommand`](xref:NextORM.Core.QueryCommand), so it can be executed through `From(result)` or have another
set operation chained onto it. **Chaining applies left to right**: each new operation combines the
accumulated left side with the next command, and standard operator precedence applies within the
chain (`(A except B) intersect C`, not `A except (B intersect C)`).

The same six operations are also available directly on an
[`EntityBuilder<T>`](xref:NextORM.Core.EntityBuilder`1): `builder.Union(otherBuilder)` (or a
`QueryCommand` right side) returns a builder over the combined command, so terminals such as
`Count()`/`ToList()` work without an explicit `From(result)` wrap. This includes untyped sources —
`session.From("t").Union(session.From("t"))` composes two named-table sources, rendered as
`select * union select *`.

Support depends on the operation and server version. See [Provider differences](#provider-differences).

## Union and UnionAll

```csharp
var distinct = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Union(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var all = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .UnionAll(dataSession.From<ISimpleEntity>().Select(it => it.Id));
```

```sql
select id
 from simple_entity
 union 
select id
 from simple_entity
```

```sql
select id
 from simple_entity
 union all 
select id
 from simple_entity
```

The two sides may also be different entities as long as the element types line up. In the
integration suite `SimpleEntity` (ids `1..10`) is unioned with `ComplexEntity` (ids `1..3`) cast to
`int`, so the deduplicated union has 10 rows and the [`UnionAll`](xref:NextORM.Core.QueryCommand`1.UnionAll``1(NextORM.Core.QueryCommand{``0})) of the same pair has 13:

```csharp
var distinctCount = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => it.Id)
        .Union<IComplexEntity>(it => (int)it.Id)).Count(); // 10

var allCount = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => it.Id)
        .UnionAll<IComplexEntity>(it => (int)it.Id)).Count(); // 13
```

## Intersect and Except

Use `Intersect` to return values present on both sides. Use `Except` to return values present only on
the left.

```csharp
var common = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Intersect(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var onlyLeft = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Except(dataSession.From<ISimpleEntity>().Select(it => it.Id));
```

```sql
select id
 from simple_entity
 intersect 
select id
 from simple_entity
```

```sql
select id
 from simple_entity
 except 
select id
 from simple_entity
```

Cross-entity: because `simple_entity` holds ids `1..10` and `complex_entity` holds `1..3`,
`INTERSECT` keeps `1, 2, 3` and `EXCEPT` leaves `4..10`.

## Chaining is left to right

```csharp
// (simple EXCEPT complex) INTERSECT simple = {4..10} INTERSECT {1..10} = {4..10}.
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .Except(dataSession.From<IComplexEntity>().Select(it => (int)it.Id))
    .Intersect(dataSession.From<ISimpleEntity>().Select(it => it.Id));

var count = dataSession.From(cmd).Count(); // 7
```

## IntersectAll and ExceptAll

The `All` variants preserve duplicate counts. PostgreSQL, MariaDB (10.4+), and ClickHouse
execute `INTERSECT ALL` and `EXCEPT ALL` in SQL. The in-memory provider evaluates
both operations over buffered sources.

```csharp
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .IntersectAll(dataSession.From<IComplexEntity>().Select(it => (int)it.Id));

dataSession.From(cmd).Count();
```

```sql
-- PostgreSQL
select id
 from simple_entity
 intersect all 
select id
 from simple_entity
```

```csharp
var cmd = dataSession.From<ISimpleEntity>().Select(it => it.Id)
    .ExceptAll(dataSession.From<IComplexEntity>().Select(it => (int)it.Id));

dataSession.From(cmd).Count();
```

When the dialect does not support the operation, preparing the command throws
`NotSupportedException` with the operation name in the message (`"The IntersectAll set operation is
not supported by this SQL dialect"`).

## Keyed set operations (`UnionBy` / `IntersectBy` / `ExceptBy`)

The keyed variants compare rows by a key selector instead of by the whole row. They are engine
operations on `QueryCommand` and on `EntityBuilder<T>`, and `Queryable.UnionBy` / `IntersectBy` /
`ExceptBy` map onto them:

```csharp
var cmd = dataSession.From<IComplexEntity>()
    .UnionBy(dataSession.From<IComplexEntity>().Where(it => it.Id >= 2), it => it.Int);
```

* `UnionBy(other, keySelector)` keeps one row per key; the first occurrence wins, with the left
  side before the right side, so the retained payload comes from the first row with that key.
* `IntersectBy(otherKeys, keySelector)` keeps the first-occurrence left rows whose key appears
  among the right-side keys.
* `ExceptBy(otherKeys, keySelector)` keeps the first-occurrence left rows whose key does not
  appear among the right-side keys.

Two `null` keys form one key: they deduplicate against each other in `UnionBy`, match in
`IntersectBy`, and are excluded by a `null` key on the right in `ExceptBy`. Results have no
guaranteed presentation order unless you add `OrderBy` (or page) after the keyed operation.
A keyed operation must be the last set operation in its chain — wrap the result with `From(...)`
before applying another set operation — and both operands must project named columns. Shapes
that cannot be rendered (for example wildcard operands or a further set operation chained
directly onto a keyed result) throw `NotSupportedException` with a reason instead of falling
back to whole-row semantics. The LINQ comparer overloads
(`UnionBy(..., comparer)` and friends) likewise throw `NotSupportedException` with a reason.

## Querying a set-operation result

A set operation returns a command, so you query it through [`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)):

```csharp
var cmd = dataSession.From<IComplexEntity>().Select(it => it.Int)
    .Distinct()
    .Union(dataSession.From<IComplexEntity>().Select(it => it.Int));

var count = dataSession.From(cmd).Count(); // 2
```

An entity-typed result can be projected the same way:

```csharp
var count = dataSession.From(
    dataSession.From<ISimpleEntity>().Select(it => new { it.Id })
        .Union(dataSession.From<IComplexEntity>().Select(it => new { it.Id })))
    .Count();
```

### Reading one scalar column directly

When both sides project a single scalar column, `From(cmd)` materialises the rows directly instead of
returning objects, and `UnionAll` keeps duplicates:

```csharp
var left = dataSession.From<ISimpleEntity>().Where(it => it.Id <= 2).Select(it => it.Id);
var right = dataSession.From<ISimpleEntity>().Where(it => it.Id >= 2 && it.Id <= 3).Select(it => it.Id);

var rows = dataSession.From(left.UnionAll(right)).ToList(); // 1, 2, 2, 3
```

This result is the same whether the type's process-wide select-list cache is cold or has already been
populated by an earlier scalar read: the derived read builds its own one-column shape and does not
reuse or overwrite that cache entry. A derived source with more than one column still
needs an explicit outer `Select` (see [Subqueries](07-subqueries.md#subquery-as-a-from-source)).

## Provider differences

This table covers the features described in this guide. Follow a code to its catalog entry. **✓** means the provider supports the listed form; **—** means it isn't available.

| Provider | `Union` ([`QCC-014`](../features/index.md#qcc-014))<br>`UnionAll` ([`QCC-019`](../features/index.md#qcc-019)) | `Intersect` ([`QCC-020`](../features/index.md#qcc-020))<br>`Except` ([`QCC-021`](../features/index.md#qcc-021)) | `IntersectAll` / `ExceptAll` ([`QCC-015`](../features/index.md#qcc-015)) | `UnionBy` ([`QCC-022`](../features/index.md#qcc-022))<br>`IntersectBy` ([`QCC-023`](../features/index.md#qcc-023))<br>`ExceptBy` ([`QCC-024`](../features/index.md#qcc-024)) |
| --- | :---: | :---: | :---: | :---: |
| [SQLite](../connecting-providers/sqlite.md#supported-features) | ✓ | ✓ | — | ✓ |
| [libSQL](../connecting-providers/libsql.md#supported-features) | ✓ | ✓ | — | ✓ |
| [PostgreSQL](../connecting-providers/postgres.md#supported-features) | ✓ | ✓ | ✓ | ✓ |
| [SQL Server](../connecting-providers/sqlserver.md#supported-features) | ✓ | ✓ | — | ✓ |
| [MySQL](../connecting-providers/mysql.md#supported-features) | ✓ | ✓ | — | ✓ |
| [MariaDB](../connecting-providers/mariadb.md#supported-features) | ✓ | ✓ | ✓ | ✓ |
| [ClickHouse](../connecting-providers/clickhouse.md#supported-features) | ✓ | ✓ | ✓ | ✓ |
| [MongoDB](../connecting-providers/mongodb.md#supported-features) | — | — | — | — |
| [Valkey Search](../connecting-providers/valkey.md#supported-features) | — | — | — | — |
| [OData](../connecting-providers/odata.md#supported-features) | — | — | — | — |
| [CSV/XLSX](../connecting-providers/file.md#supported-features) | — | — | — | — |
| [In-memory](../connecting-providers/in-memory.md#supported-features) | ✓ | ✓ | ✓ | ✓ |

Support depends on the server version and query shape:

- `Intersect` and `Except` on MySQL require version 8.0.31 or later. NextORM rejects `IntersectAll` and `ExceptAll` on this provider.
- `Intersect`, `Except`, and their `All` forms on MariaDB require version 10.4 or later.
- In-memory evaluates set operations over buffered sources. Whole-row operations require both sides to have the same result type.

See the [feature matrix](../features/feature-matrix.md#qcc-014) to compare other query operations.

## See also

- [SELECT DISTINCT](09-distinct.md) - [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) and set operations interact.
- [Subqueries](07-subqueries.md) - a set-operation command can be used as a `FROM` source.
- [Querying and projections](../engine/index.md)

---

Source: `tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.SetOperations.cs:8`,
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:743,761`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:49,69,89`,
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:62,102`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:48,88`.
