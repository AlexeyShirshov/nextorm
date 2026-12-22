# File provider

Install `nextorm.file` for read-only queries against a local CSV file or an
XLSX workbook:

```bash
dotnet add package nextorm.file
```

Import `NextORM.Core` and configure `DataContextBuilder` with `UseCsv(path)`
for a comma-delimited UTF-8 file with headers, or `UseXlsx(path)` for an XLSX
workbook. Each entity's table mapping identifies the worksheet to query.

If you used `FileContext` or `FileQuery<T>` from the core package, add
`nextorm.file` and rebuild. These types keep the `NextORM.Core` namespace.

See [Query a local CSV or Excel file](../guide/39-file-queries.md) for row
models, query examples, and format limits.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `FILE` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-file"></a>[`QCC-001-FILE`](#qcc-001-file) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-file"></a>[`QCC-002-FILE`](#qcc-002-file) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-file"></a>[`QCC-003-FILE`](#qcc-003-file) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-file"></a>[`QCC-004-FILE`](#qcc-004-file) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-file"></a>[`QCC-005-FILE`](#qcc-005-file) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-file"></a>[`QEX-001-FILE`](#qex-001-file) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-file"></a>[`QEX-002-FILE`](#qex-002-file) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-file"></a>[`QEX-003-FILE`](#qex-003-file) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-file"></a>[`QFN-001-FILE`](#qfn-001-file) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-file"></a>[`QFN-002-FILE`](#qfn-002-file) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-file"></a>[`QLN-001-FILE`](#qln-001-file) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-file"></a>[`QLN-002-FILE`](#qln-002-file) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-file"></a>[`DCX-001-FILE`](#dcx-001-file) | [`IDataContext` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-file"></a>[`DCX-002-FILE`](#dcx-002-file) | [`IDataContext` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-file"></a>[`DCX-003-FILE`](#dcx-003-file) | [Data source configuration with `DataContextBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-file"></a>[`DMP-001-FILE`](#dmp-001-file) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-file"></a>[`SPE-001-FILE`](#spe-001-file) | [`IDataContext` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-file"></a>[`PIN-005-FILE`](#pin-005-file) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |
