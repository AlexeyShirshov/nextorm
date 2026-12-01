```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.49GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 118.6 μs |  2.25 μs |  2.41 μs |  0.29 |    0.04 |   3.06 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 172.0 μs | 10.67 μs | 12.29 μs |  0.42 |    0.07 |  20.42 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 418.8 μs | 47.19 μs | 54.34 μs |  1.02 |    0.19 |  21.47 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 118.7 μs |  0.76 μs |  0.81 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 210.2 μs |  9.95 μs | 11.06 μs |  1.00 |    0.07 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 220.0 μs | 10.45 μs | 11.61 μs |  1.05 |    0.07 |   9.36 KB |        1.58 |
| EFCore_Separate_Cached  | Separate LINQ queries | 234.8 μs |  7.56 μs |  8.71 μs |  1.12 |    0.07 |  16.11 KB |        2.72 |
