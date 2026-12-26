```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.62GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 259.8 μs |  2.80 μs |   2.99 μs |  0.45 |    0.08 |   3.14 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 342.8 μs |  7.33 μs |   7.53 μs |  0.59 |    0.11 |  21.43 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 595.6 μs | 95.02 μs | 109.42 μs |  1.03 |    0.26 |  22.58 KB |        1.00 |
|                         |                       |          |          |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 257.3 μs |  3.03 μs |   3.36 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 469.9 μs |  6.67 μs |   7.68 μs |  1.00 |    0.02 |      6 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 493.7 μs |  7.14 μs |   8.23 μs |  1.05 |    0.02 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 538.8 μs | 12.39 μs |  14.27 μs |  1.15 |    0.03 |  16.11 KB |        2.68 |
