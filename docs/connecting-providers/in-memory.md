# In-memory provider

> [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) runs queries against in-process CLR collections; use it for unit tests and query-shape/plan-cache tests where starting a database is unnecessary.

**Prerequisites:** [Provider overview](overview.md) · [Dependency injection](../getting-started/04-dependency-injection.md)

## Registration and usage

With dependency injection:

```csharp
using NextORM.Core;

services.AddNextOrmSession<InMemoryDataSession>();
```

Or register the provider on a `DataSessionBuilder` (`DCX-003-MEM`):

```csharp
using NextORM.Core;

var builder = new DataSessionBuilder().UseInMemoryContext();
using var session = (InMemoryDataSession)builder.CreateDataSession();
```

Direct construction with `new InMemoryDataSession()` remains available and unchanged.

Builder options for the in-memory session:

| Option | Behavior |
| --- | --- |
| Logger factory (`UseLoggerFactory`), sensitive-data logging (`LogSensitiveData`), query cache (`UseQueryCache`) | **Applied** — snapshotted onto the created session. |
| Interceptors and entity access policies (`AddInterceptor`, `AddPreparationInterceptor`, `AddEntityAccessPolicy`) | **Refused** — creation throws `InvalidOperationException`; the in-memory session evaluates expression trees in process and exposes no command or connection lifecycle to intercept. |
| Command timeout (`UseCommandTimeout`) | **Refused** — there is no command to time out. |
| Naming convention, identifier quoting, SQL keyword case, multiline batch SQL (`UseNamingConvention`, `UseQuotedIdentifiers`, `UseKeywordCase`, `UseMultilineBatchSql`) | **Refused** — no SQL is rendered; data is keyed by CLR entity type. |
| Non-default eager-load mode, custom metadata/variant providers, routing topologies, sharding | **Refused** — not supported by this session. |

No configured option is silently ignored: a refused option fails session creation and names the
option. Options left at their defaults never block registration.

To run a query, attach data to an in-memory session:

```csharp
using NextORM.Core;

using var session = new InMemoryDataSession();
session.From<SimpleEntity>().WithData(new[]
{
    new SimpleEntity { Id = 1 },
    new SimpleEntity { Id = 2 },
});

var ids = session.From<SimpleEntity>()
    .Where(it => it.Id == 1)
    .Select(it => new { it.Id })
    .SingleOrDefault();

// ids.Id == 1
```

## Overview

The in-memory provider is built into `nextorm` (no extra package) and lives in
`src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs`. The public type is [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession), which
implements [`IDataSession`](xref:NextORM.Core.IDataSession) directly — it has no dialect, no connection and no SQL, and evaluates the
query expression tree over the data you attach to it.

Unlike the SQL providers, [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) requires no connection string. Query metadata and select
lists are shared process-wide with the SQL providers through [`DataSessionCache`](xref:NextORM.Core.DataSessionCache), while compiled
delegates are per-instance (they capture the session they were compiled for).

Use it when you want:

- unit tests for application code that depends on [`IDataSession`](xref:NextORM.Core.IDataSession);
- fast tests of query shape, projection and join behaviour without a container or file;
- tests of the implicit plan cache ([`QueryPlanEqualityComparer`](xref:NextORM.Core.QueryPlanEqualityComparer), [`GetCacheVersion`](xref:NextORM.Core.QueryPlan.GetCacheVersion)).

It is not a SQL engine: it does not validate that a query would run on a real provider, and several
features are deliberately unsupported (see below).

[`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) and [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0})) (`src/nextorm.core/Builders/InMemoryCommandBuilder.cs`) attach a
collection to the session's `Data` dictionary keyed by entity type; [`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) takes an `IEnumerable<T>`
and [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0})) an `IAsyncEnumerable<T>`. Both are no-ops for other providers.

```csharp
session.From<SimpleEntity>().WithAsyncData(GetRows());

static async IAsyncEnumerable<SimpleEntity> GetRows()
{
    yield return new SimpleEntity { Id = 1 };
    await Task.Delay(0);
    yield return new SimpleEntity { Id = 2 };
}
```

