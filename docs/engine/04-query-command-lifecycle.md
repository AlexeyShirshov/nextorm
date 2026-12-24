# Query commands: lifecycle, mutability, and reuse

> **Rule.** For different terminal operations on the same SQL query, keep the fluent builder and create a separate `QueryCommand<TResult>` for each execution. Do not expect a previously executed command to reset itself. Reusing a query plan does not require reusing the same instance.

## A separate command for each execution

Assume `SimpleEntity` is mapped, `dataContext` is available, and `ct` is a `CancellationToken`:

```csharp
var ordered = dataContext.From<SimpleEntity>().OrderBy(e => e.Id);
var first = await ordered.Select(e => e.Id).FirstOrDefaultAsync(ct);
var ids = await ordered.Select(e => e.Id).ToListAsync(ct);
```

Each `Select` creates a new command, so these are two independent database operations. If you need all rows anyway, reading the list once and taking its first item locally is usually cheaper than two executions.

This shorter-looking variant is not a safe pattern:

```csharp
var command = ordered.Select(e => e.Id);
var first = await command.FirstOrDefaultAsync(ct);
var ids = await command.ToListAsync(ct); // unsafe assumption
```

Nothing guarantees that the second call throws, returns only one row, or restores the original unrestricted shape. Do not build code on reusing an executed command across different terminals.

## Lifecycle in order

- **Build.** `From`/`Where`/`OrderBy` return a fluent builder; `Select` returns a `QueryCommand<TResult>` describing the query. Building executes nothing.
- **Prepare.** A terminal first adjusts the command for the result it needs, then the planner produces SQL and a row mapper, reuses a cached plan when eligible, binds runtime values, and executes.
- **Execute.** Rows are read from the database and materialized into `TResult` values.

The plan cache stores reusable preparation for a query shape, while the command instance is the mutable execution description a terminal works with. A fresh instance with the same shape can reuse the cached plan. See the [query pipeline](01-query-pipeline.md) for the stages and [plan cache and reuse](03-plan-cache-and-reuse.md) for the cache rules.

## What terminals adjust

The row limits below are described in [Sorting and paging](../guide/06-sorting-and-paging.md):

| Terminal family | Adjustment before preparation |
|---|---|
| `First`/`FirstOrDefault` and async forms | limit 1, and `SingleRow` |
| `Single`/`SingleOrDefault` and async forms | requests up to 2 rows, so a second row is detected |
| `Any`/`AnyAsync` | tests existence with `EXISTS`, ignoring the projection; on the ordinary SQL path it may retain `IgnoreColumns` |

These adjustments become part of the prepared shape. Reusing the same terminal can reuse that shape; restoring `IgnoreColumns` for a later unrestricted execution would change the column-plan hash and require re-preparation. Hence a limit or flag may persist: terminals do not implicitly reset the command for the next, different terminal.

This describes the ordinary SQL `QueryCommand` path. It is not a universal contract for `SourceDataContext`, in-memory, or `IQueryable`-backed paths, or for every provider; see the [LINQ provider](../guide/38-linq-provider.md). Rely on the fresh-command pattern below rather than on whether a particular mutation persists.

## Choosing reuse

- **One-off or varied terminals:** create a fresh command from the builder for each execution. When the query is eligible, the implicit plan cache is still reused (see [plan cache and reuse](03-plan-cache-and-reuse.md)).
- **Repeated execution with different values:** use the handle returned by `PrepareBuffered()` or `PrepareStreaming()`, which is designed for re-execution. Normal `QueryCommand` terminals execute against the context the query was built from, whereas prepared terminals take the `IDataContext` as an explicit argument. Keep one active operation per context and per connection; a streaming operation stays active until its reader is exhausted or disposed. Reader examples are in [plan cache and reuse](03-plan-cache-and-reuse.md).
- **Variants and export.** `QueryCommand.Limit(...)` returns a clone for a variant query; terminal adjustments are instead applied to the instance being executed. `ToQueryCommand()` exports a native command without executing it, without guaranteeing a fresh copy. Cloning after a terminal adjustment does not undo that adjustment.

## See also

- [Query pipeline](01-query-pipeline.md)
- [Plan cache and reuse](03-plan-cache-and-reuse.md)
- [Sorting and paging](../guide/06-sorting-and-paging.md)
- [LINQ provider](../guide/38-linq-provider.md)
