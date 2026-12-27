# SQLite provider

> Use `nextorm.sqlite` for file-based or in-memory SQLite databases; it renders `$name` parameters, `limit`/`offset` paging, `ifnull` coalescing and `strftime` date parts, and registers custom `stdev`/`var` aggregates.

**Before you begin:** [Provider overview](overview.md) · [Quickstart](../getting-started/02-quickstart.md)

## Registering the provider

Choose the connection-string overload when the context should create and own the connection. Pass an
existing `DbConnection` when your application owns it. The first example uses a file path; in `DEBUG`
builds, `UseSqliteSession(string)` also checks that the file exists:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

var builder = new DataSessionBuilder().UseSqliteSession("app.db");
using var session = builder.CreateDataSession();
```

To reuse a caller-owned connection, pass the connection instead:

```csharp
using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
var builder = new DataSessionBuilder().UseSqliteSession(connection);
using var session = builder.CreateDataSession();
```

You can also construct the context directly:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

using IDataSession session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());
```

## Overview

[`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession) (`src/nextorm.sqlite/SqliteDataSession.cs`) wraps `Microsoft.Data.Sqlite`. It creates a
`SqliteConnection` from the connection string, registers the custom aggregate functions on every
connection it creates, and returns [`Instance`](xref:NextORM.Sqlite.SqliteDialect.Instance) from its `Dialect` property.

[`SqliteDialect`](xref:NextORM.Sqlite.SqliteDialect) (`src/nextorm.sqlite/SqliteDialect.cs`) is the dialect:

- parameter placeholder `$name`;
- string concatenation with `||`;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) renders `ifnull(a, b)`;
- [`MakeNow`](xref:NextORM.Core.ISqlDialect.MakeNow(System.Boolean)) renders `datetime('now')` for both local and UTC (`SQLite has no now()`);
- date parts use `cast(strftime(...) as integer)` for `year`/`month`/`day`/`hour`/`minute`/`second` and
  `dayofyear` (`%j`), falling back to ANSI `extract(part from value)` for anything else;
- `Math.Log` maps to `ln(...)` (SQLite's `log()` is base 10);
- paging is `limit n` / `limit n offset m`; offset without limit becomes `limit -1 offset m`.

## Custom aggregate functions

Microsoft.Data.Sqlite has no attribute-based auto-registration, so the core library registers its custom
aggregates explicitly and once per connection
(`src/nextorm.sqlite/SQLiteFunctions.cs`, called from [`OnConnectionCreated`](xref:NextORM.Sqlite.SqliteDataSession.OnConnectionCreated(System.Data.Common.DbConnection))):

| Function | Meaning |
|---|---|
| `stdev` | sample standard deviation (n−1) |
| `stdevp` | population standard deviation (n) |
| `var` | sample variance (n−1) |
| `varp` | population variance (n) |

The four share one `VarianceAccumulator`; a flavour returns `null` when there are too few non-null rows
(fewer than 2 for the sample flavour, fewer than 1 for the population flavour). Because the functions are
already named `stdev`/`var`, SQLite performs no aggregate name remapping.

That null promise survives the CLR boundary: the four entity terminals and the `Sql.stdev*`/`Sql.var*`
facade forms return `T?`, so a `null` from the accumulator reaches the caller as `null` instead of
throwing on a non-nullable `double`. A one-row population result is still `0.0`, and duplicates
collapsed by `DISTINCT` follow the same cardinality rule as the plain forms.

```csharp
var stddev = session.From<IComplexEntity>()
    .Select(x => SqlFunctions.Sql.stdev((double)x.Id))
    .First();
```

```sql
select stdev(cast(id as double precision))
 from complex_entity
```

## Date parts, coalesce and `LIKE`

```csharp
var query = session.From<IComplexEntity>()
    .Select(x => new
    {
        Year = x.Datetime!.Value.Year,
        Fallback = x.String ?? "",
    });
```

```sql
select cast(strftime('%Y', dt) as integer) as 'Year', ifnull(somestring, '') as 'Fallback'
 from complex_entity
```

`SqlFunctions.Sql.like(column, pattern)` and `SqlFunctions.Sql.like(column, pattern, escapeChar)` render a `like`
predicate; the string methods (`Contains`, `StartsWith`, `EndsWith`) are translated to `like` with the
appropriate wildcards.

## Paging

```csharp
session.From<IComplexEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<IComplexEntity>().Offset(10).Select(x => x.Id);    // limit -1 offset 10
```

```sql
select id
 from complex_entity limit 5 offset 10
select id
 from complex_entity limit -1 offset 10
```

SQLite has no `OFFSET` without `LIMIT`, so an offset-only query emits the sentinel `limit -1`.

## SQLite-only functions

`SqlFunctions.Sqlite` exposes the SQLite-only surface: the core scalars, JSON1, the aggregate functions,
the date helpers, the math-extension functions and the FTS3/FTS4/FTS5 full-text query surface.
`json_each`/`json_tree` and the FTS5 table-valued search are available as table functions. Other
providers reject every member of the surface with a `NotSupportedException`.

```csharp
session.From<IComplexEntity>()
    .Select(x => new
    {
        Json = SqlFunctions.Sqlite.json_extract<string>(x.String, "$.name"),
        Kind = SqlFunctions.Sqlite.@typeof(x.String),
        Total = SqlFunctions.Sqlite.total(x.NullableInt),
        Pi = SqlFunctions.Sql.pi()
    });
```

The shipped aggregate is `total(value)`: it returns `double` and never null, so an empty or all-null
group yields `0.0`.

### Full-text search (FTS3/FTS4/FTS5)

The FTS members query an FTS virtual table, and the SQLite-only maintenance command surface (the
`IDataSession.CreateSqliteFts5CommandBuilder(tableName)` factory, returning `SqliteFts5CommandBuilder`)
tunes it; nextorm never creates the table. Query support exists only when the SQLite build includes
the module (the bundled provider ships `fts3`, `fts4` and `fts5`). The scalar/table-valued FTS query
API lives on `SqlFunctions.Sqlite`; the maintenance commands are a separate command-builder surface,
not members of `SqlFunctions.Sqlite`. Both are separate from the cross-provider
`SqlFunctions.Sql.contains`/`freetext` predicates: those stay gated by
[`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText), which is `false` on SQLite, so
they throw `NotSupportedException`. Every FTS member is SQL-only — the in-memory provider throws
`NotSupportedException`.

