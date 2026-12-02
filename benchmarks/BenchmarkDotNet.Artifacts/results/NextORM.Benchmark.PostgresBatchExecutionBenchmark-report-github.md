```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 174.8 μs |  4.18 μs |  4.47 μs |  0.36 |    0.05 |   3.07 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 262.1 μs | 23.32 μs | 26.85 μs |  0.55 |    0.09 |  20.48 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 488.5 μs | 57.44 μs | 66.15 μs |  1.02 |    0.20 |  21.57 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 171.1 μs |  3.12 μs |  3.47 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 314.9 μs | 12.67 μs | 14.59 μs |  1.00 |    0.07 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 354.1 μs |  6.79 μs |  7.54 μs |  1.13 |    0.06 |   9.36 KB |        1.58 |
| EFCore_Separate_Cached  | Separate LINQ queries | 383.6 μs | 17.29 μs | 19.91 μs |  1.22 |    0.08 |  16.11 KB |        2.72 |
