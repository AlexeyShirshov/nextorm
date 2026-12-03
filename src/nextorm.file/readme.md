# Nextorm file provider

Use `nextorm.file` to run read-only queries against a local CSV file or an XLSX
workbook. Register the file path with `UseCsv(path)` or `UseXlsx(path)` from
`NextORM.Core`. For XLSX, entity table mappings identify worksheets.

See [Connect a file provider](https://alexeyshirshov.github.io/nextorm/connecting-providers/file.html).
