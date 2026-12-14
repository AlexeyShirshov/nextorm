```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 4.04GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 127.0 μs |  3.07 μs |  3.15 μs |  0.28 |    0.03 |   3.11 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 225.0 μs | 26.59 μs | 30.63 μs |  0.49 |    0.09 |  21.34 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 465.9 μs | 44.22 μs | 50.92 μs |  1.01 |    0.16 |  22.43 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 125.8 μs |  3.73 μs |  4.30 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 242.5 μs | 14.24 μs | 16.40 μs |  1.00 |    0.09 |   5.97 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 258.9 μs | 12.25 μs | 13.62 μs |  1.07 |    0.09 |   9.36 KB |        1.57 |
| EFCore_Separate_Cached  | Separate LINQ queries | 326.0 μs | 19.18 μs | 22.08 μs |  1.35 |    0.12 |  16.11 KB |        2.70 |
