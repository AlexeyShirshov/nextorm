# Query a local CSV or Excel file

Use the file provider when your data already lives in a local CSV export or an
Excel worksheet. You can filter, sort, and summarize those rows with typed
Nextorm queries without importing them into a database. Use a database provider
if you need writes, joins, or correlated subqueries.

## Sources and row models

Before running the examples, [install and configure the file provider](../connecting-providers/file.md).

Configure one source per `DataContextBuilder`:

- `UseCsv(path)` reads a local, comma-delimited UTF-8 file with a header row.
- `UseXlsx(path)` connects to a local XLSX workbook. Put the column headers
  in the first row of each worksheet you query.

For XLSX, the table name in the entity metadata must match the worksheet name
exactly. By default, the table name is the CLR type name. Use `[SqlTable("Invoices")]`
or fluent mapping (`Table("Invoices")`) to specify a different name. You can
query entities mapped to different worksheets through the same context.

Call `context.From<T>()` with a class that has a public parameterless
constructor. Each public writable property in the model needs a matching
header, with the same spelling and case. Headers must be nonempty and unique.
You can omit columns from the model if you don't need them. The provider
converts supported scalar values using invariant culture, so use `.` as the
decimal separator, for example.

## Query a CSV file or worksheet

Create `invoices.csv` in your application's working directory:

```csv
Number,Amount
INV-101,120.50
INV-102,95.00
INV-103,150.00
```

Use `Where` to filter rows, `OrderBy` to sort them, and `Select` to choose the
fields to return. This query returns `INV-101` and `INV-103`, in that order:

```csharp
using NextORM.Core;

using var context = new DataContextBuilder()
    .UseCsv("invoices.csv")
    .CreateDataContext();
var invoices = context.From<Invoice>();
var numbers = invoices
    .Where(row => row.Amount >= 100m)
    .OrderBy(row => row.Amount)
    .Select(row => row.Number)
    .ToList();

public sealed class Invoice
{
    public string Number { get; set; } = "";
    public decimal Amount { get; set; }
}
```

To run the same query over an Excel workbook, put the headers and values on
the `Invoices` worksheet and map `Invoice` to it:

```csharp
using var context = new DataContextBuilder()
    .UseXlsx("invoices.xlsx")
    .CreateDataContext();
var invoices = context.From<Invoice>();

[SqlTable("Invoices")]
public sealed class Invoice
{
    public string Number { get; set; } = "";
    public decimal Amount { get; set; }
}
```

## Count, compare, and limit rows

Use `CountAsync()` to count matching rows. Use `Offset` and `Limit` to select
a window from the ordered result. The following queries count two invoices
of at least 100 and return only `INV-103` as the invoice above the file-wide
average:

```csharp
var count = await invoices.Where(row => row.Amount >= 100m).CountAsync();
var aboveAverage = invoices
    .Where(row => row.Amount > invoices.Avg(item => item.Amount))
    .OrderBy(row => row.Amount)
    .Limit(20)
    .Select(row => row.Number)
    .ToList();
```

Inside a query expression, use `Avg(selector)` for an independent average:
the source and selector can't refer to the outer row. Use `ToList()` to
collect results, or use `ToCommand().ToEnumerable()` or
`ToCommand().ToAsyncEnumerable(cancellationToken)` to enumerate them.

## How the provider works

The CSV and XLSX readers produce rows of cell values. The provider binds
those values to CLR properties by header name and runs the query in the
application process. It filters the typed rows before sorting, then applies
offset and limit before the final projection. An independent average in a
filter runs once per enumeration; in the example it takes one pass for the
average and a second for the matching rows.

Without sorting, the provider can return rows as it reads the file. With
sorting, it processes all matching rows before returning the first result. If
the rows exceed the sort buffer, it writes sorted runs to temporary files and
merges them. The XLSX reader also uses temporary disk space for shared
strings. Disk use can grow with input size. Exit `foreach` or `await foreach`
to release the enumerator and its temporary files when you stop early.

## Format limits

- Each cell is limited to 1,024 characters, and each row to 2,048 characters
  of decoded cell content and 256 columns. The XLSX ZIP directory is limited
  to 512 entries and 256 KiB.
- XLSX formulas use the result saved in the workbook. A missing cached
  result produces an error that names the worksheet and cell. The reader
  doesn't apply display styles, including conversion of Excel date serials
  based on cell formatting.
- `.xls` files, Excel tables and ranges, ZIP64 workbooks, and input streams
  aren't supported.
