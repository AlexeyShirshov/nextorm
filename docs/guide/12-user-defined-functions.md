# User-defined functions

> Call a database scalar function from a LINQ expression by mapping a placeholder CLR method with
> `[SqlFunction]`.

**Prerequisites:** [Entities and metadata](../getting-started/03-entities-and-metadata.md) · [Querying and projections](../engine/index.md) · [Scalar functions](../scalar-functions/index.md)

## Overview

Use [`SqlFunctionAttribute`](xref:NextORM.Core.SqlFunctionAttribute) to call an existing database scalar
function from a LINQ query. Map a CLR method to the SQL function name, then call that method in your
expression. nextorm translates the call instead of executing the method body.

The attribute accepts these forms and properties:

```csharp
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class SqlFunctionAttribute : Attribute
{
    public SqlFunctionAttribute();
    public SqlFunctionAttribute(string name);
    public string? Name { get; set; }     // defaults to the CLR method name
    public string? Schema { get; set; }   // optional schema/owner prefix
    public bool IsAggregate { get; set; } // defaults to false: a scalar function
}
```

Keep the method body as a placeholder: the query translator never executes it. Use
`=> throw new NotSupportedException()` or `=> default!` to satisfy the compiler. In SQL, the call has
the form `[schema.]name(arg1, arg2, ...)`:

* `Name` overrides the SQL function name. Without it, nextorm uses the CLR method name, including
  when the attribute is on the declaring type.
* `Schema` prefixes the name as `schema.name`.
* The expression visitor renders arguments normally, so a captured value becomes a parameter.
* For an instance method, the receiver (`node.Object`) becomes the first SQL argument, before the
  method arguments.

Built-in `string`, `Math`, and `DateTime` translations run first, so `[SqlFunction]` cannot replace
them. nextorm emits the call but does not create the database function; it must already exist in the
target database.

## Mapping a static method

To map a scalar function, decorate a static placeholder method with `[SqlFunction]` and call it from
the query:

```csharp
private static class Udf
{
    [SqlFunction("upper")]
    public static string ToUpper(string value) => throw new NotSupportedException();

    [SqlFunction("abs")]
    public static long Abs(long value) => throw new NotSupportedException();

    [SqlFunction("coalesce")]
    public static int? Coalesce(int? value, int? fallback) => throw new NotSupportedException();
}

var value = dataSession.From<IComplexEntity>()
    .Where(e => e.Id == 2)
    .Select(e => Udf.ToUpper(e.String!))
    .First();
// "XXX"
```

```sql
-- SQLite
select upper(somestring) as 'V'
 from complex_entity
-- SQL Server
select upper(somestring) as [V]
 from complex_entity
-- PostgreSQL
select upper(somestring) as "V"
 from complex_entity
```

