# Provider overview

> Choose the provider package that matches your data source.

**Prerequisites:** [Quickstart](../getting-started/02-quickstart.md) · [Dependency injection](../getting-started/04-dependency-injection.md)

## Create a session

For SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse, and in-memory,
use the matching `Use…Session` with `CreateDataSession()` or
`AddNextOrmSession`. For an existing SQLite file:


```csharp
using var session = new DataSessionBuilder()
    .UseSqliteSession(databasePath)
    .CreateDataSession();
```

## Compatible provider registration

MongoDB and Valkey take their client from your application. Pass the database from your
shared MongoDB client or your connected standalone GLIDE client, respectively:


```csharp
using IDataSession mongo = new DataSessionBuilder()
    .UseMongoDB(database)
    .CreateDataSession();

using IDataSession valkey = new DataSessionBuilder()
    .UseValkey(client, ownsClient: false)
    .CreateDataSession();
```

`CreateDataSession()` returns `IDataSession`: assigning it doesn't create a second
provider or client owner. MongoDB doesn't dispose the client; `ownsClient: false`
leaves ownership of the Valkey client with you. Both providers set `SessionFactory`,
so they work with `CreateDataSession()` and with `AddNextOrmSession` in DI: resolve
`IDataSession` in scope and pass that same object as `IDataSession`. The compatibility
registrations `AddNextOrmContext` / `AddKeyedNextOrmContext` remain available and unchanged.
See [Migrate to the Session API](../getting-started/06-data-session-migration.md).

## Overview

The `nextorm` core package includes the query engine and the in-memory provider.
Install the corresponding provider package to connect to a database, a local file, or a web service.

Each SQL provider supplies two parts:

1. a **dialect** — a stateless object that renders everything that differs between databases (parameter
   placeholders, paging, quoting, function names, capability flags); and
2. a **context** — a [`DataSession`](xref:NextORM.Core.DataSession) subclass that knows how to create a connection and parameters, and
   exposes the dialect through its `Dialect` property.

The core builds SQL through [`ISqlDialect`](xref:NextORM.Core.ISqlDialect). Query behavior—such as
projections, filters, joins, grouping, set operations, common table expressions (CTEs), and window
functions—is shared. The dialect controls how each provider renders that behavior. Provider-specific
scalar functions, user-defined functions (UDFs), and table-valued functions (TVFs) are listed in the
support matrix.

## Choosing a provider

| Situation | NuGet package |
|---|---|
| Local development, tests, embedded database, small apps | [`nextorm.sqlite`](sqlite.md) |
| Direct libSQL connections or synchronized Turso replicas | [`nextorm.libsql`](libsql.md) |
| Microsoft SQL Server or Azure SQL | [`nextorm.sqlserver`](sqlserver.md) |
| PostgreSQL | [`nextorm.postgres`](postgres.md) |
| Embedded PostgreSQL in your process, without Npgsql or a server | [`nextorm.pginline`](pginline.md) |
| MySQL | [`nextorm.mysql`](mysql.md) |
| MariaDB | [`nextorm.mariadb`](mariadb.md) |
| ClickHouse | [`nextorm.clickhouse`](clickhouse.md) |
| Basic CRUD on MongoDB | [`nextorm.mongodb`](mongodb.md) |
| Read through an existing Valkey Search index | [`nextorm.valkey`](valkey.md) |
| Read a local CSV file or XLSX worksheet | [`nextorm.file`](file.md) |
| Read from an OData v4 service | [`nextorm.odata`](odata.md) |
| In-memory queries and tests without a database | [`nextorm`](in-memory.md) |

For optional packages, see [`nextorm.entityframeworkcore`](../advanced/integration-efcore.md)
for EF Core integration and [`nextorm.extensions`](../advanced/extensions-package.md) for extra query operators.

