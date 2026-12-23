# Native LINQ from `IRepository<T>`

**Written design approved by the owner on 2026-12-13. The implementation plan is the next artifact; no plan has been approved and implementation and release are not authorized.** The owner chose approach 1 and separate `IQueryable<T>` overloads for `IN`, `NOT IN`, `MERGE.Using`, and mapped `INSERT`. The selected overload determines server-side or client-side source handling.

- **GitHub:** [#521 — Make `IRepository<T>` a native LINQ query source](https://github.com/AlexeyShirshov/nextorm/issues/521) (open) · **Milestone:** [1.1.7](https://github.com/AlexeyShirshov/nextorm/milestone/27).
- **Release:** The owner suggested 1.2 tentatively. This is neither a confirmed milestone nor a compatibility exception.
- **Prior art:** #187, #416, #20; `2026-10-04-repository-design.md`, `2026-10-04-linq-provider-roadmap-design.md`, and `.pdca/status/issue-20-querycommand-parity.md`. On December 10, #20 deferred this repository integration. This design takes it up as a separate scope.

## Target experience

For supported reads, replace `ctx.Orders.Query().AsQueryable()` with `ctx.Orders`. Keep the same query engine, data context, and typed property, without scaffolding or another repository interface:

```csharp
public IRepository<Order> Orders => Repository<Order>();
```

With `NextORM.Core` and `System.Linq` in scope, callers can use assignment, query syntax, and the existing native command route for async execution:

```csharp
IQueryable<Order> orders = ctx.Orders;
var all = from o in ctx.Orders select o;

var ids = from o in ctx.Orders
          where o.Id > 0
          orderby o.Id descending
          select o.Id;

var q = from o in ctx.Orders
        join c in ctx.Customers on o.CustomerId equals c.Id
        select new { o.Id, c.Name, o.Amount };

await q.ToQueryCommand().ToListAsync(ct);
```

`ctx.Orders.Query()` always selects the fluent API explicitly:

```csharp
var results = await ctx.Orders.Query().Where(o => o.Amount > 100).ToListAsync(ct);
```

## Choice and C# binding

1. **Selected: `IRepository<T>` inherits `IQueryable<T>`.** Existing property declarations keep their exact static type and `.Query()` entry point. The owner accepts the source and implementer breaks in principle.
2. **Rejected: opt-in `ILinqRepository<T>` inherits both interfaces and explicitly resolves overlaps.** This protects old declarations but requires changing property types to use LINQ and maintaining a second surface. Upcasting to `IRepository<T>` loses LINQ access.

These are deductions from the source and C# binding rules, not compiler results. C# translates query clauses to method calls. The equivalent dot call and query clause bind alike, before the expected result type can distinguish a builder from a queryable. A conversion operator can't supply the required extension receiver conversion. Adding a base interface alone leaves competing extensions in scope: the exact repository receiver wins for `Where`, and key-specific `OrderBy` overloads can be ambiguous. Overload priority across different declaring types isn't a remedy.

## Repository contract and root identity

Keep the public interface invariant and unconstrained in `NextORM.Core`. Don't introduce a public query provider or typed context:

```csharp
public interface IRepository<TEntity> : IQueryable<TEntity>
{
    IDataContext DataContext { get; }
    EntityBuilder<TEntity> Query();
}
```

Each cached built-in `RepositoryContext.MappedRepository<T>` would explicitly implement the inherited generic and nongeneric `IQueryable` and `IEnumerable` members. Delegate `Provider`, `Expression`, `ElementType`, and both enumerators to **one private, lazy native root** from `Query().AsQueryable()`.

Coordinate with #520: keep `Repository<Order>()` configuration-free. Don't reintroduce `Repository` factories that take configuration. Keep the root stable after successful initialization, but allow retries after startup or metadata resolution fails. This doesn't promise to rebind metadata on an initialized root.

Keep the provider and expression together. `NextormQueryProvider.IsRoot` checks the constant's value by reference identity. Constructing the two independently or substituting `Expression.Constant(repository)` breaks that identity.

The wrapper would also implement the existing internal `INextormCommandQuery<TEntity>` and delegate command export to the native root. Even the uncomposed source must export without executing:

```csharp
var command = ((IQueryable<Order>)ctx.Orders).ToQueryCommand();
```

Cache neither results nor commands. Don't expose or mutate the root builder. Each `Query()` call returns a fresh mapped builder. Independent chains must not share query shape, bindings, options, or results. Preserve metadata, filters, context ownership, and deferred execution. Bind captured parameters and tenant values afresh so repeated execution sees changed values and current data.

## Operator routing

With `System.Linq` imported, standard calls with ordinary expression lambdas in query and method syntax must select `System.Linq.Queryable`, not repository methods or `Enumerable`. Audit overlap by actual call shape, but retire extension lookup for the **whole conflicting signature**, even if only some generic instantiations overlap. Keep nonoverlapping overloads as extensions:

| Call shape | Binding |
| --- | --- |
| Ordinary `Where`, `Select`, `SelectMany`, single-key `GroupBy`, `Distinct`, and expression `OrderBy` or `OrderByDescending` | Retire conflicting repository overloads as extensions. Use `Queryable`. |
| Overlapping synchronous `Any`, `Count`, `LongCount`, `First`, `FirstOrDefault`, `Single`, `SingleOrDefault`, `Min`, `Max`, and `Sum` | Give standard calls to `Queryable`. Check exact predicate, selector, and nullable cases; retire only overlapping extensions. |
| `Join` and `GroupJoin` with key and result selectors, `ThenBy`, `ThenByDescending`, `Skip`, `Take`, and other standard shapes | Use stock LINQ operators. Don't wrap the BCL operator set. |
| Predicate `Join`, custom sort direction, null placement, comparison or ordinal overloads, and builder-only source forms | Preserve nonconflicting NextORM extensions and signatures. |
| Aliases, `context.From(repo)`, `Page`, `Limit`, mapping options, DML, async helpers, and direct materializers | Preserve nonconflicting calls and alias generation. Check async and enumerable collisions. Distinguish SQL sources from client collections by overload. |

Keep each retired extension as an ordinary public static forwarding method on `NextORM.Core.RepositoryExtensions`. Preserve its CLR signature, generic parameters, and accessibility. Forward through `Query()` for explicit static and previously compiled calls. Don't move the class or aliases.

## Translation boundary

Use the existing native provider's supported shapes only. A direct `join` passes the inner source as an argument. A second `from` can instead capture a field inside a quoted `SelectMany` selector. Preserve supported field captures without promising evaluation of arbitrary property getters there.

For native read composition, reject contexts and operands exactly where `.Query().AsQueryable()` does. SQL joins and captured SQL multi-source queries enforce native same-context checks while allowing distinct native roots on the same `IDataContext`. In-memory `SelectMany` compiles its selector and enumerates the result. The SQL source rules below neither add a cross-context guard there nor promise new cross-context support. Native command export still rejects arbitrary queryables.

Adapting a native query to an existing SQL source doesn't expand LINQ translation. DML commands remain fluent. This design adds no LINQ DML provider, general nested terminal subqueries, async LINQ provider, EF integration, SQL translators, or provider-side fallback to client evaluation. An explicit enumerable source or `Func` predicate can still select `Enumerable` in C#.

## Migration and release compatibility

Use `.Query()` to retain builder semantics and builder-only continuations such as `.Query().OrderBy(...).Limit(...)`. For `rows` with an `int` ID, keep a typed command or choose either async route explicitly:

```csharp
QueryCommand<int> ids = rows.Query().Select(r => r.Id);
var fluent = await rows.Query().Where(r => r.Id > 0).ToListAsync(ct);
var native = await rows.Where(r => r.Id > 0).ToQueryCommand().ToListAsync(ct);
```

Review `var` declarations even when they still compile. Rebinding can change the inferred type and the meaning of later calls, especially repeated `OrderBy` versus secondary ordering. Standard sequences follow `.Query().AsQueryable()` semantics, not builder semantics.

Retiring the old generic `Sum` extension also affects selectors outside `Queryable.Sum`'s overloads. For an `Expression<Func<Row, short>> selector`, `rows.Sum(selector)` loses the repository extension even though `Queryable` has no matching overload. Use `rows.Query().Sum(selector)` or the retained `RepositoryExtensions.Sum(rows, selector)` static forwarder. Don't add substitute LINQ overloads.

After recompilation, `var ids = app.Rows.Select(row => row.Id);` can infer `IQueryable<int>` instead of `QueryCommand<int>`. Without dedicated overloads, `SqlFunctions.Sql.@in(row.Id, ids)` could become a value list, `merge.Using(rows.Where(...))` a batch, and `insert.Values(repo.Where(...), mapping)` a client-side mapping. The new queryable overloads keep these calls server-side for supported native queries. `.Query()` and existing command overloads remain explicit choices, not required workarounds. Keep the queryable static type for a SQL source; use a collection type for client consumption.

The contract in `PublicAPI.Shipped.txt` changes. This design requests a **bounded exception** to the extend-only public API policy: `IRepository<T>` inherits `IQueryable<T>` and `IEnumerable<T>` obligations, and only overlapping repository signatures lose extension syntax. Account separately for the four additive overloads and their effect on source binding, including named arguments, `params`, and typed nulls. This design makes no guarantee about untyped `null` literals. No unrelated public API may be removed. The request assumes neither a global waiver nor authorization to proceed.

Static forwarders target call linkage for ordinary consumers compiled against v1.1.6's classic and C# 14 repository extensions using the built-in repository. This isn't a blanket guarantee for recompiled source, reflection discovery, or previously compiled third-party implementations. External implementers must adapt to the inherited contract. Don't rely on default interface methods.

This design doesn't require 2.0. `docs/specs/release-1.1.0.md:6–8` records precedent for breaking changes in a minor release. Release still requires explicit compatibility accounting and a version-policy decision. Tentative 1.2 isn't that decision.

## SQL sources and client collections

The owner chose **static overload selection**, not runtime inspection, for `SqlFunctions.Sql.@in`, `SqlFunctions.Sql.not_in`, `MergeBuilder<TEntity>.Using`, and `InsertBuilder<TEntity>.Values(source, mapping)`. The distinction concerns how NextORM consumes the source, not whether the final predicate or DML runs in the database. Argument names can constrain overload selection; the runtime value can't change it.

| Static source or selected overload | Source handling |
| --- | --- |
| `IQueryable<T>`, including `IRepository<T>` and `IOrderedQueryable<T>` | Server-side through the new queryable overloads. |
| `EntityBuilder<T>` or an existing `QueryCommand<T>` path | Server-side where available. Preserve implicit builder-to-command conversion for membership; no new builder APIs are required. |
| Arrays, `params`, `IList<T>`, `List<T>`, `IEnumerable<T>`, and other collection overloads | Client-side value lists or batches through existing APIs, even when the object is a native query. |

The same object can take either route. Choose one of these alternative calls:

```csharp
IQueryable<Order> query = ctx.Orders.Where(o => o.IsPaid);
IEnumerable<Order> values = query;

merge.Using(query);  // Server-side query source.
merge.Using(values); // Alternative: client-side batch.
```

`AsEnumerable()` changes binding without fetching rows. Later enumeration can run the source query. A collection overload must neither promote the input to a SQL source nor throw just because its runtime value implements `IQueryable<T>`. Explicit `ToList()` results retain existing collection behavior.

### Additive public overloads

Declarations on the existing owning types follow. `SqlFunctions.Sql` exposes the `CommonFunctions` class; it isn't a nested type. The membership parameter `source` distinguishes the new overloads from `cmd` and `values`:

```csharp
// CommonFunctions
public bool @in<T>(T column, IQueryable<T> source);
public bool not_in<T>(T column, IQueryable<T> source);

// MergeBuilder<TEntity>
[OverloadResolutionPriority(1)]
public MergeBuilder<TEntity> Using(IQueryable<TEntity> source);

// InsertBuilder<TEntity>
public InsertBuilder<TEntity> Values<TSource, TResult>(
    IQueryable<TSource> source, Expression<Func<TSource, TResult>> mapping);
```

Retain existing overloads and priorities. `Using(IEnumerable<TEntity>)` and `Using(TEntity)` both have priority 1. The queryable overload must match it or the enumerable overload can win before specificity is considered. Verify the selected method with the compiler.

### Execution by selected overload

Only the new `IQueryable<T>` overloads require native NextORM queries on the same `IDataContext`. Feed supported repository and native `.AsQueryable()` sources into existing SQL command or source routes without enumeration. Reject unsupported shapes, foreign providers, and mismatched contexts before reading rows. Don't invoke arbitrary getters to discover a query or fall back to client consumption. Existing builder and command paths retain their own checks.

- **Membership:** Recognize the new `@in` and `not_in` marker methods before handling enumerable value lists. Preserve SQL `NULL` and empty-subquery behavior. Translate correlated operands such as `SqlFunctions.Sql.not_in(row.Id, rows.Where(...).Select(...))` through the existing command correlation route with the outer parameter intact, not an eagerly compiled delegate.
- **MERGE:** Keep full-query-source restrictions, access checks, source and target filters, generated-column rules, and empty-source behavior. A query source must not bypass key-upsert restrictions.
- **Mapped INSERT:** Use the existing `INSERT ... SELECT` route, conceptually `ctx.From(query.ToQueryCommand())`. Preserve SQL mapping, access checks, filters, empty-source behavior, and null handling. The collection overload still calls `ToList()` and compiles the mapping for CLR execution.

Keep the queryable and collection overloads distinct in cached plans. In this example, both executions use a client-side value list, even after a native query replaces the list:

```csharp
IEnumerable<int> ids = new List<int> { 1, 2 };
var filtered = app.Rows.Query().Where(row => SqlFunctions.Sql.@in(row.Id, ids));
await filtered.ToListAsync(ct);
ids = app.Rows.Select(row => row.Id);
await filtered.ToListAsync(ct);
```

No new one-argument `Values`, column-sequence, bulk, or generic LINQ DML APIs are in scope. Unrelated collection consumers don't change.

See `src/nextorm.core/Query/InValues.cs`, `src/nextorm.core/Builders/Merge/MergeBuilder.cs:221–280`, `src/nextorm.core/Builders/Dml/Insert/InsertBuilder.Values.cs:228–282`, `tests/nextorm.integration.tests/Sqlite/Functions/NotInSqliteTests.cs:81–98`, `docs/guide/03-filtering-where.md`, and `docs/ru/guide/03-filtering-where.md`.

## Acceptance criteria

These are acceptance criteria, not a test report. Compiler, runtime, and package compatibility checks remain unverified.

- **Binding:** Compile a real external consumer importing `NextORM.Core` and `System.Linq`, and exercise calls inside the `NextORM.Core` namespace. Check actual operator selection, typed returns, and absence of ambiguity for both package targets (`net10.0`, `net11.0`); the test host is `net11.0`. Include high-risk unintended `Enumerable`, collection, and async bindings.
- **Source diagnostics:** Check the compiler diagnostic for `rows.Sum(selector)` with an `Expression<Func<Row, short>>`, verify both migration forms compile, and confirm that nonoverlapping overloads retain extension syntax.
- **Read shapes:** Cover assignment, bare and filtered identity queries, projection with continued composition, typed `int` and `string` keys, secondary ordering, grouping, same-context joins, supported captured multiple-`from` queries, scalar and nullable overloads, and async execution through native commands.
- **Read parity:** For each supported native read, compare the selected operator and expression, generated SQL and parameters, and live SQLite results with `.Query().AsQueryable()`. Include a mapped table, filters, isolated chains, repeated enumeration, and changed captured values, tenant bindings, and data.
- **Root and execution:** Check retry after failed initialization or metadata resolution, stable provider/expression identity after success, root recreation, fresh `Query()` builders, raw command export, and no premature SQL.
- **Provider boundaries:** Match native context and operand rejection for SQL joins and captured SQL multi-source queries. Compare in-memory `SelectMany` with its native selector behavior, not a universal rejection rule. Preserve each provider's refusal of unsupported shapes without client fallback.
- **Source overloads:** Verify actual compiler binding across all four families for direct `IRepository<T>`, `IOrderedQueryable<T>`, the same object typed as `IQueryable<T>` or `IEnumerable<T>`, `.AsEnumerable()`, typed lists and arrays, `params`, builders, and existing commands where applicable. Check MERGE priority, positional calls, named `source:`, `entities:`, `values:`, and `cmd:` arguments where available, nullable types, and typed nulls.
- **SQL source parity:** Recompile unchanged repository expressions alongside explicit `.Query()` or command controls and native `.AsQueryable()` controls. Include directly captured queryable fields. Compare SQL shape, parameters, results, and command counts with the existing server-source baseline. Allow existing target-policy prechecks, not an extra independent source `SELECT`.
- **Membership and safeguards:** Verify `IN` and correlated `NOT IN` subqueries, outer references, SQL `NULL` semantics, and empty sources. For each queryable overload, check rejection of unsupported, non-native, and cross-context sources before reads, without arbitrary getter evaluation or client fallback.
- **Client collections:** Compare enumeration, final SQL value-list or batch shape, parameters, results, and command counts with the client baseline, including a native query behind `IEnumerable<T>`. Exercise the mutable capture in both directions. Verify that a cached list plan never serves a SQL subquery or vice versa.
- **Live DML:** Follow project integration rules on DBMSs that support each operation. Verify MERGE full-query-source and key-upsert restrictions, generated columns, permissions, source and target filters, and empty sources. SQLite read tests aren't evidence for unsupported MERGE. Verify mapped `INSERT ... SELECT`, SQL mapping, permissions, filters, nulls, and empty sources against the existing builder baseline.
- **Existing callers:** Verify fluent operations, DML, aliases, existing examples, and explicit static forwarders. Run ordinary consumers compiled against v1.1.6 without recompiling them against the candidate. Verify call linkage for both classic and C# 14 repository extensions on the built-in repository, separately from source rebinding, reflection discovery, and third-party implementer breaks.
- **Public surface:** Compare the candidate package API separately against the `1.0.11` validation baseline in `src/Directory.Build.props` and the v1.1.6 shipped surface. Document the four additions, binding changes, and other exact deltas. Justify each exception narrowly. Never disable validation or apply blanket suppressions. Update English and Russian documentation, examples, and migration notes to show both static routes for membership, MERGE, and mapped inserts.

## Review references

Source anchors under `src/nextorm.core` are `Builders/Repository/{IRepository,RepositoryContext,RepositoryExtensions*}.cs` and `Query/Linq/{NextormQueryableExtensions,NextormQueryProvider*}.cs`. Test anchors are `tests/nextorm.integration.tests/Core/NativeQueryable` and `tests/nextorm.core.tests/Builders/RepositoryFacadeTests.cs`.

The method inventory validation technique, lazy holder implementation, queryable source normalization, and test file grouping remain open for planning.