## Supported feature subset

Covered by `InMemoryTests` and `InMemoryJoinTests`:

| Feature | Evidence |
|---|---|
| Projection: anonymous, primitive/scalar, `Tuple` | `InMemoryTests.SelectPrimitive_ShouldReturnData`, `TestTuples` |
| [`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})), including `==` on nullable and captured values | `InMemoryTests.TestWhere`, `Contains_ShouldFilterData` |
| Subquery used as a `FROM` source (`session.From(subQuery)`) | `InMemoryTests.TestWhere_Subquery` |
| Buffered and async sources ([`WithData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEnumerable{``0})) / [`WithAsyncData`](xref:NextORM.Core.InMemoryCommandBuilderExtensions.WithAsyncData``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IAsyncEnumerable{``0}))) | `InMemoryTests.TestAsync` |
| Streaming with [`Pipeline`](xref:NextORM.Core.QueryCommand`1.Pipeline(System.Object[])), observing cancellation | `InMemoryTests.TestFetch`, `TestFetch_PipelineStopsOnCancellation` |
| [`Limit`](xref:NextORM.Core.Paging.Limit) / [`Offset`](xref:NextORM.Core.Paging.Offset) / [`First`](xref:NextORM.Core.EntityBuilderExtensions.First``1(NextORM.Core.EntityBuilder{``0})) / [`Single`](xref:NextORM.Core.EntityBuilderExtensions.Single``1(NextORM.Core.EntityBuilder{``0})) and their `OrDefault` forms | `InMemoryTests.Top_ShouldLimitData`, `First_ShouldReturnFirst`, `Single_ShouldReturnSingle` |
| [`OrderBy`](xref:NextORM.Core.EntityBuilder`1.OrderBy(System.Int32)) / [`OrderByDescending`](xref:NextORM.Core.EntityBuilder`1.OrderByDescending(System.Int32)), including async sources | `InMemoryTests.OrderBy_ShouldSortData`, `OrderByOverAsyncSource_ShouldSortData` |
| Materializers [`ToArray`](xref:NextORM.Core.EntityBuilderExtensions.ToArray``1(NextORM.Core.EntityBuilder{``0},System.ReadOnlySpan{System.Object})) / [`ToHashSet`](xref:NextORM.Core.EntityBuilderExtensions.ToHashSet``1(NextORM.Core.EntityBuilder{``0},System.Collections.Generic.IEqualityComparer{``0},System.ReadOnlySpan{System.Object})) / [`ToDictionary`](xref:NextORM.Core.EntityBuilderExtensions.ToDictionary``2(NextORM.Core.EntityBuilder{``0},System.Func{``0,``1},System.Collections.Generic.IEqualityComparer{``1},System.ReadOnlySpan{System.Object})) (and async) | `InMemoryTests.ToArray_ShouldReturnData`, `ToHashSet_ShouldReturnData`, `ToDictionary_ShouldReturnData` |
| [`Any`](xref:NextORM.Core.EntityBuilderExtensions.Any``1(NextORM.Core.EntityBuilder{``0})) and projected `exists` | `InMemoryTests.SelectAny_ShouldReturnData`, [`Any`](xref:NextORM.Core.EntityBuilderExtensions.Any``1(NextORM.Core.EntityBuilder{``0})) |
| [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) over value-equality projections | `InMemoryTests.TestDistinct` |
| Joins: inner, left, right, full, cross, chained to 8 tables | `InMemoryJoinTests.TestJoin`, `TestLeftJoin`, `TestRightJoinChained`, `TestFullJoinChained`, `TestCrossJoin8Tables_ShouldCloneAndMaterializeAtEveryArity` |
| Aggregates [`Count`](xref:NextORM.Core.EntityBuilderExtensions.Count``1(NextORM.Core.EntityBuilder{``0}))/[`Sum`](xref:NextORM.Core.EntityBuilderExtensions.Sum``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Min`](xref:NextORM.Core.EntityBuilderExtensions.Min``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Max`](xref:NextORM.Core.EntityBuilderExtensions.Max``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Avg`](xref:NextORM.Core.EntityBuilderExtensions.Avg``1(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,System.Int32}}))/[`Stdev`](xref:NextORM.Core.EntityBuilderExtensions.Stdev``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}}))/[`Var`](xref:NextORM.Core.EntityBuilderExtensions.Var``2(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{``0,``1}})) (buffered sources) | `InMemoryTests.Count_ShouldReturnRowCount`, `Sum_ShouldReturnSum`, `MinMax_ShouldReturnBounds`, `Avg_ShouldReturnAverage` |
| [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) / [`Having`](xref:NextORM.Core.EntityBuilder`1.Having(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})) with per-group aggregates (buffered sources) | `InMemoryTests.GroupBy_ShouldAggregatePerGroup`, `GroupBy_Having_ShouldFilterGroups`, `GroupBy_Avg_ShouldAggregatePerGroup`, `GroupBy_OrderByColumn_ShouldSortGroups` |
| Set operations `UNION` / `UNION ALL` / `INTERSECT` / `INTERSECT ALL` / `EXCEPT` / `EXCEPT ALL` | `InMemoryTests.Union_ShouldRemoveDuplicates`, `UnionAll_ShouldKeepDuplicates`, `Intersect_ShouldReturnOnlyCommonRows`, `Except_ShouldReturnOnlyLeftRows`, `SetOperations_WhenChained_ShouldApplyLeftToRight` |
| [`Last`](xref:NextORM.Core.EntityBuilderExtensions.Last``1(NextORM.Core.EntityBuilder{``0})) / [`LastOrDefault`](xref:NextORM.Core.EntityBuilderExtensions.LastOrDefault``1(NextORM.Core.EntityBuilder{``0})) over an ordered query (reversed `ORDER BY`) | `InMemoryTests.Last_ShouldReturnLastOrderedRow`, `LastOrDefault_ShouldReturnLastOrderedRow` |
| Buffered subquery source (`session.From(cmd)`) with sync materialization and aggregates | `InMemoryTests.SubquerySource_SyncToList_ShouldReturnRows`, `SubquerySource_Count_ShouldReturnRowCount`, `SetOperation_AsSubquery_Count_ShouldReturnRowCount` |
| [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}})) (flatten, correlated) and [`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})) (grouped inner rows) | `InMemorySelectManyTests.SelectMany_Correlated_ShouldFlattenPerRow`, `GroupJoin_ShouldGroupInnerRows` |

