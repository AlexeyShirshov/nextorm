```

BenchmarkDotNet v0.15.8, Linux Ubuntu 22.04.5 LTS (Jammy Jellyfish)
AMD Ryzen 7 5800HS with Radeon Graphics 3.19GHz, 1 CPU, 8 logical and 4 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 462.3 μs |  12.25 μs |  13.10 μs |  0.73 |    0.11 |   3.06 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 554.1 μs |  12.08 μs |  13.42 μs |  0.87 |    0.13 |  20.38 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 653.4 μs | 101.89 μs | 117.34 μs |  1.03 |    0.24 |  21.35 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 454.8 μs |  10.94 μs |  12.16 μs |     ? |       ? |   2.08 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 851.0 μs |  19.88 μs |  20.42 μs |  1.00 |    0.03 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 895.7 μs |  12.87 μs |  14.82 μs |  1.05 |    0.03 |   9.37 KB |        1.58 |
| EFCore_Separate_Cached  | Separate LINQ queries | 956.0 μs |  23.20 μs |  26.72 μs |  1.12 |    0.04 |  16.12 KB |        2.72 |
