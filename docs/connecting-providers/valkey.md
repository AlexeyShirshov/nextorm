# Valkey provider

Use `nextorm.valkey` to read HASH and JSON documents through an existing Valkey
Search index. `ValkeyDataContext` uses a standalone GLIDE client, not a SQL
`DataContext` or dialect. It doesn't write documents or manage indexes.

Install the provider package:

```bash
dotnet add package nextorm.valkey
```

The deployment target is standalone Valkey Core 9.1.0 or later with Valkey
Search 1.3.0 GA. For JSON indexes, install a compatible Valkey JSON module.
The package targets .NET 10 and .NET 11. Live compatibility verification is
pending; these are targets, not a verified deployment matrix.

Create the index, configure key prefixes and schema, and populate the
documents outside Nextorm. Give the context access to read index metadata
(`FT.INFO`), read module versions (`MODULE LIST`) and the Search result cap
(`CONFIG GET search.max-nonvector-search-results-fetched`), and run the relevant
search commands. Schema preflight checks the
mapping before the provider sends a data query; if the metadata is missing,
inaccessible, or incompatible, fix the index, permissions, or mapping rather
than expecting a key scan or client-side fallback.

For JSON Search projections, also grant `JSON.GET` on the indexed keys. The
provider reads only the projected JSON paths for the hits returned by Search.
It preserves Search's hit order, limit, score, and distance. A missing path
and an explicit JSON null are distinct. The two reads don't share a snapshot:
if a document changes, the projection uses the later field values and fails
if those values don't match the mapping. If the hit's document has disappeared
when read, the query fails instead of skipping it.

Use a trusted Valkey endpoint, restrict access to the indexed keys, and set
GLIDE request and server-side query timeouts. Canceling the caller doesn't
cancel server work. The provider limits outstanding GLIDE commands to 16 per
client, counting canceled waits until the underlying client command completes.
Reply limits apply after GLIDE receives the reply, not before it allocates.
Use process memory limits if the endpoint or its data isn't under your control.

See [Query a Valkey index](../guide/38-valkey-reader.md) for mapping and search
examples, numeric semantics, and paging restrictions.

## Register the provider

<a id="dcx-003-valkey-registration"></a>
Register the provider on a `DataContextBuilder` with `UseValkey`, passing the connected
standalone GLIDE client and whether the created context owns it. This is the same client and
ownership pair the direct `ValkeyDataContext(client, ownsClient)` constructor takes:

```csharp
using NextORM.Core;
using NextORM.Valkey;
using Valkey.Glide;

var builder = new DataContextBuilder().UseValkey(client, ownsClient: false);
using var ctx = builder.CreateDataContext();   // ValkeyDataContext over the registered client
```

With dependency injection, register `services.AddNextOrmContext(builder => builder.UseValkey(client, ownsClient: false))`
and resolve `IDataContext` from the scope. Direct construction remains available and unchanged.

Builder options for the Valkey context:

| Option | Behavior |
| --- | --- |
| Logger factory (`UseLoggerFactory`), sensitive-data logging (`LogSensitiveData`), query cache (`UseQueryCache`) | **Applied** — snapshotted onto the created context. |
| Interceptors and entity access policies (`AddInterceptor`, `AddPreparationInterceptor`, `AddEntityAccessPolicy`) | **Refused** — creation throws `InvalidOperationException`; the read-only Search provider has no SQL or connection pipeline to intercept. |
| Command timeout (`UseCommandTimeout`) | **Refused** — set request and server-side query timeouts on the GLIDE client instead. |
| Naming convention, identifier quoting, SQL keyword case, multiline batch SQL (`UseNamingConvention`, `UseQuotedIdentifiers`, `UseKeywordCase`, `UseMultilineBatchSql`) | **Refused** — Valkey mappings name index fields explicitly; no SQL is rendered. |
| Non-default eager-load mode, custom metadata/variant providers, routing topologies, sharding | **Refused** — not supported by this context. |

No configured option is silently ignored: a refused option fails context creation and names the
option. Options left at their defaults never block registration.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `VALKEY` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-valkey"></a>[`QCC-001-VALKEY`](#qcc-001-valkey) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-003-valkey"></a>[`QCC-003-VALKEY`](#qcc-003-valkey) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-valkey"></a>[`QCC-004-VALKEY`](#qcc-004-valkey) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-valkey"></a>[`QCC-005-VALKEY`](#qcc-005-valkey) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-011-valkey"></a>[`QCC-011-VALKEY`](#qcc-011-valkey) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-018-valkey"></a>[`QCC-018-VALKEY`](#qcc-018-valkey) | [Nearest-vector search with `VectorSearch`](../features/index.md#qcc-018) | [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-valkey"></a>[`QEX-001-VALKEY`](#qex-001-valkey) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-valkey"></a>[`QEX-002-VALKEY`](#qex-002-valkey) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-valkey"></a>[`QEX-003-VALKEY`](#qex-003-valkey) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-valkey"></a>[`QFN-001-VALKEY`](#qfn-001-valkey) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-valkey"></a>[`QFN-002-VALKEY`](#qfn-002-valkey) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-valkey"></a>[`QLN-001-VALKEY`](#qln-001-valkey) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-valkey"></a>[`QLN-002-VALKEY`](#qln-002-valkey) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-valkey"></a>[`DCX-001-VALKEY`](#dcx-001-valkey) | [`IDataContext` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-valkey"></a>[`DCX-002-VALKEY`](#dcx-002-valkey) | [`IDataContext` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-valkey"></a>[`DCX-003-VALKEY`](#dcx-003-valkey) | [Data source configuration with `DataContextBuilder`](../features/index.md#dcx-003) | [Register the provider](#register-the-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-valkey"></a>[`DMP-001-VALKEY`](#dmp-001-valkey) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-valkey"></a>[`DMP-002-VALKEY`](#dmp-002-valkey) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-valkey"></a>[`SPE-001-VALKEY`](#spe-001-valkey) | [`IDataContext` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-valkey"></a>[`PEX-001-VALKEY`](#pex-001-valkey) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-valkey"></a>[`PEX-002-VALKEY`](#pex-002-valkey) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-valkey"></a>[`PIN-005-VALKEY`](#pin-005-valkey) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |
