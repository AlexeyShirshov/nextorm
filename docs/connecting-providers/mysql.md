# MySQL provider

> Use `nextorm.mysql` for MySQL 8.x; it renders `@name` parameters, backtick-quoted identifiers, `concat(...)` concatenation, `limit`/`offset` paging and the standard-deviation/variance aggregate names.

**Prerequisites:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Two overloads are available on [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder)
(`src/nextorm.mysql/DI/MySqlDataContextOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MySql;

// From a connection string.
var builder = new DataContextBuilder()
    .UseMySql("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

// From an existing, caller-owned connection.
using var connection = new MySqlConnector.MySqlConnection("Server=localhost;Database=app");
var byConnection = new DataContextBuilder().UseMySql(connection);

using var ctx = builder.CreateDataContext();   // IDataContext
```

You can also construct the context directly (this is what the provider tests do):

```csharp
using NextORM.Core;
using NextORM.MySql;

using IDataContext ctx = new MySqlDataContext(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataContextBuilder());
```

## String concatenation

The dialect translates C# string addition to `concat(...)`:

```csharp
var query = ctx.From<ISimpleEntity>().Select(x => new { Label = "id:" + x.Id });
```

The generated SQL is:

```sql
select concat('id:', id) as `Label`
 from simple_entity
```

## Paging

Use `Page` to set both the limit and offset, or `Offset` when you need an offset without a limit:

```csharp
ctx.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
ctx.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // limit 18446744073709551615 offset 10
```

## Overview

[`MySqlDataContext`](xref:NextORM.MySql.MySqlDataContext) (`src/nextorm.mysql/MySqlDataContext.cs`) wraps `MySqlConnector`. It creates a
`MySqlConnection` from the connection string and returns [`Instance`](xref:NextORM.MySql.MySqlDialect.Instance) from its `Dialect`
property. [`MySqlDialect`](xref:NextORM.MySql.MySqlDialect) (`src/nextorm.mysql/MySqlDialect.cs`) is the dialect:

### SQL syntax and functions

- parameter placeholder `@name`;
- identifiers and aliases are quoted with backticks;
- string concatenation uses the `concat(a, b, ...)` function — MySQL's infix `||` is a logical OR
  unless the `PIPES_AS_CONCAT` SQL mode is set, so the dialect never emits it;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) renders `coalesce(a, b)`;
- [`MakeStringLength`](xref:NextORM.Core.ISqlDialect.MakeStringLength(System.String)) renders `char_length(x)` (MySQL's `length()` counts bytes);
- [`MakeNow`](xref:NextORM.Core.ISqlDialect.MakeNow(System.Boolean)) renders `now()` for local time and `utc_timestamp()` for UTC;
- `stdev`/`stdevp`/`var`/`varp` map to `stddev_samp`/`stddev_pop`/`var_samp`/`var_pop` (`stddev` and
  `variance` are the *population* synonyms in MySQL);
- a CLR conversion is rendered with a MySQL `CAST` target (`signed`/`unsigned` for the integer types,
  `double`, `decimal`, `char`, `datetime`) rather than the ANSI `bigint`/`integer`;
- the integer ones-complement renders as `(-(x) - 1)`, because MySQL's `~` yields an unsigned 64-bit
  value that overflows the signed CLR integer;
- the `ESCAPE` character of a `LIKE` predicate is emitted as the mode-independent `_utf8mb4 X'5c'`
  token, so `NO_BACKSLASH_ESCAPES`, `ANSI_QUOTES` and the driver's `NoBackslashEscapes` cannot
  change its meaning;
- paging is `limit n` / `limit n offset m`; an offset without a limit becomes
  `limit 18446744073709551615 offset m`, because MySQL only accepts `offset` together with `limit`;
- the session/information family ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions)) renders
  `SqlFunctions.Sql.current_user`/`session_user`/`current_database`/`version` as `current_user()`/`session_user()`/
  `database()`/`version()` and `current_schema` as `schema()`;
- the arbitrary-value aggregate [`SqlFunctions.Sql.any_agg`](xref:NextORM.Core.CommonFunctions.any_agg``1(``0)) renders as
  `ANY_VALUE(x)` ([`SupportsAnyValueAggregate`](xref:NextORM.Core.ISqlDialect.SupportsAnyValueAggregate), MySQL 5.7+);
