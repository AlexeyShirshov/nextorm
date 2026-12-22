# MariaDB provider

> Use `nextorm.mariadb` for MariaDB 10.4+; it reuses the MySQL rendering and adds the `INTERSECT ALL`/`EXCEPT ALL` set-operation variants.

**Prerequisites:** [Provider overview](overview.md) · [MySQL](mysql.md)

## Registering the provider

Two overloads are available on [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder)
(`src/nextorm.mariadb/DI/MariaDbDataContextOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.MariaDb;

var builder = new DataContextBuilder()
    .UseMariaDb("Server=localhost;Port=3306;Database=app;User ID=app;Password=secret");

using var ctx = builder.CreateDataContext();   // IDataContext
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.MariaDb;

using IDataContext ctx = new MariaDbDataContext(
    "Server=localhost;Database=app;User ID=app;Password=secret", new DataContextBuilder());
```

## Overview

[`MariaDbDataContext`](xref:NextORM.MariaDb.MariaDbDataContext) (`src/nextorm.mariadb/MariaDbDataContext.cs`) derives from [`MySqlDataContext`](xref:NextORM.MySql.MySqlDataContext), so it uses
the same `MySqlConnector` driver and the same connection and parameter handling. It returns
[`Instance`](xref:NextORM.MariaDb.MariaDbDialect.Instance) from its `Dialect` property.

[`MariaDbDialect`](xref:NextORM.MariaDb.MariaDbDialect) (`src/nextorm.mariadb/MariaDbDialect.cs`) derives
from [`MySqlDialect`](xref:NextORM.MySql.MySqlDialect). It changes these capabilities:

- MariaDB 10.4 and later support `INTERSECT ALL` and `EXCEPT ALL`, so
  [`SupportsIntersectExceptAll`](xref:NextORM.Core.ISqlDialect.SupportsIntersectExceptAll) is `true`.
- MariaDB 10.3 and later render the window percentiles `percentile_cont` and `percentile_disc` as
  `... within group (order by ...) over (...)`, so
  [`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow) is `true`.
  The same analytic shape backs `SqlFunctions.MySql.median(value).Over(...)`: it renders
  `percentile_cont(0.5) within group (order by value) over (...)`, returns one row per input row, and
  supports a partition-only window. The generic `SqlFunctions.MySql.percentile` has no MariaDB spelling
  and throws `NotSupportedException`.
- `UPDATE ... RETURNING` is enabled only when you explicitly configure server version 13.0 or later
  ([`SupportsUpdateReturning`](xref:NextORM.Core.ISqlDialect.SupportsUpdateReturning)).
- The arbitrary-value aggregate `any_agg` is disabled. MariaDB 10.4–12.x does not provide `ANY_VALUE`.

MariaDB inherits the remaining behavior from MySQL: parameters, quoting, `concat`, `coalesce`, paging,
aggregate names, and the `if(...)` spelling of portable `iif`.

## Server version

The dialect can be pinned to the server version, which gates `UPDATE ... RETURNING` and the bulk
`Returning*` terminals. Configuration is **explicit** — nextorm never probes the live server. Pass the
version with the context constructor's `Version` parameter. Unlike PostgreSQL, an **unset** version does
**not** enable the feature: without an explicit 13.0+ the `Returning()` terminal of an `UPDATE` and a bulk
`Returning*` call reject with `NotSupportedException`. The provider rejects `RETURNING` on single-row inserts and deletes. Bulk `Returning*` is supported on 13.0+ and refused below; the live certification runs on
`mariadb:11.4`, so it covers the refusal arm.

```csharp
// Explicit 13.0+: `UPDATE ... RETURNING` is enabled.
using var ctx = new MariaDbDataContext(
    "Server=localhost;Database=app;...", new DataContextBuilder(), new Version(13, 0));
```

The same explicit version also gates the native functions MariaDB added after 11.4. Each is emitted only at or
above its own minimum; an **unversioned** context (the two-argument constructor) refuses it with
`NotSupportedException` at translation/preparation rather than emitting SQL the server rejects:

| Member | Native form | Minimum |
|---|---|---|
| `SqlFunctions.MySql.months_between(a, b)` | `months_between(...)` | 12.2.1 |
| `SqlFunctions.MySql.to_date(value, format)` | `to_date(...)` | 12.3 |
| `SqlFunctions.MySql.to_number(value, format)` | `to_number(...)` | 12.2 family, enforced 12.2.1 |
| `SqlFunctions.Sql.gen_random_uuid()` | `uuid_v4()` | 11.7 |
| `SqlFunctions.Sql.uuidv7()` | `uuid_v7()` | 11.7 |

These are **function** minima, not a raised provider floor: the package still supports MariaDB 10.4+ and
`add_months`/`to_char`/the rest of the catalogue keep their own availability. The MariaDB-11.4 baseline names
(`add_months`, `to_char`, `nvl`, the JSON family, sequences) are not version-gated.

Unlike PostgreSQL, MariaDB imposes **no** one-version-per-concrete-context-type guard: each context carries
its own dialect instance and capability predicate, so the same concrete context type may be built with
different versions. A strongly typed subclass is still a convenient way to pin one version:

```csharp
public sealed class MariaDb130DataContext : MariaDbDataContext
{
    public MariaDb130DataContext(string connectionString, DataContextBuilder builder)
        : base(connectionString, builder, new Version(13, 0)) { }
}
```

## Set operations

```csharp
ctx.From<ISimpleEntity>().Select(x => x.Id).IntersectAll(ctx.From<ISimpleEntity>().Select(x => x.Id));
ctx.From<ISimpleEntity>().Select(x => x.Id).ExceptAll(ctx.From<ISimpleEntity>().Select(x => x.Id));
```

```sql
select id
 from simple_entity
 intersect all
select id
 from simple_entity
```

## Bulk insert

MariaDB shares the MySQL implementation, so the native path is `MySqlBulkCopy` (a `LOAD DATA LOCAL INFILE`
load) and it needs `AllowLoadLocalInfile=true` on the connection string plus the server variable
`@@GLOBAL.local_infile=1`, read with a read-only preflight. nextorm never enables either one; without them
`Auto` falls back only when the portable path honours the whole request and `Native` refuses by name.

- Identity and duplicates follow MySQL: `KeepIdentity` writes the explicit identity column under a scoped
  `NO_AUTO_VALUE_ON_ZERO` guard, and `IgnoreDuplicates` is `ConflictOption.Ignore` on the native load or
  `INSERT IGNORE` on the portable statement.
- `CheckConstraints=false` is honoured through scoped session controls, snapshotted and restored on the same
  session even when the load fails; `TableLock` and `FireTriggers` stay refused.
- `KeepNulls=false` needs a default-equivalent shape.
- **`Returning*` on the bulk path is version-gated.** MariaDB honours it at an explicitly configured 13.0+
  and refuses it below (unset or older) with a named `NotSupportedException`; single-row insert and delete
  `RETURNING` stay refused at every version, so read keys with `CreateInsertBuilder` there. The live
  certification runs on `mariadb:11.4`, so it exercises the refusal arm; the 13.0+ arm is certified offline
  for the rendered `INSERT ... RETURNING` SQL only.
- `DatabaseName` renders `db.table`; `ServerName` is refused (no rerouting). `Timeout` is one
  whole-invocation budget; an expired budget is a `TimeoutException` and cancellation wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

MariaDB differs from [MySQL](mysql.md) in its set-operation capability, window percentiles,
version-gated `UPDATE ... RETURNING`, and arbitrary-value aggregate.

The following table summarizes those differences and the inherited behavior:

| Aspect | MariaDB |
|---|---|
| Parameter placeholder | `@name` |
| Concat | `concat(a, b)` |
| Coalesce | `coalesce` |
| Identifier quoting | backticks (`` as `t1` ``) |
| Derived table alias | required |
| `*ALL` | supported (MariaDB 10.4+) |
| `UPDATE ... RETURNING` | enabled only with an explicit server version 13.0+ (`SupportsUpdateReturning`); otherwise `NotSupportedException` |
| Server version | configured explicitly via the context `Version` |
| Text JSON | inherited from MySQL (`JSON_EXTRACT`/`JSON_SET`) |
| Session/info functions | inherited from MySQL (`current_user()`, `session_user()`, `schema()`, `database()`, `version()`) |
| Arbitrary-value aggregate | not supported (no `ANY_VALUE` in 10.4–12.x; pending MDEV-10426, targeted for 13.2) |
| Conditional function | inherited from MySQL (`iif(cond, a, b)` → `if(cond, a, b)`) |
| Window percentiles | `percentile_cont`/`percentile_disc` as `... within group (order by x) over (...)` (MariaDB 10.3+); analytic: one row per input row |
| Median (analytic) | `SqlFunctions.MySql.median(v).Over(...)` → `percentile_cont(0.5) within group (order by v) over (...)`: one row per input row; partition-only `OVER` (window `ORDER BY`/frame refused) |
| Generic percentile | not supported: `SqlFunctions.MySql.percentile(fraction, v)` throws `NotSupportedException("The percentile function is not supported by MariaDB.")` |
| Percentile fraction | `double` in `[0, 1]` (not a percentage), validated before rendering; an out-of-range or non-finite value throws `ArgumentOutOfRangeException` |
| Native functions | the `SqlFunctions.MySql` surface inherited from MySQL **minus** `uuid_to_bin`/`bin_to_uuid`, **plus** the MariaDB-only names (extended regexp, `nvl`/`nvl2`, `add_months`/`months_between`, `to_char`/`to_date`/`to_number`, `kdf`, `xxh3`/`xxh32`, `json_detailed`/`json_compact`, sequence access). `months_between`/`to_date`/`to_number` (12.2.1 / 12.3 / 12.2.1) and `xxh3`/`xxh32` (13.1) are version-gated: an unversioned context, or a server below the minimum, refuses them with `NotSupportedException` before any SQL is emitted |
| LOB streaming (`ToStream`/`ToTextReader`) | `NotSupportedException` |

## Supported features

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-015`](../features/index.md#qcc-015), [`QCC-016`](../features/index.md#qcc-016), [`QCC-017`](../features/index.md#qcc-017), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Query functions | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002), [`QFN-003`](../features/index.md#qfn-003), [`QFN-004`](../features/index.md#qfn-004), [`QFN-006`](../features/index.md#qfn-006) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL in queries | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003), [`DCX-004`](../features/index.md#dcx-004) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Routing and sharding | [`DRT-001`](../features/index.md#drt-001), [`DRT-002`](../features/index.md#drt-002), [`DRT-003`](../features/index.md#drt-003) |
| Diagnostics and access policies | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Data writes | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-006`](../features/index.md#dwr-006), [`DWR-007`](../features/index.md#dwr-007), [`DWR-009`](../features/index.md#dwr-009), [`DWR-012`](../features/index.md#dwr-012), [`DWR-013`](../features/index.md#dwr-013) |
| Schema and migrations | [`DSC-001`](../features/index.md#dsc-001), [`DSC-002`](../features/index.md#dsc-002), [`DSC-005`](../features/index.md#dsc-005), [`DSC-006`](../features/index.md#dsc-006) |
| Commands and batches | [`DCM-001`](../features/index.md#dcm-001), [`DCM-002`](../features/index.md#dcm-002), [`DCM-003`](../features/index.md#dcm-003), [`DCM-004`](../features/index.md#dcm-004) |
| Transactions and savepoints | [`DSS-001`](../features/index.md#dss-001), [`DSS-002`](../features/index.md#dss-002), [`DSS-003`](../features/index.md#dss-003), [`DSS-004`](../features/index.md#dss-004) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Extension package operators | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Integrations and tools | [`PIN-001`](../features/index.md#pin-001), [`PIN-002`](../features/index.md#pin-002), [`PIN-003`](../features/index.md#pin-003), [`PIN-004`](../features/index.md#pin-004), [`PIN-005`](../features/index.md#pin-005) |

## See also

- [Provider overview](overview.md)
- [MySQL and MariaDB-specific SQL](../guide/provider-specific-sql/mysql.md)
- [MySQL](mysql.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.mariadb/MariaDbDialect.cs`, `src/nextorm.mariadb/MariaDbDataContext.cs`,
`src/nextorm.mariadb/DI/MariaDbDataContextOptionsBuilderExtensions.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.mariadb.tests/SqlGeneration/SqlGenerationTests.cs`.
