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
* **Data source providers** — SQL providers for SQLite, libSQL, SQL Server, PostgreSQL, MySQL,
  MariaDB, and ClickHouse; document operations for MongoDB; read-only queries for Valkey Search,
  local CSV and Excel files, and OData v4 services; and a built-in in-memory provider.
* **PostgreSQL 19** — use [`INSERT … ON CONFLICT DO SELECT`](https://alexeyshirshov.github.io/nextorm/guide/17-insert-statement.html#postgresql-19-insert-or-return-an-existing-row)
  to insert or return an existing row, set `IGNORE NULLS` or `RESPECT NULLS` on supported
  window functions, and export JSON with native `COPY`.
* **Sharding** — [route reads and writes by shard key](https://alexeyshirshov.github.io/nextorm/guide/35-sharding-and-horizontal-partitioning.html)
  to tables or schemas across database servers.
* **Vector search** — use the same [`VectorSearch` API](https://alexeyshirshov.github.io/nextorm/guide/36-ai-and-vector-search.html)
  for nearest-neighbor queries on PostgreSQL with pgvector, SQL Server 2025+, and
  [Valkey Search](https://alexeyshirshov.github.io/nextorm/guide/38-valkey-reader.html#find-the-nearest-vectors).
  Valkey reads from an existing vector index. Exact and approximate search depend on the provider
  and index setup.
* **Security audit and access control** — [authorize entity-level SQL operations](https://alexeyshirshov.github.io/nextorm/advanced/entity-access.html)
  on every execution, including cached and prepared queries; optionally prohibit raw SQL process-wide.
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
| [`nextorm.mysql`](https://www.nuget.org/packages/nextorm.mysql) | [MySQL](https://alexeyshirshov.github.io/nextorm/connecting-providers/mysql.html) | [`MySqlConnector`](https://www.nuget.org/packages/MySqlConnector) |
| [`nextorm.mariadb`](https://www.nuget.org/packages/nextorm.mariadb) | [MariaDB](https://alexeyshirshov.github.io/nextorm/connecting-providers/mariadb.html) | [`MySqlConnector`](https://www.nuget.org/packages/MySqlConnector) |
| [`nextorm.clickhouse`](https://www.nuget.org/packages/nextorm.clickhouse) | [ClickHouse](https://alexeyshirshov.github.io/nextorm/connecting-providers/clickhouse.html) | [`ClickHouse.Driver`](https://www.nuget.org/packages/ClickHouse.Driver) |
| [`nextorm.mongodb`](https://www.nuget.org/packages/nextorm.mongodb) | [MongoDB](https://alexeyshirshov.github.io/nextorm/connecting-providers/mongodb.html): basic document operations | [`MongoDB.Driver`](https://www.nuget.org/packages/MongoDB.Driver) |
| [`nextorm.valkey`](https://www.nuget.org/packages/nextorm.valkey) | [Valkey](https://alexeyshirshov.github.io/nextorm/connecting-providers/valkey.html): read through an existing Search index | [`Valkey.Glide`](https://www.nuget.org/packages/Valkey.Glide) |
| [`nextorm.file`](https://www.nuget.org/packages/nextorm.file) | [Files](https://alexeyshirshov.github.io/nextorm/connecting-providers/file.html): read local CSV and Excel worksheets | No external driver |
| [`nextorm.web`](https://www.nuget.org/packages/nextorm.web) | [OData v4](https://alexeyshirshov.github.io/nextorm/connecting-providers/web.html): read from a web service | [`Microsoft.OData.Core`](https://www.nuget.org/packages/Microsoft.OData.Core) |
| [`nextorm.extensions`](https://www.nuget.org/packages/nextorm.extensions) | [Query components](https://alexeyshirshov.github.io/nextorm/advanced/extensions-package.html): `SelectWhereMin`/`SelectWhereMax`, `SelectGroup`/`SelectGroupHaving` | — |
| [`nextorm.entityframeworkcore`](https://www.nuget.org/packages/nextorm.entityframeworkcore) | [EF Core integration](https://alexeyshirshov.github.io/nextorm/advanced/integration-efcore.html): `db.CreateNextOrmContext()` over an existing `DbContext` | [`Microsoft.EntityFrameworkCore.Relational`](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Relational) |

## Quick start

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

var connection = new SqliteConnection("Data Source=:memory:");
connection.Open();

var builder = new DataContextBuilder().UseSqlite(connection);
using var dataContext = builder.CreateDataContext();

await foreach (var row in dataContext.From<ISimpleEntity>()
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
SQLite async queries (`Microsoft.Data.Sqlite`), fastest method per ORM. AMD EPYC 9V74 (4 logical / 2 physical
cores), .NET 11.0.0, BenchmarkDotNet 0.15.8 (`ShortRun` + `InProcessEmitToolchain`). End-to-end suites run on
**1.1.3-58-g561b900a3177**. Category A suite run on **1.1.3-58-g561b900a3177** (prepared Nextorm, compiled EF
Core/linq2db, raw Dapper; mean per query). Network batch: two PostgreSQL TCP reads, total mean (Nextorm/Dapper
batched, linq2db/EF Core separate).
<!-- benchmarks:conditions:end -->

<!-- benchmarks:e2e:start -->
| Method | Nextorm | Dapper | linq2db | EF Core | Code |
|---|:---:|:---:|:---:|:---:|---|
| [Data fetch](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkIteration-report-github.md) | **10.06 μs** | 13.18 μs | 13.55 μs | 26.08 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkIteration.cs#L17) |
| [Wide data fetch](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkLargeIteration-report-github.md) | **7.527 ms** | 8.235 ms | 8.316 ms | 8.654 ms | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkLargeIteration.cs#L24) |
| [Where](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkWhere-report-github.md) | **889.5 μs** | 1,153.4 μs | 1,185.1 μs | 2,335.0 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkWhere.cs#L20) |
| [Simulate work](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkSimulateWork-report-github.md) | **7.751 ms** | 19.993 ms | 207.413 ms | 75.220 ms | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkSimulteWork.cs#L17) |
| [Any](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkAny-report-github.md) | **903.7 μs** | 1,145.8 μs | 1,248.8 μs | 2,498.3 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkAny.cs#L17) |
| [FirstOrDefault](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFirst-report-github.md) | **89.73 μs** | 118.99 μs | 212.28 μs | 242.58 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFirst.cs#L17) |
| [SingleOrDefault](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkSingle-report-github.md) | **91.21 μs** | 117.49 μs | 215.20 μs | 246.91 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkSingle.cs#L17) |
| [CASE WHEN](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.01 μs** | 12.18 μs | 12.43 μs | 24.22 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L398) |
| [CTE](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.56 μs** | 16.69 μs | 16.96 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L618) |
| [SELECT DISTINCT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.46 μs** | 13.50 μs | 13.42 μs | 26.41 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L359) |
| [EXCEPT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **10.56 μs** | 14.40 μs | 16.13 μs | 28.53 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L718) |
| [IN-list](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **11.34 μs** | 13.89 μs | 24.41 μs | 37.09 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L511) |
| [INTERSECT](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **9.69 μs** | 13.60 μs | 15.18 μs | 27.25 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L683) |
| [4-table join](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **12.38 μs** | 20.90 μs | 18.80 μs | 33.14 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L315) |
| [LEFT JOIN](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **11.91 μs** | 16.70 μs | 16.96 μs | 29.24 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L275) |
| [Recursive CTE](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **11.30 μs** | 17.97 μs | 18.80 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L647) |
| [String functions](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **8.87 μs** | 12.03 μs | 12.36 μs | 24.19 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L437) |
| [UDF](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **8.96 μs** | 11.79 μs | 12.36 μs | 24.15 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L757) |
| [Window functions](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkFeaturesFair-report-github.md) | **12.83 μs** | 20.46 μs | 20.70 μs | — | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Sqlite/SqliteBenchmarkFeaturesFair.cs#L558) |
| [Batch execution (network)](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.PostgresBatchExecutionBenchmark-report-github.md) | **177.9 μs** | 180.0 μs | 357.8 μs | 389.1 μs | [code](https://github.com/AlexeyShirshov/nextorm/blob/main/benchmarks/nextorm.benchmark/Batch/BatchExecutionBenchmark.cs#L23) |
<!-- benchmarks:e2e:end -->

The full comparison — capabilities and benchmarks, with methodology — is in the
[docs](https://alexeyshirshov.github.io/nextorm/comparisons/).

## Status

Stable. The packages target .NET 10 and .NET 11. Package validation checks public API compatibility
against a published baseline.

<!-- test-summary:start -->
[CI tests](https://github.com/AlexeyShirshov/nextorm/actions/runs/47894999959) for commit `561b900a3177`: **15,242 unit and component tests** and **9,040 integration tests** passed.
Live integration tests passed on **6 database engines** across **10 version configurations**: ClickHouse 25.8 and 25.9, MariaDB 11.4, MySQL 8.4, PostgreSQL 17, 18 and 19, SQLite, and SQL Server 2022 and 2025.
<!-- test-summary:end -->

## Contributing

Contributions are welcome! [`nextorm.extensions`](src/nextorm.extensions) is designed for
third-party developers to add reusable query operators through Nextorm's public extension APIs.
You can contribute to this package or publish an independent extension package.
See [CONTRIBUTING.md](CONTRIBUTING.md) for guidelines.

## License

[MIT](https://github.com/AlexeyShirshov/nextorm/blob/main/LICENSE)