- the portable conditional [`SqlFunctions.Sql.iif`](xref:NextORM.Core.CommonFunctions.iif``1(System.Boolean,``0,``0)) renders as
  `if(condition, a, b)` ([`Iif`](xref:NextORM.Core.ISqlDialect.Iif), [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))).

### Aggregate semantics

The variability aggregates follow the shared cardinality contract: `Stdev`/`Var` are `null` for zero or
one contributing value, `Stdevp`/`Varp` are `null` for zero and `0.0` for one. One provider limitation is
independent of the nullable result: MySQL 8.4 rejects `DISTINCT` inside
`STDDEV_SAMP`/`STDDEV_POP`/`VAR_SAMP`/`VAR_POP` (`stddev_samp(distinct x)` fails with a syntax error).
The renderer keeps emitting that spelling for the `*_distinct` forms, so only the SQL text is guaranteed
and a live distinct variance query is not claimed as supported on MySQL 8.4.

## String literals and parameters

Every inline text value uses the mode-independent `_utf8mb4 X'…'` form, an uppercase UTF-8 hex
literal. This includes operands in grammar positions that accept only a literal, and makes the
meaning independent of `sql_mode`, `ANSI_QUOTES`, `NO_BACKSLASH_ESCAPES`, and the driver's
`NoBackslashEscapes` setting.

For an ORM-owned text **parameter slot** in a read query, the cached command keeps its `@name`
placeholder. At execution time, nextorm lowers that slot to the same `_utf8mb4 X'…'` literal and
omits the driver parameter for that execution. Before the next execution, it restores the command's
canonical text and bindings. Mutations (`INSERT`/`UPDATE`/`DELETE`) are never prepared, so nextorm
lowers their text values while rendering SQL and keeps no template.

`GROUP_CONCAT ... SEPARATOR` is a grammar-token position where the engine accepts only a text
literal. A **constant** separator is rendered as a bare apostrophe-doubled literal from the accepted
set `U+0020`–`U+007E` excluding the backslash; a non-constant, `null`, backslash-containing,
NUL-containing or otherwise non-printable-ASCII separator fails closed with `NotSupportedException`
naming MySQL/MariaDB — no placeholder, no invalid SQL, and the value is never echoed.

```csharp
var query = ctx.From<IComplexEntity>().Where(e => e.String == "O'Brien").Select(e => e.Id);
```

```sql
-- the text parameter slot is lowered to a literal for this execution
select `Id` as `Id`
 from complex_entity
 where `String` = _utf8mb4 X'4F27427269656E'
```

A constant `SEPARATOR` keeps the literal form:

```csharp
var names = ctx.From<IComplexEntity>().Select(e => SqlFunctions.Sql.string_agg(e.String, ","));
```

```sql
select group_concat(`String` separator ',')
 from complex_entity
```

## Bulk insert

The native path is `MySqlBulkCopy`, a `LOAD DATA LOCAL INFILE` load, and it needs **both** prerequisites:
`AllowLoadLocalInfile=true` on the connection string (client side) and `local_infile=1` as the server variable
`@@GLOBAL.local_infile`. The server value is read with a read-only preflight (`select @@global.local_infile`),
and nextorm never enables either one. Without them `Auto` falls back only when the portable path honours the
whole request and `Native` refuses by name; a runtime `LOAD` failure is never replayed through the SQL path.

- The source is read in bounded chunks (`MaxBatchSize`, default 10 000 rows); each chunk is one load.
- `KeepIdentity` writes the explicit identity column under a scoped `NO_AUTO_VALUE_ON_ZERO` guard, so an
  explicit `0` is not replaced by a generated value.
- `IgnoreDuplicates` maps to `ConflictOption.Ignore` on the native load and `INSERT IGNORE` on the portable
  statement.
- `KeepNulls=false` needs a default-equivalent shape; `CheckConstraints=false`, `TableLock` and `FireTriggers`
  are refused (MySQL always checks constraints), and `Returning*` is refused — read keys with
  `CreateInsertBuilder`.
- `DatabaseName` renders `db.table`; `ServerName` is refused (no rerouting). `Timeout` is one
  whole-invocation budget; an expired budget is a `TimeoutException` and cancellation wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

The following table summarizes MySQL's provider-specific behavior:

