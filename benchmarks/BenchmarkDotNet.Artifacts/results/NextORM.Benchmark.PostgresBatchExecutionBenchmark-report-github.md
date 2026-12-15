```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.79GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 260.9 μs |   3.70 μs |   4.26 μs |  0.47 |    0.10 |   3.12 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 342.7 μs |   7.02 μs |   7.51 μs |  0.62 |    0.13 |   21.4 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 577.8 μs | 114.17 μs | 131.48 μs |  1.05 |    0.33 |  22.48 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 259.2 μs |   3.23 μs |   3.72 μs |     ? |       ? |   2.05 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 468.3 μs |  10.09 μs |  11.22 μs |  1.00 |    0.03 |      6 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 493.2 μs |   9.62 μs |  10.69 μs |  1.05 |    0.03 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 542.7 μs |  10.92 μs |  12.14 μs |  1.16 |    0.04 |  16.11 KB |        2.68 |