The in-memory provider shares the same `EntityBuilder<T>` fluent API as the SQL providers, so the same query
object works against both — **except** [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}}))/[`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})), which are in-memory only: on a SQL provider
they throw `NotSupportedException` immediately (see [Limitations](../advanced/limitations.md)).

## Aggregate null semantics

For the four variability families the in-memory provider matches the SQL providers: `Stdev` and
`Var` return `null` for zero or one contributing non-null value, `Stdevp` and `Varp` return `null`
for zero and `0.0` for one, and two or more values keep the established formula. An undefined result
is `null`, never a substituted zero, so the same query returns the same shape on both backends.

## LOB streaming

The scalar LOB terminals work on the in-memory provider. [`ToStream`](xref:NextORM.Core.QueryCommandExtensions.ToStream(NextORM.Core.QueryCommand{System.Byte[]},System.ReadOnlySpan{System.Object}))/`ToStreamAsync` return a `MemoryStream` over the single projected `byte[]`, and [`ToTextReader`](xref:NextORM.Core.QueryCommandExtensions.ToTextReader(NextORM.Core.QueryCommand{System.String},System.ReadOnlySpan{System.Object}))/`ToTextReaderAsync` a `StringReader` over the single projected `string`. The projection must be exactly one `byte[]`/`string` column. Only the first row is read; an empty result and a first value that is `NULL` both return `Stream.Null`/`TextReader.Null` (the in-memory scalar API does not distinguish them). The returned object is an ordinary BCL `MemoryStream`/`StringReader` owned by the caller — nothing on the session needs disposing. Because the value is already materialised, there is no O(buffer) benefit in memory. The multi-column [`ToDataReader`](xref:NextORM.Core.QueryCommandExtensions.ToDataReader``1(NextORM.Core.QueryCommand{``0},System.ReadOnlySpan{System.Object})) remains unsupported (`NotSupportedException`: no `DbDataReader`). See [Streaming large objects](../guide/28-large-objects.md).

## Unsupported

The provider fails loudly instead of returning wrong results:

- **Table-valued functions** throw `NotSupportedException` with a message mentioning the in-memory
  provider. A database TVF cannot be evaluated in process.

  ```csharp
  var act = () => session
      .From(() => Tvf.SimpleTvf())
      .Select(it => new { it.Id })
      .ToList();
  // NotSupportedException: "... not supported by the in-memory provider."
  ```

- **[`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) over a reference type without value equality** throws `NotSupportedException` mentioning
  `DISTINCT`: SQL compares by value, which the CLR type cannot reproduce without an
  `Equals`/`GetHashCode` override. Project an anonymous type or a value type, or override equality.

  ```csharp
  session.From<SimpleEntity>().Distinct().ToList();
  // NotSupportedException: "DISTINCT is not supported by the in-memory provider for projection type ..."
  ```

