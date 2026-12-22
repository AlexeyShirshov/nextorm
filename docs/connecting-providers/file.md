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

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003) |
| Query functions | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001) |
| Integrations and tools | [`PIN-005`](../features/index.md#pin-005) |
