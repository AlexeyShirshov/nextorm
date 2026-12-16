```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  3.348 μs | 0.0124 μs | 0.0122 μs |  0.17 |    0.00 | 0.1831 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 19.495 μs | 0.1082 μs | 0.1111 μs |  1.00 |    0.01 | 1.3428 |  22.31 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 21.812 μs | 0.0919 μs | 0.1021 μs |  1.12 |    0.01 | 1.2817 |  21.92 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  7.265 μs | 0.0122 μs | 0.0125 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  7.383 μs | 0.0431 μs | 0.0461 μs |  1.00 |    0.01 | 0.3662 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 17.104 μs | 0.0350 μs | 0.0360 μs |  2.32 |    0.01 | 0.6104 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 28.795 μs | 0.0888 μs | 0.0950 μs |  3.90 |    0.03 | 0.9766 |   16.7 KB |        2.60 |
