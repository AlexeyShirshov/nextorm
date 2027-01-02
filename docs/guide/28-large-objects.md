# Streaming large objects (BLOB/CLOB)

> Read a single large binary or text column as a `Stream`/`TextReader` without materialising the whole value in managed memory.

**Prerequisites:** [Querying and projections](../engine/index.md) · [Projections](../guide/02-projections.md) · [PostgreSQL](provider-specific-sql/postgresql.md) · [SQL Server](provider-specific-sql/sqlserver.md) · [Limitations](../advanced/limitations.md)

## Overview

A normal `byte[]`/`string` projection loads the entire value into managed memory: the row reader calls `GetValue`/`GetString` and creates an array or string for it. That allocation can become expensive for a multi-megabyte file, image, or document. On providers with streaming support, LOB terminals instead open the provider's streaming accessor (`DbDataReader.GetStream`/`GetTextReader`) and return an object you can read incrementally.

These LOB terminals stream one column from a row. To stream an entire result set instead, use the JSON terminal: [`WriteJson`](30-streaming-data.md#json) / `WriteJsonAsync` writes the query's `Select` projection to a caller-owned `Stream`, keeps live memory at O(buffer), and leaves the destination open. See [Streaming data to a Stream](30-streaming-data.md).

## Terminals

Sync overloads take the parameters as a `params ReadOnlySpan<object?>`:

```csharp
public static Stream ToStream(this QueryCommand<byte[]> command, params ReadOnlySpan<object?> parameters);
public static Stream ToStream(this QueryCommand<byte[]> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);

public static TextReader ToTextReader(this QueryCommand<string> command, params ReadOnlySpan<object?> parameters);
public static TextReader ToTextReader(this QueryCommand<string> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);
```

Async overloads take the parameters as a `params object?[]` (opening is asynchronous; the `CancellationToken` overload also cancels the open):

```csharp
public static Task<Stream> ToStreamAsync(this QueryCommand<byte[]> command, params object?[] parameters);
public static Task<Stream> ToStreamAsync(this QueryCommand<byte[]> command, CancellationToken cancellationToken, params object?[] parameters);

public static Task<TextReader> ToTextReaderAsync(this QueryCommand<string> command, params object?[] parameters);
public static Task<TextReader> ToTextReaderAsync(this QueryCommand<string> command, CancellationToken cancellationToken, params object?[] parameters);
```

The terminals are extension methods on [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1), the type returned by [`Select`](xref:NextORM.Core.EntityBuilder`1.Select``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})). Project exactly one `byte[]` or `string` column before calling one. Each call creates a fresh command with `storeInCache: false`, so a LOB terminal never reuses the shared buffered command for the same query shape.

Choose a terminal based on the value you need to read:

| Need | Projection | Terminal |
|---|---|---|
| Read one binary column incrementally | Exactly one `byte[]` column | `ToStream` / `ToStreamAsync` |
| Read one text column incrementally | Exactly one `string` column | `ToTextReader` / `ToTextReaderAsync` |
| Read a multi-column or multi-row result through a provider reader | A query projection | `ToDataReader` / `ToDataReaderAsync` |

Provider support differs: only some providers offer database-backed streaming, while in-memory wraps an already materialized value. Check [Providers](#providers) before choosing a terminal.

## Usage

```csharp
using var session = new DataSessionBuilder().UsePostgresSession(connectionString).CreateDataSession();

// BLOB
await using var stream = session.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();                         // reader opened with CommandBehavior.SequentialAccess

var buffer = new byte[81920];
int read;
while ((read = await stream.ReadAsync(buffer)) > 0)
    await destination.WriteAsync(buffer.AsMemory(0, read));

// CLOB
using var reader = session.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();

var chars = new char[8192];
int n;
while ((n = await reader.ReadAsync(chars, 0, chars.Length)) > 0)
    _ = chars[n];
```

The async form opens the command against the database; bring your own parameters through the trailing `params` list:

```csharp
Stream stream = await session.From<BinaryEntity>()
    .Where(x => x.Id == id)
    .Select(x => x.Payload)
    .ToStreamAsync(cancellationToken, id);
```

## Named columns and row streaming

The named-column surface (`From("table")`) also supports streaming members in an `IAsyncEnumerable` projection. The accessors are [`TableAlias.GetStream`](xref:NextORM.Core.TableAlias.GetStream(System.String)) / [`TableAlias.GetTextReader`](xref:NextORM.Core.TableAlias.GetTextReader(System.String)) and the indexer members [`TableColumn.AsStream`](xref:NextORM.Core.TableColumn.AsStream) / [`TableColumn.AsTextReader`](xref:NextORM.Core.TableColumn.AsTextReader).

Follow these rules for each row:

1. Put the `Stream` or `TextReader` member **last** in the projection, after all scalar columns. The member opens lazily from the sequential-access reader.
2. Consume the value fully and dispose the stream or reader inside the loop before advancing. The enumerator owns the reader and its per-call command; SQLite also requires the per-row handle to be released because its `rowid` locator keeps the statement pinned.
3. Treat the handle as invalid as soon as `MoveNext` advances. Do not rely on what happens if you use it afterward: PostgreSQL may return the **next** row's bytes, SQL Server throws `ObjectDisposedException`, and SQLite returns end-of-stream at the end of the blob. The only guarantee is that a stale handle never returns the row's data.

```csharp
await foreach (var row in session.From("documents")
    .Where(t => t.GetInt32("id") == id)
    .Select(t => new { Id = t.GetInt32("id"), Data = t.GetStream("data") })
    .ToAsyncEnumerable(cancellationToken))
{
    // The stream is valid only until the next MoveNext: read and release it before iterating.
    await using var data = row.Data;
    await data.CopyToAsync(destination, cancellationToken);
}
```

A row projection that contains a streaming member is prepared fresh with
`CommandBehavior.SequentialAccess` and is never written to the plan cache, so an ordinary buffered
projection of the same shape keeps its plan. On SQLite the `rowid` locator is appended to these rows
too, so the source must be a rowid-bearing table. MySQL/MariaDB and ClickHouse do **not** provide
memory-bounded LOB streaming: their drivers buffer the whole value even under
`CommandBehavior.SequentialAccess`, so those dialects deliberately leave
[`ISqlDialect.SupportsSequentialAccess`](xref:NextORM.Core.ISqlDialect.SupportsSequentialAccess) at
its `false` default and the terminal throws `NotSupportedException` when the query is executed
(`MySqlConnector`'s `GetStream`/`GetTextReader` both allocate with the value — measured ratio ≈ 4–8,
and `ClickHouse.Driver`'s `GetStream` is not implemented at all). There is no streaming benefit to
unlock, so use the buffered `byte[]`/`string` projection there instead.

## Providers

| Provider | `ToStream` / `ToTextReader` |
|---|---|
| PostgreSQL | supported (`bytea` / `text`) |
| SQL Server | supported (`varbinary(max)` / `nvarchar(max)`; the streaming mode is `CommandBehavior.SequentialAccess`) |
| SQLite | supported (`blob` / `text`; the source must expose `rowid`) |
| MySQL / MariaDB | `NotSupportedException` (the driver buffers; not memory-bounded) |
| ClickHouse | `NotSupportedException` (`GetStream` not implemented; `GetTextReader` buffers) |
| In-memory | supported (`MemoryStream`/`StringReader` over the single materialized value; see [In-memory](#in-memory)) |

**PostgreSQL, SQL Server, and SQLite** support streaming. The streaming terminal is opt-in: the ordinary buffered `byte[]`/`string` projection keeps working on every provider, and DML of a LOB is out of scope. MySQL/MariaDB and ClickHouse reject the terminal with a `NotSupportedException` whose message names the provider, because their drivers do not offer memory-bounded LOB reads (they buffer the whole value; `SequentialAccess` does not change the allocations, and ClickHouse's `GetStream` is not implemented), so [`SupportsSequentialAccess`](xref:NextORM.Core.ISqlDialect.SupportsSequentialAccess) is deliberately `false` for them — the buffered projection is the supported path. The in-memory provider supports the scalar terminals as well, but with no `DbDataReader` to stream from it returns a plain BCL object over the materialized value — see [In-memory](#in-memory).

The multi-column [`ToDataReader`](#multiple-columns-todatareader) terminal is available on PostgreSQL, SQL Server, and SQLite. PostgreSQL and SQL Server return a sequential-access command. SQLite instead returns a **buffered, locator-free** reader: it does not open the query with `SequentialAccess` or append `rowid`, so `FieldCount` matches the projection and the ordinals match `Select`. MySQL/MariaDB and ClickHouse reject this terminal because they do not support sequential access; in-memory rejects it because no `DbDataReader` is available:

| Provider | `ToDataReader` / `ToDataReaderAsync` |
|---|---|
| PostgreSQL | supported (sequential-access) |
| SQL Server | supported (sequential-access) |
| SQLite | supported (buffered, locator-free; no chunked LOB) |
| MySQL / MariaDB | `NotSupportedException` |
| ClickHouse | `NotSupportedException` |
| In-memory | `NotSupportedException` |

On the **single-column streaming** terminals and named-column row streaming, SQLite has no row locator of its own, so `Microsoft.Data.Sqlite` returns a true streaming `SqliteBlob` only when the query also selects `rowid`. The dialect appends its own trailing locator column — [`ISqlDialect.LobLocatorColumn`](xref:NextORM.Core.ISqlDialect.LobLocatorColumn), `"rowid"` on SQLite and `null` on PostgreSQL/SQL Server — so the payload stays at ordinal `0` and is not part of the user projection. The query source must therefore be a normal rowid table: on a `view` or a `WITHOUT ROWID` table the single-column streaming command fails closed with the raw `Microsoft.Data.Sqlite.SqliteException: no such column: rowid` — there is no buffered fallback on that path. The multi-column `ToDataReader` does **not** use it: it prepares a locator-free buffered command (no `SequentialAccess`, no `rowid`), so it is not tied to a rowid-bearing source.

### In-memory

[`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) has no `DbDataReader`, so the scalar LOB terminals do not open a provider reader. They query the in-memory source as usual and wrap the single projected value in a plain BCL object owned by the caller: `ToStream`/`ToStreamAsync` return a `MemoryStream` over the `byte[]`, and `ToTextReader`/`ToTextReaderAsync` return a `StringReader` over the `string`. The projection must still be exactly one `byte[]`/`string` column.

Only the first row is read. An empty result and a first value that is `NULL` both return `Stream.Null`/`TextReader.Null` — the in-memory scalar API does not distinguish "no row" from "row with a `NULL` LOB". Nothing on the context needs disposing and the context need not stay alive while the returned object is read: it is an ordinary `MemoryStream`/`StringReader` that owns no reader or command. Because the value is already materialized, there is no O(buffer) streaming benefit in memory — the whole value is in managed memory either way.

`ToDataReader`/`ToDataReaderAsync` remain unsupported on the in-memory provider (`NotSupportedException`): there is no `DbDataReader` to hand back.

### SQLite query shapes

SQLite can append its locator only to a **single-source projection over a rowid-bearing table**. Queries with joins, `DISTINCT`/`DISTINCT ON`, `UNION`, `GROUP BY`, or aggregates are **not supported**; they may fail with a SQLite driver error rather than an early validation error.

For a single-column projection, a raw [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) override is rejected with `NotSupportedException`: nextorm cannot safely add a `rowid` locator to caller-supplied SQL. A raw projection with two or more columns is rejected with the usual `InvalidOperationException`.

## Exactly one column

The terminal reads column ordinal `0` and requires **exactly one** column: zero or several columns throw `InvalidOperationException`. The single column must also be a valid `byte[]`/`string`; when it is of the wrong type the error surfaces from the provider's `GetStream`/`GetTextReader` (the exact exception type depends on the driver). To read several columns — or several rows — through a `DbDataReader`, use the [`ToDataReader`](#multiple-columns-todatareader) escape hatch below.

## Multiple columns: `ToDataReader`

When the projection has more than one column, or you need every row without materialising the result, use the `ToDataReader`/`ToDataReaderAsync` terminals. They return a caller-owned [`DbDataReader`](https://learn.microsoft.com/dotnet/api/system.data.common.dbdatareader) over the provider's command — a sequential-access command on PostgreSQL/SQL Server, a buffered locator-free command on SQLite:

```csharp
public static DbDataReader ToDataReader<TResult>(this QueryCommand<TResult> command, params ReadOnlySpan<object?> parameters);
public static DbDataReader ToDataReader<TResult>(this QueryCommand<TResult> command, CancellationToken cancellationToken, params ReadOnlySpan<object?> parameters);

public static Task<DbDataReader> ToDataReaderAsync<TResult>(this QueryCommand<TResult> command, params object?[] parameters);
public static Task<DbDataReader> ToDataReaderAsync<TResult>(this QueryCommand<TResult> command, CancellationToken cancellationToken, params object?[] parameters);
```

```csharp
using var reader = session.From<Document>()
    .Where(x => x.Id == id)
    .Select(x => new { x.Id, x.Body })
    .ToDataReader(id);

while (reader.Read())
{
    var id2 = reader.GetInt64(0);
    var body = reader.IsDBNull(1) ? null : reader.GetString(1);
}
```

The terminal does **not** apply the single-column guard: it hands the provider reader over as-is, so the [streaming projection contract](#ownership-and-disposal) still applies:

* **Forward-only, sequential access (PostgreSQL, SQL Server).** Read columns in ascending ordinal order and do not read a column twice; a LOB column must be read before any later column. On SQLite the reader is **buffered** instead: it is not opened with `SequentialAccess`, ordinals may be read in any order, and `FieldCount` equals the projection column count (no appended `rowid` locator). The reader is forward-only on every provider.
* **SQLite is buffered, not chunked.** A `byte[]`/`string` column in a multi-column SQLite projection is read whole into managed memory (`Select(x => new { x.Id, x.Body })` round-trips `Body` via `GetString`/`GetValue`); there is no `SqliteBlob` chunking and therefore no O(buffer) benefit for that column. For a single large column on SQLite use `ToStream`/`ToTextReader`, which do stream.
* **Ownership.** The returned reader owns the underlying `DbDataReader` and the per-call `DbCommand`; dispose it (`await using` on the async path) to release both. The context stays alive and usable.
* **Cancellation.** The token cancels opening the reader; it is also linked into `Read`/`ReadAsync` and `NextResult`/`NextResultAsync`.

`ToDataReader` is supported on SQLite for non-LOB projections and, with the buffered caveat above, for a LOB column inside a multi-column projection. MySQL/MariaDB and ClickHouse reject the terminal because they have no sequential-access support, and the in-memory provider rejects it because it has no `DbDataReader`.

## `SequentialAccess` and the plan cache

The command is opened with [`CommandBehavior.SequentialAccess`](https://learn.microsoft.com/dotnet/api/system.data.commandbehavior), which tells the provider to hand the LOB bytes over as they are read rather than buffering the value. The streaming terminal prepares a **fresh per-call command** with `storeInCache: false`, so it **never touches the plan cache** — it neither reads nor writes an entry. A buffered query of the same SQL shape keeps its ordinary plan (without `SequentialAccess`) and does not reuse the LOB command. The observable guarantee is the same — the buffered and streaming forms never share a plan — but the mechanism is the per-call preparation, not a discriminator in the plan-cache key.

## Ownership and disposal

The returned `Stream`/`TextReader` **owns** the underlying `DbDataReader` and a per-call `DbCommand`. Disposing the stream (preferably with `await using` on the async path) releases both and returns the connection to the pool; the [`DataSession`](xref:NextORM.Core.DataSession) itself is **not** closed and can serve further queries. The context must stay alive while the stream is read: opening a terminal when the context is already disposed throws `ObjectDisposedException`.

For the single-column `ToStream`/`ToTextReader` terminals on database providers, release also follows normal exhaustion: when a read reports end-of-stream (or a text read reports it through `-1`/`0`/`null`, or `ReadToEnd` completes), the stream resources and the per-call command and lease are released automatically, without waiting for `Dispose`, and further reads keep reporting end-of-stream. Disposing before exhaustion — including after cancellation — releases exactly the same set, so still dispose the stream or reader when you stop early. A query with no rows releases the reading resources at open and returns `Stream.Null`/`TextReader.Null`. None of these outcomes closes the borrowed session or completes a caller-owned transaction; that remains the caller's explicit action. The multi-column `ToDataReader` terminal above is unchanged: dispose its reader to release it.

On the in-memory provider none of this applies: the returned `MemoryStream`/`StringReader` owns no reader or command, so disposing it releases nothing on the context, and the context need not stay alive while the object is read (opening the terminal on an already-disposed context still throws `ObjectDisposedException`).

## Memory and async

Memory use is O(buffer): only the chunk you request is materialised, never the whole value. `ToStreamAsync`/`ToTextReaderAsync` open the reader and command asynchronously, but the provider getter itself (`GetStream`/`GetTextReader`) is synchronous — so the asynchronous part is the reading you drive through `Stream.ReadAsync`/`TextReader.ReadAsync` on the returned object. Cancellation is honoured while opening and surfaces as an exception without leaking the reader or the command.

On the in-memory provider the value is materialised before the terminal wraps it, so memory is O(value), not O(buffer), and `ReadAsync` on the returned `MemoryStream`/`StringReader` is the ordinary BCL async surface with no provider round-trip.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`QEX-006`](../features/index.md#qex-006) | Binary stream for one column with `ToStream` |
| [`QEX-007`](../features/index.md#qex-007) | `ToDataReader` for multiple columns |

## See also

* [Projections](../guide/02-projections.md)
* [Streaming data to a Stream](30-streaming-data.md)
* [Raw SQL](14-raw-sql.md)
* [PostgreSQL provider](../connecting-providers/postgres.md) · [SQL Server provider](../connecting-providers/sqlserver.md)
* [Limitations and out-of-scope features](../advanced/limitations.md)

---

Source: `src/nextorm.core/Query/Commands/QueryCommandExtensions.cs`, `src/nextorm.core/DataSession/Results/CommandReaderOwner.cs`,
`src/nextorm.core/DataSession/Lob/LobDataReader.cs`,
`tests/nextorm.integration.tests/CommonTestSuite/Lob/CommonTestSuite.Lob.cs` and the SQL-generation/dialect tests for `SupportsSequentialAccess`.
