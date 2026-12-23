# Provider features: Nextorm vs linq2db

Use this page when you need a database-specific feature exposed through a named API that is
integrated with the query builder. For each SQL engine both libraries support, the table compares
the breadth of that **built-in API**. A shared API also counts where the provider implements the
listed operation. The linq2db column uses the [6.5.1 public API][linq2db-api] and the provider source
at the same tag.

This page answers a narrower question than [Capabilities](capabilities.md). Capabilities asks whether a
construct can be expressed; this page asks whether there is a **dedicated provider API** for it. A `no` means
no dedicated API was found — the construct may still be reachable through raw SQL (or, for linq2db, through
`Sql.Ext`/`Sql.Function`).

## How to read the marks

- **yes** — a first-class provider API is present.
- **partial** — the built-in API covers part of the row or provides a named alternative.
- **no** — no dedicated provider API found.
- **n/a** — the feature does not exist on that engine.

Each table ends with a **Total** row: the yes / partial / no counts per library (`n/a` is excluded).

## Provider footprint

This table shows provider availability in Nextorm and linq2db 6.5.1. The totals count rows;
the last row groups several engines. For EF Core, see the provider row in [Capabilities](capabilities.md).

| Data source | Nextorm | linq2db |
|---|---|---|
| SQLite | yes | yes |
| SQL Server | yes | yes |
| PostgreSQL | yes | yes |
| MySQL | yes (own provider) | yes |
| MariaDB | yes (own provider) | yes (shared MySQL provider, `MySqlVersion.MariaDB10`) |
| ClickHouse | yes | yes |
| [libSQL](../connecting-providers/libsql.md) | yes (remote SQL and local replicas) | no |
| [MongoDB](../connecting-providers/mongodb.md) | yes (basic document operations) | no |
| [Valkey Search](../connecting-providers/valkey.md) | yes (read-only, existing index) | no |
| [Local CSV and XLSX files](../connecting-providers/file.md) | yes (read-only) | no |
| [OData v4](../connecting-providers/odata.md) | yes (read-only) | no |
| In-memory object context | yes | no |
| Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB, Ydb | no | yes |
| **Total** | 12 / 0 / 1 | 7 / 0 / 6 |

linq2db does not ship an in-memory object context. Nextorm splits MySQL and MariaDB into separate providers;
linq2db models MariaDB as a MySQL version.

## Key finding

**Across the six shared SQL engines, Nextorm exposes dedicated APIs for more of the listed
provider-specific features.** Examples include a scalar-function library for each engine; ClickHouse
clauses, aggregates, table functions, tuples, and native JSON; PostgreSQL full-text search, regex,
`jsonb_path_*`, range operations, and data-modifying CTEs; SQL Server XML methods and `PIVOT`;
MySQL/MariaDB JSON, regex, and sequences; and SQLite JSON1, regex, and LOB streaming.

This describes **feature depth per engine, not the number of engines**. linq2db connects to more
database products (Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB, Ydb).
Nextorm adds an in-memory object context and treats MySQL and MariaDB as separate providers. linq2db
has broader SQL Server scalar-function coverage and more hint varieties.

## PostgreSQL

