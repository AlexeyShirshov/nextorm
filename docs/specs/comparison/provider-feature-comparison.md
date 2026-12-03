# nextorm vs linq2db: per-provider feature comparison

Internal engineering spec. Original comparison: 2026-10-04. linq2db baseline: released `v6.5.1`.

## Purpose

[Capabilities](../../comparisons/capabilities.md) compares the libraries at the cross-provider construct level.
This document answers a narrower question: **for each SQL engine both libraries support, how
wide is the provider-specific API surface?** The goal is to test the claim that nextorm covers
provider-specific features more broadly than linq2db.

Method: Nextorm evidence comes from its dialects, `SqlFunctions.<Provider>` libraries, and guides.
For linq2db, start with the [released API inventory][l2-api] and check the [tagged provider source][l2-tag]
for SQL lowering and version gates. A test-only extension, generic SQL mapping, or raw SQL example
is not a shipped implementation of the feature it demonstrates. These are source checks.

**Out of scope:** NativeAOT. It is a cross-provider contract, not a per-engine API surface; the
zero-config AOT comparison lives in `docs/infrastructure/05-nativeaot.md`, the reference app in
`examples/nextorm.examples.oc-report`, and the public pages under `docs/comparisons/`.

## Legend

- `yes` — first-class provider API present.
- `partial` — the built-in API covers part of the row or provides a named alternative.
- `no` — no dedicated provider API found.
- `n/a` — feature does not exist on that engine.
- Each status table ends with a `Total` row summing its `yes`/`partial`/`no`/`n/a` cells per library column.

## Provider footprint

| Engine | nextorm | linq2db |
|---|---|---|
| SQLite | yes (`src/nextorm.sqlite`) | yes (`Source/LinqToDB/DataProvider/SQLite`) |
| SQL Server | yes (`src/nextorm.sqlserver`) | yes (`Source/LinqToDB/DataProvider/SqlServer`) |
| PostgreSQL | yes (`src/nextorm.postgres`) | yes (`Source/LinqToDB/DataProvider/PostgreSQL`) |
| MySQL | yes, own provider (`src/nextorm.mysql`) | yes (`Source/LinqToDB/DataProvider/MySql`) |
| MariaDB | yes, own provider (`src/nextorm.mariadb`) | yes (shared MySQL provider, `MySqlVersion.MariaDB10`) |
| ClickHouse | yes, own provider (`src/nextorm.clickhouse`) | yes (Octonica/Driver/MySql), `Source/LinqToDB/DataProvider/ClickHouse` |
| In-memory object context | yes (`src/nextorm.core` in-memory context) | no provider |
| Oracle / Firebird / DB2 / SAP HANA / Informix / Sybase / Access / SQL CE / DuckDB / Ydb | no | yes |
| **Total** (8 rows) | yes 7<br>no 1 | yes 7<br>no 1 |

linq2db does not ship an in-memory object provider.

## Key finding

**nextorm covers provider-specific features more broadly.** Across the six SQL engines both libraries
support, nextorm exposes a dedicated provider-specific API on a wider set of surfaces than linq2db — a
per-provider scalar-function library for every engine, the ClickHouse clause/aggregate/table-function/
tuple/native-JSON surface, PostgreSQL full-text/regex/`jsonb_path_*`/range/data-modifying CTE/table
functions, SQL Server XML methods and `PIVOT`, MySQL/MariaDB JSON/regex/sequences, and SQLite
JSON1/regex/aggregates/LOB — all wired to the query builder rather than raw SQL
(see the per-provider sections and Net assessment).

