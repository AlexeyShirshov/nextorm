```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.63GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 177.9 μs |  4.09 μs |  4.71 μs |  0.39 |    0.06 |   3.09 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 249.0 μs | 22.11 μs | 25.46 μs |  0.55 |    0.10 |  21.22 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 461.7 μs | 62.19 μs | 71.62 μs |  1.02 |    0.23 |  22.23 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 180.0 μs |  4.35 μs |  5.01 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 323.3 μs |  8.24 μs |  9.15 μs |  1.00 |    0.04 |   5.96 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 357.8 μs |  9.80 μs | 11.29 μs |  1.11 |    0.05 |   9.36 KB |        1.57 |
| EFCore_Separate_Cached  | Separate LINQ queries | 389.1 μs | 15.72 μs | 18.10 μs |  1.20 |    0.06 |  16.11 KB |        2.71 |
