```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.99GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 164.2 μs |   8.74 μs |  10.06 μs |  0.31 |    0.08 |   3.14 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 252.1 μs |  18.73 μs |  20.82 μs |  0.47 |    0.12 |  21.46 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 565.7 μs | 116.45 μs | 134.11 μs |  1.06 |    0.36 |  22.52 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 149.9 μs |   3.80 μs |   3.73 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 307.2 μs |  10.32 μs |  11.47 μs |  1.00 |    0.05 |      6 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 337.1 μs |   8.07 μs |   9.30 μs |  1.10 |    0.05 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 377.2 μs |  12.12 μs |  13.95 μs |  1.23 |    0.06 |  16.11 KB |        2.68 |