The `Output:` tables below show the rows returned by each example against the integration-test seed data (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Output:

| V   |
|-----|
| XXX |

## Name and schema

`Name` overrides the function name and `Schema` qualifies it:

```csharp
private static class Udf
{
    [SqlFunction("my_fn", Schema = "dbo")]
    public static long WithSchema(long value) => throw new NotSupportedException();
}

var value = dataSession.From<IComplexEntity>()
    .Select(e => new { V = Udf.WithSchema(e.Id) })
    .First();
```

```sql
select dbo.my_fn(id) as 'V'
 from complex_entity
```

## Attribute on the declaring type

When the attribute is placed on the type, every method is mapped by its CLR name (no per-method
attribute is needed):

```csharp
[SqlFunction]
private static class ImplicitUdf
{
    public static string Lower(string value) => throw new NotSupportedException();
}

var value = dataSession.From<IComplexEntity>()
    .Select(e => new { V = ImplicitUdf.Lower(e.String!) })
    .First();
```

```sql
select Lower(somestring) as 'V'
 from complex_entity
```

## Marking a mapped function as an aggregate

`IsAggregate` declares that the mapped function folds the rows of a group instead of returning a
scalar. It defaults to `false`:

```csharp
private static class Udf
{
    [SqlFunction("my_sum", IsAggregate = true)]
    public static long MySum(long value) => throw new NotSupportedException();
}

var rows = dataSession.From<IComplexEntity>()
    .SelectGroup(e => new { e.Int, Total = Udf.MySum(e.Id) })
    .ToList();
```

```sql
-- SQLite
select nullableint as 'Int', my_sum(id) as 'Total'
 from complex_entity
 group by nullableint
```

`IsAggregate = true` makes the call an opaque aggregate boundary for `SelectGroup` (in `NextORM.Extensions`): its arguments,
its `DISTINCT` input and its `FILTER` predicate never become grouping keys, and a projection without
any row-dependent member becomes a global aggregate. A scalar function - no attribute, or
`IsAggregate = false` - may instead be inferred as a whole grouping key.

Only `nullableint` became a key: `my_sum(id)` is an opaque aggregate boundary, so its argument never
reached `GROUP BY`. Without `IsAggregate = true` the same call would be scalar and become a key itself -
`group by nullableint, my_sum(id)`.

The effective annotation is **either** the method's own attribute **or**, when the method carries
none, the declaring type's attribute - never a merge of the two. A method attribute therefore
replaces the type attribute entirely: `[SqlFunction("f")]` on a method of a type annotated
`[SqlFunction(IsAggregate = true)]` makes that method scalar, and neither `Name` nor `Schema` is
inherited from the type.

Recognition is by method and declaring type, never by CLR name: a user-defined function named `sum`
is rendered under its declared SQL name and is never treated as the built-in aggregate, while the
same method marked `IsAggregate = true` is a user-defined aggregate boundary.

The annotation only classifies the call. It does not promise that the function exists in the target
database, that the dialect supports `FILTER`, or that the in-memory provider can evaluate it:
unsupported functions are rejected there explicitly rather than executed because their name matches
a built-in.

## Captured argument becomes a parameter

A captured local is parameterised, and the parameter-extraction pass carries it through:

```csharp
var start = 1;

var prepared = dataSession.From<IComplexEntity>()
    .Select(e => new { V = Udf.Slice(e.String!, start) })
    .PrepareBuffered();
```

```sql
-- SQLite placeholder; SQL Server/PostgreSQL use @start
select substr(somestring, $start) as 'V'
 from complex_entity
```

with the mapped method:

```csharp
[SqlFunction("substr")]
public static string Slice(string value, int start) => throw new NotSupportedException();
```

## Instance methods

For an instance method the receiver is the first SQL argument:

```csharp
public sealed class Formatter
{
    [SqlFunction("format")]
    public string Format(string value) => throw new NotSupportedException();
}
```

A query using `new Formatter().Format(e.String!)` is rendered as `format(<receiver>, somestring)`.
This is implemented in `BaseExpressionVisitor.TryTranslateSqlFunction` (`node.Object` is emitted before
the method arguments).

## Provider differences

The function name and schema are emitted **verbatim** by every provider - none of the built-in dialects
quotes or remaps them - so the same `[SqlFunction]` text must name an existing object in each target
database. Only the surrounding identifier (column alias) quoting differs:

| Provider | Behaviour |
|---|---|
| SQLite | `[schema.]name(args)` verbatim; aliases single-quoted (`as 'V'`). |
| libSQL | `[schema.]name(args)` verbatim; aliases single-quoted (`as 'V'`). |
| SQL Server | `[schema.]name(args)` verbatim; aliases bracket-quoted (`as [V]`). |
| PostgreSQL | `[schema.]name(args)` verbatim; aliases double-quoted (`as "V"`). |
| MySQL | `[schema.]name(args)` verbatim; aliases backtick-quoted (`` as `V` ``). |
| MariaDB | `[schema.]name(args)` verbatim; aliases backtick-quoted (`` as `V` ``). |
| ClickHouse | `[schema.]name(args)` verbatim; aliases backtick-quoted (`` as `V` ``). |
| In-memory | The attribute is a SQL translation; the in-memory provider evaluates the CLR method instead. |

## See also

* [Scalar functions](../scalar-functions/index.md) - the built-in translations that take precedence.
* [Table-valued functions](13-table-valued-functions.md) - the `FROM`-source equivalent.
* [Provider overview](../connecting-providers/overview.md) - quoting and capability flags.

---

Source: `src/nextorm.core/Attributes/SqlFunctionAttribute.cs:14`, `src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs:563`;
`tests/nextorm.integration.tests/CommonTestSuite/Functions/CommonTestSuite.Udf.cs:14`, `:24`, `:36`;
generated SQL: `tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:713`, `:722`, `:737`, `:746`;
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:466`, `:476`, `:490`;
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:399`, `:409`, `:423`.
