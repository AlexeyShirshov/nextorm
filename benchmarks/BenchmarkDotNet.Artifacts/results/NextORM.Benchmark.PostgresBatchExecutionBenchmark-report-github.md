```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 172.3 μs |  6.59 μs |  6.47 μs |  0.37 |    0.04 |   3.12 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 251.0 μs | 21.75 μs | 25.05 μs |  0.53 |    0.08 |  21.25 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 476.8 μs | 47.79 μs | 55.04 μs |  1.01 |    0.16 |  22.26 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 169.9 μs |  4.76 μs |  5.49 μs |     ? |       ? |   2.05 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 317.1 μs |  8.03 μs |  9.25 μs |  1.00 |    0.04 |   5.96 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 350.7 μs | 12.41 μs | 13.79 μs |  1.11 |    0.05 |   9.36 KB |        1.57 |
| EFCore_Separate_Cached  | Separate LINQ queries | 377.8 μs | 20.41 μs | 23.50 μs |  1.19 |    0.08 |  16.11 KB |        2.71 |
