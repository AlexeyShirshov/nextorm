# Raw SQL

## Disable raw SQL execution

To reject raw SQL, call the following once at application startup, before creating
any nextorm SQL context:

```csharp
NextORM.Core.DataSession.ConfigureRawSqlPolicy(disallowRawSql: true);
```

The setting applies to all nextorm SQL contexts in the process, including contexts
created directly and those resolved through dependency injection in any host.
If you omit the call, the first SQL context fixes the default at `false`.
Any later configuration call throws, even if it specifies the same value.

If nextorm cannot identify an entity from its metadata, it treats the unmapped SQL
source as raw SQL. Binding an entity with `BindEntity` does not exempt a raw source.
The flag also applies to raw SQL inside a prepared query or a batch. A batch
containing a prohibited operation is rejected before its first statement runs.
The setting does not restrict SQL run over a separate ADO.NET connection.

> Replace a query's generated SQL with hand-written text while keeping nextorm's row mapping.

**Prerequisites:** [Querying and projections](../engine/index.md) · [Entities and metadata](../getting-started/03-entities-and-metadata.md) · [Plan cache and reuse](../engine/03-plan-cache-and-reuse.md)

## Overview

Use [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) or
[`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))
when you want hand-written SQL with a typed query as the **result shape**. Build the projection first.
nextorm uses it for entity mapping, member initialization, and nested DTOs.

Choose the entry point that matches what you need to run:

* Replace a typed query's generated statement: use `WithSql` or `PrepareFromSql`.
* Compose a raw query as a `FROM` source and continue building a query: use `FromSql`.
* Run a standalone command or read multiple result sets: use `ExecuteRaw`. Use `ExecuteProcedure`
  for a stored procedure.

The query and entity-builder overloads include these signatures:

```csharp
// QueryCommand<TResult>
public static QueryCommand<TResult> WithSql<TResult>(this QueryCommand<TResult> queryCommand, string sql);
public static QueryCommand<TResult> WithSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params);

public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, PrepareFromSqlMode mode, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params, PrepareFromSqlMode mode, CancellationToken cancellationToken = default);

// EntityBuilder<TResult> convenience overloads
public static QueryCommand<TResult> WithSql<TResult>(this EntityBuilder<TResult> entity, string sql);
public static QueryCommand<TResult> WithSql<TResult>(this EntityBuilder<TResult> entity, string sql, object? @params);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this EntityBuilder<TResult> entity, string sql);
```

* [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) returns a
  [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1). Execute it with usual terminals such as
  [`ToListAsync`](xref:NextORM.Core.EntityBuilderExtensions.ToListAsync``1(NextORM.Core.EntityBuilder{``0},System.Object[]))
  or [`FirstAsync`](xref:NextORM.Core.EntityBuilderExtensions.FirstAsync``1(NextORM.Core.EntityBuilder{``0},System.Object[])).
  Like other commands, it uses the implicit plan cache.
* [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))
  returns an [`IPreparedQueryCommand<TResult>`](xref:NextORM.Core.IPreparedQueryCommand`1). Execute it
  through context methods such as `dataSession.ToListAsync(prepared, ...)` or
  `dataSession.FirstAsync(prepared, ...)`.
* `@params` is a plain object. Its **public instance properties** become named parameters in property
  order, using each property name as the parameter name.
* `mode` is a `[Flags]` value. [`None`](xref:NextORM.Core.PrepareFromSqlMode.None) is the default
  for buffered or scalar execution. It matches the buffered form selected by parameterless `PrepareBuffered()`.
  Use [`Streaming`](xref:NextORM.Core.PrepareFromSqlMode.Streaming) for streaming (non-buffered)
  consumption. [`StoreInCache`](xref:NextORM.Core.PrepareFromSqlMode.StoreInCache) populates the plan
  cache. Because every overload defaults to `None`, prepared raw SQL does not populate the cache unless
  you request it.

