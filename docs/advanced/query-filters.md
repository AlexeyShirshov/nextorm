# Global query filters

> A query filter is a predicate bound to an entity type in the mapping metadata. nextorm combines it with every query in which that entity participates: the primary `FROM`, join sources, subqueries, and eagerly loaded children. Call `IgnoreFilters()` to disable filters for a query.

**Prerequisites:** [Quickstart](../getting-started/02-quickstart.md) · [Provider overview](../connecting-providers/overview.md) · [Filtering (`Where`)](../guide/03-filtering-where.md)

## Overview

Global query filters attach a recurring predicate — soft-delete and multi-tenancy are the canonical cases — to the entity type instead of repeating it in every `Where`. A filter can read the executing [`IDataSession`](xref:NextORM.Core.IDataSession), so a tenant identifier or a soft-delete flag is resolved per query while the generated plan stays cached and shared across contexts.

## Declaring a filter

### Fluent

Declare the filter where the entity's mapping is configured with `From<T>`. The declaration runs once, when the type's metadata is first built, so the condition is part of the mapping rather than of one query:

> The examples on this page use a `Document` entity mapped to `documents(id, tenant_id, is_deleted)` and an `Attachment` entity mapped to `attachments(id, document_id, is_deleted)`. `Document` declares a soft-delete filter keyed `"soft-delete"` and a tenant filter keyed `"tenant"` that reads the tenant id from `c.Properties["tenant"]`; `Attachment` declares an anonymous soft-delete filter; the write examples use an `ArchivedDocument` entity mapped to `archived_documents(id, tenant_id, is_deleted)` as the `INSERT … SELECT` target.

```csharp
session.From<Document>(m => m.HasQueryFilter(d => !d.IsDeleted));
```

The context-aware overload receives the executing [`IDataSession`](xref:NextORM.Core.IDataSession) as a second parameter, so the filter can read per-context state:

```csharp
session.From<Document>(m => m.HasQueryFilter((d, c) => d.TenantId == (int)c.Properties["tenant"]));
```

[`EntityMetadataBuilder<T>`](xref:NextORM.Core.EntityMetadataBuilder`1) exposes the anonymous overloads plus the keyed one:

```csharp
public EntityMetadataBuilder<T> HasQueryFilter(Expression<Func<T, bool>> filter);
public EntityMetadataBuilder<T> HasQueryFilter(Expression<Func<T, IDataSession, bool>> filter);
public EntityMetadataBuilder<T> HasQueryFilter(string filterKey, Expression<Func<T, IDataSession, bool>>? filter);
```

A repeated anonymous call adds another predicate; all anonymous filters declared for a type are combined with `and`.

### Named (keyed) filters

Give a filter a **key** so it can be targeted individually by `IgnoreFilters`:

```csharp
session.From<Document>(m => m
    .HasQueryFilter("soft-delete", (d, c) => !d.IsDeleted)
    .HasQueryFilter("tenant", (d, c) => d.TenantId == (int)c.Properties["tenant"]));
```

Both predicates are then `and`-ed into every read of `Document`; the tenant value is a bound parameter, not an inlined literal:

```csharp
var ids = session.From<Document>()
    .Where(d => d.Id == 10)
    .Select(d => d.Id)
    .ToList();
```

```sql
-- PostgreSQL
select id
 from documents
 where ((id = 10 and not (is_deleted)) and tenant_id = @p0)

-- SQL Server
select id
 from documents
 where ((id = 10 and not ((is_deleted) = 1)) and tenant_id = @p0)
```

A keyed filter occupies a **slot**: a repeated call with the same key **replaces** the earlier filter, and passing a `null` `filter` **removes** the slot. Anonymous filters (declared without a key) are additive — several are combined with `and` — and are reported with the key [`QueryFilters.AnonymousKey`](xref:NextORM.Core.QueryFilters.AnonymousKey), the empty string `""`.

When the same key is declared more than once, the resolver is deterministic: fluent calls come first (in call order), then `[QueryFilter]` attributes from the base type down to the most derived one, so a derived attribute overrides a base one and an attribute overrides a same-key fluent filter. A repeated key **on the same type** is different: the runtime does not guarantee attribute declaration order, so two `[QueryFilter]` attributes that share a non-empty `FilterKey` on one type have no deterministic winner and are **rejected** when the metadata is built. Declare the key once, or override it on a derived type. Anonymous filters are additive and may repeat. Keys are compared ordinally (case-sensitive); a `null`, empty or whitespace key declares an anonymous filter instead of a slot.

### Attribute

The same filters can be declared declaratively with [`[QueryFilter]`](xref:NextORM.Core.QueryFilterAttribute) on a class or an interface. `FilterLambda` names a **static member** of the attributed type — a field, a property or a parameterless method — that returns the filter lambda:

```csharp
[QueryFilter(FilterLambda = nameof(Active))]
public sealed class Document
{
    public int Id { get; set; }
    public bool IsDeleted { get; set; }

    public static Expression<Func<Document, bool>> Active() => d => !d.IsDeleted;
}
```

The named member may also return a context-aware predicate:

```csharp
[QueryFilter(FilterLambda = nameof(ForTenant))]
public sealed class Document
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    public static Expression<Func<Document, IDataSession, bool>> ForTenant()
        => (d, c) => d.TenantId == (int)c.Properties["tenant"];
}
```

Set `FilterKey` to name the attribute filter and make it targetable:

```csharp
[QueryFilter(FilterKey = "soft-delete", FilterLambda = nameof(Active))]
[QueryFilter(FilterKey = "tenant", FilterLambda = nameof(ForTenant))]
public sealed class Document { /* ... */ }
```

With a key, the same slot rules apply: repeating the key replaces the earlier filter, and `FilterLambda = null` removes a slot inherited from a base type. An attribute with neither `FilterKey` nor `FilterLambda` is invalid and throws when the metadata is built.

`AllowMultiple = true` means several `[QueryFilter]` attributes can be placed on one type; anonymous attributes are combined with `and` just like repeated fluent calls.

## Process-wide startup registration

`EntityMetadataStartup` configures candidate mappings before their first publication, without a
`DataSession` and without a `From<T>(cfg)` call. Register at application startup:

```csharp
EntityMetadataStartup.Register<Document>(mapping =>
    mapping.HasQueryFilter(document => !document.IsDeleted));
