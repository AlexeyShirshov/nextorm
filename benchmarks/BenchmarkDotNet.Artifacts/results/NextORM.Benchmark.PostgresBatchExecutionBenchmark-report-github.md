```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.79GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 213.1 μs |   8.18 μs |   9.10 μs |  0.36 |    0.08 |   3.12 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 317.0 μs |  18.54 μs |  21.35 μs |  0.54 |    0.12 |  21.24 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 611.0 μs | 108.64 μs | 125.11 μs |  1.04 |    0.31 |  22.34 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 226.6 μs |   6.50 μs |   7.23 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 386.9 μs |  13.17 μs |  15.17 μs |  1.00 |    0.05 |      6 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 430.0 μs |   6.33 μs |   7.29 μs |  1.11 |    0.05 |   9.58 KB |        1.60 |
| EFCore_Separate_Cached  | Separate LINQ queries | 478.9 μs |  12.10 μs |  13.93 μs |  1.24 |    0.06 |  16.11 KB |        2.69 |
