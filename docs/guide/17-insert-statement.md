# Data modification (INSERT)

> Use [`CreateInsertBuilder<TEntity>()`](xref:NextORM.Core.DataSessionExtensions.CreateInsertBuilder``1(NextORM.Core.IDataSession,System.Action{NextORM.Core.EntityMetadataBuilder{``0}})) to insert one row, a batch, or rows selected by a query. Choose the terminal for the result you need: an affected-row count, a generated key, or the inserted rows.

**Prerequisites:** [Querying and projections](../engine/index.md) · [Entities and metadata](../getting-started/03-entities-and-metadata.md) · [Provider overview](../connecting-providers/overview.md)

## Choose an insert pattern

- To set individual columns for one row, use `Value(...)`.
- To insert a mapped entity or a batch, use `Values(...)`.
- To copy rows from a query, use `Values(source, mapping)`; the database performs the insert from the query result.
- To read a generated key or the inserted rows, see [Reading the generated key](#reading-the-generated-key) and [Returning the inserted rows](#returning-the-inserted-rows).
- For native bulk paths or chunking, use [Bulk insert](22-bulk-insert.md).

## Overview

Use the insert builder when you want to write rows with an explicit command. Set the target and the
columns to write, then execute the command. The active dialect renders the statement and parameterizes
every value, as it does for a query:

```csharp
using var session = new DataSessionBuilder().UsePostgresSession(connectionString).CreateDataSession();

var affected = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, 1)
    .Value(x => x.Name, "a")
    .Insert();
```

Each terminal executes exactly one command. nextorm has no unit of work, change tracker, or entity graph.
See
[Limitations and out-of-scope features](../advanced/limitations.md).

## Declaring keys, identity and computed columns

The insert builder uses the entity mapping to decide which columns it can write. Mark database-generated
columns as identity or computed so the builder can handle them correctly. Declare the mapping with
standard data-annotation attributes (on the interface for an interface-mapped entity) or with the
metadata builder:

| Concept | Attribute | Fluent |
|---|---|---|
| Entity key | `[Key]` | `Property(x => x.Id).Key()` |
| Identity / auto-increment | `[DatabaseGenerated(DatabaseGeneratedOption.Identity)]` | `Property(x => x.Id).Identity()` |
| Computed (never written) | `[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` | `Property(x => x.Total).Computed()` |

```csharp
[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [Column("id")]
    long Id { get; set; }
    [Column("name")]
    string? Name { get; set; }
}
```

Or declare the same mapping fluently on a plain POCO, with no attributes at all - the delegate goes to
`CreateInsertBuilder<T>` (the identical `cfg` can be passed to `From<T>` to register the mapping beforehand):

```csharp
public class Order            // no attributes
{
    public long Id { get; set; }
    public decimal Total { get; set; }
    public decimal TotalWithVat { get; set; }
}

session.CreateInsertBuilder<Order>(cfg =>
{
    cfg.Table("orders");
    cfg.Property(x => x.Id).HasColumnName("id").Key().Identity();
    cfg.Property(x => x.Total).HasColumnName("total");
    cfg.Property(x => x.TotalWithVat).HasColumnName("total_with_vat").Computed();
});
```

When no property is declared with `[Key]`, the metadata infers the key from the `Id` or
`<TypeName>Id` convention. `Identity` and `Computed` are **not** inferred: declare them explicitly, or
they are treated as ordinary writable columns.

## Writing values

Every value is bound as a parameter. Several shapes are available; they are mutually exclusive within one builder.

**Column by column** (single row). The value is a CLR value:

```csharp
session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, 1)
    .Value(x => x.Name, "a")
    .Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (id, name) values (@p0, @p1)
```

The value may also be another mapped column of the same entity, which renders a column reference
instead of a parameter:

```csharp
session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, x => x.OtherName)
    .Insert();
```

```sql
-- PostgreSQL: the value is a column reference, not a parameter
insert into simple_entity (name) values (other_name)
```

Only a mapped property access (or a parameter-free expression) is accepted here; anything else throws
`NotSupportedException`.

**A whole entity.** All mapped, writable columns are written; `Identity` and `Computed` columns are
excluded automatically:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Values(entity).Insert();
```

```sql
-- PostgreSQL: Identity/Computed columns are excluded
insert into simple_entity (name) values (@p0)
```

**A batch of entities.** The same as the previous form, repeated over a sequence:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Values(new[] { e1, e2, e3 }).Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (@p0), (@p1), (@p2)
```

**A batch from a source.** `Values(source, mapping)` writes one row per element and lets the mapping
select the columns. A concrete entity uses an object initializer, an interface-mapped entity uses an
anonymous type; every member name must match an entity property:

```csharp
session.CreateInsertBuilder<Order>()
    .Values(dtos, d => new Order { Total = d.Total })
    .Insert();

session.CreateInsertBuilder<ISimpleEntity>()
    .Values(dtos, d => new { Name = d.Name })
    .Insert();
```

```sql
-- PostgreSQL: one row per element, every value a parameter
insert into orders (total) values (@p0), (@p1)

insert into simple_entity (name) values (@p0), (@p1)
```

**A batch from a query (server-side).** Pass an `EntityBuilder<TSource>` — or a native `IQueryable<TSource>` on the same data context, including a repository itself — to `Values(source, mapping)` to
render `INSERT ... SELECT`. The database reads the source rows instead of the client, which is useful for
copying or filtering rows on the server. The mapping selects the written columns as in the previous
example:

```csharp
session.CreateInsertBuilder<IOrder>()
    .Values(session.From<OrderDto>().Where(d => d.Active), d => new { d.Id, d.Amount })
    .Insert();
```

```sql
-- PostgreSQL: rendered as INSERT ... SELECT
insert into orders (id, amount) select id, amount
 from order_dto
 where active
```

The source can use ordinary query operators such as `Where`, `Join`, `GroupBy`, and `OrderBy`. Its
parameters carry into the insert. A source with a CTE (`With`) is supported; nextorm moves the `WITH`
clause before `INSERT` (`with c as (...) insert into ... select ... from c`) because a data-modifying
CTE must be at the top level.

A runtime `SqlFunctions.Parameter` placeholder and `DEFAULT` as a selected value are not supported; both
throw `NotSupportedException`. `Returning`, `ReturningIdentity`, and `ReturningKey` compose with this form
where the provider supports them. `.Single()` throws if the query writes more than one row. The target
column rules (member names and no `Computed` target) match the client-side mapping.

A **CTE source** is a valid server-side source: build the scope with `With`, read the CTE by name and pass
the resulting `EntityBuilder<TableAlias>` to `Values`. CTE columns are read by name, so the mapping must use
the CTE body's output aliases:

```csharp
var source = session
    .With("recent", session.From<ISimpleEntity>()
        .Where(s => s.Id > 1)
        .Select(s => new { s.Id }))
    .From("recent");

session.CreateInsertBuilder<IOrder>()
    .Values(source, t => new { CustomerId = t.GetInt32("id") })
    .Insert();
// with recent as (select id
// from simple_entity where (id > 1))
// insert into "order" (customer_id) select id
// from recent as "t1"
```

On PostgreSQL the source may even be a data-modifying CTE (`session.With(name, insert.Returning(...))`); see
[Data-modifying CTE (PostgreSQL)](#data-modifying-cte-postgresql).

A **table-valued function** is a valid source too: the runtime-factory source yields an `EntityBuilder<TSource>`,
so `unnest`/`generate_series` can feed the insert. The array is a real parameter, so pass it as a captured
variable - the runtime `SqlFunctions.Parameter` placeholder is rejected (as above):

```csharp
var ids = new long[] { 1, 2, 3 };

session.CreateInsertBuilder<IdRow>()
    .Values(session.From(() => SqlFunctions.Postgres.unnest(ids)), r => new { r.Value })
    .Insert();
// insert into id_row (value) select unnest as "Value"
// from (select unnest
// from unnest(@ids)) as "t1"
```

`unnest` and `generate_series` are PostgreSQL-only.

**A scalar column.** When the entity has exactly one writable column (the others are `Identity`/
`Computed`), pass the value or values directly, without a selector or a projection:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Value("a").Insert();                      // one row
session.CreateInsertBuilder<ISimpleEntity>().Values(new[] { "a", "b", "c" }).Insert(); // three rows
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (@p0)

insert into simple_entity (name) values (@p0), (@p1), (@p2)
```

The scalar form needs **exactly one** writable column: with several, use a mapping or name the column
instead (both throw `InvalidOperationException` when called on a scalar). With none (every column is
`Identity`/`Computed`) there is nothing to pass - insert the all-defaults row with
`session.CreateInsertBuilder<T>().Insert()` (see [Defaults](#writing-values)).

**A batch by column.** For column-oriented data, chain one call per column; every column must supply
the same number of values:

```csharp
session.CreateInsertBuilder<Product>()
    .Values(x => x.Name, new[] { "a", "b" })
    .Values(x => x.Price, new[] { 1m, 2m })
    .Insert();
```

```sql
-- PostgreSQL
insert into product (name, price) values (@p0, @p1), (@p2, @p3)
```

Writing to a `Computed` column always throws `NotSupportedException`; an `Identity` column may be set
explicitly (its value is then taken from the input, not generated).

**A server-computed value.** The expression overload of `Value(column, expression)` distinguishes
cases deterministically:

- a member read off the lambda parameter (`x => x.Description`) copies that mapped column;
- an expression that calls `SqlFunctions.*` and does not read the lambda parameter — for example
  `SqlFunctions.SqlServer.spid()` — is rendered inline as a server expression in the same statement,
  with the same type conversions as an update assignment: no client fold and no extra round trip to
  compute the value first. Two members are excluded from this server-expression discrimination and do
  not by themselves make an expression a server expression: `SqlFunctions.Parameter<T>` is the
  runtime placeholder that references a positional command parameter, and `SqlFunctions.Column<T>` is
  a column-by-name reference; both are only valid inside a query expression (`Column<T>` throws when
  evaluated on the client). An expression built only from them follows the remaining rules instead of
  being inlined as a server expression;
- any other parameter-free expression (`x => DateTime.Now`, `x => holder.Name`) is evaluated on the
  client and folded into a bound parameter, exactly as before.

An expression that reads the lambda parameter any other way is rejected with `NotSupportedException`,
because a `VALUES` row cannot reference the target table's columns. A refused SQL Server function
(see the scalar-function restrictions) in such a value is likewise rejected with
`NotSupportedException` before anything is rendered. Inside a batch the server expression is
evaluated by the server in the batch session, between the batch steps:

```csharp
session.CreateInsertBuilder<AuditRow>()
    .Value(x => x.SessionId, x => SqlFunctions.SqlServer.spid())
    .Insert();
```

```sql
-- SQL Server
insert into audit_row (session_id) values (@@SPID)
```

**Defaults.** A single value can be the column's database `DEFAULT`, and an entity whose every column
is generated (`Identity`/`Computed`) needs no values at all - it inserts a single all-defaults row:

```csharp
session.CreateInsertBuilder<ISimpleEntity>().Value(x => x.Name, SqlDefault.Value).Insert();

// every column is Identity/Computed:
session.CreateInsertBuilder<AuditRow>().Insert();
```

```sql
-- PostgreSQL
insert into simple_entity (name) values (default)

insert into audit_row default values
```

The all-defaults row uses the provider's native form (`DEFAULT VALUES` on PostgreSQL, SQL Server and
SQLite; `() VALUES ()` on MySQL/MariaDB). Writing `DEFAULT` as a value is not expressible on SQLite
(omit the column instead - the same default is applied), and ClickHouse supports neither form; both
throw `NotSupportedException`. `SqlDefault.Value` also works as a mapped member in a
`Values(source, mapping)` projection.

Declaring what a column's default _is_ is separate from using it at insert time. `[ColumnDefault("7")]`
(or the fluent `.ColumnDefault("7")`) records the declared SQL `DEFAULT` expression as mapping data,
readable as [`IPropertyMetadata.DefaultExpression`](xref:NextORM.Core.IPropertyMetadata.DefaultExpression):
`null` when nothing is declared, and the supplied text (`"7"`, `"NULL"`, `"CURRENT_TIMESTAMP"`) when
it is - so an explicit `DEFAULT NULL` stays distinguishable from absence. nextorm generates no DDL
and never evaluates or renders that text, and the declaration does not change the insert behavior
above: the database default is still applied by omitting the column, or by the `SqlDefault.Value`
marker where the provider renders it. Generated/scaffolded code can emit the attribute when the
catalog declares a default, and emits nothing when it does not.

## Sharded entities

A sharded entity is written into the bucket its shard key hashes to: the bucket is read from the entity
values, so the statement names that bucket's table and runs on its shard. One `INSERT` names one bucket
table, therefore a multi-row `Values(...)` has to stay inside **one** bucket — rows of different buckets
are rejected before SQL. Group them first, or supply the key explicitly:

```csharp
foreach (var entitiesPerBucket in session.GroupByBucket(orders))
    session.CreateInsertBuilder<Order>().Values(entitiesPerBucket.Rows).Insert();

// nothing to route from — the key is supplied directly
session.CreateInsertBuilder<Order>().WithShardKey(tenant).Value(x => x.Id, 1).Insert();
```

To insert a mixed list in one call, `ValuesAcrossBuckets(rows)` groups the rows by bucket itself, and
`InsertAcrossBucketsAsync(parallelism, cancellationToken)` runs one INSERT per bucket — sequentially
within a shard, in parallel across shards up to the parallelism limit — and returns the total inserted:

```csharp
var inserted = await session.CreateInsertBuilder<Order>()
    .ValuesAcrossBuckets(orders)
    .InsertAcrossBucketsAsync(parallelism: 4, cancellationToken);  // sync twin: InsertAcrossBuckets(...)
```

There is no cross-shard atomicity: if a bucket insert fails, that shard's remaining buckets are skipped,
other shards are still attempted, and the first failure is thrown. See
[Per-bucket and per-shard work](35-sharding-and-horizontal-partitioning.md#per-bucket-and-per-shard-work).

A column-only insert has no instance to route from and throws until the key is supplied, and so does
`Insert()` on an entity whose columns are all generated. Buckets, their physical names and the fan-out
rules are described in [Sharding and horizontal partitioning](35-sharding-and-horizontal-partitioning.md).

## Data-modifying CTE (PostgreSQL)

PostgreSQL is the only supported provider that accepts a data-modifying statement as a CTE body
(`WITH <name> AS (<INSERT|UPDATE|DELETE> ... RETURNING ...)`), gated by
[`SupportsDataModifyingCtes`](xref:NextORM.Core.ISqlDialect.SupportsDataModifyingCtes). Start the scope with
the `With(name, insert)`, `With(name, update)` or `With(name, delete)` overload: each takes a row-returning
mutation and returns a
[`MutationCteQuery<TResult>`](xref:NextORM.Core.MutationCteQuery`1) typed by the `RETURNING` projection.
Read the returned rows with `From(name)` (typed):

```csharp
var rows = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.Id, x.Total }))
    .From("ins")
    .Where(r => r.Total > 0)
    .Select(r => new { r.Id })
    .ToList();
```

```sql
-- PostgreSQL
with ins as (insert into orders (customer_id) values (@p0) returning id, total) select id
 from ins as "t1"
 where (t1.total > 0)
```

`From(name)` reads the mutation's `RETURNING` columns with the full operator set — filter, join, aggregate,
order and page — and the projection may rename them (`Returning(x => new { x.Total })` is read back as
`r.Total`). [`FromTable`](xref:NextORM.Core.MutationCteQuery`1.FromTable(System.String)) reads an
accompanying read CTE as a regular [`TableAlias`](xref:NextORM.Core.TableAlias) source:

```csharp
var rows = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.Id }))
    .With("src", dataSession.From<IOrder>().Select(x => new { x.Total }))
    .FromTable("src")
    .Select(t => new { total = t["Total"].AsInt })
    .ToList();
