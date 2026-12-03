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