The raw statement is passed through verbatim, including comments. Parameter placeholders must match what
the underlying ADO.NET provider expects (`@name` for SQL Server/PostgreSQL; Microsoft.Data.Sqlite also
accepts `@name` even though nextorm's generated SQLite SQL uses `$name`).

> **Raw row values.** On PostgreSQL a hand-written statement that projects a single `ROW(...)` or a
> caller-registered named composite column materialises it into the matching `System.Tuple<...>` or the
> named type — see [PostgreSQL raw rows and composites](#postgresql-raw-rows-and-composites). ClickHouse
> reads its native `tuple(...)` column as `System.Tuple<...>`; the flat `(a, b)` constructor on
> MySQL/MariaDB/SQLite is a builder-side surface for direct `==`/`!=` predicate operands (see
> [Row values](../scalar-functions/06-arrays.md)), not part of raw SQL.

## [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String))

Use `WithSql` to replace the generated statement and execute it with a regular query terminal:

```csharp
var ids = await dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .WithSql("select id from simple_entity --this is custom sql")
    .ToListAsync();
```

```sql
-- executed as written
select id from simple_entity --this is custom sql
```

The `Output:` tables below show the rows returned by each example against the integration-test seed data (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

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

A raw statement with named parameters:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .WithSql("select id from simple_entity where id = @id", new { id = 1 })
    .ToListAsync();
```

```sql
select id from simple_entity where id = @id
-- @id is bound from the property `id` of the params object
```

Output:

| Id |
|----|
| 1 |

## [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))

Use `PrepareFromSql` to prepare a raw statement for execution through the context. Pass runtime parameters
to the execution method:

```csharp
var prepared = dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .PrepareFromSql("select id from simple_entity", cancellationToken);

var ids = await dataSession.ToListAsync(prepared);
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

A parameter from the params object plus a runtime parameter (`@norm_p0`) passed to the terminal:

```csharp
var prepared = dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .PrepareFromSql("select id from simple_entity where id = @id+@norm_p0", new { id = 1 }, cancellationToken);

var entity = await dataSession.FirstAsync(prepared, 1);
// id = 1 + 1 = 2
```

Output:

| Id |
|----|
| 2 |

## Mapping the result

The result type is defined by the query you build **before** swapping the SQL:

```csharp
// scalar
var ids = await dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .WithSql("select id from simple_entity")
    .ToListAsync();

// entity member-init
var entities = await dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .WithSql("select id from simple_entity")
    .ToListAsync();

// DTO
var dtos = await dataSession.From<SimpleEntity>()
    .Select(it => new IdDto { Id = it.Id })
    .WithSql("select id from simple_entity")
    .ToListAsync();

public sealed class IdDto
{
    public int Id { get; set; }
}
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

The raw `select` list determines which projection members can be populated. Match its column names exactly
to the mapped column names or `[Column]` names.

## Compositing raw SQL as a `FROM` source

Use [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object))
to make a raw SQL fragment the query's **source** instead of a mapped table. You can then filter, join,
group, project, and page that source like any other.

Read its columns through [`TableAlias`](xref:NextORM.Core.TableAlias) accessors such as
`t["id"].AsInt`. Named parameters follow the same params-object convention.

```csharp
var rows = dataSession
    .FromSql("select id, somestring from complex_entity where id > @min", new { min = 5 })
    .Select(t => new { Id = t["id"].AsInt })
    .ToList();
```

```sql
select t1.id
 from (select id, somestring from complex_entity where id > @min) as "t1"
```

The fragment can also be the **joined** side (rendered as an aliased derived table):

```csharp
var rows = dataSession
    .From<ISimpleEntity>()
    .Join(dataSession.FromSql("select id from complex_entity"), (s, r) => s.Id == r["id"].AsInt)
    .Select(p => new { p.Item1.Id, R = p.Item2["id"].AsInt })
    .ToList();
```

```sql
select t1.id, t2.id
 from simple_entity as "t1"
 join (select id from complex_entity) as "t2" on t1.id = t2.id
```

The fragment is emitted verbatim (only pass trusted SQL). A provider opts in through
[`SupportsRawSqlSource`](xref:NextORM.Core.ISqlDialect.SupportsRawSqlSource); every SQL provider does,
and SQLite omits the derived-table alias when the source is not joined.

### Binding a raw source to entity metadata

By default a raw `FROM` source is passed through as written and no [global query filter](../advanced/query-filters.md)
is applied — nextorm does not know which columns the fragment exposes. Call
[`BindEntity<TEntity>`](xref:NextORM.Core.EntityBuilderExtensions.BindEntity``1(NextORM.Core.EntityBuilder{NextORM.Core.TableAlias},System.Collections.Generic.IReadOnlyCollection{System.String}))
as the **first** operation on the source to declare the entity type and the output columns the fragment
returns; each active filter whose columns are all declared is then applied best-effort, and a filter whose
columns are missing is skipped with a `RawSourceFilterSkipped` warning on the `NextORM.QueryFilters` logger
category (level `Warning`, reason `MissingColumns`, carrying the **physical mapped column names** the filter
reads). With an empty declared-column list, a filter with a proven zero-column dependency is applied, while
a column-dependent or undetermined filter is skipped with reason `UndeterminedColumns`. None of this throws:

```csharp
public static EntityBuilder<TEntity> BindEntity<TEntity>(
    this EntityBuilder<TableAlias> source,
    IReadOnlyCollection<string> availableColumns)
```

```csharp
var rows = dataSession
    .FromSql("select id, tenant_id from complex_entity where id > @min", new { min = 5 })
    .BindEntity<ComplexEntity>(["id", "tenant_id"])
    .Where(t => t.Id > 10)
    .ToList();
```

```sql
-- SQLite; other providers qualify the derived table as "t1" and the columns with their own quoting
select id, tenant_id as 'TenantId'
 from (select id, tenant_id from complex_entity where id > @min)
 where (id > 10)
```

- Column names are the **output/SQL names** of the raw select list (a configured column mapping wins over
  the auto name), compared case-insensitively.
- Composition written over the untyped source before `BindEntity` carries onto the bound builder:
  `Where`/`PreWhere`, `OrderBy`, grouping/`Having`, `LimitBy`/`DistinctOn`, paging, filter scope and
  source modifiers are re-rooted onto the bound type. A join, projection, eager load, query component,
  array join or named window still throws `InvalidOperationException`, another source shape, or binding
  to `TableAlias`, throws `NotSupportedException`.
- The list is a caller declaration, not a schema probe: nextorm does not parse the SQL, does not add or
  rename columns and does not verify that the columns actually exist.
- Binding applies best-effort filters only and is **not** a security guarantee: a filter whose columns you
  omit is silently skipped, so keep enforced row scoping in the SQL itself.
- The binding does not apply to `WithSql`/`PrepareFromSql`/`ExecuteRaw`, and the in-memory provider still
  rejects `FromSql` with `NotSupportedException`.

#### Self-sufficient binding and mapping precedence

Binding is **self-sufficient**: `BindEntity<TEntity>` registers `TEntity`'s mapping on the context
through the same path as `From<TEntity>()`, so a typed member projection and entity materialization
work even when the type was never queried through LINQ before. No prior `From<TEntity>()` is needed:

```csharp
// No prior From<ComplexEntity>(): the bind registers the mapping.
var ids = dataSession
    .FromSql("select id, somestring from complex_entity")
    .BindEntity<ComplexEntity>(["id", "somestring"])
    .Select(t => t.Id)
    .ToList();
```

- The registration is **process-wide**, exactly like `From<TEntity>()`; a repeated bind is a no-op.
- A mapping already configured with `From<TEntity>(cfg)` is **preserved** — the configured mapping
  wins over the auto mapping. A configured column name, converter or filter set before the bind is
  never overwritten, so register a custom mapping **before** binding when one is needed.
- Registering the entity mapping does **not** touch the table-valued-parameter auto-resolution cache:
  the TVP path keeps its own cache, defers to a configured mapping, and never seeds an entity mapping
  into `Metadata`. A TVP-only mapping does not count as a registered entity mapping; `DataSessionCache.Clear()`
  drops both caches, and a later bind re-registers the type.
- A genuinely broken mapping fails at **bind time** rather than producing a query whose filters were
  silently dropped.

Binding is per source: a joined raw source uses its own `BindEntity<TEntity>` binding and declared columns
(never the main source's or another occurrence's), and its compatible filters are merged into that join's
`ON` condition. The main source's filters are always evaluated against its own binding; in a joined command
they are re-rooted onto the projection's main alias `Item1` and placed in `WHERE`. `SourceOrdinal` names the
skipped source — `0` for the main source and `j + 1` for join index `j`, counting all joins, bound or not. A
`CROSS`/`CROSS APPLY` join has no `ON` clause, so a bound source on such a join has its compatible filters
placed in `WHERE` and nextorm never fabricates an `ON`.

## Executing raw commands (`ExecuteRaw`)

[`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) and [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object)) keep a typed query and replace part of it. Use `ExecuteRaw` for standalone DDL/DML, arbitrary command text, or commands that return multiple
result sets. Use `ExecuteProcedure` to call a stored procedure by name. Both APIs return a
[`ProcedureResult`](xref:NextORM.Core.ProcedureResult):

```csharp
// DataSession, and the IRawCommandExecutor role on IDataSession
public ProcedureResult ExecuteRaw(string sql, params IReadOnlyList<ProcedureParameter> parameters);

// async: the expanded form has no token; pass a CancellationToken with the collection form
public Task<ProcedureResult> ExecuteRawAsync(string sql, params IReadOnlyList<ProcedureParameter> parameters);
public Task<ProcedureResult> ExecuteRawAsync(string sql, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default);

// parameterless async convenience overload for IDataSession
public static Task<ProcedureResult> ExecuteRawAsync(this IDataSession dataSession, string sql, CancellationToken cancellationToken = default);
```

**Routed statements.** `ExecuteRaw`, `ExecuteRawAsync` and `ExecuteProcedure` run on the context's own
connection and carry no mapping variant, so they cannot address a bucket table on its shard. Address a
bucket through `FromSql` with a variant (the `{qualified}` token supplies the physical name), or through a
context already routed to that shard — see
[Sharding and horizontal partitioning](35-sharding-and-horizontal-partitioning.md).

Because `parameters` is a `params` collection, you can pass parameters in expanded form or as a
collection. For example, `ExecuteRaw(sql, new ProcedureParameter("min", 0))` and
`ExecuteRaw(sql, [new ProcedureParameter("min", 0)])` are equivalent.
`ExecuteProcedure(name, new ProcedureParameter("a", 1))` uses the same expanded form.

A `params` parameter must be last (CS0231). For async methods, the expanded form works without a
cancellation token: `ExecuteRawAsync(sql, new ProcedureParameter(...))`. To pass a
`CancellationToken`, use the collection form: `ExecuteRawAsync(sql, [p1, p2], cancellationToken)`.
`ExecuteProcedureAsync` follows the same rule.

The statement text is passed through verbatim and is **not** put through the query planner, so it never reuses the plan cache; the result mapper is cached by **result shape** (the reader's ordered column names and the result type), not by SQL text, so arbitrary statements do not grow the mapper cache.

> **SQL injection.** `sql` is executed verbatim; the planner never parameterises it. Never concatenate untrusted input into the text — pass values through `ProcedureParameter` and reference them with placeholders.

> **Why `ProcedureParameter` and not a params object?** `WithSql`, `PrepareFromSql`, and `FromSql` use
> the query planner. They accept its params-object convention: a plain object whose public instance
> properties become named parameters in property order, such as `new { id = 1 }`.
>
> `ExecuteRaw` bypasses the planner and sends the text verbatim, so it does not enumerate an object's
> properties. Declare each parameter by name with `ProcedureParameter`. In addition to `Name` and
> `Value`, it carries the ADO.NET `Direction`, `DbType`, `Size`, and `TypeName`, and the table-valued
> rows from `Table<T>`. This descriptor also supports output and return parameters and
> `ExecuteProcedure`; an anonymous object supports input values only.

`ProcedureResult` holds the command and its reader open until disposed. On SQL Server **without MARS**, an open reader blocks every other command on the same connection, so dispose the result before issuing another command on the context. The provider's affected-row total is captured when that reader is released; see [Rows affected (`RecordsAffected`)](#rows-affected-recordsaffected).

### Disposal

Use `ExecuteSql` for trusted SQL that needs no parameters and whose result you don't need, such as a
SQLite `PRAGMA`:

```csharp
await dataSession.ExecuteSql("PRAGMA cache_size = -16384", cancellationToken);
```

`ExecuteSql` calls `ExecuteRawAsync` with the SQL as written, no parameters, and the same cancellation
token. It doesn't read rows or return an affected-row count. The call waits for asynchronous disposal
and propagates both execution and disposal errors. Use `ExecuteRawAsync` to bind parameters or inspect
the result.

`ProcedureResult` owns the ADO.NET command and reader until it is disposed; the connection stays owned by the context. Always dispose it (`using`/`await using`) so the command and reader are released and the connection becomes idle again. `Dispose`/`DisposeAsync` are idempotent.

```csharp
using var result = dataSession.ExecuteRaw("delete from simple_entity where id = @id", [new ProcedureParameter("id", 7)]);
// no Read call: the statement returns no result set
```

### Rows affected (`RecordsAffected`)

A [`ProcedureResult`](xref:NextORM.Core.ProcedureResult) also exposes the provider's affected-row total:

```csharp
// ProcedureResult
public int RecordsAffected { get; }
```

* **Value.** The number of rows the command's DML statements affected, as reported by the driver - including `0` for a statement that changed nothing. It is `-1` when the command has no affected-row metadata (a query such as a plain `SELECT`) or when the value is not available yet.
* **When it is populated.** The total is captured when the reader is released: by `Dispose`/`DisposeAsync` (sync or async), or implicitly when `OutputParameters`/`ReturnValue` closes the reader on first access. While the reader is still open the property stays `-1` - a partial read is **not** a completion signal, and the getter never reads a live reader. Read the property once the result has been read to the end or disposed.
* **Early `Dispose` is fine.** Disposing before every result set has been read still captures the total, because the capture happens at release and does not depend on how far the sets were read. For a command whose driver reports a total, the only way to keep the `-1` sentinel is to never release the reader (an undisposed result).
* **Never throws, never resets.** The getter returns the cached `int` and never touches the reader, so it is safe before, during and after disposal and does not throw once the result has been disposed; a repeated `Dispose` or repeated access keeps the captured value and never resets it.
* **Not a row or set count.** It is the driver's DML total, not the number of rows materialised by `Read<T>()` and not the number of result sets; nextorm does not sum statements or count read rows, and there is no per-statement API.
* **ClickHouse.** Its driver does not report a meaningful DML total: it returns `0` for both DML and queries, so `0` there is the driver's value rather than a row count. Stored procedures and the other unsupported shapes still throw `NotSupportedException` as described below.

A result returned by [`ExecuteProcedure`](#stored-procedures-executeprocedure) exposes the same property.

### DML and DDL

A command without a result set needs no read: execute it and dispose. `Read<T>()` on such a result throws `InvalidOperationException` (there are no result sets), so use `ExecuteRaw` purely for its side effect.

```csharp
using (dataSession.ExecuteRaw("create table raw_log (id integer, message text)"))
{
}

using (dataSession.ExecuteRaw(
    "insert into raw_log (id, message) values (@id, @message)",
    [
        new ProcedureParameter("id", 1),
        new ProcedureParameter("message", "hello"),
    ]))
{
}
```

### Scalar results

`Read<T>()` advances to the next result set and materialises it. When `T` is a scalar, column 0 of every row is read. The first `Read` skips leading result sets without columns; when there are no more sets, `Read<T>()` throws `InvalidOperationException`. A SQL `NULL` read as a non-nullable scalar returns `default` (for example `0` for `int`); read through a nullable `T` (`int?`) to observe the `NULL`.

```csharp
using var result = dataSession.ExecuteRaw("select count(*) as total from simple_entity");

IReadOnlyList<int> totals = result.Read<int>();
var total = totals[0];
```

### Entity results

When `T` is a mapped entity, every column of the current result set is matched to a property by **reader column name**, case-insensitively, in two passes: first against the mapped column name, then against the CLR property name for properties still unmatched. Each reader column binds at most one property, and each property at most once; a duplicated reader column name binds its first occurrence and later ones are ignored. Columns with no matching property are ignored, and properties with no matching column are left at their default (the mapping does not have to cover the whole entity). A `Range<T>` property stored as two columns is reordered so the lower bound immediately precedes its upper bound; an incomplete pair in the reader is dropped. `T` must have a parameterless constructor. A type that was never queried through LINQ is mapped **on demand** with its default mapping (attributes and auto-derived names, with the context's naming convention applied to auto names).

```csharp
[SqlTable("raw_orders")]
public sealed class RawOrder
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

// expanded params form; the collection form [new ProcedureParameter("min", 0)] is equivalent
using var result = dataSession.ExecuteRaw(
    "select name, id from raw_orders where id > @min order by id",
    new ProcedureParameter("min", 0));

IReadOnlyList<RawOrder> orders = result.Read<RawOrder>();
```

Anything that is neither a scalar nor a parameterless-constructor mapped entity throws `NotSupportedException` (see [Mapping, parameters and caching](#mapping-parameters-and-caching)).

### PostgreSQL raw rows and composites

A raw PostgreSQL statement can project a **single record column** — an anonymous `ROW(a, b, ...)` or a
named composite type — and `Read<T>()` materialises it into a declared CLR shape:

* an anonymous `ROW(a)` … `ROW(a, ..., g)` (arity 1..7) materialises into the matching
  `System.Tuple<...>` (`Tuple<T1>` … `Tuple<T1, ..., T7>`), and
* a named composite type **registered by the caller** through Npgsql's `MapComposite<T>` materialises
  into that named `T`.

The record must be the **only** column of the result set, and every field must be a type the raw path
already reads as a scalar (the same allow-list as a normal scalar column). The record column's shape is
part of the cached result-mapper key, like any other raw shape.

Anonymous `ROW(...)` needs no registration — the full `NpgsqlDataSourceBuilder` maps a record column to a
null-preserving `object[]` by default:

```csharp
using var result = dataSession.ExecuteRaw(
    "select row(id, somestring) as r from complex_entity order by id");

IReadOnlyList<System.Tuple<int, string?>> rows =
    result.Read<System.Tuple<int, string?>>();
```

A named composite is a caller-registered driver type, so build the `NpgsqlDataSource`, register the
composite there and pass `dataSource.CreateConnection()` to an existing external-connection context
constructor (here the composite `entity_row` is declared as
`create type entity_row as (id integer, somestring text)`):

```csharp
var dataSource = new NpgsqlDataSourceBuilder(connectionString)
    .MapComposite<EntityRow>("entity_row")   // register the named composite type
    .Build();

await using var dataSession = new PostgresDataSession(
    dataSource.CreateConnection(), new DataSessionBuilder());

using var result = dataSession.ExecuteRaw(
    "select row(id, somestring)::entity_row as r from complex_entity order by id");

IReadOnlyList<EntityRow> rows = result.Read<EntityRow>();
```

nextorm adds no public API, no global driver mapper, and the connection-string path (nextorm's own
`CreateDbConnection`) is unchanged.

Composite classification is authoritative: a column is treated as a named composite only when the loaded Npgsql type catalog says so, never from a dotted data type name or an exception shape. On a clean catalog an unmapped non-composite type (for example `hstore` or `ltree`) yields the ordinary "None of the result-set columns (...) matches a mapped property" error rather than the named-composite diagnostic; a genuine composite whose type is not in the loaded catalog degrades to the same ordinary error until authoritative type metadata is available (a deliberate trade-off — a cold catalog gives no composite verdict instead of a misleading one). A composite registered through `MapComposite<T>` still materialises, and a warm-catalog unregistered composite still reports the composite-specific guard (it must be registered before it can be read). nextorm contexts share a process-wide implicit Npgsql data source keyed by connection string; a type reload must target the source associated with the same connection string used by the context.

NULL semantics:

* SQL `NULL` for the whole record column ⇒ CLR `null` (for a nullable/reference declared type); the
  record is not opened.
* a non-null record whose fields are **all** `NULL` ⇒ a **non-null** object with `null` items (never
  `null`).
* a `NULL` in a field declared as a **nullable** type ⇒ CLR `null`; the value is never replaced by
  `default` (`0`, `""`, `false`).
* a `NULL` in a field declared as a **non-nullable value type** ⇒ `InvalidOperationException`, never
  `default(T)`.

Unsupported shapes throw `NotSupportedException` with the message
`PostgreSQL raw-row materialization is not supported: <reason>.`: a `System.ValueTuple<...>` result type,
arity ≥8 or `Tuple<..., TRest>`, a nested `ROW(ROW(...))`, an empty `ROW()`, several record columns in
one row, a mix of record and scalar columns, an unregistered named composite, and a named composite
declared as `System.Tuple`. A data mismatch after the record is opened — a field that cannot be converted
to the declared item type — throws `InvalidOperationException` with the message
`PostgreSQL raw-row materialization failed: <reason>.`, preserving the driver exception as
`InnerException` when one exists.

Only PostgreSQL materialises a raw record column into a tuple or named composite. SQL Server,
MySQL/MariaDB, SQLite and the in-memory context have no server-side row/composite result type, and
ClickHouse already reads its native `tuple(...)` column as `System.Tuple<...>`.

### Multiple result sets

Each `Read<T>()` call advances to the next result set and materialises all of its rows. Already-read sets are not revisited. When the command has no further result set, `Read<T>()` throws `InvalidOperationException`. To read sets whose element types differ, enumerate the result object instead (see [Result-set cursors](#result-set-cursors)).

```csharp
using var result = dataSession.ExecuteRaw("select 1 as a; select 2 as b");

IReadOnlyList<int> first = result.Read<int>();   // [1]
IReadOnlyList<int> second = result.Read<int>();  // [2]
// result.Read<int>(); throws InvalidOperationException
```

#### Result-set cursors

Positional `Read<T>()` always reads the *next* set as the same `T`, so it cannot handle a command whose sets need different element types. Enumerating the result object instead yields the column-bearing result sets as [`ResultSet`](xref:NextORM.Core.ResultSet) cursors; every cursor reads **its own** set with a per-set `T`, either eagerly with `Read<T>()` or lazily with `ReadAsync<T>(ct)`. The async twin is `await foreach (var set in result)`. The same cursor model, and the same traversal rules below, apply to [`BatchResult`](25-sql-batch.md#multiple-result-sets).

```csharp
using var result = dataSession.ExecuteRaw("select 1 as id; select 'two' as label");

foreach (var set in result)
{
    if (set.Index == 0)
    {
        IReadOnlyList<int> ids = set.Read<int>();            // [1]
    }
    else
    {
        IReadOnlyList<string> labels = set.Read<string>();   // ["two"]
    }

    // ...or, asynchronously:
    // await foreach (var value in set.ReadAsync<int>(cancellationToken)) { }
}
```

A cursor exposes:

- `Index` — its 0-based position among the **column-bearing** sets only.
- `FieldCount` — the number of columns in the set.
- `ColumnNames` — a snapshot taken when the cursor was produced; it stays valid after the outer traversal advances.
- `Read<T>()` / `ReadAsync<T>(ct)` — the one-shot read of this set (eager or lazy).

Traversal rules:

- **One-shot and forward-only.** Enumerating the result a second time, or mixing enumeration with positional `Read<T>()`/`ReadAsync<T>()`, throws `InvalidOperationException`. Each set can be read once; a second read, or a cursor used after the outer traversal advanced or ended, throws `InvalidOperationException`. A cursor whose owning result was disposed throws `ObjectDisposedException`.
- **Column-less sets are skipped.** Leading, intermediate and trailing sets without columns (DDL/DML) are skipped and do not count toward `Index`; a set with columns but no rows is still yielded. Rows of the current set that were not read are dropped automatically when the traversal advances, so the next set is read intact.
- **Cancellation.** `await foreach (var set in result.WithCancellation(ct))` cancels the outer traversal; `set.ReadAsync<T>(ct)` honors its own token. Cancellation throws `OperationCanceledException` and ends the traversal for good.
- **Outputs.** `OutputParameters`/`ReturnValue` remain available once the sets are exhausted, but reading them first closes the reader, so a later enumeration throws `InvalidOperationException`; accessing outputs while a traversal is active is rejected.
- **Ownership.** Disposing the outer enumerator (for example `break` in a `foreach`) invalidates its cursors but does not dispose the `ProcedureResult`; `using`/`await using` still releases the reader and command.

A buffering `ReadAllAsync` that materialises every set at once is intentionally not provided: the traversal is forward-only and consumes one set at a time.

Unlike the streaming `ProcedureResult`, [`BatchResult`](25-sql-batch.md#multiple-result-sets) enumerates an eager in-memory buffer through the identical cursor surface and traversal rules; it owns no reader and is not disposable.

### Async

`ExecuteRawAsync` opens the reader asynchronously; `ReadAsync<T>()` returns an `IAsyncEnumerable<T>` over the rows of the current set. `await using` disposes the result asynchronously. A `params` parameter must be last, so a `CancellationToken` cannot be combined with the expanded form: pass the token with the collection form `ExecuteRawAsync(sql, [p1, p2], cancellationToken)`, or use the token-less expanded form `ExecuteRawAsync(sql, new ProcedureParameter(...))`.

```csharp
await using var result = await dataSession.ExecuteRawAsync(
    "select id from simple_entity order by id",
    Array.Empty<ProcedureParameter>(),
    cancellationToken);

var ids = new List<int>();
await foreach (var id in result.ReadAsync<int>(cancellationToken))
    ids.Add(id);
```

### Output parameters and return values

A [`ProcedureParameter`](xref:NextORM.Core.ProcedureParameter) describes the name, value and the ADO.NET options `Direction`, `DbType`, `Size` and `TypeName`:

```csharp
public readonly record struct ProcedureParameter(
    string Name,
    object? Value,
    ParameterDirection Direction = ParameterDirection.Input,
    DbType? DbType = null,
    int? Size = null,
    string? TypeName = null);
```

Declare output and return-value parameters by direction. ADO.NET only populates them once the reader is closed, so `OutputParameters` and `ReturnValue` close the reader **on first access** and discard any result set not yet read. The example below targets SQL Server (`exec` with output parameters); the underlying ADO.NET provider supplies the support.

```csharp
using var result = dataSession.ExecuteRaw(
    "exec @result = dbo.usp_Add @a = @a, @b = @b, @sum = @sum output",
    [
        new ProcedureParameter("result", null, ParameterDirection.ReturnValue),
        new ProcedureParameter("a", 2),
        new ProcedureParameter("b", 3),
        new ProcedureParameter("sum", null, ParameterDirection.Output, DbType.Int32),
    ]);

var sum = result.OutputParameters[0].Value;   // closes the reader and returns 5
var returnValue = result.ReturnValue;         // same snapshot
```

`OutputParameters` is an `IReadOnlyList<ProcedureOutputParameter>` (`Name`, `Value`, `Direction`); `DBNull` is normalised to `null`. `ReturnValue` is the value of the `ParameterDirection.ReturnValue` parameter, or `null` when none was declared. Both properties return a snapshot, so the live `DbParameter` is never exposed.

`ReturnValue` is populated only for a **stored-procedure command type** (see [`ExecuteProcedure`](#stored-procedures-executeprocedure)), and only where the provider has a return status (SQL Server). A text command such as `EXEC` is provider-dependent and typically leaves it unset — capture the value with a `ParameterDirection.Output` parameter instead.

`TypeName` (the provider type name of a structured / table-valued parameter) is supported **only on SQL Server**, where it also marks the parameter `SqlDbType.Structured`. It remains usable with a legacy `DataTable`/`IEnumerable<SqlDataRecord>` value, but the recommended entry point is [`ProcedureParameter.Table<T>`](#table-valued-parameters). PostgreSQL, MySQL/MariaDB, SQLite and ClickHouse reject `TypeName` with `ArgumentException` (they emulate a table parameter with a bound array or a JSON document and have no named type); only the in-memory context has no table parameters at all.

### Stored procedures (`ExecuteProcedure`)

A stored procedure is invoked by name with the dedicated API, which sends the command with `CommandType.StoredProcedure`:

```csharp
// DataSession, and the IRawCommandExecutor role on IDataSession
public ProcedureResult ExecuteProcedure(string name, params IReadOnlyList<ProcedureParameter> parameters);

// async: the expanded form has no token; pass a CancellationToken with the collection form
public Task<ProcedureResult> ExecuteProcedureAsync(string name, params IReadOnlyList<ProcedureParameter> parameters);
public Task<ProcedureResult> ExecuteProcedureAsync(string name, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default);

// parameterless async convenience overload for IDataSession
public static Task<ProcedureResult> ExecuteProcedureAsync(this IDataSession dataSession, string name, CancellationToken cancellationToken = default);
```

> **SQL injection.** `name` is **not** quoted, escaped or parameterised — it is set as the command's text. Never pass untrusted input as the procedure name. Parameter names are supplied without the provider prefix (for example `@` on SQL Server).

The result is the same [`ProcedureResult`](xref:NextORM.Core.ProcedureResult) as for `ExecuteRaw`: `Read<T>()`/`ReadAsync<T>()` consume the procedure's result sets in order, and `OutputParameters`/`ReturnValue` close the reader on first access. Support is advertised by [`ISqlDialect.SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures): **SQL Server, PostgreSQL and MySQL/MariaDB** execute procedures; **SQLite, libSQL, ClickHouse and the in-memory** context throw `NotSupportedException` before opening a connection.

```csharp
// SQL Server: a procedure's own return status comes back through a ReturnValue parameter.
using var result = dataSession.ExecuteProcedure(
    "dbo.usp_Add",
    [
        new ProcedureParameter("result", null, ParameterDirection.ReturnValue, DbType.Int32),
        new ProcedureParameter("a", 2, DbType.Int32),
        new ProcedureParameter("b", 3, DbType.Int32),
        new ProcedureParameter("sum", null, ParameterDirection.Output, DbType.Int32),
    ]);

var outputs = result.OutputParameters;   // "sum" -> 5
var returnValue = result.ReturnValue;    // the procedure's return status
```

| Provider | Generated call | Notes |
|---|---|---|
| SQL Server | `exec name ...` | `Output`/`InputOutput` parameters, and a `ReturnValue` parameter for the procedure's own return status. |
| PostgreSQL | `CALL name(...)` | Invokes **procedures** (PostgreSQL 11+) only. An `INOUT`/`OUT` parameter's value comes back as a result-row column, and Npgsql copies it into `OutputParameters` when the reader is closed — so `OutputParameters` is populated for an `INOUT` procedure. Call a **function** through `ExecuteRaw` instead. |
| MySQL / MariaDB | `CALL name(...)` | `IN`, `OUT` and `INOUT` parameters (`OutputParameters`), plus result sets through `Read<T>()`. No return value. |
| SQLite / libSQL / ClickHouse / in-memory | — | `NotSupportedException` (the capability is `false`). |

A PostgreSQL function is invoked through `ExecuteRaw`:

```csharp
using var result = dataSession.ExecuteRaw("select f(@a) as value", [new ProcedureParameter("a", 21)]);
var value = result.Read<int>()[0];
```

### Table-valued parameters

A table can be passed as a **parameter** (not as a `FROM` source) through the `ProcedureParameter.Table<T>` factories, which produce an input parameter carrying an `IEnumerable<T>` row set:

```csharp
public static ProcedureParameter Table<T>(string name, IEnumerable<T> rows);
public static ProcedureParameter Table<T>(string name, string typeName, IEnumerable<T> rows);
```

For example, a scalar set binds a single column and an entity set one column per mapped property:

```csharp
var ids = ProcedureParameter.Table("ids", new[] { 1, 2, 3 });   // a single int column

var employees = ProcedureParameter.Table("rows", new[]          // one column per mapped property
{
    new TvpRow { Id = 1, Name = "alpha" },
    new TvpRow { Id = 2, Name = "beta" },
});
```

The parameter is then passed to `ExecuteRaw`/`ExecuteProcedure` like any other input parameter; the SQL that consumes it is provider-specific (see the table and the per-provider examples below).

* **Row type.** A **scalar** row type (a primitive, `string`, `decimal`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`, `TimeSpan`, `byte[]`, an enum or a nullable of these) binds as a single column. Any other type is treated as a **mapped entity**: the columns are its non-computed mapped properties, in metadata order, **including identity columns** (the same mapping as a bulk insert). A `Range<T>` property maps to two columns and is not supported.
* **Capability.** [`ISqlDialect.SupportsTableValuedParameters`](xref:NextORM.Core.ISqlDialect.SupportsTableValuedParameters) gates the feature: **SQL Server** binds natively, **PostgreSQL, MySQL/MariaDB and SQLite** emulate with a typed array or a JSON document, **ClickHouse** emulates with a bound `Array(T)`/`Array(Tuple(...))` expanded server-side with `arrayJoin(@p)`, and the **in-memory context and libSQL** throw `NotSupportedException`.
* **`TypeName`** is **SQL Server only** (the user-defined table type). PostgreSQL, MySQL/MariaDB, SQLite and ClickHouse reject it with `ArgumentException`; call `Table(name, rows)` there.
* **Decimal precision/scale.** A mapped-entity `decimal` column can declare its precision/scale with [`DecimalPrecision`](xref:NextORM.Core.DecimalPrecisionAttribute) (`[DecimalPrecision(12, 4)]`) or fluently with `Property(x => x.Amount).DecimalPrecision(12, 4)`. The pair is provider-neutral and validated against the type actually bound for the column, as precision `1..38` and `0 <= scale <= precision` (SQL Server's maximum). A bound provider type of `decimal` is required: a non-decimal model mapped through a value converter to `decimal` is accepted, while a `decimal` model mapped to a non-decimal representation (a converter to `string` or a `JsonColumn` mapping) is rejected. An out-of-range pair throws `ArgumentOutOfRangeException` (the parameter name is `precision` or `scale`); a non-decimal bound type, or a pair with only one of precision/scale declared, throws `InvalidOperationException`. SQL Server then binds the column as `decimal(precision, scale)` and ClickHouse as `Decimal(precision, scale)`; without a declaration the provider default applies (SQL Server `decimal(38,18)`, ClickHouse `Decimal(38, 10)`). A scalar `decimal` row type has no property to annotate and keeps the provider default.
* **Fluent mapping and attributes.** Declaring even one property fluently (`Property(x => ...)`) maps **only** the properties declared on the builder for that entity; the attributes (`[Column]`, [`DecimalPrecision`](xref:NextORM.Core.DecimalPrecisionAttribute), and the rest) on the properties that were not declared are not auto-built and are ignored. Declare every property you need on the builder, or rely entirely on attributes and declare no property fluently.
* **Value converters to `TimeSpan`.** The general write seam lets a value converter own its provider representation — a converted `TimeSpan` is bound as-is, not reduced to the integer duration storage. A table parameter has no native duration binding on the providers without a duration type (SQL Server, SQLite, ClickHouse), so a mapped-entity column whose converter targets `TimeSpan` is rejected with `NotSupportedException` when the columns are built: bind the converted value as its integer storage instead. PostgreSQL `interval` and MySQL/MariaDB `TIME` are native and keep the converted value. This is the **write** seam only: reading a raw-SQL **entity** column follows the ordinary mapper rule — a PostgreSQL `interval` whose value carries a non-zero month component (either sign) into a `TimeSpan` column throws `InvalidCastException`, and a zero-month value converts exactly — while the scalar (`ExecuteScalar<T>`), raw scalar/composite and JSON paths are not covered.
* **Empty set.** An empty sequence is valid and binds an empty table.
* `name`/`rows` are validated (`ArgumentException` for a blank name, `ArgumentNullException` for a null sequence), and a table parameter is input-only.

The SQL that consumes the parameter is provider-specific:

| Provider | How `T` is bound | Sample SQL using `@p` |
|---|---|---|
| SQL Server | `SqlDbType.Structured` + `TypeName` (user-defined table type), streamed as `SqlDataRecord` | `select sum(value) as total from @p` |
| PostgreSQL | scalar → typed array; entity → `jsonb` document | `select sum(x) as total from unnest(@p) as x` / `select x."Id", x."Name" from jsonb_to_recordset(@p) as x("Id" int, "Name" text)` |
| MySQL / MariaDB | JSON document | `select t.Id, t.Name from JSON_TABLE(@p, '$[*]' COLUMNS(Id INT PATH '$.Id', Name varchar(100) PATH '$.Name')) as t` |
| SQLite | JSON document | `select value from json_each(@p)` / `select json_extract(value, '$.Id') as Id from json_each(@p)` |
| ClickHouse | bound `Array(T)` (scalar) / `Array(Tuple(...))` (entity) expanded with `arrayJoin` | `select arrayJoin(@p) as value` / `select t.1, t.2 from (select arrayJoin(@p) as t)` |
| libSQL | — | `NotSupportedException` |
| In-memory | — | `NotSupportedException` |

SQL Server requires a user-defined table type:

```sql
create type dbo.IdList as table (value int not null);
```

```csharp
using var result = dataSession.ExecuteRaw(
    "select sum(value) as total from @p",
    [ProcedureParameter.Table("p", "dbo.IdList", new[] { 1, 2, 3 })]);

var total = result.Read<int>()[0];   // 6
```

On SQL Server the CLR type of each column picks a fixed T-SQL type (a supplied user-defined table type must match it, by ordinal):

| CLR | T-SQL |
|---|---|
| `bool` | `bit` |
| `char` | `nchar(1)` |
| `sbyte`, `short` | `smallint` |
| `byte` | `tinyint` |
| `ushort`, `int` | `int` |
| `uint`, `long` | `bigint` |
| `ulong` | `decimal(20,0)` |
| `float` | `real` |
| `double` | `float` |
| `decimal` | `decimal(38,18)` (or the declared `decimal(p,s)`) |
| `string` | `nvarchar(max)` |
| `Guid` | `uniqueidentifier` |
| `DateTime` | `datetime2` |
| `DateTimeOffset` | `datetimeoffset` |
| `DateOnly` | `date` |
| `TimeOnly` | `time` |
| `TimeSpan` | `bigint` (the mapped duration unit, or ticks) |
| `byte[]` | `varbinary(max)` |

A `decimal` column uses the precision/scale declared with `[DecimalPrecision]` or the fluent mapping, defaulting to `decimal(38,18)`. For a different precision/scale on any other type or a non-`max` string length, declare the user-defined table type explicitly and pass a legacy `DataTable` with `ProcedureParameter.TypeName` instead of the `Table<T>` factory.

The emulating providers (PostgreSQL, MySQL/MariaDB, SQLite) serialize the rows as JSON with these conventions: `null` → JSON `null`, `DateTime`/`DateTimeOffset` → ISO-8601 strings, `DateOnly` → `yyyy-MM-dd`, `TimeOnly` → `HH:mm:ss.fffffff`, `TimeSpan` → its invariant `c` form when the provider has a native duration type (PostgreSQL `interval`, MySQL/MariaDB `TIME`), otherwise its stored integer (the mapped duration unit, or ticks — for example SQLite), `Guid` → its `D` form, `byte[]` → base64, enums → their underlying number, and `NaN`/`±∞` → `NotSupportedException` (no JSON representation). These JSON conventions are the table-parameter **write** path and are not covered by the interval-to-`TimeSpan` mapper rule, which applies to mapped entity columns (a raw-SQL entity read included).

On PostgreSQL an entity set is a `jsonb` document whose object keys are the mapped column names:

```csharp
using var result = dataSession.ExecuteRaw(
    "select x.\"Id\", x.\"Name\" from jsonb_to_recordset(@rows) as x(\"Id\" int, \"Name\" text)",
    [ProcedureParameter.Table("rows", employees)]);
```

On ClickHouse a scalar set is a native `Array(T)` and an entity set an `Array(Tuple(...))`; the server expands either with `arrayJoin`. A scalar set has a typed source — `FromArrayJoin` over the captured array — while an entity set is expanded by the raw SQL below:

```csharp
public sealed class TvpRow
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

// scalar set -> typed arrayJoin source over the captured array
var ids = new[] { 3, 1, 2 };
var values = dataSession.FromArrayJoin(() => ids)
    .OrderBy(r => r.Value)
    .Select(r => r.Value)
    .ToList();   // [1, 2, 3]

// entity set -> select t.1, t.2 from (select arrayJoin(@rows) as t)
using (var result = dataSession.ExecuteRaw(
    "select t.1 as Id, t.2 as Name from (select arrayJoin(@rows) as t) order by Id",
    [ProcedureParameter.Table("rows", new[]
    {
        new TvpRow { Id = 2, Name = "beta" },
        new TvpRow { Id = 1, Name = null },
    })]))
{
    var rows = result.Read<TvpRow>();
}
```

ClickHouse has no stored procedures, so an entity table parameter is consumed by `ExecuteRaw`/`ExecuteRawAsync` SQL calling `arrayJoin` — `ExecuteProcedure` throws `NotSupportedException` there ([`SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures)); a scalar set instead uses the typed `FromArrayJoin` source shown above, which binds the captured array as the same single array parameter. The provider sets the driver's explicit `ClickHouseType`, wrapping a nullable column in `Nullable(...)`, so a null element and an empty array round-trip; an empty set binds an empty array, and null elements, nullable columns and empty sets are covered by the provider tests. Only CLR types with a ClickHouse mapping are supported (the scalar column set: the integer types, `float`/`double`, `decimal` as `Decimal(38, 10)`, `bool`, `string`/`char`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`, an enum as its underlying number; `TimeOnly` binds as `String` formatted invariantly as `HH:mm:ss.fffffff`, `TimeSpan` as `Int64` in its mapped duration unit (ticks by default), and `byte[]` as `String`); any other column type throws `NotSupportedException`. A `decimal` column binds as `Decimal(38, 10)` by default or as the declared `Decimal(precision, scale)`. A scalar `sbyte`/`ushort`/`uint`/`ulong` binds as the native `Int8`/`UInt16`/`UInt32`/`UInt64` and `char` as `String`, the same ClickHouse type as the matching entity column. A `byte[]` column is bound as `String`, so the row reader materialises it as a `string`, not a `byte[]` — do not rely on a `byte[]` round-trip. The whole set is bound as one array parameter — this is not a streaming or binary bulk path, so keep very large sets on the provider's bulk-insert API.

### Mapping, parameters and caching

* **Mapper cache is shape-keyed, not SQL-keyed.** The result mapper is cached by the reader's ordered column names and the result type, so two statements that return the same shape share a mapper and arbitrary SQL text does not grow the cache. Parameter values are still best passed as [`ProcedureParameter`](xref:NextORM.Core.ProcedureParameter) rather than inlined, both for injection safety and to keep the SQL text stable.
* **Mapping.** `T` is either a scalar (column 0) or a mapped entity with a parameterless constructor. Any other type throws `NotSupportedException`.
* **Context services.** Raw commands run through the same executor as the rest of the context, so they honour the current transaction, the command timeout, interceptors and logging.
* **Provider support.** The in-memory context does not support raw commands and throws `NotSupportedException`. Stored procedures require `ISqlDialect.SupportsStoredProcedures` (SQL Server, PostgreSQL, MySQL/MariaDB); SQLite, libSQL and ClickHouse throw `NotSupportedException` before opening a connection. Table-valued parameters require `ISqlDialect.SupportsTableValuedParameters` (SQL Server, PostgreSQL, MySQL/MariaDB, SQLite, ClickHouse); the in-memory context and libSQL throw `NotSupportedException`.

## Provider differences

| Provider | Behaviour |
|---|---|
| SQLite | Statement passed through verbatim; parameters bound by name (`@name` works with `Microsoft.Data.Sqlite`; generated SQL normally uses `$name`). |
| libSQL | Statement passed through verbatim; parameters bound by name (`$name`). |
| SQL Server | Statement passed through verbatim; `@name` parameters. |
| PostgreSQL | Statement passed through verbatim; `@name` parameters. |
| MySQL | Statement passed through verbatim; `@name` parameters. |
| MariaDB | Statement passed through verbatim; `@name` parameters. |
| ClickHouse | Statement passed through verbatim; `@name` parameters (rewritten to `{name:Type}` by the driver). |
| In-memory | [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String)) and [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object)) are not supported ([`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) throws `NotSupportedException`); use a SQL provider for raw statements. |

## PostgreSQL server administration

NextORM builds and runs application queries and can send caller-written SQL. It does not provide dedicated fluent builders for `REPACK`, logical replication administration, or autovacuum. If you send an administrative command through `ExecuteRaw`, PostgreSQL determines whether the command is available and permitted in that session and transaction. Raw execution is not a guarantee of support for a particular command. Configure server policies such as autovacuum through PostgreSQL administration.

To read a system view, you can supply your own query through the generic raw SQL path; this is not a dedicated system-view API. The [query-tag example](15-query-hints.md) uses `pg_stat_activity` to find tagged statements. The documented [PostgreSQL system functions](../scalar-functions/09-system-functions.md) are a separate surface: `pg_*` function readers are not system-view mappings.

For runtime settings, `current_setting` reads a value, `set_config` sets it for the transaction or session, and `pg_settings_get_flags` reports flags for a named setting. These helpers do not manage persistent server configuration. PostgreSQL planner, I/O, and foreign-key check improvements do not require a new NextORM API.

### PostgreSQL 19: WAIT FOR LSN

If your application writes to a PostgreSQL 19 primary and reads from an asynchronous standby, use PostgreSQL's [WAIT command](https://www.postgresql.org/docs/19/sql-wait.html) to understand the replay requirement. NextORM's `ExecuteRaw` and `ExecuteRawAsync` send caller-written SQL through the connection used by the data context. They don't choose a standby, capture the write position, or manage retries or failover. The general raw SQL API isn't evidence of a verified NextORM standby integration.

1. After the write commits on the primary, capture and retain a target log sequence number (LSN) at or after the end of the relevant commit record.
2. Select the PostgreSQL 19 standby connection yourself. On the standby that will serve the read, issue `WAIT FOR LSN` as a top-level command before the read takes its snapshot or acquires locks. Run the wait outside a transaction block or as its first statement. The default `standby_replay` mode waits for the standby to apply the write-ahead log (WAL) through the target; write or flush alone doesn't establish replay.
3. Set a positive server `TIMEOUT` to bound the wait; zero or an omitted timeout waits indefinitely on the server. Treat timeout or promotion before reaching the target as an unsuccessful wait, not a signal to read. With `NO_THROW`, check the returned status for `success`, `timeout`, or `not in recovery`; without it, PostgreSQL raises an error for timeout or promotion during the wait. Other errors can still occur.
4. Read from the selected standby only after success and with a fresh snapshot. If the wait fails or the server role or timeline changes, recheck the destination and whether the target LSN still applies before retrying or choosing a fallback. PostgreSQL compares numeric LSNs, not timelines; your application is responsible for timeline validation when needed.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DCM-001`](../features/index.md#dcm-001) | Parameterized `ExecuteRaw` command |
| [`DCM-002`](../features/index.md#dcm-002) | Call a stored procedure (`ExecuteProcedure`) |
| [`DCM-003`](../features/index.md#dcm-003) | Table-valued parameter (`ProcedureParameter.Table`) |
| [`QSL-001`](../features/index.md#qsl-001) | Raw SQL table source with `FromSql` |
| [`QSL-002`](../features/index.md#qsl-002) | Replace the SQL of a typed query with `WithSql` |
| [`QSL-003`](../features/index.md#qsl-003) | SQL parameters in `FromSql` |

## See also

* [Plan cache and reuse](../engine/03-plan-cache-and-reuse.md) - options for reusing queries.
* [Scalar functions](../scalar-functions/index.md) - stay in LINQ instead of dropping to raw SQL.
* [Provider overview](../connecting-providers/overview.md) - parameter placeholder per provider.

---

Source: `src/nextorm.core/Query/Commands/QueryCommandExtensions.cs:7`, `src/nextorm.core/Builders/Entity/EntityExtensions.cs:5`, `src/nextorm.core/Query/RawSqlOverride.cs:3`, `src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs:634`, `src/nextorm.core/DataSession/DataSessionExtensions.cs` (`FromSql`), `src/nextorm.core/DataSession/Sql/SqlSourceRenderer.cs` (`MakeRawSqlSource`);
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:671`, `:698`, `:713`;
`src/nextorm.core/DataSession/Procedures/ProcedureParameter.cs`, `src/nextorm.core/DataSession/Procedures/ProcedureResult.cs`, `src/nextorm.core/DataSession/Roles/IRawCommandExecutor.cs` (`ExecuteRaw`/`ExecuteRawAsync`/`ExecuteProcedure`/`ExecuteProcedureAsync`, including the expanded `params` overloads), `src/nextorm.core/DataSession/DataSession.cs` (concrete implementations of the same raw-command overloads), `src/nextorm.core/DataSession/Dialect/ISqlDialect.cs` (`SupportsStoredProcedures`, `SupportsTableValuedParameters`), `tests/nextorm.sqlite.tests/Raw/RawCommandTests.cs`, `tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.Raw.cs`, `tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.StoredProcedures.cs`, `src/nextorm.core/DataSession/Parameters/TableParameterValue.cs`, `src/nextorm.core/DataSession/Parameters/TableParameterBinder.cs`, `src/nextorm.core/DataSession/Procedures/ProcedureParameter.cs` (`Table<T>`), `src/nextorm.sqlserver/SqlServerDataSession.cs`, `src/nextorm.postgres/PostgresDataSession.cs`, `src/nextorm.mysql/MySqlDataSession.cs`, `src/nextorm.sqlite/SqliteDataSession.cs`, `src/nextorm.clickhouse/ClickHouseDataSession.cs`, `tests/nextorm.clickhouse.tests/Raw/TableValuedParameterTests.cs`, `tests/nextorm.integration.tests/ClickHouse/ClickHouseTableValuedParameterTests.cs`.

## PostgreSQL 19 EXPLAIN with I/O reporting

Use `ExecuteRaw` with a caller-written statement to obtain a PostgreSQL 19 plan with `EXPLAIN (ANALYZE, IO)`. `ANALYZE` executes the statement; use a trusted read-only `SELECT` for diagnostics unless you deliberately intend its side effects. JSON format returns the plan text in one result row. I/O fields depend on the scan node and observed activity; enabling `IO` does not guarantee nonzero counters.

```csharp
using var result = dataSession.ExecuteRaw("EXPLAIN (ANALYZE, IO, FORMAT JSON) SELECT 42");
string plan = result.Read<string>()[0];
```

This raw call bypasses NextORM's query planner and plan cache. It does not prepend options to a LINQ-generated or already prepared NextORM command. If you explicitly send `EXPLAIN ... EXECUTE` for a server-prepared statement on the same session, PostgreSQL can reuse its existing plan; do not interpret that as a fresh planning run. `Hint()` remains the separate `pg_hint_plan` comment path, not an EXPLAIN option.