| C# | SQLite | Module |
|---|---|---|
| `Match(tableOrColumn, query)` | `tableOrColumn MATCH query` | FTS3/4/5 |
| `MatchTable<TEntity>(table, query)` | `table(query)` as a `FROM` source | FTS5 |
| `FTS5bm25(table)` / `FTS5bm25(table, weights…)` | `bm25(table[, weights…])` | FTS5 |
| `Highlight(table, columnIndex, startMatch, endMatch)` | `highlight(...)` | FTS5 |
| `Snippet(table, columnIndex, startMatch, endMatch, ellipses, tokens)` | `snippet(...)` | FTS5 |
| `Rank(table)` | `table.rank` (hidden column) | FTS5 |
| `Rank(matchInfo)` | `rank(matchInfo)` (needs the `rank` UDF) | FTS3/4 |
| `RowId(table)` | `table.rowid` (hidden column) | FTS3/4 |
| `FTS3Offsets(table)` | `offsets(table)` | FTS3/4 |
| `FTS3MatchInfo(table[, format])` | `matchinfo(table[, format])` | FTS3/4 |
| `FTS3Snippet(table, …)` | `snippet(table, …)` | FTS3/4 |

The first argument of the auxiliary functions (and the table token of `Match`) is a **trusted constant**
table name; it is emitted as a quoted identifier, so never build it from user input. The FTS `query` is
bound as a parameter when it is a run-time value and inlined as a literal when it is constant.

```csharp
var query = "hello";

var rows = session.From<Article>()
    .Where(x => SqlFunctions.Sqlite.Match("article_fts", query))
    .OrderBy(x => x.RowId)
    .Select(x => new
    {
        x.RowId,
        x.Title,
        Score = SqlFunctions.Sqlite.FTS5bm25("article_fts"),
        Preview = SqlFunctions.Sqlite.Snippet("article_fts", 1, "[", "]", "...", 8)
    })
    .ToList();
```

