---
name: nextorm-sql-migration
description: "Translate SQL, Dapper or ADO.NET reads into NextORM C# and check equivalent results. Use for SQL migration, rewriting joins, subqueries and paging, including запросы SQL на NextORM."
---

# Migrate a read query

1. Inspect the consumer's project file, central versions, resolved packages, provider, context factory, mappings and nearby tests. Match the installed version. Examples use NextORM's fluent builder. Check package metadata before using a method. Do not assume EF Core extensions exist.
2. Record parameters and types, transaction, tenant filters, expected row grain, duplicates, nullability, output aliases, ordering, paging and the caller's empty-result behavior. Preserve cancellation and timeouts where supported.
3. Translate sources and joins first, then filters, grouping, projection and terminal. Keep the work in SQL until the terminal. Compare the generated command and bound parameter types using the project's existing logging or test hooks. Redact values.
4. Run the original and replacement on identical test data under a stable snapshot. Compare ordered sequences when ordered, otherwise multisets including duplicate counts. Check nulls, empty input, ties and changed parameters. Report build, provider, results and command count separately. Label unexecuted SQL as expected.

## Choose the operation

- LEFT JOIN keeps unmatched rows. Place right-side eligibility in the join predicate when the source SQL does so. Preserve a genuine post-join WHERE. Map nullable outputs even when the base column is required.
- For EXISTS preserve a semi-join. A regular join can multiply rows. For correlated predicates check the installed SqlFunctions.Sql.exists overload. For a standalone boolean use AnyAsync.
- Preserve COUNT(*) versus COUNT(column), WHERE versus HAVING and UNION ALL versus UNION. Check null semantics before replacing NOT IN with a negated collection predicate.
- Page(limit, offset) takes a row offset. Keep the original order and verify ties before introducing a tie breaker. Single enforces uniqueness. First does not.
- For CTEs, window frames or vendor syntax verify provider translation. If unsupported, retain the working parameterized SQL and identify the exact gap. Never interpolate data into SQL.

## Worked case — all customers with eligible orders

Assume the quickstart ICustomer and IOrder mappings. Bind status to a non-null string. Expected SQLite SQL, ignoring alias spelling:

```sql
SELECT c.id AS CustomerId, o.id AS OrderId
FROM customers c LEFT JOIN orders o
  ON c.id = o.customer_id AND o.status = @status
ORDER BY c.id;
```

Buggy translation:

```csharp
var wrong = await ctx.From<ICustomer>()
    .LeftJoin(ctx.From<IOrder>(), (c, o) => c.Id == o.CustomerId)
    .Where(p => p.Item2.Status == status)
    .Select(p => new { CustomerId = p.Item1.Id, OrderId = (int?)p.Item2.Id })
    .ToListAsync();
```

A customer with only pending orders disappears for status Paid. Adding an OR for missing orders still loses that customer. Filter before null extension:

```csharp
var rows = await ctx.From<ICustomer>()
    .LeftJoin(ctx.From<IOrder>(), (c, o) =>
        c.Id == o.CustomerId && o.Status == status)
    .OrderBy(p => p.Item1.Id)
    .Select(p => new { CustomerId = p.Item1.Id, OrderId = (int?)p.Item2.Id })
    .ToListAsync();
```

Check one command, two matches for a customer with two paid orders and a null OrderId for each customer with only pending orders or no orders. Compare ties as bags within each customer. Verify nullable materialization on the actual provider.

## Worked case — page of order IDs

For SELECT id FROM orders ORDER BY id LIMIT 5 OFFSET 10, avoid fetching all IDs and slicing a list. Apply the bounds to the builder:

```csharp
var ids = await ctx.From<IOrder>()
    .OrderBy(o => o.Id).Page(5, 10)
    .Select(o => o.Id).ToListAsync();
```

With IDs 1 through 18 expect 11 through 15. Check the bounds in the emitted SQL. For SQL Server expect the equivalent ordered OFFSET/FETCH form.