```

The delegate receives the actual candidate mapping through a restricted builder: it can add or
replace global query filters and set the table name/schema; every other mapping detail — properties,
relationships, dynamic-columns store and provider metadata — is preserved. The delegate runs exactly
once per entity mapping's first publication — normal first resolution, EF Core import, the
generated-mapping registration route, mapping variants and rebuilds — and never on a cache hit.
Registration is startup-only: it must happen before the first metadata resolution in the process, and
a later registration throws `InvalidOperationException` with the reason. Multiple delegates run in
registration order; registering the same scope again replaces the earlier delegate. Without any
registration, metadata resolution behaves exactly as before.

## Reading the executing context

A filter whose lambda takes `IDataSession` reads the value from the context at execution time:

```csharp
public static Expression<Func<Document, IDataSession, bool>> ForTenant()
    => (d, c) => d.TenantId == (int)c.Properties["tenant"];
```

The tenant value is not inlined into the SQL. It becomes a **runtime parameter**, and the filter's identity (not its current values) is part of the plan key, so:

- two contexts with different tenant values can share the same cached plan;
- each execution reads its **own** context value, even on a plan-cache hit.

The same predicate compiles and re-reads the context on every invocation in the in-memory provider.

## Disabling filters for one query

[`IgnoreFilters`](xref:NextORM.Core.EntityBuilder`1.IgnoreFilters) returns a copy of the builder with the chosen filters disabled for that query. There are four overloads:

```csharp
public EntityBuilder<TEntity> IgnoreFilters();
public EntityBuilder<TEntity> IgnoreFilters(params Type[] entityTypes);
public EntityBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys);
public EntityBuilder<TEntity> IgnoreFilters(IEnumerable<string> filterKeys, params Type[] entityTypes);
```

Their semantics are:

| Call | Disables |
|---|---|
| `IgnoreFilters()` | every filter, on every entity type |
| `IgnoreFilters(typeof(A), typeof(B))` | every filter (any key, including anonymous) declared for `A` and `B` |
| `IgnoreFilters(["soft-delete"])` | the filter keyed `soft-delete` on every entity type |
| `IgnoreFilters(["soft-delete"], typeof(A))` | the filter keyed `soft-delete` only on `A` (intersection of key and type) |

Rules that follow from the above:

- **Types only** disables **all filters** of those entity types (anonymous and keyed).
- **Keys only** disables **those keys across all entity types**.
- **Keys and types** disables the **intersection** — only the listed keys on the listed types.
- **Empty or `null` key or type list is a no-op**: nothing is disabled. An empty key list disables nothing even when entity types are supplied.
- [`QueryFilters.AnonymousKey`](xref:NextORM.Core.QueryFilters.AnonymousKey) (`""`) targets anonymous filters, e.g. `IgnoreFilters([QueryFilters.AnonymousKey])`.

For example, ignoring only the soft-delete filter while keeping tenant scoping:

```csharp
var deleted = session.From<Document>()
    .IgnoreFilters(["soft-delete"])
    .Where(d => d.IsDeleted)
    .Select(d => d.Id)
    .ToList();
```

The tenant filter is still applied; only the soft-delete predicate is dropped:

```sql
-- PostgreSQL
select id
 from documents
 where (id = 10 and tenant_id = @p0)

-- SQL Server
select id
 from documents
 where (id = 10 and tenant_id = @p0)
```

The original builder stays unchanged; only the returned copy carries the filter scope:

- Repeated calls accumulate (union), rather than replace, their scopes. For example, `IgnoreFilters(["a"]).IgnoreFilters(["b"])` disables both keys, regardless of call order or duplicate keys.
- Type-only and key-only selectors accumulate independently. A single `IgnoreFilters(keys, types)` call instead uses an **intersection**: each key applies only to the listed types, and that combined scope is not folded into another selector's union.
- An empty or `null` key/type list disables nothing. The all-or-nothing `IgnoreFilters()` call dominates any selective scope combined with it.

