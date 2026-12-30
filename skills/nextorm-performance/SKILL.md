---
name: nextorm-performance
description: "NextORM 1.3.1 Session API. Write or review efficient NextORM C# queries. Use for slow reads, N+1, plan caching, PrepareBuffered, allocations, streaming, оптимизация запросов and повторное использование планов NextORM."
---

# Optimize a NextORM read

Identify resolved NextORM version, provider, runtime, mapping, expected result and workload. Inspect the actual terminal and SQL before changing the code. Keep tenant and transaction boundaries, cancellation, ordering, duplicates and null behavior intact.

## Session and command lifetime in 1.3.1

Examples receive an existing IDataSession session. Borrow the scoped session. Do not dispose an injected session or open a second one for a prepared read. Use the provider session for explicit execution. Keep the application's existing scope and connection ownership.

A QueryCommand<TResult> is mutable. If two independent reads are required, reuse the builder and create a fresh command for each terminal:

```csharp
var ordered = session.From<IOrder>().OrderBy(o => o.Id);
var first = await ordered.Select(o => o.Id).FirstOrDefaultAsync();
var all = await ordered.Select(o => o.Id).ToListAsync();
```

Do not run both terminals on a single projected command. A row limit can survive the first call. If all rows are needed from the same snapshot, read once and take the first item from that list.

## Start with database work

- Count actual commands per operation, rows transferred and selected columns. Check for a terminal inside a loop. Batch related keys when semantics allow. Preserve parent rows with no matches and restore input order and duplicate keys if required.
- Keep filters, aggregates, sorting and paging in the builder. Project only consumed fields. Use AnyAsync for existence, Count for cardinality, Single for a uniqueness contract. Avoid replacing Single with First for speed.
- Inspect the provider plan on representative test data. Separate scans, sorts and index issues from client allocations. A plan cache hit still executes SQL.
- For large exports consider WriteJson or WriteCsv to a caller-owned stream when supported and compatible with output formatting. For incremental reads inspect PrepareStreaming and release readers on early exit. Do not hold a reader open across unrelated work.

## Worked case — existence

Assume quickstart IOrder and a non-null captured status. This loads every matching ID:

```csharp
var ids = await session.From<IOrder>().Where(o => o.Status == status)
    .Select(o => o.Id).ToListAsync();
bool found = ids.Count != 0;
```

If the caller only needs the boolean:

```csharp
bool found = await session.From<IOrder>()
    .Where(o => o.Status == status).AnyAsync();
```

Expect a single existence check, logically SELECT EXISTS(SELECT 1 FROM orders WHERE status = @status) or a provider equivalent. Check zero, one and many matches. Both versions can issue one command. The gain to verify is fewer rows transferred and no ID list.

## Reuse the right thing

Start with the implicit structural plan cache. Capture changing scalar values in a stable expression. Execute with A, B, A and verify fresh results. Do not build a different constant expression per value. A different projection, sort or predicate can change shape. For parameterized IN test empty, null-containing and varying lengths. PostgreSQL may bind a native array. Check the total parameter limit.

For repeated independent reads of the same shape, benchmark explicit preparation against that warm baseline. Avoid preparing inside the loop. Example for a small customer directory that must be re-read after each update:

```csharp
var directory = session.From<ICustomer>().OrderBy(c => c.Id)
    .Select(c => c.Id).PrepareBuffered();
var before = await directory.ToListAsync(session);
// The application updates the directory here.
var after = await directory.ToListAsync(session);
```

Expect SELECT id FROM customers ORDER BY id twice. Preparation reuses work, not rows. Explicit preparation bypasses implicit plan storage. Keep command use sequential within the supported session lifetime. Verify version-specific parameter binding and concurrency before sharing. Do not introduce a global session or change cache settings without measurements.

## Parameterized repeated reads

For repeated reads with changing status, compare the implicit cache against a single explicitly prepared command. Bind slot zero at execution. Keep preparation outside the loop.

```csharp
var byStatus = session.From<IOrder>()
    .Where(o => o.Status == SqlFunctions.Parameter<string>(0))
    .OrderBy(o => o.Id)
    .Select(o => o.Id)
    .PrepareBuffered();
var paid = await byStatus.ToListAsync(session, "Paid");
var pending = await byStatus.ToListAsync(session, "Pending");
var again = await byStatus.ToListAsync(session, "Paid");
```

Expect three executions with the same SQL shape and new bound values. Check the first and last sequences against the original SQL and verify that the middle result differs on seeded data. The default PreparedCommandCache.Connection reuses a command per connection. Measure preparation separately.

## Verify

Build and run provider tests first. Compare original and candidate on the same fixture, parameters, transaction and connection policy. Record cold first call separately. Warm both paths and alternate runs in Release. Report sample count, median and p95 latency, commands/op, rows/op and allocated bytes/op where measured. Use an async-aware benchmark harness for allocations. Show the SQL shape and any unmeasured fields. Keep the simpler path when results are inconclusive.
