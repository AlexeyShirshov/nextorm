# Explore Nextorm in LINQPad

The separate `Nextorm.LINQPad` package is a third-party
[LINQPad](https://www.linqpad.net/) data-context driver for Nextorm. It lets
you explore a database schema and run typed C# / LINQ queries through Nextorm
from LINQPad, without creating a separate application. Nextorm Core does not
depend on LINQPad: the driver is an optional package that references the
public Nextorm API, and the LINQPad host supplies the driver contract
assemblies at runtime.

The driver offers both context modes in one assembly:

- **Dynamic** — the driver reads the configured database schema (the provider
  you choose in the connection dialog; see the matrix for which providers are
  verified) and generates a typed context (one entity interface and one
  `EntityBuilder<T>` property per table); tables, columns and foreign-key
  relationships appear in Schema Explorer, and you drag a table property
  into your query.
- **Static** — you point LINQPad at your own context assembly and type; the
  driver passes the configured connection string to the context, shows the
  schema from your entity builders, and disposes the context after the query.

## Compatibility matrix

Support is claimed only for configurations listed as verified below; the
verification basis for each mode is stated under the matrix.
Anything not listed as verified is **not claimed as supported** — that does
not mean it is incompatible, only that no verified evidence covers it yet.

Verification basis differs by mode. Dynamic rows were verified in
LINQPad 9.12.5 x64 (LPRun9 on .NET 11) for the host entry point, context
assembly build and query execution: the host built the typed context
assembly through the driver's dynamic entry point and executed the queries
in the host process; they are not claimed as end-to-end host verification. Static rows were verified through the
driver's static entry points against real databases in an automated harness
using the LINQPad 9.12.5 runtime assemblies (user-context selection,
schema, queries and teardown observed there); the LINQPad GUI itself was
not driven for static mode in this increment, so static rows are not
claimed as end-to-end host verification.

| Host | Runtime | Provider | Mode | Support |
|---|---|---|---|---|
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | SQLite (real database file, in-process) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | SQLite (real database file, in-process) | Static | **Verified (driver-path)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | PostgreSQL (real server) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | PostgreSQL (real server) | Static | **Verified (driver-path)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | SQL Server 2022 (real server) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | SQL Server 2022 (real server) | Static | **Verified (driver-path)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | MySQL 8.4 (real server) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | MySQL 8.4 (real server) | Static | **Verified (driver-path)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | MariaDB 11.4 (real server) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | MariaDB 11.4 (real server) | Static | **Verified (driver-path)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | ClickHouse 25.8 (real server) | Dynamic | **Verified (in-host)** |
| Windows x64, LINQPad 9.12.5 x64 | .NET 11.0.1 | ClickHouse 25.8 (real server) | Static | **Verified (driver-path)** |

Not verified, and therefore not claimed as supported:

| Configuration | Status |
|---|---|
| .NET 10 runtime | The package ships a `net10.0-windows` asset for LINQPad query runtimes on .NET 10, and the driver-path tests run on both TFMs; in-host verification on .NET 10 is still pending, so only the .NET 11.0.1 rows above are claimed as verified |
| Other LINQPad versions and other .NET runtimes | Not verified |
| Other providers (for example Valkey) | Not a relational provider: it offers no tables/columns/foreign-key contract, so it is outside this driver's scope; any unsupported provider value is rejected with a clear error |
| macOS and Linux hosts | Not supported by this package: LINQPad on macOS renders connection dialogs written in WPF (via XPF) and this package's lib folders carry the `-windows` suffix, so the driver does not appear there; LINQPad has no Linux edition |

### Why weren't the other providers supported before?

The earlier boundary was a verification scope, not a NextORM limitation. The
original driver increment (#463) required live proof of both modes against a
real database, confirmed at minimum for PostgreSQL and SQLite. SQL Server,
MySQL, MariaDB and ClickHouse were simply not covered by that proof, so they
were not claimed as supported. This extension adds the remaining relational
providers and verifies each one live in both modes (the matrix above); an
unverified configuration is still not claimed, which is not the same as
incompatible.

The verified driver build is `Nextorm.LINQPad` built from
`src/nextorm.linqpad` in this repository.

## Install the driver

From nuget.org, in LINQPad:

1. Open LINQPad's driver installer (**More drivers…** on the connections pane), select **Show all drivers**, and search for **Nextorm.LINQPad**.
2. Install **Nextorm.LINQPad**.

The package ships `net10.0-windows` and `net11.0-windows` assets, so it installs into LINQPad query runtimes on .NET 10 and .NET 11. LINQPad now lists two drivers: **Nextorm (dynamic)** and **Nextorm (static)**.

To install a locally built package instead, pack from the repository root and add the output folder as a NuGet source in LINQPad's **NuGet Settings**:

```powershell
dotnet pack src/nextorm.linqpad/nextorm.linqpad.csproj -c Release -o $env:TEMP\nextorm-linqpad-feed
```

## Dynamic mode: configure a database

Add a connection and choose **Nextorm (dynamic)**. The connection
dialog collects:

| Field | Meaning |
|---|---|
| Provider | `SQLite`, `PostgreSQL`, `SQL Server`, `MySQL`, `MariaDB` or `ClickHouse` (see the matrix). The server providers collect a full connection string instead of the file/access mode; PostgreSQL and SQL Server also collect the schema to map (`public` / `dbo` by default), while MySQL, MariaDB and ClickHouse are scoped by the database named in their connection string |
| Database file | Type a path or use **Browse…** |
| Access mode | `ReadWrite` (open existing database, the default), `ReadOnly`, or `ReadWriteCreate` (create the file if missing) |
| Connection string | Live preview of the normalized string that will be stored |
| Show raw parameter values in the SQL tab | Off by default; opt-in described under [Diagnostics](#diagnostics-connection-vs-query-failures) |

**Test connection** opens the database and reports the outcome, and **OK**
validates the choice before saving: the folder must exist, and a
non-creating access mode requires an existing file. By default a file-backed
database opens with `Mode=ReadWrite` — an existing database is opened, a new
file is never created silently. Editing a saved connection reopens the
dialog seeded with the saved file, access mode and opt-in, so editing never
silently widens a `ReadOnly` connection or drops your choices.

In Schema Explorer the connection shows one item per table with its columns
(`SqlName`/`SqlTypeDeclaration` are queryable), and `books` in the demo
below also shows the relationship item `author_id → authors.id` when the
foreign key exists. Drag a table name into a query to insert its typed
property (for example `Authors`).

## Static mode: configure your context

Build your context assembly first. The shape the driver expects is a public,
non-sealed class with a single `string` constructor, an `IDataContext`
property (or field), one `EntityBuilder<T>` property per table, and
`IDisposable` disposing the owned context:

```csharp
using NextORM.Core;
using NextORM.LINQPad;

public class MyDb(string connectionString) : IDisposable
{
    public IDataContext Db { get; } = NextormSqliteContextFactory.Create(connectionString);

    public EntityBuilder<IAuthor> Authors => Db.From<IAuthor>();

    public void Dispose() => Db.Dispose();
}
```

Only load assemblies you trust: your context code runs inside the LINQPad
query worker. Then add a connection and choose **Nextorm (static)**:

1. Select your context assembly and its type name in LINQPad's connection
   dialog.
2. Configure the same provider and connection as in dynamic mode — the
   driver passes the normalized connection string to your `string`
   constructor, so every configured option (including an explicit
   `Mode=ReadOnly` for SQLite) is honored. Use the factory matching your
   provider in your context (`NextormSqliteContextFactory`,
   `NextormPostgresContextFactory`, `NextormSqlServerContextFactory`,
   `NextormMySqlContextFactory`, `NextormMariaDbContextFactory` or
   `NextormClickHouseContextFactory`); MariaDB is its own provider value
   even though it shares the MySQL wire protocol.

Schema Explorer for a static connection lists the tables from your own
entity builders. The [demo](#reproducible-demo) ships a ready instance of
this shape (`StaticDemoContext`) that you can build and point at.

## Typed query examples

Both modes expose the same query surface — [filtering](../guide/03-filtering-where.md),
[projections](../guide/02-projections.md) and [joins](../guide/04-joins.md) are ordinary
Nextorm queries. On the demo schema (`authors`, `books`) the shipped
`typed-query.linq` runs a filtered projection and a JOIN:

```csharp
var filtered = Authors
    .Where(a => a.Id > 1)
    .OrderBy(a => a.Id)
    .Select(a => new { a.Id, a.Name })
    .ToList();
("FILTERED:" + string.Join(",", filtered.Select(r => r.Id + "=" + r.Name))).Dump();

var joined = Books
    .Join(Authors, (b, a) => b.AuthorId == a.Id)
    .Where(p => p.Item1.Year != null)
    .OrderBy(p => p.Item1.Id)
    .Select(p => new { Title = p.Item1.Title, AuthorName = p.Item2.Name, p.Item1.Year })
    .ToList();
("JOINED:" + string.Join(",", joined.Select(r => r.Title + "=" + r.AuthorName + "=" + r.Year))).Dump();
```

## Where schema and generated SQL appear

- **Schema Explorer** — in dynamic mode, the tables, columns and foreign-key
  relationships read from the configured database; in static mode, the
  tables declared by your context type's entity builders.
- **SQL tab** — after a query executes, LINQPad's SQL translation tab shows
  the generated SQL. Parameter values are sanitized to `?` placeholders by
  default, so other people's literals are not copied into the tab.
- **Driver logs** — the driver also writes a sanitized SQL log
  (`nextorm-linqpad-sql.log`) and a driver log (`nextorm-linqpad.log`) to the
  LINQPad log folder. The SQL log never contains raw parameter values, even
  when the SQL-tab opt-in below is enabled.

## Diagnostics: connection vs query failures

Failures are worded so the two cases are distinguishable:

- A **connection failure** (for example a missing database file, or an
  unreachable server) is reported as a connection failure with a structured
  cause — the exception type and the numeric provider error code with a
  fixed explanation (for example `SQLite 14: unable to open database file`,
  or the SQL Server / MySQL-family / PostgreSQL / ClickHouse code for that
  provider). Credentials and free-form exception text never appear.
- A **query failure** (for example a write against a `ReadOnly` database, or
  a missing table) surfaces as a query execution failure, with the SQL tab
  showing the sanitized SQL and a structured `FAILED:` line.

By default, neither the host-facing error nor the SQL tab contains the
original exception's free-form message. Ticking **Show raw parameter values
in the SQL tab** at configuration time shows raw values and raw failure text
in the SQL tab only — it never applies to the persistent logs — and may
expose sensitive values, so leave it off unless you need it. A malformed
configuration names the offending provider or option keyword without
echoing values.

## Reproducible demo

`examples/nextorm.examples.linqpad/` contains everything needed to reproduce
the workflow against real SQLite without a separate application or private
infrastructure:

| File | Purpose |
|---|---|
| `nextorm-demo.db` | Sample database: `authors` (Ada, Alan, Grace) and `books` (`Notes`, `Sketch`, `Machines`, `Compilers`) with `books.author_id → authors.id` |
| `create-demo-database.sql` | Recreates the sample database from scratch |
| `typed-query.linq` | The query from [Typed query examples](#typed-query-examples) (same file for both modes) |
| `static-context/` | Buildable `StaticDemoContext` for the static mode |
| `README.md` | Step-by-step instructions for both modes |

Prerequisites: Windows x64, LINQPad 9.12.5 running queries on .NET 11.0.1,
and the driver installed as above. Run the dynamic connection against a copy
of `nextorm-demo.db` (the shipped query only reads), execute
`typed-query.linq`, and expect exactly:

```text
FILTERED:2=Alan,3=Grace
JOINED:Notes=Ada=1843,Sketch=Ada=1842,Machines=Alan=1936
```

`Compilers` is absent from the JOIN because its `year` is `NULL`. For the
static mode, build `static-context/StaticDemoContext.csproj`, select the
built assembly and `NextormLinqPadDemo.StaticDemoContext` in the static
connection, and run the same query file — the expected lines are identical.

## Limitations

- **Verified scope is the matrix.** Only the matrix rows above are claimed
  as supported. The `net10.0-windows` asset is packaged, but in-host
  verification on a .NET 10 runtime is pending; other hosts/runtimes are
  unverified — unverified does not mean incompatible.
- **Read-only access is yours to configure.** SQLite enforces its access
  mode in the dialog. For the server providers every connection-string
  option is preserved as written, so a provider-supported read-only option
  (for example a read-only application intent or session setting in your
  connection string) is honored exactly as configured.
- **Access modes are explicit.** The default opens an existing database and
  never creates a file; creation requires `ReadWriteCreate`. If you supply a
  `file:` URI connection string instead of a file path, set an explicit
  `Mode=` — a `file:` URI without a mode keeps the SQLite create-capable
  default instead of the driver's open-existing default.
- **Raw SQL-tab values are opt-in.** The *Show raw parameter values*
  checkbox affects the SQL tab only; persistent logs stay sanitized either
  way. A residual, theoretical risk remains that a malformed configuration
  token could be echoed in a configuration error message; this was not
  observed during verification and is tracked for remediation.
- **Driver logs contain the configured database path.** Local log lines
  include `database=<path>` for the configured file; review logs before
  sharing them.
- **Paths are data.** A stored database file path is treated as a path even
  if it contains `=`; prefer the dialog's file picker over hand-edited
  connection strings.
- **Static contexts are trusted code.** Your assembly runs inside the
  LINQPad worker process; only connect assemblies you trust.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`PIN-002`](../features/index.md#pin-002) | LINQPad driver in dynamic mode |
| [`PIN-003`](../features/index.md#pin-003) | LINQPad driver in static mode |
