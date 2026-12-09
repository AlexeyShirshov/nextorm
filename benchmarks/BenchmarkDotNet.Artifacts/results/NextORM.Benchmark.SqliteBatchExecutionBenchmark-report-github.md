```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  3.346 μs | 0.0384 μs | 0.0442 μs |  0.17 |    0.00 | 0.1831 |   3.12 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 19.193 μs | 0.1479 μs | 0.1644 μs |  1.00 |    0.01 | 1.3428 |  22.15 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 21.707 μs | 0.1839 μs | 0.2118 μs |  1.13 |    0.01 | 1.2817 |  21.83 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  7.327 μs | 0.0187 μs | 0.0200 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  7.396 μs | 0.0410 μs | 0.0421 μs |  1.00 |    0.01 | 0.3662 |   6.38 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 16.716 μs | 0.0765 μs | 0.0881 μs |  2.26 |    0.02 | 0.6104 |  10.34 KB |        1.62 |
| EFCore_Separate_Cached  | Separate LINQ queries | 27.811 μs | 0.1276 μs | 0.1366 μs |  3.76 |    0.03 | 0.9766 |   16.7 KB |        2.62 |
