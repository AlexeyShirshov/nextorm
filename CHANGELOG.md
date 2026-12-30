# Release notes

## Unreleased

## 1.3.1

Nextorm 1.3.1 adds the embedded PgInline provider and a driver-free
PostgreSQL SQL package, completes the Session API migration begun in
1.3.0, and prepares sharded batches. Packages target .NET 10 and .NET 11.

### Breaking changes

- **The Session API replaces the DataContext API in 1.3.1.** Update provider
  types, builder calls, and repository access, then rebuild dependent
  assemblies. See [Migrate to the Session API](docs/getting-started/06-data-session-migration.md)
  ([#658](https://github.com/AlexeyShirshov/nextorm/issues/658)).

### Added

- **PgInline provider.** Run queries and mutations on embedded PostgreSQL
  in your process with `nextorm.pginline` and `UsePgInline(dataDirectory)`
  — no Npgsql and no external server. The fluent API covers queries and
  terminals, insert/update/delete with `RETURNING`, transactions and
  savepoints (sync and async), and sequential streaming of a single large
  text or `bytea` field through `ToStream()` / `ToTextReader()`. Live
  tests verify the RDBMS Core matrix forms — arrays, ranges and
  multiranges, pgvector/bit/enum values, intervals — against the pinned
  PgInline 0.1.13 engine. This is not full parity with the Npgsql
  provider: `COPY` bulk loading isn't supported (use `Portable` bulk
  insert), unsupported parameter or result types are rejected, and
  ordinary results are buffered. See
  [PgInline provider](docs/connecting-providers/pginline.md)
  ([#461](https://github.com/AlexeyShirshov/nextorm/issues/461),
  [#462](https://github.com/AlexeyShirshov/nextorm/issues/462),
  [#639](https://github.com/AlexeyShirshov/nextorm/issues/639),
  [#640](https://github.com/AlexeyShirshov/nextorm/issues/640),
  [#641](https://github.com/AlexeyShirshov/nextorm/issues/641),
  [#642](https://github.com/AlexeyShirshov/nextorm/issues/642),
  [#643](https://github.com/AlexeyShirshov/nextorm/issues/643),
  [#644](https://github.com/AlexeyShirshov/nextorm/issues/644),
  [#582](https://github.com/AlexeyShirshov/nextorm/issues/582)).
- **Driver-free PostgreSQL SQL package.** `nextorm.postgres.sql` ships the
  PostgreSQL dialect — `PostgresDialect`, the pgvector value types, and the
  range type names — without a driver: the package depends only on
  `nextorm.core`, and `nextorm.postgres` forwards the same types, so
  existing consumers are unchanged. Its planning-only
  `PostgresSqlDataSession` renders parameterized SQL through
  `PrepareSqlQuery(...)` without an ADO.NET command or a connection; pass a
  server version to `UsePostgresSql(builder, version)` to opt into
  version-gated forms. Execution stays with `nextorm.postgres` or a
  standalone engine consumer. See
  [PostgreSQL provider](docs/connecting-providers/postgres.md)
  ([#461](https://github.com/AlexeyShirshov/nextorm/issues/461)).
- **Prepared sharded batches.** Call `AcrossBuckets(variants).Prepare()` to
  prepare one batch declaration and pass different runtime parameter values
  per bucket at execution; each shard connection still receives one
  physical batch. Typed `Insert`, `Update`, `Delete`, `Merge`, and
  `Truncate` steps can be declared without a `MappingVariant` — the batch
  supplies the current bucket before validating the mutation target, while
  unscoped writes whose bucket cannot be resolved stay rejected. See
  [Prepare a batch for repeated execution](docs/guide/25-sql-batch.md#prepare-a-batch-for-repeated-execution)
  and [Run one declaration for several mapping variants](docs/guide/25-sql-batch.md#run-one-declaration-for-several-mapping-variants)
  ([#665](https://github.com/AlexeyShirshov/nextorm/issues/665),
  [#666](https://github.com/AlexeyShirshov/nextorm/issues/666)).
- **ClickHouse typed array joins.** Use `FromArrayJoin(() => ids)` on a
  ClickHouse session to expand a captured array through the `arrayJoin`
  set-returning call as a typed `IArrayJoinRow<T>` source with a single
  `value` column, then filter, order, and project it like any other source.
  See [ClickHouse provider](docs/connecting-providers/clickhouse.md) and
  [Table-valued functions](docs/guide/13-table-valued-functions.md).

### Fixed

- **Transparent-identifier joins over derived sources.** In
  comprehension-syntax `Queryable.Join` queries, member access through the
  compiler-generated join shape (such as `row.Right.Member`) now resolves
  to the correct side by shaped member/slot instead of collapsing both
  sides onto the first same-typed column
  ([#643](https://github.com/AlexeyShirshov/nextorm/issues/643)).
- **Unsigned parameter compared with a bigint column on PostgreSQL.** A
  captured `ulong` compared with a `long` column now renders as an exact
  two-step cast (`text` → `numeric`) instead of a direct cast the server
  rejects; values above `long.MaxValue` simply do not match instead of
  wrapping or failing
  ([#639](https://github.com/AlexeyShirshov/nextorm/issues/639)).
- **PostgreSQL idempotent migrations reject incompatible existing indexes.**
  The generated idempotent `Up` now also requires the default operator
  class and the column collation to match; an existing index with a
  non-default operator class or a different collation raises the conflict
  instead of being silently accepted
  ([#530](https://github.com/AlexeyShirshov/nextorm/issues/530)).

## 1.3.0

Nextorm 1.3.0 unifies SQL batches, adds a provider Session API and async
LINQ terminals, and expands libSQL, OData, and vector search support.
Packages target .NET 10 and .NET 11.

### Breaking changes

- **Variant batches use `BatchBuilder`.** `VariantTemporaryBatch` and
  `DataContext.ExecuteVariantBatch(...)` are removed. Build the steps once
  with `CreateBatchBuilder()`, then call `AcrossBuckets(variants).Execute()`
  for a flat result or `AcrossBuckets(variants).AsAsyncEnumerable()` for
  one result per variant. Pass the `BatchBuilder` to
  `SqlServerVariantVariables.For(...)` if you use SQL Server batch
  variables. See [Run one declaration for several mapping variants](docs/guide/25-sql-batch.md#run-one-declaration-for-several-mapping-variants)
  ([#655](https://github.com/AlexeyShirshov/nextorm/issues/655)).

### Added

- **Provider Session API.** Use session types and registration alongside the
  retained data-context API. Application contexts and repositories expose the
  borrowed session without taking ownership. See
  [Migrate to the Session API](docs/getting-started/06-data-session-migration.md)
  for registration, compatibility, and MongoDB and Valkey usage
  ([#658](https://github.com/AlexeyShirshov/nextorm/issues/658)).
- **Async LINQ terminals.** Import `NextORM.Linq` to use async materializers
  and row terminals on Nextorm `IQueryable<T>` queries. The extensions
  reject foreign query providers. See
  [Async terminals](docs/guide/38-linq-provider.md#async-terminals)
  ([#656](https://github.com/AlexeyShirshov/nextorm/issues/656)).
- **Server-computed insert values.** In `Value(column, expression)`, use a
  supported `SqlFunctions` call that doesn't read the lambda parameter to
  compute the value inside the `INSERT`, including within a batch. For
  example, `SqlFunctions.SqlServer.spid()` renders as `@@SPID`.
  See [Writing values](docs/guide/17-insert-statement.md#writing-values)
  ([#653](https://github.com/AlexeyShirshov/nextorm/issues/653),
  [#654](https://github.com/AlexeyShirshov/nextorm/issues/654)).
- **More SQL batch steps.** Pass parameters to `BatchBuilder.Raw(...)` in
  ordinary and variant batches. On PostgreSQL, use `BatchBuilder.Merge(...)`
  to run a typed upsert in the same batch as the read that follows it.
  See [Raw steps](docs/guide/25-sql-batch.md#raw-steps) and
  [Merge as a batch step](docs/guide/21-merge-statement.md#merge-as-a-batch-step)
  ([#649](https://github.com/AlexeyShirshov/nextorm/issues/649),
  [#652](https://github.com/AlexeyShirshov/nextorm/issues/652)).
- **libSQL migrations, routing, and sharding.** Generate model migrations
  and snapshots in ordinary CLI mode. Use direct connections for topology
  routing and shard fan-out. Replica mode and sharded CLI generation have
  separate restrictions; see the [libSQL provider guide](docs/connecting-providers/libsql.md)
  and [migration provider guide](docs/migrations/providers.md)
  ([#628](https://github.com/AlexeyShirshov/nextorm/issues/628),
  [#629](https://github.com/AlexeyShirshov/nextorm/issues/629)).
- **Valkey and in-memory registration.** Register an existing Valkey
  client with `UseValkey(client, ownsClient)` or select the in-memory
  provider with `UseInMemoryContext()` on `DataContextBuilder`
  ([#630](https://github.com/AlexeyShirshov/nextorm/issues/630)).
- **Vector search on ClickHouse and MariaDB.** Use `VectorSearch` for
  exact and index-eligible approximate search within each provider's
  supported versions, metrics, and query shapes. See
  [Exact and approximate search by provider](docs/guide/36-ai-and-vector-search.md#exact-and-approximate-search-by-provider)
  ([#631](https://github.com/AlexeyShirshov/nextorm/issues/631),
  [#632](https://github.com/AlexeyShirshov/nextorm/issues/632)).
- **OData grouping and in-memory string aggregation.** Use `SelectGroup`
  and `SelectGroupHaving` for supported grouping queries on OData, or
  `string_agg` to concatenate values in an in-memory group. See
  [Grouping and aggregates](docs/guide/05-grouping-and-aggregates.md)
  ([#633](https://github.com/AlexeyShirshov/nextorm/issues/633),
  [#634](https://github.com/AlexeyShirshov/nextorm/issues/634)).

## 1.2.3

Nextorm 1.2.3 adds typed write fan-out over shard buckets: a typed
`UPDATE` and a mixed-bucket insert now run over all or selected
buckets in one call, returning one result per bucket. It also adds
opt-in idempotent migrations and EF-bridge nested subqueries, fixes
Valkey `SelectGroup` materialization and OData filter generation for
string/numeric comparisons, and expands live provider test coverage
(#620–#627). Packages target .NET 10 and .NET 11.

### Added

- **Typed UPDATE fan-out across buckets.** `UpdateBuilder<TEntity>.AcrossBuckets()`
  and `ShardQuery<TEntity>.CreateUpdateBuilder()` return a
  `ShardUpdateBuilder<TEntity>` that runs the defined update once per
  bucket and returns the affected-row counts in bucket order
  (`Buckets` lists the covered buckets; `ToSql()` renders the
  per-bucket statements without executing them). Buckets that share a
  physical shard run sequentially on that shard's connection; different
  shards run in parallel up to the limit. There is no cross-shard
  atomicity. See [Update rows across buckets](docs/guide/35-sharding-and-horizontal-partitioning.md#update-rows-across-buckets)
  ([#637](https://github.com/AlexeyShirshov/nextorm/issues/637)).
- **Mixed-bucket insert in one call.** `InsertBuilder<TEntity>.ValuesAcrossBuckets(rows)`
  groups the rows by bucket itself, and `InsertAcrossBuckets(...)` /
  `InsertAcrossBucketsAsync(...)` execute one `INSERT` per bucket and
  return the total number of inserted rows. See
  [Insert statement](docs/guide/17-insert-statement.md#sharded-entities)
  ([#638](https://github.com/AlexeyShirshov/nextorm/issues/638)).

- **Idempotent migrations (opt-in).** PostgreSQL generation can now
  emit repeat-safe SQL: `GenerateIdempotent` guards nullable-column
  additions against the catalog, `GenerateIdempotentWithIndex` (with
  the new `PostgresMigrationIndex`) does the same for one simple
  index, including a guarded Down for an index-only migration; on
  MariaDB, `Idempotent = true` supports one restricted initial shape
  (a single unqualified table with one `int` primary key). Everything
  outside these slices is refused at generation time instead of
  emitting unguarded SQL. See
  [Repeat-safe nullable column additions on PostgreSQL (opt-in)](docs/migrations/model-migrations.md#repeat-safe-nullable-column-additions-on-postgresql-opt-in)
  ([#530](https://github.com/AlexeyShirshov/nextorm/issues/530)).
- **EF bridge nested subqueries.** `ToNextOrm` now translates nested
  `DbSet` queries inside `Where` predicates and ordering keys —
  `EXISTS`/`IN` subqueries, correlated scalar and aggregate terminals,
  and captured-collection `Contains` (including nullable and negated
  forms) — instead of refusing them; shapes outside the supported set
  still fail closed with a reasoned `NotSupportedException`. See
  [Nested `DbSet` queries in predicates and ordering](docs/advanced/integration-efcore.md#nested-dbset-queries-in-predicates-and-ordering)
  ([#572](https://github.com/AlexeyShirshov/nextorm/issues/572)).

### Fixed

- **Valkey `SelectGroup` with a Convert grouping key.** Grouping keys
  wrapped in an object `Convert` are unwrapped before aggregation, and
  `FT.AGGREGATE` plain-field outputs are resolved by storage path, so
  group-key materialization no longer fails
  ([#645](https://github.com/AlexeyShirshov/nextorm/issues/645),
  [#646](https://github.com/AlexeyShirshov/nextorm/issues/646)).
- **OData filter generation for string/numeric comparisons.** `$filter`
  generation now renders the correct comparisons over string and
  numeric columns ([#627](https://github.com/AlexeyShirshov/nextorm/issues/627)).

## 1.2.2

Nextorm 1.2.2 is a maintenance release. It fixes MERGE expression
inserts under active target query filters on PostgreSQL: an
enforceable `WhenNotMatched().ThenInsert(...)` projection is now
allowed instead of being rejected, while unsupported projections
stay refused fail-closed. Packages target .NET 10 and .NET 11.

### Fixed

- **MERGE `ThenInsert` under active target filters.** When every
  column an active predicate filter reads is assigned by every
  INSERT branch as a direct same-name source read, the written
  value equals the source value the pre-execution filter validation
  already checked, so the insert proceeds with the filter kept on
  matching. Every other expression-insert shape under an active
  filter stays refused without writing rows; use `IgnoreFilters()`
  to opt out explicitly. See
  [Query filters](docs/advanced/query-filters.md)
  ([#589](https://github.com/AlexeyShirshov/nextorm/issues/589)).

## 1.2.1

Nextorm 1.2.1 is a maintenance release. It fixes schema handling for
PostgreSQL table mappings, adds explicit rename hints for
data-preserving schema migrations, and continues the Native AOT work
on correlated queries and `JoinInto` pair commands. Packages target
.NET 10 and .NET 11.

### Fixed

- **PostgreSQL honors `TableAttribute.Schema`.** A schema declared with
  `[Table("documents", Schema = "reporting")]` is now rendered in
  generated PostgreSQL queries on both the reflection and
  source-generated metadata paths
  ([#576](https://github.com/AlexeyShirshov/nextorm/issues/576)).
- **PostgreSQL `DELETE` keeps the mapped schema.** An explicitly
  configured or mapped schema is preserved on the delete target
  instead of being dropped, so a delete cannot silently address an
  unqualified shadow table
  ([#578](https://github.com/AlexeyShirshov/nextorm/issues/578)).

### Added

- **Explicit renames in schema migrations.** `RenameFromAttribute`
  marks the previous physical name on a mapped property or entity, so
  an ordinary migration emits a native column or table rename and
  preserves existing data instead of a drop/add pair. Supported by
  the PostgreSQL, SQLite, SQL Server, MySQL/MariaDB and ClickHouse
  migration generators; see
  [Renaming objects](docs/migrations/model-migrations.md)
  ([#531](https://github.com/AlexeyShirshov/nextorm/issues/531)).

### Improved

- **Native AOT coverage for correlated queries and `JoinInto`.**
  Dynamic-code warning sites on the correlated-query and navigation
  paths are reduced from 20 to 10 per profile, and on the `JoinInto`
  pair-command and many-to-many paths from 24 to 4; a small number of
  sites on these paths remain
  ([#560](https://github.com/AlexeyShirshov/nextorm/issues/560),
  [#561](https://github.com/AlexeyShirshov/nextorm/issues/561)).

## 1.2.0

Nextorm 1.2.0 adds offline schema migrations from C# models (the
`nextorm.migrations.design` package and the `nextorm-migrate` tool), a
LINQPad driver for all six relational providers, native `MaxBy`/`MinBy`,
keyed set operations, positional `ROW_NUMBER` indexing, repositories as
native `IQueryable<T>` sources, and startup entity-metadata configuration.
It also renames the `nextorm.web` package to `nextorm.odata` and removes
the legacy extreme-row API. Packages target .NET 10 and .NET 11; the
LINQPad driver targets `net10.0-windows` and `net11.0-windows`.

### Changed

- **Package `nextorm.web` renamed to `nextorm.odata` (breaking).** Replace
  the `nextorm.web` PackageReference with `nextorm.odata`; the `UseOData`
  API is unchanged. The OData `$metadata` generator now ships as the
  separate `nextorm.edm` package (`EdmModelBuilder`,
  `EdmMetadataGenerator`)
  ([#470](https://github.com/AlexeyShirshov/nextorm/issues/470)).
- **Repositories are native `IQueryable<T>` sources (breaking).**
  `IRepository<TEntity>` now extends `IQueryable<TEntity>`, so LINQ
  operators run directly on a repository. The sync starter extensions on
  repositories are removed; query the repository directly with LINQ
  operators and create DML builders from it with `MakeInsert()` /
  `MakeUpdate()` / `MakeDelete()`. See
  [Repositories](docs/guide/37-repositories.md)
  ([#521](https://github.com/AlexeyShirshov/nextorm/issues/521)).
- **Legacy extreme-row API removed (breaking).** `SelectWhereMaxOld` and
  `SelectWhereMinOld`, the `ExtremeRowDescription`,
  `ExtremeRowRenderColumn` and `ExtremeRowRenderRequest` records,
  `IExtremeRowRenderer`, and the `ISqlDialect.ExtremeRowRenderer` /
  `SupportsSelectWhereMinMax` members (including provider overrides) are
  removed. Use the native `MaxBy`/`MinBy` operators added below
  ([#509](https://github.com/AlexeyShirshov/nextorm/issues/509)).
- **Preparation starters removed (breaking).** `PrepareOptions.Streaming`
  and the `Prepare(PrepareOptions)` overloads are removed; call
  `PrepareBuffered()` or `PrepareStreaming()` instead.
- **`PostgresFunctions.crc32` and `crc32c` removed (breaking).**
  PostgreSQL has no `crc32`/`crc32c` functions, so these helpers were
  incorrect and are gone.
- **`nextorm-migrate --check` renamed to `--dry-run` (breaking).** The
  migrations tool now evaluates pending changes with `--dry-run`
  ([#527](https://github.com/AlexeyShirshov/nextorm/issues/527)).

### Added

- **Offline schema migrations from C# models.** The new
  `nextorm.migrations.design` package discovers annotated models
  (`MigrationModels.Discover`, `MigrationModels.InitializeFromMetadata`)
  and design-time factories (`IMigrationDesignTimeFactory`), and the new
  `nextorm.migrations.tool` package provides the `nextorm-migrate` CLI
  with `--dry-run`, `--snapshot-only` for manual migrations and
  existing-database baselines, and sharded bucket generation. See
  [Schema migrations from C# models](docs/migrations/index.md)
  ([#423](https://github.com/AlexeyShirshov/nextorm/issues/423),
  [#526](https://github.com/AlexeyShirshov/nextorm/issues/526),
  [#528](https://github.com/AlexeyShirshov/nextorm/issues/528),
  [#529](https://github.com/AlexeyShirshov/nextorm/issues/529),
  [#532](https://github.com/AlexeyShirshov/nextorm/issues/532)).
- **LINQPad driver for all relational providers.** `Nextorm.LINQPad`
  offers dynamic and static modes for SQLite, PostgreSQL, SQL Server,
  MySQL, MariaDB and ClickHouse. See
  [Explore Nextorm in LINQPad](docs/advanced/linqpad-driver.md)
  ([#463](https://github.com/AlexeyShirshov/nextorm/issues/463),
  [#570](https://github.com/AlexeyShirshov/nextorm/issues/570)).
- **Native `MaxBy`/`MinBy` extremum by key.** `MaxBy`/`MinBy` on
  `EntityBuilder<T>` and `QueryCommand<TResult>`, mapped by the native
  LINQ provider (`MaxByOrDefault`/`MinByOrDefault`)
  ([#509](https://github.com/AlexeyShirshov/nextorm/issues/509)).
- **Keyed set operations.** `ExceptBy`, `UnionBy` and `IntersectBy` on
  builders and query commands, with matching LINQ provider operators
  ([#510](https://github.com/AlexeyShirshov/nextorm/issues/510)).
- **Positional numbering over queries.** `Index()` yields `IndexedRow<T>`
  rows numbered with `ROW_NUMBER`; `SelectIndexed` and `WhereIndexed`
  expose the same numbering in projections and predicates
  ([#511](https://github.com/AlexeyShirshov/nextorm/issues/511)).
- **Startup entity-metadata configuration.**
  `EntityMetadataStartup.Register(...)` and
  `EntityMetadataStartup.Register<TEntity>(...)` configure metadata (with
  `EntityMetadataCandidateBuilder`) process-wide before the first context
  caches it; `EntityMetadataModels.Discover`/`Initialize` initialize
  metadata from assemblies or explicit model types
  ([#520](https://github.com/AlexeyShirshov/nextorm/issues/520),
  [#528](https://github.com/AlexeyShirshov/nextorm/issues/528)).
- **Insert/merge from `IQueryable` sources.** `InsertBuilder.Values`
  accepts an `IQueryable<TSource>` source and `MergeBuilder.Using`
  accepts an `IQueryable<TEntity>` source
  ([#521](https://github.com/AlexeyShirshov/nextorm/issues/521)).

### Fixed

- **Native AOT residual warnings resolved.** The packages no longer emit
  the residual trim/dynamic-code warnings on the covered paths:
  PostgreSQL single- and multi-range materialization, range accessors,
  junction link metadata, mapper selection conversion, and aggregate
  terminals ([#454](https://github.com/AlexeyShirshov/nextorm/issues/454)).

[Changes since 1.1.6](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.6...v1.2.0)

## 1.1.6

Nextorm 1.1.6 adds a native LINQ provider, prepared fan-out of
`AcrossBuckets()` queries, engine `OfType`/`Cast` type selection, per-query
ordinal string ordering, SQLite ordinal search translation, and declared
column `DEFAULT` expressions in the mapping contract. Packages target
.NET 10 and .NET 11.

### Changed

- **`SqlServerFunctions.current_timezone_id()` now returns `string?`
  (breaking).** T-SQL `CURRENT_TIMEZONE_ID()` returns the time zone name, so
  the helper is no longer declared `int?`; update code that reads it as an
  integer ([#503](https://github.com/AlexeyShirshov/nextorm/issues/503)).

### Added

- **Native LINQ provider.** Call `AsQueryable()` on a mapped builder and query
  through standard `Queryable` operators: `Where`, `Select`, `Distinct`,
  `OrderBy`/`ThenBy` (both directions), `Skip`/`Take` (including `Range`),
  `Count`/`LongCount`, `First`/`Single` and ordered `Last`/`ElementAt`
  families, joins and grouping (`GroupJoin`, `SelectMany`, `DefaultIfEmpty`),
  and `CountBy`/`DistinctBy`. Enumeration executes a NextORM query command;
  unsupported shapes are refused instead of falling back to LINQ to Objects.
  `LoadWith` relations and direct collection slots are honored through the
  provider. See [Project through `IQueryable`](docs/guide/02-projections.md)
  ([#20](https://github.com/AlexeyShirshov/nextorm/issues/20),
  [#515](https://github.com/AlexeyShirshov/nextorm/issues/515)).
- **Prepared `AcrossBuckets` fan-out.** `PrepareBuffered()` freezes the query
  shape and the ordered bucket set; execute the handle through any context
  with a compatible provider and equivalent mapping. `ToArray`, `Any`,
  `Count`, `First`/`Single`, and `AsAsyncEnumerable` run per bucket, in sync
  and async forms. See
  [Prepare the fan-out once and reuse it](docs/guide/35-sharding-and-horizontal-partitioning.md)
  ([#513](https://github.com/AlexeyShirshov/nextorm/issues/513)).
- **`OfType`/`Cast` type selection on the engine.** `OfType<TResult>()` and
  `Cast<TResult>()` on builders and `QueryCommand<TResult>` (with native LINQ
  `Queryable.OfType`/`Queryable.Cast` mapping onto them) reinterpret the
  statically declared element type: same-type and widening selections execute
  through the source query, `OfType` keeps exactly the non-NULL assignable
  elements, and `Cast` keeps NULLs for targets that accept them. Narrowing to
  a derived type is refused because the mapping carries no
  discriminator metadata. See
  [Select with `OfType`/`Cast`](docs/guide/32-inheritance-and-derived-entities.md)
  ([#514](https://github.com/AlexeyShirshov/nextorm/issues/514)).
- **Per-query ordinal string comparison for ordering.**
  `OrderBy`/`ThenBy` (and descending/index/window forms) accept
  `SortComparison.Ordinal` or `SortComparison.OrdinalIgnoreCase` per key,
  independent of the column collation; providers without ordinal support
  refuse an explicit comparison instead of ignoring it. See
  [String comparison for ordering keys](docs/guide/06-sorting-and-paging.md)
  ([#500](https://github.com/AlexeyShirshov/nextorm/issues/500)).
- **SQLite ordinal search translation.** Case-sensitive ordinal
  `Contains`/`StartsWith`/`EndsWith` with `StringComparison.Ordinal` now
  translate through `instr`/`substr` instead of being rejected, and stay
  case-sensitive with `%`, `_`, and `\` treated literally. See
  [String functions](docs/scalar-functions/01-string-functions.md)
  ([#499](https://github.com/AlexeyShirshov/nextorm/issues/499)).
- **Declared column `DEFAULT` expressions in mapping metadata.**
  `[ColumnDefault("...")]` or fluent `.ColumnDefault("...")` records the
  declared SQL default as `IPropertyMetadata.DefaultExpression` (`null` when
  undeclared, so explicit `DEFAULT NULL` stays distinguishable). Nextorm
  generates no DDL and insert behavior is unchanged. See
  [Insert statement](docs/guide/17-insert-statement.md)
  ([#516](https://github.com/AlexeyShirshov/nextorm/issues/516)).

### Fixed

- **`Except` over bound untyped queries with `@in` in an operand.** The right
  operand now renders against its own registry, so a `Where` with an `@in`
  subquery no longer fails with a null reference
  ([#498](https://github.com/AlexeyShirshov/nextorm/issues/498)).
- **Correlated `CrossJoin` re-preparation on a used context (SQLite).**
  Re-preparing a correlated `CrossJoin` over `json_each` on an already-used
  context no longer fails
  ([#501](https://github.com/AlexeyShirshov/nextorm/issues/501)).
- **PostgreSQL bare single-column APPLY projections are refused at SQL build**
  instead of rendering invalid SQL for an unbindable projection
  ([#504](https://github.com/AlexeyShirshov/nextorm/issues/504)).
- **Nested captured members in `SelectGroup` keys are refused at
  preparation** in the extensions package, instead of failing at execution
  with an unbound parameter
  ([#505](https://github.com/AlexeyShirshov/nextorm/issues/505)).
- **Captured delegate invocation in projections is refused at preparation**,
  instead of binding an unbound parameter
  ([#506](https://github.com/AlexeyShirshov/nextorm/issues/506)).
- **Row-dependent `DateTime` constructors in projections now translate**
  instead of rendering invalid SQL
  ([#507](https://github.com/AlexeyShirshov/nextorm/issues/507)).
- **ARRAY JOIN form on File/Web providers is refused at execution** instead
  of silently executing without expansion
  ([#512](https://github.com/AlexeyShirshov/nextorm/issues/512)).

[Changes since 1.1.5](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.5...v1.1.6)

## 1.1.5

Nextorm 1.1.5 replaces interceptor-based entity access authorization with
builder-registered access policies, adds set operations on query builders
(including untyped sources), and fixes nested `@in` translation, `BindEntity`
composition, and dynamic-columns predicates. Packages target .NET 10 and .NET 11.

### Changed

- **Entity access policies replace interceptors (breaking).** `IEntityAccessInterceptor`
  is removed. Implement `IEntityAccessPolicy` and register it with
  `DataContextBuilder.AddEntityAccessPolicy(...)` (including DI-keyed policies);
  policies are read-only for the context's lifetime. Opaque/raw SQL provenance is
  governed by the process-wide raw SQL policy. See
  [Entity access authorization](docs/advanced/entity-access.md)
  ([#469](https://github.com/AlexeyShirshov/nextorm/issues/469)).

### Added

- **Set operations on builders.** `Union`, `UnionAll`, `Intersect`,
  `IntersectAll`, `Except`, and `ExceptAll` are available directly on
  `EntityBuilder<T>` with a builder or command right operand, including untyped
  `From("t")` sources. See [Set operations](docs/guide/08-set-operations.md)
  ([#494](https://github.com/AlexeyShirshov/nextorm/issues/494)).

### Fixed

- **Nested `@in` subqueries no longer overflow the stack.** An `@in` inside another
  `@in` subquery's `WHERE` now registers against the root query registry and
  renders as nested `IN (SELECT ... WHERE x IN (SELECT ...))`
  ([#491](https://github.com/AlexeyShirshov/nextorm/issues/491)).
- **`BindEntity` after composition.** Predicates, sorting, grouping, paging,
  filter scope, and source modifiers written over an untyped source are carried
  onto the bound builder instead of being rejected; captured `TableAlias` column
  names are evaluated. See [Raw SQL](docs/guide/14-raw-sql.md)
  ([#492](https://github.com/AlexeyShirshov/nextorm/issues/492)).
- **Dynamic-columns store in `Where`.** The store indexer renders as the named
  column; `Count` and `ContainsKey` translate for bound sources from the declared
  available columns. See [Dynamic columns](docs/guide/29-dynamic-columns.md)
  ([#493](https://github.com/AlexeyShirshov/nextorm/issues/493)).
- Hardened the parameter-refresh fallback and raw table-name handling, and
  preserved empty qualifier parts when quoting multi-part table names.

## 1.1.4

Nextorm 1.1.4 adds the Valkey provider, packages the File and Web providers,
adds SQL Server spatial support, and introduces process-wide raw SQL
restrictions and entity access authorization. Packages target .NET 10 and .NET 11.

### Added

- **Valkey provider.** Use `nextorm.valkey` to query indexed documents,
  run full-text predicates, and perform vector search
  ([#310](https://github.com/AlexeyShirshov/nextorm/issues/310)).
- **File and OData provider packages.** Configure CSV/XLSX with `UseCsv` or
  `UseXlsx` via `nextorm.file` ([#50](https://github.com/AlexeyShirshov/nextorm/issues/50))
  and OData v4 with `UseOData` via `nextorm.web`
  ([#51](https://github.com/AlexeyShirshov/nextorm/issues/51)), including
  OData read batches and per-query POST requests. Both providers use the
  standard `DataContext`, `From<T>()`, and `QueryCommand<T>` APIs.
- **Entity access authorization and raw SQL prohibition.** Call
  `DataContext.ConfigureRawSqlPolicy(disallowRawSql: true)` at startup to
  prohibit raw SQL process-wide, and implement `IEntityAccessInterceptor` to
  authorize `(entityType, operation)` pairs before SQL execution. See
  [Entity access authorization](docs/advanced/entity-access.md) and
  [Disable raw SQL execution](docs/guide/14-raw-sql.md#disable-raw-sql-execution)
  ([#451](https://github.com/AlexeyShirshov/nextorm/issues/451)).
- **SQL Server spatial support.** Added SQL Server spatial type support and
  preserved scalar `NULL` semantics
  ([#446](https://github.com/AlexeyShirshov/nextorm/issues/446)).
- **Global query filter values on insert.** Insert operations can now populate
  entity values from global query filters.

### Fixed

- Preserved the fast raw-shape preparation cache path for named sources and
  enforced `TimeOnly` projection refusals on compiled scalar `First`/`Single`
  paths.

## 1.1.3

Nextorm 1.1.3 adds libSQL and MongoDB providers, read-only queries over local
files and OData services, and more ways to reuse rows inserted into PostgreSQL.
Packages target .NET 10 and .NET 11.

### Added

- **libSQL.** Use `nextorm.libsql` and `UseLibSql` to run SQL against a remote
  libSQL server or work with a local replica. Call `Sync` to download changes
  and `Push` to upload committed changes. See [Connect to libSQL](docs/connecting-providers/libsql.md)
  ([#429](https://github.com/AlexeyShirshov/nextorm/issues/429)).
- **MongoDB.** Use `nextorm.mongodb` and `UseMongoDB` with an `IMongoDatabase`
  to query, insert, update, and delete documents in a mapped collection.
  See [MongoDB operations and limits](docs/connecting-providers/mongodb.md)
  ([#411](https://github.com/AlexeyShirshov/nextorm/issues/411)).
- **Local CSV and Excel queries.** Use `FileContext` to filter, sort, and stream
  typed rows from a UTF-8 CSV file or a named `.xlsx` worksheet. See
  [Query a local CSV or Excel file](docs/connecting-providers/file.md)
  ([#50](https://github.com/AlexeyShirshov/nextorm/issues/50)).
- **OData v4 queries.** Use `WebContext` to read mapped entity sets and send
  filters, projections, paging, navigation expansions, and search to the
  service. See [Query an OData service](docs/connecting-providers/odata.md)
  ([#51](https://github.com/AlexeyShirshov/nextorm/issues/51)).
- **PostgreSQL insert conflict handling.** Call `OnConflictDoNothing()` on
  `InsertBuilder` with a `VALUES` or `SELECT` source. `Returning()` yields
  only inserted rows, which you can pass to dependent operations through a
  data-modifying CTE. See [Skip conflicting rows on PostgreSQL](docs/guide/17-insert-statement.md#skip-conflicting-rows-on-postgresql)
  ([#445](https://github.com/AlexeyShirshov/nextorm/issues/445)).
- **PostgreSQL bulk insert composition.** Use a bulk insert with `Returning()`
  in a data-modifying CTE to feed a dependent insert in the same statement.
  See [Use returned rows in dependent PostgreSQL inserts](docs/guide/22-bulk-insert.md#use-returned-rows-in-dependent-postgresql-inserts).

[Changes since 1.1.2](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.2...v1.1.3)

## 1.1.2

Nextorm 1.1.2 adds SQL batches across mapping variants, typed SQL Server
batch objects, and telemetry for query preparation and SQL batches.
Packages target .NET 10 and .NET 11.

### Added

- **SQL batches across mapping variants.** Use `ExecuteVariantBatch` to declare a
  batch once for multiple `MappingVariant` values. Variants on the same
  connection share one physical batch; groups on different connections can run
  in parallel. Nextorm preserves statement order within each variant and returns
  result sets in the supplied variant order. Managed temporary objects are scoped
  to each variant where the provider supports them. See [mapping variants in SQL batches](docs/guide/25-sql-batch.md#mapping-variants-and-connections)
  ([#434](https://github.com/AlexeyShirshov/nextorm/issues/434)).
- **Selected shard buckets.** Pass a list of bucket IDs to `AcrossBuckets` to
  query only those buckets and receive results in the supplied order. See
  [Read selected buckets](docs/guide/35-sharding-and-horizontal-partitioning.md#read-selected-buckets-or-run-a-manual-variant-batch).
- **Typed SQL Server batch objects.** Use `DeclareTableVariable<T>` for a table
  variable or `CreateTempTable<T>` for an empty local temporary table. Both derive
  their columns from the entity mapping and accept batch-local column settings.
  Use `InsertInto(...).FromProcedure(...)` to capture stored procedure results
  with bound input parameters and read them with `batch.From(...)` in the same
  batch. See [table variables](docs/guide/25-sql-batch.md#use-a-typed-sql-server-table-variable)
  and [temporary tables](docs/guide/25-sql-batch.md#read-procedure-results-through-a-typed-temporary-table)
  ([#425](https://github.com/AlexeyShirshov/nextorm/issues/425), [#442](https://github.com/AlexeyShirshov/nextorm/issues/442)).
- **Query and batch telemetry.** Register `IQueryPreparationInterceptor` to
  collect preparation and plan-cache metrics. Subscribe to the `NextORM`
  activity source to trace query preparation, SQL rendering, and batch
  preparation and execution. The batch execution span measures the driver call
  through reader acquisition; it excludes result enumeration and row
  materialization. See [Telemetry](docs/infrastructure/06-telemetry.md)
  ([#432](https://github.com/AlexeyShirshov/nextorm/issues/432)).
- **Repository joins.** Typed `JoinAlias` joins can take an `IRepository<T>`
  as their source.

### Fixed

- PostgreSQL variant batches support both direct and derived reads of deferred
  `AsTempTable()` sources and the documented ordered reads after an
  `UPDATE … FROM … RETURNING` CTE. See the [PostgreSQL batch examples](docs/guide/25-sql-batch.md#read-a-deferred-postgresql-table-in-a-variant-batch)
  ([#437](https://github.com/AlexeyShirshov/nextorm/issues/437), [#438](https://github.com/AlexeyShirshov/nextorm/issues/438), [#439](https://github.com/AlexeyShirshov/nextorm/issues/439), [#440](https://github.com/AlexeyShirshov/nextorm/issues/440), [#441](https://github.com/AlexeyShirshov/nextorm/issues/441)).
- Correlated conditional projections in PostgreSQL variant batches no longer
  throw `ArgumentException` during SQL generation
  ([#436](https://github.com/AlexeyShirshov/nextorm/issues/436)).

[Changes since 1.1.1](https://github.com/AlexeyShirshov/nextorm/compare/v1.1.1...v1.1.2)

## 1.1.0

This release adds reuse for explicit SQL batches, expands PostgreSQL and SQLite support,
and adds SQL Server change capture. Packages target .NET 10 and .NET 11.

### Breaking changes

- Replace `Prepare()` with `PrepareBuffered()` for list and scalar terminals, or
  `PrepareStreaming()` for enumeration. Remove `PrepareOptions.Streaming` and use the
  corresponding prepared-command interface. See [plan cache and reuse](docs/engine/03-plan-cache-and-reuse.md).
- Replace `From<T>().WithVariant(variant)` with `From<T>(variant)` and pass the variant to
  `CreateMergeBuilder<T>(variant)` instead of calling `WithVariant` on the merge builder.
  See [runtime mapping variants](docs/guide/33-runtime-mapping-variant.md).
- For SQL queries that use `SelectWhereMinOld` or `SelectWhereMaxOld`, install `nextorm.extensions`
  and switch to `SelectWhereMin` or `SelectWhereMax`. The replacements don't support the
  in-memory provider. The old dialect hooks are also removed. See the
  [migration notes in Extensions package](docs/advanced/extensions-package.md#migrate-from-the-built-in-operators).
- PostgreSQL `crc32` and `crc32c` return `long?` instead of `int?` to preserve the full checksum
  range. Recompile callers and update typed projections. These functions require an explicitly
  configured PostgreSQL 18 or later. See [PostgreSQL checksums](docs/scalar-functions/01-string-functions.md#postgresql-checksums).

### Added

- PostgreSQL adds version-gated SQL features for 18 and 19, including PostgreSQL 18 row images
  in `RETURNING` and PostgreSQL 19 native JSON `COPY`. Table-valued functions gain named
  starters such as `FromUnnest`, plus `WithOrdinality`; queries can read array elements by
  one to six indices. See the [PostgreSQL provider guide](docs/connecting-providers/postgres.md)
  and [table-valued functions guide](docs/guide/13-table-valued-functions.md).
- SQLite and PostgreSQL can create empty temporary tables with a primary key and create
  temporary views from queries. Use `AsTempView()` to create and read a view in the same batch.
  SQLite also supports correlated table-valued functions in `CROSS JOIN`.
  See [temporary tables and views](docs/guide/20-create-table-as.md).
- SQL Server supports `OUTPUT INTO` for joined `UPDATE` and `DELETE`, and for standalone
  `MERGE`. A batch can capture changes into an existing table and then query that table.
  See the [SQL batch guide](docs/guide/25-sql-batch.md#read-an-existing-table-after-output-into).
- `BatchBuilder.Insert` and `Query` accept inline lambdas. `ExecuteSql` runs parameterless
  raw SQL when you don't need a result. `IRepository<T>` exposes more query starters and
  aggregate operations. See [SQL batches](docs/guide/25-sql-batch.md),
  [raw SQL](docs/guide/14-raw-sql.md), and [repositories](docs/guide/37-repositories.md).

### Changed

- Compatible implicit query plans can be shared across independent contexts. Repeated explicit
  batches reuse eligible SQL step templates and compatible executable commands on the same
  connection. Each execution binds fresh values and still runs every step.
- **Sharding:** Query plans, mapping metadata, and row materializers are cached separately for
  each bucket's mapping variant. In this release, `AcrossBuckets()` also batches eligible list
  and array reads per shard on supported providers while returning separate results for each bucket.
  See [how the cache is scoped by bucket](docs/guide/35-sharding-and-horizontal-partitioning.md#cache-identity-and-rebalancing)
  and [how reads are batched by shard](docs/guide/35-sharding-and-horizontal-partitioning.md#execution-and-parallelism).
- ClickHouse integration tests now verify reads through `remote`, `cluster`, `file`, and `s3`.
  See the [tested table-function scenarios](docs/guide/provider-specific-sql/clickhouse.md#table-functions).

### Fixed

- A computed name passed to `TableAlias.GetColumn` no longer reuses a cached plan for the
  previous column ([#424](https://github.com/AlexeyShirshov/nextorm/issues/424)).

[Changes since 1.0.11](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.11...v1.1)

## 1.0.11 — 2026-11-22

This release adds a provider-neutral repository API, source-generated interface entities,
and mutable struct projections. The packages still target .NET 10 and .NET 11.

- **Repository API:** `RepositoryContext` (renamed from `DbContext`) exposes typed repositories
  (`Repository<T>()`) with `From`/`Join`, `Where`/`OrderBy`/`Limit`, `ToList`/`Count` and their
  async twins, plus bounded query `DELETE`. See the [repositories guide](docs/guide/37-repositories.md).
- **Interface entities:** interface-shaped query results can be materialized through source
  generation instead of hand-written POCO classes.
- **Struct projections:** mutable struct and readonly struct/record struct projections are
  supported in SQL queries with zero-allocation materialization.
- **Docs:** a dedicated [repositories guide](docs/guide/37-repositories.md) and expanded
  live database integration coverage.

[Changes since 1.0.10.2](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.10.2...v1.0.11)

## 1.0.10.2 — 2026-11-19

### Fixed

- NativeAOT query preparation no longer fails when Nextorm builds an implicit whole-entity
  projection for a mapped property whose expression metadata isn't available at runtime.
  Existing queries don't need changes. Regression coverage includes scalar and entity forms of
  `FirstOrDefault` and `SingleOrDefault`, as well as `Any`.

[Changes since 1.0.10.1](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.10.1...v1.0.10.2)

## 1.0.10

This release adds vector search, runtime mapping and data routing, and extends the verified
NativeAOT surface. The packages still target .NET 10 and .NET 11.

- **Breaking for low-level query extensions:** `OuterRefMarker<T>` and
  `ReplaceConstantsExpressionVisitor.GetOuterRefMarkerCI(Type)` are removed. If you constructed
  outer references manually, use `OuterReference.Create` and recompile. Fluent queries are
  unchanged. See [how to reference a value from an enclosing query](docs/advanced/extensibility.md#reference-a-value-from-an-enclosing-query).
- **Vector search:** Use `VectorSearch` for exact or approximate nearest-neighbor queries on
  PostgreSQL and SQL Server 2025+. PostgreSQL also supports the pgvector `vector`, `halfvec`,
  `sparsevec`, and `bit` types and their arrays. `Vector` compares coordinates by value, not
  object identity. Check the server and index requirements in the
  [vector search guide](docs/guide/36-ai-and-vector-search.md).
- **Mapping and routing:** A [mapping variant](docs/guide/33-runtime-mapping-variant.md) selects a physical
  mapping for an entity. [Data routing](docs/guide/34-routing-data-to-topologies.md) selects a host.
  [Consistent-hash sharding](docs/guide/35-sharding-and-horizontal-partitioning.md) supports bucket
  placement and fan-out queries. Use `GroupByBucket` to group rows before bulk writes. A full-table
  delete against a sharded entity fails rather than falling back to the default table.
- **NativeAOT:** The verified .NET 11 `linux-x64` surface covers all six database providers,
  including representative queries, writes, raw SQL, streaming, and eager-loading scenarios.
  The EF Core bridge remains JIT-only. See the [NativeAOT guide](docs/infrastructure/05-nativeaot.md)
  for the tested scope and limitations.
- **Correlated queries:** Subqueries that reference an outer row through a reference navigation
  now resolve the joined alias correctly ([#304](https://github.com/AlexeyShirshov/nextorm/issues/304)).

[Changes since 1.0.9](https://github.com/AlexeyShirshov/nextorm/compare/v1.0.9...1.0.10)

## 1.0.9

First stable release: the public API surface is frozen and tracked, the packages multi-target .NET 10
and .NET 11, and the EF Core bridge reaches nuget.org.

- [.NET 11: the packages multi-target `net10.0;net11.0`, tests/benchmarks/examples run on `net11.0`, the toolchain moves to the .NET 11 SDK](https://github.com/AlexeyShirshov/nextorm/issues/387)
- [Public API is frozen and tracked: `PublicApiAnalyzers` + `PublicAPI.Shipped.txt` in every package, RS0016/RS0017 fail the build](https://github.com/AlexeyShirshov/nextorm/issues/53)
- [Joins without `From(...)`: by entity type and by table name across all seven operators](https://github.com/AlexeyShirshov/nextorm/issues/384)
- [Set operations: the right operand can come from an entity selector instead of a prebuilt query](https://github.com/AlexeyShirshov/nextorm/issues/385)
- [Core: `From(string)` and the string-table join overloads reject null/empty/whitespace table names instead of failing later](https://github.com/AlexeyShirshov/nextorm/issues/386)
- [JSON streaming: a `decimal` projection over a float/REAL column no longer serializes the binary expansion (`12.3399…` vs `12.34`)](https://github.com/AlexeyShirshov/nextorm/issues/388)
- [`SelectGroupHaving`: the condition is typed by the projection result, not by the source entity](https://github.com/AlexeyShirshov/nextorm/issues/380)
- [Build-once query construction: a cached query binds closure values into the published plan instead of rebuilding the statement (M1–M3, measured on `Any` and paged projections)](https://github.com/AlexeyShirshov/nextorm/issues/319)
- `nextorm.entityframeworkcore` is published for the first time — the EF Core bridge was buildable but absent from the release job until now.
- Breaking: `ISqlDialect.SupportsAnyAggregates` is renamed to `SupportsAnyLastAggregate` (the flag gates only `any_last`), and the `SelectGroupHaving` condition is now typed by the projection result (#53, #380).

## 1.0.9-rc5

- [NativeAOT: объявлена частичная поддержка (SQLite, .NET 11 / `linux-x64`); нативный раннер публикуется и исполняется в CI, остаток — #370](https://github.com/AlexeyShirshov/nextorm/issues/370)
- [Warm `EXCEPT`/`INTERSECT`: аллокации приближены к linq2db (принятый остаток)](https://github.com/AlexeyShirshov/nextorm/issues/245)
- [JSON streaming: пропускная способность на 10k строк доведена до паритета с linq2db](https://github.com/AlexeyShirshov/nextorm/issues/247)
- [CSV-терминал больше не пересобирает план колонок на каждый экспорт](https://github.com/AlexeyShirshov/nextorm/issues/250)
- [Снижены аллокации примера PG DelayPercentilesByModel](https://github.com/AlexeyShirshov/nextorm/issues/267)
- [Снижены аллокации примеров PG AircraftDelayChains](https://github.com/AlexeyShirshov/nextorm/issues/268)
- [Снижены аллокации примера PG AirportOnTimePerformance](https://github.com/AlexeyShirshov/nextorm/issues/269)
- [Снижены аллокации примера CH Funnel](https://github.com/AlexeyShirshov/nextorm/issues/270)
- [Снижены аллокации примера CH Sessions](https://github.com/AlexeyShirshov/nextorm/issues/272)
- [Снижены аллокации примера CH SessionDepth](https://github.com/AlexeyShirshov/nextorm/issues/273)
- [Снижены аллокации примера CH RollingActivity](https://github.com/AlexeyShirshov/nextorm/issues/274)
- [`SelectWhereMax/Min`: пересмотрена портативная lowering-стратегия (GROUP BY / join-back)](https://github.com/AlexeyShirshov/nextorm/issues/302)
- [JSON streaming: noise-robust ratio-oracle и парная приёмка в одной сессии](https://github.com/AlexeyShirshov/nextorm/issues/311)
- [План-кэш: хэш/фингерпринт мемоизируются на версию описания (warm path)](https://github.com/AlexeyShirshov/nextorm/issues/317)
- [`QueryCommand.Clone()` больше не копирует пустые коллекции](https://github.com/AlexeyShirshov/nextorm/issues/318)
- [Build-once query construction (lazy descriptor chain): эпик закрыт как кандидат без расписания](https://github.com/AlexeyShirshov/nextorm/issues/319)
- [MariaDB 11.4: `xxh3`/`xxh32` больше не рекламируются — серверных функций нет](https://github.com/AlexeyShirshov/nextorm/issues/352)
- [Core: рукописные `ManyToOne`-метаданные с `FK.Count > PrincipalKey.Count` дают именную диагностику вместо `IndexOutOfRangeException`](https://github.com/AlexeyShirshov/nextorm/issues/353)
- [ClickHouse: `group_array` по элементу `Tuple` рендерит валидный `Array(Nullable(Tuple))`](https://github.com/AlexeyShirshov/nextorm/issues/359)
- [Core: составной ключ `OrderBy(p => new { … })` раскрывается в колонки, а не склеивается в невалидный SQL](https://github.com/AlexeyShirshov/nextorm/issues/360)
- [Join aliases: CTE-дескриптор из aliased-цепочки больше не теряет `Alias.X`](https://github.com/AlexeyShirshov/nextorm/issues/361)
- [Публичные query-компоненты: `SelectWhereMin/Max` доказаны вне core; декларативный механизм подготовки запросов (`IQueryPreparationDescriptor`, `QueryPreparationContribution`)](https://github.com/AlexeyShirshov/nextorm/issues/362)
- [Raw pre-preparation recipe теперь применим к derived subquery-источникам — свежий вызов больше не платит полный prepare](https://github.com/AlexeyShirshov/nextorm/issues/363)
- [Integration branch coverage поднят с 74.4 % до 75.6 %; порог CI `74 → 75`](https://github.com/AlexeyShirshov/nextorm/issues/364)
- [`nextorm.extensions`: `SelectWhereMin`/`SelectWhereMax` на публичных query-компонентах (legacy-путь заморожен как baseline)](https://github.com/AlexeyShirshov/nextorm/issues/365)
- [`SelectGroup`/`SelectGroupHaving` в `nextorm.extensions`; накладные расходы компонентных операторов измерены и приняты](https://github.com/AlexeyShirshov/nextorm/issues/368)
- [Тесты: `T300 NullableScalarMaterialize_Live` больше не зависит от порядка строк `UNION ALL` (ClickHouse flake)](https://github.com/AlexeyShirshov/nextorm/issues/369)
- Принятые ограничения (закрыты как `not_planned`): [raw reader `ToDataReader` медленнее linq2db](https://github.com/AlexeyShirshov/nextorm/issues/246), [пример CH Retention всё ещё аллоцирует 3.02× linq2db](https://github.com/AlexeyShirshov/nextorm/issues/271), [NativeAOT parity — остаток вынесен в #370](https://github.com/AlexeyShirshov/nextorm/issues/366), [трекинг SelectGroup в extensions — выполнен в рамках #362/#368](https://github.com/AlexeyShirshov/nextorm/issues/367).

## 1.0.9-rc4

- [Примеры: типизированные CTE и именованные алиасы во всех join](https://github.com/AlexeyShirshov/nextorm/issues/231)
- [SQL Server live-scope скаляры: открыты 7 исключений `#182` (`CURRENT_REQUEST_ID`, `XACT_STATE`, `SCOPE_IDENTITY`, …)](https://github.com/AlexeyShirshov/nextorm/issues/248)
- [Metadata-driven SQL loading: `LoadWith` для всех связей и неявные проекции коллекций](https://github.com/AlexeyShirshov/nextorm/issues/249)
- [Составные связи: публичное объявление, SQL-навигации и metadata-driven `LoadWith`](https://github.com/AlexeyShirshov/nextorm/issues/251)
- [ClickHouse: `array_except` больше не рендерится как несуществующий `arrayExcept`](https://github.com/AlexeyShirshov/nextorm/issues/252)
- [ClickHouse: `bit_length`/`octet_length` объявлены как `int?`, но возвращают `UInt64` (`InvalidCastException`)](https://github.com/AlexeyShirshov/nextorm/issues/253)
- [ClickHouse: `md5`/`sha1`/`sha256`/`sha512` больше не декодируются как lossy UTF-8 строки](https://github.com/AlexeyShirshov/nextorm/issues/254)
- [ClickHouse: `date_diff` объявлен как `int?`, но возвращает `Int64` (`InvalidCastException`)](https://github.com/AlexeyShirshov/nextorm/issues/255)
- [ClickHouse: `date_add("century", n, …)` больше не даёт неверную дату](https://github.com/AlexeyShirshov/nextorm/issues/256)
- [ClickHouse: `map_filter`/`map_apply`/`map_all`/`map_exists`/`map_sort` рендерят допустимый тип аргумента](https://github.com/AlexeyShirshov/nextorm/issues/257)
- [SQL Server: `quotename(value, quote_character)` больше не рендерит незакрытый строковый литерал](https://github.com/AlexeyShirshov/nextorm/issues/258)
- [SQL Server: результат `timefromparts` (`time`) материализуется в `TimeSpan`](https://github.com/AlexeyShirshov/nextorm/issues/259)
- [PostgreSQL 17: `array_reverse`/`array_sort`/`uuidv7` больше не рекламируются — серверных функций нет](https://github.com/AlexeyShirshov/nextorm/issues/260)
- [PostgreSQL: `sha256(byte[])` больше не биндит массив как целочисленный параметр](https://github.com/AlexeyShirshov/nextorm/issues/261)
- [PostgreSQL: `log(base, x)` рендерится в существующую серверную перегрузку](https://github.com/AlexeyShirshov/nextorm/issues/262)
- [PostgreSQL: `json_get(object?, key)` больше не даёт неоднозначный `unknown -> unknown`](https://github.com/AlexeyShirshov/nextorm/issues/263)
- [PostgreSQL: `make_interval` с месяцами материализуется в `TimeSpan`](https://github.com/AlexeyShirshov/nextorm/issues/264)
- [SQL Server: composable DML `OUTPUT` — `INSERT`/`UPDATE`/`DELETE`/`MERGE` output как queryable-источник](https://github.com/AlexeyShirshov/nextorm/issues/266)
- [ClickHouse: функции, возвращающие массивы, объявляют типы элементов, которые реально отдаёт драйвер](https://github.com/AlexeyShirshov/nextorm/issues/276)
- [ClickHouse: higher-order функции над array-колонкой больше не падают с «variable x is not defined»](https://github.com/AlexeyShirshov/nextorm/issues/277)
- [SQLite: `soundex` больше не рекламируется — серверной функции нет](https://github.com/AlexeyShirshov/nextorm/issues/278)
- [Коррелированный `LongCount()` возвращает счёт по строке, а не 1](https://github.com/AlexeyShirshov/nextorm/issues/279)
- [MariaDB: `months_between`/`to_date`/`to_number` (и `uuid_v4`) больше не рекламируются на 11.4](https://github.com/AlexeyShirshov/nextorm/issues/280)
- [Пробелы функций PostgreSQL — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/281)
- [Пробелы функций SQL Server — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/282)
- [Пробелы функций MySQL — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/283)
- [Пробелы функций MariaDB — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/284)
- [Пробелы функций SQLite — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/285)
- [Пробелы функций ClickHouse — оставшийся каталог built-in функций](https://github.com/AlexeyShirshov/nextorm/issues/286)
- [`ORDER BY NULLS FIRST/LAST` — переносимое размещение NULL](https://github.com/AlexeyShirshov/nextorm/issues/287)
- [`IS [NOT] DISTINCT FROM` — NULL-безопасное сравнение](https://github.com/AlexeyShirshov/nextorm/issues/288)
- [Savepoints — `SAVEPOINT` / `ROLLBACK TO` / `RELEASE` в `ITransactionManager`](https://github.com/AlexeyShirshov/nextorm/issues/289)
- [`ToUpper`/`ToLower(CultureInfo.InvariantCulture)` больше не отклоняются, когда аргумент — не константа](https://github.com/AlexeyShirshov/nextorm/issues/290)
- [`Avg`/`avg_over` над целочисленной колонкой больше не усекают среднее до целого](https://github.com/AlexeyShirshov/nextorm/issues/291)
- [`Stdev`/`Stdevp`/`Var`/`Varp` больше не падают на выборке из 0/1 строки: реальный `Nullable<T>` над NULL-агрегатом](https://github.com/AlexeyShirshov/nextorm/issues/292)
- [`EF.Functions.Like` больше не проскакивает мимо EF-гарда](https://github.com/AlexeyShirshov/nextorm/issues/293)
- [Derived source с не-анонимной проекцией даёт контекстную диагностику вместо «Select must return new anonymous type»](https://github.com/AlexeyShirshov/nextorm/issues/294)
- [`is <type>` (`TypeBinaryExpression`) транслируется, а не превращается в голое условие](https://github.com/AlexeyShirshov/nextorm/issues/295)
- [`nullable == null` / `!= null` больше не рендерится как `col = null` (тихие нули)](https://github.com/AlexeyShirshov/nextorm/issues/296)
- [SQL Server: `WithTies()` с ненулевым `OFFSET` больше не рендерит невалидный T-SQL](https://github.com/AlexeyShirshov/nextorm/issues/298)
- [PostgreSQL: апостроф в inline-литерале экранируется (`it''s`)](https://github.com/AlexeyShirshov/nextorm/issues/299)
- [Core: `From(scalar set-operation command).ToList()` больше не падает с «Cannot get ctor from System.Int32»](https://github.com/AlexeyShirshov/nextorm/issues/300)
- [MERGE: expression-based назначения по колонкам в `ThenUpdate`/`ThenInsert`](https://github.com/AlexeyShirshov/nextorm/issues/301)
- [Core: агрегатный терминал внутри `WHERE` даёт коррелированный подзапрос вместо `InvalidOperationException`](https://github.com/AlexeyShirshov/nextorm/issues/303)
- [Core: коррелированный переход по reference-навигации больше не падает с «variable 'navigation0' … is not defined»](https://github.com/AlexeyShirshov/nextorm/issues/304)
- [Bulk insert: закрыт остаток linq2db `BulkCopyOptions`](https://github.com/AlexeyShirshov/nextorm/issues/305)
- [SQLite: `Select(x => x)` больше не рендерит обрезанный `selec`](https://github.com/AlexeyShirshov/nextorm/issues/306)
- [Core: проекция `ValueTuple.Create` больше не течёт сырым `ArgumentException`](https://github.com/AlexeyShirshov/nextorm/issues/307)
- [ClickHouse: `Settings(…)` + скалярный `First()` больше не ставят `SETTINGS` перед `LIMIT 1` (Code 62)](https://github.com/AlexeyShirshov/nextorm/issues/308)
- [`JoinInto` больше не теряет `Where`, объявленный на дочернем источнике](https://github.com/AlexeyShirshov/nextorm/issues/309)
- [Core: неалиасенный скалярный derived source больше не рендерит голое `c0`](https://github.com/AlexeyShirshov/nextorm/issues/312)
- [Core: голая скалярная проекция enum больше не обходит fail-closed гард (`Cannot get ctor from System.DayOfWeek`)](https://github.com/AlexeyShirshov/nextorm/issues/313)
- [Core: projection-form `range_union` над парой range даёт документированный `NotSupportedException`](https://github.com/AlexeyShirshov/nextorm/issues/314)
- [Core: `SelectWhereMax` по raw `From("table")` даёт mapped-source гард вместо вводящей в заблуждение диагностики](https://github.com/AlexeyShirshov/nextorm/issues/315)
- [Core: plan cache учитывает `JoinExpression.ApplySource` — APPLY-запросы одной формы больше не переиспользуют чужой SQL](https://github.com/AlexeyShirshov/nextorm/issues/316)
- [TVF: runtime-фабрики `TvfEntityBuilder` и единый lambda API](https://github.com/AlexeyShirshov/nextorm/issues/320)
- [Join aliases: source-less join может нести алиас (`.Join<T>((l, r) => …, Alias.X)`)](https://github.com/AlexeyShirshov/nextorm/issues/322)
- [`SelectGroup`: автоматическая группировка из одной проекции](https://github.com/AlexeyShirshov/nextorm/issues/323)
- [Core: коррелированный `CrossApply`/`OuterApply` после join разрешён](https://github.com/AlexeyShirshov/nextorm/issues/324)
- [MySQL: нативная колонка JSON для `[JsonColumn]`](https://github.com/AlexeyShirshov/nextorm/issues/325)
- [SQL Server 2025 / Azure SQL: нативная колонка `json` для `[JsonColumn]`](https://github.com/AlexeyShirshov/nextorm/issues/326)
- [SQL literals: режимы backslash для MySQL/MariaDB/ClickHouse и кросс-провайдерная обработка NUL](https://github.com/AlexeyShirshov/nextorm/issues/327)
- [ClickHouse integration: 120-секундные `HttpClient`-таймауты под давлением памяти хоста](https://github.com/AlexeyShirshov/nextorm/issues/328)
- [ClickHouse extreme-row parity тест больше не падает детерминированно](https://github.com/AlexeyShirshov/nextorm/issues/329)
- [`JoinInto`: перегрузки без явного источника (`.JoinInto<TChild>((p, c) => …, p => p.Children)`)](https://github.com/AlexeyShirshov/nextorm/issues/330)
- [`JoinInto`: форма по навигации без источника и предиката (metadata-driven ON)](https://github.com/AlexeyShirshov/nextorm/issues/331)
- [`string.Format(CultureInfo.InvariantCulture)` — сиблинг `#290`](https://github.com/AlexeyShirshov/nextorm/issues/332)
- [Core: prepared command — кэш команды per-connection (по умолчанию) + `PrepareOptions`; `DbCommand` и `LastRowCount` вне API](https://github.com/AlexeyShirshov/nextorm/issues/333)
- [ClickHouse: связанные nullable-массивы больше не заменяют NULL-элементы значениями по умолчанию](https://github.com/AlexeyShirshov/nextorm/issues/335)
- [ClickHouse: nullable string-массивы больше не падают с Code 349](https://github.com/AlexeyShirshov/nextorm/issues/336)
- [ClickHouse: `Array(Nullable(Decimal))` материализуется в `decimal?[]`](https://github.com/AlexeyShirshov/nextorm/issues/337)
- [ClickHouse: `ErrorCode -1` больше не транспортный сигнал — reset, connection-refused и безкодовые HTTP-ошибки различаются](https://github.com/AlexeyShirshov/nextorm/issues/338)
- [Тесты: process-wide кэши больше не делают прогон чувствительным к порядку и параллелизму](https://github.com/AlexeyShirshov/nextorm/issues/339)
- [`TimeOnly`-проекции материализуются](https://github.com/AlexeyShirshov/nextorm/issues/340)
- [Тестовый тулинг: `dotnet-stryker` 5.0.0 скоупит мутации под Microsoft.Testing.Platform](https://github.com/AlexeyShirshov/nextorm/issues/341)
- [`TimedDictionaryEvictionTests` больше не зависит от порядка прогона](https://github.com/AlexeyShirshov/nextorm/issues/342)
- [Join receiver + runtime TVF factory body: дизайнерский отказ вместо сырого `InvalidOperationException`](https://github.com/AlexeyShirshov/nextorm/issues/343)
- [Azure SQL DB/MI/Fabric: определена нативная возможность `json` (engine edition)](https://github.com/AlexeyShirshov/nextorm/issues/345)
- [SQL Server batch capture: два captured read в одном batch больше не перетекают значением фильтра](https://github.com/AlexeyShirshov/nextorm/issues/346)
- [SQLite: пред-отменённый `ExecuteRawAsync` больше не оставляет следующий запрос с обрезанным текстом команды](https://github.com/AlexeyShirshov/nextorm/issues/347)
- [Тесты: SQLite integration provider больше не делит один scratch-файл на процесс (`SQLITE_BUSY`)](https://github.com/AlexeyShirshov/nextorm/issues/348)
- [Тесты: полный интеграционный прогон больше не теряет ClickHouse-тесты на 120-секундных таймаутах и Code 216](https://github.com/AlexeyShirshov/nextorm/issues/349)
- [Core: CTE над named-DTO проекцией больше не теряет алиас колонки по имени свойства (42703)](https://github.com/AlexeyShirshov/nextorm/issues/350)
- Принятые ограничения (закрыты как `not_planned`): [застой ClickHouse-запроса на полный 120-секундный `HttpClient`-таймаут без обращения к серверу](https://github.com/AlexeyShirshov/nextorm/issues/351) — серверная сторона чистая (ни одного запроса дольше 200 мс, трафик в окне застоя падает), клиентская половина шкалы недоступна (обход ретранслятора невозможен), вердикт `undetermined` — финальный STOP диагностики; #328/#329/#338/#349 закрыли измеримые причины этого класса.

## 1.0.9-rc3

- [SQL Server: `OPTION (MAXRECURSION n)` больше не теряется при хоистинге рекурсивного CTE в источник мутации](https://github.com/AlexeyShirshov/nextorm/issues/275)
- [SQL Server: legacy `WithRecursive` с отличным `UNION` отклоняется fail-closed вместо невалидного T-SQL](https://github.com/AlexeyShirshov/nextorm/issues/265)
- [Perf: аллокации warm-path `Count`/`Sum` снижены (Count 2979.84 → 408 B/op, Sum 3389.44 → 970 B/op)](https://github.com/AlexeyShirshov/nextorm/issues/243)
- [Evidence pipeline: канонический global `pdca-dotnet` admission и свёртка `required_rows` в покрытие](https://github.com/AlexeyShirshov/nextorm/issues/242)
- [Единообразная обработка отмены при построении сортировки/группировки](https://github.com/AlexeyShirshov/nextorm/issues/241)
- [Perf: снижена стоимость конструирования fluent-команды (отдельный скоуп/дизайн)](https://github.com/AlexeyShirshov/nextorm/issues/240)
- [D233/T233: обновлены устаревшие `file:line` в `API-NAMING-REVIEW.md`](https://github.com/AlexeyShirshov/nextorm/issues/239)
- [PDCA skill: ложные `incomplete`/`STOP` из-за дополнительных audit-provenance gates больше не возникают](https://github.com/AlexeyShirshov/nextorm/issues/238)
- [Identifier safety: экранирование скобок в SQL Server и raw-имена `UNPIVOT`/`Column<T>`](https://github.com/AlexeyShirshov/nextorm/issues/237)
- [Build blocker: устранены NU1902/NU1903 для транзитивного `System.Security.Cryptography.Pkcs`](https://github.com/AlexeyShirshov/nextorm/issues/236)
- [Evidence caveats из T218: сертификация E07, allocation-oracle E08, запись sweep-cap E10](https://github.com/AlexeyShirshov/nextorm/issues/235)
- [Evidence pipeline hardening: атомарный генератор evidence и линт устаревших хэшей](https://github.com/AlexeyShirshov/nextorm/issues/234)
- [Window functions: перегрузка `Over` с одним `partitionBy` и одним `WindowOrder`, без массивов](https://github.com/AlexeyShirshov/nextorm/issues/233)
- [SQL Server `PIVOT`/`UNPIVOT`: типизированная проекция результата вместо `TableAlias` по имени](https://github.com/AlexeyShirshov/nextorm/issues/232)
- [Join aliases: alias-цепочка, использованная в следующем запросе, больше не теряет нижестоящие цепочки](https://github.com/AlexeyShirshov/nextorm/issues/230)
- [Join aliases: anonymous-projection цепочка выдаёт диагностику вместо невалидного C#](https://github.com/AlexeyShirshov/nextorm/issues/229)
- [Flaky ClickHouse integration test `FloatNativeParity_GroupedSingleFloat64` стабилизирован](https://github.com/AlexeyShirshov/nextorm/issues/227)
- [`ProcedureResult`/`BatchResult`: раскрыто число затронутых строк (`RecordsAffected`)](https://github.com/AlexeyShirshov/nextorm/issues/226)
- [JoinInto: composite-junction M:N — документационный дельта-набор](https://github.com/AlexeyShirshov/nextorm/issues/225)
- [SQL-форматирование: `from`/`join` с новой строки](https://github.com/AlexeyShirshov/nextorm/issues/224)
- [JoinInto: composite-junction M:N — SQL link carrier](https://github.com/AlexeyShirshov/nextorm/issues/223)
- [Джойны: перегрузки без явного источника (`Join`/`LeftJoin`/`RightJoin`/`FullJoin` по типу)](https://github.com/AlexeyShirshov/nextorm/issues/222)
- [Интерцепторы: регистрация через DI (generic/factory-перегрузки)](https://github.com/AlexeyShirshov/nextorm/issues/221)
- [Документация: выделен раздел «Движок» (Engine), Querying растворён в Guide](https://github.com/AlexeyShirshov/nextorm/issues/220)
- [Session/server-identity функции: `SERVER_NAME`, `HOST_ID`/`HOST_NAME`, `APP_NAME`, `SUSER_NAME` и аналоги по провайдерам](https://github.com/AlexeyShirshov/nextorm/issues/219)
- [SQL Server последовательности (`NEXT VALUE FOR`): недостающая кросс-провайдерная поддержка](https://github.com/AlexeyShirshov/nextorm/issues/218)
- [Полноценная поддержка `DateTimeOffset`: трансляция `Now`/`UtcNow` и частей даты](https://github.com/AlexeyShirshov/nextorm/issues/217)
- [Row locking: разведены лок всего запроса (`FOR UPDATE`) и `FOR UPDATE OF` на конкретный источник](https://github.com/AlexeyShirshov/nextorm/issues/216)
- [Убрана зависимость OneOf](https://github.com/AlexeyShirshov/nextorm/issues/215)
- [TODO: JoinInto — составные ключи, составные junction-селекторы и M:N под single-query](https://github.com/AlexeyShirshov/nextorm/issues/213)
- [TODO: eager-load nested — level 2+ `LoadWith`](https://github.com/AlexeyShirshov/nextorm/issues/212)
- [TODO: eager-load per-parent `Take`/`Skip` — коррелированная детская выборка](https://github.com/AlexeyShirshov/nextorm/issues/211)
- [TODO: eager-load strategy — явный выбор стратегии загрузки и авто-диспетчер](https://github.com/AlexeyShirshov/nextorm/issues/209)
- [Единообразная обработка отмены при построении проекции](https://github.com/AlexeyShirshov/nextorm/issues/207)
- Принятые ограничения (закрыты как `not_planned`): [COW/shared-description для структурного CTE-графа](https://github.com/AlexeyShirshov/nextorm/issues/297) (аллокации снижены, но время не уложилось в ≤1.00× — откат), [остаточные аллокации warm CTE/RecursiveCte](https://github.com/AlexeyShirshov/nextorm/issues/244) (Cte 1.18–1.22×, RecursiveCte 1.59–1.61×, время 0.55–0.61×, `*_Warm_Reused` 0 B), [диаграмма пути команды](https://github.com/AlexeyShirshov/nextorm/issues/228) (правка применена вне трекинга), [гарантия порядка eager-load](https://github.com/AlexeyShirshov/nextorm/issues/210) (свёрнуто в #211), [паритет cached-пути M12 #3](https://github.com/AlexeyShirshov/nextorm/issues/201) (остаток вынесен в #240).

## 1.0.9-rc2

- [JSON streaming: вложенные проекции и `Projection<T1,T2>`](https://github.com/AlexeyShirshov/nextorm/issues/176)
- [JSON streaming: DB-side fast-path (`FOR JSON` / `json_agg` / `JSONEachRow`)](https://github.com/AlexeyShirshov/nextorm/issues/177)
- [JSON streaming: поддержка `enum` (числовая форма и STJ `[JsonConverter]`-строки)](https://github.com/AlexeyShirshov/nextorm/issues/178)
- [JSON streaming: определена политика частичного вывода/ошибок (валидный JSON при сбое)](https://github.com/AlexeyShirshov/nextorm/issues/179)
- [JSON streaming: провайдерные конвертации колонок и тип исключения валидации](https://github.com/AlexeyShirshov/nextorm/issues/180)
- [CSV streaming: чтение `byte[]`-колонок чанками (bounded memory)](https://github.com/AlexeyShirshov/nextorm/issues/167)
- [Join aliases: свободное смешивание positional/alias + алиас корня (`.WithAlias(Alias.X)`)](https://github.com/AlexeyShirshov/nextorm/issues/160)
- [CTE: прямые перегрузки join-семьи и alias-API для `Cte<T>`](https://github.com/AlexeyShirshov/nextorm/issues/159)
- [Source generator: устранён конфликт сигнатур CS0111 при двух alias-join с общим `Alias.X`](https://github.com/AlexeyShirshov/nextorm/issues/206)
- [SQL Server native JSON: проекция `SqlFunctions.Parameter<T>` снова рендерится с alias (восстановлен `FOR JSON`)](https://github.com/AlexeyShirshov/nextorm/issues/208)
- [Fix: выбор всей сущности из JOIN-проекций](https://github.com/AlexeyShirshov/nextorm/issues/190)
- [Mapping: fold проекций больше не игнорирует `Member` (`SelectExpressionPlanEqualityComparer`/`RowMapperFactory`)](https://github.com/AlexeyShirshov/nextorm/issues/173)
- [Fix: `BindEntity<T>` регистрирует маппинг сущности (типизированные проекции без предварительного `From<T>`)](https://github.com/AlexeyShirshov/nextorm/issues/185)
- [Fix: `DataContextCache.Clear()` очищает кэш `JoinIntoSpec.IdentitySelectorCache`](https://github.com/AlexeyShirshov/nextorm/issues/174)
- [Navigation: валидация уникальности FK для OneToOne](https://github.com/AlexeyShirshov/nextorm/issues/170)
- [Table hints: сохранение `TablesInScopeHints` на multi-table DELETE/UPDATE join-путях](https://github.com/AlexeyShirshov/nextorm/issues/169)
- [`LoadWith`: режим eager loading вынесен в параметр `EagerLoadMode` (`AsSingleQuery()` удалён)](https://github.com/AlexeyShirshov/nextorm/issues/184)
- [Provider-specific fluent API вынесен из `EntityBuilder` в extensions провайдерных сборок](https://github.com/AlexeyShirshov/nextorm/issues/191)
- [`ToDataReader`/`ToDataReaderAsync`: поддержка SQLite для не-LOB проекций](https://github.com/AlexeyShirshov/nextorm/issues/189)
- [V32: навигация поверх temp-table/TVP-источников отклоняется fail-closed](https://github.com/AlexeyShirshov/nextorm/issues/162)
- [Comparison benchmarks tier 1: проекции, агрегаты, пагинация, стриминг + cross-library JSON/CSV](https://github.com/AlexeyShirshov/nextorm/issues/188)
- [PG/CH диалекты `sealed`→`class`: зафиксировано решение о публичной расширяемости](https://github.com/AlexeyShirshov/nextorm/issues/153)
- [ExtremeRow capability DTO: публичная read-only конструкция вместо internal-конструкторов](https://github.com/AlexeyShirshov/nextorm/issues/154)
- [Re-run Stryker mutation testing для native extreme-row (фиксация capture)](https://github.com/AlexeyShirshov/nextorm/issues/151)
- [Согласована запись finding 25 в регистрах](https://github.com/AlexeyShirshov/nextorm/issues/157)
- [JoinInto test-quality debt: проверки hash-inequality / видимость `EagerLoadSpec.Assign`](https://github.com/AlexeyShirshov/nextorm/issues/175)
- Принятые ограничения (issue закрыты как `not_planned`, ревизия по появлении конкретного потребителя): [JoinInto поверх `As`/derived-источника](https://github.com/AlexeyShirshov/nextorm/issues/171) и [child-collection проекция в anonymous/derived-форму](https://github.com/AlexeyShirshov/nextorm/issues/172)

## 1.0.9-rc1

- [ClickHouse: нативная поддержка JSON (`[JsonColumn]`, `JsonDocument`, `JsonElement`)](https://github.com/AlexeyShirshov/nextorm/issues/198)
- [PostgreSQL: чтение `JsonNode` из нативных `json`/`jsonb`-колонок](https://github.com/AlexeyShirshov/nextorm/issues/197)
- [Raw-row materialization: поддержка PostgreSQL `ROW`/composite](https://github.com/AlexeyShirshov/nextorm/issues/194)
- [SQL Server: паритет скалярных функций с linq2db (metadata / date-part / checksum)](https://github.com/AlexeyShirshov/nextorm/issues/182)
- [SQLite: полнотекстовый поиск FTS3/FTS4/FTS5](https://github.com/AlexeyShirshov/nextorm/issues/181)
- [SQLite: поддержка JSON1](https://github.com/AlexeyShirshov/nextorm/issues/132)
- [ClickHouse: экранирование обратных слэшей в идентификаторах](https://github.com/AlexeyShirshov/nextorm/issues/161)
- [ClickHouse: нативный паритет extreme-row для float/double ключей](https://github.com/AlexeyShirshov/nextorm/issues/150)
- [ClickHouse: маппинг нативного типа колонки JSON](https://github.com/AlexeyShirshov/nextorm/issues/128)
- [Version-gates: MariaDB 13 и PostgreSQL FILTER-агрегаты для 9.2/9.3](https://github.com/AlexeyShirshov/nextorm/issues/141)
- [PostgreSQL: маппинг нативной колонки `json`/`jsonb`](https://github.com/AlexeyShirshov/nextorm/issues/131)
- [PostgreSQL: свободный (provider-specific) список колонок](https://github.com/AlexeyShirshov/nextorm/issues/140)
- [`ToDataReader` на SQLite](https://github.com/AlexeyShirshov/nextorm/issues/134)
- [Streaming LOB: MySQL/MariaDB и ClickHouse](https://github.com/AlexeyShirshov/nextorm/issues/133)
- [SQL Server: `OUTPUT INTO` в табличную переменную (`DECLARE @t TABLE`)](https://github.com/AlexeyShirshov/nextorm/issues/127)
- [Tuple-конструктор `(a, b)` на MySQL/MariaDB/SQLite](https://github.com/AlexeyShirshov/nextorm/issues/126)
- [Tuple `IN`/`Contains`: трансляция и исполнение во всех провайдерах](https://github.com/AlexeyShirshov/nextorm/issues/193)
- [FTS5 maintenance/control: поверхность команд (`AutoMerge`/`CrisisMerge`/`Merge`/`Optimize`/`Rebuild`/`IntegrityCheck`)](https://github.com/AlexeyShirshov/nextorm/issues/195)
- [FTS5 maintenance: тесты на реальном SQLite + документация EN/RU](https://github.com/AlexeyShirshov/nextorm/issues/196)
- [ClickHouse: `reference→collection` навигация — принятое ограничение провайдера (явный gate)](https://github.com/AlexeyShirshov/nextorm/issues/163)
- [SQL Server: `MapColumnExpression` больше не боксит числовые значения](https://github.com/AlexeyShirshov/nextorm/issues/168)
- [Fix: скалярный путь `InValuesTranslator` больше не отравляет plan-cache общего `QueryCommand` (sticky `Cache=false`)](https://github.com/AlexeyShirshov/nextorm/issues/199)
- [Perf: снижены аллокации свежего cached-пути CTE/RecursiveCTE](https://github.com/AlexeyShirshov/nextorm/issues/200)
- [Fix: PostgreSQL `hstore`/`ltree` raw-колонки на чистом type-каталоге больше не диагностируются как named composite](https://github.com/AlexeyShirshov/nextorm/issues/202)
- [PostgreSQL raw-row: авторитетная классификация composite на чистом type-каталоге; единый путь для single-/multi-column](https://github.com/AlexeyShirshov/nextorm/issues/203)

## 1.0.9-b

- [Неявные навигационные запросы: одиночные связи, многошаговые цепочки, presence-проверки и `AsEntityBuilder`](https://github.com/AlexeyShirshov/nextorm/issues/148)
- [Связи: `JoinInto` для many-to-many и one-to-one](https://github.com/AlexeyShirshov/nextorm/issues/135)
- [Алиасы в join: типизированные alias-проекции через source generator (`Alias.Buyer` и т.п.)](https://github.com/AlexeyShirshov/nextorm/issues/113)
- [CTE: типизированные источники с сохранением проекции `Select`, включая рекурсивные](https://github.com/AlexeyShirshov/nextorm/issues/146)
- [CTE: тела UPDATE/DELETE и вынос вложенных CTE в верхний `WITH`](https://github.com/AlexeyShirshov/nextorm/issues/136)
- [`SelectWhereMax`/`SelectWhereMin` — нативные fast paths PostgreSQL `DISTINCT ON` и ClickHouse `argMax`](https://github.com/AlexeyShirshov/nextorm/issues/144)
- [Join/`.Returning(...)`: явный терминал удаления и identity-форма для multi-table](https://github.com/AlexeyShirshov/nextorm/issues/145)
- [API: `Create…Builder` для DML/batch и альтернативные query-фабрики](https://github.com/AlexeyShirshov/nextorm/issues/147)
- [Хинты: табличные (`WITH`) на присоединённых таблицах, fluent API и параметризация](https://github.com/AlexeyShirshov/nextorm/issues/130)
- [Потоковая выдача данных в `Stream` — JSON и RFC 4180 CSV без материализации](https://github.com/AlexeyShirshov/nextorm/issues/112)
- [`ProcedureResult`: стриминг нескольких result set'ов (гетерогенный курсор)](https://github.com/AlexeyShirshov/nextorm/issues/118)
- [Raw SQL как шаг батча (`BatchBuilder.Raw`) и params-форма `ExecuteRaw`/`ExecuteProcedure`](https://github.com/AlexeyShirshov/nextorm/issues/119)
- [Глобальные фильтры: мост keyed-фильтров EF Core 10, цель INSERT/MERGE/UPSERT, `FromSql`/сырые источники](https://github.com/AlexeyShirshov/nextorm/issues/125)
- [In-memory: `PrepareFromSql` для сырого SQL и источники табличных функций](https://github.com/AlexeyShirshov/nextorm/issues/139)
- [Dynamic columns: write-side в in-memory, per-key конвертеры и JSON](https://github.com/AlexeyShirshov/nextorm/issues/137)
- [Унификация обхода result-set: `BatchResult`/`ProcedureResult` напрямую перечисляемы, `ReadSets` удалён](https://github.com/AlexeyShirshov/nextorm/issues/186)
- Новые страницы EN + RU: глава 28 «Потоковая выдача данных», глава 29 «Неявные навигационные запросы», «Нативные стратегии крайней строки», «Мост фильтров EF Core»
- [Удалены из общего API `Final()`, `PreWhere(predicate)` и `Settings(("key", "value"), ...)`](https://github.com/AlexeyShirshov/nextorm/issues/122)

## 1.0.9-a

- [Навигационные свойства и связи: декларативные O2M/M2O, `JoinInto`, дочерние коллекции](https://github.com/AlexeyShirshov/nextorm/issues/105)
- [Eager loading графа — `LoadWith`/`Include` (split- и single-query, `EagerLoadMode.SingleQuery`)](https://github.com/AlexeyShirshov/nextorm/issues/95)
- [Глобальные фильтры запросов (fluent + атрибут, keyed, selective `IgnoreFilters`, DML и INSERT/MERGE-валидация)](https://github.com/AlexeyShirshov/nextorm/issues/67)
- [Интеграция с EF Core — пакет `nextorm.entityframeworkcore` (`UseNextOrm`, DI, shared transactions)](https://github.com/AlexeyShirshov/nextorm/issues/61)
- [Динамические колонки (store): чтение и запись, INSERT/UPDATE/MERGE рендерят ключи словаря как колонки](https://github.com/AlexeyShirshov/nextorm/issues/94)
- [Потоковое чтение LOB: серверный чанкинг (MySQL/MariaDB), аксессоры именованных колонок и стрим-проекции](https://github.com/AlexeyShirshov/nextorm/issues/100)
- [`As<TResult>` — проекция join в пользовательский тип и снятие потолка арности](https://github.com/AlexeyShirshov/nextorm/issues/76)
- Новые страницы EN + RU: «Связи», «Eager loading», «Глобальные фильтры запросов», «Интеграция с EF Core», «Логирование», глава 27 «Динамические колонки»; перенумерация глав руководства
- [Глава 24 — уточнён диапазон MySQL/MariaDB `TIME`](https://github.com/AlexeyShirshov/nextorm/issues/102)

## 1.0.8-b

- [Multi-resultset support](https://github.com/AlexeyShirshov/nextorm/issues/25)
- [BLOB/CLOB support](https://github.com/AlexeyShirshov/nextorm/issues/27)
- [Хранимые процедуры и функции (вызов, output-параметры, несколько result-set)](https://github.com/AlexeyShirshov/nextorm/issues/70)
- [Table-valued parameters (TVP)](https://github.com/AlexeyShirshov/nextorm/issues/73)
- [Паритет опций bulk copy / bulk insert](https://github.com/AlexeyShirshov/nextorm/issues/92)
- [Command timeout (per-context / per-query)](https://github.com/AlexeyShirshov/nextorm/issues/93)
- [Варианты хинтов — join / subquery / tables-in-scope](https://github.com/AlexeyShirshov/nextorm/issues/96)
- [Управление кэшем планов/запросов (ClearCache, disable, sliding expiration)](https://github.com/AlexeyShirshov/nextorm/issues/97)
- [Комментарий-метка запроса (TagQuery)](https://github.com/AlexeyShirshov/nextorm/issues/98)
- [Per-query переопределение источника (table/schema/database/server, `WithTableExpression`)](https://github.com/AlexeyShirshov/nextorm/issues/99)
- Новая глава руководства EN + RU: потоковое чтение больших объектов (BLOB/CLOB)

## 1.0.7-beta

- [`OUTPUT INTO`, несколько result-set'ов, upsert-with-output](https://github.com/AlexeyShirshov/nextorm/issues/15)
- [Value converters — `EnumToStringConverter`, конвертеры в предикатах и проекциях](https://github.com/AlexeyShirshov/nextorm/issues/31)
- [Динамическая схема результата (ClickHouse `values()`, PostgreSQL `jsonb_to_record(set)`)](https://github.com/AlexeyShirshov/nextorm/issues/63)
- [JSON-колонка ↔ CLR-объект (авто-сериализация свойства)](https://github.com/AlexeyShirshov/nextorm/issues/64)
- [PostgreSQL range-типы и `Overlaps` (`&&`)](https://github.com/AlexeyShirshov/nextorm/issues/66)
- [SQL Server 2025 — `regexp_like` / `regexp_replace`](https://github.com/AlexeyShirshov/nextorm/issues/85)
- [Портативный range как пара колонок — `[RangeColumns]`](https://github.com/AlexeyShirshov/nextorm/issues/86)
- [Скалярные функции: кросс-провайдерный фасад `SqlFunctions.Sql` и пробелы по провайдерам](https://github.com/AlexeyShirshov/nextorm/issues/87)
- [Value converters и JSON-колонки](https://github.com/AlexeyShirshov/nextorm/issues/88)
- [In-memory функции, структурный ключ плана запроса, dictionary lookup](https://github.com/AlexeyShirshov/nextorm/issues/89)
- Новые главы руководства EN + RU: конвертеры значений и JSON-колонки, range-колонки
- [Спеки, регистры аудита, документация EN + RU](https://github.com/AlexeyShirshov/nextorm/issues/90)

## 1.0.6-alpha

- [column collation — `Collate(...)` в маппинге и запросах](https://github.com/AlexeyShirshov/nextorm/issues/28)
- [Interceptors — `IQueryInterceptor` / `IConnectionInterceptor` (наблюдение за командами и соединениями)](https://github.com/AlexeyShirshov/nextorm/issues/30)
- [Трансляция Regex в запросах — `Regex.IsMatch` / `Regex.Replace`](https://github.com/AlexeyShirshov/nextorm/issues/68)
- [C# string-семантика — ordinal-сравнения, format-спецификаторы, culture](https://github.com/AlexeyShirshov/nextorm/issues/71)
- [TimeSpan/interval-колонки и точность дат — атрибут `[Duration]`](https://github.com/AlexeyShirshov/nextorm/issues/72)
- [DDL/DML + читающий запрос в одном SQL-батче (pgbouncer-safe CTAS)](https://github.com/AlexeyShirshov/nextorm/issues/75)
- [Кросс-провайдерные строковые/числовые обёртки `SqlFunctions.Sql`](https://github.com/AlexeyShirshov/nextorm/issues/77)
- [ClickHouse: пробелы функций (`lowerUTF8`/`upperUTF8`, `trim*`, `replaceRegexp*`, `map*`, массивы, `groupBitmap`/`sumMap`, хэши, `generateULID`)](https://github.com/AlexeyShirshov/nextorm/issues/78)
- [MariaDB: пробелы функций (`NVL`/`NVL2`, `ADD_MONTHS`, `MONTHS_BETWEEN`, `TO_CHAR`/`TO_DATE`/`TO_NUMBER`, `KDF`, `XXH3`, `JSON_DETAILED`/`JSON_COMPACT`, последовательности)](https://github.com/AlexeyShirshov/nextorm/issues/79)
- [MySQL: пробелы функций (`FIND_IN_SET`, `FIELD`, `ELT`, `SUBSTRING_INDEX`, `STR_TO_DATE`, `DATE_FORMAT`, `FROM_UNIXTIME`, JSON-mutation, `UUID_TO_BIN`)](https://github.com/AlexeyShirshov/nextorm/issues/80)
- [PostgreSQL: пробелы функций (`sha224/384/512`, `regexp_substr`, `make_*`, `age`, `date_bin`, `current_setting`, последовательности, SQL/JSON)](https://github.com/AlexeyShirshov/nextorm/issues/81)
- [SQLite: пробелы функций (JSON1, `printf`/`format`, `hex`/`unhex`, `random`/`randomblob`, `quote`, `typeof`, `glob`, `unicode`/`char`, `timediff`, `Math.*`)](https://github.com/AlexeyShirshov/nextorm/issues/82)
- [SQL Server: пробелы функций (`PATINDEX`, `QUOTENAME`, `SOUNDEX`, `DIFFERENCE`, `TRANSLATE`, `FORMAT`, `DATENAME`, `DATE_BUCKET`, `HASHBYTES`, JSON-агрегаты)](https://github.com/AlexeyShirshov/nextorm/issues/83)
- Новые главы руководства EN + RU: длительности (`[Duration]`), interceptors, SQL-батчи, оптимистичный параллелизм

## 1.0.5-alpha

- [INSERT: одиночная и многострочная вставка значений и сущностей, возврат сгенерированного ключа](https://github.com/AlexeyShirshov/nextorm/issues/3)
- [UPDATE: присваивания по колонкам, фильтр WHERE и обновление сущности по ключу](https://github.com/AlexeyShirshov/nextorm/issues/4)
- [DELETE: удаление по предикату и по объявленному ключу](https://github.com/AlexeyShirshov/nextorm/issues/5)
- [MERGE: key upsert (ON CONFLICT / ON DUPLICATE KEY) и полный MERGE с WHEN MATCHED / WHEN NOT MATCHED](https://github.com/AlexeyShirshov/nextorm/issues/6)
- [Транзакции: созданные nextorm и переданные извне (ADO.NET / EF Core)](https://github.com/AlexeyShirshov/nextorm/issues/32)
- [CREATE TABLE ... AS SELECT (CTAS) и временные таблицы](https://github.com/AlexeyShirshov/nextorm/issues/60)
- Массовая вставка (bulk): values / сущности / DataTable, пакетами, с RETURNING / OUTPUT
- Новые главы руководства EN + RU: INSERT/DELETE/UPDATE/MERGE, CTAS, bulk insert, транзакции

## 1.0.4-alpha

- [ClickHouse: закрыт остаток backlog — UInt64 row reader, серверные/кластерные TVF, нативный JSON](https://github.com/AlexeyShirshov/nextorm/issues/55)
- [ClickHouse: массивы Array(T)/Tuple — row reader, array-агрегаты и higher-order (lambda) функции](https://github.com/AlexeyShirshov/nextorm/issues/56)
- [ClickHouse: join kinds SEMI/ANTI/PASTE — JoinType.Semi/Anti/Paste, SemiJoin/AntiJoin/PasteJoin](https://github.com/AlexeyShirshov/nextorm/issues/57)
- [Типизированный доступ к колонке по имени — SqlFunctions.Column<T>](https://github.com/AlexeyShirshov/nextorm/issues/58)
- Полная XML-документация публичного API во всех пакетах

## 1.0.3.1-alpha

- Hotfix for a regression introduced in [1.0.3-alpha](#103-alpha): a derived query whose projection references a
  source from a nested command rendered an incomplete column list (invalid SQL, or `Operation is not valid due to
  the current state of the object`). Affected PostgreSQL, SQL Server, MySQL/MariaDB and ClickHouse.

## 1.0.3-alpha

- [Table-valued functions](https://github.com/AlexeyShirshov/nextorm/issues/8)
- [Scalar-valued functions](https://github.com/AlexeyShirshov/nextorm/issues/9)
- [Table hints](https://github.com/AlexeyShirshov/nextorm/issues/14)
- [Benchmark with Dapper and EF](https://github.com/AlexeyShirshov/nextorm/issues/17)
- [Новые возможности SQL-генерации](https://github.com/AlexeyShirshov/nextorm/issues/19)
- [PostgreSQL support](https://github.com/AlexeyShirshov/nextorm/issues/21)
- [MySQL support](https://github.com/AlexeyShirshov/nextorm/issues/22)
- [SQL functions](https://github.com/AlexeyShirshov/nextorm/issues/33)
- [ClickHouse support](https://github.com/AlexeyShirshov/nextorm/issues/49)

## 1.0.2-alpha

- [Aggregates (count, min, max, avg, sum, stdev, var)](https://github.com/AlexeyShirshov/nextorm/issues/12)
- [Grouping (GROUP BY / HAVING)](https://github.com/AlexeyShirshov/nextorm/issues/13)
- [Union](https://github.com/AlexeyShirshov/nextorm/issues/18)
- [Correlated subqueries](https://github.com/AlexeyShirshov/nextorm/issues/35)
- [Custom ExpressionVisitor](https://github.com/AlexeyShirshov/nextorm/issues/45)

## 1.0.1-alpha

- [Where clause](https://github.com/AlexeyShirshov/nextorm/issues/1)
- [Joins](https://github.com/AlexeyShirshov/nextorm/issues/2)
- [Paging](https://github.com/AlexeyShirshov/nextorm/issues/7)
- [Subqueries](https://github.com/AlexeyShirshov/nextorm/issues/10)
- [Sorting](https://github.com/AlexeyShirshov/nextorm/issues/11)
- [Microsoft SQL Server support](https://github.com/AlexeyShirshov/nextorm/issues/23)
- [In-memory support](https://github.com/AlexeyShirshov/nextorm/issues/24)
