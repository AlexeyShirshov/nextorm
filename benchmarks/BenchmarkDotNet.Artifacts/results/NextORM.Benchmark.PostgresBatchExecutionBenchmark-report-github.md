```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.68GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 167.5 μs |  3.46 μs |  3.99 μs |  0.36 |    0.05 |   3.12 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 245.1 μs | 10.20 μs | 10.91 μs |  0.52 |    0.08 |  21.31 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 476.0 μs | 55.01 μs | 63.35 μs |  1.02 |    0.19 |  22.53 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 166.1 μs |  2.78 μs |  3.09 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 317.3 μs |  9.38 μs | 10.80 μs |  1.00 |    0.05 |      6 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 346.6 μs |  7.72 μs |  8.89 μs |  1.09 |    0.05 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 379.8 μs | 14.78 μs | 16.43 μs |  1.20 |    0.06 |  16.11 KB |        2.68 |
