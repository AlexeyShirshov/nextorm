# Comparisons: Nextorm vs Dapper, linq2db and EF Core

Use this section to choose a library based on the query features, database providers, and
change-tracking needs of your application. The table summarizes all four libraries in the
comparison:

| Library | Profile |
|---|---|
| **Nextorm** | Query builder and mapper for reporting and analytic queries. Generates provider-portable SQL and supports explicit writes against an existing schema. |
| **Dapper** | Micro-ORM: hand-written SQL with object mapping; no LINQ and no change tracking. |
| **linq2db** | LINQ-to-SQL ORM with associations, explicit writes, broad provider coverage, and database-first tooling. No automatic change tracking. |
| **Entity Framework Core** | Full ORM with change tracking, relationships, migrations and LINQ. |

The comparison has four parts:

- **[Capabilities](capabilities.md)** — one construct-level matrix: what each library supports and where it
  does not.
- **[Provider features](provider-features.md)** — per-engine API breadth against linq2db.
- **[Benchmarks](benchmarks.md)** — SQLite query scenarios and PostgreSQL batch execution, with links
  to the full BenchmarkDotNet reports.
- **[Feature benchmarks](feature-benchmarks.md)** — per-feature results grouped by query shape. This
  view uses Nextorm's implicit plan cache, excludes explicitly prepared queries, and puts the libraries in
  columns.

## How to read the marks

- **yes** — the library exposes the feature directly through a documented API.
- **partial** — the feature has a named limitation, or it could be implemented but is not.
- **no** — the feature is not supported.

The capability and provider tables use the released linq2db **6.5.1** API and provider source. A
Nextorm cell can note a database-engine restriction without lowering the mark. For Nextorm behavior,
see the [guide](../engine/index.md) and [API reference](../advanced/api-reference.md).

## Scope and fairness

- Capability marks describe the library, not a specific database. Per-provider restrictions are noted inline.
- Benchmark results are a snapshot of the listed workloads and setups. See the
  [benchmarks](benchmarks.md) page for methodology and caveats.
- The tables cover shared and library-specific features. Nextorm supports declared relationships,
  [nested eager loading with `LoadWith`](../relationships/eager-loading.md), and
  [`JoinInto`](../relationships/relationships.md), which joins and groups on every declared key
  component, including composite foreign, principal and junction keys. Writes are explicit and
  don't use change tracking.

## Where Nextorm leads

The following points highlight features to compare for your workload. Check the matrix for shared
features and provider limits:

- **Analytic queries**: PostgreSQL data-modifying CTEs, named window declarations, `TABLESAMPLE`,
  MariaDB temporal tables, and ClickHouse `PREWHERE`, `LIMIT BY`, and `WITH TOTALS`.
- **A complete explicit write surface** with no change tracking: `INSERT`/`UPDATE`/`DELETE`/full `MERGE`,
  bulk insert (`COPY`/`SqlBulkCopy` or chunked `VALUES`), `CREATE TABLE AS SELECT`/temporary tables and
  transactions.
- **More of the type and mapping surface**: native `Range<T>` (and the `[RangeColumns]` pair mapping the
  others lack), arrays and higher-order array functions, row values/tuples, dynamic result schemas,
  captured-collection lookup and an optional mapped entity type.
- **Configurable SQL output**: opt-in identifier quoting, naming conventions and keyword casing,
  overridable per command. linq2db also supports per-query table, schema, database, and server name
  overrides, where the provider permits them.
