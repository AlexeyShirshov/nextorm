---
name: nextorm-performance
description: "Write or review efficient NextORM C# queries. Use for slow reads, N+1, plan caching, PrepareBuffered, allocations, streaming, оптимизация запросов and повторное использование планов NextORM."
---

# Optimize a NextORM read

Identify resolved NextORM version, provider, runtime, mapping, expected result and workload. Inspect the actual terminal and SQL before changing the code. Keep tenant and transaction boundaries, cancellation, ordering, duplicates and null behavior intact.

## Start with database work

- Count actual commands per operation, rows transferred and selected columns. Check for a terminal inside a loop. Batch related keys when semantics allow. Preserve parent rows with no matches and restore input order and duplicate keys if required.
- Keep filters, aggregates, sorting and paging in the builder. Project only consumed fields. Use AnyAsync for existence, Count for cardinality, Single for a uniqueness contract. Avoid replacing Single with First for speed.
- Inspect the provider plan on representative test data. Separate scans, sorts and index issues from client allocations. A plan cache hit still executes SQL.
- For large exports consider WriteJson or WriteCsv to a caller-owned stream when supported and compatible with output formatting. For incremental reads inspect PrepareStreaming and release readers on early exit. Do not hold a reader open across unrelated work.

## Worked case — existence

Assume quickstart IOrder and a non-null captured status. This loads every matching ID:

```csharp
var ids = await ctx.From<IOrder>().Where(o => o.Status == status)
    .Select(o => o.Id).ToListAsync();
bool found = ids.Count != 0;
```

If the caller only needs the boolean:

```csharp
bool found = await ctx.From<IOrder>()
    .Where(o => o.Status == status).AnyAsync();
```

Expect a single existence check, logically SELECT EXISTS(SELECT 1 FROM orders WHERE status = @status) or a provider equivalent. Check zero, one and many matches. Both versions can issue one command. The gain to verify is fewer rows transferred and no ID list.

## Reuse the right thing

Start with the implicit structural plan cache. Capture changing scalar values in a stable expression. Execute with A, B, A and verify fresh results. Do not build a different constant expression per value. A different projection, sort or predicate can change shape. For parameterized IN test empty, null-containing and varying lengths. PostgreSQL may bind a native array. Check the total parameter limit.

For repeated independent reads of the same shape, benchmark explicit preparation against that warm baseline. Avoid preparing inside the loop. Example for a small customer directory that must be re-read after each update:

```csharp
var directory = ctx.From<ICustomer>().OrderBy(c => c.Id)
    .Select(c => c.Id).PrepareBuffered();
var before = await directory.ToListAsync(ctx);
// The application updates the directory here.
var after = await directory.ToListAsync(ctx);
```

Expect SELECT id FROM customers ORDER BY id twice. Preparation reuses work, not rows. Explicit preparation bypasses implicit plan storage. Keep command use sequential within the supported context lifetime. Verify version-specific parameter binding and concurrency before sharing. Do not introduce a global context or change cache settings without measurements.

## Verify

Build and run provider tests first. Compare original and candidate on the same fixture, parameters, transaction and connection policy. Record cold first call separately. Warm both paths and alternate runs in Release. Report sample count, median and p95 latency, commands/op, rows/op and allocated bytes/op where measured. Use an async-aware benchmark harness for allocations. Show the SQL shape and any unmeasured fields. Keep the simpler path when results are inconclusive.
