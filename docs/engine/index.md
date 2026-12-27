# How the engine works

> A query moves from description to result: you build its shape, NextORM prepares and renders provider-specific SQL, the executor runs it, and the chosen terminal shapes the result. This section explains those stages and the two ways to reuse preparation: the implicit plan cache and explicit `PrepareBuffered`. For step-by-step usage, see the [Guide](../guide/03-filtering-where.md); for caching rules, see [Plan cache and reuse](03-plan-cache-and-reuse.md).

**Prerequisites:** [Quickstart](../getting-started/02-quickstart.md) · [Entities and metadata](../getting-started/03-entities-and-metadata.md).

## The pipeline at a glance

A terminal is the call that runs the query and returns the result in a chosen shape.

Every query follows the same route from description to result:

- A **builder factory** on the context starts the statement. For a query, `session.From<TEntity>()` returns an [`EntityBuilder<TEntity>`](xref:NextORM.Core.EntityBuilder`1), and fluent operators (`Where`, `Join`, `Select`, ...) record the query in a [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1). `From` starts a query; other statement shapes have their own factories (see [builder entry points](#builder-entry-points)).
- A terminal (`ToListAsync`, `FirstAsync`, `AnyAsync`, ...) starts **preparation**. The command becomes a structural `QueryPlan` key, which NextORM looks up in the plan cache.
- On a cache **miss**, NextORM prepares the query, translates it to SQL text and parameters, and pairs it with a compiled row mapper and a `DbCommand`. It then stores the plan in the cache.
- The command runs against the database. The `DbDataReader` supplies result rows, which the mapper materializes or the terminal streams directly.

Use this map to see which component handles each part of the route:

| Piece | Responsibility |
|---|---|
| [`IDataSession`](xref:NextORM.Core.IDataSession) / provider `DataSession` | Connection, metadata, dialect, command creation, and the **builder factories** — `From*` for queries, `Create*Builder` for DML, batch and CTAS. |
| [`EntityBuilder<TEntity>`](xref:NextORM.Core.EntityBuilder`1) | The query builder: fluent LINQ surface (`Where`, `Join`, `Select`, ...), created by a `From*` factory. |
| [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1) | The built query — source, projection, filters, joins, sorting, hints — and its terminals. |
| `QueryPreparer` | Turns the expression tree into prepared clause pieces and plan hashes (via expression visitors). |
| `QueryPlan` / `QueryPlanStore` | The structural plan key and the process-wide implicit SQL plan cache. |
| `SqlBuilder` + `ISqlDialect` | Renders the dialect-specific SQL text and the parameter list. |
| `RowMapperFactory` / `RowMaterializer` | Compiles the row mapper (`IDataRecord` → entity / DTO). |
| `DbCommand` (via `DataSession.CreateCommand`) | The provider command carrying the SQL text and the bound parameters. |
| `QueryExecutor` | Runs the command and owns the ADO.NET reader. |
| `DbDataReader` | The ADO.NET reader over the result set. |
| Terminals | Every output shape: buffered collections, single rows, aggregates and scalars, streamed rows, JSON/CSV, and raw readers/streams. |

## Builder entry points

Choose a statement shape through a factory on [`IDataSession`](xref:NextORM.Core.IDataSession); each factory returns the matching builder. `From` is the **query** factory, not the only one:

| Entry point | Returns | Builds |
|---|---|---|
| `session.From<T>()`, `session.From<T>(o => ...)` | `EntityBuilder<T>` | `SELECT` over a mapped entity, with per-source [options](../guide/01-query-sources.md) |
| `session.From("table")` | `EntityBuilder<TableAlias>` | `SELECT` over a raw table or CTE name |
| `session.FromSql(sql, parameters)` | `EntityBuilder<TableAlias>` | `SELECT` over a derived-table SQL |
| `session.From(() => Db.MyTvf(...))` | `EntityBuilder<T>` | `SELECT` over a table-valued function |
| `session.From(query)` / `session.From(cte)` / `session.From(tempTable)` / `session.From(builder)` | `EntityBuilder<TResult>` (`EntityBuilder<TableAlias>` for a temporary table) | `SELECT` over a subquery, a CTE, a lazy temporary table, or another builder |
| `session.CreateInsertBuilder<T>()`, `CreateBulkInsertBuilder<T>()`, `CreateUpdateBuilder<T>()`, `CreateDeleteBuilder<T>()`, `CreateMergeBuilder<T>()`, `CreateTruncateBuilder<T>()` | `InsertBuilder<T>`, `BulkInsertBuilder<T>`, `UpdateBuilder<T>`, `DeleteBuilder<T>`, `MergeBuilder<T>`, `TruncateBuilder<T>` | DML statements |
| `session.CreateBatchBuilder()` | `BatchBuilder` | several statements in one round trip |
| `builder.ToTable(name)` / `.ToTempTable(name)` / `.AsTempTable()` | CTAS command / `TempTableSource<T>` | materialising a query into a table |

`CreateQueryBuilder<T>()` is an explicit alias of `From<T>()` and returns the same builder. The DML, batch and CTAS surfaces are shown in the Guide: [INSERT](../guide/17-insert-statement.md), [UPDATE](../guide/19-update-statement.md), [DELETE](../guide/18-delete-statement.md), [MERGE](../guide/21-merge-statement.md), [bulk insert](../guide/22-bulk-insert.md), [SQL batch](../guide/25-sql-batch.md), [CREATE TABLE AS](../guide/20-create-table-as.md). The rest of this section follows the query (`From`) path.

## Command execution path

The diagram traces the query from the fluent builder through plan lookup and SQL generation, then through execution and row mapping:

[![Command execution path: EntityBuilder → QueryCommand → QueryPlan → plan-cache lookup → QueryExecutor → DbDataReader → RowMapperFactory → buffered/streamed/scalar/serializing/raw terminals; on a cache miss QueryPreparer → SqlBuilder generate the SQL, and QueryPlanStore backs the lookup.](../assets/diagrams/nextorm-command-execution.svg)](../assets/diagrams/nextorm-command-execution.svg)

## Explicit `PrepareBuffered()`

The second diagram shows explicit reuse: the query is compiled once into an [`IPreparedBufferedQueryCommand<TResult>`](xref:NextORM.Core.IPreparedBufferedQueryCommand`1), which you can execute repeatedly without using the implicit plan cache:

[![Explicit preparation: EntityBuilder → QueryCommand.PrepareBuffered() → GetPreparedQueryCommand → QueryPreparer → SqlBuilder, which forks into RowMapperFactory and CreateCommand, both merged into IPreparedBufferedQueryCommand<TResult>; the compiled command is then executed N times through prepared.ToList(db)/First(db) → QueryExecutor → DbDataReader → result rows, while QueryPlanStore is bypassed.](../assets/diagrams/nextorm-command-execution-prepared.svg)](../assets/diagrams/nextorm-command-execution-prepared.svg)

## In this section

* [Query pipeline: fluent to SQL](01-query-pipeline.md) — trace query intent through preparation, the plan key, and SQL generation.
* [Execution and rows](02-execution-and-rows.md) — follow command execution and choose how to consume its result.
* [Plan cache and reuse: `PrepareBuffered`](03-plan-cache-and-reuse.md) — compare automatic plan reuse with explicit prepared commands.
* [Query command lifecycle](04-query-command-lifecycle.md) — how terminals mutate a command and when to build a separate one.

## See also

* [Filtering (WHERE)](../guide/03-filtering-where.md)
* [Connections](../infrastructure/01-connections.md)
* [Provider overview](../connecting-providers/overview.md)
* [In-memory provider](../connecting-providers/in-memory.md)
