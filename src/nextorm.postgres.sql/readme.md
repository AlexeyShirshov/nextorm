# Nextorm - PostgreSQL SQL dialect (no driver)

[![NuGet](https://img.shields.io/nuget/v/nextorm.postgres.sql?logo=nuget)](https://www.nuget.org/packages/nextorm.postgres.sql)

`nextorm.postgres.sql` is the driver-free SQL part of [Nextorm](https://github.com/AlexeyShirshov/nextorm)
- a zero-SQL object-relational mapper for .NET that turns typed C# queries into SQL and materializes
rows without change tracking. The package supplies the PostgreSQL dialect (`PostgresDialect`, the
pgvector value types) and a planning-only context over `nextorm.core` only: it forms parameterized
PostgreSQL SQL without referencing Npgsql or any other ADO.NET driver, directly or transitively.
Executing the formed SQL against a server stays with the `nextorm.postgres` package (Npgsql) or
with a standalone engine consumer.

## Installation

```bash
dotnet add package nextorm
dotnet add package nextorm.postgres.sql
```

Package Manager Console: `Install-Package nextorm` and `Install-Package nextorm.postgres.sql`.

## Usage

```csharp
using NextORM.Core;
using NextORM.Postgres;

var builder = new DataContextBuilder().UsePostgresSql();
using var dataContext = (PostgresSqlDataContext)builder.CreateDataContext();

var query = dataContext.From<Item>().Where(x => x.Id == 42 && x.Name == "alpha");
var prepared = dataContext.PrepareSqlQuery(query, CancellationToken.None);

// prepared.Sql        -> parameterized PostgreSQL SELECT text (@name placeholders)
// prepared.Parameters -> the parameter descriptors (name + CLR value), in placeholder order
```

`PrepareSqlQuery` renders through the PostgreSQL dialect without creating any ADO.NET command
object and without connecting; shapes the neutral planner cannot represent (caller-owned raw SQL,
temporary sources, data-modifying CTEs, JSON document mode) are refused with
`NotSupportedException`. The planning-only context refuses to connect or create ADO.NET
parameters loudly — use `PostgresDataContext` from `nextorm.postgres` to execute against a server.

## Good to know

- Version-gated syntax is opt-in: pass the server version to `UsePostgresSql(builder, version)`
  (or the `PostgresSqlDataContext` constructor) so gated forms are emitted only when the target
  engine supports them. A concrete context type keeps one immutable version.
- The dialect's driver-flavored capability flags (batching, streaming accessors, stored
  procedures) describe the connected `nextorm.postgres` provider; this SQL-only package makes no
  execution-mode promise of its own.

## Documentation

- [Connecting a provider: PostgreSQL](https://alexeyshirshov.github.io/nextorm/connecting-providers/postgres.html)
- [Plan cache and reuse](https://alexeyshirshov.github.io/nextorm/engine/03-plan-cache-and-reuse.html)

## License

[MIT](https://github.com/AlexeyShirshov/nextorm/blob/main/LICENSE)