Once the query command exists, [`QueryCommand.IgnoreFilters`](xref:NextORM.Core.QueryCommand.IgnoreFilters) reads back the result: it is `true` when **any** filter is disabled — whether by the all-or-nothing form or by a selective scope — and `false` when none is. Its setter is all-or-nothing (`true` disables every filter, `false` clears the scope) because a `bool` cannot express a selective disable; the selective scope itself is the authoritative state.

## Scope: primary source, joins and subqueries

A filter is attached to the entity type and is injected wherever that type appears in the query shape:

| Position | Injected |
|---|---|
| Primary `FROM` | into the statement's `WHERE`, combined with an explicit `Where` |
| Join source | into the join's `ON` condition for the joined entity |
| Subquery | into the subquery when it is prepared |
| Mutation target (`UPDATE` / `DELETE`) | into the statement's `WHERE`, combined with the predicate or the key equality |
| `MERGE` target (SQL Server, PostgreSQL) | into the `MERGE ... ON` condition and every `WHEN NOT MATCHED BY SOURCE` arm (see [Write-target isolation](#write-target-isolation)) |

For example, the filter of a joined entity is injected into that join's `ON`, while the filter of the main source stays in `WHERE`:

```csharp
var rows = session.From<Attachment>()
    .Join<Document>((a, d) => a.DocumentId == d.Id)
    .Select(p => p.Item1.Id)
    .ToList();
```

```sql
-- PostgreSQL
select t1.id
 from attachments as "t1"
 join documents as "t2" on ((t1.document_id = t2.id and not (t2.is_deleted)) and t2.tenant_id = @p0)
 where not (t1.is_deleted)

-- SQL Server
select t1.id
 from attachments as [t1]
 join documents as [t2] on ((t1.document_id = t2.id and not ((t2.is_deleted) = 1)) and t2.tenant_id = @p0)
 where not ((t1.is_deleted) = 1)
```

A subquery prepared as part of an outer query is filtered the same way:

```csharp
var rows = session.From<Document>()
    .Select(d => new { d.Id, sid = session.From<Attachment>()
        .Where(a => a.DocumentId == d.Id)
        .Select(a => a.Id)
        .First() })
    .ToList();
```

```sql
-- PostgreSQL
select t1.id, (select t2.id
 from attachments as "t2"
 where (t2.document_id = t1.id and not (t2.is_deleted))
limit 1) as "sid"
 from documents as "t1"
 where (not (t1.is_deleted) and t1.tenant_id = @p0)

-- SQL Server
select t1.id, (select top(1) t2.id
 from attachments as [t2]
 where (t2.document_id = t1.id and not ((t2.is_deleted) = 1))) as [sid]
 from documents as [t1]
 where (not ((t1.is_deleted) = 1) and t1.tenant_id = @p0)
```

The main source of a join is the first table, so a filter declared for `T1` applies to `Item1` exactly as in a plain query.

The disable scope is carried by the query that starts it, so a type listed in a selective `IgnoreFilters` is disabled wherever it appears in that query, and `IgnoreFilters()` disables every filter everywhere in the query — including eagerly-loaded children declared with [`LoadWith`](../relationships/eager-loading.md), at every nesting level. This holds identically in split and single-query (`EagerLoadMode.SingleQuery`) mode: each level's effective scope is the **union** of its own `IgnoreFilters` scope and its parent's, `IgnoreFilters()` (`All`) absorbs that union, and a selective scope disables only filters on the entity types it names. A root `IgnoreFilters` therefore reaches every descendant, and a scope applied inside a child reaches that child and all of its own descendants. See [Eager loading](../relationships/eager-loading.md#single-query-mode-eagerloadmodesinglequery).

## UPDATE and DELETE (DML)

A filter declared for the target entity applies to a mutation of that entity exactly as to a read:

| Statement | Filter |
|---|---|
| `CreateUpdateBuilder<T>().Where(...).Update()` | `and`-ed into the `WHERE` with the predicate |
| `Update(entity)` (key form) | `WHERE <pk> = @p and <filter>` — a row excluded by the filter is not updated |
| `CreateDeleteBuilder<T>().Where(...).Delete()` | `and`-ed into the `WHERE` with the predicate |
| `Delete(entity)` (key form) | `WHERE <pk> = @p and <filter>` — a row excluded by the filter is not deleted |
| `CreateUpdateBuilder<T>().Set(...).Update()` with no `Where` | every **filtered** row is updated (the filter still applies) |
| `CreateDeleteBuilder<T>().All()` | explicit full-table delete: **no** filter is applied |
| `CreateUpdateJoinBuilder(...)` / join `Delete()` | the target (first table) and every joined source are filtered |

For the key forms, the filter is `and`-ed to the key equality, so `session.Delete(entity)` returns `0` if the filter excludes that key. The filter is injected into the mutation's prepared condition, so the rendered SQL reflects the effective filter set. Unlike a read, a mutation is neither prepared nor plan-cached, so there is no plan key for the filter to take part in.

[`UpdateBuilder<T>`](xref:NextORM.Core.UpdateBuilder`1), [`DeleteBuilder<T>`](xref:NextORM.Core.DeleteBuilder`1) and [`UpdateJoinBuilder<TProjection>`](xref:NextORM.Core.UpdateJoinBuilder`1) expose the same four `IgnoreFilters` overloads as the read builder and with the same semantics (type-only, key-only, key-and-type intersection, empty is a no-op). Unlike the read builder, which returns a copy, a DML builder is stateful: the call applies to the statement being built and repeated calls accumulate:

```csharp
// Ignore only the soft-delete filter; the tenant filter still applies.
session.CreateDeleteBuilder<Document>()
    .IgnoreFilters(["soft-delete"])
    .Where(d => d.IsDeleted)
    .Delete();

// Ignore every target filter, then update only the named column.
session.CreateUpdateBuilder<Document>()
    .IgnoreFilters()
    .Set(d => d.Archived, true)
    .Update();
```

Those rules are visible in the rendered statement — the active filter and the predicate share one `WHERE`, and `IgnoreFilters(["soft-delete"])` removes only the soft-delete term:

```sql
-- PostgreSQL
update documents set is_deleted = @p0 where ((id = 10 and not (is_deleted)) and tenant_id = @p1)

delete from documents where (is_deleted and tenant_id = @p0)

-- SQL Server
update documents set is_deleted = @p0 where ((id = 10 and not ((is_deleted) = 1)) and tenant_id = @p1)

delete from documents where ((is_deleted) = 1 and tenant_id = @p0)
```

`INSERT` / `MERGE` do not inject a target filter through a source `FROM` (the target has no `FROM`); under an active filter a full `MERGE` constrains the target inside the statement, and the key-upsert forms that cannot do so **refuse** (see [Write-target isolation](#write-target-isolation)). `INSERT … SELECT` filters its source as any read — and the written rows are validated instead (see [INSERT and MERGE (validation)](#insert-and-merge-validation)).

## INSERT and MERGE (validation)

Neither an `INSERT` nor a `MERGE` injects a target filter through a source `FROM` — the target has no `FROM` — so a write is never silently restricted. A **full `MERGE`** (and the SQL Server key upsert, which renders as the same form) instead constrains the target atomically inside the statement, while an `ON CONFLICT` / `ON DUPLICATE KEY` / in-memory key upsert — which cannot carry the predicate — **refuses** (see [Write-target isolation](#write-target-isolation)). Independently, the values about to be written are validated against the target entity's active filters (minus the `IgnoreFilters` scope) **before** the statement runs; a violation raises [`QueryFilterException`](xref:NextORM.Core.QueryFilterException) (a [`DataSessionException`](xref:NextORM.Core.DataSessionException)).

| Statement | What is validated |
|---|---|
| `CreateInsertBuilder<T>().Value(...)` / `Values(entity)` / batch `Values(...)` | every written row against the target filters |
| `CreateBulkInsertBuilder<T>()` | every row in the source |
| `CreateMergeBuilder<T>().Using(...)` | the source rows of **every** `MERGE` branch — insert, update-only and delete-only |
| `CreateInsertBuilder<T>().Values(source, mapping)` (`INSERT … SELECT`) | a server-side pre-check of the source rows |
| `CreateMergeBuilder<T>().Using(query)` (query-sourced `MERGE`) | a server-side pre-check of the source rows |

An `INSERT` never carries a target filter; an `INSERT … SELECT` filters only its source:

```csharp
// A target INSERT is never filtered; the written row is validated instead.
session.CreateInsertBuilder<Document>()
    .Values(new Document { Id = 1, TenantId = 1, IsDeleted = false })
    .Insert();

// INSERT … SELECT filters its source as a read and pre-checks the written rows.
session.CreateInsertBuilder<ArchivedDocument>()
    .Values(session.From<Document>().Where(d => d.Id > 0), d => new { d.Id, d.TenantId, d.IsDeleted })
    .Insert();
```

```sql
-- PostgreSQL
insert into documents (id, tenant_id, is_deleted) values (@p0, @p1, @p2)

insert into archived_documents (id, tenant_id, is_deleted)
select id, tenant_id as "TenantId", is_deleted as "IsDeleted"
 from documents
 where (((id > 0) and not (is_deleted)) and tenant_id = @p0)

-- SQL Server
insert into documents (id, tenant_id, is_deleted) values (@p0, @p1, @p2)

insert into archived_documents (id, tenant_id, is_deleted)
select id, tenant_id as [TenantId], is_deleted as [IsDeleted]
 from documents
 where (((id > 0) and not ((is_deleted) = 1)) and tenant_id = @p0)
```

On the supported full-`MERGE` form the source-value validation covers **every branch combination** — an update-only or delete-only `MERGE` validates its incoming source rows just like one that inserts, and a non-passing source row throws [`QueryFilterException`](xref:NextORM.Core.QueryFilterException) before any mutation, even when the statement would not insert a row.

For a materialised entity the filter is evaluated directly against it. For the column/value forms only the written columns carry a value, so validation is **fail-closed**: if an active filter reads a column the statement does **not** write, the write is **rejected** with a [`QueryFilterException`](xref:NextORM.Core.QueryFilterException) rather than let through — a database default could satisfy or violate the filter, and nextorm does not guess. Write the column explicitly, or disable the filter for the statement with `IgnoreFilters`.

The **expression INSERT** form (`WhenNotMatchedInsert(assignments)` and the full-`MERGE` `ThenInsert(assignments)`, each taking an initializer whose right-hand sides are translated expressions) is validated differently: the row about to be written is built from expressions, so it cannot in general be checked against the target filters before the statement runs. Under an active target filter this form therefore **fails closed** with `NotSupportedException` — `MERGE expression INSERT with active target filters is not supported. Use IgnoreFilters() explicitly.` — with one exception: a full-`MERGE` `ThenInsert(assignments)` that assigns every column an active predicate filter reads as a direct same-name source read (for example `TenantId = source.TenantId`) is allowed, because the written value is then the source value already validated against the filter before the statement runs, and the filter stays in the `MERGE` `ON`. A constant or computed value for a filter-read column, a projection that omits such a column, a builder-function filter, and the key-upsert expression form keep the fail-closed refusal. The refusal is a metadata decision: no command is executed, and a materialised source costs no round-trip (a query source may run its pre-check read first, as above). Opt out with `IgnoreFilters()` — or with a scope that covers the target entity's filter — when the write should proceed.

`INSERT … SELECT` and a query-sourced `MERGE` are pre-checked with a separate existence query over the source (looking for a row the target filter rejects). This is a **TOCTOU** guard, not a transactional one: between the check and the write a concurrent writer can still change the rows, and validation does **not** make the write atomic. Put both in the same transaction when the race matters.

A multi-row or bulk write is not atomic either. A synchronous bulk source is validated in full before the first batch is sent; an **asynchronous** bulk source is validated row by row as it streams, so a later violation can leave earlier rows already written. The order is the same for every [bulk-insert mode](../guide/22-bulk-insert.md#execution-modes) and every path (native load or `INSERT ... VALUES`): validation always runs before that path's first write.

`IgnoreFilters` on the [`InsertBuilder<T>`](xref:NextORM.Core.InsertBuilder`1), [`BulkInsertBuilder<T>`](xref:NextORM.Core.BulkInsertBuilder`1) and [`MergeBuilder<T>`](xref:NextORM.Core.MergeBuilder`1) disables the corresponding filters from validation too, with the same four overloads and semantics as the read builder:

```csharp
session.CreateInsertBuilder<Document>()
    .IgnoreFilters(["soft-delete"])
    .Values(document)
    .Insert();
```

A filter declared in the builder-function form (`FilterFunc`) cannot be validated against a written row — it is evaluated only while a query plan is built — so a write whose active **target** filter is declared as a function is rejected (fail-closed) unless the filter is disabled with `IgnoreFilters`; declare the filter as a predicate (`FilterLambda`) when the write must be validated. `INSERT … SELECT` still filters its **source** as a read, and `UPDATE` / `DELETE` are unaffected (see [Builder-function filters](#builder-function-filters-filterfunc)).

## Write-target isolation

A write is filtered on two sides, and they are independent:

- the **source** of an `INSERT … SELECT` or a query-sourced `MERGE` is an ordinary read, so a filter declared for the source entity is injected into the source query as usual;
- the **target** has no `FROM`, so its filter is not part of any source query. Under an active, non-ignored target filter the operation is constrained atomically in the statement where the dialect can express it; where it cannot, the command **refuses** with `NotSupportedException` before any mutation. A capability/form refusal happens before any read, but a query-sourced merge may first run its source pre-check read before a translation/render refusal. The predicate is never silently dropped: an active filter that cannot be translated to a target predicate is a fail-closed error, not a bypass.

For the full `MERGE` form (SQL Server, PostgreSQL) the target predicate is injected into the `MERGE ... ON` condition and — on SQL Server, which has the arm — appended to every `WHEN NOT MATCHED BY SOURCE` branch. A target row hidden by the filter is therefore never matched, never updated and never deleted by the merge, including its delete arm. The SQL Server key upsert renders as the same `MERGE` form and takes the same predicate, so it is filtered too.

```csharp
session.CreateMergeBuilder<Document>()
    .Using(new Document { Id = 1, TenantId = 1, IsDeleted = true })
    .OnKeys()
    .WhenMatched().ThenUpdate()
    .WhenNotMatched().ThenInsert()
    .Merge();
```

On a full `MERGE`, the active target filter joins the `ON` search condition:

```sql
-- PostgreSQL
merge into documents as target using (values (@p1, @p2, @p3)) as source (id, tenant_id, is_deleted)
 on target.id = source.id and ((not (target.is_deleted) and target.tenant_id = @p0))
 when matched then update set tenant_id = source.tenant_id, is_deleted = source.is_deleted
 when not matched then insert (id, tenant_id, is_deleted) values (source.id, source.tenant_id, source.is_deleted)

-- SQL Server
merge into documents as target using (values (@p1, @p2, @p3)) as source (id, tenant_id, is_deleted)
 on target.id = source.id and ((not ((target.is_deleted) = 1) and target.tenant_id = @p0))
 when matched then update set target.tenant_id = source.tenant_id, target.is_deleted = source.is_deleted
 when not matched then insert (id, tenant_id, is_deleted) values (source.id, source.tenant_id, source.is_deleted);
```

**Form rule.** The atomic form is a real multi-branch `MERGE`, which requires actual `WhenMatched()`/`WhenNotMatched()` branches. Calling `.On(...)` does not turn the key-upsert shortcut (`OnKeys()` + `WhenMatchedUpdate()` + `WhenNotMatchedInsert()`) into a full `MERGE`; the two are distinct forms. On a provider that has no full-`MERGE` support (SQLite, MySQL, MariaDB, in-memory), a branchless `.On(...)` under an active filter therefore fails closed with `NotSupportedException` before any source read.

**PostgreSQL is a server prerequisite, not a client-side guard.** PostgreSQL 15+ is required for the server to execute the general `MERGE`; nextorm does not discover or configure the server version and performs **no version read**. Capability-based rendering is version-independent — the library emits the statement from the dialect's capability flags alone, and an older server rejects it server-side. There is no library-side "PostgreSQL < 15 refuses" path.

| Provider / form | Target filter under an active, non-ignored filter |
|---|---|
| SQL Server — full `MERGE` and key upsert (`MERGE`) | injected into `ON` and into every `WHEN NOT MATCHED BY SOURCE` arm |
| PostgreSQL (server 15+) — full `MERGE` | injected into `ON` (PostgreSQL has no `WHEN NOT MATCHED BY SOURCE`) |
| PostgreSQL, SQLite — key upsert (`ON CONFLICT`) | `NotSupportedException` — fail closed |
| MySQL, MariaDB — key upsert (`ON DUPLICATE KEY`) | `NotSupportedException` — fail closed |
| In-memory — key upsert | `NotSupportedException` — fail closed |
| Any provider — no active filter, or the filter is disabled | native behavior, no extra predicate |

The capability refusal is a **metadata decision, before any connection, command or read** (zero database round-trips); the exception message points to `IgnoreFilters()` or to a full-`MERGE`-capable provider/form. It is deliberate fail-closed behavior, not a bug.

`IgnoreFilters` bypasses the target filter for the statement, with the same four overloads as elsewhere (all-or-nothing, by entity type, by key, and the key/type intersection). A scope that disables the target entity's filter — or all filters — restores the provider's native upsert without the predicate; a selective scope that does not cover the target filter leaves it active, so an `ON CONFLICT` / `ON DUPLICATE KEY` upsert still refuses.

### Limits of target isolation

- **Existence oracle on a unique-index collision (insert arm only).** When a `MERGE`'s insert arm attempts a row whose key collides with a target row the filter hides, the provider reports its native unique-constraint error for whichever unique index it hits — not only the PK/merge key — revealing that a hidden target row exists; it cannot be removed without dropping the unique constraint. The composite-key mitigation (include the tenant/filter column) applies to the primary/merge key only, since it prevents a hidden row's key from colliding with a visible source key but does not cover other unique indexes. An update-only or delete-only `MERGE` never inserts, so a hidden row is a silent no-op (the filtered-out row is simply not matched) and exposes no oracle.
- **Source-value validation is a separate read.** For `INSERT … SELECT` and a query-sourced `MERGE`, the written source values are checked by a separate existence query (`QueryFilterValidator`) with a **TOCTOU** window. It validates source values, not target rows, so it does not reveal hidden target existence and it does not make the write atomic (see [INSERT and MERGE (validation)](#insert-and-merge-validation)).
- The refusal above is the intended safe outcome when the dialect cannot isolate the target atomically.

With **no filter** configured the write path is unchanged: no predicate is added and no operation refuses.

## Builder-function filters (`FilterFunc`)

A filter can also be declared as a **builder function** instead of a predicate: a `Func<EntityBuilder<T>, IDataSession, EntityBuilder<T>>`. nextorm invokes it **once, while the query plan is built**, passing the live [`IDataSession`](xref:NextORM.Core.IDataSession); the function calls `Where` on the fresh builder and nextorm merges **only** that predicate into the main source `WHERE` or the join `ON`, exactly like a predicate filter.

```csharp
session.From<Document>(m => m.HasQueryFilter(
    (b, c) => b.Where(d => d.TenantId == (int)c.Properties["tenant"])));

// Keyed form — the function occupies the same slot as a predicate filter.
session.From<Document>(m => m.HasQueryFilter(
    "tenant", (b, c) => b.Where(d => d.TenantId == (int)c.Properties["tenant"])));
```

Read the value through the `IDataSession` **inside** the predicate — or use [`SqlFunctions.Parameter<T>(idx)`](xref:NextORM.Core.SqlFunctions.Parameter``1(System.Int32)) — so it stays a bound parameter and the generated SQL is shared across contexts, exactly as for a predicate filter. A chain of `Where` calls is allowed.

### Attribute

`QueryFilterAttribute.FilterFunc` names a **static member** of the attributed type that returns the function; a declaration sets either `FilterLambda` or `FilterFunc`, not both:

```csharp
[QueryFilter(FilterKey = "tenant", FilterFunc = nameof(TenantFilter))]
public sealed class Document
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    public static Func<EntityBuilder<Document>, IDataSession, EntityBuilder<Document>> TenantFilter()
        => (b, c) => b.Where(d => d.TenantId == (int)c.Properties["tenant"]);
}
```

### IgnoreFilters

The function form takes part in `IgnoreFilters` exactly like a predicate filter: it carries the same key (or [`QueryFilters.AnonymousKey`](xref:NextORM.Core.QueryFilters.AnonymousKey)), so keyed, type-only and intersection scopes disable it the same way — `IgnoreFilters(["tenant"])`, `IgnoreFilters(typeof(Document))` and an all-or-nothing `IgnoreFilters()` all apply.

### The function must not snapshot a runtime value

The function runs **only when the plan is built**, so a runtime value must be read through the `IDataSession` **inside** the predicate. Capturing it into a local before the `Where` call is rejected with `NotSupportedException`: the value would be baked into the cached plan (and into the in-memory evaluation) and reused by every later execution and every other context, so a plan-cache hit would silently return the wrong rows.

```csharp
// Rejected: `tenant` is snapshotted before the Where call, so it would be frozen into the plan.
session.From<Document>(m => m.HasQueryFilter((b, c) =>
{
    var tenant = (int)c.Properties["tenant"];
    return b.Where(d => d.TenantId == tenant);
}));
```

### Unsupported cases

- **Non-`Where` mutations.** Only the `Where` predicate is merged, so a function that changes anything else on the builder — source, join, select, group, ordering, paging, eager loading or filter scope — returns a different builder, or returns no `Where` / a `null` builder, is rejected with `NotSupportedException`. Express the filter with `Where` alone.
- **Captured collections.** A predicate that closes over a collection — for example `ids.Contains(e.Id)` — captures it as a runtime value and is rejected with `NotSupportedException`. The function runs only at plan build, so the collection cannot stay a bound `IN` list; declare the filter as a predicate (`FilterLambda`) or use a `SqlFunctions.Parameter<T>(idx)` placeholder instead.
- **Foreign captured context.** A predicate that closes over an `IDataSession` other than the one passed to the function is rejected with `NotSupportedException`: reading it on a shared plan would silently return the wrong context's values. Read the function's `IDataSession` parameter instead.
- **`INSERT` / `MERGE` target validation.** A function filter is evaluated only while a query plan is built, so it cannot be validated against a written row; a write whose active **target** filter is declared as a function is rejected (fail-closed) unless the filter is disabled with `IgnoreFilters`. Declare the filter as a predicate (`FilterLambda`) when the write must be validated.
- **Filter functions on unbound `FromSql` / raw sources** are not applied (the raw SQL is passed through as written; the same holds for predicate filters). Bind the source with [`BindEntity<TEntity>`](#filters-on-bound-raw-sources) to opt in.

## In-memory provider

The in-memory provider applies the same predicate to the registered sequence before projection and joins, so soft-delete and multi-tenancy queries behave identically to SQL providers. The `IgnoreFilters` overloads are honoured there too. For a write — the key-upsert merge is the only write it applies — an active, non-ignored filter makes the operation **refuse** with `NotSupportedException` (fail closed; see [Write-target isolation](#write-target-isolation)); `IgnoreFilters` restores the native behavior.

## Filters on bound raw sources

A [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object))/`From(string)` source has no mapped entity type, so nextorm cannot know which columns a filter reads. Call [`BindEntity<TEntity>`](xref:NextORM.Core.EntityBuilderExtensions.BindEntity``1(NextORM.Core.EntityBuilder{NextORM.Core.TableAlias},System.Collections.Generic.IReadOnlyCollection{System.String})) on the source to attach entity metadata and declare the columns the raw SQL exposes (predicates and other carried composition may precede it); nextorm then applies each active global filter to that source best-effort:

```csharp
var rows = dataSession
    .FromSql("select id, tenant_id, is_deleted from documents")
    .BindEntity<Document>(["id", "tenant_id", "is_deleted"])
    .Where(t => t.Id > 10)
    .Select(t => t.Id)
    .ToList();
```

```sql
-- PostgreSQL
select id
 from (select id, tenant_id, is_deleted from documents) as "t1"
 where (((t1.id > 10) and not (t1.is_deleted)) and t1.tenant_id = @p0)

-- SQL Server
select id
 from (select id, tenant_id, is_deleted from documents) as [t1]
 where (((t1.id > 10) and not ((t1.is_deleted) = 1)) and t1.tenant_id = @p0)
```

`availableColumns` are the **output/SQL names** of the raw select list — a configured column mapping wins, otherwise the name the projection expects — and they are compared case-insensitively. The list is a caller declaration, not a schema read: nextorm does not parse the SQL or query the schema, and binding neither adds nor renames output columns, so the columns you project remain your responsibility.

The exact signature is:

```csharp
public static EntityBuilder<TEntity> BindEntity<TEntity>(
    this EntityBuilder<TableAlias> source,
    IReadOnlyCollection<string> availableColumns)
```

For each active filter on `TEntity`:

- if every column the filter reads is declared, the filter is `and`-ed into the source;
- if a required column is missing, the filter is **skipped** (no exception) and a `RawSourceFilterSkipped` warning is logged on the `NextORM.QueryFilters` logger category with reason `MissingColumns` and the missing names — the **physical mapped column names** the filter reads, not the caller's declared output names;
- **with an empty declared-column list**, a filter with a proven zero-column dependency (a predicate that reads no mapped column, such as a constant) is applied; a column-dependent or undetermined filter is skipped with a warning (reason `UndeterminedColumns`).

Filters are evaluated independently, so skipping one filter does not stop the others. [`IgnoreFilters`](#disabling-filters-for-one-query) removes selected filters before this analysis; nextorm does not report an ignored filter.

Nextorm emits one warning per skipped filter during plan preparation on a cache miss. A plan-cache hit does not emit the warning again. The message contains only the entity type name, source ordinal, filter key, reason, and missing physical mapped column names. It never includes SQL text, table names, parameter values, or captured values.

To see these warnings, configure an `ILoggerFactory` to include the `NextORM.QueryFilters` category at `Warning` level. Categories are topic-based, so filtering on this category is sufficient:

```csharp
using var loggerFactory = LoggerFactory.Create(builder => builder
    .AddFilter("NextORM.QueryFilters", LogLevel.Warning)
    .AddConsole());

var session = new SqliteDataSession(builder => builder.UseLoggerFactory(loggerFactory));
```

Composition over the untyped source may precede `BindEntity`: predicates, sorting, grouping, paging, filter scope and source modifiers are carried onto the bound builder; a join, projection, eager load, query component, array join or named window still throws `InvalidOperationException`. Another source shape, or binding to `TableAlias`, throws `NotSupportedException`; a `null` source or column collection throws `ArgumentNullException`, and a `null`/blank entry throws `ArgumentException` (an empty collection is allowed, and the receiver is not mutated — a new typed builder is returned). `WithSql`, `PrepareFromSql` and `ExecuteRaw` are unchanged and do not take part, and the in-memory provider still rejects a raw source.

> **Not a security guarantee.** nextorm trusts the column list you supply: a filter whose columns you forget to declare is silently skipped, and the raw source then returns rows the filter would have excluded. Treat `BindEntity` as a convenience for composing filters over a trusted raw source, not as an enforcement or isolation boundary; keep row-level authorization in the SQL itself when it must be enforced.

### Joined bound sources and the main source

Binding is **per source**, not per entity type: each joined raw source uses its own `BindEntity<TEntity>` binding and its own declared column list, and never borrows the main source's binding or another occurrence's. The same entity type joined twice with different declared columns keeps both bindings independent. A joined source's compatible filters are merged into **that join's** `ON` condition; a skipped filter on one occurrence warns separately and leaves the other occurrences and the other filters unaffected, and an outer join's predicates stay in `ON` and are never moved into `WHERE`.

The main source's filters are always evaluated against the **main source's own binding**, even when the command is a joined projection. In that case the retained predicates are re-rooted onto the projection's **main** alias, `Item1` (`Projection<T1, …>`), and placed in the `WHERE` clause; they are never resolved from a join-side binding or alias.

`SourceOrdinal` identifies where a skip happened: the main source is `0`, and join index `j` (zero-based) is `j + 1`, counting **all** joins — including unbound ones — so the ordinal is the join's position, not the number of bound sources.

A `CROSS`/`CROSS APPLY` join has no `ON` clause, so a bound raw source on such a join has no predicate to attach to: its compatible filters are placed in `WHERE` instead, and nextorm never fabricates an `ON` for a join that has none. `OUTER APPLY`/`PASTE` are left unchanged, because moving their predicates into `WHERE` would change the result.

## Metadata

A declared filter is exposed through [`IQueryFilterMetadata`](xref:NextORM.Core.IQueryFilterMetadata):

```csharp
public interface IQueryFilterMetadata
{
    string Key { get; }                    // QueryFilters.AnonymousKey ("") for an anonymous filter
    LambdaExpression? Lambda { get; }      // the predicate, or null for a builder-function filter
    Delegate? Func { get; }                // the builder-function declaration, or null for a predicate filter
}
```

`Key` is [`QueryFilters.AnonymousKey`](xref:NextORM.Core.QueryFilters.AnonymousKey) for an anonymous filter and the declared key for a named one. A predicate filter reports its predicate in `Lambda` and `null` in `Func`; a builder-function filter reports `null` in `Lambda` and the `Func<EntityBuilder<T>, IDataSession, EntityBuilder<T>>` declaration in `Func`. A filter that reports both non-null is rejected.

`Func` has a default interface implementation returning `null`, so an external implementation that does not declare `Func` keeps compiling.

## Limitations

- **Process-global, first-registration-wins.** Filters are registered **process-globally** and the first registration for an entity type wins (consistent with nextorm metadata): a later `From<T>(cfg)` / `HasQueryFilter` for the same type is ignored — filters are not scoped to a `DataSession`.
- **Disable scope follows the entry builder.** The selective scope is carried by the builder that starts the query; calling `IgnoreFilters` on a builder that is then used as a join source is not propagated. Use one of the type/key overloads on the query's entry builder instead. Eagerly-loaded `LoadWith` children are the exception: they inherit the entry builder's scope by union at every nested level (see [Eager loading](../relationships/eager-loading.md)).
- **Key-form mutations apply filters but do not expose `IgnoreFilters`.** `Update(entity)` and `Delete(entity)` honour the target filter, but their immediate terminal has no fluent `IgnoreFilters`; use the predicate form (`CreateUpdateBuilder<T>().Where(...)` / `CreateDeleteBuilder<T>().Where(...)`) when you need to disable a filter on a mutation.
- **Plan lifetime.** A context value read by a filter is captured as a runtime parameter (plan-cache safe). The prepared plan retains the first `IDataSession` instance for its lifetime (bounded, one per plan shape).