| Aspect | MySQL |
|---|---|
| Parameter placeholder | `@name` |
| Concat | `concat(a, b)` |
| Coalesce | `coalesce` |
| Boolean literal | `1` / `0` (aliases `true` / `false`) |
| Identifier quoting | backticks (`` as `t1` ``) |
| Derived table alias | required |
| TVF alias | required |
| `FULL JOIN` | not supported (right join is) |
| `*ALL` | not supported (MySQL 8.0.31 has `INTERSECT`/`EXCEPT`, but not the `ALL` variants) |
| Text JSON | `json_value`/`json_query`/`json_modify`/`isjson` (over `JSON_EXTRACT`/`JSON_UNQUOTE`/`JSON_SET`/`JSON_VALID`) |
| Session/info functions | `current_user()`, `session_user()`, `schema()`, `database()`, `version()` |
| Arbitrary-value aggregate | `ANY_VALUE(x)` |
| Conditional function | `iif(cond, a, b)` → `if(cond, a, b)` |
| Window percentiles | not supported: `percentile_cont`/`percentile_disc` on a window throw `NotSupportedException` (MySQL has neither the functions nor `WITHIN GROUP`; `PERCENTILE_CONT` is MariaDB-only) |
| Median (analytic) | not supported: `SqlFunctions.MySql.median(v).Over(...)` throws `NotSupportedException("The median function is not supported by MySQL.")` |
| Generic percentile | not supported: `SqlFunctions.MySql.percentile(fraction, v)` throws `NotSupportedException("The percentile function is not supported by MySQL.")` |
| LOB streaming (`ToStream`/`ToTextReader`) | `NotSupportedException` |

MySQL 8.0.31 and later support `INTERSECT`/`EXCEPT`; the dialect rejects the `*ALL` variants with a
`NotSupportedException`, matching the engine.

## Supported features

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-016`](../features/index.md#qcc-016), [`QCC-017`](../features/index.md#qcc-017), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Query functions | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002), [`QFN-003`](../features/index.md#qfn-003), [`QFN-004`](../features/index.md#qfn-004), [`QFN-006`](../features/index.md#qfn-006) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL in queries | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003), [`DCX-004`](../features/index.md#dcx-004) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Routing and sharding | [`DRT-001`](../features/index.md#drt-001), [`DRT-002`](../features/index.md#drt-002), [`DRT-003`](../features/index.md#drt-003) |
| Diagnostics and access policies | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Data writes | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-006`](../features/index.md#dwr-006), [`DWR-007`](../features/index.md#dwr-007), [`DWR-012`](../features/index.md#dwr-012), [`DWR-013`](../features/index.md#dwr-013) |
| Schema and migrations | [`DSC-001`](../features/index.md#dsc-001), [`DSC-002`](../features/index.md#dsc-002), [`DSC-005`](../features/index.md#dsc-005), [`DSC-006`](../features/index.md#dsc-006) |
| Commands and batches | [`DCM-001`](../features/index.md#dcm-001), [`DCM-002`](../features/index.md#dcm-002), [`DCM-003`](../features/index.md#dcm-003), [`DCM-004`](../features/index.md#dcm-004) |
| Transactions and savepoints | [`DSS-001`](../features/index.md#dss-001), [`DSS-002`](../features/index.md#dss-002), [`DSS-003`](../features/index.md#dss-003), [`DSS-004`](../features/index.md#dss-004) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Extension package operators | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Integrations and tools | [`PIN-001`](../features/index.md#pin-001), [`PIN-002`](../features/index.md#pin-002), [`PIN-003`](../features/index.md#pin-003), [`PIN-004`](../features/index.md#pin-004), [`PIN-005`](../features/index.md#pin-005) |

## See also

- [Provider overview](overview.md)
- [MySQL and MariaDB-specific SQL](../guide/provider-specific-sql/mysql.md)
- [MariaDB](mariadb.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.mysql/MySqlDialect.cs`, `src/nextorm.mysql/MySqlDataContext.cs`,
`src/nextorm.mysql/DI/MySqlDataContextOptionsBuilderExtensions.cs`,
`tests/nextorm.mysql.tests/Dialect/MySqlDialectTests.cs`, `tests/nextorm.mysql.tests/SqlGeneration/SqlGenerationTests.cs`.
