# Application startup configuration of entity metadata (#520)

**Status:** Written design approved; implementation not approved.

**Tracking:** [Issue #520](https://github.com/AlexeyShirshov/nextorm/issues/520), milestone 1.1.7;
[agreed requirements](https://github.com/AlexeyShirshov/nextorm/issues/520#issuecomment-7655008679).

This spec defines how applications configure the process-wide default entity mapping without
configuring it from a query. It does not propose hot rebinding of existing contexts or plans.

## Problem and intent

A late `From<T>(configEntity: …)` can silently ignore configuration on a cache hit. On a miss,
the same query can change the process-wide mapping. Move global configuration to a startup
registration independent of any context or query. The registered callback edits the candidate before
publication and does not run again on cache hits. `GeneratedEntityMetadata.Register` registers a
source-generator factory, not this callback. The design does not add a generated-registry fallback
to resolution paths that do not already use it.

## Agreed requirements

- Use approach 1: edit an already built mapping through the full existing core fluent API, not
  just the filter API. Retain untouched mapping and provider details.
- Apply precedence from lowest to highest: conventions and attributes, manual addition, global
  delegate. The manual entry point is `DataContextCache.Metadata.Add`.
- Resolve metadata lazily. On a hit, reuse the mapping. On a miss, build, configure, store, and use
  the mapping in the same query.
- Do not accept `configEntity` in `EntityBuilder<T>` or configure global mappings during query
  construction. Continue to use `MappingVariant` for query-scoped table and column changes.

## Approaches

1. **Fluent edits to the resolved candidate (selected).** Use the existing entity and property
   builder syntax to overlay changes. This covers table and schema; columns and properties; keys,
   identity, computed and default values, and the dynamic columns store; value converters, precision,
   JSON, ranges, and collation; relationships and shard keys; and query filters with their supported
   overloads. An overlay preserves untouched settings rather than starting with an empty builder.
   Full parity does not mean editing arbitrary hidden provider state or introducing reset or removal
   operations that the fluent API does not already have.
2. **Whole-object replacement (not selected).** A `Func<Type, IEntityMetadata, IEntityMetadata>`
   hook would require applications to reconstruct or reliably copy internal, imported, generated,
   and provider metadata.

## Proposed API and edit semantics

The names and mechanisms in the rest of this spec are architect proposals for written review, not
additional requirements already agreed with the user.

`EntityMetadataConfiguration.Register(Action<EntityMetadataConfigurationContext> configure)` is
static and needs no `DataContext`. The context exposes `Type EntityType`, read-only pre-edit
`IEntityMetadata Metadata`, and `EntityMetadataBuilder<TEntity>? For<TEntity>()`. `For<TEntity>()`
returns `null` unless the candidate's CLR type is exactly `TEntity`; a match opens the shared edit
session for that candidate.

A rule that does not name concrete CLR types uses `context.Apply(IEntityMetadataConvention convention)`.
It dispatches `IEntityMetadataConvention.Configure<TEntity>(EntityMetadataBuilder<TEntity> mapping)`
for the candidate's CLR type using the same edit session, not a second fluent API or registry.
Preserve existing no-hook behavior and compatibility with generated mappings. Native AOT does
not need to support runtime generic dispatch for runtime-only types unsupported by the existing
reflection path. Do not promise that every rule that works with JIT compilation works on Native AOT.

Proposed syntax: register in `Program.cs` before first use, then call `From<Document>()` as usual:

```csharp
EntityMetadataConfiguration.Register(context => {
    if (context.For<Document>() is not { } mapping) return;
    mapping.HasQueryFilter(document => !document.IsDeleted);
    mapping.Property(document => document.Title).HasColumnName("title");
});
var documents = dataContext.From<Document>();
```

The edit context and builder are usable only during the callback and cannot mutate a published
mapping later. The callback receives neither a data context nor a query builder. Existing filter
overloads that transform a query builder describe a filter to apply later; they do not configure
metadata from `EntityBuilder<T>`.

For automatic resolution, use the existing rules to obtain a generated or reflection- and
attribute-based candidate. A mapping passed to `Add` is a complete candidate: do not rebuild it from
attributes. If the mapping comes from the standalone `EntityMetadataBuilder<T>`, manual settings win
named conflicts, including named filters whose attributes now apply after fluent declarations.
Preserve the standalone builder's explicit column-list semantics.

In overlay mode, edit members without dropping unrelated columns when `Property` is called.
For a supported conflict on the same member, name, or navigation, the later layer wins. Unnamed
filters and navigationless additions remain additive. Preserve unedited schema, auto-name flags,
property order, converters, relationship, shard, and provider state, and filter identities. Validate
the touched settings and their dependent invariants, including bound provider type and precision,
relationship keys, dynamic store, JSON and range settings, and shard selectors. Do not rerun
reflection or regenerate derived state from attributes over an existing EF or generated mapping.
Publish the final mapping only after editing and validation succeed.

### Mutually exclusive property mappings

An explicit higher-layer choice replaces incompatible inherited settings in the same mapping family
without dropping independent settings. `RangeColumns` replaces inherited single-column naming,
converter, and JSON settings with a range mapping. An explicit higher-layer single-column name,
converter, or JSON mapping switches off an inherited range mapping and keeps compatible inherited
details.

Apply this rule both to manual fluent settings over attributes and to global edits over the resolved
candidate, as relevant. A fully built mapping passed to `Add` is still a complete candidate, not a
sparse overlay. Within one layer, keep existing validation and replacement rules: reject explicit
`RangeColumns` with explicit `HasColumnName`, and continue to let JSON and converter edits replace
one another. Validate the resulting mapping before publication; never publish an invalid result.

## Proposed publication seam and scope

Use a metadata-specific publication seam for `DataContextCache.Metadata`; keep its exposed
`IDictionary` type. Both `IDictionary.Add` and `ICollection.Add` prepare manual candidates.
Preserve the insert-only `ArgumentException` for duplicate keys, including an expired key still
stored internally. Skip the callback for a known duplicate when possible; under a race a prepared
candidate can still lose. Indexer assignment also prepares manual candidates before publication.
It retains legacy upsert behavior but is for quiescent use only, with no promise to rebind live
contexts or queries. Removal and clearing do not create mappings and do not run the hook. Do not
change unrelated `TimedDictionary` users.

Use the same preparation rule for ORM publications of real default entity mappings: generic and
runtime `Type` resolution through default providers, cold data modification (DML) and `BindEntity`
paths, relationship and junction registrations, generated and reflection mappings, and Entity
Framework (EF) Core model imports. Internal paths must not prepare a candidate twice by publishing
it through the public facade. Keep existing fallback behavior.

Context-local provider maps, schema-only table-valued parameter (TVP) metadata, unmapped raw queries,
and synthetic structural carriers are not default publications. Keep scoped and TVP caches distinct
and do not promote their mappings into the shared cache. Existing provider filter limits remain;
this design does not add MongoDB filter support.

### Mapping variants

A cold non-default variant query can initialize missing real default metadata and must do so where
it needs the default mapping. Use the exact ordinary lazy resolution and hook path for that default
before evaluating default entity filters through the existing resolver. Do not route ordinary
query-entity filter resolution through a TVP fallback.

Selecting or building the physical variant does not invoke the hook again. The query uses the
variant's physical names without writing them back to the published default. A warm variant lookup
neither reruns the hook nor replaces the default.

### Valkey local registration

Removing `From<TEntity>(configEntity: …)` also removes Valkey's current configuration entry point.
Replace it with an explicit provider-specific, non-query entry point, proposed as
`ValkeyDataContext.RegisterMapping<TEntity>(Action<EntityMetadataBuilder<TEntity>> configure)`.
Use the current local registration behavior to register the mapping on that context instance.
Do not add a query or `EntityBuilder<T>` configuration overload. The local path neither invokes
the global callback nor publishes to the shared cache. This change splits the entry point without
redesigning Valkey metadata or moving it into the global cache.

### EF import

Keep staged batches and the existing fingerprint, conflict, and rollback semantics. Compare
original source baselines and fingerprints for compatibility before invoking the callback. Merge
the EF and non-EF baselines under the existing eligibility and conflict rules, then apply the
global overlay once to the new candidate. Fix the lossy EF filter-merge reconstruction as part
of this change: preserve all state from the compatible existing candidate, including `Schema`,
the auto-name flag, the fluent shard key, and the provider payload. Do not feed an already
configured result back through additive rules. Retain the baseline and origin alongside a
hooked entry if needed. Reuse equivalent imports without rerunning the callback.

Run the callback outside the registration gate and revalidate at publication. Readers still have
no batch snapshot guarantee. Do not use a blanket provider wrapper that erases required concrete
metadata shape.

Derive the expected filter keys from the final imported mapping after intentional overlay edits.
For a nonempty key set, retain the existing presence check: it verifies keys, not fingerprints
of predicates with the same key. If the original import had expected filter keys and the hook
intentionally removes the last one, bridge contexts must still verify that a compatible EF-origin
default mapping is present. Track the model import identity or fingerprint for that case. An
arbitrary replacement entry does not satisfy the guard, but a compatible reimport can. If the
mapping is missing or cleared, fail closed rather than using a fallback. Do not introduce a
general mapping-presence guard for EF entities that never had expected filter keys.

## Proposed startup lifecycle

- Allow one process-wide callback; the application composes rules within it. Freeze registration
  on the first default metadata initialization or publication attempt, including explicit `Add`
  and import, not on construction of a `DataContext`. Synchronize registration with first use and
  reject repeat or late registration clearly rather than applying it to only part of the cache.
- On a miss, build the candidate and run the callback outside the registration gate. Recheck and
  publish atomically under the cooperating gate. Racing attempts may invoke the callback concurrently
  for the same type. The callback must be pure, synchronous, and thread-safe; there is no
  exactly-once guarantee, and a losing candidate is discarded. A callback or validation failure
  propagates without publishing that candidate; a later attempt can retry.
- Prohibit recursive metadata publication from a callback. Fail fast on synchronous re-entry rather
  than deadlocking or recursing without bound.
- Keep `DataContextCache.Clear()` quiescent as documented. It clears mappings and derived shared
  caches without removing the callback, so automatic resolution can build and configure a mapping
  again. A manual `Add` is not a permanent source registry: after clear or expiry, add the manual
  mapping again before use if needed, subject to the existing duplicate-key rules.
- On a warm lookup of a published entry, add no locks, reflection, or allocations. Do not promise
  concurrent clear with active queries or changes to already compiled query objects.

## Query API and migration

Remove `configEntity` from public core query and command construction overloads and aliases,
including `From`, `CreateQueryBuilder`, affected DML builder factories, and the `Repository` wrapper.
Keep equivalent operations without configuration, including `BindEntity` behavior. Do not put an
editor or registration API on `EntityBuilder<T>`. The lazy resolver still obtains metadata before
the operation uses it.

This is a breaking API change, not an obsoletion-only change. For a shared mapping, move configuration
to startup: build a complete mapping with `new EntityMetadataBuilder<T>()…Build()` and pass it to
`DataContextCache.Metadata.Add`, or register the global delegate. For table or column variation
within a query, use `MappingVariant`. For Valkey, move the existing `HasValkeyIndex` configuration
from the query to `RegisterMapping<TEntity>(…)` on the `ValkeyDataContext`, then use ordinary
`From<TEntity>()`. Document the migration in English and Russian, including the Valkey path and
startup examples that configure shared filters and mappings without a context. Public docs
must not link to this internal spec.

## Verification intent

- Cover different candidate origins and each public insertion path. Test named filter and column
  precedence across attributes, manual settings, and the delegate, and verify unrelated fields
  survive. Cover plain lazy resolution without registration, hits, misses, clear, expiry, duplicate
  `Add`, and quiescent indexer upserts.
- Test range and single-column overrides in both directions across layers, with compatible settings
  preserved, including manual fluent edits over attributes and global edits over a candidate as
  relevant. Within one layer, assert explicit range and column-name edits still conflict without
  publishing a result, and JSON and converter edits still replace each other.
- Cover failure and retry, races and re-entry, generated mappings, equivalent EF reimports,
  and batch rollback on failure. Verify EF merge preserves the unchanged baseline's schema and
  fluent shard metadata. Verify bridge queries accept intentional removal of the last expected EF
  filter key while the compatible mapping remains, fail closed after clear or incompatible
  replacement, and accept a compatible reimport. Nonempty expectations still check key presence,
  not predicate fingerprints. An EF entity that never had expected keys gains no general guard.
- Verify Valkey registration stays local to the context, neither invokes the global hook nor
  publishes to the shared cache, and supports ordinary queries on that context. Verify no shared
  publications from TVP metadata or other context-local mappings and no changes to the warm
  cache-hit path.
- Verify there are no public core query configuration arguments or query-scoped edits to the shared
  mapping. Run a real SQLite query on cold and manually populated paths to show
  filters apply on the first query and reuse works. Cover a cold variant query that initializes
  the default through the ordinary hook, applies the resulting filter, and uses the variant's
  physical names without using TVP fallback or rewriting the default. Verify a warmed variant
  does not rerun the hook or replace that default.
- Gather live evidence for affected SQL and EF paths using the project integration workflow.
  Scope the provider matrix in the implementation plan; do not add a blanket performance gate.
  Verify the bilingual migration examples without running DocFX.

## Current behavior sources

- [`DataContextExtensions.cs`](../../../src/nextorm.core/DataContext/DataContextExtensions.cs),
  lines 315–407: query construction and resolution.
- [`DataContextCache.cs`](../../../src/nextorm.core/DataContext/Caches/DataContextCache.cs),
  lines 23–57 and 145–165: shared metadata cache and cache controls.
- [`TimedDictionary.cs`](../../../src/nextorm.core/Utilities/TimedDictionary.cs),
  lines 106–155: insertion and lookup behavior.
- [`EntityMetadataBuilder.cs`](../../../src/nextorm.core/DataContext/Meta/Entities/EntityMetadataBuilder.cs),
  lines 58–137 and 140–236: candidate construction and filter precedence.
- [`NextOrmModelMapper.cs`](../../../src/nextorm.entityframeworkcore/NextOrmModelMapper.cs),
  lines 112–261: EF staging, rollback, and merge rules; lines 253–261 and 334–355: fields carried
  by the current merge result.
- [`QueryFilterResolver.cs`](../../../src/nextorm.core/DataContext/Meta/QueryFilters/QueryFilterResolver.cs),
  lines 23–43: default filter resolution.
- [`ValkeyDataContext.cs`](../../../src/nextorm.valkey/Context/ValkeyDataContext.cs),
  lines 30–45: context-local lookup and registration.

## Next steps

Builder review and written design approval are complete. The next phase is planning only, via
`superpowers:writing-plans`. No product code or tests at this gate, and no Git commit without an
explicit user request.
