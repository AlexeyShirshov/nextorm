# Executing statements in one batch

> A physical batch sends several statements to the database as **one round trip on one server session**. Build an ordinary single-session batch with [`BatchExtensions.CreateBatchBuilder`](xref:NextORM.Core.BatchExtensions). A call to `ExecuteVariantBatch` sends one physical batch per connection group, so the call can span more than one session.

**Prerequisites:** [Materializing a query into a table](20-create-table-as.md) · [Transactions](23-transactions.md) · [Provider overview](../connecting-providers/overview.md)

## Why a batch

Sending each statement as a separate command costs a round trip. With a connection-level pooler such as PgBouncer in `transaction` mode, the next query can also land on a different backend. If one statement prepares data for another, or a later query must see a mutation, separate commands can break that dependency.

Keeping a client connection open does not by itself pin a server session. An explicit transaction does: PgBouncer pins a backend for the full `BEGIN … COMMIT`, which makes a transaction the right choice when several queries must read the table. If you only need to run statements in sequence and read the result, a **batch** keeps them on one session in one round trip without opening a transaction. The statements travel together, so each can see the preceding statement’s result.

Choose a batch form based on the result you need:

| Goal | Use |
|---|---|
| Materialize a temporary table and read it in one call | `CreateBatchBuilder()` with `CreateTempTable(...)` and `Query(...)` |
| Reuse a declarative temporary-table source across terminal calls | `AsTempTable()` and read it through `From(...)`; each read materializes it again |
| Run ordered materialization, DML, or raw steps before one query | `CreateBatchBuilder()` with `Query(...)` as the final step |
| Return several result sets | `AddQuery<TResult>(...)` and `Execute()` |

Materialising and immediately reading back is a common case but not the only one. `ToTempTable("recent_orders")` creates the table, so it can be read back with `From("recent_orders")`:

```csharp
ctx.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .ToTempTable("recent_orders");

var orders = ctx.From("recent_orders")
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

Those are **two commands**, which a connection-level pooler can route to different backends, making the read fail with `relation "…" does not exist`. The materialisation and the reading query go into one batch instead:

```csharp
var orders = ctx.CreateBatchBuilder()
    .CreateTempTable("recent_orders", ctx.From<IOrder>()
        .Where(x => x.Total > minTotal)
        .Select(x => new { x.Id, x.Total }))
    .Query(ctx.From("recent_orders")
        .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") }))
    .ToList();
```

Renders as one batch:

```sql
-- PostgreSQL
create temporary table recent_orders as select id, total
 from orders
 where (total > @b0_minTotal);
select id, total
 from recent_orders
```

`Query<TResult>` returns the `BatchQuery<TResult>` terminal:

| Member | Effect |
|---|---|
| `ToList()` | Executes the batch and returns the result rows. |
| `ToListAsync(cancellationToken = default)` | Asynchronous twin of `ToList`. |
| `ToAsyncEnumerable(cancellationToken = default)` | Streams the result rows; the reader stays open for the whole batch, so the batch runs when enumeration starts and holds the connection until it completes. |
| `ToSql()` | Renders the batch (statements joined with `;`) without executing it. |

## Lazy temporary tables

A lazy temporary table from [`AsTempTable`](20-create-table-as.md#lazy-temporary-tables-astemptable) expresses this batch declaratively. Building the source executes nothing; reading it through `From(...)` compiles the materialisation and the read into one batch. This is useful when you read the same materialisation more than once or across terminal calls: each read materialises it again, so a pooler cannot route the read to a backend without the table.

```csharp
var source = ctx.From<IOrder>()
    .Where(x => x.Total > minTotal)
    .Select(x => new { x.Id, x.Total })
    .AsTempTable();   // nothing executed

var orders = ctx.From(source)   // DROP + CREATE TEMP + read, one batch
    .Select(t => new { Id = t.GetInt32("id"), Total = t.GetDecimal("total") })
    .ToList();
```

Each read prepends a `DROP TABLE IF EXISTS` so the batch is self-contained and repeatable:

```sql
-- PostgreSQL
drop table if exists __nextorm_temp_xxxxxxxx;
create temporary table __nextorm_temp_xxxxxxxx as select id, total
 from orders
 where (total > @b0_minTotal);
select id, total
 from __nextorm_temp_xxxxxxxx
```

`ToBatchSql()` renders the batch without executing it. Each terminal (`ToList`, `First`, `Single`, `Count`, `Any`, `ToAsyncEnumerable`, …) executes it. If a lazy source reads another lazy source, nextorm materialises the tables in dependency order before running the read. It re-renders the read command on every execution, so the command is not stored in the plan cache (batch plans are not cached) and captured variables become parameters as usual.

`AsTempTable` is available exactly where `CreateTempTable` is — PostgreSQL, SQLite, MySQL and MariaDB; SQL Server (use `CreateTable` with a `#`-prefixed name), ClickHouse and the in-memory context reject it when the query renders.

## Building a batch directly

`ctx.CreateBatchBuilder()` returns a `BatchBuilder` for more than one statement, a side-effecting DML or raw SQL step, or an explicit order.

The diagram shows how a terminal call or a prepared handle runs the batch in one driver call, while `ToSql()` previews the SQL without sending it.

[![A terminal renders SQL; Prepare builds a reusable plan. Both execution paths submit one DbBatch or DbCommand before reading results. Multiple result sets are buffered; a single result set can also stream. ToSql only renders SQL.](../assets/diagrams/nextorm-batch-execution.svg)](../assets/diagrams/nextorm-batch-execution.svg)

Materialisation + read:

```csharp
var rows = ctx.CreateBatchBuilder()
    .CreateTempTable("recent_orders", ctx.From<IOrder>().Where(x => x.Total > minTotal).Select(x => new { x.Id, x.Total }))
    .CreateTempTable("recent_ids", ctx.From("recent_orders").Select(t => new { Id = t.GetInt32("id") }))
    .Query(ctx.From("recent_ids").Select(t => new { Id = t.GetInt32("id") }))
    .ToList();
```

```sql
-- PostgreSQL
create temporary table recent_orders as select id, total
 from orders
 where (total > @b0_minTotal);
create temporary table recent_ids as select id
 from recent_orders;
select id
 from recent_ids
```

Replacing a persistent table — `CreateTable` with `DropExisting` drops it first, so the step can run again instead of failing on the second run:

```csharp
var rows = ctx.CreateBatchBuilder()
    .CreateTable("order_archive", ctx.From<IOrder>().Select(x => new { x.Id, x.Total }),
        o => o.DropExisting())
    .Query(ctx.From("order_archive").Select(t => new { Id = t.GetInt32("id") }))
    .ToList();
```

```sql
-- PostgreSQL
drop table if exists order_archive;
create table order_archive as select id, total
 from orders;
select id
 from order_archive
```

`DropExisting` is valid only for a persistent `CreateTable` (a `CreateTempTable` is session-scoped and rejects it) and cannot be combined with `IfNotExists`.

Mutation + read — the query observes the update on the same session:

```csharp
var updated = ctx.CreateBatchBuilder()
    .Update(ctx.CreateUpdateBuilder<IOrder>().Set(x => x.Status, "shipped").Where(x => x.Id == id))
    .Query(ctx.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
    .ToList();
```

```sql
-- PostgreSQL
update orders set status = @p0 where (id = @b0_id);
select id, status
 from orders
 where (id = @b1_id)
```

Upsert + read — a typed upsert step writes the rows and the trailing query reads their final state on the same session. `Merge(merge)` takes the same `MergeBuilder` as a standalone upsert (see [Data merging](21-merge-statement.md)); the builder's own `Merge()` terminal is never called — the batch runs the statement. The mapping variant the builder was created with is preserved (a bucket variant writes that bucket's table), and source values are bound parameters, never interpolated into the SQL text:

```csharp
var rows = ctx.CreateBatchBuilder()
    .Merge(ctx.CreateMergeBuilder<IOrder>()
        .Using(new Order { Id = id, Status = "shipped" })
        .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert())
    .Query(ctx.From<IOrder>().Where(x => x.Id == id).Select(x => new { x.Id, x.Status }))
    .ToList();
```

```sql
-- PostgreSQL
insert into orders (id, status) values (@p0, @p1) on conflict (id) do update set status = excluded.status;
select id, status
 from orders
 where (id = @b0_id)
```

On PostgreSQL the batch travels as one native `NpgsqlBatch` in a single exchange on one backend session, so later steps see earlier writes; with no explicit transaction open, its implicit transaction rolls the whole physical batch back when a step fails — no caller-managed transaction is required.

* `CreateTempTable(name, source, options?)` and `CreateTable(name, source, options?)` add materialisations, in order, any number. Options can be passed as `CreateTableOptions` or as a `CreateTableOptionsBuilder` callback (`o => o.DropExisting()`); a persistent `CreateTable` with `DropExisting` prepends a `DROP TABLE IF EXISTS` so the step replaces an existing table.
* `Insert(insert)`, `Update(update)`, `Delete(delete)`, `Truncate(truncate)` and `Merge(merge)` add a side-effecting DML statement, in order, any number. They take the same builders as `ctx.CreateInsertBuilder<T>()`, `ctx.CreateUpdateBuilder<T>()`, `ctx.CreateDeleteBuilder<T>()`, `ctx.CreateTruncateBuilder<T>()` and `ctx.CreateMergeBuilder<T>()`; the builder's terminal (`Insert()`, `Update()`, …, `Merge()`) is never called — the batch runs it. `Merge(merge)` is the non-returning upsert step above: a merge that returns rows (`Returning(...)`) still enters a batch only through the capture form below.
* `OutputIntoTableVariable(mutation, "@t", definitions)` adds a **capture** step: one statement that declares a table variable and writes the mutation's returned rows into it (`DECLARE @t TABLE (...); <DML> OUTPUT ... INTO @t (...)`). Unlike the fluent `Returning(...).OutputIntoTableVariable(...)` on the mutation itself, this form appends no automatic read-back and produces no result set of its own: the captured rows are read by the batch's own queries through `FromOutput<TResult>`/`FromOutputTable`, so they can be filtered, joined or aggregated before the batch returns them. SQL Server only; a name that is unknown or captured twice on the batch is refused when the batch is composed.
* `Raw(sql)` adds a verbatim, side-effecting SQL step, in order, any number: the text is emitted unchanged and no parameters are bound. The parameterized overload `Raw(sql, parameters)` keeps the text verbatim and binds the supplied input parameters by name. Both forms follow the same ordering rule as the other side-effecting steps — they must precede `Query`/`AddQuery` (see [Raw steps](#raw-steps)).
* `Query<TResult>(query)` adds the single result-bearing query and returns the terminal; it must be the last statement. A second `Query`, or any statement after `Query`, throws `InvalidOperationException`. To carry several result sets use `AddQuery<TResult>` and `Execute`/`ExecuteAsync` instead (see [Multiple result sets](#multiple-result-sets)).
* Every statement must be built from the batch's own context; a statement bound to a different `IDataContext` is rejected with `ArgumentException`.

For SQL Server examples using a join to select the rows to change, see
[Capture rows from UPDATE or DELETE with JOIN](#capture-rows-from-update-or-delete-with-join).

To build an insert or a final query inline, pass a lambda. `Insert<TEntity>` passes a typed
insert builder to its lambda, and `Query` passes the batch's context. C# infers the result type
from the query, even for an anonymous projection. The lambdas run when you add the steps, so
return the configured builder or query rather than executing it. With the customer mapping and
sample data from the [SQLite quickstart](../getting-started/02-quickstart.md), run this batch
against an empty `customers` table:

```csharp
var rows = ctx.CreateBatchBuilder()
    .Insert<ICustomer>(insert => insert
        .Values(customers, customer => new { customer.Id, customer.Name }))
    .Query(db => db.From<ICustomer>()
        .OrderBy(customer => customer.Id)
        .Select(customer => new { customer.Id, customer.Name }))
    .ToList();
```

Parameters are numbered across the whole batch, and a captured variable used by more than one statement gets a per-statement prefix (`b0_`, `b1_`, …), so placeholder names never collide — including in the `;`-joined form. A captured variable referenced twice within the same statement keeps a single parameter entry.

A capture step plus a composed query is the batch-native way to turn a mutation's `OUTPUT` into a query in the same round trip (SQL Server only — see [Batch-scoped capture](17-insert-statement.md#batch-scoped-capture-batchbuilderoutputintotablevariable)):

```csharp
public sealed class CapturedOrder
{
    public long Id { get; set; }
    public string? Status { get; set; }
}

var batch = ctx.CreateBatchBuilder();
batch.OutputIntoTableVariable(
    ctx.CreateUpdateBuilder<IOrder>()
        .Set(x => x.Status, "shipped")
        .Where(x => x.Id == id)
        .Returning(x => new CapturedOrder { Id = x.Id, Status = x.Status }),
    "@t",
    "id bigint, status nvarchar(50)");

var shipped = batch
    .Query(batch.FromOutput<CapturedOrder>("@t")
        .OrderBy(r => r.Id)
        .Select(r => new CapturedOrder { Id = r.Id, Status = r.Status }))
    .ToList();
```

```sql
-- SQL Server
declare @t table (id bigint, status nvarchar(50)); update orders set status = @p0 output inserted.id, inserted.status into @t (id, status) where (id = @b0_id); select id, status
 from @t as [t1]
 order by t1.id
```

The capture emits no automatic read-back and adds no result set: the declaration travels with the mutation, and the composed query is an ordinary batch query step, so the whole operation is still one round trip.

The SQL blocks above are the PostgreSQL rendering. By default `ToSql()` prints the statements on one line separated by `; `; enable `DataContextBuilder.UseMultilineBatchSql()` to render each statement on its own line, as shown here. `UseMultilineBatchSql()` controls only the **separation between statements** — it is not a clause-layout switch: the newline before `FROM`/`JOIN` inside each statement is emitted unconditionally by the statement writer (see [Limitations](../advanced/limitations.md)). SQL Server renders the same pair differently — there is no `CREATE TEMPORARY TABLE ... AS SELECT` and `CreateTempTable` throws `NotSupportedException`, so a temporary target is created with `CreateTable` and a `#`-prefixed name:

```sql
-- SQL Server
select id, total into #recent_orders
 from orders
 where (total > @b0_minTotal);
select id, total
 from #recent_orders
```

## Read an existing table after `OUTPUT INTO`

On SQL Server, add an `OutputInto(tableName)` mutation to the batch with `batch.OutputInto(...)`.
Add an ordinary query on the same table with the same context:

```csharp
const string target = "capture_log";
var batch = ctx.CreateBatchBuilder();
batch.OutputInto(ctx.CreateInsertBuilder<ISimpleEntity>()
    .Value(x => x.Id, id).Returning(x => new { x.Id }).OutputInto(target));
var rows = batch.Query(ctx.From(target)
    .Where(row => row.GetInt32("id") >= minimumId)
    .Select(row => row.GetInt32("id"))).ToList();
```

The equivalent SQL batch uses `@id` and `@minimumId` for the two bound values.
This example assumes `ISimpleEntity` maps to `simple_entity`:

```sql
insert into simple_entity (id)
output inserted.id into capture_log (id)
values (@id);

select id
from capture_log
where id >= @minimumId;
```

Create the target beforehand with columns matching the output projection, and follow SQL Server's
`OUTPUT INTO` target restrictions. The write and the query are sent together. The query reads all
visible rows matching its filter, including rows already in the table. It does not track which rows
this mutation captured. `FromOutput<TResult>` still reads only a table variable registered on the
same batch. Insert filter validation, when configured, follows the ordinary batch insert rules and
may run a separate precheck.

## Use a typed SQL Server table variable

Use `DeclareTableVariable<T>` to declare an empty table variable (`DECLARE @name TABLE`)
in an ordinary SQL Server batch. NextORM derives its columns from the mapped properties
of `T`. To override the declaration without changing the entity mapping, use
`schema.Property(...)` with `HasName`, `IsNullable`, `HasLength`, or `DecimalPrecision`.
Use the returned handle only with the batch that declared it. Add declarations and writes
before the first `Query` or `AddQuery`.

The following example assumes `ctx` is a SQL Server data context and `dbo.MyProc`
takes an `int` input named `@p` and returns a single row with two `int` columns
containing `@p` and `@p + 10`, in that order. To combine that result with literal
values and rows from a query, add the three inserts to the same batch:

```csharp
var batch = ctx.CreateBatchBuilder();
var variable = batch.DeclareTableVariable<BatchRow>("r");
var insert = batch.InsertInto(variable, x => new { x.Id, x.Value });
insert.FromProcedure("dbo.MyProc",
    new ProcedureParameter("p", 42, DbType: System.Data.DbType.Int32));
insert.FromValues(new BatchRow { Id = 1, Value = 10 });
insert.FromSelect(batch.From(variable).Where(x => x.Id == 1)
    .Select(x => new { Id = x.Id + 1, x.Value }));

var query = batch.From(variable).OrderBy(x => x.Id).Select(x => x.Id);
var ids = batch.Query(query).ToList(); // 1, 2, 42

public sealed class BatchRow
{
    public int Id { get; set; }
    public int Value { get; set; }
}
```

The equivalent SQL batch uses `@input` for the bound procedure argument (`42`).
The other values are shown as literals for readability:

```sql
declare @r table (id int not null, [value] int not null);

insert into @r (id, [value])
exec dbo.MyProc @p = @input;

insert into @r (id, [value])
values (1, 10);

insert into @r (id, [value])
select id + 1, [value]
from @r
where id = 1;

select id from @r order by id;
```

`FromProcedure` generates `INSERT … EXEC` and binds the supplied scalar input
parameters. The procedure must return one result set with columns compatible with the
`InsertInto` selector in that order. SQL Server matches by position, so result column
names can differ. SQL Server doesn't allow nested `INSERT … EXEC`. `FromValues` adds
one row, and `FromSelect` matches the source projection to the target columns by position.
Use `batch.Update(...)` or `batch.Delete(...)` with the handle to modify matching rows.

`batch.From(variable)` also works as a join source. To return several result sets,
replace the `batch.Query(query).ToList()` line with `AddQuery` and `Execute`:

```csharp
var other = batch.DeclareTableVariable<BatchRow>("s");
batch.InsertInto(other, x => new { x.Id, x.Value })
    .FromValues(new BatchRow { Id = 42, Value = 20 });

batch.AddQuery(query);
batch.AddQuery(batch.From(variable)
    .Join(batch.From(other), (left, right) => left.Id == right.Id)
    .Select(x => x.Item1.Value + x.Item2.Value));

var result = batch.Execute();
var ids = result.Read<int>();     // 1, 2, 42
var totals = result.Read<int>();  // 72
```

In the SQL batch, replace the final `SELECT` with these statements. The first
`SELECT` returns `1, 2, 42`, and the second returns `72`:

```sql
declare @s table (id int not null, [value] int not null);
insert into @s (id, [value]) values (42, 20);

select id from @r order by id;

select r.[value] + s.[value]
from @r as r
inner join @s as s on r.id = s.id;
```

## Read procedure results through a typed temporary table

If a SQL Server procedure or query needs a local temporary table (`#r`) rather
than a table variable, call `CreateTempTable<T>` with the table name. This
overload creates an empty table from the mapped properties of `T`. To set a
column's SQL definition for this table only, use the schema callback.

For a `dbo.MyProc` that accepts `@p int` and returns a result set with compatible
`int` and `decimal` columns in that order, insert the rows and read their IDs
in the same batch:

```csharp
var batch = ctx.CreateBatchBuilder();
var table = batch.CreateTempTable<ProcRow>("#r", schema =>
    schema.Property(x => x.Total).DecimalPrecision(18, 2));
batch.InsertInto(table, x => new { x.Id, x.Total })
    .FromProcedure("dbo.MyProc",
        new ProcedureParameter("p", 42, DbType: System.Data.DbType.Int32));
var rows = batch.Query(batch.From(table).Select(x => new { x.Id })).ToList();

public sealed class ProcRow
{
    public int Id { get; set; }
    public decimal Total { get; set; }
}
```

The SQL batch checks that the name is free, then runs the equivalent of:

```sql
create table #r (id int not null, total decimal(18,2) not null);
insert into #r (id, total) exec dbo.MyProc @p = @input;
select id from #r;
```

`@input` represents the bound value `42`. Use the handle only within the batch
that created it. SQL Server drops the table when the batch's SQL scope ends.
If the session already contains a local temporary table of that name, execution
fails without replacing it.

## Raw steps

In an ordinary batch built with `CreateBatchBuilder()`, put `Raw(sql)` and other side-effecting steps before the first result-bearing `Query` or `AddQuery`. Adding a `Raw` step after either query throws `InvalidOperationException`, and a batch of `Raw` steps alone is rejected. `Raw` runs verbatim in that batch's session: it doesn't rewrite placeholders. The parameterless `Raw(sql)` form binds no parameters and doesn't validate placeholder-like tokens in the text; pass only trusted SQL. For the ordering and session scope of `Raw` in the explicit variant mode, see [Run one declaration for several mapping variants](#run-one-declaration-for-several-mapping-variants).

The parameterized overload `Raw(sql, parameters)`, available on both `BatchBuilder` and `VariantTemporaryBatch`, binds values by name without rewriting the text. You write the named placeholders in the SQL (for example `@p` on SQL Server, PostgreSQL and SQLite — use the named form your provider's driver accepts) and pass each value separately as a `ProcedureParameter`. Name each descriptor in the form that binds its placeholder for your provider: on SQL Server and PostgreSQL one leading prefix character is stripped and names compare case-insensitively, so `p`, `@p` and `@P` are the same effective name there; on SQLite the written prefix and case are part of the binding — `@p`, `$p` and `@P` are distinct — so use an explicit name matching the placeholder form in the SQL text, because an unprefixed SQLite name does not select one prefixed form (it matches any of them):

```csharp
.Raw("insert into #r (id) exec dbo.my_proc @p", [new ProcedureParameter("p", 2)])
```

Binding follows the same `ExecuteRaw` rules as a standalone raw command for the provider: `DbType`, `Size` and `TypeName` are applied per provider (universal `TypeName` support is not promised). Positional placeholders (`$1`, `?`) are outside this binding contract, and `SqlFunctions.Parameter` is not a substitute in a `Raw` step. Only `Input` parameters are accepted — `Output`, `InputOutput` and `ReturnValue` are rejected before the batch is sent. Names must be unique within one physical batch: if two bindings share one effective name under the provider's binding rules (SQL Server and PostgreSQL normalize one leading prefix character away and compare case-insensitively; on SQLite a written prefix is part of the binding and comparison is case-sensitive, so explicit `@p`, `$p` and `@P` are distinct bindings while an unprefixed name matches any prefixed form of the same name) and at least one comes from a parameterized `Raw` step — a duplicate in one list, across steps, against a generated typed `b{i}_…` name, or across variants sharing one connection — the batch is rejected before any SQL is sent, with the conflicting name in the message. On SQLite, a generated typed name renders as `$b{i}_…`: a raw binding with that same `$` form — or with no prefix — collides with it, while a raw binding of the same bare name under a different explicit prefix (for example `@b{i}_…`) is distinct and binds beside it. Reusing one placeholder with its single binding is not a collision, and the same name in a different physical batch is fine. In a variant batch, variants that share a connection therefore use disjoint parameter names, and each `configure` call captures its own variant's values. A batch containing a raw step — with or without parameters — never uses or stores a cached executable, and raw parameter values never take part in a cache key.

`Raw` participates in `ToSql()`, and in the multi-result `AddQuery`/`Execute` form it is one of the side-effecting steps that precede the queries. For `INSERT … EXEC` with bound parameters, see [Read procedure results through a typed temporary table](#read-procedure-results-through-a-typed-temporary-table).

## Multiple result sets

A batch may carry **more than one** result-bearing query. Add each one with `AddQuery<TResult>` instead of the single-result `Query<TResult>` terminal, then run the whole batch once with `Execute()`/`ExecuteAsync(...)` and read the sets in the order they were added:

```csharp
record OrderTotal(int Id, decimal Total);
record OrderLine(int Id, string Status);

var result = ctx.CreateBatchBuilder()
    .AddQuery(ctx.From<IOrder>().Where(x => x.Status == "open")
        .Select(x => new OrderTotal(x.Id, x.Total)))
    .AddQuery(ctx.From<IOrder>().Where(x => x.Status == "shipped")
        .Select(x => new OrderLine(x.Id, x.Status)))
    .Execute();

foreach (var set in result)
{
    if (set.Index == 0)
    {
        IReadOnlyList<OrderTotal> open = set.Read<OrderTotal>();
    }
    else
    {
        IReadOnlyList<OrderLine> shipped = set.Read<OrderLine>();
    }
}
```

The two queries go to the database as **one** batch — one round trip, one server session:

```sql
-- PostgreSQL
select id, total
 from orders
 where (status = @b0_status);
select id, status
 from orders
 where (status = @b1_status)
```

`AddQuery` returns the builder, so several calls chain. Every result query must follow the side-effecting statements: a materialisation or DML step added after the first `AddQuery` throws `InvalidOperationException`. `AddQuery` and `Query` are mutually exclusive — `Query` ends the batch, so a later `AddQuery` throws, and `Query` after `AddQuery` throws too. `Execute()`/`ExecuteAsync()` with no result query added throws `InvalidOperationException`.

### Read the batch results

`Execute()` returns a [`BatchResult`](xref:NextORM.Core.BatchResult). Enumerate it with `foreach (var set in result)` or `await foreach (var set in result)` to get a [`ResultSet`](xref:NextORM.Core.ResultSet) cursor for each query, in insertion order. Each cursor exposes `Index`, `FieldCount`, and `ColumnNames`, and reads **its own** result set with `Read<T>()` or `ReadAsync<T>(ct)`.

You can also read sets positionally through `BatchResult.Read<TResult>()`:

| Member | Effect |
|---|---|
| `ResultSetCount` | The number of result sets the batch produced. |
| `RecordsAffected` | The driver's affected-row total for the whole batch, or `-1` when the batch has no affected-row metadata. |
| `Read<TResult>()` | Returns the next set positionally, in the order the queries were added; each set is read once. |

`Read<TResult>()` is typed: the requested type must match the projected type of the next query. A mismatch throws `InvalidOperationException` **without consuming the set**, and reading past the final set throws the same exception.

Choose either enumeration or positional reads; mixing them throws `InvalidOperationException`. `BatchResult` is **eager**: it buffers every set before `Execute()` returns and owns no reader or connection, so it is not disposable and does not stream. This buffering is the only difference from streaming `ProcedureResult`; the cursor API and one-shot traversal rules are the same. See [Multiple result sets](14-raw-sql.md#multiple-result-sets) for the full cursor contract.

### Interpret `RecordsAffected`

`RecordsAffected` is one **driver total for the whole batch**: it combines rows affected by all DML statements, whether the provider sends them through a native `DbBatch` or as a `;`-joined command. It is not `ResultSetCount`, the number of materialized rows, or a sum computed by nextorm; the driver provides no per-statement breakdown.

Because the batch is eager, the value is fixed when `Execute()` or `ExecuteAsync()` returns. Reading the property never accesses the database and is safe at any time. As with [`ProcedureResult`](14-raw-sql.md#rows-affected-recordsaffected), `-1` means the total is unknown or unavailable (for example, when every statement is a query); `0` is a real total from DML that changed no rows. ClickHouse rejects batches entirely (see [Provider support](#provider-support)).

For a batch with a single result the `Query<TResult>` terminal still renders without executing through `BatchQuery<TResult>.ToSql()`, and the multi-result `AddQuery`/`Execute` form renders the whole batch without executing through `BatchBuilder.ToSql()` — both render the same text that execution runs, and `BatchBuilder.ToSql()` requires at least one result step (it throws `InvalidOperationException` otherwise).

## Prepare a batch for repeated execution

Call `Prepare()` after `AddQuery(...)` or on the `BatchQuery<TResult>` returned by `Query(...)`.
Nextorm renders SQL and builds the row mappers once. Preparation sends no SQL to the database.
Each execution runs all statements in the batch using the context's current transaction.

Use `SqlFunctions.Parameter<T>(index)` in result queries to pass values that change between
executions. Indices are zero-based and shared across the batch:

```csharp
var prepared = ctx.CreateBatchBuilder()
    .AddQuery(ctx.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(0))
        .Select(x => x.Id))
    .AddQuery(ctx.From<IOrder>()
        .Where(x => x.Id == SqlFunctions.Parameter<int>(1))
        .Select(x => x.Total))
    .Prepare();

var results = await prepared.ExecuteAsync([firstOrderId, secondOrderId], ct);
var ids = results.Read<int>();
var totals = results.Read<decimal>();
```

Pass one value for each position through the highest index. Reusing an index passes the same value
to every query that uses it. Nextorm evaluates captured values at `Prepare()` time; runtime
placeholders are available only in result queries. For a single result, use `Query(...).Prepare()`
with `ToList`, `ToListAsync`, or `ToAsyncEnumerable`.

`Prepare()` reuses the plan in Nextorm and does not request server-side statement preparation.
Keep the prepared batch within the lifetime of its data context.

## Mapping variants and connections

A batch you build with `CreateBatchBuilder()` runs on one connection. All routed steps must agree on
the topology and mapping variant. The first routed step selects the host, and steps with no routing
rule follow it. Conflicting topologies or variants are rejected when the batch renders, even if the
variants would use the same connection. See [One batch, one topology](34-routing-data-to-topologies.md#one-batch-one-topology).

With `AcrossBuckets().ToList()` or `ToArray()` (including their async versions), NextORM groups
buckets by their owning shard and sends eligible reads in one batch when they resolve to the same
shard connection. The mapping variant selects each bucket's table or schema and scopes its parameter
names; each bucket keeps its own result set. If the group can't be batched, the reads run separately. See
[Fan-out execution and parallelism](35-sharding-and-horizontal-partitioning.md#execution-and-parallelism).

### Run one declaration for several mapping variants

Use `ExecuteVariantBatch` to run one declaration for several mapping variants. Declare the chain once. NextORM groups
variants by connection and executes one physical batch in one session per group. A call can use
one group or several. Groups on different connections can run
in parallel; steps within each variant run in declaration order. There is no global execution
order or transaction across connections. NextORM buffers result sets in the order you
supply the variants. In this SQLite example, `SeedRow` maps to a source with an integer `Value` column,
and `audit` already exists on the execution connection:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var seed = batch.Variant.Key == "3" ? 303 : 505;
    batch.Create("work", batch.From<SeedRow>()
        .Where(row => row.Value == seed).Select(row => row));
    batch.Raw("INSERT INTO audit VALUES ('populated')");
    batch.Update<SeedRow, int>("work", row => row.Value, seed + 10,
        row => row.Value == seed);
    batch.Read<SeedRow, int>("work", row => row.Value);
    batch.Drop("work");
});
var first = results.Read<int>();   // variant 3
var second = results.Read<int>();  // variant 5
```

The logical name `work` refers to a different managed temporary table in each variant. Call `Drop`
for each table you create. The ordinary `CreateBatchBuilder()` rule that result queries come last
doesn't apply here: `Drop` follows `Read` in this example. `Raw` stays in declaration order and runs verbatim, without substitution of managed names; the parameterless form shown here binds no parameters (see [Raw steps](#raw-steps) for the parameterized overload). Use it for statements that don't return a result set.
Its effects on `audit` are shared within each session, not isolated by NextORM. If the variants
route to different connections, create `audit` on each execution connection. The ordinary
`CreateBatchBuilder()` call does not opt into variant execution.

Use the same `Create` → `Raw` → `Update` → `Read` → `Drop` declaration on MySQL or MariaDB.
For example, if buckets 3 and 5 resolve to the same shard connection, their managed temporary
tables use distinct internal names in one session. The group uses one joined SQL command. Make
the variant sources and `audit` visible on that connection. `Raw` runs verbatim; it cannot
resolve the managed name `work`, and its writes to `audit` are not isolated by variant.

### Read a managed temporary view in a variant batch

Use `CreateView`, `Read`, and `Drop` to keep a temporary view in the same physical batch as the
steps that use it. In this example, `Order` is mapped by variant and both variants resolve to the
same SQLite connection. The `audit` table already exists in that session:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    batch.CreateView("work", batch.From<Order>().Select(order => order));
    batch.Raw("INSERT INTO audit VALUES ('view ready')");
    batch.Read<Order, int>("work", order => order.Id);
    batch.Drop("work");
});
```

Each `work` view has an internal name for its variant, but both views use the same SQL session.
The defining query reads its own variant's source and cannot take bound parameters. A later
`Read` query can bind parameters. `Drop` removes the managed view, not a permanent view with
the same logical name. `Raw` runs verbatim in its position and cannot resolve `work` as a
managed name or isolate effects on `audit`.

Use the same `CreateView` → `Raw` → `Read` → `Drop` declaration with a PostgreSQL context
when buckets 3 and 5 resolve to one connection. The example's sources and `audit` table must
be visible on that connection. PostgreSQL sends one native batch for the group and uses a
distinct temporary view name for each variant in the shared session. The same limits on bound
parameters in view definitions and side effects of `Raw` apply.

### Read a deferred PostgreSQL table in a variant batch

Create the deferred source inside the declaration so its population query uses
the current variant. Pass the source directly to `context.From(source)`, without
a separate variant argument. For example, given a mapped `Order` entity and two
buckets on the same PostgreSQL connection:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var minimum = batch.Variant.Key == "3" ? 10 : 20;
    var source = batch.From<Order>()
        .Where(order => order.Id > minimum)
        .Select(order => new { value = order.Id })
        .AsTempTable();
    batch.AddQuery(context.From(source).Select(row => row.GetInt32("value")));
});
var bucket3 = results.Read<int>();
var bucket5 = results.Read<int>();
```

To add one level of projection, replace the `AddQuery` line with:

```csharp
var nested = context.From(source).Select(row => new
{
    Value = row.GetInt32("value")
});
batch.AddQuery(context.From(nested).Select(row => row.Value));
```

Both forms drop and recreate the variant's temporary table before reading it.
A compatible connection group executes these steps in one batch and one session.
The table isn't automatically dropped after the read. Use one deferred table
with the default creation options, directly or through the single derived
projection shown here. This doesn't cover other nested shapes, references to a
managed `work` table created with `Create`, or data-modifying CTEs.

### Read updated rows in a PostgreSQL variant batch

On PostgreSQL, register a read of one top-level `UPDATE … FROM … RETURNING`
CTE first. You can follow it with one ordinary table read in the same variant.
For example, given mapped
`Target` and `Delta` entities with one matching row per key:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var id = int.Parse(batch.Variant.Key!);
    var update = batch.From<Target>()
        .Join(batch.From<Delta>(), (target, delta) => target.Id == delta.Id)
        .CreateUpdateJoinBuilder()
        .Where(row => row.Item1.Id == id)
        .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
        .Returning(row => new { row.Item1.Id, row.Item1.Value });
    batch.AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value));
    var readId = id == 3 ? 5 : 3;
    batch.AddQuery(batch.From<Target>().Where(row => row.Id == readId)
        .Select(row => row.Value));
});
```

Both update inputs and the follow-up read inherit the declaration's variant.
`From("updated")` reads the rows returned by that update, not a table named
`updated`. The second result comes from the ordinary `Target` table for that
variant. Read the result sets in variant order, then step order. Variants on the
same compatible connection execute in one batch on one session. This form
does not cover other modifying CTEs. An ordinary CTE query does not fan out.

### Read a managed work table after a PostgreSQL update CTE

To keep a copy of each variant's input rows, declare `Create`, the update CTE
result, `ReadNested`, and `Drop` in that order. For example, with mapped
`Target` and `Delta` rows, declare the variants once:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var id = batch.Variant.Key == "3" ? 3 : 5;
    batch.Create("work", batch.From<Target>()
        .Where(row => row.Id == id).Select(row => row));
    var update = batch.From<Target>()
        .Join(batch.From<Delta>(), (target, delta) => target.Id == delta.Id)
        .CreateUpdateJoinBuilder()
        .Where(row => row.Item1.Id == id)
        .Set(row => row.Item1.Value, row => row.Item1.Value + row.Item2.Amount)
        .Returning(row => new { row.Item1.Id, row.Item1.Value });
    batch.AddQuery(context.With("updated", update).From("updated")
        .Select(row => row.Value));
    batch.ReadNested<Target, WorkValue, int>("work",
        row => new WorkValue { SavedValue = row.Value }, row => row.SavedValue);
    batch.Drop("work");
});

// Define the derived projection type alongside your mapped types.
sealed class WorkValue
{
    public int SavedValue { get; set; }
}
```

`ReadNested` builds a derived `FROM` over the active table from `Create("work", …)`.
You don't supply a physical name or create another temporary source. NextORM
isolates the two tables on the shared session and drops each at its declared step.
For each variant, read the updated value first and the saved input value second.

The group uses one physical batch, not one SQL statement. The CTE result reads
the modified rows from `RETURNING`. Queries within that statement share a
PostgreSQL snapshot; don't reread the target within that statement to obtain the
updated value. The separate nested read here reads the previously populated
`work`, not the CTE's target.

### Use managed integer variables in a SQL Server variant batch

Open the context on SQL Server and ensure variants 3 and 5 route to the same connection. In this
example, `#audit` already exists in that session with one integer column:

```csharp
var results = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
{
    var seed = batch.Variant.Key == "3" ? 303 : 505;
    var variables = SqlServerVariantVariables.For(batch);
    variables.DeclareInt("value", seed);
    variables.DeclareIntTable("rows");
    variables.InsertInt("rows", "value");
    batch.Raw("INSERT INTO #audit VALUES (@@SPID)");
    variables.SetInt("value", seed + 10);
    variables.UpdateIntTable("rows", "value");
    variables.ReadInt("value");
    variables.ReadIntTable("rows");
});
```

Read the scalar and table result sets in that order for each variant: `313`, `313`, then `515`,
`515`. Both variants share one physical batch and session. NextORM assigns distinct internal
names to the managed scalar integer and one-column integer table per variant; these variables
expire at the end of the physical batch. `Raw` runs verbatim in that same session. It cannot refer
to those variables by their logical names, and its writes to `#audit` are not isolated.

## Provider support

| Provider | Mechanism |
|---|---|
| PostgreSQL | `NpgsqlBatch`; its implicit transaction pins one backend, which is exactly what a transaction-mode pooler needs. |
| MySQL / MariaDB | `MySqlBatch`. |
| SQLite | One `;`-joined command (no `DbBatch`). |
| SQL Server | One `;`-joined command. `SqlBatch` is deliberately not used: it runs each command in its own scope, so a `#temp` created by one command would not be visible to the next. Name a session-scoped target with the `#` prefix and `CreateTable` (`CreateTempTable` has no `CREATE TEMPORARY TABLE ... AS SELECT` on SQL Server). |
| ClickHouse | rejected — `NotSupportedException`. |
| In-memory | rejected — `NotSupportedException`. |

The capability is [`ISqlDialect.SupportsBatch`](xref:NextORM.Core.ISqlDialect.SupportsBatch); a provider without it (and the in-memory context) fails fast instead of silently degrading to separate statements.

### Capture rows from UPDATE or DELETE with JOIN

Use this SQL Server feature when a follow-up query needs the exact rows that the
mutation affected. For example, return the IDs and new status of the order lines
you updated, or report the IDs and last status of the order lines you deleted.
A `SELECT` from the original table after a `DELETE` cannot recover those rows.
If you only need the affected-row count, you don't need to capture the rows.

The `JOIN` and `Where` select which rows to change. `Returning` selects which
columns to capture. `batch.OutputIntoTableVariable(...)` emits `OUTPUT ... INTO`
to write those values into a SQL Server table variable. `FromOutputTable(...)`
lets a later query in the same batch read that variable. The capture step
itself returns no result set; in these examples, `batch.Query(...).ToList()`
executes the batch and returns the rows from its final query.

Both examples assume that `ctx` is a SQL Server context with mappings for
`OrderLine` (`Id` and `OrderId` as `int`, `Status` as `nvarchar(30)`) and
`Order` (`Id` as `int`, `Status` as a string). The first input to `Join` is
the mutation target (`Item1`); the second is the source (`Item2`).

#### Update order lines and read their new status

Mark the lines of ready orders as `Packed`, skipping lines already marked
`Packed`, and read the IDs and new status of the lines that changed:

```csharp
var linesToPack = ctx.From<OrderLine>()
    .Join(ctx.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Ready" && p.Item1.Status != "Packed");
var update = linesToPack.CreateUpdateJoinBuilder()
    .Set(p => p.Item1.Status, "Packed")
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = ctx.CreateBatchBuilder();
batch.OutputIntoTableVariable(update, "@changed", "id int, status nvarchar(30)");

var changed = batch.Query(batch.FromOutputTable("@changed")
    .Select(t => new { Id = t["id"].AsInt, Status = t["status"].AsString }))
    .ToList();
```

If line `10` was `Pending` and belongs to a ready order, `changed` includes
`{ Id = 10, Status = "Packed" }`. A line already marked `Packed` is excluded
by `Where`. SQL Server supplies the post-update values through `inserted`.

#### Delete order lines and read their last status

Delete the lines of cancelled orders and read the IDs and status they had
before deletion:

```csharp
var linesToDelete = ctx.From<OrderLine>()
    .Join(ctx.From<Order>(), (line, order) => line.OrderId == order.Id)
    .Where(p => p.Item2.Status == "Cancelled");
var delete = linesToDelete.CreateDeleteJoinBuilder()
    .Returning(p => new { p.Item1.Id, p.Item1.Status });

var batch = ctx.CreateBatchBuilder();
batch.OutputIntoTableVariable(delete, "@removed", "id int, status nvarchar(30)");

var removed = batch.Query(batch.FromOutputTable("@removed")
    .Select(t => new { Id = t["id"].AsInt, Status = t["status"].AsString }))
    .ToList();
```

If line `20` was `Pending` and belongs to a cancelled order, `removed`
includes `{ Id = 20, Status = "Pending" }`, even though the line is no
longer in the source table. SQL Server supplies those values through `deleted`.

#### Projection and join limits

- Match the table variable's SQL types and column order to `Returning`.
  In these examples, `id int` receives `Id` and `status nvarchar(30)`
  receives `Status`. Read each column by its declared name.
- Use an `INNER JOIN` and explicitly list mapped columns from `Item1`.
  You can use `Item2` in `Where` and in UPDATE assignments, but NextORM
  rejects `Returning(p => new { p.Item1.Id, p.Item2.Status })` and
  `Returning(p => p)`. This is a NextORM batch-capture limitation:
  [SQL Server's native `OUTPUT INTO` supports joined source columns](https://learn.microsoft.com/en-us/sql/t-sql/queries/output-clause-transact-sql#from_table_name).
- If `Set` reads a value from the joined source, make sure each target row
  matches at most one source row. With multiple matches, SQL Server doesn't
  guarantee which source value it uses.
- If result order matters, add `OrderBy` to the final query.

## Limitations

* In an ordinary `CreateBatchBuilder()` batch, result-bearing queries are the last statements. Use the `Query<TResult>` terminal for one result or `AddQuery<TResult>` with `Execute`/`ExecuteAsync` for several. Side-effecting steps go before them. This rule does not prohibit `Read` followed by `Drop` in the managed-view `ExecuteVariantBatch` example.
* Multi-result execution is **sequential and eager**: `BatchResult` yields its sets in the order the queries were added (through enumeration or `Read<TResult>()`), each set may be read once, and every set is fully buffered in memory before `Execute()`/`ExecuteAsync()` returns — there is no streaming and no random access. Only the single-result `BatchQuery<TResult>` terminal streams, through `ToAsyncEnumerable`.
* A mutation added to a batch may not **return** rows to the client: `Returning()`/`ReturningIdentity()` terminals produce a different builder type and are not accepted by `Insert`/`Update`/`Delete`/`Merge`, which take only the non-returning builders. A returning builder is accepted only by the batch-scoped capture `OutputIntoTableVariable(...)`, which writes its rows into a table variable for the batch's own queries instead of returning them. A non-returning MERGE (the key upsert or a full branch form) enters a batch as a standalone step through `Merge(merge)`; a returning MERGE still enters only through capture. Raw SQL/DDL is expressible as a verbatim step through `Raw(sql)` — see [Raw steps](#raw-steps).
* `ToSql()` shows the `;`-joined text without executing: on the single-result `BatchQuery<TResult>` terminal and on `BatchBuilder` for the multi-result `AddQuery`/`Execute` form (`BatchBuilder.ToSql()` renders the whole batch and requires at least one result step). On a `DbBatch` provider the statements are still sent as separate commands of one batch when the batch executes.
* Batch execution is **not** routed through the query interceptors: their events carry a `DbCommand`, while a `DbBatch` command is a `DbBatchCommand`.
* Only prepared `CreateBatchBuilder()` result queries accept `SqlFunctions.Parameter` runtime placeholders. Captured values can be bound in steps that support parameters. In a managed-view `ExecuteVariantBatch`, the `CreateView` definition cannot use bound parameters, but a subsequent `Read` can. `Raw(sql)` binds no parameters; parameterized `Raw(sql, parameters)` overload binds its input parameters by name (see [Raw steps](#raw-steps)).
* Direct terminal calls assemble the batch plan each time. `Prepare()` assembles it once.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DCM-004`](../features/index.md#dcm-004) | SQL batch of read queries (`Batch`) |

## See also

- [Materializing a query into a table](20-create-table-as.md)
- [Transactions](23-transactions.md)
- [Provider overview](../connecting-providers/overview.md)
