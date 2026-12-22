```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 3.89GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  2.934 μs | 0.0249 μs | 0.0276 μs |  0.19 |    0.00 | 0.1831 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 15.518 μs | 0.0993 μs | 0.1062 μs |  1.00 |    0.01 | 1.3428 |  22.26 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 16.611 μs | 0.2297 μs | 0.2553 μs |  1.07 |    0.02 | 1.2817 |  21.86 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  6.195 μs | 0.0560 μs | 0.0645 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  6.279 μs | 0.0816 μs | 0.0873 μs |  1.00 |    0.02 | 0.3662 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 13.352 μs | 0.1471 μs | 0.1694 μs |  2.13 |    0.04 | 0.6104 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 19.037 μs | 0.2001 μs | 0.2141 μs |  3.03 |    0.05 | 0.9766 |   16.7 KB |        2.60 |
