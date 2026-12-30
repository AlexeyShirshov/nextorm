# Projections

Use a projection to choose which values a query returns. This page starts with the `orders` table from
the [quickstart](../getting-started/02-quickstart.md). The opening example uses its `dataSession` and
`IOrder` entity; the later reference examples use test entities and seed data described on this page.

## Select the fields you need

The following query returns each order's ID and total in cents. It doesn't return other columns:

```csharp
var rows = await dataSession.From<IOrder>()
    .OrderBy(order => order.Id)
    .Select(order => new { order.Id, order.TotalCents })
    .ToListAsync();
```

For SQLite, the query is:

```sql
select id, total_cents
 from orders
 order by id
```

The query returns:

| Id | TotalCents |
|---:|-----------:|
| 1 | 2550 |
| 2 | 1800 |
| 3 | 4250 |

The anonymous result contains only the two members named in `Select`. Use this shape when the caller
needs a few values rather than a complete entity.

## How projections work

The lambda passed to `Select` determines the selected columns; columns that aren't projected aren't
read. NextORM builds the returned object from the result rows. If an output member keeps the mapped
column's name (ignoring case), NextORM can select that column without renaming it. If the member is
renamed or calculated, NextORM gives the SQL expression an alias that matches the output member;
providers quote that alias differently. For example, `Calc` is quoted as `'Calc'` on SQLite,
`[Calc]` on SQL Server, and `"Calc"` on PostgreSQL.

Constructor arguments, tuple items, and object-initializer assignments each become selected values.
The in-memory provider doesn't generate SQL; it runs the same expression against the in-memory data.

The reference examples below switch to the separate `SimpleEntity` and `ComplexEntity` test model;
they don't use the quickstart's `IOrder` and `ICustomer` entities. Their output tables use integration-
test seed data: `simple_entity` contains IDs `1`-`10`, and `complex_entity` contains three rows
(`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`). For information
about mapping your own entities, see [Entities and metadata](../getting-started/03-entities-and-metadata.md).

## Anonymous type

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(entity => new { entity.Id })
    .ToListAsync();
```

```sql
select id
 from simple_entity
```

Output:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

`entity.Id` maps to the `id` column of `simple_entity`, so no alias is emitted.

## Modified and calculated columns

A member can be computed from other columns or constants:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(entity => new { Id = entity.Id + 1 })
    .ToListAsync();
```

```sql
select (id + 1) as 'Id'
 from simple_entity
```

Output:

| Id |
|----|
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |
| 11 |

The arithmetic expression is parenthesised and, because it is not a plain column, it is aliased with
the projected member name. Naming the member keeps the alias stable for an enclosing query:

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Select(it => new { it.Id, Calc = it.Id + 1 })
    .ToListAsync();
```

```sql
select id, (id + 1) as 'Calc'
 from complex_entity
```

String members concatenate with the provider's concat operator (`||` on SQLite and PostgreSQL, `+` on
SQL Server):

```csharp
var rows = await dataSession.From<ComplexEntity>()
    .Select(it => new { it.Id, Display = it.String + "/" + it.RequiredString })
    .ToListAsync();
```

```sql
-- SQLite
select id, ((somestring || '/') || requiredstring) as 'Display'
 from complex_entity
```

Output:

| Id | Display |
|----|---------|
| 1 | dadfasd/sdf |
| 2 | xxx/asdfgoi |
| 3 | null |

## Columns by name

A mapped entity gives access to its columns through the properties declared on it. When you need an
undeclared column — for example in a wide ClickHouse table — use
[`SqlFunctions.Column<T>`](xref:NextORM.Core.SqlFunctions.Column``1(System.Object,System.String)):

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(entity => new { Region = SqlFunctions.Column<ulong>(entity, "region_id") })
    .ToListAsync();
```

```sql
-- SQLite
select region_id as 'Region'
 from simple_entity
```