```sql
select rowid, title, bm25("article_fts") as 'Score',
       snippet("article_fts", 1, '[', ']', '...', 8) as 'Preview'
 from article_fts
where "article_fts" match $query
order by rowid
```

FTS5 also has a table-valued `FROM` form, `MatchTable`, which composes like any other source
(`From(() => ...)`):

```csharp
var rows = session
    .From(() => SqlFunctions.Sqlite.MatchTable<Article>("article_fts", query))
    .OrderBy(x => x.RowId)
    .Select(x => new { x.RowId, x.Title })
    .ToList();
```

```sql
select rowid, title
 from "article_fts"($query) order by rowid
```

FTS3/4 has no built-in `rank`: SQLite resolves `rank(matchinfo(...))` through a **connection-registered
SQL UDF** named `rank`, which the provider does not register. Register it on every connection or the
query fails at execution with `SQLite Error 1: no such function: rank`:

```csharp
using Microsoft.Data.Sqlite;

using var connection = new SqliteConnection("Data Source=app.db");
connection.CreateFunction<byte[]?, long>("rank", static matchInfo =>
{
    // Score the matchinfo() blob (see SQLite's matchinfo documentation); this sample just sums bytes.
    long score = 0;
    if (matchInfo is not null)
        foreach (var b in matchInfo)
            score += b;
    return score;
});
```

```csharp
var scores = session.From<Article>()
    .Where(x => SqlFunctions.Sqlite.Match("article_fts", "hello"))
    .Select(x => new
    {
        x.RowId,
        Score = SqlFunctions.Sqlite.Rank(SqlFunctions.Sqlite.FTS3MatchInfo("article_fts"))
    })
    .ToList();
```

Creating and populating the index stays outside the query surface (create the virtual table with raw
SQL), but the FTS5 maintenance/control commands are available through the SQLite-only command builder
`IDataSession.CreateSqliteFts5CommandBuilder(string tableName)`:

| Operation | Rendered values | Notes |
|---|---|---|
| `AutoMerge(value)` | `('automerge', value)` | `value` is 0..16; other values throw |
| `CrisisMerge(value)` | `('crisismerge', value)` | `value` must be nonnegative; `0`/`1` pass through unchanged |
| `Merge(pages)` | `('merge', pages)` | any signed `int`, passed through unchanged |
| `Optimize()` | `('optimize')` | one-column form |
| `Rebuild()` | `('rebuild')` | one-column form; unavailable for contentless FTS5 tables |
| `IntegrityCheck(checkExternalContent = null)` | `('integrity-check')` / `('integrity-check', 0\|1)` | one-column when the flag is omitted; with `true` also verifies external content |

Each operation returns a new immutable builder; the terminals are `ToSql()` (renders without touching
the database), `Execute()` (`int` affected rows) and `ExecuteAsync(CancellationToken = default)`
(`Task<int>`). Calling a terminal before selecting an operation throws `InvalidOperationException`.
The two-column `"rank"` form is used by `automerge`/`crisismerge`/`merge`, the one-column form by
`optimize`/`rebuild` (and by `integrity-check` with the flag omitted). These are command-surface
statements — not scalar or table-valued functions and not part of `SqlFunctions.Sqlite`. The table name
is rejected if it is null, empty, whitespace or contains a NUL character.

```csharp
var builder = session.CreateSqliteFts5CommandBuilder("article_fts");
var sql = builder.AutoMerge(4).ToSql();
// INSERT INTO "article_fts" ("article_fts", "rank") VALUES ('automerge', 4)
var affected = builder.Optimize().Execute();
```

The builder is SQLite-only: on every other provider the surface throws
`NotSupportedException($"{dialect.GetType().Name} does not support SQLite FTS5 maintenance commands.")`
before any database access. On success, `Execute`/`ExecuteAsync` return the driver's affected-row
`int`, nonnegative for a successful maintenance command; nextorm promises no fixed count or value
(these are not page or repair counts). Native SQLite errors propagate. `Rebuild` is unavailable for
contentless FTS5 tables, and `IntegrityCheck(true)` also verifies external content.