This is a statement about **per-engine feature depth, not the number of engines**: linq2db connects to
more database products (it adds Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE,
DuckDB and Ydb), while nextorm adds an in-memory object context and splits MySQL/MariaDB into separate
providers. linq2db is ahead on SQL Server scalar-function breadth and hint variety (residual gap
[#182](https://github.com/AlexeyShirshov/nextorm/issues/182)). SQLite full-text **query + FROM**
shipped in [#181](https://github.com/AlexeyShirshov/nextorm/issues/181) and the **FTS5 maintenance/control**
command builder (`automerge`/`crisismerge`/`merge`/`optimize`/`rebuild`/`integrity-check`) in
[#195](https://github.com/AlexeyShirshov/nextorm/issues/195)/[#196](https://github.com/AlexeyShirshov/nextorm/issues/196);
linq2db keeps only FTS3/FTS4 maintenance and the FTS5 `delete`/`delete-all`/`pgsz`/`usermerge` commands.

## How linq2db models provider specifics

linq2db exposes provider-specific query features through per-provider static extension classes:

- `Source/LinqToDB/DataProvider/PostgreSQL/PostgreSQLExtensions.cs`, `PostgreSQLHints.cs`
- `Source/LinqToDB/DataProvider/SqlServer/SqlServerExtensions.cs`, `SqlFn.cs`, `SqlServerHints.cs`
- `Source/LinqToDB/DataProvider/MySql/MySqlExtensions.cs`, `MySqlHints.cs`
- `Source/LinqToDB/DataProvider/SQLite/SQLiteExtensions.cs`, `SQLiteHints.cs`
- `Source/LinqToDB/DataProvider/ClickHouse/ClickHouseSpecificExtensions.cs`, `ClickHouseHints.cs`

plus provider-agnostic DML in `Source/LinqToDB/LinqExtensions/LinqExtensions.{Insert,Update,Delete,Merge}.cs`
and `Sql.Window` for inline `OVER (...)` expressions. The [v6.5.1 window matrix][l2-windows]
lists provider gates for `GROUPS`, `EXCLUDE`, and percentiles. Raw SQL and custom mappings can be
alternatives where a dedicated method is absent.

---

## PostgreSQL

| Feature | nextorm | linq2db | nextorm evidence | linq2db evidence |
|---|---|---|---|---|
| PostgreSQL pgvector values and operations | yes | no | `PgVector`, `PgHalfVector`, `PgSparseVector`, `PgBit`; `vector[]`/`halfvec[]`/`sparsevec[]`/`bit[]`; LINQ marker translation for `<->`, `<=>`, `<#>`, `<+>`, `<~>`, `<%>`, `+`, `-`, `*`, `||`, `vector_dims`, `vector_norm`, `l2_norm`, `l2_normalize`, `subvector`, `binary_quantize`, `hamming_distance`, `jaccard_distance`; `EntityBuilder.VectorSearch` reuses the pgvector distance-operator path | No dedicated PostgreSQL pgvector type, operator, function, or nearest-neighbor API in the [shipped inventory][l2-api]. |
| Unified PostgreSQL vector search | yes | no | `EntityBuilder.VectorSearch` uses the pgvector distance path | No dedicated nearest-neighbor API in the [shipped inventory][l2-api]. |
| Arrays + `ANY`/`ALL` quantifiers | yes | partial | `PostgresDialect.cs:297`; `SqlFunctions.Postgres.cs:19-103` | `PostgreSQLExtensions.cs` (`ARRAY_*`, `CARDINALITY`, `ValueIs*ToAny`, `&&`, `@>`, `<@`); no corresponding `ALL` array helpers |
| Range / multirange (operators, mapping) | yes | partial | `PostgresDialect.cs:301,182-187`; `SqlFunctions.Postgres.cs:738-1148` | type mapping only; no range operators in `PostgreSQLExtensions.cs` |
| Full-text `tsvector`/`tsquery` | yes | no | `PostgresDialect.cs:428,431,465`; `SqlFunctions.Postgres.cs:519-563` | no `to_tsvector`/`tsquery` API found in `PostgreSQLExtensions.cs` |
| Regex (`~`, `~*`, `regexp_replace`) | yes | no | `PostgresDialect.cs:553,556,560` | no regexp API found |
| JSONB + `jsonb_path_*` | yes | partial | `PostgresDialect.cs:344`; `SqlFunctions.Postgres.cs:105-270,227-245,700-704` | `json`/`jsonb` type mapping only; no `jsonb_path_*` API |
| Data-modifying CTE (`WITH x AS (INSERT ... RETURNING ...)`) | yes | no | `PostgresDialect.cs:73`; `DataContextExtensions.cs:1595`; `Builders/MutationCteQuery.cs` | no dedicated data-modifying-CTE API found |
| DML `RETURNING` (incl. update/delete join) | yes | yes | `PostgresDialect.cs:61,64,67` | generic `...WithOutput` (`LinqExtensions/LinqExtensions.{Insert,Update,Delete}.cs`) |
| `MERGE` (15+) | yes | yes | `PostgresDialect.cs:97,100,103,106,112` | `LinqExtensions/LinqExtensions.Merge.cs` (`IsUpsertWithMergeLoweringSupported = v15+`) |
| Upsert `ON CONFLICT` | yes | yes | `PostgresDialect.cs:76,91` | `PostgreSQLDataProvider.CreateSqlBuilder` selects `PostgreSQLSqlBuilder` or its `PostgreSQL12SqlBuilder` subclass; both use `ON CONFLICT` for native key upsert |
| Query hints `/*+ ... */` | yes | partial | `PostgresDialect.cs:228,231,234` | subquery table hints only (`PostgreSQLHints.cs`, `FOR UPDATE/SHARE/NOWAIT/SKIP LOCKED`) |
| CTAS / temporary / `ON COMMIT` / `WITH NO DATA` | yes | partial | `PostgresDialect.cs:596-626` | [`TempTable`][l2-temp] creates the table, then inserts query results |
| Bulk copy (`COPY BINARY`) | yes | yes | `PostgresDialect.cs:79` | `PostgreSQLBulkCopy` |
| Sequences + runtime settings (`current_setting`/`set_config`) | yes | no | `SqlFunctions.Postgres.cs:500-510,615-625` | scalar surface is `Version`/`Current*` only (`PostgreSQLExtensions.cs`) |
| Boolean / bit / statistical / regression aggregates, ordered-set percentiles | yes | partial | `PostgresDialect.cs:477-485`; `SqlFunctions.Postgres.cs:565-613` | [Window and ordered-set matrix][l2-windows] confirms statistics, regression, and percentiles; no dedicated `bool_and`/`bool_or` or `bit_xor` method in [shipped API][l2-api] |
| Table-valued parameters (array / `jsonb_to_recordset`) | yes | no | `PostgresDialect.cs:88,316`; `SqlFunctions.Postgres.cs:716,728` | no TVP support (`SqlProviderFlags`) |
| Named windows / `GROUPS` / `EXCLUDE` | yes | partial | `PostgresDialect.cs:369,372,375` | [Window matrix][l2-windows] confirms `GROUPS`/`EXCLUDE`; no named `WINDOW` |
| `DISTINCT ON`, `TABLESAMPLE`, `WITH TIES` | yes | partial | `PostgresDialect.cs:437,451,590` | [`DistinctBy` SQL tests][l2-distinct] cover compatible `DISTINCT ON`; PostgreSQL has no dedicated `TABLESAMPLE` or `WITH TIES` API in this release |
| Table functions / set-returning functions (`generate_series`, `unnest`, `regexp_matches`, `regexp_split_to_table`, `jsonb_array_elements(_text)`, `jsonb_each(_text)`, `jsonb_object_keys`, `jsonb_path_query`, `ts_stat`) | yes | partial | `SqlFunctions.Postgres.cs:628+` (`[SqlTableFunction]` on `PostgresFunctions`; row shapes `SqlFunctions.cs:105-199`), auto-mapped as a `FROM` source | `PostgreSQLExtensions.cs` (`Unnest`, `UnnestWithOrdinality`, `GenerateSeries`, `GenerateSubscripts`); no `jsonb_*`/`regexp_matches`/`ts_stat` helper |
| Row locking (`FOR UPDATE` / `FOR SHARE`, per-source `OF`, `LockWaitMode`) | yes | yes | `FromOptions.ForUpdate/ForShare` (`DataContext/FromOptions.cs:182-214`); `ISqlDialect.Lock` / `ILockRenderer` | `PostgreSQLHints.generated.cs` (`ForUpdateHint`, `ForNoKeyUpdate*`, `ForShare*`, `ForKeyShare*`, plus `*NoWait`/`*SkipLocked`) |
| Session/server identity (`pg_backend_pid`, `inet_server_addr/port`, `inet_client_addr/port`) | yes (5; `connection_id`/`user` are MySQL/ClickHouse-only) | no dedicated API found | `SqlFunctions.cs:464,472,479,486,493`; `PostgresDialect.cs:638` | `PostgreSQLExtensions.cs` exposes only `Version`/`Current*` |
| **Total** | yes 22<br>partial 0<br>no 0<br>n/a 0 | yes 5<br>partial 9<br>no 8<br>n/a 0 | — | — |

Nextorm adds pgvector, full-text, regex, `jsonb_path_*`, range operators, data-modifying CTEs,
sequences/settings, and table-valued parameters. Both expose statistical and ordered-set functions.

---

## SQL Server

| Feature | nextorm | linq2db | nextorm evidence | linq2db evidence |
|---|---|---|---|---|
| `OUTPUT` / `OUTPUT ... INTO` | yes | yes | `SqlServerDialect.cs:27,39`; `MakeOutputInto` | generic `InsertWithOutput` family; `Output*UseSpecialTable` flags |
| `MERGE` (branches, `BY SOURCE`) | yes | yes | `SqlServerDialect.cs:116-134` | `LinqExtensions.Merge.cs` (2008+) |
| Hints (table/query/join/tables-in-scope/index) | yes | yes (wider) | `SqlServerDialect.cs:260,267,293,300,723` | `SqlServerHints.cs` + generated; typed `WithIndex/WithForceSeek/OptionOptimizeFor/...` |
| Temporal `FOR SYSTEM_TIME` | yes | yes | `SqlServerDialect.cs:244,247` | `SqlServerHints.cs` (`TemporalTableAll/AsOf/FromTo/...`) |
| `FOR JSON` / `FOR XML` | yes | no | `SqlServerDialect.cs:306,324`; `QueryCommand.TResult.cs:978,1000` | no dedicated query extension in [shipped API][l2-api] |
| XML data-type methods (`.value`/`.query`/`.exist`/`.nodes`) | yes | no | `SqlServerDialect.cs:231,812-820`; `SqlFunctions.SqlServer.cs:95-132` | no dedicated XML method API in [shipped API][l2-api] |
| `OPENJSON` / `STRING_SPLIT` / `CONTAINSTABLE` / `FREETEXTTABLE` | yes | partial | `SqlFunctions.SqlServer.cs:142,155,167,174` | `SqlFn.OpenJson`, `SqlServerExtensions.ContainsTable`/`FreeTextTable`; no `STRING_SPLIT` helper in [shipped API][l2-api] |
| Native `PIVOT` / `UNPIVOT` | yes | no | `SqlServerDialect.cs:250`; `SqlServerEntityBuilderExtensions.cs:31,60` | no dedicated PIVOT/UNPIVOT API found |
| Full-text `contains` / `freetext` | yes | yes | `SqlServerDialect.cs:234,237` | `SqlServerExtensions.cs` (`CONTAINS`/`FREETEXT`, `CONTAINSTABLE`/`FREETEXTTABLE`) |
| Text JSON (`json_value`/`json_query`/`json_modify`/`isjson`) | yes | yes | `SqlServerDialect.cs:224,227` | `SqlFn.JsonValue`/`JsonQuery`/`JsonModify`/`IsJson` |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`, 2025+) | yes | no | `SqlServerDialect.cs:438,441,445` | no regexp API found |
| Native TVP | yes | yes | `SqlServerDialect.cs:64` | `DataType.Structured` → `SqlDbType.Structured` |
| Bulk copy + `SqlBulkCopyOptions` | yes | yes | `SqlServerDialect.cs:55` | `SqlServerBulkCopy` |
| Stored procedures | yes | yes | `SqlServerDialect.cs:61` | `QueryProc`/`ExecuteProc` |
| Window percentiles (`WITHIN GROUP ... OVER`) | yes | yes | `SqlServerDialect.cs:365` | [`Sql.Window`, SQL Server 2012+][l2-windows] |
| Provider scalar-function breadth | yes | yes | `SqlFunctions.SqlServer.cs`; see the historical target list below | `SqlFn.cs`: a broad dedicated T-SQL catalogue, including metadata, date/time, JSON, and vector functions |
| Sequences (`NEXT VALUE FOR`) | yes | yes | `SqlFunctions.SqlServer.cs:339,346` (`next_value_for`/`nextval`, [#218](https://github.com/AlexeyShirshov/nextorm/issues/218)) | `SqlFn.cs` `NextValueFor` (`[Sql.Extension(ProviderName.SqlServer, "NEXT VALUE FOR {sequence_name}", ...)]`) |
| Row locking (`ForUpdate`/`ForShare`, `LockWaitMode` → `with (updlock)`/`with (holdlock)`, `nowait`/`readpast`) | yes | yes | `FromOptions.ForUpdate/ForShare` (`DataContext/FromOptions.cs:182-214`); `docs/connecting-providers/sqlserver.md:317` ([#216](https://github.com/AlexeyShirshov/nextorm/issues/216)) | `SqlServerHints.generated.cs` (`WithUpdLock`/`WithHoldLock`/`WithNoLock`/`WithRowLock`/`WithPagLock`/`WithTabLock`/…, table + in-scope) |
| Session/server identity (`@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`, `SUSER_NAME`, `ORIGINAL_LOGIN`) | yes (6, gated by `ISqlServerFunctions.SupportsSessionIdentity`) | partial | `SqlFunctions.SqlServer.cs:23,30,39,46,53,60`; `SqlServerDialect.cs:773,1037`; `DialectCapabilities.cs:739` | `SqlFn.ServerName`/`HostID`/`HostName`/`AppName`; no dedicated `SUSER_NAME` or `ORIGINAL_LOGIN` |
| Vector search (`VECTOR_DISTANCE` exact; `VECTOR_SEARCH` approximate) | yes (SQL Server 2025+; selectable grammar) | partial | `EntityBuilder.VectorSearch`; `SqlFunctions.VectorDistance`; `SqlServerVectorSearchSyntax`; approximate search requires `PREVIEW_FEATURES = ON` and a matching vector index | [`SqlFn.VectorDistance`][l2-distance] with `OrderBy` and `Take` for exact search; no dedicated `VECTOR_SEARCH` |
| **Total** | yes 20<br>partial 0<br>no 0<br>n/a 0 | yes 13<br>partial 3<br>no 4<br>n/a 0 | — | — |

Historical Nextorm coverage audit: issue
[#182](https://github.com/AlexeyShirshov/nextorm/issues/182) tracked 61 T-SQL scalars;
that target list is not a count of shipped linq2db 6.5.1 API members ([#182](https://github.com/AlexeyShirshov/nextorm/issues/182)
pinned 51 covered + 10 excluded, where the excluded set was live, mutable connection/session/statement-scope
state rather than per-row query scalars). [#219](https://github.com/AlexeyShirshov/nextorm/issues/219) opened the
identity subset (`@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`, `SUSER_NAME`, `ORIGINAL_LOGIN`) and
[#248](https://github.com/AlexeyShirshov/nextorm/issues/248) the remaining seven live-scope names
(`CURRENT_REQUEST_ID`, `CURRENT_TRANSACTION_ID`, `XACT_STATE`, `IDENT_CURRENT`, `MIN_ACTIVE_ROWVERSION`,
`ROWCOUNT_BIG`, `SCOPE_IDENTITY`) as-is, with native semantics and their caveats. Within the reconciled
set the FROMPARTS family is 6 total / 5 newly added and the date family is 13 total / 10 newly added.
Both libraries expose `OPENJSON`, text JSON functions, and `VECTOR_DISTANCE`. Nextorm also exposes
`PIVOT`/`UNPIVOT`, `FOR JSON`/`FOR XML`, XML methods, `STRING_SPLIT`, 2025 regex, and approximate
`VECTOR_SEARCH`.

---

## MySQL / MariaDB

| Feature | nextorm | linq2db | nextorm evidence | linq2db evidence |
|---|---|---|---|---|
| Text JSON (`json_value`/`json_query`/`json_modify`/`isjson`) + mutation | yes | no | `MySqlDialect.cs:202,217,227`; `SqlFunctions.MySql.cs:99-133` | no JSON API found in `MySqlExtensions.cs` |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`) | yes | no | `MySqlDialect.cs:474,477,481` | no regexp API found |
| Full-text `MATCH ... AGAINST` | yes | yes | `MySqlDialect.cs:190,193` | `MySqlExtensions.cs` (only extension: `Match`/`MatchRelevance`) |
| Upsert `ON DUPLICATE KEY UPDATE` + `INSERT IGNORE` | yes | yes | `MySqlDialect.cs:96,98,60,63` | `IsInsertOrUpdateSupported` |
| Index hints `USE`/`FORCE`/`IGNORE INDEX` | yes | yes | `MySqlDialect.cs:531,654-671` | `MySqlHints.generated.cs` (`Table.*`, `Query.*`) |
| Query hints `/*+ ... */` | yes | yes | `MySqlDialect.cs:109,112,115` | `MySqlHints.cs` (`QueryBlockHint`, `SemiJoinHint`, ...) |
| DML `RETURNING` / `OUTPUT` | partial (MariaDB `UPDATE ... RETURNING`, 13.0+, `SupportsUpdateReturning`; MySQL none) | no | `MariaDbDialect.cs:40`; `ISqlDialect.SupportsUpdateReturning` | output flags default false |
| `MERGE` | no | no | n/a | `IsUpsertWithMergeLoweringSupported = false` |
| CTAS / temporary / column list | yes | partial | `MySqlDialect.cs:537-543` | [`TempTable`][l2-temp] creates and populates separately |
| Table-valued parameters (`JSON_TABLE`) | yes | no | `MySqlDialect.cs:57` | no TVP support |
| Window functions (`percent_rank`/`nth_value`) | yes | yes | `MySqlDialect.cs:176,179,182` | [Window matrix][l2-windows]: MySQL 8 and MariaDB |
| Binary UUID helpers (`uuid_to_bin`/`bin_to_uuid`) | yes | no | `SqlFunctions.MySql.cs:138,143` | no API found |
| Provider scalar-function library | yes | partial (thin) | `SqlFunctions.MySql.cs` (257 lines) | `MySqlExtensions.cs` is 109 lines, FTS-only |
| **MariaDB** temporal `FOR SYSTEM_TIME` | yes | no | `MariaDbDialect.cs:79,82` | MariaDB modelled as a MySQL version, no separate extension surface |
| **MariaDB** sequences (`NEXT VALUE FOR`, `nextval`/`setval`/`lastval`) | yes | no | `SqlFunctions.MySql.cs:238-256`; `MariaDbDialect.cs:143-146` | no MariaDB-specific sequence API found |
| **MariaDB** `NVL`/`NVL2`/`ADD_MONTHS`/`MONTHS_BETWEEN`/`TO_CHAR`/`JSON_DETAILED`/`XXH3` | yes | no | `MariaDbDialect.cs:97,108-150`; `SqlFunctions.MySql.cs:145-232` | no dedicated MariaDB API found |
| **MariaDB** `INTERSECT ALL` / `EXCEPT ALL` | yes | yes | `MariaDbDialect.cs:60` | `IntersectAll`/`ExceptAll`, `MySqlDataProvider.IsAllSetOperationsSupported` includes `MariaDB10` |
| Arbitrary-value aggregate (`any` → `ANY_VALUE(x)` on MySQL; MariaDB rejects) | yes | no | `SqlFunctions.cs:554` (`CommonFunctions.any`); `docs/connecting-providers/mysql.md:101`, `mariadb.md:107` | no `ANY_VALUE` API found in `MySqlExtensions.cs` |
| Row locking (`FOR UPDATE`/`FOR SHARE`; MariaDB source-level `OF` unsupported by design, fail-closed) | partial | yes | `FromOptions.ForUpdate/ForShare` (`DataContext/FromOptions.cs:182-214`); [#216](https://github.com/AlexeyShirshov/nextorm/issues/216); `docs/connecting-providers/mariadb.md` | `MySqlHints.generated.cs` (`ForUpdateHint`, `ForUpdateNoWaitHint`, `ForUpdateSkipLockedHint`, `ForShareHint`, `ForShare*`) |
| Session/server identity (`CONNECTION_ID()`, `USER()`) | yes (2; MariaDB inherits the MySQL surface) | no dedicated API found | `SqlFunctions.cs:501,509`; `MySqlDialect.cs:580` | `MySqlExtensions.cs` is FTS-only |
| **Total** | yes 17<br>partial 2<br>no 1<br>n/a 0 | yes 7<br>partial 2<br>no 11<br>n/a 0 | — | — |

Both expose window functions and MariaDB set operations with `ALL`. Nextorm adds JSON, regex,
UUID helpers, table-valued parameters, and MariaDB temporal and sequence APIs.

---

## SQLite

| Feature | nextorm | linq2db | nextorm evidence | linq2db evidence |
|---|---|---|---|---|
| LOB streaming via `rowid` locator | yes | no | `SqliteDialect.cs:15,18` | no LOB/Npgsql-style streaming API found |
| DML `RETURNING` | yes | yes | `SqliteDialect.cs:32` | `IsUpdateOutputRowsSupported = true` (3.35+) |
| Upsert `ON CONFLICT DO UPDATE` / `DO NOTHING` + `INSERT OR IGNORE` | yes | yes | `SqliteDialect.cs:83,88,90` | `SQLiteSqlBuilder` lowers upsert to `ON CONFLICT`; `SQLiteBulkCopy` uses `INSERT OR IGNORE` for `ConflictAction.Ignore` |
| Index hints `INDEXED BY` / `NOT INDEXED` | yes | yes | `SqliteDialect.cs:361,416-431` | `SQLiteHints.cs` (`IndexedByHint`, `NotIndexedHint`) |
| JSON1 (`json()`/`jsonb()`/`json_extract`, `->`/`->>`, `json_each`/`json_tree`) | yes | no | `SqlFunctions.Sqlite.cs:187-273` | no JSON API found in `SQLiteExtensions.cs` |
| Regex (`regexp`/`regexp_replace`) | yes | no | `SqliteDialect.cs:213,216`; `SQLiteFunctions.cs:42-46` | no regexp API found |
| Custom aggregates (`stdev`/`stdevp`/`var`/`varp`) | yes | no | `SQLiteFunctions.cs:23-37` | no statistical aggregate API |
| Named windows / `GROUPS` / `EXCLUDE`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial | `SqliteDialect.cs:153,156,159,165,168` | [Window matrix][l2-windows] confirms frames and all three functions; no named `WINDOW` declarations |
| Table-valued parameters (`json_each`) | yes | no | `SqliteDialect.cs:27` | no TVP support |
| CTAS / temporary table | yes | partial | `SqliteDialect.cs:364,367` | [`TempTable`][l2-temp] creates and populates separately |
| Full-text query + FROM (FTS3 / FTS4 / FTS5) | yes ([#181](https://github.com/AlexeyShirshov/nextorm/issues/181)) | yes (extensive) | `SqlFunctions.Sqlite.cs` FTS members (`Match`, FTS5 `FTS5bm25`/`Highlight`/`Snippet`/`Rank`, FTS3/4 helpers, FTS5 table-valued `MatchTable`); `SqliteFunctionRenderer.cs:26-27,44-53`; `SqliteDialect.cs` `SupportsTableFunction`/`WrapTableFunction` | `SQLiteExtensions.cs` (`Match`/`MatchTable`/`Rank`, `FTS3Offsets`/`MatchInfo`/`Snippet`, `FTS5bm25`/`Highlight`/`Snippet`) |
| FTS5 maintenance/control (automerge / crisismerge / merge / optimize / rebuild / integrity-check) | yes ([#195](https://github.com/AlexeyShirshov/nextorm/issues/195)/[#196](https://github.com/AlexeyShirshov/nextorm/issues/196)) | yes (also FTS3/4) | `IDataContext.CreateSqliteFts5CommandBuilder` (`DataContext/DataContextExtensions.cs:1022`); `Builders/SqliteFts5CommandBuilder.cs`; `Query/Mutations/SqliteFts5Command.cs` | `SQLiteExtensions.cs` (`FTS5Optimize`/`FTS5Rebuild`/`FTS5IntegrityCheck`/`FTS5Merge`/`FTS5AutoMerge`/`FTS5CrisisMerge`, the `FTS3*` equivalents, plus `FTS5Delete`/`FTS5DeleteAll`/`FTS5Pgsz`/`FTS5UserMerge`) |
| Provider scalar-function library | yes | no (FTS-only) | `SqlFunctions.Sqlite.cs` (355 lines; core scalars/JSON1/date/math + FTS3/4/5 query) | `SQLiteExtensions.cs` contains no JSON/regex; FTS only |
| Session/server identity (`pg_backend_pid`, `inet_*`, `connection_id`, `user`, `host_name`, `tcp_port`) | no — fails closed at translation (only `version()` is rendered) | no dedicated API found | `SqliteDialect.cs:404`; `SqlFunctions.cs:464-509` gate | no identity API found |
| **Total** | yes 13<br>partial 0<br>no 1<br>n/a 0 | yes 5<br>partial 2<br>no 7<br>n/a 0 | — | — |

Both support `GROUPS`/`EXCLUDE` and SQLite full-text queries and FTS5 maintenance. Nextorm adds
JSON1, regex, custom aggregates, table-valued parameters, and LOB streaming. Nextorm's full-text surface
([#181](https://github.com/AlexeyShirshov/nextorm/issues/181)) and the **FTS5 maintenance/control**
command builder ([#195](https://github.com/AlexeyShirshov/nextorm/issues/195)/[#196](https://github.com/AlexeyShirshov/nextorm/issues/196)).
linq2db still leads only on **FTS3/FTS4 maintenance** and the FTS5
`delete`/`delete-all`/`pgsz`/`usermerge` commands.

---

## ClickHouse

| Feature | nextorm | linq2db | nextorm evidence | linq2db evidence |
|---|---|---|---|---|
| String JSON (`JSONExtract*`/`visitParamExtract*`, `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS`) + `JSONAllPaths`/`JSONAllPathsWithTypes`/`toJSONString` | yes | no | `ClickHouseDialect.cs:320,327`; `SqlFunctions.ClickHouse.cs:252,263,270`; `docs/connecting-providers/clickhouse.md:228,229` | no JSON API in `ClickHouseSpecificExtensions.cs` |
| Arrays + higher-order (lambda) functions | yes | partial | `ClickHouseDialect.cs:143,150,169`; `SqlFunctions.ClickHouse.cs:491-655` | array functions used only internally in the member translator, no public API |
| `ARRAY JOIN` clause | yes | no | `ClickHouseDialect.cs:159,500`; `Extensions/ClickHouseEntityBuilderExtensions.cs:61-73` | no public API found |
| Regex (`match`/`replaceRegexpAll`, RE2) | yes | no | `ClickHouseDialect.cs:598,601,605`; `SqlFunctions.ClickHouse.cs:829-863` | internal `replaceRegexpAll` for whitespace handling; no dedicated regex API |
| Join strictness `ANY`/`ALL`/`ASOF`, `GLOBAL`, `SEMI`/`ANTI`/`PASTE` | yes | partial | `ClickHouseDialect.cs:126,129,132,135,177` | `ClickHouseHints.generated.cs` join hints |
| `FINAL` / `SAMPLE` / `PREWHERE` / `SETTINGS` | yes | partial | `ClickHouseDialect.cs:491,494,497,503`; `Extensions/ClickHouseEntityBuilderExtensions.cs:15,23,42,129,133` | `ClickHouseHints` (`FinalHint`, `SettingsHint`) |
| `LIMIT n BY expr` | yes | no | `ClickHouseDialect.cs:488,883-893`; `Extensions/ClickHouseEntityBuilderExtensions.cs:77,87` | no `LIMIT BY` API found |
| `GROUP BY ... WITH TOTALS` | yes | no | `ClickHouseDialect.cs:427,430`; `Extensions/ClickHouseEntityBuilderExtensions.cs:97` | no API found |
| Distributed `GLOBAL IN` | yes | no | `ClickHouseDialect.cs:485`; `SqlFunctions.ClickHouse.cs:333-339` | no API found |
| Dictionaries (`dictGet`/`dictHas`/...) | yes | no | `ClickHouseDialect.cs:373,376`; `SqlFunctions.ClickHouse.cs:297-325` | no API found |
| `uniq`/quantile/top-K/sequence aggregates, `argMin`/`argMax`, `-If` combinator, bitmap/`sumMap` | yes | partial | `ClickHouseDialect.cs:251-271,407`; `SqlFunctions.ClickHouse.cs:54-167,970-997` | thin; `MEDIAN` rejected, `STDDEV_SAMP`/`VAR_SAMP` mapped only |
| `lagInFrame`/`leadInFrame` frame functions | yes | no | `ClickHouseDialect.cs:283`; `SqlFunctions.ClickHouse.cs:779-799` | no public API found |
| Named windows / frame `GROUPS`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial | `ClickHouseDialect.cs:274,277,286,300` | partial (no `CUME_DIST`/`GROUPS`/`EXCLUDE`/percentile per matrix) |
| Table functions `numbers`/`zeros`/`generateRandom`/`values`/`url`/`s3`/`file`/`remote*`/`cluster*` | yes (declared) | no | `ClickHouseDialect.cs:438-440,462`; `SqlFunctions.ClickHouse.cs:348-484` | no table-function API found |
| Date conversion surface (`toDate`/`toStartOf*`/`toYYYYMM`/...) | yes | partial | `ClickHouseDialect.cs:237,981-1016`; `SqlFunctions.ClickHouse.cs:662-734` | date/math/string translators only |
| Map / hash / `generateULID` scalars | yes | no | `SqlFunctions.ClickHouse.cs:931-1048` | no API found |
| CTAS `ENGINE = MergeTree ... AS SELECT` | yes | no | `ClickHouseDialect.cs:106,112,115` | `CreateTable` and query insertion are separate operations |
| DML mutations (`ALTER TABLE ... UPDATE`/`DELETE`) | yes | yes | `ClickHouseDialect.cs:81-97` | [`ClickHouseSqlBuilder`][l2-mutations] renders mutations for single-table `Update`/`Delete` |
| TVP (`Array(T)`/`Array(Tuple)` + `arrayJoin`) | yes | no | `ClickHouseDialect.cs:62` | no TVP support |
| Native bulk insert | yes | yes | [ClickHouse provider](../../connecting-providers/clickhouse.md) | [`ClickHouseBulkCopy`][l2-bulk] implements the public `BulkCopy` path on supported drivers |
| Stored procedures / transactions / dedicated LOB streaming | no | no | [ClickHouse provider](../../connecting-providers/clickhouse.md) | no dedicated API |
| Tuple surface (`tuple(...)`, `tupleElement`, arity 1–7) | yes | no | `ITupleRenderer`; `ClickHouseTupleRenderer` (`ClickHouseDialect.cs:1019`); `ISqlDialect.SupportsTupleFunctions` (`ISqlDialect.cs:254`); `docs/connecting-providers/clickhouse.md:237` | no tuple API in `ClickHouseSpecificExtensions.cs`/`ClickHouseHints.generated.cs` |
| Native JSON column type (`[JsonColumn]` native `JSON`; `JsonObject`/`JsonDocument`/`JsonElement`) | yes | no | `docs/connecting-providers/clickhouse.md:238`; `ISqlDialect` JSON column surface | `ClickHouseSpecificExtensions.cs` is `AsClickHouse` only |
| `any` / `anyLast` overloads + `multi_if` (multi-branch conditional) | yes | no | `SqlFunctions.ClickHouse.cs:121,742,771`; `SqlFunctions.cs:554` (`CommonFunctions.any`); `docs/connecting-providers/clickhouse.md:224,226` | no API in `ClickHouseSpecificExtensions.cs`/`ClickHouseHints.generated.cs` |
| Session/server identity (`connectionId()` → `ulong`, `hostName()` → `string`, `tcpPort()` → `int`) | yes (3) | no dedicated API found | `SqlFunctions.cs:501`; `SqlFunctions.ClickHouse.cs:41,47`; `ClickHouseDialect.cs:849` | `ClickHouseSpecificExtensions.cs` has no identity API |
| **Total** | yes 24<br>partial 0<br>no 1<br>n/a 0 | yes 2<br>partial 6<br>no 17<br>n/a 0 | — | — |

Both expose bulk insert and single-table mutations. Nextorm also exposes `PREWHERE`, `LIMIT BY`,
`GLOBAL IN`, dictionaries, and native JSON column mapping.

---

## Net assessment

See the per-provider rows and the [public comparison](../../comparisons/provider-features.md) for
the differences by engine. In particular, shared `Sql.Window` support does not imply named
`WINDOW` declarations, and creating and populating a temporary table does not imply CTAS support.

## Caveats

- linq2db "no" entries are findings from searching its provider-specific extension files, not proof of
  impossibility: any construct remains expressible via raw SQL / `Sql.Ext` / `Sql.Function`. The claim
  is about dedicated API width.
- Some nextorm entries (distributed ClickHouse table functions) are declared and gated but not exercised
  end-to-end by SQL-generation tests; `docs/guide/provider-specific-sql/clickhouse.md:283-285` marks the
  distributed ones out of scope.
- RU mirror of this spec is not yet written.

## Sources

- nextorm: `src/nextorm.core/DataContext/Dialect/ISqlDialect.cs`, `src/nextorm.<provider>/*Dialect.cs`,
  `src/nextorm.core/Query/SqlFunctions.*.cs`, `src/nextorm.core/Builders/SqliteFts5CommandBuilder.cs`,
  `src/nextorm.core/DataContext/FromOptions.cs`, `src/nextorm.sqlite/SQLiteFunctions.cs`,
  `docs/connecting-providers/*.md`, `docs/guide/provider-specific-sql/*.md`.
- linq2db: `Source/LinqToDB/DataProvider/<Provider>/*.cs`, `Source/LinqToDB/LinqExtensions/*.cs`,
  `Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md`, `Source/LinqToDB/ProviderName.cs`.
- Per-provider nextorm capability documentation: `docs/connecting-providers/overview.md` and the
  provider pages, `docs/guide/provider-specific-sql/*.md`, `docs/scalar-functions/*.md`.

[l2-tag]: https://github.com/linq2db/linq2db/tree/v6.5.1
[l2-api]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/PublicAPI/PublicAPI.Shipped.txt
[l2-windows]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md
[l2-distinct]: https://github.com/linq2db/linq2db/blob/v6.5.1/Tests/Linq/Linq/DistinctByMethodTests.cs#L488-L521
[l2-temp]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/TempTable.cs#L243-L259
[l2-distance]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/DataProvider/SqlServer/SqlFn.cs#L3823-L3850
[l2-mutations]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseSqlBuilder.cs#L293-L365
[l2-bulk]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseBulkCopy.cs#L45-L65
