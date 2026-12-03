# File provider

Install `nextorm.file` for read-only queries against a local UTF-8 CSV file
with a header row or a named worksheet in an XLSX workbook:

```bash
dotnet add package nextorm.file
```

Import `NextORM.Core` and configure a `DataContextBuilder` with `UseCsv(path)`
or `UseXlsx(path, worksheet)`. See [Query a local CSV or Excel file](../guide/30-streaming-data.md#query-a-local-csv-or-excel-file)
for an example and supported query shapes.

If you used `FileContext` or `FileQuery<T>` from the core package, add
`nextorm.file` and rebuild. These types keep the `NextORM.Core` namespace.