The first argument must be the query lambda parameter (a source), and the name is a **raw** database
column name: it is always safely quoted by the provider, independently of the context's
[`UseQuotedIdentifiers`](xref:NextORM.Core.DataSessionBuilder.UseQuotedIdentifiers(System.Boolean)) option
(`` `region_id` `` on ClickHouse and MySQL, `"region_id"` on PostgreSQL and SQLite, `[region_id]` on
SQL Server). A dot is a literal name character — not a schema or alias qualifier — and the name is never
interpreted as SQL, so manual pre-quoting is not supported: `Column(t, "[1]")` is the literal
three-character name `[1]` (rendered `[[1]]]` on SQL Server), while the column named `1` is
`Column(t, "1")`. The value is materialized as
`T`, so the type must be one the row reader supports. Unlike a mapped member, the column is not
validated against entity metadata: a misspelled name raises an error on the database side.

The same accessor works in a predicate and on a joined projection:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Join<ComplexEntity>((s, c) => s.Id == c.Id)
    .Where(p => SqlFunctions.Column<long>(p.Item2, "region_id") > 0)
    .Select(p => new { p.Item1.Id, Region = SqlFunctions.Column<long>(p.Item2, "region_id") })
    .ToListAsync();
```

For a source that has no entity type at all (`From("table")`), columns are read through
[`TableAlias`](xref:NextORM.Core.TableAlias) — see [Joins](04-joins.md) and [CTE](10-cte.md). The
in-memory provider has no column-name concept and rejects `SqlFunctions.Column`.

## DTO

A non-anonymous type is projected through its constructor:

```csharp
public class SimpleEntityDto(int id)
{
    public int Id { get; } = id;
}

var rows = await dataSession.From<SimpleEntity>()
    .Select(entity => new SimpleEntityDto(entity.Id))
    .ToListAsync();
```

```sql
select id
 from simple_entity
```

Output:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

A DTO projection is a direct-read projection: it binds the mapped columns of the entity you query.
It does not change the rule for a **derived** source read without an outer `Select` — a DTO used as
the *inner* projection of `From(query)` is refused exactly like the anonymous form when its members
have to be re-translated, because the restriction is the projection's expression shape, not the type
being anonymous. Name the columns with an outer `Select` when the DTO is the inner projection (see
[Subqueries](07-subqueries.md#subquery-as-a-from-source)). This rewrite works with member-init DTO and
positional-record projections; the tested constructor-only class projection has a known pre-existing
failure (`Cannot find inner column Id`), so use one of those supported forms instead.
See [Limitations](../advanced/limitations.md#limitations).

## Record

Positional records are projected by their constructor too:

```csharp
public record SimpleEntityRecord(long Id);

var rows = await dataSession.From("simple_entity")
    .Select(tbl => new SimpleEntityRecord(tbl.GetInt64("id")))
    .ToListAsync();
```

```sql
select id
 from simple_entity
```

Output:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

`tbl.GetInt64("id")` already has the record member's type, so no conversion is added. When the projected
type is wider or narrower than the source column, nextorm renders the conversion as `cast(...)`.

## Tuple

```csharp
var rows = await dataSession.From("simple_entity")
    .Select(tbl => new Tuple<long>(tbl.GetInt64("id")))
    .ToListAsync();
```

```sql
select id
 from simple_entity
```

Output:

| Item1 |
|-------|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

`Tuple.Create` is the row-value constructor surface: it renders a tuple column where the provider supports row values, and remains subject to the provider and context restrictions (for example, SQLite accepts it only as a comparison operand, not as a `SELECT` projection). A `ValueTuple` is different: a top-level generic `ValueTuple.Create(...)` factory call and an explicit `new ValueTuple<...>(...)` construction are **not supported projections**. Both are rejected during query preparation with a `NotSupportedException` that names the projection type and the `Select` position, before any SQL is rendered or a database is touched — not as a row-materializer failure. Project an explicit DTO or anonymous shape instead; nested tuple members keep their own existing restrictions.

## Member initialiser

Instead of a constructor, a projection can use an object initialiser:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .ToListAsync();
```

```sql
select id
 from simple_entity
```

Output:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

## Primitive and scalar projection