| Feature | Nextorm | linq2db |
|---|---|---|
| pgvector value types and operations | yes (PostgreSQL-only `PgVector`, `PgHalfVector`, `PgSparseVector` and `PgBit`; LINQ marker translation for distances, element-wise operators, functions and vector arrays) | no |
| Unified vector nearest-neighbor search | yes (shared API; PostgreSQL exact guarantees exact results via pgvector distance functions, potentially slower and not ANN-indexable; approximate uses index-eligible distance operators) | no |
| Arrays + `ANY`/`ALL` quantifiers | yes | partial (array helpers and `ValueIs*ToAny`; no corresponding `ALL` array helpers) |
| Range / multirange (operators, mapping) | yes | partial (type mapping only) |
| Full-text `tsvector`/`tsquery` | yes | no |
| Regex (`~`, `~*`, `regexp_replace`) | yes | no |
| JSONB + `jsonb_path_*` | yes | partial (type mapping only) |
| Data-modifying CTE (`WITH x AS (INSERT ... RETURNING ...)`) | yes | no |
| DML `RETURNING` (including update/delete join) | yes | yes |
| `MERGE` (15+) | yes | yes |
| Upsert `ON CONFLICT` | yes | yes (native key upsert; other upsert shapes can use `MERGE` on PostgreSQL 15+) |
| Query hints `/*+ ... */` | yes | partial (subquery table hints and locking only) |
| `CREATE TABLE AS SELECT` / temporary tables / `ON COMMIT` / `WITH NO DATA` | yes | partial (`TempTable` uses separate create and insert commands; no dedicated CTAS or clause API) |
| Bulk copy (`COPY BINARY`) | yes | yes |
| Sequences + runtime settings (`current_setting`/`set_config`) | yes | no |
| Boolean / bit / statistical / regression aggregates, ordered-set percentiles | yes | partial ([statistical, regression, and ordered-set functions][linq2db-windows]; no dedicated `bool_and`/`bool_or` or `bit_xor` API) |
| Table-valued parameters (array / `jsonb_to_recordset`) | yes | no |
| Named windows / `GROUPS` / `EXCLUDE` | yes | partial (`Sql.Window` supports `GROUPS`/`EXCLUDE`; no named `WINDOW` declaration) |
| `DISTINCT ON`, `TABLESAMPLE`, `WITH TIES` | yes | partial (`DistinctBy` emits `DISTINCT ON` for compatible queries; no dedicated PostgreSQL `TABLESAMPLE` or `WITH TIES` API) |
| Table functions / set-returning functions (`generate_series`, `unnest`, `regexp_matches`, `jsonb_*`, `ts_stat`, ...) | yes | partial (`GenerateSeries`, `Unnest`, `UnnestWithOrdinality`, `GenerateSubscripts`) |
| Row locking (`FOR UPDATE` / `FOR SHARE`, per-source `OF`, wait modes) | yes | yes |
| Session/server identity (`pg_backend_pid`, `inet_*`) | yes | no |
| **Total** | 22 / 0 / 0 | 5 / 9 / 8 |

Both libraries expose array functions, row locking, and window-frame options. Nextorm also exposes
`jsonb_path_*`, full-text search, range operators, and data-modifying CTEs.

## SQL Server