- **Raw SQL** ([`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))) is not supported (`NotSupportedException`).
- **Aggregates or [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) over an `IAsyncEnumerable` source** throw `NotSupportedException`; both are
  computed for buffered `IEnumerable` sources.
- **Filtered aggregates** (`SqlFunctions.Sql.count(e => filter)` and the `(value, filter)` overloads) and
  **grouped ordering by expression** throw `NotSupportedException`; order groups by column index instead.
  The filtered [`string_agg`](../scalar-functions/05-aggregates.md) form is the exception: it is evaluated
  in process, with only the rows passing the predicate contributing.
- **Set operations over an `IAsyncEnumerable` source** throw `NotSupportedException`; operands are
  buffered.
- **[`Last`](xref:NextORM.Core.EntityBuilderExtensions.Last``1(NextORM.Core.EntityBuilder{``0}))/[`LastOrDefault`](xref:NextORM.Core.EntityBuilderExtensions.LastOrDefault``1(NextORM.Core.EntityBuilder{``0})) without `ORDER BY`** throw `InvalidOperationException`: a query without
  ordering has no defined last row.
- **Aggregates over an async subquery source** throw `NotSupportedException`; buffered subquery sources
  are folded.
- **Correlated subqueries** (a subquery referencing the outer row, for example
  `SqlFunctions.Sql.exists(inner.Where(i => i.Id == outer.Id))`) are evaluated once per outer row for
  depth-one correlation: scalar subqueries, aggregate terminals, `EXISTS` and `IN` work in `SELECT`,
  `WHERE` and `ORDER BY` (see [Subqueries](../guide/07-subqueries.md#correlated-scalar-subquery)).
  Correlation depth greater than one, an outer reference inside the inner projection or `ORDER BY`, a
  correlated `GROUP BY`/`HAVING` and an async inner source throw `NotSupportedException`.

## Provider differences

The following table summarizes how this provider differs from SQL providers:

| Aspect | In-memory |
|---|---|
| Package | core `nextorm` |
| Connection | none |
| SQL text | none (expression tree is evaluated in process) |
| Parameter placeholders | not applicable |
| TVF sources | `NotSupportedException` |
| Raw SQL | `NotSupportedException` |
| LOB streaming (`ToStream`/`ToTextReader`) | supported (`MemoryStream`/`StringReader` over the single materialized value; `ToDataReader` remains `NotSupportedException`) |
| [`Distinct`](xref:NextORM.Core.EntityBuilder`1.Distinct) on non-value-equality types | `NotSupportedException` |
| Correlated subqueries | `NotSupportedException` |
| [`SelectMany`](xref:NextORM.Core.EntityBuilder`1.SelectMany``1(System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0}}})) / [`GroupJoin`](xref:NextORM.Core.EntityBuilder`1.GroupJoin``3(NextORM.Core.EntityBuilder{``0},System.Linq.Expressions.Expression{System.Func{`0,``1}},System.Linq.Expressions.Expression{System.Func{``0,``1}},System.Linq.Expressions.Expression{System.Func{`0,System.Collections.Generic.IEnumerable{``0},``2}})) | supported (these operators are in-memory only) |

## Supported features

In the [provider feature registry](../features/provider-registry.md), `MEM` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-mem"></a>[`QCC-001-MEM`](#qcc-001-mem) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-mem"></a>[`QCC-002-MEM`](#qcc-002-mem) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-mem"></a>[`QCC-003-MEM`](#qcc-003-mem) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-mem"></a>[`QCC-004-MEM`](#qcc-004-mem) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mem"></a>[`QCC-005-MEM`](#qcc-005-mem) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-mem"></a>[`QCC-006-MEM`](#qcc-006-mem) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-mem"></a>[`QCC-007-MEM`](#qcc-007-mem) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-mem"></a>[`QCC-008-MEM`](#qcc-008-mem) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009-mem"></a>[`QCC-009-MEM`](#qcc-009-mem) | [`FULL JOIN`](../features/index.md#qcc-009) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-mem"></a>[`QCC-010-MEM`](#qcc-010-mem) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-mem"></a>[`QCC-011-MEM`](#qcc-011-mem) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-014-mem"></a>[`QCC-014-MEM`](#qcc-014-mem) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-015-mem"></a>[`QCC-015-MEM`](#qcc-015-mem) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| <a id="qcc-019-mem"></a>[`QCC-019-MEM`](#qcc-019-mem) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-mem"></a>[`QCC-020-MEM`](#qcc-020-mem) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-mem"></a>[`QCC-021-MEM`](#qcc-021-mem) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-mem"></a>[`QCC-022-MEM`](#qcc-022-mem) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-mem"></a>[`QCC-023-MEM`](#qcc-023-mem) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-mem"></a>[`QCC-024-MEM`](#qcc-024-mem) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-mem"></a>[`QEX-001-MEM`](#qex-001-mem) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-mem"></a>[`QEX-002-MEM`](#qex-002-mem) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-mem"></a>[`QEX-003-MEM`](#qex-003-mem) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-006-mem"></a>[`QEX-006-MEM`](#qex-006-mem) | [Binary stream for one column with `ToStream`](../features/index.md#qex-006) | [Terminals](../guide/28-large-objects.md#terminals) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-mem"></a>[`QFN-001-MEM`](#qfn-001-mem) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-mem"></a>[`QFN-002-MEM`](#qfn-002-mem) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-mem"></a>[`QFN-003-MEM`](#qfn-003-mem) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-mem"></a>[`QFN-004-MEM`](#qfn-004-mem) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-mem"></a>[`QFN-006-MEM`](#qfn-006-mem) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-mem"></a>[`QLN-001-MEM`](#qln-001-mem) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-mem"></a>[`QLN-002-MEM`](#qln-002-mem) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-mem"></a>[`QLN-003-MEM`](#qln-003-mem) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-mem"></a>[`DCX-001-MEM`](#dcx-001-mem) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-mem"></a>[`DCX-002-MEM`](#dcx-002-mem) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-mem"></a>[`DCX-003-MEM`](#dcx-003-mem) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registration and usage](#registration-and-usage) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-mem"></a>[`DMP-001-MEM`](#dmp-001-mem) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-004-mem"></a>[`DWR-004-MEM`](#dwr-004-mem) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-mem"></a>[`SPE-001-MEM`](#spe-001-mem) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-mem"></a>[`PIN-005-MEM`](#pin-005-mem) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider overview](overview.md)
- [SQLite](sqlite.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [Plan cache and reuse](../engine/03-plan-cache-and-reuse.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `tests/nextorm.core.tests/InMemory/Queries/InMemoryTests.cs:28,46,55,212,226,244,349,374`,
`tests/nextorm.core.tests/InMemory/Queries/InMemoryJoinTests.cs:14,47,64,107,145,162`,
`tests/nextorm.core.tests/InMemory/Queries/InMemorySelectManyTests.cs`,
`src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs`,
`src/nextorm.core/Builders/InMemoryCommandBuilder.cs`.
