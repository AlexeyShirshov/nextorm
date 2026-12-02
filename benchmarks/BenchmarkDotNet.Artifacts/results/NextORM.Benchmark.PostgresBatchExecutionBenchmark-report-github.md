```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.61GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 258.8 μs |   4.31 μs |   4.96 μs |  0.50 |    0.11 |   3.06 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 359.9 μs |  21.18 μs |  24.39 μs |  0.70 |    0.16 |  20.52 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 540.3 μs | 110.58 μs | 127.34 μs |  1.05 |    0.34 |  21.49 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 256.5 μs |   3.48 μs |   4.01 μs |     ? |       ? |   2.06 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 466.0 μs |  12.26 μs |  14.11 μs |  1.00 |    0.04 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 490.9 μs |   8.58 μs |   9.88 μs |  1.05 |    0.04 |   9.36 KB |        1.58 |
| EFCore_Separate_Cached  | Separate LINQ queries | 527.8 μs |  10.01 μs |  11.52 μs |  1.13 |    0.04 |  16.11 KB |        2.72 |