| Feature | Nextorm | linq2db |
|---|---|---|
| Vector nearest-neighbor search (`VECTOR_DISTANCE` / `VECTOR_SEARCH`, 2025+) | yes (shared API; approximate search requires a selected grammar, preview features and a matching DiskANN index) | partial ([`SqlFn.VectorDistance`][linq2db-distance] with ordering and `Take` for exact search; no dedicated `VECTOR_SEARCH`) |
| `OUTPUT` / `OUTPUT ... INTO` | yes | yes |
| `MERGE` (branches, `BY SOURCE`) | yes | yes |
| Hints (table / query / join / tables-in-scope / index) | yes | yes (wider) |
| Temporal `FOR SYSTEM_TIME` | yes | yes (`TemporalTable*` hints) |
| `FOR JSON` / `FOR XML` | yes | no |
| XML data-type methods (`.value`/`.query`/`.exist`/`.nodes`) | yes | no |
| `OPENJSON` / `STRING_SPLIT` / `CONTAINSTABLE` / `FREETEXTTABLE` | yes | partial (`OpenJson`, `ContainsTable`, `FreeTextTable`; no dedicated `STRING_SPLIT` API) |
| Native `PIVOT` / `UNPIVOT` | yes | no |
| Full-text `contains` / `freetext` | yes | yes |
| Text JSON (`json_value`/`json_query`/`json_modify`/`isjson`) | yes | yes (`SqlFn.JsonValue`/`JsonQuery`/`JsonModify`/`IsJson`) |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`, 2025+) | yes | no |
| Native table-valued parameters | yes | yes |
| Bulk copy + `SqlBulkCopyOptions` | yes | yes |
| Stored procedures | yes | yes |
| Window percentiles (`WITHIN GROUP ... OVER`) | yes | yes ([`Sql.Window`][linq2db-windows]) |
| Provider scalar-function breadth | yes | yes |
| Sequences (`NEXT VALUE FOR`) | yes | yes |
| Row locking (`ForUpdate`/`ForShare`, `LockWaitMode` → `with (updlock)`/`with (holdlock)`) | yes | yes |
| Session/server identity (`@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`, `SUSER_NAME`, `ORIGINAL_LOGIN`) | yes | partial (`ServerName`, `HostID`, `HostName`, `AppName`; no dedicated `SUSER_NAME` or `ORIGINAL_LOGIN`) |
| **Total** | 20 / 0 / 0 | 13 / 3 / 4 |

Nextorm exposes the identity scalars `@@SERVERNAME`, `HOST_ID`, `HOST_NAME`, `APP_NAME`,
`SUSER_NAME`, and `ORIGINAL_LOGIN`. linq2db has a broader SQL Server scalar-function catalogue overall.
Both expose `OPENJSON` and text JSON scalars. Nextorm also provides dedicated APIs for `STRING_SPLIT`,
`PIVOT`/`UNPIVOT`, `FOR JSON`/`FOR XML`, XML methods, and the 2025 regex functions.

## MySQL / MariaDB

| Feature | Nextorm | linq2db |
|---|---|---|
| Text JSON (`json_value`/`json_query`/`json_modify`/`isjson`) + mutation | yes | no |
| Regex (`REGEXP_LIKE`/`REGEXP_REPLACE`) | yes | no |
| Full-text `MATCH ... AGAINST` | yes | yes |
| Upsert `ON DUPLICATE KEY UPDATE` + `INSERT IGNORE` | yes | yes |
| Index hints `USE`/`FORCE`/`IGNORE INDEX` | yes | yes |
| Query hints `/*+ ... */` | yes | yes |
| DML `RETURNING` / `OUTPUT` | partial (MariaDB `UPDATE ... RETURNING`, 13.0+; MySQL none) | no |
| Full `MERGE` statement (branches, `BY SOURCE`) | no (engine; the key-upsert `Merge()` lowers to `ON DUPLICATE KEY UPDATE`) | no (engine) |
| `CREATE TABLE AS SELECT` / temporary tables / column list | yes | partial (`TempTable` creates and populates the table separately) |
| Table-valued parameters (`JSON_TABLE`) | yes | no |
| Window functions (`percent_rank`/`nth_value`) | yes | yes ([MySQL 8 and MariaDB][linq2db-windows]) |
| Binary UUID helpers (`uuid_to_bin`/`bin_to_uuid`) | yes | no |
| Provider scalar-function library | yes | partial (thin; full-text only) |
| **MariaDB** temporal `FOR SYSTEM_TIME` | yes | no |
| **MariaDB** sequences (`NEXT VALUE FOR`, `nextval`/`setval`/`lastval`) | yes | no |
| **MariaDB** `NVL`/`NVL2`/`ADD_MONTHS`/`MONTHS_BETWEEN`/`TO_CHAR`/`JSON_DETAILED`/`XXH3` | yes | no |
| **MariaDB** `INTERSECT ALL` / `EXCEPT ALL` | yes | yes (`IntersectAll`/`ExceptAll`, on compatible server versions) |
| Arbitrary-value aggregate (`any` → `ANY_VALUE(x)` on MySQL; MariaDB rejects) | yes | no |
| Row locking (`FOR UPDATE`/`FOR SHARE`; MariaDB source-level `OF` unsupported by design, fail-closed) | partial | yes |
| Session/server identity (`CONNECTION_ID()`, `USER()`) | yes | no |
| **Total** | 17 / 2 / 1 | 7 / 2 / 11 |

Both expose window functions and MariaDB set operations with `ALL`. Nextorm adds JSON, regex,
UUID helpers, table-valued parameters, and MariaDB temporal and sequence APIs.

## SQLite

| Feature | Nextorm | linq2db |
|---|---|---|
| LOB streaming via `rowid` locator | yes | no |
| DML `RETURNING` | yes | yes |
| Upsert `ON CONFLICT DO UPDATE` / `DO NOTHING` + `INSERT OR IGNORE` | yes | yes (`Upsert` for `ON CONFLICT`; `BulkCopyOptions.ConflictAction` for bulk `INSERT OR IGNORE`) |
| Index hints `INDEXED BY` / `NOT INDEXED` | yes | yes |
| JSON1 (`json()`/`jsonb()`/`json_extract`, `->`/`->>`, `json_each`/`json_tree`) | yes | no |
| Regex (`regexp`/`regexp_replace`) | yes | no |
| Custom aggregates (`stdev`/`stdevp`/`var`/`varp`) | yes | no |
| Named windows / `GROUPS` / `EXCLUDE`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial ([frame options and listed functions][linq2db-windows]; no named `WINDOW` declarations) |
| Table-valued parameters (`json_each`) | yes | no |
| `CREATE TABLE AS SELECT` / temporary tables | yes | partial (`TempTable` creates and populates the table separately) |
| Full-text query + `FROM` (FTS3 / FTS4 / FTS5) | yes | yes (extensive) |
| FTS5 maintenance/control (`automerge`/`crisismerge`/`merge`/`optimize`/`rebuild`/`integrity-check`) | yes | yes (also FTS3/FTS4) |
| Provider scalar-function library | yes | no (full-text only) |
| Session/server identity | no (fails closed; only `version()` is rendered) | no |
| **Total** | 13 / 0 / 1 | 5 / 2 / 7 |

Both expose full-text queries, FTS5 maintenance, and `GROUPS`/`EXCLUDE` frames. Nextorm adds
JSON1, custom aggregates, and LOB streaming by `rowid`. linq2db also exposes FTS3/FTS4 maintenance
and the FTS5 `delete`/`delete-all`/`pgsz`/`usermerge` commands.

## ClickHouse

| Feature | Nextorm | linq2db |
|---|---|---|
| String JSON (`JSONExtract*`/`visitParamExtract*`, `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS`) + `JSONAllPaths`/`toJSONString` | yes | no |
| Arrays + higher-order (lambda) functions | yes | partial |
| `ARRAY JOIN` clause | yes | no |
| Regex (`match`/`replaceRegexpAll`, RE2) | yes | no (`replaceRegexpAll` is used internally for whitespace handling; no dedicated regex API) |
| Join strictness `ANY`/`ALL`/`ASOF`, `GLOBAL`, `SEMI`/`ANTI`/`PASTE` | yes | partial (`ClickHouseHints` covers the listed variants except `PASTE`) |
| `FINAL` / `SAMPLE` / `PREWHERE` / `SETTINGS` | yes | partial (`FinalHint`, `SettingsHint`) |
| `LIMIT n BY expr` | yes | no |
| `GROUP BY ... WITH TOTALS` | yes | no |
| Distributed `GLOBAL IN` | yes | no |
| Dictionaries (`dictGet`/`dictHas`/...) | yes | no |
| `uniq`/quantile/top-K/sequence aggregates, `argMin`/`argMax`, `-If` combinator, bitmap/`sumMap` | yes | partial |
| `lagInFrame`/`leadInFrame` frame functions | yes | no |
| Named windows / frame `GROUPS`, `percent_rank`/`cume_dist`/`nth_value` | yes | partial |
| Table functions (`numbers`/`zeros`/`generateRandom`/`values`/`url`/`s3`/`file`/`remote*`/`cluster*`) | yes (declared) | no |
| Date conversion surface (`toDate`/`toStartOf*`/`toYYYYMM`/...) | yes | partial |
| Map / hash / `generateULID` scalars | yes | no |
| CTAS `ENGINE = MergeTree ... AS SELECT` | yes | no (table creation and query insertion use separate commands) |
| DML mutations (`ALTER TABLE ... UPDATE`/`DELETE`) | yes | yes (`Update`/`Delete` on a [single table][linq2db-mutations]) |
| Table-valued parameters (`Array(T)`/`Array(Tuple)` + `arrayJoin`) | yes | no |
| Native bulk insert | yes (`ClickHouse.Driver`) | yes ([`BulkCopy`][linq2db-clickhouse-bulk] on supported drivers) |
| Stored procedures / transactions / dedicated LOB streaming | no | no |
| Tuple surface (`tuple(...)`, `tupleElement`, arity 1-7) | yes | no |
| Native JSON column type (`[JsonColumn]`, `JsonObject`/`JsonDocument`/`JsonElement`) | yes | no |
| `any`/`anyLast` overloads + `multi_if` (multi-branch conditional) | yes | no |
| Session/server identity (`connectionId()`, `hostName()`, `tcpPort()`) | yes | no |
| **Total** | 24 / 0 / 1 | 2 / 6 / 17 |

Both expose bulk insert, single-table mutations, and join hints or options. Nextorm also exposes
`PREWHERE`, `LIMIT BY`, `GLOBAL IN`, dictionaries, and native JSON column mapping.

## Net assessment

Across the six shared engines, Nextorm exposes a dedicated provider-specific API on a wider set of surfaces.
The strongest Nextorm-only areas, with no linq2db equivalent found:

- A per-provider scalar-function library for **all** providers: `SqlFunctions.Postgres`,
  `SqlFunctions.SqlServer`, `SqlFunctions.MySql`, `SqlFunctions.Sqlite` and `SqlFunctions.ClickHouse`, plus the
  shared session-info gate that carries the identity scalars across four providers.
- PostgreSQL: full-text, regex, `jsonb_path_*`, range operators, data-modifying CTE, table functions
  such as `jsonb_*` and `ts_stat`, sequences/settings, and table-valued parameters.
- MySQL/MariaDB: JSON, regex, binary UUID, the arbitrary-value aggregate (`any` → `ANY_VALUE`), and the whole
  MariaDB APIs for temporal tables, sequences, and `NVL`/`ADD_MONTHS`/`TO_CHAR`/`JSON_DETAILED`/`XXH3`.
- SQLite: JSON1, regex, custom aggregates, table-valued parameters, and `rowid` LOB streaming.
- ClickHouse: clauses such as `SAMPLE`/`PREWHERE`/`LIMIT BY`/`ARRAY JOIN`/`WITH TOTALS`/
  `GLOBAL IN`, aggregate families with `-If` combinators and `any`/`anyLast`, dictionaries, table functions,
  the tuple surface, native `JSON` columns, `multi_if`, the scalar library.
- SQL Server: fluent `PIVOT`/`UNPIVOT`, `FOR JSON`/`FOR XML`, and combined `OUTPUT INTO` with a client result.

Where linq2db leads or matches:

- SQL Server scalar-function breadth and hint variety.
- SQLite full-text **FTS3/FTS4 maintenance** and the FTS5 `delete`/`delete-all`/`pgsz`/`usermerge` commands;
  Nextorm ships the **query + FROM** surface and the **FTS5 maintenance/control** command builder.
- A broader engine list (Oracle, Firebird, DB2, SAP HANA, Informix, Sybase, Access, SQL CE, DuckDB, Ydb).

Shared features include core DML with row output where supported, bulk copy, stored procedures,
SQL Server sequences, row locking, temporary tables, and query hints.

## Caveats

- A `no` is a finding from searching each library's provider-specific extension surface, not proof of
  impossibility: the construct remains expressible through raw SQL (or `Sql.Ext`/`Sql.Function` in linq2db).
  The claim is about the width of the **dedicated** provider API.
- Some Nextorm entries (distributed ClickHouse table functions) are declared and gated but intentionally out of
  scope end-to-end — see the [ClickHouse provider](../connecting-providers/clickhouse.md).
- MySQL and MariaDB are separate Nextorm providers but a single linq2db provider, so the MySQL/MariaDB table
  folds both libraries' shapes into one list.
- NativeAOT is not a per-provider row: linq2db does not officially support it, while Nextorm's zero-config
  contract (`PublishAot=true` only) is verified on SQLite, PostgreSQL, SQL Server, MySQL, MariaDB and
  ClickHouse today — see the
  [NativeAOT guide](../infrastructure/05-nativeaot.md).

## See also

- [Capabilities](capabilities.md) — the construct-level matrix across Dapper, linq2db and EF Core.
- [Benchmarks](benchmarks.md) and [Feature benchmarks](feature-benchmarks.md).
- [Provider overview](../connecting-providers/overview.md).
- [Provider-specific SQL](../guide/provider-specific-sql/overview.md).
- [Scalar functions](../scalar-functions/index.md).
- [Limitations and out-of-scope features](../advanced/limitations.md).

[linq2db-api]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/PublicAPI/PublicAPI.Shipped.txt
[linq2db-clickhouse-bulk]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseBulkCopy.cs#L45-L65
[linq2db-distance]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/DataProvider/SqlServer/SqlFn.cs#L3823-L3850
[linq2db-mutations]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Internal/DataProvider/ClickHouse/ClickHouseSqlBuilder.cs#L293-L365
[linq2db-windows]: https://github.com/linq2db/linq2db/blob/v6.5.1/Source/LinqToDB/Sql/WindowFunctions.FeatureMatrix.md