```

```sql
-- PostgreSQL
with ins as (insert into orders (customer_id) values (@p0) returning id), src as (select total
 from orders) select Total
 from src
```

> The rows a data-modifying CTE inserts are **not** visible to the other CTEs of the same statement:
> PostgreSQL executes the sub-statements concurrently against the same snapshot. Read them back through
> `From(name)`, or in a later statement.

The body may be a `VALUES` insert or an `INSERT ... SELECT` (`Values(source, mapping)` composes with
`Returning`); any CTE the source declares is dropped, because it is already declared by the enclosing
`WITH`. Declare read CTEs first so the mutation can reference them: `CteQuery.With(name, insert)` appends
the data-modifying CTE **after** the read CTEs collected so far, so its body may read them:

```csharp
var scope = dataSession.With("src",
    dataSession.From<ICustomer>().Where(c => c.Active).Select(c => new { c.Id }));

var rows = scope
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Values(scope.From("src"), a => new { CustomerId = a.GetInt32("Id") })
        .Returning(x => new { x.Id }))
    .From("ins")
    .Select(r => new { r.Id })
    .ToList();
```

```sql
-- PostgreSQL
with src as (select id
 from customers
 where active), ins as (insert into orders (customer_id) select Id
 from src returning id) select id
 from ins as "t1"