[`Select`](xref:NextORM.Core.EntityBuilder`1.Select``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})) can return a single value instead of a row object:

```csharp
var ids = await dataSession.From<SimpleEntity>()
    .Where(it => it.Id < 5)
    .Select(it => it.Id)
    .ToListAsync();
```

```sql
select id
 from simple_entity where (id < 5)
```

Output:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |

A boolean member works the same way:

```csharp
var flags = await dataSession.From<ComplexEntity>()
    .Where(it => it.Boolean == true)
    .Select(it => it.Boolean)
    .ToListAsync();
```

```sql
select b
 from complex_entity where b = 1
```

Output:

| Boolean |
|---------|
| true |

When that single column is a `byte[]` or `string`, it can be read as a stream instead of being materialised: `ToStream`/`ToTextReader` (and their async forms) open the provider's LOB accessors for that one column — see [Streaming large objects](28-large-objects.md).

An **enum-typed** column is the one scalar shape that needs a value converter: a bare `enum` or
nullable-enum projection without one (`Select(it => it.State)`, `Select(it => it.MaybeState)`) is
refused during preparation with `NotSupportedException` — "Enum scalar projections without a value
converter are not supported in a server-side query." — instead of falling through to row
materialization. Map the column through a converter (see
[Value converters and JSON columns](../infrastructure/03-value-converters.md)) and its scalar
projection behaves like any other converted column. The refusal applies to server-side query
preparation only: the in-memory provider materializes the projection from the source objects, so an
enum scalar keeps working there.

## Whole-entity projection

A mapped single source can be projected as a whole entity with `Select(it => it)`. The statement
reuses the entity's ordinary mapped column selection, so it renders the explicit mapped columns —
never `*` — and materialises the rows like a projection-less read of the same source:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Where(it => it.Id < 3)
    .Select(it => it)
    .ToListAsync();
```

```sql
select id
 from simple_entity where (id < 3)
```

An entity with several columns renders every mapped column in its declared order. The rendered text
is the same `CommandText` the query produces through `ToCommand()`, so the identity form is not a
separate projection pipeline: it resolves through the same entity select list and its cache entry.

Whole-object shapes that are not a mapped identity fail closed during preparation instead of
rendering a malformed statement. A conversion of the row to an unrelated type
(`Select(it => (object)it)`) is refused with `DataSessionException`, and a prepared select list that
resolved no columns at all is rejected with
[`BuildSqlCommandException`](xref:NextORM.Core.BuildSqlCommandException) before anything is rendered.

## Nested entity and calculated columns over a projection

A [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1) can itself be used as the source of another query with
`dataSession.From(query)`, so an inner projection (including calculated columns) can be read and
projected again:

```csharp
var inner = dataSession.From<ComplexEntity>()
    .Select(it => new { it.Id, Calc = it.String + it.String });

var rows = await dataSession.From(inner)
    .Select(t => new { t.Id, t.Calc })
    .ToListAsync();
```

```sql
-- SQLite: no derived-table alias is required
select id, Calc
 from (select id, (somestring || somestring) as 'Calc'
 from complex_entity)
```

SQL Server requires the derived table to be aliased, and PostgreSQL likewise:

```sql
-- SQL Server
select id, Calc
 from (select id, (somestring + somestring) as [Calc]
 from complex_entity) as [t1]
```

The enclosing `Select` is what makes such a read work: the outer query addresses the derived
`SELECT`'s output columns, so a named or computed inner column is reused as-is. Reading the same inner
query without an outer projection (`dataSession.From(inner).ToList()`) is accepted only when every
inner column is already such a resolved reference; a projection built from row-member expressions (an
anonymous `new { it.Id }` or a DTO `new Dto { Id = it.Id }`) is refused during preparation with a
`QueryPreparationException` and must be read through an outer `Select`. That is an expression-shape
restriction, not an anonymous-type requirement — see
[Subqueries](07-subqueries.md#subquery-as-a-from-source).

## Collection-valued projection

A projection member can name a **declared** collection navigation and receive that parent's collection in the
result — a *collection-valued slot*. The direct form projects the member as-is; the adapter form lifts it into a
per-parent pipeline:

```csharp
// direct: the whole per-parent collection
var posts = session.From<Post>()
    .OrderBy(p => p.Id)
    .Select(p => new { p.Id, p.Comments })
    .ToList();

// adapter: filter, order and page each parent's collection before projecting it
var pageSize = 2;
var digest = session.From<Post>()
    .OrderBy(p => p.Id)
    .Select(p => new
    {
        p.Id,
        Recent = p.Comments
            .AsEntityBuilder<Comment>()
            .Where(c => c.Active)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id, OrderDirection.Desc)
            .Limit(pageSize)
            .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt })
            .ToList(),
    })
    .ToList();
```

- **The relationship must be declared** (`HasMany`/`HasManyThrough`/`[Relationship]`); both one-to-many and
  many-to-many slots are supported, and slots nest through the adapter's `Select(...)` to any depth with per-level
  filtering, ordering and paging.
- **Materialization is the eager loading's.** The entity graph is loaded with the ordinary split (default) or
  single-query route — two statements for a depth-one one-to-many slot, one statement in single-query mode — and the
  projected shape is then computed **in memory over the materialized entities**. There is no SQL column pruning in
  this release.
- **Seven destination shapes** are accepted: `List<T>`, `T[]`, `IEnumerable<T>`, `ICollection<T>`, `IList<T>`,
  `IReadOnlyCollection<T>`, `IReadOnlyList<T>`. Any other shape fails closed.
- **The adapter is what makes the parameterless terminals matter.** `EntityBuilder<TEntity>.ToList()`/`ToArray()`
  and `QueryCommand<TResult>.ToList()`/`ToArray()` exist as parameterless overloads so the chain is expressible in an
  expression tree (the `params ReadOnlySpan<object?>` twins cannot be referenced from one).

The operator set, the pre-SQL refusals, the cardinality rule for a projected reference and the v1 limits are
documented in [Collection-valued projection slots](../relationships/collection-projection.md).

## Named join aliases

A joined query can name its slots instead of addressing them positionally. A join carries an optional
trailing `Alias.<Name>` argument that names the new slot, and the root source can be named with
`.WithAlias(Alias.X)`:

```csharp
var rows = await dataSession.From<Order>(b => b.Table("orders"))
    .WithAlias(Alias.Order)
    .Join<Person>(people, (p, buyer) => p.Order.BuyerId == buyer.Id, Alias.Buyer)
    .Select(p => new { OrderId = p.Order.Id, Buyer = p.Buyer.Id })
    .ToListAsync();
```

The named members are **expression-only**: they exist so a `Select`/`Where` expression tree can name
the joined table of the slot, and the translator rewrites them to that table. Reading one outside an
expression tree — for example materialising `p.Buyer` directly — throws `NotSupportedException` by
design instead of returning a defaulted value; project the column you need (`Select(p => p.Buyer.Id)`)
instead. A named member can be used anywhere a positional `p.Item2.Id` would be — in `Select`, `Where`
and later joins. A purely positional chain uses the accumulator types
`Projection<T1>`..`Projection<T1..T8>`, whose `ItemN` members are ordinary properties; a root alias
uses `Projection<T1>` — the only dimension-1 projection, a plain `IProjection` that is not directly
extendable, its slot-1 transition being supplied by the generated positional members — and a named
slot is an expression-only property added on top of the same accumulator. See
[Joins](04-joins.md#named-join-aliases).
The generated alias types are marked as generated code; see
[Generated code and IDE navigation](../advanced/generated-code.md) to filter or inspect them.

## What's next

Continue with [joins](04-joins.md) to combine values from related tables.


## Project through `IQueryable`

Call `AsQueryable()` on a mapped NextORM builder to use the standard LINQ
provider without Entity Framework. For the provider overview, its roots, and
its execution rules, see [LINQ provider](38-linq-provider.md). Use a
non-indexed `Queryable.Select`, optionally preceded by one or more
non-indexed `Queryable.Where` calls:

```csharp
using NextORM.Core;

var root = db.From<Product>().AsQueryable();
var filtered = Queryable.Where(root, product => product.Id > 0);
var query = Queryable.Select(filtered, product => new { product.Id });
var rows = query.ToArray();
int count = Queryable.Count(root);
```

The predicate and projection must be supported by NextORM's native `Where`
and `Select`. Creating the query doesn't read rows; enumerating the query
executes a NextORM query command. To remove duplicate projected rows, call
`Distinct()` without a comparer after `Select`. To sort a projection, use
`OrderBy` or `OrderByDescending`, followed by `ThenBy` or `ThenByDescending`
for additional keys. Use key selectors supported by NextORM, without a custom
comparer. Page the projection with `Skip(int)` and `Take(int)`. Repeated
calls narrow the same window, and `Take(0)` returns no rows without executing
a command. Apply ordering before paging. For a named or scalar projection,
`Distinct()` before paging deduplicates the input, while `Distinct()` after
paging deduplicates only the page. Enumerate a mapped root or a filtered root
directly to read mapped rows.

Use `Take(Range)` to select an interval, such as `Take(1..4)`,
`Take(^3..)`, or `Take(1..^1)`. For indexes that count from the end, specify
an order and keep its keys available in the projection. For a range such as
`^3..5`, with a start counted from the end and an end counted from the start,
use an ordered SQL query over mapped rows or a scalar or flat named projection.
For simple scalar or flat named projections, the mixed range can use the input
ordering even when the projection omits the sort keys.

You can also order and page a mapped source before calling `Select`.
You can chain `Where` and `Select` over scalar or named projections, including
projections that already read from a derived query. After paging, these operators
process only the selected page. For SQL queries, keep the sort keys available in
the input projection so NextORM can carry the ordering across the derived query.
For example, `Select(row => new ProductSummary { Key = row.Id })` exposes
`Id` as `Key` for a subsequent filter on the page.
The final `Select` can omit those keys. When a LINQ `Select` produces a scalar
or flat named projection from columns, constants, or simple expressions without
function calls, NextORM can preserve the omitted keys through a subsequent
`Where` or `Select`.

`Count()` and `LongCount()` execute native scalar commands and return an `int`
and a `long`, respectively, without enumerating rows. Use them on a mapped
root, a filtered root, or a supported projection. Both operators accept a
predicate on shapes that support `Where`. Use `First`, `FirstOrDefault`,
`Single`, and `SingleOrDefault` on mapped sources and projections. The
predicate overloads use the same shapes as `Where`. You can pass an explicit
default to `FirstOrDefault`, `LastOrDefault`, or `SingleOrDefault` to use when
the query returns no rows. Unsupported shapes,
including indexed selectors, are not evaluated using LINQ to Objects.

Use `Reverse`, `Last`, `LastOrDefault`, `ElementAt`, and `ElementAtOrDefault`
on queries with an explicit order. After `Skip` or `Take`, `OrderBy` and
`Reverse` reorder the selected rows, and positional operators count from the
start or end of that page. Use enough keys to make the order deterministic.
Keep those keys available in the page's result unless the query uses a simple
LINQ projection that NextORM can move after the operation.

Use `Any()` to check whether a root, a filtered root, or a projection contains
rows. Use `Any(predicate)` and `All(predicate)` to
test a predicate against a mapped root, a filtered root, or a projection.
For scalar projections, these predicates and `Contains(value)` without a
comparer apply directly after `Select`.

Use `Sum`, `Average`, `Min`, and `Max` on supported scalar projections.
You can also pass a selector to aggregate an unpaged mapped root or a filtered
mapped root. NextORM executes these terminals as native scalar commands and
applies LINQ's rule for empty results.

Use `MaxBy(keySelector)` and `MinBy(keySelector)` to return the whole element
with the greatest or smallest key instead of the scalar extreme. The extremum
is taken over the filtered source, or over the projected elements when
`Select` precedes it. The comparer overloads are not supported and throw
`NotSupportedException`. A `null` key counts as the smallest value
(`Comparer<TKey>.Default`): `MaxBy` ignores `null` keys unless every key is
`null`, while `MinBy` returns the first element with a `null` key. Ties are
deterministic: the first element in source order wins — an explicit `OrderBy`
defines that order, and an unordered mapped source breaks ties by its key
columns. `MaxBy` and `MinBy` throw `InvalidOperationException` on an empty
source; the NextORM `MaxByOrDefault` and `MinByOrDefault` extensions return
the default element instead. The same operation exists without LINQ as
`MaxBy`/`MinBy` on `EntityBuilder<T>` and `QueryCommand<T>`, returning a
single-row query that is empty for an empty source (for example,
`source.Where(...).MaxBy(row => row.Score).First()`).

For direct calls to `IQueryProvider`, either `CreateQuery` overload can
recreate the original root from `root.Expression` without executing a query.
Either `Execute` overload can execute a supported `Count` or `LongCount`
expression. The non-generic overload returns a boxed `int` or `long`.

To keep a native query shape, call `AsQueryable()` on a `QueryCommand<T>`.
For example, you can build a distinct projection natively and then compose
`OrderBy` and `Take` through LINQ. Call `ToQueryCommand()` on the resulting
query to use native materialization or output methods on that same query.
This conversion doesn't execute the query. It also works on mapped and
filtered roots. When a translated window is known to be empty, the exported
command filters the result to zero rows.
On providers that support `WithTies()`, LINQ `Skip`, `Take`, and row terminals
operate on the rows returned by the native tied page. Keep its sort keys in
the native projection for operations that depend on row order, such as
`First`, `Last`, and `ElementAt`.

To combine projections in the same data context, use `Union`, `Concat`,
`Intersect`, or `Except` without a comparer. NextORM translates these to
native set operations. On SQL queries, you can page each operand before
combining them. Apply `OrderBy` to the combined result when its order matters.
You can also nest set operations or page the combined result. `First` and `Single`
and their `OrDefault` variants operate on the combined rows. Add an `OrderBy`
before `First` if the choice of row matters. To apply native operations to the
combination, retrieve its command with `ToQueryCommand()`.

Use `DefaultIfEmpty()` on a scalar SQL query to return one default value
when the query has no rows. Pass `DefaultIfEmpty(value)` to choose that value.
A row whose value is SQL `NULL` still counts as a row and keeps its value.
If the query is ordered, keep its sort keys available in the scalar projection.

For a mapped reference-type entity with a non-nullable value-type key, use
`DefaultIfEmpty()` to return one `null` when the query has no rows.
Use `DefaultIfEmpty(entity)` to supply mapped property values instead. This form
requires a public parameterless constructor and writable scalar properties
mapped directly to individual columns without value converters.

For a flat named reference-type projection of scalar values, use
`DefaultIfEmpty()` or `DefaultIfEmpty(null)` to return one `null` when the
query returns no rows. Pass a non-null object to use its projected member
values instead. A row with `NULL` in every projected column still
materializes as an object.

Use `Join`, `LeftJoin`, or `RightJoin` without a custom comparer to match native
sources from the same data context and project the joined rows. Use a scalar key
or a flat anonymous object of scalar key components. You can join projections as
well as mapped roots. The data context must support joins over the derived
sources used by the provider.

To group a mapped source or a projection, use `GroupBy` with a result
selector or follow it with `Select`. Group projections can use the key,
predicate-free `Count` and `LongCount`, and `Sum`, `Average`, `Min`, or `Max`
over scalar elements or with a scalar selector. To test or count the groups
themselves, call `Any`, `All`, `Count`, or `LongCount` on the grouped query.
Predicates over keys and supported aggregates run as `HAVING`. To enumerate `IGrouping`
objects in a SQL context, use a provider that supports window functions and
group by a scalar key or a flat anonymous object of scalar components.
The elements can be mapped rows, flat anonymous projections of scalar
columns, or scalar values. The database assigns each row to a group and NextORM
buffers the groups for enumeration. To control the order in which groups and
their elements are enumerated, order the source before `GroupBy` and keep the
ordering keys available in its result.

On `InMemoryDataSession`, non-indexed `SelectMany` and comparer-free `GroupJoin`
work on mapped and projected sources. In a SQL context, these forms are
available:

- Capture another NextORM query from the same context in a local variable and
  return it from the `SelectMany` collection selector. Add `Queryable.Where` to
  match rows against the outer row. Add `DefaultIfEmpty()` to keep unmatched outer
  rows.
- To use `Distinct` or a set operation in the collection selector, build it
  from captured NextORM queries. The inputs of these operations must be
  independent of the outer row. You can add a matching filter after the
  operation, or after paging an independent inner query.
- To page matches per outer row, place `Skip` or `Take` inside the collection
  selector after the filter and ordering. For `Take(range)`, capture a range
  in a local variable. If the filter before `Take` refers to the outer row, use
  a dialect with `APPLY` or `LATERAL`. You can use a start-based range such as
  `1..3` or `1..`. To use an index from the end, as in `^3..^1`, `^2..`,
  `1..^2`, or `^3..4`, specify an inner ordering. You can chain ranges
  with each other and with `Skip` and `Take` counts. A range such as
  `^3..4` also requires window functions.
- To project matches in the collection selector, place `Select` after the
  filter and ordering, before or after paging. The projection can refer to
  the outer row. When the projection uses columns, constants, or simple
  expressions without function calls, you can add `Where` or `OrderBy` after
  `Select` and before any paging in the collection selector. Inner sort keys
  must be independent of the outer row. A later `OrderBy` and its `ThenBy`
  keys take precedence. Earlier sort keys break ties.
- To use `DefaultIfEmpty()` after `Select` in the collection selector, project
  a scalar or a flat named reference type with scalar members. For a named
  projection, you can return the matching object or test for `null` in the
  result selector. If the filter or projection uses the outer row, the database
  dialect must support `APPLY` or `LATERAL`. If the inner page can return
  multiple matches and the scalar omits an inner sort key, the dialect also
  needs window functions to preserve the order. Ordered named projections
  with multiple matches also need window functions. Use `DefaultIfEmpty(value)`
  to supply a scalar or a non-null default for a flat named projection with
  scalar members. The fallback may use the outer row. SQL `NULL` values in an
  existing match stay `NULL`. For multiple ordered matches with an explicit
  fallback, the dialect needs window functions.
- You can also supply an explicit default when the collection selector reads
  a captured flat named query or a mapped entity. For a mapped entity, use
  the same constructor and property mapping requirements as for standalone
  `DefaultIfEmpty(entity)`.
- To flatten a `GroupJoin`, carry the group in an anonymous projection and use
  `SelectMany` over that group. Add `DefaultIfEmpty()` to translate the
  combination to a left join.
- To summarize a `GroupJoin` with scalar or flat anonymous keys, call `Any()`
  or `LongCount()` on the group in the result selector. An unmatched outer row
  returns `false` or `0`, respectively.
- To return the matches of a `GroupJoin`, return the group itself or assign
  it to a member of the result. Either operand can return scalars, mapped
  reference entities, or flat named reference-type projections with scalar
  members. Use a dialect with window functions.
  NextORM reads the matches in one SQL query and buffers
  a separate collection for each outer row. Unmatched rows receive an empty
  collection. To control the order of matches, order the inner query before
  `GroupJoin`. Enumerate the result or call `ToList()` or `ToArray()`.
  The command returned by `ToQueryCommand()` supports `ToEnumerable()`,
  `ToAsyncEnumerable()`, `Pipeline()`, `ToList()`, `ToArray()`, `ToListAsync()`,
  and `ToArrayAsync()`. Enumeration buffers the groups before yielding the
  first result. Order the outer query to define the row positions.
  On the LINQ result, `Skip`, `Take`, and `Reverse` apply to the outer rows
  and keep each selected row's full collection. If the
  result selector returns an anonymous object, you can also filter and sort
  by members that come from the outer row. You can filter groups using
  `Where` with `Any()`, `Any(predicate)`,
  `All(predicate)`, `Count()`, or `LongCount()` on the matches. `Count()` and
  `LongCount()` also accept a predicate. You can call `Where` on the matches
  before any of these operations. Use the same expressions with `OrderBy`
  and `ThenBy` (or their descending variants) to sort groups before paging.
  Each returned group still contains all its matches.
  Use `Select` to keep the collection itself or place it in a new result
  alongside outer-row members. When you compose directly on the LINQ
  `GroupJoin`, `Count`, `LongCount`, `Any`, and `All` run in SQL without
  materializing the collections.
  `First`, `Single`, `Last`, `ElementAt`, and their `OrDefault` variants
  limit the outer rows in SQL before reading matches. Specify an order
  for `Last` and `ElementAt`.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`QCC-003`](../features/index.md#qcc-003) | `Select` projection of mapped properties |
