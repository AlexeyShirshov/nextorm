```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.18GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 261.7 μs |  4.27 μs |   4.57 μs |  0.49 |    0.09 |   3.07 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 338.8 μs |  6.48 μs |   7.21 μs |  0.63 |    0.12 |  20.48 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 552.9 μs | 93.70 μs | 107.90 μs |  1.04 |    0.28 |  21.46 KB |        1.00 |
|                         |                       |          |          |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 262.9 μs |  3.95 μs |   4.55 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 467.6 μs | 13.34 μs |  14.83 μs |  1.00 |    0.04 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 490.2 μs |  9.82 μs |  10.91 μs |  1.05 |    0.04 |   9.36 KB |        1.58 |
| EFCore_Separate_Cached  | Separate LINQ queries | 540.3 μs | 12.22 μs |  14.07 μs |  1.16 |    0.05 |  16.11 KB |        2.72 |