- **Security and entity access control.** Nextorm supports application-defined authorization for all
  mapped entity types and CRUD operations required by a SQL command, with an independent process-wide
  raw SQL prohibition. linq2db and EF Core provide interceptors and query filters but require custom
  authorization logic; [Dapper](https://github.com/DapperLib/Dapper/blob/main/Readme.md) executes caller-supplied SQL and has no built-in equivalent.
  This is application-level enforcement for Nextorm SQL contexts, not database row-level security or a
  built-in audit log. See [Entity access authorization](../advanced/entity-access.md) and the
  [capability matrix](capabilities.md).
- **Extensibility through query components.** A third party can add a structural operator that
  changes
  generated SQL, such as an added predicate or a reshaped row source. The new operator keeps the
  ordinary
  query's plan cache, parameter binding, and provider independence. It needs no friend access,
  global
  registry, or raw SQL. linq2db and EF Core expose interceptors and function mappings, but no
  structural
  component contract integrated with the plan cache.
- **Zero-config NativeAOT migration.** In the verified surface—all six providers on .NET 11 /
  `linux-x64`—the only consumer change is `PublishAot=true`. No compiled model, precompilation step,
  analyzer/interceptor opt-in, entity or query registration, linker descriptor, or root is needed.
  EF Core requires a compiled model and interceptor-based query precompilation, and does not support
  dynamically composed queries. Dapper requires the `Dapper.AOT` package, `[module: DapperAot]`, an
  `InterceptorsNamespaces` property, and statically known SQL. linq2db does not officially support
  NativeAOT.

  On a 13 GB SQLite reporting app, Nextorm published natively with no source changes (8.2 MB binary,
  0.12 s, 30 MB RSS); EF Core published at 17.3 MB / 0.23 s / 42 MB after two code-generation
  workarounds. NativeAOT supports representative query, write, and raw SQL scenarios across all six providers.
  The EF Core bridge requires JIT. The advantage is migration cost,
  not full AOT feature parity. See the [NativeAOT guide](../infrastructure/05-nativeaot.md).
- **Benchmarked performance**: fastest on every end-to-end scenario, fastest on every prepared feature
  (with the smallest allocations on all but the IN-list), and ahead of regular linq2db and EF Core on
  the warm path (see [Benchmarks](benchmarks.md)).

## Growth points

- **Warm-path performance**: the implicit plan cache still trails Dapper by roughly 1.32–1.75× on the
  4-table join, CTE, recursive CTE and IN-list (inline as well as captured), and its allocations stay
  above the prepared path; closing that gap is ongoing (see [Benchmarks](benchmarks.md)).
- **EF Core integration**: `ToNextOrm` doesn't translate `Select`, `Include`/navigations, `Join`,
  `GroupBy`, `EF.Property`/`EF.Functions`, `AsSplitQuery`, or raw-SQL roots; nested `DbSet` subqueries
  are supported only in bounded forms inside `Where`/ordering selectors. The bridge
  doesn't recognize a ClickHouse EF Core provider. See [EF Core integration](../advanced/integration-efcore.md).
- **Eager loading**: `SingleQuery` can't load a nested graph below a reference or many-to-many
  navigation. See [Eager loading](../relationships/eager-loading.md).
- **Deeper query forms**: `SelectMany`/`GroupJoin` provider forms carry dialect conditions (a
  captured-query collection selector for `SelectMany`; a window-capable dialect for buffered
  `GroupJoin`), `APPLY`/`LATERAL` cannot take a join projection, and in-memory correlation stops
  at depth one.

## Scope and provider limits

- **Provider-gated native types**: native range/multirange, native JSON columns and arrays are not available
  on every provider; the others fall back to the pair/text mappings or reject them.
- **Provider breadth**: fewer providers than linq2db and EF Core (no Oracle, Firebird, DB2, SAP HANA,
  Informix, Sybase or SQL CE).

Nextorm doesn't provide change tracking or a migration runner. It generates
[schema migrations from C# models](../migrations/index.md) offline as goose SQL files with
snapshots, and you review and apply them with goose. Database-first code
generation is available through a separate tool. See [Database-first workflows](capabilities.md#database-first-workflows)
for the supported inputs and generated code. For runtime boundaries, see
[Limitations and out-of-scope features](../advanced/limitations.md).

A correlated `APPLY` extends an existing join chain but stops at eight total sources. The in-memory
provider stops correlated subqueries at depth one, while every SQL provider nests them arbitrarily.
`APPLY`/`LATERAL` itself needs a lateral source: MariaDB 11.4, SQLite, and ClickHouse refuse it before
execution, and the in-memory provider doesn't support it. See the [capabilities](capabilities.md)
matrix for the supported forms.

## Summary

For reading, reporting, and explicit data changes over an existing schema, consider Nextorm when its
supported query features and provider restrictions fit your application. It provides portable SQL
across SQL Server, PostgreSQL, MySQL/MariaDB, SQLite, and ClickHouse, a broad query surface, and
explicit writes without change-tracking overhead. On the shipped scenarios, its benchmark results
are at or above Dapper, EF Core, and linq2db; those measurements use SQLite and do not predict every
workload.

Within the verified NativeAOT surface, Nextorm requires only `PublishAot=true`; EF Core requires a
compiled model and query precompilation, while Dapper requires the `Dapper.AOT` package and an
interceptor opt-in. Dapper remains the lightest option for hand-written SQL with object mapping.
Choose EF Core if your application needs change tracking or ORM-applied migrations. For an existing
schema, compare which providers and database objects each scaffolder can turn into C#.