```

A data-modifying CTE can also feed a main `INSERT ... SELECT`: the `WITH` is hoisted to precede `INSERT`
(PostgreSQL requires the data-modifying statement at the top level):

```csharp
var source = dataSession
    .With("ins", dataSession.CreateInsertBuilder<IOrder>()
        .Value(x => x.CustomerId, 7)
        .Returning(x => new { x.CustomerId }))
    .From("ins");

dataSession.CreateInsertBuilder<IOrder>()
    .Values(source, r => new { r.CustomerId })
    .Insert();
```

```sql
-- PostgreSQL: WITH hoisted before the main INSERT
with ins as (insert into orders (customer_id) values (@p0) returning customer_id) insert into orders (customer_id) select "CustomerId"
 from ins as "t1"
```

The CTE body may also be an `UPDATE` or `DELETE` (`With(name, update)` / `With(name, delete)`); those
bodies carry their own statements, so they are shown with them — [Data modification (UPDATE)](19-update-statement.md)
and [Data modification (DELETE)](18-delete-statement.md).

A statement whose `WITH` contains a data-modifying CTE is never stored in the plan cache (it is
side-effecting). Other providers reject a data-modifying CTE body with `NotSupportedException`, because their
CTE body must be a `SELECT`. For general read CTEs see [Common table expressions](10-cte.md).

## Reading the generated key

To read the generated key, choose a terminal based on where its value comes from. Each returns an
[`InsertReturningBuilder<TEntity,TResult>`](xref:NextORM.Core.InsertReturningBuilder`2); read the result with
`Single()` or `ToList()` (see [Returning the inserted rows](#returning-the-inserted-rows)):

| Terminal | Selects | Requires |
|---|---|---|
| `ReturningIdentity(x => x.Id)` | a column named by the selector | the column is declared `Identity`; the provider has `RETURNING`/`OUTPUT` |
| `ReturningIdentity<long>()` | the provider's scalar identity function | `ISqlDialect.SupportsIdentityFunction` |
| `ReturningKey<long>()` | the key column resolved from metadata | the entity has a key; `RETURNING`/`OUTPUT` or the identity-function fallback |

The provider's native form is used:

| Provider | Column selector / key | Identity function |
|---|---|---|
| SQLite | `INSERT ... RETURNING id` | `SELECT last_insert_rowid()` |
| libSQL | `INSERT ... RETURNING id` | `SELECT last_insert_rowid()` |
| PostgreSQL | `INSERT ... RETURNING id` | `SELECT lastval()` |
| SQL Server | `OUTPUT inserted.id` | `SELECT SCOPE_IDENTITY()` (same batch as the insert) |
| MySQL / MariaDB | `SELECT LAST_INSERT_ID()` fallback | `SELECT LAST_INSERT_ID()` |
| ClickHouse | not expressible | not expressible |
| In-memory | not expressible | not expressible (read-only) |

```csharp
long fromColumn = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningIdentity(x => x.Id)
    .Single();

long fromFunction = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningIdentity<long>()
    .Single();

long fromMetadata = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .ReturningKey<long>()
    .Single();
```

```sql
-- PostgreSQL
-- ReturningIdentity(x => x.Id) and ReturningKey<long>() name the column:
insert into simple_entity (name) values (@p0) returning id
-- ReturningIdentity<long>() appends the provider's identity function in the same batch:
insert into simple_entity (name) values (@p0); select lastval()
```

* `ReturningIdentity(selector)` requires the selected column to be declared `Identity`; `ReturningKey<TKey>()`
  resolves the key from metadata (`[Key]`, `.Key()` or the `Id`/`<Type>Id` convention) and rejects an entity
  with no key or several keys.
* Where the provider has no `RETURNING`/`OUTPUT` (MySQL/MariaDB) an identity column falls back to
  `LAST_INSERT_ID()`; a non-identity key is rejected with `NotSupportedException` rather than returning the
  wrong value.
* `ReturningIdentity<TKey>()` never names a column: it appends the provider's identity function to the insert
  in the same batch, so SQL Server keeps `SCOPE_IDENTITY()` correct in the presence of triggers. Prefer the
  selector form there.
* ClickHouse and the in-memory provider throw `NotSupportedException`.

## Returning the inserted rows

Beyond the single generated key, `Returning()` materialises the rows the database actually wrote -
including identity and computed columns - through the provider's native `RETURNING`/`OUTPUT` form,
without a second `SELECT`:

```csharp
var row = session.CreateInsertBuilder<Order>()
    .Value(x => x.Name, "a")
    .Returning()
    .Single();                        // an Order carrying the generated Id

var projected = session.CreateInsertBuilder<Order>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .Single();                        // an anonymous { Id, Name }

var rows = session.CreateInsertBuilder<Order>()
    .Values([o1, o2])
    .Returning()
    .ToList();                        // IReadOnlyList<Order>, one entry per inserted row
```

* `Returning()` returns the whole mapped entity; `Returning(projection)` returns the projected shape.
  The projection may be the identity, a single mapped property, an anonymous type, a positional
  constructor or a member-init, and may only reference mapped properties.
* Terminals: `Single()`/`SingleAsync()` expect a single-row insert and throw
  `InvalidOperationException` on a batch; `ToList()`/`ToListAsync()` work
  for both and return `IReadOnlyList<TResult>`.
* The rows are materialised with the same projection pipeline as a query, so the entity form returns
  the entity and the projection form returns its shape.
* `ToSql()` renders the statement - including the `RETURNING`/`OUTPUT` list - without executing it.

| Provider | Form | Support |
|---|---|---|
| SQLite | `INSERT ... RETURNING <cols>` (3.35.0+) | yes |
| libSQL | `INSERT ... RETURNING <cols>` | yes |
| PostgreSQL | `INSERT ... RETURNING <cols>` | yes |
| SQL Server | `INSERT ... OUTPUT inserted.<cols>` (placed between the column list and `VALUES`) | yes |
| MySQL | — | `NotSupportedException` |
| MariaDB | — (the dialect is MySQL-based) | `NotSupportedException` |
| ClickHouse | — | `NotSupportedException` |
| In-memory | — (read-only) | `NotSupportedException` |

**Ordering.** The rows arrive in result-set order, but no provider guarantees that order matches the
input order of a multi-row insert (SQLite documents the output order as arbitrary). Treat
`ToList()` as an unordered set and do not rely on `rows[i]` matching input `i`.

**Interface entities.** On a provider that supports returning inserted rows, `Returning()` can
return the whole row as a [generated interface entity](../getting-started/03-entities-and-metadata.md#query-an-interface-entity).
If you only need selected columns, use a projection such as `Returning(x => new { x.Id, x.Name })`.

### Skip conflicting rows on PostgreSQL

Call `OnConflictDoNothing()` on the insert builder to let PostgreSQL skip conflicting rows,
including conflicts with concurrent inserts. You can use it with multi-row `VALUES` or with an
`INSERT ... SELECT` source:

```csharp
var inserted = session.CreateInsertBuilder<Order>()
    .Values([o1, o2])
    .OnConflictDoNothing()
    .Returning(x => new { x.Id, x.Name })
    .ToList();
```

`Returning()` and `Returning(projection)` include only rows inserted by this statement. Use
`ToList()` or `ToListAsync()` to accept an empty result if every row conflicts. To pass the inserted
rows to another statement on the server, use the returning insert as a data-modifying CTE.

## Return explicit row images on PostgreSQL 18

For a plain insert of a new row on PostgreSQL 18, use [raw SQL](14-raw-sql.md) with `INSERT ... RETURNING old.column, new.column`. There is no previous row: `old.column` is SQL NULL. The `new` image contains the inserted values. Map the old value to a nullable property. Ordinary builder `Returning` still returns the inserted values. Raw SQL does not apply NextORM global query filters; include any required constraints in the statement and bind values with `ProcedureParameter`:

```csharp
using var result = context.ExecuteRaw(
    "INSERT INTO orders (id, amount) VALUES (@id, @amount) " +
    "RETURNING old.amount AS before_amount, new.amount AS after_amount",
    new ProcedureParameter("id", 1), new ProcedureParameter("amount", 15));
var images = result.Read<InsertImages>();
```

```csharp
public sealed class InsertImages
{
    [System.ComponentModel.DataAnnotations.Schema.Column("before_amount")]
    public int? BeforeAmount { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.Column("after_amount")]
    public int AfterAmount { get; set; }
}
```

## Writing the modified rows into a table (`OUTPUT INTO`)

SQL Server can write the modified rows into an existing table instead of (or in addition to) returning
them to the client, through the `OUTPUT ... INTO <target>(columns)` form. Start from a returning
builder and call `OutputInto(targetTable)`:

```csharp
// write the inserted rows into audit_log; nothing is returned to the client
var written = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputInto("audit_log")
    .Execute();                       // int: affected-row count

// write into audit_log and also return the same rows to the client (second OUTPUT)
var rows = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputIntoThenOutput("audit_log")
    .ToList();                        // IReadOnlyList<{ Id, Name }>
```

```sql
-- SQL Server
insert into simple_entity (name) output inserted.id, inserted.name into audit_log (id, name) values (@p0)

insert into simple_entity (name) output inserted.id, inserted.name into audit_log (id, name) output inserted.id, inserted.name values (@p0)
```

* `OutputInto(...)` returns an [`OutputIntoBuilder`](xref:NextORM.Core.OutputIntoBuilder)
  whose only terminals are `Execute()`/`ExecuteAsync()` (affected-row count) and `ToSql()`. It has no row
  terminals, because nothing reaches the client.
* `OutputIntoThenOutput(...)` returns the ordinary returning builder, so `Single()`/`ToList()` still work;
  the statement carries both the `INTO` and the client `OUTPUT` clauses.
* The target is an explicit table name that must already exist with columns that have the same names as
  the selected output columns (the selected column list is reused as the target column list); the target
  name and columns are quoted like any other identifier.
* The same two methods are available on the `UPDATE` and `DELETE` returning builders (a `DELETE` reads the
  removed row through the `deleted` alias). A target name that is null or empty, or the identity-function
  form (`ReturningIdentity<TKey>()`, which selects no column), throws.

### Writing into a table variable (`OutputIntoTableVariable`)

The target may also be a **table variable** declared in the same batch. Call
`OutputIntoTableVariable(variableName, columnDefinitions)` instead of `OutputInto`; nextorm emits the
declaration, the DML and the read-back as one batch, so the variable is still in scope when the rows are
read:

```csharp
var sql = session.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Name, "a")
    .Returning(x => new { x.Id, x.Name })
    .OutputIntoTableVariable("@t", "id bigint, name nvarchar(100)")
    .ToSql();
```

```sql
-- SQL Server (one batch)
declare @t table (id bigint, name nvarchar(100)); insert into simple_entity (name) output inserted.id, inserted.name into @t (id, name) values (@p0); select id, name
 from @t
```

The same method is available on the `UPDATE` and `DELETE` returning builders (a `DELETE` reads the
removed row through the `deleted` alias), keyed to the mutation the same way as `OutputInto`.

* `variableName` must be a bare table-variable name: `@` followed by a letter or underscore and then
  letters, digits and underscores (`@[A-Za-z_]\w*`). A bracketed or quoted identifier (`[@t]`, `"@t"`)
  is an existing table, not a variable, and is rejected with `ArgumentException`; so is a name without
  the leading `@`, and a null or empty declaration.
* `columnDefinitions` is the **caller-supplied, trusted** body of the `DECLARE @t TABLE (...)` text. It
  is embedded verbatim in the SQL and is **not** a parameter and **not** validated or escaped — never
  pass user input there. The declared columns are ordinary storage columns: nextorm does not copy
  `IDENTITY`, `COMPUTED` or `DEFAULT` markers from the source, so a generated identity value is simply
  stored into the plain declared column.
* The selected output columns are reused as the target and read-back column list, so the declared
  columns must have the same names and compatible types. The read-back selects exactly those mapped
  columns — never `SELECT *`.
* No row order is guaranteed: the rows arrive in whatever order the engine writes them into the
  variable, so treat the read-back as an unordered set.
* `OutputIntoTableVariable(...)` returns the same [`OutputIntoBuilder`](xref:NextORM.Core.OutputIntoBuilder)
  as `OutputInto`, with the same terminals `Execute()`/`ExecuteAsync()` (the DML affected-row count) and
  `ToSql()` — there are no row terminals. The batch's final `SELECT` is what a raw execution reads back;
  `Execute()` discards that row set, and the read-back offers no `@@ROWCOUNT`/rows-affected handle of its
  own.
* Only SQL Server implements `ISqlDialect.SupportsOutputInto`; every other provider throws
  `NotSupportedException` when the statement renders.

The three forms differ in where the modified rows go and what reaches the client:

| Form | Target | Returns to the client | Terminals |
|---|---|---|---|
| `OutputInto(targetTable)` | An existing table that must already be present | Nothing | `Execute()`/`ExecuteAsync()` (affected-row count), `ToSql()` |
| `OutputIntoThenOutput(targetTable)` | An existing table | The modified rows (second `OUTPUT`) | `Single()`/`ToList()`/… plus `ToSql()` |
| `OutputIntoTableVariable("@t", definitions)` | A table variable declared in the same batch | The read-back rows of the final `SELECT`, visible to a raw execution (`Execute()` discards them) | `Execute()`/`ExecuteAsync()` (affected-row count), `ToSql()` |

### Batch-scoped capture (`BatchBuilder.OutputIntoTableVariable`)

The fluent form above owns the mutation: it declares the variable, writes the modified rows into it and
appends an automatic `SELECT` read-back that its terminals then discard. When the captured rows are
needed by a **later statement of the same batch** — to filter, join, aggregate or return them — register
the capture on the batch instead and compose an ordinary query over it:

```csharp
public sealed class CapturedRow
{
    public long Id { get; set; }
    public string? Name { get; set; }
}

var batch = session.CreateBatchBuilder();

batch.OutputIntoTableVariable(
    session.CreateInsertBuilder<ISimpleEntity>()
        .Value(x => x.Name, name)
        .Returning(x => new CapturedRow { Id = x.Id, Name = x.Name }),
    "@t",
    "id bigint, name nvarchar(100)");

var rows = batch
    .Query(batch.FromOutput<CapturedRow>("@t")
        .Where(r => r.Id > minId)
        .OrderBy(r => r.Name)
        .Select(r => new CapturedRow { Id = r.Id, Name = r.Name }))
    .ToList();
```

```sql
-- SQL Server (one batch, one round trip)
declare @t table (id bigint, name nvarchar(100)); insert into simple_entity (name) output inserted.id, inserted.name into @t (id, name) values (@p0); select id, name
 from @t as [t1]
 where (t1.id > @b1_minId)
 order by t1.name
```

* **One capture overload per mutation kind.** `BatchBuilder.OutputIntoTableVariable(...)` accepts an
  `InsertReturningBuilder<TEntity, TResult>`, an `UpdateReturningBuilder<TEntity, TResult>`, a
  `DeleteReturningBuilder<TEntity, TResult>` or a `MergeReturningBuilder<TEntity, TResult>`; the captured
  row shape is the mutation's `Returning(...)` projection (`Returning()` captures the whole mapped
  entity). A `DELETE` reads the removed rows through the `deleted` alias.
* **Batch-only visibility.** The table variable exists only inside the batch that declares it.
  `FromOutput<TResult>(name)` and `FromOutputTable(name)` are accepted only by that batch's
  `Query`/`AddQuery`, and only for a capture registered *earlier* on the same builder. Reading the source
  outside its owning batch is refused with `NotSupportedException` (`batch output source`) before a
  command is allocated; a name never captured on this batch, a duplicate capture name, or a mutation bound
  to another context is rejected with `InvalidOperationException`/`ArgumentException` while the batch is
  composed.
* **Two source forms.** `FromOutput<TResult>("@t")` is a typed source: `TResult` must be exactly the
  capture's projection type (use a named class or record, not an anonymous type), and the ordinary
  operators — `Where`, `OrderBy`, `Join`, `GroupBy`, `Limit` — apply. `FromOutputTable("@t")` is a
  [`TableAlias`](xref:NextORM.Core.TableAlias)-based source (`t["id"].AsInt`), which is the practical
  choice for an anonymous projection, a join or an aggregate.
* **No automatic read-back, no extra result set.** The capture step emits only
  `DECLARE @t TABLE (...); <mutation> OUTPUT ... INTO @t (...)`; the composed query **is** the read-back.
  The whole batch — capture plus every composed query — is a single server round trip (the naive shape,
  capture into a real table and then `SELECT` it, needs two).
* **Per-step parameter isolation.** Every step's captured variables carry a per-step `b{i}_` prefix
  (`@b0_min`, `@b1_min`, …), so the same closure member name in two steps never collapses into one
  placeholder; a mutation's own bound values continue a single batch-wide `@p0…` sequence.
* **Order is explicit.** The table variable has no order of its own: a composed query returns rows in
  whatever order the engine produces unless you add `OrderBy(...)`.
* **The definitions are trusted SQL.** `columnDefinitions` is embedded verbatim in the
  `DECLARE @t TABLE (...)` text and is never parameterised or validated; the caller's declaration names
  are reused as the `INTO` column list, positionally against the mutation's projection order. The
  declaration must match the returning projection **by position and count** (a name and a compatible type
  per column) — a mismatch is a database error, not a client-side diagnostic. Never pass user input there.
* **Provider and form gates.** Only SQL Server implements `ISqlDialect.SupportsOutputInto`; every other
  provider refuses the capture with `NotSupportedException`, and a mutation whose projection yields no
  output column (the parameterless `ReturningIdentity<TKey>()`) is refused the same way. PostgreSQL keeps
  its own [data-modifying CTE](#data-modifying-cte-postgresql) route for reading modified rows, and this
  API refuses it. For `MERGE`, see [batch table-variable capture](21-merge-statement.md#capturing-the-merged-rows-batch-only)
  or [standalone capture into an existing table](21-merge-statement.md#capture-merged-rows-in-an-existing-table).

## Bulk insert

Writing a whole set — native bulk paths, chunking, `Returning`, `IgnoreDuplicates` and `KeepIdentity` —
is documented in its own guide: [Bulk insert](22-bulk-insert.md).

## Upsert and MERGE

The same builder family also writes rows through a `MERGE`: a portable **key upsert** (`OnKeys()` + `WhenMatchedUpdate()` + `WhenNotMatchedInsert()`, rendered as `INSERT ... ON CONFLICT` / `ON DUPLICATE KEY` / `MERGE`) and a general **full `MERGE`** with `WHEN MATCHED`/`WHEN NOT MATCHED` branches, arbitrary conditions, `THEN DELETE`/`THEN DO NOTHING` and `RETURNING`/`OUTPUT`. Both start from `session.CreateMergeBuilder<TEntity>()` and are documented in their own guide:

- [Data merging (MERGE / upsert)](21-merge-statement.md)

Under an active [global query filter](../advanced/query-filters.md), the portable **key upsert** on `ON CONFLICT` (PostgreSQL, SQLite) and `ON DUPLICATE KEY` (MySQL, MariaDB) **refuses** with `NotSupportedException`, because those forms cannot carry a target predicate; `IgnoreFilters()` restores the native upsert. The full `MERGE` form filters its target instead (see [Write-target isolation](../advanced/query-filters.md#write-target-isolation)).

## Inspecting the SQL

[`ToSql()`](xref:NextORM.Core.InsertBuilder`1.ToSql) renders the parameterised SQL a plain
`Insert()` would execute, without opening a connection. It is useful for diagnostics and for
SQL-generation tests.

```csharp
var sql = session.CreateInsertBuilder<ISimpleEntity>().Value(x => x.Name, "a").ToSql();
// insert into simple_entity (name) values (@p0)
```

## Provider and capability summary

| Provider | `INSERT ... VALUES` | Generated key | Returns rows | Notes |
|---|---|---|---|---|
| SQLite | yes | `RETURNING` (also `last_insert_rowid()`) | yes | |
| libSQL | yes | `RETURNING` (also `last_insert_rowid()`) | yes | |
| PostgreSQL | yes | `RETURNING` | yes | |
| SQL Server | yes | `OUTPUT inserted.<col>` | yes | |
| MySQL | yes | `LAST_INSERT_ID()` | — | no `RETURNING` |
| MariaDB | yes | `LAST_INSERT_ID()` | — | `RETURNING` (10.5+) is not used |
| ClickHouse | yes (small batches) | — | — | bulk uses the portable `INSERT ... VALUES` path; bound it with `MaxBatchSize` |
| In-memory | — | — | — | read-only context; `NotSupportedException` |

`INSERT ... VALUES` itself is cross-provider and ungated: the same `CreateInsertBuilder<T>()` API works on every
SQL provider. Only the generated-key form differs, and a provider that cannot express it rejects
`ReturningIdentity`/`ReturningKey` with `NotSupportedException` instead of emitting invalid SQL.
SQL Server additionally writes the modified rows into an existing table with `OUTPUT INTO`, and into a
same-batch table variable for a later statement of the same batch; see
[Writing the modified rows into a table](#writing-the-modified-rows-into-a-table-output-into) and
[Batch-scoped capture](#batch-scoped-capture-batchbuilderoutputintotablevariable).

## Notes and limitations

* **Values are parameters.** A constant passed to `Value(...)` is never inlined; it becomes a named
  parameter (`@p0`, `$p0`, ...) bound on execution.
* **`null` overloads.** `Value(x => x.Name, null)` is ambiguous between the value and the column-expression
  overload; cast the literal: `Value(x => x.Name, (string?)null)`.
* **Key upsert and full `MERGE`** — `ON CONFLICT`/`ON DUPLICATE KEY`/`MERGE` key upsert **is** implemented
  (see [Upsert (key merge)](21-merge-statement.md#upsert-key-merge)), and a full `MERGE` with
  `WHEN MATCHED`/`WHEN NOT MATCHED`/`WHEN NOT MATCHED BY SOURCE` branches is available on SQL Server and
  PostgreSQL 15+ (see [Full MERGE](21-merge-statement.md#full-merge)). `INSERT ... SELECT` **is** implemented
  (see *A batch from a query* above). (An all-defaults row *is* supported: see [Writing values](#writing-values).)
* **Mutations are not prepared or plan-cached.** Optimisation in nextorm targets read-only queries
  only (`PrepareBuffered`, the implicit plan cache, benchmarks); a mutation always renders and executes one
  command per call.
* **Affected-row count.** `Insert()`/`InsertAsync()` return the number of rows the provider reports.
  ClickHouse does not report one for `INSERT ... VALUES`, so it returns `0` even though the row is
  written — do not use the count to confirm a ClickHouse insert.
* **Chunking a large batch.** `CreateInsertBuilder<T>()` writes one statement; use
  [Bulk insert](22-bulk-insert.md) for a whole set, including optional chunking
  (`MaxBatchSize`/`MaxParameters`/`MaxSqlLength`) and native bulk paths.
* **Global query filters are not injected into the target.** A filter declared for the entity type is
  never added to the `INSERT`; instead the written values are validated against the target's active
  filters before execution and a violation raises `QueryFilterException`. `IgnoreFilters` on the builder
  disables them from validation too. On the key-upsert providers that cannot express a target predicate
  (`ON CONFLICT` / `ON DUPLICATE KEY`) an active filter makes the upsert **refuse** with
  `NotSupportedException`; `IgnoreFilters()` restores it, and the full `MERGE` form filters the target
  instead. See
  [INSERT and MERGE (validation)](../advanced/query-filters.md#insert-and-merge-validation) and
  [Write-target isolation](../advanced/query-filters.md#write-target-isolation).
* The in-memory provider is query-only: `INSERT`/`UPDATE`/`DELETE` and the full `MERGE` throw `NotSupportedException`; only the key-upsert merge is applied to the registered sequence in the context.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DWR-001`](../features/index.md#dwr-001) | Insert a row with an explicit key |
| [`DWR-008`](../features/index.md#dwr-008) | Return rows after insert (`Returning`) |
| [`DWR-011`](../features/index.md#dwr-011) | Write modified rows into a table (`OutputInto`) |

## See also

- [Data merging (MERGE / upsert)](21-merge-statement.md)
- [Bulk insert](22-bulk-insert.md)
- [Global query filters](../advanced/query-filters.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)
- [Provider overview](../connecting-providers/overview.md)
- [API reference](../advanced/api-reference.md)

## PostgreSQL 19: insert or return an existing row

Configure the PostgreSQL dialect for version 19 or later. Select the columns of an existing unique index as the conflict key. The statement inserts or selects atomically; it never issues an UPDATE to retrieve the conflicting row.

```csharp
var result = db.CreateInsertBuilder<Account>()
    .Value(a => a.Email, email)
    .Value(a => a.Enabled, true)
    .Returning(a => new { a.Id, a.Email })
    .OnConflictDoSelect(a => a.Email)
    .ToList();
```

To return only enabled accounts on conflict, pass `a => a.Enabled` as the second argument. The condition applies only to the existing row. If the condition is false or NULL, the conflict returns no rows; use `ToList()` when an empty result is expected. Lock modes are `None`, `Update`, `NoKeyUpdate`, `Share`, and `KeyShare`. PostgreSQL can take a requested lock even when the condition prevents returning the row. Nextorm rejects targets with global query filters to avoid exposing a hidden row.