See [SQLite-specific SQL](../guide/provider-specific-sql/sqlite.md) for the full list, the native SQLite
spelling and the version/build-option requirements.

## Limitations

SQLite has no `ANY`/`ALL` subquery support. `SqlFunctions.Sql.any(...)` / `SqlFunctions.Sql.all(...)` are translated to
SQL, and the database rejects them at execution time with a `SqliteException` — the failure is not raised
during translation.

```csharp
// Throws Microsoft.Data.Sqlite.SqliteException when executed.
await session.From<ISimpleEntity>()
    .Where(it => it.Id == SqlFunctions.Sql.any(session.From<IComplexEntity>().Select(c => c.Id)))
    .Select(it => it.Id)
    .ToListAsync();
```

[`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0})) and [`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) are rejected by the dialect with a `NotSupportedException` because SQLite
has no `intersect all` / `except all`.

The LOB streaming terminals (`ToStream`/`ToTextReader`) are supported for a single `byte[]`/`string` column (binary and text). SQLite has no row locator of its own, so `Microsoft.Data.Sqlite` returns a true streaming `SqliteBlob` only when the query also selects `rowid`; the dialect appends its trailing [`LobLocatorColumn`](xref:NextORM.Core.ISqlDialect.LobLocatorColumn) (`rowid`, with the payload staying at ordinal `0`). The source must therefore be a normal rowid table: on a `view` or a `WITHOUT ROWID` table the **single-column streaming** command fails closed with the raw `Microsoft.Data.Sqlite.SqliteException: no such column: rowid` — there is no buffered fallback **on that scalar/locator LOB path** (the multi-column `ToDataReader` below uses a separate, buffered, locator-free seam). See [Streaming large objects](../guide/28-large-objects.md).

The multi-column `ToDataReader`/`ToDataReaderAsync` terminal **is** supported on SQLite. It goes through a separate, locator-free seam (the per-call `storeInCache: false` buffered preparation, not the `SequentialAccess` LOB path): the `rowid` locator is never appended, so `FieldCount` equals the projection column count and the ordinals match `Select`. The reader is **buffered**, not chunked — a `byte[]`/`string` column inside a multi-column projection is read whole into managed memory — so for a single large LOB column prefer `ToStream`/`ToTextReader`. The returned reader is caller-owned: dispose it to release the provider reader and the per-call command; the context stays alive and usable.

SQLite's own FTS3/FTS4/FTS5 query surface is available (see [Full-text search](#full-text-search-fts3fts4fts5)), as is the SQLite-only FTS5 maintenance command builder (`CreateSqliteFts5CommandBuilder`); only the cross-provider `SqlFunctions.Sql.contains`/`freetext` predicates (gated by [`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText), `false` on SQLite) stay outside it. The maintenance surface is rejected on every non-SQLite provider with `NotSupportedException`, and `Rebuild` is unavailable for contentless FTS5 tables.

## Bulk insert

SQLite has no native bulk API, so every bulk write takes the portable `INSERT ... VALUES` path:
`Mode.Native` is refused by name before the source is enumerated, `Auto` always resolves to the portable
path, and `Portable` is the explicit form of the same thing. The certified configuration is a **file
database** (no cross-process server is involved).

- The batch is chunked by `MaxBatchSize`/`MaxParameters`/`MaxSqlLength`; each chunk is one statement.
- `KeepIdentity` writes the explicit identity column; `IgnoreDuplicates` uses `INSERT OR IGNORE`, and
  `Returning*` uses `RETURNING` (SQLite 3.35+).
- `CheckConstraints=false` is honoured by scoping `PRAGMA foreign_keys` around the write and is refused inside
  an active transaction (the pragma is a no-op there); `KeepNulls=false` needs a default-equivalent shape, and
  `TableLock`/`FireTriggers` are refused.
- `DatabaseName` renders an attached/main/temp database qualifier where the dialect can express it; `ServerName`
  is refused (no rerouting).
- `Timeout` is one whole-invocation budget around the writes; an expired budget is a `TimeoutException` and a
  caller cancellation always wins.

See [Bulk insert](../guide/22-bulk-insert.md).

## Provider differences