Use the choice table to select a package. To compare features across all 13 providers, see the
[feature support matrix](../features/feature-matrix.md) and [provider feature registry](../features/provider-registry.md). For specific SQL operations and dialect limits,
see the [detailed support matrix](#support-matrix).

## Registering a provider

Each SQL provider package adds `UseXxx` extension methods on [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder).
SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, and ClickHouse also accept an existing
`DbConnection`. For [libSQL](libsql.md#register-the-provider), pass a connection string to `UseLibSql`.
For [Valkey](valkey.md#register-the-provider), pass the connected GLIDE client and its ownership
flag to `UseValkey`; for the [in-memory provider](in-memory.md#registration-and-usage), call
`UseInMemoryContext`.

For example, configure a SQLite context with the builder:

```csharp
using NextORM.Core;
using NextORM.Sqlite;      // or nextorm.sqlserver / nextorm.postgres

var builder = new DataSessionBuilder().UseSqliteSession("app.db");   // provider-specific overload
using var session = builder.CreateDataSession();                   // returns IDataSession
```

With dependency injection:

```csharp
services.AddNextOrmSession(b => b.UseSqliteSession("app.db"));
```

See [Dependency injection](../getting-started/04-dependency-injection.md) for keyed and generic
registrations.

## Support matrix

The matrix describes the NextORM API. In the libSQL column, “not supported” means the NextORM provider doesn't expose that operation through the listed API. It doesn't establish whether the server accepts equivalent raw SQL. SQLite client-side functions that `nextorm.sqlite` registers, such as `stdev` and `var`, aren't registered by `nextorm.libsql`. “Not specified” means the matrix makes no support claim. SQL operations without a direct equivalent can be inapplicable to MongoDB.

Valkey reads HASH and JSON documents through an existing Valkey Search index.
It supports filters and projections over mapped fields.
See [Query and consistency limits](valkey.md#query-and-consistency-limits)
for the supported grouping and aggregate shapes. Valkey entries marked “not applicable”
refer to SQL concepts that don't apply to this provider.

This table compares selected forms on other providers. For verified PgInline forms, see the [feature matrix](../features/feature-matrix.md) and [PgInline limitations](pginline.md#limitations).

| Capability | SQLite | [libSQL](libsql.md) | SQL Server | PostgreSQL | MySQL | MariaDB | ClickHouse | [MongoDB](mongodb.md) | [Valkey](valkey.md) | In-memory |
|---|---|---|---|---|---|---|---|---|---|---|
| Package | `nextorm.sqlite` | `nextorm.libsql` | `nextorm.sqlserver` | `nextorm.postgres` | `nextorm.mysql` | `nextorm.mariadb` | `nextorm.clickhouse` | `nextorm.mongodb` | `nextorm.valkey` | built into `nextorm` |
| Parameter placeholder | `$name` | `$name` | `@name` | `@name` | `@name` | `@name` | `@name` | not applicable | not applicable | not applicable |
| Table-valued parameters (`ProcedureParameter.Table<T>`) | `json_each` JSON document | not supported | native `SqlDbType.Structured` + `TypeName` | typed array / `jsonb` document | `JSON_TABLE` JSON document | `JSON_TABLE` JSON document | bound `Array(T)`/`Array(Tuple(...))` + `arrayJoin` | not supported | not applicable | throws `NotSupportedException` |
| Transactions (`ITransactionManager`) | supported | direct and replica modes | supported | supported | supported | supported | throws `NotSupportedException` | not supported | not supported | not applicable (no connection) |
| Savepoints (create / rollback to / release) | supported | not supported | supported (release is a no-op) | supported | supported | supported | throws `NotSupportedException` | not supported | not supported | not applicable (no connection) |
| `INSERT ... VALUES` | supported | supported | supported | supported | supported | supported | supported (small batches) | insert explicit values with a supplied `_id` | not supported | throws `NotSupportedException` |
| Bulk insert (`CreateBulkInsertBuilder`) | portable `INSERT ... VALUES` (no native path) | portable `INSERT ... VALUES` | native `SqlBulkCopy` | native binary `COPY` | native `MySqlBulkCopy` (`LOAD DATA LOCAL INFILE`) | native `MySqlBulkCopy` (`LOAD DATA LOCAL INFILE`) | native `InsertBinaryAsync` | not supported | not supported | throws `NotSupportedException` |
| Bulk-insert modes (`BulkInsertMode` `Auto`/`Native`/`Portable`) | portable only; `Native` refused | portable only | all three | all three | all three | all three | all three | not applicable | not supported | not applicable |
| Bulk-copy flags (`CheckConstraints`/`TableLock`/`KeepNulls`/`FireTriggers`) | `CheckConstraints=false` via a scoped pragma outside a transaction; `KeepNulls=false` only for a default-equivalent shape; the rest refused | not specified | `SqlBulkCopyOptions` (native path only) | `KeepNulls=false` only for a default-equivalent shape; the rest refused | `KeepNulls=false` only for a default-equivalent shape; the rest refused | `CheckConstraints=false` via a scoped session control; `KeepNulls=false` only for a default-equivalent shape; the rest refused | `KeepNulls=false` only for a default-equivalent shape; the rest refused | not applicable | not applicable | throws `NotSupportedException` |
| Key upsert (`CreateMergeBuilder`) | `ON CONFLICT ... DO UPDATE` | `ON CONFLICT ... DO UPDATE` | `MERGE ... USING (VALUES ...)` | `ON CONFLICT ... DO UPDATE` | `ON DUPLICATE KEY UPDATE` | `ON DUPLICATE KEY UPDATE` | throws `NotSupportedException` | not supported | not supported | applied in the context (upsert) |
| Full `MERGE` (`WhenMatched`/`WhenNotMatched`, branches) | throws `NotSupportedException` | not supported | `MERGE ... WHEN MATCHED THEN ...` | `MERGE ... WHEN MATCHED THEN ...` (15+) | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Merge search condition (`On`/`WhenMatched(condition)`) | throws `NotSupportedException` | not supported | `ON <condition>` / `WHEN ... AND <condition>` | `ON <condition>` / `WHEN ... AND <condition>` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Merge assignment expressions (`ThenUpdate(assignments)`/`ThenInsert(assignments)`) | key upsert: target + source roles, native `excluded.<col>` | key upsert: `excluded.<col>` | full/key `MERGE`: target + source; `excluded` rejected (no proposed row) | full `MERGE` and `ON CONFLICT`: target + source, native `excluded.<col>` | key upsert: target + source, native `VALUES(<col>)`; a batch/query source reading the source role is rejected | same as MySQL, with dedicated live coverage | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `MERGE ... RETURNING`/`OUTPUT` (`Returning`) | throws `NotSupportedException` | not supported | `OUTPUT inserted.<col>` | `RETURNING target.<col>` (17+) | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `DELETE` (`CreateDeleteBuilder`/`Delete`) | supported | supported | supported | supported | supported | supported | `ALTER TABLE ... DELETE ... SETTINGS mutations_sync = 1` | by key, filter, or explicit `All()` | not supported | throws `NotSupportedException` |
| `UPDATE` (`CreateUpdateBuilder`/`Update(entity)`) | supported | supported | supported | supported | supported | supported | `ALTER TABLE ... UPDATE ... SETTINGS mutations_sync = 1` | constant `Set` assignments or update by entity key | not supported | throws `NotSupportedException` |
| `UPDATE ... RETURNING` (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<col>` | `RETURNING` | throws `NotSupportedException` | `RETURNING` when version ≥13.0 is configured; otherwise throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `UPDATE ... FROM` (`CreateUpdateJoinBuilder`) | `UPDATE ... FROM` | not supported | `UPDATE <alias> ... FROM ... JOIN` | `UPDATE ... FROM` | `UPDATE ... JOIN ... SET` | `UPDATE ... JOIN ... SET` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `DELETE ... RETURNING` (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT deleted.<col>` | `RETURNING` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `TRUNCATE` (`CreateTruncateBuilder`) | throws `NotSupportedException` | not supported | supported | supported | supported | supported | supported | not supported | not supported | throws `NotSupportedException` |
| LOB streaming (`ToStream`/`ToTextReader`) | supported (single `byte[]`/`string` column; the source must expose `rowid`) | not supported | supported (single `byte[]`/`string` column) | supported (single `byte[]`/`string` column) | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | supported (single `byte[]`/`string` column; returns a caller-owned `MemoryStream`/`StringReader`) |
| Multi-column reader (`ToDataReader`/`ToDataReaderAsync`) | supported (buffered, locator-free; no chunked LOB) | not supported | supported | supported | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Materialize a query (`ToTempTable`/`ToTable`) | `CREATE [TEMPORARY] TABLE ... AS SELECT` | not supported | `SELECT ... INTO` (`ToTable`; session-scoped via `#name`) | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE TABLE ... ENGINE = MergeTree ... AS SELECT` (`ToTable`) | not supported | not supported | throws `NotSupportedException` |
| Model migration history (`MigrationProviderKind`, `nextorm-migrate`) | supported (ordinary and sharded) | supported (ordinary mode only; sharded generation refused) | supported (ordinary and sharded) | supported (ordinary and sharded) | supported (ordinary and sharded) | supported (ordinary and sharded) | supported (ordinary and sharded) | not supported | not supported | not supported |
| Batch (`Batch`) | `;`-joined command | not supported | `;`-joined command (not `SqlBatch`) | `NpgsqlBatch` | `MySqlBatch` | `MySqlBatch` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| `DELETE ... USING`/join (`From<T>().Join(...).Delete()`, INNER) | throws `NotSupportedException` | not supported | `DELETE <a> FROM ... JOIN ...` | `DELETE FROM ... USING ...` | `DELETE <a> FROM ... JOIN ...` | `DELETE <a> FROM ... JOIN ...` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Generated key (`ReturningIdentity`/`ReturningKey`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<col>` | `RETURNING` | `LAST_INSERT_ID()` fallback | `LAST_INSERT_ID()` fallback | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Identity function (`ReturningIdentity<TKey>()`) | `last_insert_rowid()` | not supported | `SCOPE_IDENTITY()` | `lastval()` | `LAST_INSERT_ID()` | `LAST_INSERT_ID()` | throws `NotSupportedException` | not supported | not applicable | throws `NotSupportedException` |
| Return inserted rows (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<cols>` | `RETURNING` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not supported | throws `NotSupportedException` |
| Limit only | `limit n` | `limit n` | `top(n)` | `limit n` | `limit n` | `limit n` | `limit n` | `Limit` | `Limit` | in-process take |
| Limit + offset | `limit n offset m` | `limit n offset m` | `offset m rows fetch next n rows only` | `limit n offset m` | `limit n offset m` | `limit n offset m` | `limit n offset m` | `Offset` + `Limit` | `Limit` + `Offset` (or `Page`) | in-process skip/take |
| Offset only | `limit -1 offset m` | `limit -1 offset m` | `offset m rows` | `offset m` | `limit 18446744073709551615 offset m` | `limit 18446744073709551615 offset m` | `limit 18446744073709551615 offset m` | `Offset` | `Offset` | in-process skip |
| Paging without `ORDER BY` | accepted | accepted | injects `order by (select null as anyorder)` | accepted | accepted | accepted | accepted | accepted | allowed without explicit sorting; no snapshot | accepted |
| Explicit NULL placement (`NullsPosition`) | native `NULLS FIRST`/`NULLS LAST` | `NULLS FIRST`/`NULLS LAST` | portable `CASE` emulation | native | portable `CASE` emulation | portable `CASE` emulation | native | not supported | not supported | honoured in process |
| `INTERSECT ALL` / `EXCEPT ALL` (`*ALL`) | throws `NotSupportedException` | not supported | throws `NotSupportedException` | supported | throws `NotSupportedException` | supported | supported | not supported | not supported | over buffered sources |
| Recursive CTE keyword | `with recursive` | `with recursive` | `with` (plus `option (maxrecursion n)`) | `with recursive` | `with recursive` | `with recursive` | `with` (no recursive CTE support) | not applicable | not applicable | not applicable |
| Named windows / `GROUPS` / `EXCLUDE` | named window + `GROUPS` + `EXCLUDE` | not supported | not enabled by the NextORM provider | named window + `GROUPS` + `EXCLUDE` | named window only | named window only | named window + `GROUPS` | not supported | not supported | not applicable |
| String concatenation | `\|\|` | `\|\|` | `+` | `\|\|` | `concat(a, b)` | `concat(a, b)` | `concat(a, b)` | not supported | not applicable | not applicable |
| Boolean literal | `1` / `0` | `1` / `0` | `1` / `0` (via `bit`) | `true` / `false` | `1` / `0` (`true` / `false`) | `1` / `0` (`true` / `false`) | `true` / `false` | not applicable | not applicable | not applicable |
| `??` (coalesce) | `ifnull(a, b)` | `coalesce(a, b)` | `isnull(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | not supported | not applicable | not applicable |
| `stdev` / `stdevp` | `stdev` / `stdevp` (custom) | not supported | `stdev` / `stdevp` (native) | `stddev` / `stddev_pop` | `stddev_samp` / `stddev_pop` | `stddev_samp` / `stddev_pop` | `stddevSamp` / `stddevPop` | not supported | not supported | not applicable |
| `var` / `varp` | `var` / `varp` (custom) | not supported | `var` / `varp` (native) | `variance` / `var_pop` | `var_samp` / `var_pop` | `var_samp` / `var_pop` | `varSamp` / `varPop` | not supported | not supported | not applicable |
| `date_trunc` | throws | not supported | `datetrunc(...)` (2022+) | supported | throws | throws | `dateTrunc(...)` | not supported | not applicable | throws |
| Date arithmetic (`date_add`, `date_diff`, `end_of_month`, `date_from_parts`, `DateTime.Add*`) | `datetime(x, n \|\| ' days')` / `date(...)` / `strftime` difference | not supported | supported | supported | supported | supported | `addDays(...)` … / `toLastDayOfMonth(...)` | not supported | not applicable | throws |
| Date conversion / parts (`SqlFunctions.ClickHouse.to_*`) | throws | not supported | throws | throws | throws | throws | `toDate`/`toDateTime`/`toDate32`, `toYear`/…, `toStartOf*`, `toMonday`, `toYYYYMM`/`toYYYYMMDD`, `toUnixTimestamp` | not supported | not applicable | throws |
| `string_agg` | `group_concat(x, delimiter)` | not supported | supported (2017+) | supported | `group_concat(x separator delimiter)` | `group_concat(x separator delimiter)` | `arrayStringConcat(groupArray(...), ...)` | not supported | not applicable | supported (evaluated in process) |
| Full-text `contains` / `freetext` (cross-provider) | throws | not supported | `contains` / `freetext` | `to_tsvector(...) @@ ...tsquery(...)` | `match(...) against(...)` | `match(...) against(...)` | throws | not supported | `contains` for one token; `ValkeySearch.Phrase` / `Prefix` for other matches | throws |
| Full-text ranking / score | throws | not supported | `containstable` / `freetexttable` (`RANK`, table function) | `ts_rank` / `ts_rank_cd` | throws | throws | throws | not supported | `ValkeySearch.Score()` (`WITHSCORES`) | throws |
| SQLite-only full-text (FTS3/FTS4/FTS5) | `SqlFunctions.Sqlite` query surface (`Match`, FTS5 `FTS5bm25`/`Highlight`/`Snippet`/`Rank`, FTS3/4 helpers, FTS5 table-valued `MatchTable`; FTS3/4 `Rank` needs a connection-registered `rank` UDF) | not supported | throws | throws | throws | throws | throws | not supported | not applicable | throws |
| Regular expressions (`Regex.IsMatch` / `Regex.Replace`, constant pattern) | `s regexp ...` / `regexp_replace(...)` (registered) | not supported | `regexp_like(...)` / `regexp_replace(...)` (2025+) | `s ~ ...` / `regexp_replace(...)` | `regexp_like(...)` / `regexp_replace(...)` | `s regexp ...` / `regexp_replace(...)` | `match(...)` / `replaceRegexpAll(...)` | not supported | not supported | native `System.Text.RegularExpressions` |
| Bit / statistical / `-If` aggregates | throws | not supported | throws | supported | throws | throws | `groupBit*`, `corr`/`covarPop`, `countIf`/… | not supported | not applicable | throws |
| `multi_if` (multi-branch) | throws | not supported | throws | throws | throws | throws | `multiIf(c1, v1, …, else)` | not supported | not applicable | not applicable |
| `lag_in_frame` / `lead_in_frame` | throws | not supported | throws | throws | throws | throws | `lagInFrame` / `leadInFrame` | not supported | not applicable | not applicable |
| Identifier / alias quoting | single quotes: `as 't1'` | double-quoted identifiers; `as 't1'` | brackets: `as [t1]` | double quotes: `as "t1"` | backticks: `` as `t1` `` | backticks: `` as `t1` `` | backticks: `` as `t1` `` | not applicable | not applicable | not applicable |
| Derived table (subquery in `FROM`) alias | not required | not required | required | required | required | required | required | not applicable | not applicable | not applicable |
| Per-query source override (`WithSchema`/`WithDatabase`/`WithServer`) | schema = attached database (`main.t`); database = same; server throws | `schema.t`; no `WithDatabase` or `WithServer` | `schema.t`, `db.schema.t`, `server.db.schema.t` | `schema.t`; database/server throw | `db.t` (database = schema); server throws | same as MySQL | `db.t` (database = schema); server throws | not supported | not applicable | throws (no SQL source) |
| Table-valued function alias | not required | not applicable | required | required | required | required | required | not applicable | not applicable | TVF source not supported |
| `LEFT` / `RIGHT` / `FULL` / `CROSS` join | yes | supported | yes | yes | no `FULL` | no `FULL` | yes | not supported | not supported | yes |
| `RIGHT` / `FULL` join capability | supported | supported | supported | supported | `RIGHT` only | `RIGHT` only | supported | not supported | not supported | supported |
| Native JSON (`json`/`jsonb`) / JSON functions | JSON1 via `SqlFunctions.Sqlite` only (cross-provider `Json.*` API not mapped) | no `Json.*` or `SqlFunctions.Sqlite` translation | JSON as text: `json_value`/`json_query`/`json_modify`/`isjson` (`nvarchar`); SQL Server 2025+ has a native `json` type, reachable for `[JsonColumn]` only from a context declaring major version 17+ or an Azure/Fabric SQL database engine edition (string transport, object/array roots only) | native `json`/`jsonb` + `json_agg`/`json_build_object` + operators `->`/`->>`/`#>`/`@>`/`?` | `json_value`/`json_query`/`json_modify`/`isjson` over `JSON_EXTRACT`/`JSON_SET`; a real `json` column (MySQL 8) is reached through **text** storage (`Auto`/`Text`) — `Native` refused, the driver has no JSON binding | same functions as MySQL; `JSON` is a `LONGTEXT` + `json_valid()` CHECK alias (reported as `longtext`), used through text storage, `Native` refused | string JSON `JSONExtract*`/`visitParam*`, JSONPath `json_value`/`json_query`/`json_exists`, `json_all_paths`/`to_json_string`; native `JSON` column (object-rooted) mapped through `[JsonColumn]`/`JsonObject`/`JsonDocument`/`JsonElement` | not applicable | reads mapped JSON paths using `JSON.GET`; no SQL JSON functions | not applicable |
| Arrays / higher-order array functions / `ARRAY JOIN` | throws `NotSupportedException` | not supported | throws `NotSupportedException` | native arrays (`any`/`all`, `cardinality`, `array_agg`) | throws `NotSupportedException` | throws `NotSupportedException` | `Array(T)`, `arrayMap`/`arrayFilter`/`arrayExists`/… (higher-order), `ARRAY JOIN` (`ArrayJoin`/`LeftArrayJoin`) | not supported | not applicable | throws `NotSupportedException` |
| Native range types / range-over-scalar-columns | `[RangeColumns]` pair | not supported | `[RangeColumns]` pair | native `int4range`…`daterange` + multiranges (`Range<T>`/`Range<T>[]`); pair also accepted | `[RangeColumns]` pair | `[RangeColumns]` pair | `[RangeColumns]` pair | not supported | not applicable | CLR `Range<T>`/`Range<T>[]` |
| Temporal tables (`FOR SYSTEM_TIME`) | throws `NotSupportedException` | not supported | `AS OF`/`BETWEEN`/`FROM … TO`/`CONTAINED IN`/`ALL` | throws `NotSupportedException` | throws `NotSupportedException` | `AS OF`/`BETWEEN`/`FROM … TO`/`ALL` (`CONTAINED IN` throws) | throws `NotSupportedException` | not supported | not applicable | throws `NotSupportedException` |
| Data-modifying CTEs | throws `NotSupportedException` | not supported | throws `NotSupportedException` | `With(name, insert/update/delete)` (body requires `RETURNING`) | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not applicable | throws `NotSupportedException` |
| Query modifiers (`DISTINCT ON`/`WITH TIES`/`TABLESAMPLE`) | throws `NotSupportedException` | not supported | `WITH TIES`; `TABLESAMPLE SYSTEM` only | `DISTINCT ON`; `WITH TIES`; `TABLESAMPLE SYSTEM`/`BERNOULLI` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` (has its own `SAMPLE`) | not supported | not applicable | throws `NotSupportedException` |
| `PIVOT` / `UNPIVOT` source | throws `NotSupportedException` | not supported | native T-SQL `PIVOT`/`UNPIVOT` (raw identifiers and pivot values, always safely quoted) | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | not supported | not applicable | throws `NotSupportedException` |
| ClickHouse clauses (`FINAL`/`SAMPLE`/`PREWHERE`/`SETTINGS`/`LIMIT n BY`/`WITH TOTALS`/`GLOBAL IN`) | throws `NotSupportedException` | not supported | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | `Final()`/`Sample()`/`PreWhere()`/`Settings()`/`LimitBy()`/`WithTotals()`/`global_in` | not supported | not applicable | throws `NotSupportedException` |
| Join strictness (`ANY`/`ALL`/`ASOF`, `SEMI`/`ANTI`/`PASTE`) / `GLOBAL` join | throws `NotSupportedException` | not supported | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | `WithStrictness(...)` / `Global()` | not supported | not applicable | throws `NotSupportedException` |
| Dictionary lookups (`dictGet`) | throws `NotSupportedException` | not supported | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | throws `NotSupportedException` | `dict_get`/`dict_get_or_default`/`dict_has`/… (needs a configured dictionary) | not supported | not applicable | throws `NotSupportedException` |
| Provider table functions (`FROM` source) | `json_each`/`json_tree` | no SQLite-specific TVF translation | `string_split`/`openjson`/`containstable`/`freetexttable` | `generate_series`/`unnest`/`regexp_matches`/`jsonb_to_recordset` | throws `NotSupportedException` | throws `NotSupportedException` | `numbers`/`zeros`/`generateRandom`/`values` (`url`/`s3`/`file`/`remote`/`cluster` pre-declared, distributed execution out of scope) | not supported | not applicable | TVF source not supported |
| Filtered aggregates (`FILTER (WHERE …)` / `-If`) | ANSI `count(*) filter (where …)` | not supported | throws `NotSupportedException` | ANSI `filter (where …)` (9.4+; version-gated) | throws `NotSupportedException` | throws `NotSupportedException` | `-If` combinator (`countIf`/`sumIf`/…) | not supported | not applicable | throws `NotSupportedException` |
| Ordered-set / boolean / regression aggregates | throws `NotSupportedException` | not supported | window `percentile_cont(f) within group (order by x) over (…)` (2012+) | `percentile_cont`/`percentile_disc`/`mode`, `bool_and`/`bool_or`/`every`, `regr_*` | throws `NotSupportedException` | window `percentile_cont` (10.3+) | `quantile*`/`median` (own family); no `bool_and`/`regr_*` | not supported | not applicable | throws `NotSupportedException` |
| Median (native composition) | throws `NotSupportedException` (`SqlFunctions.Sqlite.median`) | not supported | `SqlFunctions.SqlServer.median(v).Over(…)` → `percentile_cont(0.5) within group (order by v) over (…)`, analytic: one row per input row, partition-only window | `SqlFunctions.Postgres.median(() => v)` → `percentile_cont(0.5) within group (order by v)`, aggregate: one row per group; the sort expression must be floating-point | throws `NotSupportedException` (`SqlFunctions.MySql.median`; message names MySQL) | `SqlFunctions.MySql.median(v).Over(…)` → `percentile_cont(0.5) within group (order by v) over (…)`, analytic: one row per input row, partition-only window | `SqlFunctions.ClickHouse.median(v)` → `toFloat64(median(v))`, aggregate: one row per group | not supported | not applicable | throws `NotSupportedException` |
| Generic `percentile(fraction, value)` | throws `NotSupportedException` (`SqlFunctions.Sqlite.percentile`) | not supported | throws `NotSupportedException` (`SqlFunctions.SqlServer.percentile`) | throws `NotSupportedException` (`SqlFunctions.Postgres.percentile`) | throws `NotSupportedException` (`SqlFunctions.MySql.percentile`, names MySQL) | throws `NotSupportedException` (`SqlFunctions.MySql.percentile`, names MariaDB) | throws `NotSupportedException` (`SqlFunctions.ClickHouse.percentile`) | not supported | not applicable | throws `NotSupportedException` |
| PostgreSQL settings & sequences | throws `NotSupportedException` | not supported | throws `NotSupportedException` | `current_setting`/`set_config`, `nextval`/`setval`/`currval`/`lastval` | throws `NotSupportedException` | sequences via `SqlFunctions.MySql` (`next_value_for`/`nextval`/`setval`/`lastval`) | throws `NotSupportedException` | not supported | not applicable | throws `NotSupportedException` |
| Provider scalar-function library (`SqlFunctions.<Provider>`) | `SqlFunctions.Sqlite` (core scalars, JSON1, date, math, FTS3/4/5 query) | no provider-specific library | `SqlFunctions.SqlServer` (T-SQL library, XML methods, JSON-as-text, `string_split`/`openjson`) | `SqlFunctions.Postgres` (arrays, JSON/JSONB, ranges, aggregate families, full-text `ts_*`, settings/sequences, `regexp_*`) | `SqlFunctions.MySql` (string/date/hash/inet/JSON) | inherits `SqlFunctions.MySql` + MariaDB additions (`nvl`, `add_months`, `to_char`, `xxh3`, sequences, …); `months_between`/`to_date`/`to_number`, `xxh3`/`xxh32` and the UUID generators are version-gated (12.2.1 / 12.3 / 12.2.1; 13.1; 11.7) and refused by an unversioned context | `SqlFunctions.ClickHouse` (quantile/uniq/topK/sequence aggregates, arrays, maps, hashes, dictionaries, table functions) | not supported | not applicable | none (`SqlFunctions.Sql` evaluates in-process) |
| Row values / tuples (`(a, b)`, element access, row comparison) | flat `(a, b)` constructor as a direct `==`/`!=` predicate operand (inline `.ItemN` folds; projection/ordering/grouping/function arguments and server-side `.ItemN` throw `NotSupportedException`) | not specified | throws `NotSupportedException` | `ROW(a, b)`, `(row).fN`, `ROW(...) = ROW(...)`; a single raw `ROW(...)` (arity 1..7) materialises into `System.Tuple<...>` via `ExecuteRaw(...).Read<T>()` over the ordinary connection string, while a caller-registered named composite materialises into the named type when the caller supplies a configured `NpgsqlDataSource`; `ValueTuple`, arity ≥8, a nested/empty `ROW`, several/mixed record columns, an unregistered composite and a composite declared as `System.Tuple` throw `NotSupportedException` | flat `(a, b)` constructor as a direct `==`/`!=` predicate operand (inline `.ItemN` folds; server-side `.ItemN` throws) | same as MySQL | `tuple(a, b)`, `tupleElement`, comparison | not supported | not applicable | throws `NotSupportedException` |
| Tuple `IN`/`Contains` over a value list (arity 1..7) | `(a, b) IN (VALUES (@p0, @p1), ...)` | not supported | throws `NotSupportedException` for **every** tuple form (incl. null collection/entry, arity ≥8, nested) — `SQL Server does not support tuple IN/Contains translation.` | `ROW(a, b) IN (ROW(@p0, @p1), ...)` | `(a, b) IN ((@p0, @p1), ...)` | same as MySQL | `tuple(a, b) IN (tuple(@p0, @p1), ...)`; `global_in` renders `GLOBAL IN` | not supported | not applicable | evaluated in process against the in-memory rows (`Enumerable.Contains`; no rejection) |
| Vector nearest-neighbor search (`VectorSearch`) | not specified | not specified | [SQL Server 2025+](sqlserver.md#vector-search) | [pgvector](postgres.md#pgvector) | not specified | not specified | [ClickHouse 25.8](clickhouse.md#vector-search) | not specified | [Existing vector index](valkey.md#find-the-nearest-vectors), `FLAT` (exact) or `HNSW` (approximate) | not specified |

Explicit NULL placement ([`NullsPosition`](xref:NextORM.Core.NullsPosition)) is **native** on SQLite, libSQL,
PostgreSQL and ClickHouse (`NULLS FIRST`/`NULLS LAST`) and a **portable `CASE` emulation** on SQL Server,
MySQL and MariaDB (`CASE WHEN k IS NULL THEN … END ASC, k`); placement is independent of direction, and the
emulating providers fail closed on `DISTINCT`/`DISTINCT ON` shapes that cannot carry the repeated key (see
[Sorting and paging](../guide/06-sorting-and-paging.md#null-ordering-and-placement)).

## Provider differences: unification decisions

Where providers differ, nextorm either **unifies** the surface in code, **gates** the feature so an
unsupported provider throws `NotSupportedException`, or **documents** the difference and leaves it
provider-specific. The decision for every known divergence:

| Difference | Decision | Rationale / hook |
|---|---|---|
| `date_add`/`date_diff`/`date_trunc` accepted fields | **Leave provider-specific, gated per field** | `SupportsDateAddField`/`SupportsDateDiffField`/`SupportsDateTruncField` reject an unsupported field; a single normalized set would silently change results (SQLite folds `millisecond`/`quarter`, SQL Server has no `decade`/`century`/`millennium`). |
| `FULL JOIN` on MySQL/MariaDB | **Gated, no polyfill** | `SupportsFullJoin => false`; a `LEFT JOIN … UNION … RIGHT JOIN` rewrite changes row shape/deduplication and can defeat the planner, so it is never emitted implicitly. |
| `CUBE`/`GROUPING SETS` on MySQL/MariaDB (and all of `ROLLUP`/`CUBE`/`GROUPING SETS` in-memory) | **Gated, no polyfill** | `SupportsCube`/`SupportsGroupingSets`; a `UNION ALL` emulation multiplies scans and changes semantics (`GROUPING()`), so it is left to raw SQL. |
| `GREATEST`/`LEAST` NULL semantics | **Documented difference** | PostgreSQL/SQL Server 2022+/ClickHouse ignore NULL arguments; MySQL/MariaDB and SQLite return NULL when any argument is NULL. Availability is gated by `SupportsGreatestLeast`; the NULL behaviour is not rewritten. |
| Cross-provider scalar functions (`left`/`rpad`/`concat_ws`/`translate`/`ascii`/…) | **Unified, gated per name** | [`IScalarFunctions`](xref:NextORM.Core.IScalarFunctions) renders each provider's native form (SQLite `substr`/`unicode`, SQL Server `REPLICATE`-based pads, ClickHouse `*UTF8`); a name a provider cannot express is rejected. `concat_ws` NULL handling and negative-`n` `left`/`right` are documented differences, not rewritten. |
| Date/number formatting templates (`to_char`, `FORMAT`, `strftime`, `formatDateTime`) | **Closed — not unifiable** | The template languages are incompatible, so formatting stays provider-specific `[SqlFunction]` UDFs; there is no portable `template` argument. |
| `FOR JSON` / `FOR XML` | **Gated (SQL Server)** | `SupportsForJson`/`SupportsForXml`. |
| Statement-level query hints | **Unified** | SQL Server `OPTION (...)`, PostgreSQL/MySQL/MariaDB inline `/*+ ... */`; SQLite/ClickHouse have no syntax and stay gated (see [Query hints](../guide/15-query-hints.md)). |
| Query tags (`WithTag`) | **Unified** | A portable `/* tag */` block comment right after `SELECT` on every SQL provider; the native SQL Server `OPTION (LABEL)` and ClickHouse `log_comment` are not used, and in-memory accepts the call as a no-op (see [Query tags](../guide/15-query-hints.md)). |
| Locking table hints vs index hints | **Leave provider-specific** | `WITH (NOLOCK)` has no equivalent in MySQL/MariaDB/SQLite index hints (`USE INDEX`/`INDEXED BY` change the plan, not locking), so only SQL Server is wired (`SupportsTableHints`). |
| Join / subquery / tables-in-scope hints | **Two forms** | SQL Server renders a join hint inside the join (`INNER LOOP JOIN`) and a tables-in-scope hint as `WITH (...)` on every table; PostgreSQL/MySQL/MariaDB fold all three into the inline `/*+ ... */` comment; SQLite/ClickHouse/in-memory reject them (see [Query hints](../guide/15-query-hints.md#join-subquery-and-tables-in-scope-hints)). |
| Row-locking wait modes (`NOWAIT`/`SKIP LOCKED`) | **Unified** | [`ILockRenderer.Render`](xref:NextORM.Core.ILockRenderer.Render(NextORM.Core.LockMode,NextORM.Core.LockWaitMode,NextORM.Core.KeywordCase)) emits each capable provider's native form: PostgreSQL/MySQL/MariaDB append `NOWAIT`/`SKIP LOCKED` (MySQL switches a shared lock to `FOR SHARE`), SQL Server adds `NOWAIT`/`READPAST` to the locking table hint (`READPAST` approximates `SKIP LOCKED`); SQLite/ClickHouse/in-memory reject any row lock. |
| Raw SQL as a composable `FROM` source | **Unified** | `FromSql` + `SupportsRawSqlSource` on every SQL provider (see [Raw SQL](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source)). |
| Per-query source override levels | **Gated per level** | `MakeQualifiedTableName` plus `SupportsCrossDatabase`/`SupportsLinkedServer`: a provider that cannot express a level rejects `WithDatabase`/`WithServer` with `NotSupportedException` instead of silently dropping the qualifier. Schema/data-table naming and raw `WithTableExpression` are the universal levels on SQL providers. |
| `INTERSECT ALL`/`EXCEPT ALL` | **Gated** | PostgreSQL, MariaDB, and ClickHouse support these variants in SQL. The in-memory provider evaluates them over buffered sources. |
| Server-version-gated syntax (`FILTER` on PostgreSQL; `UPDATE ... RETURNING` and the post-11.4 native functions on MariaDB) | **Gated by an explicitly configured version** | The provider carries the server `Version` (`SupportsUpdateReturning` reflects the MariaDB gate). PostgreSQL enables ANSI `FILTER` at 9.4+ and keeps the unset default at ≥9.4 (today's behaviour); MariaDB enables `UPDATE ... RETURNING` only at an explicit 13.0+ and each post-11.4 function only at its own minimum. There is no live server-version probing. PostgreSQL additionally fixes one version per concrete context type for the process lifetime; MariaDB imposes no such guard (each context carries its own dialect and capability predicate). |

The per-feature rows in the [limitations](../advanced/limitations.md) table spell out the resulting
runtime behaviour.

**Variability aggregates are unified, not left as a documented difference.** `Stdev`/`Stdevp`/`Var`/`Varp`
and the eight `Sql.stdev*`/`Sql.var*` facade forms return a structurally nullable `T?` on every provider:
a sample result over zero or one contributing non-null value is `null`, a population result over zero
values is `null` and over one value is `0.0`, and two or more values keep each provider's established
formula. The cardinality contract is the same for SQLite, PostgreSQL, SQL Server, MySQL/MariaDB and
ClickHouse; only the native function name differs (`stddev`/`stddev_pop`/`variance`/`var_pop`,
`stddev_samp`/`stddev_pop`/`var_samp`/`var_pop`, `stddevSamp`/`stddevPop`/`varSamp`/`varPop`). The
verification status of each provider is stated on its own page.

### Server-version gates

Two capabilities depend on the server version, and both are gated by an **explicitly configured
version** — nextorm never probes the live server. Pass the server version when the context is created
(the provider context has a constructor overload with a `Version` parameter); leaving it unset means PostgreSQL assumes 9.4 or later and emits `FILTER (WHERE ...)`, while MariaDB
leaves `UPDATE ... RETURNING` and the post-11.4 native functions disabled. PostgreSQL's filtered
aggregates require 9.4+ and throw `NotSupportedException` below it; MariaDB's `UPDATE ... RETURNING`
requires an explicit 13.0+, while `months_between`/`to_number` (12.2.1), `to_date` (12.3) and the UUID
generators (11.7) each require their own minimum, and vector search requires an explicit 11.7+ (`DotProduct` is refused by name at every version). PostgreSQL
enforces one immutable server version per **concrete context type** for the process lifetime, because the
cached `SELECT` SQL depends on the `FILTER` gate: a second PostgreSQL context of the same concrete type
that requests a different version throws `InvalidOperationException`, so declare a distinct context
subclass per PostgreSQL version. MariaDB imposes **no such guard**: each context carries its own dialect
and capability predicate, so different versions may be used on the same context type. Insert/delete
`RETURNING` and `ANY_VALUE` (`any_agg`, 13.2) are unaffected.

## How a dialect plugs in

A dialect implements [`ISqlDialect`](xref:NextORM.Core.ISqlDialect) or derives from [`SqlDialectBase`](xref:NextORM.Core.SqlDialectBase). In [`SqlDialectBase`](xref:NextORM.Core.SqlDialectBase) only
[`MakeParam`](xref:NextORM.Core.ISqlDialect.MakeParam(System.String)) and [`MakePage`](xref:NextORM.Core.ISqlDialect.MakePage(NextORM.Core.Paging,System.Text.StringBuilder,NextORM.Core.KeywordCase)) are abstract; every other member has a working ANSI default, so a dialect
overrides just what is different. Capability differences (paging requiring an `ORDER BY`, required
subquery aliases, `INTERSECT ALL`/`EXCEPT ALL`) are expressed as properties rather than special cases in
the SQL builder.

```csharp
// The built-in dialects are singletons exposed as a static Instance.
ISqlDialect sqlite = SqliteDialect.Instance;
ISqlDialect sqlServer = SqlServerDialect.Instance;
ISqlDialect postgres = PostgresDialect.Instance;
ISqlDialect mysql = MySqlDialect.Instance;
ISqlDialect mariaDb = MariaDbDialect.Instance;
ISqlDialect clickHouse = ClickHouseDialect.Instance;
```

A provider context returns its dialect from an overridden property:

```csharp
public class SqliteDataSession : DataSession
{
    public override ISqlDialect Dialect => SqliteDialect.Instance;
    // CreateDbConnection / CreateParam are provider specific.
}
```

The dialect contract deliberately excludes connection/parameter creation (`CreateConnection`/
`CreateParam`) and column mapping (`MapColumnExpression`): those live on the context, because they are a
separate axis from SQL text.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DCX-003`](../features/index.md#dcx-003) | Data source configuration with `DataSessionBuilder` |
| [`DCX-004`](../features/index.md#dcx-004) | Application-supplied `DbConnection` |

## See also

- [SQLite](sqlite.md)
- [libSQL](libsql.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [PgInline](pginline.md)
- [MySQL](mysql.md)
- [MariaDB](mariadb.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [MongoDB](mongodb.md)
- [Valkey](valkey.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.core/DataSession/Dialect/ISqlDialect.cs`, `src/nextorm.core/DataSession/Dialect/SqlDialectBase.cs`,
`tests/nextorm.sqlite.tests/Dialect/SqliteDialectTests.cs`, `tests/nextorm.sqlserver.tests/Dialect/SqlServerDialectTests.cs`,
`tests/nextorm.postgres.tests/Dialect/PostgresDialectTests.cs`, `tests/nextorm.mysql.tests/Dialect/MySqlDialectTests.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.clickhouse.tests/Dialect/ClickHouseDialectTests.cs`.
