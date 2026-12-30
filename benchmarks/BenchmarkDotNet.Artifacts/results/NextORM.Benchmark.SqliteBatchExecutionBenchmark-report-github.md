```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.145 μs | 0.0089 μs | 0.0091 μs |  0.17 |    0.00 |      - |    3.2 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 23.720 μs | 0.1051 μs | 0.1125 μs |  1.00 |    0.01 | 0.2441 |  22.55 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 25.128 μs | 0.0888 μs | 0.0950 μs |  1.06 |    0.01 | 0.2441 |  22.18 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  8.669 μs | 0.0397 μs | 0.0442 μs |     ? |       ? |      - |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  9.056 μs | 0.0458 μs | 0.0490 μs |  1.00 |    0.01 | 0.0610 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 20.249 μs | 0.0651 μs | 0.0668 μs |  2.24 |    0.01 | 0.1221 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 32.365 μs | 0.1184 μs | 0.1267 μs |  3.57 |    0.02 | 0.1831 |   16.7 KB |        2.60 |