| Aspect | SQLite |
|---|---|
| Parameter placeholder | `$name` |
| Concat | `||` |
| Coalesce | `ifnull` |
| `greatest` / `least` | `max` / `min` (scalar, 2+ arguments; returns NULL when any argument is NULL) |
| Conditional function | `iif(cond, a, b)` (SQLite 3.32+) |
| Window functions | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` supported |
| Boolean literal | `1` / `0` |
| Identifier quoting | single quotes (`as 't1'`) |
| Derived table alias | not required |
| TVF alias | not required |
| `*ALL` | not supported |
| `ANY`/`ALL` subqueries | rejected by the database at execution |
| Full-text search | FTS3/FTS4/FTS5 query surface via `SqlFunctions.Sqlite` (`Match`, FTS5 `FTS5bm25`/`Highlight`/`Snippet`/`Rank`, FTS3/4 helpers, FTS5 table-valued `MatchTable`; FTS3/4 `Rank` needs a connection-registered `rank` UDF); plus the SQLite-only FTS5 maintenance command builder (`CreateSqliteFts5CommandBuilder`: `AutoMerge`/`CrisisMerge`/`Merge`/`Optimize`/`Rebuild`/`IntegrityCheck`, sync/async terminals returning the affected-row `int`); cross-provider `contains`/`freetext` throw |
| LOB streaming (`ToStream`/`ToTextReader`) | supported (`blob` / `text`; the source must expose `rowid` — a `view`/`WITHOUT ROWID` source fails with `SqliteException: no such column: rowid`) |
| Multi-column reader (`ToDataReader`/`ToDataReaderAsync`) | supported (buffered, locator-free; no chunked LOB; non-LOB projections and a LOB column inside a multi-column select) |
| Session/info functions | `version()` → `sqlite_version()` (no user/schema/database information) |

## Supported features

In the [provider feature registry](../features/provider-registry.md), `SQLITE` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-sqlite"></a>[`QCC-001-SQLITE`](#qcc-001-sqlite) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002-sqlite"></a>[`QCC-002-SQLITE`](#qcc-002-sqlite) | [Filter using `??` on a nullable property](../features/index.md#qcc-002) | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-sqlite"></a>[`QCC-003-SQLITE`](#qcc-003-sqlite) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-sqlite"></a>[`QCC-004-SQLITE`](#qcc-004-sqlite) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-sqlite"></a>[`QCC-005-SQLITE`](#qcc-005-sqlite) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-sqlite"></a>[`QCC-006-SQLITE`](#qcc-006-sqlite) | [`INNER JOIN`](../features/index.md#qcc-006) | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007-sqlite"></a>[`QCC-007-SQLITE`](#qcc-007-sqlite) | [`LEFT JOIN`](../features/index.md#qcc-007) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008-sqlite"></a>[`QCC-008-SQLITE`](#qcc-008-sqlite) | [`RIGHT JOIN`](../features/index.md#qcc-008) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009-sqlite"></a>[`QCC-009-SQLITE`](#qcc-009-sqlite) | [`FULL JOIN`](../features/index.md#qcc-009) | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010-sqlite"></a>[`QCC-010-SQLITE`](#qcc-010-sqlite) | [`CROSS JOIN`](../features/index.md#qcc-010) | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011-sqlite"></a>[`QCC-011-SQLITE`](#qcc-011-sqlite) | [Group by a field and count rows in each group](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-sqlite"></a>[`QCC-012-SQLITE`](#qcc-012-sqlite) | [Non-recursive CTE (`With`)](../features/index.md#qcc-012) | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013-sqlite"></a>[`QCC-013-SQLITE`](#qcc-013-sqlite) | [Typed recursive CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014-sqlite"></a>[`QCC-014-SQLITE`](#qcc-014-sqlite) | [`Union` of two compatible queries](../features/index.md#qcc-014) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-016-sqlite"></a>[`QCC-016-SQLITE`](#qcc-016-sqlite) | [`ROW_NUMBER()` with an `OVER` clause](../features/index.md#qcc-016) | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017-sqlite"></a>[`QCC-017-SQLITE`](#qcc-017-sqlite) | [Named windows (`WINDOW`)](../features/index.md#qcc-017) | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-019-sqlite"></a>[`QCC-019-SQLITE`](#qcc-019-sqlite) | [`UnionAll`](../features/index.md#qcc-019) | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020-sqlite"></a>[`QCC-020-SQLITE`](#qcc-020-sqlite) | [`Intersect`](../features/index.md#qcc-020) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021-sqlite"></a>[`QCC-021-SQLITE`](#qcc-021-sqlite) | [`Except`](../features/index.md#qcc-021) | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022-sqlite"></a>[`QCC-022-SQLITE`](#qcc-022-sqlite) | [`UnionBy`](../features/index.md#qcc-022) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023-sqlite"></a>[`QCC-023-SQLITE`](#qcc-023-sqlite) | [`IntersectBy`](../features/index.md#qcc-023) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024-sqlite"></a>[`QCC-024-SQLITE`](#qcc-024-sqlite) | [`ExceptBy`](../features/index.md#qcc-024) | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-sqlite"></a>[`QEX-001-SQLITE`](#qex-001-sqlite) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-sqlite"></a>[`QEX-002-SQLITE`](#qex-002-sqlite) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-sqlite"></a>[`QEX-003-SQLITE`](#qex-003-sqlite) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004-sqlite"></a>[`QEX-004-SQLITE`](#qex-004-sqlite) | [Streaming JSON export with `WriteJson` (flat projection)](../features/index.md#qex-004) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005-sqlite"></a>[`QEX-005-SQLITE`](#qex-005-sqlite) | [Streaming CSV export with `WriteCsv` (flat projection)](../features/index.md#qex-005) | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-006-sqlite"></a>[`QEX-006-SQLITE`](#qex-006-sqlite) | [Binary stream for one column with `ToStream`](../features/index.md#qex-006) | [Terminals](../guide/28-large-objects.md#terminals) |
| <a id="qex-007-sqlite"></a>[`QEX-007-SQLITE`](#qex-007-sqlite) | [`ToDataReader` for multiple columns](../features/index.md#qex-007) | [Terminals](../guide/28-large-objects.md#terminals) |

### Query functions

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qfn-001-sqlite"></a>[`QFN-001-SQLITE`](#qfn-001-sqlite) | [`SqlFunctions.Sql.count()` without `GroupBy` or pagination](../features/index.md#qfn-001) | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002-sqlite"></a>[`QFN-002-SQLITE`](#qfn-002-sqlite) | [`SqlFunctions.Sql.avg(x)` on a numeric field](../features/index.md#qfn-002) | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003-sqlite"></a>[`QFN-003-SQLITE`](#qfn-003-sqlite) | [Standard deviation with `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-sqlite"></a>[`QFN-004-SQLITE`](#qfn-004-sqlite) | [Variance with `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-sqlite"></a>[`QFN-006-SQLITE`](#qfn-006-sqlite) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [String and array aggregates](../scalar-functions/05-aggregates.md) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-sqlite"></a>[`QLN-001-SQLITE`](#qln-001-sqlite) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-sqlite"></a>[`QLN-002-SQLITE`](#qln-002-sqlite) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003-sqlite"></a>[`QLN-003-SQLITE`](#qln-003-sqlite) | [LINQ `Join` on keys from two mapped sources](../features/index.md#qln-003) | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

### SQL in queries

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qsl-001-sqlite"></a>[`QSL-001-SQLITE`](#qsl-001-sqlite) | [Raw SQL table source with `FromSql`](../features/index.md#qsl-001) | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002-sqlite"></a>[`QSL-002-SQLITE`](#qsl-002-sqlite) | [Replace the SQL of a typed query with `WithSql`](../features/index.md#qsl-002) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003-sqlite"></a>[`QSL-003-SQLITE`](#qsl-003-sqlite) | [SQL parameters in `FromSql`](../features/index.md#qsl-003) | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-sqlite"></a>[`DCX-001-SQLITE`](#dcx-001-sqlite) | [`IDataSession` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-sqlite"></a>[`DCX-002-SQLITE`](#dcx-002-sqlite) | [`IDataSession` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-sqlite"></a>[`DCX-003-SQLITE`](#dcx-003-sqlite) | [Data source configuration with `DataSessionBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004-sqlite"></a>[`DCX-004-SQLITE`](#dcx-004-sqlite) | [Application-supplied `DbConnection`](../features/index.md#dcx-004) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-sqlite"></a>[`DMP-001-SQLITE`](#dmp-001-sqlite) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-sqlite"></a>[`DMP-002-SQLITE`](#dmp-002-sqlite) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003-sqlite"></a>[`DMP-003-SQLITE`](#dmp-003-sqlite) | [`MappingVariant` for a SQL source](../features/index.md#dmp-003) | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

### Routing and sharding

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="drt-001-sqlite"></a>[`DRT-001-SQLITE`](#drt-001-sqlite) | [Route queries by topology with `UseDataRouting`](../features/index.md#drt-001) | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002-sqlite"></a>[`DRT-002-SQLITE`](#drt-002-sqlite) | [Select a bucket by key with `WithShardKey` in a SQL context](../features/index.md#drt-002) | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003-sqlite"></a>[`DRT-003-SQLITE`](#drt-003-sqlite) | [Read across buckets with `AcrossBuckets`](../features/index.md#drt-003) | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Diagnostics and access policies

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dob-001-sqlite"></a>[`DOB-001-SQLITE`](#dob-001-sqlite) | [Log executed SQL commands](../features/index.md#dob-001) | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002-sqlite"></a>[`DOB-002-SQLITE`](#dob-002-sqlite) | [Intercept commands with `IQueryInterceptor`](../features/index.md#dob-002) | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003-sqlite"></a>[`DOB-003-SQLITE`](#dob-003-sqlite) | [Intercept connection opening with `IConnectionInterceptor`](../features/index.md#dob-003) | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004-sqlite"></a>[`DOB-004-SQLITE`](#dob-004-sqlite) | [Observe query preparation with `IQueryPreparationInterceptor`](../features/index.md#dob-004) | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005-sqlite"></a>[`DOB-005-SQLITE`](#dob-005-sqlite) | [Entity read policy with `IEntityAccessPolicy`](../features/index.md#dob-005) | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-sqlite"></a>[`DWR-001-SQLITE`](#dwr-001-sqlite) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-sqlite"></a>[`DWR-002-SQLITE`](#dwr-002-sqlite) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-sqlite"></a>[`DWR-003-SQLITE`](#dwr-003-sqlite) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004-sqlite"></a>[`DWR-004-SQLITE`](#dwr-004-sqlite) | [Insert or update by key (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-sqlite"></a>[`DWR-006-SQLITE`](#dwr-006-sqlite) | [Update from a join (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| <a id="dwr-008-sqlite"></a>[`DWR-008-SQLITE`](#dwr-008-sqlite) | [Return rows after insert (`Returning`)](../features/index.md#dwr-008) | [Returning the inserted rows](../guide/17-insert-statement.md#returning-the-inserted-rows) |
| <a id="dwr-009-sqlite"></a>[`DWR-009-SQLITE`](#dwr-009-sqlite) | [Return rows after update (`Returning`)](../features/index.md#dwr-009) | [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| <a id="dwr-010-sqlite"></a>[`DWR-010-SQLITE`](#dwr-010-sqlite) | [Return rows after delete (`Returning`)](../features/index.md#dwr-010) | [Returning the removed rows](../guide/18-delete-statement.md#returning-the-removed-rows) |
| <a id="dwr-012-sqlite"></a>[`DWR-012-SQLITE`](#dwr-012-sqlite) | [`Portable` bulk insert](../features/index.md#dwr-012) | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

### Schema and migrations

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dsc-001-sqlite"></a>[`DSC-001-SQLITE`](#dsc-001-sqlite) | [Materialize a query into a table (`ToTable`)](../features/index.md#dsc-001) | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-002-sqlite"></a>[`DSC-002-SQLITE`](#dsc-002-sqlite) | [Materialize a query into a temporary table (`ToTempTable`)](../features/index.md#dsc-002) | [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| <a id="dsc-004-sqlite"></a>[`DSC-004-SQLITE`](#dsc-004-sqlite) | [Temporary view for a bucket group (`CreateView`)](../features/index.md#dsc-004) | [Temporary views on SQLite and PostgreSQL](../guide/20-create-table-as.md#temporary-views-on-sqlite-and-postgresql) |
| <a id="dsc-006-sqlite"></a>[`DSC-006-SQLITE`](#dsc-006-sqlite) | [NextORM model migration history](../features/index.md#dsc-006) | [Providers and sharding](../migrations/providers.md) |

### Commands and batches

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcm-001-sqlite"></a>[`DCM-001-SQLITE`](#dcm-001-sqlite) | [Parameterized `ExecuteRaw` command](../features/index.md#dcm-001) | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-003-sqlite"></a>[`DCM-003-SQLITE`](#dcm-003-sqlite) | [Table-valued parameter (`ProcedureParameter.Table`)](../features/index.md#dcm-003) | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| <a id="dcm-004-sqlite"></a>[`DCM-004-SQLITE`](#dcm-004-sqlite) | [SQL batch of read queries (`Batch`)](../features/index.md#dcm-004) | [Executing statements in one batch](../guide/25-sql-batch.md) |

### Transactions and savepoints

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dss-001-sqlite"></a>[`DSS-001-SQLITE`](#dss-001-sqlite) | [Start, commit, and roll back a transaction](../features/index.md#dss-001) | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| <a id="dss-002-sqlite"></a>[`DSS-002-SQLITE`](#dss-002-sqlite) | [Enlist a transaction from an application-supplied `DbConnection`](../features/index.md#dss-002) | [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction) |
| <a id="dss-003-sqlite"></a>[`DSS-003-SQLITE`](#dss-003-sqlite) | [Create a savepoint and roll back to it](../features/index.md#dss-003) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| <a id="dss-004-sqlite"></a>[`DSS-004-SQLITE`](#dss-004-sqlite) | [Release a savepoint on the server](../features/index.md#dss-004) | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-sqlite"></a>[`SPE-001-SQLITE`](#spe-001-sqlite) | [`IDataSession` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002-sqlite"></a>[`SPE-002-SQLITE`](#spe-002-sqlite) | [SQL provider dialect (`ISqlDialect`)](../features/index.md#spe-002) | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003-sqlite"></a>[`SPE-003-SQLITE`](#spe-003-sqlite) | [Structural SQL query construction (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

### Extension package operators

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pex-001-sqlite"></a>[`PEX-001-SQLITE`](#pex-001-sqlite) | [`SelectGroup` by property with `count()`](../features/index.md#pex-001) | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002-sqlite"></a>[`PEX-002-SQLITE`](#pex-002-sqlite) | [`SelectGroupHaving` with a count comparison](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-sqlite"></a>[`PEX-003-SQLITE`](#pex-003-sqlite) | [`SelectWhereMin` / `SelectWhereMax` for a single key](../features/index.md#pex-003) | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-001-sqlite"></a>[`PIN-001-SQLITE`](#pin-001-sqlite) | [EF Core bridge (`CreateNextOrmContext`)](../features/index.md#pin-001) | [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| <a id="pin-002-sqlite"></a>[`PIN-002-SQLITE`](#pin-002-sqlite) | [LINQPad driver in dynamic mode](../features/index.md#pin-002) | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003-sqlite"></a>[`PIN-003-SQLITE`](#pin-003-sqlite) | [LINQPad driver in static mode](../features/index.md#pin-003) | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004-sqlite"></a>[`PIN-004-SQLITE`](#pin-004-sqlite) | [Model migrations CLI (`nextorm-migrate`)](../features/index.md#pin-004) | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005-sqlite"></a>[`PIN-005-SQLITE`](#pin-005-sqlite) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider overview](overview.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [In-memory](in-memory.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `tests/nextorm.sqlite.tests/Dialect/SqliteDialectTests.cs:23,29,42,50`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:120,133,142,152,161,173,204,217,892`,
`tests/nextorm.integration.tests/Sqlite/SqliteSpecificTests.cs:16,30`,
`src/nextorm.sqlite/SqliteDialect.cs`, `src/nextorm.sqlite/SQLiteFunctions.cs`,
`src/nextorm.sqlite/SqliteDataSession.cs`, `src/nextorm.sqlite/DI/SqliteDataSessionOptionsBuilderExtensions.cs`.
