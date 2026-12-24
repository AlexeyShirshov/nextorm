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

## Query a local CSV or Excel file

Use the file provider when your data already lives in a local CSV export or an
Excel worksheet. You can filter, sort, and summarize those rows with typed
Nextorm queries without importing them into a database. Use a database provider
if you need writes, joins, or correlated subqueries.

### Sources and row models

Before running the examples, [install and configure the file provider](#file-provider).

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

### Query a CSV file or worksheet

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

### Count, compare, and limit rows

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

### How the provider works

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

### Format limits

- Each cell is limited to 1,024 characters, and each row to 2,048 characters
  of decoded cell content and 256 columns. The XLSX ZIP directory is limited
  to 512 entries and 256 KiB.
- XLSX formulas use the result saved in the workbook. A missing cached
  result produces an error that names the worksheet and cell. The reader
  doesn't apply display styles, including conversion of Excel date serials
  based on cell formatting.
- `.xls` files, Excel tables and ranges, ZIP64 workbooks, and input streams
  aren't supported.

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
| <a id="qln-001-file"></a>[`QLN-001-FILE`](#qln-001-file) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-file"></a>[`QLN-002-FILE`](#qln-002-file) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |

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
