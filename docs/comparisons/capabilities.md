# Capabilities: Nextorm vs Dapper, linq2db and EF Core

Use this matrix to check which query constructs and data-access features each library exposes. Each
row names a construct; the columns show its support status. **yes** means first-class support
through the library's public API; **partial** means support has a named limitation or the feature is
possible to implement but is not implemented; **no** means the feature is not supported. A Nextorm
cell may name a database-engine restriction in parentheses. Check that restriction when choosing a
provider; it does not lower the library-level mark. The linq2db column uses the
[6.5.1 public API](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/PublicAPI/PublicAPI.Shipped.txt)
and the provider implementations at the same tag. Raw SQL and custom SQL mappings are workarounds
unless a row explicitly compares them. The scaffolding and EF Core integration rows include
companion tools and packages.

Rows are ordered by area — querying, types and mapping, provider functions, writes, model, and
tooling. The **Total** row counts yes / partial / no entries in each column (`n/a` is excluded, and
the provider list is not scored). This is an unweighted inventory, not a suitability score: choose
by the features your application requires and the limits of its target provider. For per-engine API
breadth, see [Provider features](provider-features.md). The EF Core provider list includes examples
from Microsoft and other maintainers; check the linked catalog for major-version compatibility.

| Area | Nextorm | linq2db | EF Core |
|---|---|---|---|
| Vector nearest-neighbor search and pgvector values/operations | yes (shared nearest-neighbor API on PostgreSQL and SQL Server 2025+; PostgreSQL pgvector types and marker translation remain available) | partial (SQL Server 2025+ `SqlFn.VectorDistance` with ordering and `Take` for exact search; no built-in `VECTOR_SEARCH` or pgvector operator API) | partial (Npgsql/provider-specific support; not a nextorm translation) |
| Projections (entity, DTO, anonymous, record, tuple, scalar; unmapped columns via `SqlFunctions.Column`) | yes | yes | yes |
| Predicates (`WHERE`: comparison, `and`/`or`/`!`, arithmetic, bitwise/shift) | yes | yes | yes |
| Null-safe comparison (`IS [NOT] DISTINCT FROM`; `SqlFunctions.Sql.is_distinct_from` / `is_not_distinct_from`) | yes (native on PostgreSQL, SQLite and MySQL/MariaDB; emulated on SQL Server and ClickHouse) | yes (`Sql.Is[Not]DistinctFrom`; provider coverage varies) | no |
| Joins (`INNER`/`LEFT`/`RIGHT`/`FULL`/`CROSS`, derived-table joins, up to 8 sources) | yes (`FULL JOIN` not on MySQL/MariaDB) | yes | partial (`RIGHT`/`FULL` need a workaround) |
| Named join aliases (`Alias.<Name>`) | yes (SQL-provider only) | no | no |
| `APPLY` / `LATERAL` | yes (gated off where the engine has no lateral source) | yes | partial |
| ClickHouse join strictness (`ANY`/`ALL`/`ASOF`) and `GLOBAL` | yes | yes | no |
| Subqueries (`FROM`, scalar, correlated `EXISTS`/`IN`/`ANY`/`ALL`) | yes (in-memory evaluates depth one) | yes | yes |
| `IN` over a list/array | yes | yes (`Contains`; no dedicated ClickHouse `GLOBAL IN`) | yes |
| `GROUP BY` / `HAVING` / aggregates (`FILTER`, ClickHouse `-If`, statistical/quantile/ordered families) | yes | partial (`Sql.Window` supports statistical and ordered-set functions and aggregate filters where supported; no dedicated ClickHouse `-If` family) | partial (no `FILTER`, fewer aggregate families) |
| `ROLLUP` / `CUBE` / `GROUPING SETS` / `WITH TOTALS` | yes | partial (no ClickHouse `WITH TOTALS`) | partial |
| `LIMIT n BY expr` | yes on ClickHouse | no | no |
| ClickHouse query modifiers (`FINAL`, `SAMPLE`, `PREWHERE`, `SETTINGS`) | yes | partial (`FINAL` and `SETTINGS` only) | no |
| `ORDER BY` / paging (`LIMIT`/`OFFSET`/`TOP`/`FETCH`) | yes | yes | yes |
| Window functions (`OVER`, ranking, framed aggregates, `lag`/`lead`, percentiles) | yes (named windows, `GROUPS`/`EXCLUDE`) | partial ([`Sql.Window`](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md) supports `GROUPS`/`EXCLUDE` on PostgreSQL and SQLite; no named `WINDOW` declarations) | partial |
| Set operations (`UNION`/`UNION ALL`/`INTERSECT`/`EXCEPT`, `ALL` where the engine has it) | yes | yes | yes |
| `DISTINCT ON` / `WITH TIES` / `TABLESAMPLE` | yes (per provider) | partial ([`DistinctBy`](https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/Linq/DistinctByMethodTests.cs#L488-L521) emits PostgreSQL `DISTINCT ON` for compatible queries; `TakeHints.WithTies` on SQL Server and ClickHouse; no dedicated `TABLESAMPLE` API) | no |
| CTEs (recursive, typed `AsCte`/`AsRecursiveCte`; PostgreSQL data-modifying CTEs) | yes | partial (`AsCte`/`GetCte`; no PostgreSQL data-modifying CTE source) | partial (no data-modifying CTEs) |
| Extreme-row selection (`SelectWhereMax`/`SelectWhereMin`) | yes | partial (window functions + `OrderBy`/`Take`) | partial (`OrderBy`+`First`) |
| Per-query source overrides (table/schema/database/server) | yes | yes (`TableName`/`SchemaName`/`DatabaseName`/`ServerName`, provider permitting) | partial (model-level) |
| Runtime mapping variant (per-command table/schema/column names and parameter prefix, chosen from a key) | yes (`IEntityVariantResolver` + `IEntityMetadataProvider`, explicit variant on `From` or `CreateMergeBuilder`, metadata, plans and parameter prefixes isolated per variant) | partial (a per-connection `MappingSchema` renames tables and columns; no per-command variant and no per-variant plan isolation) | partial (database per tenant only by choosing the connection string per `DbContext` instance, and switching it needs a `Transient` lifetime; schema per tenant is documented as unsupported; no renaming at query time) |
| Routing a statement to a server by entity type (structure and data rules, host pinning, transactions on a routed host) | yes (`[RouteTo]`, `RouteNamespace`/`RouteAssembly`, a custom `IEntityRouteResolver`, `RoundRobinTopology`, `PinHost`, `IRoutedTransactionManager`) | no (the connection is fixed per `DataConnection` instance; no per-type rules) | partial (a connection string per `DbContext` instance; no per-entity rules and no routing inside one context) |
| Sharding (bucket placement across servers and per-bucket fan-out) | yes (consistent-hash bucket ring over shards, a connection per shard, `AcrossBuckets()` returning one result vector per bucket with no client-side merge) | no | no (provider-level multi-host load balancing, e.g. Npgsql `Load Balance Hosts` / `Target Session Attributes`, picks a host when a connection opens and is not routing) |
| Temporal tables (`FOR SYSTEM_TIME`) | yes (SQL Server, MariaDB) | partial (SQL Server `TemporalTable*` hints; no dedicated MariaDB temporal API) | partial (SQL Server only) |
| Row locking (`FOR UPDATE`/`FOR SHARE`, `NOWAIT`/`SKIP LOCKED`) | yes | yes | no (raw SQL only) |
| Query / table / index hints | yes | partial | no (raw SQL or an interceptor) |
| Raw SQL (whole query, composable source, raw commands with parameters/output parameters/multiple result sets) | yes | yes | yes |
| Read batch with multiple result sets from one call | yes ([prepare and reuse a typed batch](../guide/25-sql-batch.md#prepare-a-batch-for-repeated-execution); PostgreSQL, SQL Server, MySQL, MariaDB, SQLite) | yes (`QueryMultipleAsync` with raw SQL; no compiled LINQ batch) | no (use the database driver directly) |
| Stored procedures (`ExecuteProcedure`, `CommandType.StoredProcedure`) | yes (SQL Server, PostgreSQL, MySQL/MariaDB) | yes | yes |
| Result-set streaming (LOB stream, `ToDataReader`) | yes (LOB behavior depends on the provider) | partial (`ExecuteReader` for raw commands; no LINQ-to-reader or dedicated LOB terminal) | partial (raw reader) |
| Result-set export to a stream (JSON, CSV) | yes | partial (client serialization) | partial (client serialization) |
| `CASE WHEN` / ternary / `switch`, `COALESCE`, numeric `CAST` | yes | yes | yes |
| String / math / date scalar functions, `LIKE`, concatenation, `NULLIF` | yes | yes | yes |
| CLR `Regex` (`IsMatch`/`Replace`, constant pattern) | yes (PostgreSQL, MySQL/MariaDB, ClickHouse, SQLite, SQL Server 2025+) | no (no built-in translation for these CLR methods found) | no |
| `string.Format` / interpolation in SQL | yes (culture-invariant subset) | partial | no |
| Date arithmetic (`date_add`/`date_diff`/`date_trunc`/`end_of_month`/`date_from_parts`, `DateTime.Add*`) | yes | yes | yes |
| Full-text search | yes (SQL Server, PostgreSQL, MySQL/MariaDB; SQLite FTS3/4/5 query + `FROM`, FTS5 maintenance builder) | yes | partial |
| Conditional functions (`iif`/`choose`/`multi_if`) | yes | partial (SQL Server `SqlFn.Iif`/`Choose`; no dedicated ClickHouse `multi_if`) | no |
| User-defined scalar functions | yes (`[SqlFunction]`) | yes (`[Sql.Function]` / `[Sql.Expression]`) | yes |
| Table-valued functions | yes (runtime `TvfEntityBuilder<T>` factories) | yes (`TableFunction`; DB TVFs can be scaffolded) | yes |
| Dynamic result schema for table functions | yes | no | no |
| Native `PIVOT` / `UNPIVOT` source | yes (SQL Server) | no | no |
| `FOR JSON` / `FOR XML` | yes (SQL Server) | no (no dedicated query API) | partial |
| XML data-type methods (`.value`/`.query`/`.exist`/`.nodes`) | yes (SQL Server) | no (no dedicated XML method API) | no |
| `GREATEST` / `LEAST` | yes (NULL handling is provider-specific) | partial (provider-dependent binary `Math.Max`/`Math.Min` translation) | partial |
| `STRING_AGG` / `ARRAY_AGG` | yes (`array_agg` on PostgreSQL) | yes | partial |
| Value converters | yes | yes | yes (`HasConversion`) |
| Dynamic columns (`[DynamicColumns]` store) | yes | yes | no (JSON/TPH workarounds) |
| JSON column ↔ object | yes | partial | yes (JSON columns) |
| Duration / interval columns | yes (PostgreSQL `interval` → `TimeSpan` only for representable zero-month values) | yes | partial (provider interval mapping) |
| Native JSON documents | yes on PostgreSQL | partial (`json`/`jsonb` mapping; the PostgreSQL [`@>`][json-contains] and [`#>>`][json-path] examples define their own SQL mappings) | partial (JSON column mapping + Npgsql `EF.Functions.Json*`) |
| JSON scalar functions (`json_value`/`json_query`/`json_modify`, `isjson`) | yes (SQL Server, MySQL/MariaDB) | partial (all four via SQL Server `SqlFn`; no corresponding MySQL/MariaDB suite) | partial |
| String JSON + native-JSON + dictionary functions (ClickHouse) | yes on ClickHouse | no | no |
| Arrays and higher-order array functions (`cardinality`/`array_*`/`@>`/`&&`, `Array(T)`, `ARRAY JOIN`) | yes on PostgreSQL and ClickHouse | partial (PostgreSQL array functions and operators; no dedicated ClickHouse higher-order or `ARRAY JOIN` API) | partial |
| Row values / tuples (`ROW`/`(a, b)`, element access, row comparison) | yes — PostgreSQL `ROW`/`(row).fN` and ClickHouse `tuple`/`tupleElement`; flat `(a, b)` on MySQL/MariaDB/SQLite | yes (`Sql.Row`; emulated where the provider has no native row) | partial |
| Range types and range-over-scalar-columns (`Range<T>`, `Overlaps`, `range_contains`, bound inspection) | yes — native range/multirange on PostgreSQL; a mapped pair of scalar columns (`[RangeColumns]`) elsewhere | partial (provider-native `NpgsqlRange<T>`/multirange mapping only; no portable `Range<T>`/pair) | partial |
| Collation and ordinal string semantics | yes | partial | partial |
| Naming conventions (e.g. snake_case) | yes (opt-in, built-in `SnakeCaseNamingConvention`) | partial (no built-in convention) | partial |
| Identifier quoting | yes (opt-in) | yes (on by default) | yes (always) |
| SQL keyword casing (upper/lower) | yes (opt-in `KeywordCase.Upper`) | no (keywords are emitted in the provider's canonical case) | no |
| `INSERT` / `UPDATE` / `DELETE` / `MERGE` | yes | yes | partial (no `MERGE`) |
| Returning or output of affected rows | yes | yes | partial (`ExecuteUpdate`/`ExecuteDelete` return the affected count; row values via `SaveChanges`) |
| Bulk copy / insert / temporary tables | partial (native `COPY`/`SqlBulkCopy` or chunked `VALUES`, `ToTable`/`ToTempTable` — narrower than linq2db's bulk/temp surface) | yes | partial |
| Table-valued parameters | yes (native SQL Server; array/JSON/`Array(T)`+`arrayJoin` emulation on PostgreSQL, MySQL/MariaDB, SQLite and ClickHouse) | partial (native SQL Server via `DataParameter` and `DataType.Structured`) | no |
| `CREATE TABLE AS SELECT`, temporary tables | yes | partial (`TempTable` can populate from a query using separate create and insert commands) | no |
| `TRUNCATE` | yes (SQLite/in-memory reject) | yes | no (raw SQL only) |
| Optimistic concurrency | partial (explicit token-guarded pattern; no concurrency-token metadata) | yes | yes |
| `OUTPUT ... INTO` | yes (SQL Server) | partial (`…WithOutputInto` writes to a table; does not also return the rows to the caller) | no |
| Transactions (own and enlisted) | yes (SQLite, PostgreSQL, SQL Server, MySQL/MariaDB; ClickHouse and in-memory reject) | yes | yes |
| Savepoints (create / rollback to / release) | yes (through `ITransactionManager`; SQL Server release is a no-op, ClickHouse has none) | partial (use the underlying `DbTransaction`, provider permitting) | yes (`IDbContextTransaction` savepoint methods; provider-dependent) |
| Captured-collection lookup (`dict[column]`, `list[column]`) | yes | no (only `Contains` → `IN`) | no (indexer not translated; client evaluation blocked) |
| Entity class optional (query without a mapped type) | yes | partial | no |
| Navigation properties / associations / eager loading | partial (declarative O2M/M2O/O2O/M2M metadata, `JoinInto`, `LoadWith` eager loading — split or single-query, nested level 2+ with a graph-wide mode and per-level ordering/top-N — and declared-relationship implicit navigation; convention-over-FK inference is absent in linq2db too) | yes (`[Association]`, `LoadWith`) | yes |
| Context configuration, logging and DI | yes | yes | yes |
| Query plan cache | yes | yes (compiled queries, query cache) | yes |
| Explicit reusable buffered query command | yes (`PrepareBuffered()` / `IPreparedBufferedQueryCommand<TResult>`) | no (`CompiledQuery.Compile` produces a delegate) | no |
| Change tracking / identity map | no (by design) | no (explicit DML and optimistic-lock helpers) | yes |
| Migrations | partial (shipped offline workflow — [DDL generation from C# models](../migrations/index.md) with snapshots: initial, incremental, existing-database baseline, sharded sets; apply reviewed SQL with goose — no runtime runner) | partial (schema API; migrations via third-party) | yes |
| Database-first scaffolding | partial ([shipped separate CLI](../advanced/schema-scaffolding.md): live-database generation for SQLite, PostgreSQL, MySQL, MariaDB, and SQL Server; ClickHouse generator from supplied metadata only) | yes ([CLI and T4](https://github.com/linq2db/docs/blob/master/source/articles/CLI.md)) | yes ([CLI and Visual Studio Package Manager Console](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/)) |
| EF Core integration | yes (read-only MVP, `nextorm.entityframeworkcore`) | yes (`linq2db.EntityFrameworkCore`) | n/a |
| LINQPad driver | yes ([separate driver](../advanced/linqpad-driver.md): dynamic and static modes for SQLite, PostgreSQL, SQL Server, MySQL, MariaDB and ClickHouse; see the matrix for the verification basis per mode) | yes ([LINQPad driver](https://github.com/linq2db/linq2db/tree/master/Source/LinqToDB.LINQPad)) | no |
| Providers | SQL Server, PostgreSQL, MySQL, MariaDB, SQLite, ClickHouse, [libSQL (remote SQL and local replicas)](../connecting-providers/libsql.md), [MongoDB (basic document operations)](../connecting-providers/mongodb.md), read-only [Valkey Search](../connecting-providers/valkey.md), [CSV/XLSX](../connecting-providers/file.md), and [OData v4](../connecting-providers/odata.md), plus built-in in-memory queries | SQL Server, PostgreSQL, MySQL/MariaDB, SQLite, Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, ClickHouse, DuckDB, YDB; see [linq2db 6.5.1 provider families](https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB.CLI/SKILL.md#supported-provider-families) | SQL Server/Azure SQL, SQLite, Azure Cosmos DB for NoSQL, and in-memory from Microsoft; PostgreSQL, MySQL/MariaDB, Oracle, and [MongoDB](https://www.mongodb.com/docs/entity-framework/current/) from other maintainers; see the [EF Core provider catalog](https://learn.microsoft.com/en-us/ef/core/providers/) |
| `SelectMany` / `GroupJoin` | yes (LINQ provider forms with dialect conditions; see [Projections](../guide/02-projections.md#project-through-iqueryable)) | yes (SQL translation) | yes |
| In-memory provider (query-only, registered CLR datasets) | yes | no | partial |
| Connection lifecycle (`IConnectionManager`: supplied vs owned, reuse, disposal) | yes | yes | yes |
| Extensibility (dialect, `[SqlFunction]`/`TvfEntityBuilder<T>` factories, interceptors, global query filters, raw SQL; plus **query components** — reusable structural operators added by third parties without friend access, keeping the plan cache and parameter binding) | yes (query components) | partial (`Sql.Ext`/`Sql.Function`/interceptors; no structural component contract) | partial (interceptors, global filters; no structural component contract) |
| Entity access policy (entity-level operation authorization for mapped entity types and CRUD operations required by a SQL command) | yes ([`IEntityAccessPolicy`](../advanced/entity-access.md); opaque SQL governed by the raw SQL policy) | partial ([interceptors](https://linq2db.github.io/articles/general/interceptors.html) and [query filters](https://github.com/linq2db/linq2db/wiki/releases-and-roadmap); custom authorization required) | partial ([interceptors](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors) and [query filters](https://learn.microsoft.com/en-us/ef/core/querying/filters); custom authorization required) |
| Process-wide raw SQL prohibition | yes ([`ConfigureRawSqlPolicy`](../guide/14-raw-sql.md#disable-raw-sql-execution); SQL contexts only) | partial (custom enforcement via interceptors; no dedicated policy switch) | partial (custom enforcement via interceptors; no dedicated policy switch) |
| **Total** | 82 / 5 / 1 | 41 / 32 / 15 | 27 / 33 / 27 |

## Where Nextorm leads

The matrix shows which APIs differ and which constructs both libraries cover:

- Named window declarations, PostgreSQL data-modifying CTEs, MariaDB temporal tables, and ClickHouse
  clauses such as `LIMIT BY`, `PREWHERE`, and `WITH TOTALS`. Both libraries cover core joins, recursive
  CTEs, window functions, and SQL Server temporal queries, subject to provider limits.
- Unmapped columns (`SqlFunctions.Column`), named join aliases (`Alias.<Name>`) and per-query source
  overrides — each folded into the plan key.

- **Multi-tenancy and sharding without a second model.** For a key, a runtime mapping variant can
  rename
  the table, schema, columns, and parameter prefix. It isolates metadata, plans, and parameter
  prefixes
  by variant. Pass the variant to `From` or `CreateMergeBuilder`, or configure a resolver on the context.
  Sharding
  can then place the same entity type across servers. linq2db renames through a per-connection
  `MappingSchema`; EF Core documents tenant-column/`HasQueryFilter` and model-per-tenant patterns.
  Neither
  provides a per-command variant or ships sharding.
- `SelectWhereMax`/`SelectWhereMin` as a dedicated extreme-row operator, lowered to the native strategy on
  PostgreSQL and ClickHouse; linq2db composes window functions plus `OrderBy`/`Take`.
- `[JsonColumn]` with Auto/Native/Text storage — a mapping linq2db does not provide.
- A complete, explicit write surface: `INSERT`/`UPDATE`/`DELETE`/full `MERGE`, generated keys and returned
  rows, key upsert, bulk insert, `CREATE TABLE AS SELECT`/temporary tables, PostgreSQL data-modifying CTEs and
  transactions — all explicit commands, with no change tracking and no `SaveChanges`.
- Declarative relationships and eager loading: O2M/M2O/O2O/M2M via `JoinInto`, plus `LoadWith` (split-query by
  default, opt-in single-query, nested level 2+, per-parent ordering/top-N) and declared-relationship implicit
  navigation, with global query filters applied to children at every level.
- An EF Core integration package (`nextorm.entityframeworkcore`) sharing the EF connection, model mapping and
  transaction.
- **Entity access policies.** `IEntityAccessPolicy` allows or denies each operation by `(entityType, operation)`
  before any SQL executes or results are returned — statically, process-wide, or dynamically per context
  (`AddEntityAccessPolicy(...)`, including via DI), alongside the process-wide raw SQL prohibition
  (`ConfigureRawSqlPolicy`). linq2db and EF Core offer no such decision point: authorization there is custom
  code in interceptors / query filters. See [Entity access authorization](../advanced/entity-access.md).
- **Zero-config NativeAOT migration.** For the tested providers (SQLite, PostgreSQL, SQL Server,
  MySQL, MariaDB, and ClickHouse) on .NET 11 `linux-x64`, the only consumer change is
  `PublishAot=true`. No compiled model, precompilation step,
  analyzer/interceptor opt-in, entity or query registration, linker descriptor, or root is needed.
  EF Core requires a compiled model and interceptor-based query precompilation, and rejects
  dynamically
  composed queries. Dapper requires `Dapper.AOT`, `[module: DapperAot]`, an `InterceptorsNamespaces`
  opt-in, and statically known SQL. linq2db does not officially support NativeAOT.

  On a 13 GB SQLite reporting app, Nextorm published natively with no source changes (8.2 MB, 0.12
  s,
  30 MB RSS); EF Core needed 17.3 MB / 0.23 s / 42 MB after two code-generation workarounds.
  NativeAOT supports representative query, write, and raw SQL scenarios across all six providers.
  The EF Core bridge requires JIT.
  The advantage is the migration contract, not full AOT feature parity. See the [NativeAOT
  guide](../infrastructure/05-nativeaot.md).
- Cross-provider row values, portable range-over-scalar-pairs (`[RangeColumns]`), index hints, configurable
  keyword casing, full-text search including the SQLite FTS3/4/5 query surface and the FTS5
  maintenance/control builder, and CLR `Regex` translation.
- Two reuse paths (implicit plan cache and explicit `PrepareBuffered()`), query parametrisation and a low-allocation
  design benchmarked at or above Dapper, EF Core and linq2db on the shipped scenarios.

## Interface entities without an implementation class

In Nextorm, declare a flat interface and use it as the entity type in `From<T>()`. The source
generator creates the implementation at compile time, so you don't write or register a class.
You can also use the interface as the whole-row result of `Returning()` where the provider
supports that operation. The SQLite NativeAOT test verifies that an interface query returns the
same IDs as an equivalent class query; it doesn't establish NativeAOT support for every
provider or query shape. See [Query an interface entity](../getting-started/03-entities-and-metadata.md#query-an-interface-entity).

The distinction is when and what the library generates, not whether you can use an interface:

| Library | How it handles interface results |
|---|---|
| linq2db | The [documented interface query](https://github.com/linq2db/linq2db/wiki/Linq-To-DB-6) starts from a concrete mapped entity and accesses members through its interface. This pattern doesn't generate an implementation from the interface alone. |
| EF Core | The [model rejects interfaces as entity types](https://github.com/dotnet/efcore/blob/main/src/Shared/SharedTypeExtensions.cs#L42-L51). [NativeAOT query precompilation](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries) generates query and materialization code, not an entity class for an interface. |
| Dapper.Contrib | [`Get<T>()` and `GetAll<T>()`](https://github.com/DapperLib/Dapper.Contrib/blob/main/src/Dapper.Contrib/SqlMapperExtensions.cs#L185-L260) can read rows into an interface without a user-defined class. The library [creates the implementing proxy at runtime using `Reflection.Emit`](https://github.com/DapperLib/Dapper.Contrib/blob/main/src/Dapper.Contrib/SqlMapperExtensions.cs#L553-L598). |
| Dapper.AOT | Generates the row mapper at compile time. The [result type needs a usable constructor or factory](https://github.com/DapperLib/DapperAOT/blob/main/docs/rules/DAP050.md); the mapper doesn't generate an implementation from an interface alone. |
| NHibernate | [Interface proxies rely on mapped classes](https://nhibernate.info/doc/nhibernate-reference/persistent-classes.html#persistent-classes-poco-sealed). [Dynamic models](https://nhibernate.info/doc/nhibernate-reference/persistent-classes.html#persistent-classes-dynamicmodels) can omit the class, but use a dictionary or `dynamic` rather than a typed interface. |

This comparison is based on documentation and source code, not cross-library execution tests.

## Database-first workflows

If the database schema already exists, compare what each tool generates and how you rerun it:

- **Nextorm** generates attributed C# classes and a `RepositoryContext` with typed repositories
  over the application's `IDataContext`. The [separate CLI](../advanced/schema-scaffolding.md)
  accepts filters and JSON configuration; it doesn't generate stored procedure or table-valued
  function wrappers. The ClickHouse generator consumes supplied metadata outside the CLI.
  See the [SQLite walkthrough](../getting-started/05-existing-database.md) to install and run the
  tool from NuGet.org.
- **linq2db** generates a data context and mapped entities. Its [CLI](https://github.com/linq2db/docs/blob/master/source/articles/CLI.md)
  supports JSON configuration, generation of routine mappings such as table-valued functions
  where supported, and customization through an assembly or T4.
- **EF Core** generates entity classes and a `DbContext`, and can infer relationships from
  foreign keys. Its [reverse engineering guide](https://learn.microsoft.com/en-us/ef/core/managing-schemas/scaffolding/)
  explains how to keep custom code outside regenerated files.
  [EF Core Power Tools](https://github.com/ErikEJ/EFCorePowerTools/wiki/Reverse-Engineering)
  is a separate project that adds a Visual Studio wizard and saved configuration for repeat runs.
- **Dapper** [maps query results](https://github.com/DapperLib/Dapper#execute-a-query-and-map-it-to-a-list-of-typed-objects)
  to types you provide or to dynamic objects. Its core package doesn't generate models from a
  database schema.

## Writes and schema management

These scope differences affect how you write and deploy an application:

- **Change tracking and identity map**: every write stays an explicit command; there is no `SaveChanges` and
  no automatic change tracking. linq2db also uses explicit writes; optimistic locking doesn't imply
  change tracking or an identity map.
- **DDL / schema management**: linq2db ships `CreateTable`/`DropTable` and a schema API; Nextorm mutates the
  schema only through `CREATE TABLE AS SELECT` — ad-hoc DDL goes through `ExecuteRaw` (out of scope).

SQL providers support correlated subqueries at arbitrary nesting depth. The in-memory provider
evaluates
depth-one correlated scalar, aggregate, `EXISTS`, and `IN` forms once per outer row. It rejects only
deeper
forms: an outer reference in the inner projection or `ORDER BY`, correlated `GROUP BY` or `HAVING`,
and an
async inner source.

## Architecture differences

| Aspect | Nextorm | linq2db |
|---|---|---|
| Model | Query builder and mapper without change tracking, with a full explicit write surface (`INSERT`/`UPDATE`/`DELETE`/`MERGE`), bulk insert and transactions | Explicit CRUD ORM with associations; no automatic change tracking |
| Entity requirement | Entity class optional — mapped via attributes/fluent/conventions, or none at all with `From("table")` + `TableAlias` | A mapped class required (attributes, fluent or convention) |
| Reuse | Implicit plan cache and `PrepareBuffered()` | Compiled queries, query cache |
| Result consumption | First-class non-materialising terminals on the query: single-column LOB streaming (`ToStream`/`ToTextReader`), a caller-owned `DbDataReader` (`ToDataReader`) and JSON/CSV export (`WriteJson`/`WriteCsv`) that stream rows without constructing `TResult` | Typed queries support streaming mapped results. `ExecuteReader`/`DataReaderWrapper` provides raw reader access without materialising entities; no dedicated LOB or JSON/CSV query terminals |

## Summary

For a workload centered on reading, reporting, or explicit writes over an existing schema, use the
rows above to check the required constructs and target-provider limits; the totals alone do not
determine fit. Compare provider-specific function families, ClickHouse constructs, row values, and
table-valued functions for your workload. Nextorm also offers configurable SQL output: identifier quoting, naming
conventions, and keyword casing are opt-in and can be overridden per command.

The benchmark results show a smaller allocation footprint and results at or above Dapper,
EF Core, and linq2db on the shipped SQLite scenarios; they do not predict every workload. Within the
verified NativeAOT surface, Nextorm requires only `PublishAot=true`, while EF Core needs a compiled
model and precompilation, and Dapper needs an opt-in AOT package. Compare the database-first workflows
if you need generated mappings for an existing schema. For example, linq2db can generate
table-function mappings, and EF Core can scaffold an EF model that supports change tracking and
migrations.

## See also

- [Provider features](provider-features.md) — per-engine API breadth against linq2db.
- [Benchmarks](benchmarks.md) — the shipped scenarios.
- [Limitations and out-of-scope features](../advanced/limitations.md).
- [Provider overview](../connecting-providers/overview.md).
- [Joins](../guide/04-joins.md) — `CrossApply`/`OuterApply`.
- [Range columns](../guide/27-range-columns.md) — a `Range<T>` stored as a pair of scalar columns.
- [Query hints](../guide/15-query-hints.md).

[json-contains]: https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/DataProvider/PostgreSQLTests.cs#L2859-L2874
[json-path]: https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/Linq/ExpressionsTests.cs#L983-L997
