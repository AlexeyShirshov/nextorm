# Next ORM

[![NuGet](https://img.shields.io/nuget/v/nextorm?logo=nuget)](https://www.nuget.org/packages/nextorm)
[![Build & test](https://github.com/AlexeyShirshov/nextorm/actions/workflows/build_test.yml/badge.svg)](https://github.com/AlexeyShirshov/nextorm/actions/workflows/build_test.yml)
[![Docs](https://github.com/AlexeyShirshov/nextorm/actions/workflows/docs.yml/badge.svg)](https://alexeyshirshov.github.io/nextorm/)
[![License: MIT](https://img.shields.io/github/license/AlexeyShirshov/nextorm)](https://github.com/AlexeyShirshov/nextorm/blob/main/LICENSE)

Nextorm is a high-performance, zero-SQL object-relational mapper for .NET. It generates typed SQL
from LINQ-like expressions and maps rows to classes, interfaces, anonymous types or tuples
without requiring an entity class.

> **Documentation: [alexeyshirshov.github.io/nextorm](https://alexeyshirshov.github.io/nextorm/)**

## Features

* **Reusable, parameterized queries** — query tables directly with
  [`TableAlias`](https://alexeyshirshov.github.io/nextorm/guide/01-query-sources.html)
  or map entities with attributes or the fluent API. Nextorm binds values as parameters and reuses
  compiled queries through the implicit plan cache or explicit
  [`PrepareBuffered()`](https://alexeyshirshov.github.io/nextorm/engine/03-plan-cache-and-reuse.html).
* **Rich projection targets** — classes, interfaces, records, anonymous types, tuples, scalars and nested projections.
* **Streaming** — [iterate query results row by row](https://alexeyshirshov.github.io/nextorm/engine/02-execution-and-rows.html)
  with `ToEnumerable()` or `ToAsyncEnumerable()` without buffering the full result set.
* **Zero materialization** — read directly from a `DbDataReader` or
  [stream JSON or CSV](https://alexeyshirshov.github.io/nextorm/guide/30-streaming-data.html)
  without creating a result object for each row.
* **Data source providers** — SQL providers for SQLite, libSQL, SQL Server, PostgreSQL (including
  embedded PostgreSQL through PgInline), MySQL, MariaDB, and ClickHouse; document operations
  for MongoDB; read-only queries for Valkey Search, local CSV and Excel files, and OData v4
  services; and a built-in in-memory provider.
* **Code-first migrations** — generate reviewable goose SQL migrations and snapshots offline from
  mapped C# models with [`nextorm.migrations.design`](https://www.nuget.org/packages/nextorm.migrations.design)
  and the `nextorm-migrate` tool from
  [`nextorm.migrations.tool`](https://www.nuget.org/packages/nextorm.migrations.tool)
  (`--dry-run`, `--snapshot-only`, sharded buckets); no database connection is needed to generate
  them, and you apply the SQL with goose. See
  [Schema migrations from C# models](https://alexeyshirshov.github.io/nextorm/migrations/).
* **LINQ expressions** — [query through standard `Queryable` operators](https://alexeyshirshov.github.io/nextorm/guide/38-linq-provider.html)
  with `AsQueryable()` (repositories are `IQueryable<T>` sources too): filtering, projections,
  joins, grouping and set operations execute as Nextorm query commands, and unsupported shapes are
  refused instead of falling back to LINQ to Objects.
* **OData v4** — [query OData services](https://alexeyshirshov.github.io/nextorm/connecting-providers/odata.html)
  with the same query API via [`nextorm.odata`](https://www.nuget.org/packages/nextorm.odata):
  filters, projections, paging, navigation expansions and search are sent to the service. Generate
  models from `$metadata` with [`nextorm.edm`](https://www.nuget.org/packages/nextorm.edm).
* **LINQPad driver** — explore and query databases from
  [LINQPad](https://alexeyshirshov.github.io/nextorm/advanced/linqpad-driver.html) with
  [`Nextorm.LINQPad`](https://www.nuget.org/packages/Nextorm.LINQPad) in dynamic (schema-generated)
  and static (your own context) modes, for SQLite, PostgreSQL, SQL Server, MySQL, MariaDB and
  ClickHouse.
* **PostgreSQL 19** — use [`INSERT … ON CONFLICT DO SELECT`](https://alexeyshirshov.github.io/nextorm/guide/17-insert-statement.html#postgresql-19-insert-or-return-an-existing-row)
  to insert or return an existing row, set `IGNORE NULLS` or `RESPECT NULLS` on supported
  window functions, and export JSON with native `COPY`.
* **Sharding** — [route reads and writes by shard key](https://alexeyshirshov.github.io/nextorm/guide/35-sharding-and-horizontal-partitioning.html)
  to tables or schemas across database servers.
* **Vector search** — use the same [`VectorSearch` API](https://alexeyshirshov.github.io/nextorm/guide/36-ai-and-vector-search.html)
  for nearest-neighbor queries on PostgreSQL with pgvector, SQL Server 2025+, MariaDB 11.7+,
  ClickHouse 25.8, and
  [Valkey Search](https://alexeyshirshov.github.io/nextorm/connecting-providers/valkey.html#find-the-nearest-vectors).
  Valkey reads from an existing vector index. Exact and approximate search depend on the provider
  and index setup.
* **Security audit and access control** — [entity-level CRUD authorization](https://alexeyshirshov.github.io/nextorm/advanced/entity-access.html)
  and optional process-wide prohibition of raw SQL.
* **Extensible without forking** — public query components (`IQueryComponent` + `WithComponent`),
  global query filters, value converters, SQL functions, interceptors, custom dialects and renderers.
  No `InternalsVisibleTo`, no translator registry and no global mutable state.
* **NativeAOT** — [publish native binaries](https://alexeyshirshov.github.io/nextorm/infrastructure/05-nativeaot.html) with build-time row materializers.

## Installation

```bash
dotnet add package nextorm
dotnet add package nextorm.sqlite   # pick one provider
```

Package Manager Console equivalent: `Install-Package nextorm`.

Choose a provider package for your data source:

| Package | Provider | Driver |
|---|---|---|
| [`nextorm`](https://www.nuget.org/packages/nextorm) | Core engine + [in-memory provider](https://alexeyshirshov.github.io/nextorm/connecting-providers/in-memory.html) | — |
| [`nextorm.sqlite`](https://www.nuget.org/packages/nextorm.sqlite) | [SQLite](https://alexeyshirshov.github.io/nextorm/connecting-providers/sqlite.html) | [`Microsoft.Data.Sqlite`](https://www.nuget.org/packages/Microsoft.Data.Sqlite) |
| [`nextorm.libsql`](https://www.nuget.org/packages/nextorm.libsql) | [libSQL](https://alexeyshirshov.github.io/nextorm/connecting-providers/libsql.html): remote SQL or a local replica | [`Turso.Data.Sqlite.Provider`](https://www.nuget.org/packages/Turso.Data.Sqlite.Provider) |
| [`nextorm.sqlserver`](https://www.nuget.org/packages/nextorm.sqlserver) | [SQL Server](https://alexeyshirshov.github.io/nextorm/connecting-providers/sqlserver.html) | [`Microsoft.Data.SqlClient`](https://www.nuget.org/packages/Microsoft.Data.SqlClient) |
| [`nextorm.postgres`](https://www.nuget.org/packages/nextorm.postgres) | [PostgreSQL](https://alexeyshirshov.github.io/nextorm/connecting-providers/postgres.html) | [`Npgsql`](https://www.nuget.org/packages/Npgsql) |
| [`nextorm.pginline`](https://www.nuget.org/packages/nextorm.pginline) | [PgInline](https://alexeyshirshov.github.io/nextorm/connecting-providers/pginline.html): embedded PostgreSQL in-process | [`PgInline`](https://www.nuget.org/packages/PgInline) |
| [`nextorm.mysql`](https://www.nuget.org/packages/nextorm.mysql) | [MySQL](https://alexeyshirshov.github.io/nextorm/connecting-providers/mysql.html) | [`MySqlConnector`](https://www.nuget.org/packages/MySqlConnector) |
| [`nextorm.mariadb`](https://www.nuget.org/packages/nextorm.mariadb) | [MariaDB](https://alexeyshirshov.github.io/nextorm/connecting-providers/mariadb.html) | [`MySqlConnector`](https://www.nuget.org/packages/MySqlConnector) |
| [`nextorm.clickhouse`](https://www.nuget.org/packages/nextorm.clickhouse) | [ClickHouse](https://alexeyshirshov.github.io/nextorm/connecting-providers/clickhouse.html) | [`ClickHouse.Driver`](https://www.nuget.org/packages/ClickHouse.Driver) |
| [`nextorm.mongodb`](https://www.nuget.org/packages/nextorm.mongodb) | [MongoDB](https://alexeyshirshov.github.io/nextorm/connecting-providers/mongodb.html): basic document operations | [`MongoDB.Driver`](https://www.nuget.org/packages/MongoDB.Driver) |
| [`nextorm.valkey`](https://www.nuget.org/packages/nextorm.valkey) | [Valkey](https://alexeyshirshov.github.io/nextorm/connecting-providers/valkey.html): read through an existing Search index | [`Valkey.Glide`](https://www.nuget.org/packages/Valkey.Glide) |
| [`nextorm.file`](https://www.nuget.org/packages/nextorm.file) | [Files](https://alexeyshirshov.github.io/nextorm/connecting-providers/file.html): read local CSV and Excel worksheets | No external driver |
| [`nextorm.odata`](https://www.nuget.org/packages/nextorm.odata) | [OData v4](https://alexeyshirshov.github.io/nextorm/connecting-providers/odata.html): read from an OData v4 service | [`Microsoft.OData.Core`](https://www.nuget.org/packages/Microsoft.OData.Core) |
| [`nextorm.edm`](https://www.nuget.org/packages/nextorm.edm) | [OData `$metadata`](https://alexeyshirshov.github.io/nextorm/advanced/edm-metadata-package.html): generate `$metadata` from mapped types with `EdmModelBuilder`/`EdmMetadataGenerator` | — |
| [`nextorm.migrations.design`](https://www.nuget.org/packages/nextorm.migrations.design) | [Code-first migrations](https://alexeyshirshov.github.io/nextorm/migrations/): design-time discovery of models and factories, migration generation from C# models | — |
| [`nextorm.migrations.tool`](https://www.nuget.org/packages/nextorm.migrations.tool) | [`nextorm-migrate`](https://alexeyshirshov.github.io/nextorm/migrations/) dotnet tool: generate goose SQL migrations and snapshots offline | — |
| [`nextorm.extensions`](https://www.nuget.org/packages/nextorm.extensions) | [Query components](https://alexeyshirshov.github.io/nextorm/advanced/extensions-package.html): `SelectWhereMin`/`SelectWhereMax`, `SelectGroup`/`SelectGroupHaving` | — |
| [`nextorm.entityframeworkcore`](https://www.nuget.org/packages/nextorm.entityframeworkcore) | [EF Core integration](https://alexeyshirshov.github.io/nextorm/advanced/integration-efcore.html): `db.CreateNextOrmContext()` over an existing `DbContext` | [`Microsoft.EntityFrameworkCore.Relational`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Relational) |
| [`Nextorm.LINQPad`](https://www.nuget.org/packages/Nextorm.LINQPad) | [LINQPad driver](https://alexeyshirshov.github.io/nextorm/advanced/linqpad-driver.html): dynamic and static data contexts for all relational providers | LINQPad host |

## Quick start

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

using var connection = new SqliteConnection("Data Source=:memory:");
connection.Open();

var builder = new DataContextBuilder().UseSqliteSession(connection);
using var session = builder.CreateDataSession();

await foreach (var row in session.From<ISimpleEntity>()
                                     .Select(entity => new { entity.Id })
                                     .ToAsyncEnumerable())
{
    Console.WriteLine($"Id = {row.Id}");
}

[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [Column("id")]
    int Id { get; set; }
}
```

The generated SQL is a plain `select id from simple_entity`. Continue with the
[Quickstart guide](https://alexeyshirshov.github.io/nextorm/getting-started/02-quickstart.html).

Already have a database? [Generate models and a repository context from its
schema](https://alexeyshirshov.github.io/nextorm/getting-started/05-existing-database.html)
with the separate Nextorm scaffolding tool.

## NativeAOT

Publish with `PublishAot=true` without a separate compiled model or manual query registration.
See the [NativeAOT guide](https://alexeyshirshov.github.io/nextorm/infrastructure/05-nativeaot.html) for verified providers,
platforms, and limitations (EF Core integration requires JIT).

## Benchmarks

<!-- benchmarks:conditions:start -->
SQLite async queries (`Microsoft.Data.Sqlite`), fastest method per ORM. AMD EPYC 7763 (4 logical / 2 physical
cores), .NET 11.0.1, BenchmarkDotNet 0.15.8 (`ShortRun` + `InProcessEmitToolchain`). End-to-end suites run on
**1.2.3-42-gafc71b23e7a6**. Category A suite run on **1.2.3-42-gafc71b23e7a6** (prepared Nextorm, compiled EF
Core/linq2db, raw Dapper; mean per query). Network batch: two PostgreSQL TCP reads, total mean (Nextorm/Dapper
batched, linq2db/EF Core separate).
<!-- benchmarks:conditions:end -->

<!-- benchmarks:e2e:start -->
| Method | Nextorm | Dapper | linq2db | EF Core | Code |
|---|:---:|:---:|:---:|:---:|---|
| [Data fetch](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkIteration-report-github.md) | **10.81 μs** | 15.46 μs | 16.18 μs | 37.28 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkIteration.cs#L17) |
| [Wide data fetch](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkLargeIteration-report-github.md) | **9.040 ms** | 10.038 ms | 10.232 ms | 10.541 ms | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkLargeIteration.cs#L24) |
| [Where](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkWhere-report-github.md) | **916.1 μs** | 1,369.6 μs | 1,379.1 μs | 3,279.6 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkWhere.cs#L20) |
| [Simulate work](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkSimulateWork-report-github.md) | **9.495 ms** | 27.042 ms | 380.884 ms | 109.663 ms | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkSimulteWork.cs#L17) |
| [Any](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkAny-report-github.md) | **942.1 μs** | 1,373.9 μs | 1,521.5 μs | 3,720.0 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkAny.cs#L17) |
| [FirstOrDefault](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFirst-report-github.md) | **94.36 μs** | 141.27 μs | 361.42 μs | 356.53 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFirst.cs#L17) |
| [SingleOrDefault](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkSingle-report-github.md) | **93.14 μs** | 138.25 μs | 358.66 μs | 347.37 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkSingle.cs#L17) |
| [CASE WHEN](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.40 μs** | 14.77 μs | 15.94 μs | 36.25 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L398) |
| [CTE](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **10.40 μs** | 22.50 μs | 23.01 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L618) |
| [SELECT DISTINCT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **11.58 μs** | 17.99 μs | 18.26 μs | 42.16 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L359) |
| [EXCEPT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **11.57 μs** | 18.40 μs | 21.78 μs | 46.20 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L718) |
| [IN-list](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **12.99 μs** | 19.13 μs | 46.59 μs | 65.06 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L511) |
| [INTERSECT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **10.63 μs** | 17.08 μs | 20.69 μs | 44.75 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L683) |
| [4-table join](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **13.70 μs** | 28.09 μs | 26.34 μs | 50.60 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L315) |
| [LEFT JOIN](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **13.11 μs** | 21.47 μs | 21.96 μs | 44.58 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L275) |
| [Recursive CTE](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **13.06 μs** | 26.22 μs | 28.07 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L647) |
| [String functions](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.31 μs** | 14.72 μs | 15.50 μs | 35.84 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L437) |
| [UDF](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.46 μs** | 14.75 μs | 15.58 μs | 36.28 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L757) |
| [Window functions](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **15.39 μs** | 32.94 μs | 34.83 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L558) |
| [Batch execution (network)](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.PostgresBatchExecutionBenchmark-report-github.md) | 259.8 μs | **257.3 μs** | 493.7 μs | 538.8 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Batch/BatchExecutionBenchmark.cs#L23) |
<!-- benchmarks:e2e:end -->

The full comparison — capabilities and benchmarks, with methodology — is in the
[docs](https://alexeyshirshov.github.io/nextorm/comparisons/).

## Status

Stable. The packages target .NET 10 and .NET 11. Package validation checks public API compatibility
against a published baseline.

<!-- test-summary:start -->
[CI tests](https://github.com/AlexeyShirshov/nextorm/actions/runs/51991477530) for commit `afc71b23e7a6`: **16,099 unit and component tests** and **9,663 integration tests** passed.
Live integration tests passed on **6 database engines** across **10 version configurations**: ClickHouse 25.8 and 25.9, MariaDB 11.4, MySQL 8.4, PostgreSQL 17, 18 and 19, SQLite, and SQL Server 2022 and 2025.
<!-- test-summary:end -->

## Contributing

Contributions are welcome! [`nextorm.extensions`](src/nextorm.extensions) is designed for
third-party developers to add reusable query operators through Nextorm's public extension APIs.
You can contribute to this package or publish an independent extension package.
See [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines.

## License

[MIT](https://github.com/AlexeyShirshov/nextorm/blob/main/LICENSE)
