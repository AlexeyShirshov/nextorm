# Query pipeline: fluent to SQL

> Follow a query from its fluent description to provider-specific SQL. The builder records query intent in a [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1); `QueryPreparer` turns it into prepared clauses and a `QueryPlan` key, then `SqlBuilder` renders it through the provider dialect. See the [engine overview](index.md) for the whole route, including execution and results.

## The built query

`session.From<TEntity>()` is one of the context's builder factories (see [builder entry points](index.md#builder-entry-points)). It returns an [`EntityBuilder<TEntity>`](xref:NextORM.Core.EntityBuilder`1). Each fluent operator (`Where`, `Join`, `Select`, `OrderBy`, `GroupBy`, `With`, hints, ...) records part of the query in a [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1). At this point, the command is a description of the query, not a live connection, and nothing has executed.

The other factories start the other statement shapes and return their own builders (`InsertBuilder<T>`, `UpdateBuilder<T>`, `DeleteBuilder<T>`, `MergeBuilder<T>`, `BatchBuilder`, ...). Those statements are rendered and run by the mutation and batch paths, not by the plan cache described here; this page follows the `SELECT` path.

Calling a terminal (`ToListAsync`, `FirstAsync`, `ToAsyncEnumerable`, ...) starts the rest of the pipeline. `Select` fixes `TResult` on the command, and its terminals return that projection shape.

## Preparation

Preparation turns the recorded query into clause fragments the later stages can use. `QueryPreparer` processes the source and joins, columns and projection, `WHERE` and pre-`WHERE`, grouping, sorting, CTEs, and hints; it also computes the hashes that form the plan key. Preparation happens before the cache lookup. Afterward, the command carries its prepared pieces and current plan hash.

To translate the recorded expressions, `QueryPreparer` uses expression visitors: passes that walk and transform parts of the expression structure. For example, `CorrelatedQueryExpressionVisitor` rewrites correlated subqueries, while the `WHERE` and base visitors translate predicates. Their output is an internal select description (`SelectExpression`) for the SQL builder to render.

## The plan key

A `QueryPlan` captures the *structural shape* of the query. [`QueryPlanStore`](03-plan-cache-and-reuse.md) shares compatible implicit SQL plans across contexts and threads. Each call binds its own runtime values, and each connection has its own command state. To disable lookup for one command, use `QueryCommand<TResult>.Cache`; see [plan cache and reuse](03-plan-cache-and-reuse.md) for the rules.

## SQL generation

`SqlBuilder` renders the prepared command through the provider's `ISqlDialect`, producing SQL text and an ordered parameter list. The dialect maps the same query shape to SQLite, SQL Server, PostgreSQL, MySQL/MariaDB, or ClickHouse SQL; see [Provider-specific SQL](../guide/provider-specific-sql/overview.md). The next stage binds those parameters to a `DbCommand` (see [execution and rows](02-execution-and-rows.md)).

## Preparation profile

One call prepares a command in tens of microseconds for a simple statement and under a millisecond for a long one, but the stages are not equally expensive. The table is one illustrative measurement (.NET 11, SQLite in memory, the connection never opened, one query shape per column, medians of per-call shares over repeated preparations). Absolute numbers depend on the query and the provider; the relative picture is what repeats:

| Block | Cold miss, simple: time | Cold miss, long: time | Warm cache hit: time |
|---|---:|---:|---:|
| Query construction (fluent builders) | 25 % | 33 % | 29 % |
| QueryPreparer (normalization, translation) | 25 % | 13 % | 48 % |
| Plan key | 2 % | <1 % | 4 % |
| Cache probe | <1 % | <1 % | 13 % |
| SQL render | 20 % | 42 % | - |
| Plan publication | 7 % | 7 % | - |
| Remainder (parameters, command, row mapper, apply) | 19 % | 4 % | 5 % |

Two conclusions matter more than the exact percentages:

- **A warm cache hit never renders SQL.** Reuse removes the whole render block; only the plan key, the probe and parameter refresh remain. This is why reusing the same query shape pays off.
- **SQL text is not the render's main cost.** On a long statement the render is the largest block, but the text builder is only a small part of it: walking and translating the expressions costs far more than appending characters. Optimizing the string builder itself is not where the time goes.

On the memory side, allocations measured exactly at call boundaries split three ways: query construction owns 19-46 % of the bytes of one call (a larger share on a hit, where the total is small), `QueryPreparer` 4-37 %, and the rest of the preparation call 23-70 % (the plan key, the prepared state and, on a miss, the SQL text and the published plan). Per-stage allocation shares inside that last part are not claimed: the stage observations are delivered at the end of the call, so the counter cannot separate them reliably.

## In-memory

The [in-memory provider](../connecting-providers/in-memory.md) runs the same command and projection without SQL: there is no dialect and no `DbCommand`, so the prepared expression is compiled and evaluated over the in-memory data set instead.

## See also

* [Engine overview](index.md)
* [Execution and rows](02-execution-and-rows.md)
* [Plan cache and reuse](03-plan-cache-and-reuse.md)
* [Query hints](../guide/15-query-hints.md)
* [Provider-specific SQL](../guide/provider-specific-sql/overview.md)
