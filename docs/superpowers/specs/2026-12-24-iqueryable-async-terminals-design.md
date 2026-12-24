# Opt-in async terminals for native IQueryable<T>

**Status: Draft. The user selected the scope and LINQ semantics and approved the GitHub issue publication. The written design is not approved. No implementation plan or implementation is authorized.**

Tracking: GitHub issue: [#656](https://github.com/AlexeyShirshov/nextorm/issues/656) — Add opt-in async terminal extensions for `IQueryable<T>`. Milestone: [1.2.4](https://github.com/AlexeyShirshov/nextorm/milestone/34). Related: [#521](https://github.com/AlexeyShirshov/nextorm/issues/521) introduced the repository LINQ surface; it is not the tracking issue for this change. Spec: `docs/superpowers/specs/2026-12-24-iqueryable-async-terminals-design.md`; no implementation plan.

## Intent

Native LINQ queries currently require `await unpaidIds.ToQueryCommand().ToListAsync(cancellationToken)` in guides 37 and 38. Keep building queries with `System.Linq` and let a user opt in once using `using NextORM.Linq;` (same `nextorm.core` package):

```csharp
using NextORM.Linq;

IQueryable<int> unpaidIds = app.Orders
    .Where(o => o.Amount > 100)
    .OrderByDescending(o => o.Id)
    .Select(o => o.Id);

var rows = await unpaidIds.ToListAsync(cancellationToken);
await unpaidIds.AnyAsync(id => id > 10, cancellationToken);
await unpaidIds.Where(id => id > 10).AnyAsync(cancellationToken);
```

Both predicate forms agree. Existing `ToQueryCommand()` remains public and supported for explicit control.

## Approaches

The user chose shared synchronous native LINQ preparation + asynchronous execution of its prepared shape. Collection methods may use existing command materializers. Reuse translation rules for the seven existence/row terminals (paging, reversal and empty handling); do not run the synchronous terminal. This is more internal factoring than forwarding but preserves observable query semantics.

Alternative considered: wrap `Where`/`ToQueryCommand` and command async methods only with local isolation. Smaller edits but risks different semantics for paged `Last`, cardinality limits, reusing an exported command.

Reason: `Query/Linq/NextormQueryableExtensions.cs:47–54` can return a stored command; `Query/Commands/QueryCommand.TResult.cs:604–625,746–764` within `src/nextorm.core` deliberately retain SQL command flags and limits for cached-plan reuse; this is not evidence of an actual cross-call failure or of a measured speedup. Use the existing native shape rules (`Query/Linq/NextormQueryProvider.RowTerminals.cs:70–131,408–444` and `NextormQueryProvider.Existence.cs`). Preserve that internal optimization and public `QueryCommand` contracts.

Opt-in namespace selected rather than `NextORM.Core`: avoid introducing ambiguous calls into unchanged EF Core consumers. Importing both `NextORM.Linq` and `Microsoft.EntityFrameworkCore` can still make extension syntax ambiguous; document the static-call disambiguation, e.g. `NextormQueryableAsyncExtensions.ToListAsync(unpaidIds, cancellationToken)`.

## Public contract

`NextORM.Linq.NextormQueryableAsyncExtensions` is the proposed class (designer choice), targeting `this IQueryable<T> source`. 11 names. Each listed signature has a trailing optional `CancellationToken cancellationToken = default` (including comparer overloads). `ct` in the table stands for this token. All return `Task`, not `ValueTask`.

| Method | Returns |
| --- | --- |
| `ToListAsync(ct)` | `Task<List<T>>` |
| `ToArrayAsync(ct)` | `Task<T[]>` |
| `ToHashSetAsync(ct)` or `ToHashSetAsync(IEqualityComparer<T>? comparer, ct)` | `Task<HashSet<T>>` |
| `ToDictionaryAsync(Func<T,TKey> keySelector, ct)` or `ToDictionaryAsync(Func<T,TKey> keySelector, IEqualityComparer<TKey>? comparer, ct)` where `TKey : notnull` | `Task<Dictionary<TKey,T>>` |
| `AnyAsync(ct)` or `AnyAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<bool>` |
| `FirstAsync(ct)` or `FirstAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T>` |
| `SingleAsync(ct)` or `SingleAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T>` |
| `LastAsync(ct)` or `LastAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T>` |
| `FirstOrDefaultAsync(ct)` or `FirstOrDefaultAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T?>` |
| `SingleOrDefaultAsync(ct)` or `SingleOrDefaultAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T?>` |
| `LastOrDefaultAsync(ct)` or `LastOrDefaultAsync(Expression<Func<T,bool>> predicate, ct)` | `Task<T?>` |

Keys use existing materializer semantics; no element-selector overload. Each of the seven latter methods (`AnyAsync`, `FirstAsync`, `SingleAsync`, `LastAsync`, `FirstOrDefaultAsync`, `SingleOrDefaultAsync`, `LastOrDefaultAsync`) has both `(ct)` and `(Expression<Func<T,bool>> predicate, ct)` forms; no compiled predicates or client filtering. Token-last; no SQL `params object[]`. Current repository-specific overloads and fluent chains must keep their bindings and behavior. There is no new package or dependency on EF.

## Execution and error behavior

- Validate native source before composing or invoking a foreign provider; null source, required predicate or key selector ⇒ `ArgumentNullException` (parameter name); non-Nextorm `IQueryable` ⇒ `ArgumentException` as for `ToQueryCommand`. Avoid probing via eager execution.
- Native repository roots, ordered queries and projections must work when viewed as `IQueryable<T>`.
- Treat a predicate as `Queryable.Where` applied to the whole current source expression in place, not pushed before `Skip`/`Take` by the extension.
- Reuse synchronous native terminal rules including supported query shapes and rejection of unsupported ones. Preserve `First`/`Single`/`Last` empty/default, `Single` duplicate detection, ordering and page boundaries for `Last`; `Last` on nonempty unordered source unsupported as in sync. `OrderBy(...).Take(5).LastAsync(ct)` reads the last of the first five, not the last in the table.
- Preserve empty-source semantics including `Take(0)`, order/null placement, projections, union and `WITH TIES` handling to the same extent as sync; do not promise additional translations.
- Async I/O via the existing async execution paths; pass cancellation through; preserve materializer exceptions/comparers. No `Task.Run`, sync-over-async, EF delegation or client evaluation fallback.
- An execution must not change what a later call observes on the same query, including after cancellation/failure. Use isolated terminal state when necessary, not an unconditional clone of every materialization.
- Preserve prepared-plan reuse and avoid additional evaluation or extra round trips for the wrapper. No new concurrent-use guarantee.
- No changes to public contract of `QueryCommand`, fluent builder or repository; no new async LINQ provider, `Count`/`All`/numeric aggregates, `ExecuteScalar`, streaming, positional parameters or command options.

## Acceptance

- Compile/binding for opt-in, omitted/explicit tokens, typed predicates, comparers, nullable/default results, repository more-specific overloads, existing EF-importing files unchanged without the new using, static-call example with both imports.
- Compare collection results against explicit commands on equivalent fresh queries, duplicate dictionary keys, hash comparer.
- Compare all seven scalar/row predicate and nonpredicate variants with native sync for empty/single/multiple, projection, order and page, rejected forms; use filtered page case that distinguishes before vs after `Take`.
- Sequentially reuse exact same native `IQueryable` across `FirstAsync`, `AnyAsync`, expected `SingleAsync` failure, `ToListAsync`, with no lost rows or projection; regression for underlying shared query and subsequent execution after cancellation.
- Validate foreign provider is not invoked and null errors, cancellation token reaches async execution, no sync fallback or extra request, no disabling plan cache.
- Keep unit vs live integration scope per repo; live database evidence for affected engine/provider behavior required (including SQLite, relevant provider scopes); don't prescribe verification tooling.
- Update `docs/guide/37-repositories.md`, `docs/guide/38-linq-provider.md` and matching `docs/ru/guide/` pages; show opt-in and advanced explicit path, EF coexistence. No public links to spec.

## Left to the builder

Private helper boundaries and isolation strategy, test layout and method of demonstrating execution and plan reuse; no public provider interface or mandatory new benchmark threshold. No implementation authorized by this document.
