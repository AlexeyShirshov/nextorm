# OData provider

Install `nextorm.odata` for read-only queries against an OData v4 service:

```bash
dotnet add package nextorm.odata
```

Import `NextORM.Core` and call `UseOData` on a `DataContextBuilder`. Pass the
base URL of a trusted service, preferably HTTPS, without an entity-set name,
credentials, query string, or fragment. Map models using the standard Nextorm
entity metadata.

If you used `WebContext` or `WebQuery<T>` from the core package, add
`nextorm.odata` and rebuild. These types keep the `NextORM.Core` namespace.

See the [OData guide](../guide/40-odata.md) for mapping,
query examples, and read limits.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `ODATA` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-odata"></a>[`QCC-001-ODATA`](#qcc-001-odata) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-odata"></a>[`QCC-002-ODATA`](#qcc-002-odata) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-odata"></a>[`QCC-003-ODATA`](#qcc-003-odata) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-odata"></a>[`QCC-004-ODATA`](#qcc-004-odata) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-odata"></a>[`QCC-005-ODATA`](#qcc-005-odata) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-011-odata"></a>[`QCC-011-ODATA`](#qcc-011-odata) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-odata"></a>[`QEX-001-ODATA`](#qex-001-odata) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-odata"></a>[`QEX-002-ODATA`](#qex-002-odata) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-odata"></a>[`QEX-003-ODATA`](#qex-003-odata) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-odata"></a>[`QFN-001-ODATA`](#qfn-001-odata) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-odata"></a>[`QFN-002-ODATA`](#qfn-002-odata) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-odata"></a>[`QLN-001-ODATA`](#qln-001-odata) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-odata"></a>[`QLN-002-ODATA`](#qln-002-odata) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-odata"></a>[`DCX-001-ODATA`](#dcx-001-odata) | [`IDataContext` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-odata"></a>[`DCX-002-ODATA`](#dcx-002-odata) | [`IDataContext` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-odata"></a>[`DCX-003-ODATA`](#dcx-003-odata) | [Data source configuration with `DataContextBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-odata"></a>[`DMP-001-ODATA`](#dmp-001-odata) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-odata"></a>[`DMP-002-ODATA`](#dmp-002-odata) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-005-odata"></a>[`DCM-005-ODATA`](#dcm-005-odata) | [Read-only OData request batch (`$batch`)](../features/index.md#dcm-005) | [Batch multiple reads](../guide/40-odata.md#batch-multiple-reads) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-odata"></a>[`SPE-001-ODATA`](#spe-001-odata) | [`IDataContext` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-odata"></a>[`PEX-001-ODATA`](#pex-001-odata) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-odata"></a>[`PEX-002-ODATA`](#pex-002-odata) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-odata"></a>[`PIN-005-ODATA`](#pin-005-odata) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |
