```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 3.93GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 108.1 μs |  2.70 μs |  2.65 μs |  0.25 |    0.02 |   3.11 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 203.9 μs | 35.64 μs | 41.04 μs |  0.47 |    0.10 |  21.28 KB |        0.94 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 440.0 μs | 35.77 μs | 39.76 μs |  1.01 |    0.13 |   22.6 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 108.6 μs |  2.61 μs |  2.68 μs |     ? |       ? |   2.05 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 209.9 μs |  5.46 μs |  6.29 μs |  1.00 |    0.04 |   5.99 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 225.8 μs |  4.31 μs |  4.43 μs |  1.08 |    0.04 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 260.8 μs |  8.39 μs |  9.66 μs |  1.24 |    0.06 |  16.11 KB |        2.69 |
