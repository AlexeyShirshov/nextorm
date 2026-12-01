```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.73GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  2.974 μs | 0.0070 μs | 0.0075 μs |  0.18 |    0.00 |      - |   3.09 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 16.660 μs | 0.0902 μs | 0.1003 μs |  1.00 |    0.01 | 0.2441 |  21.31 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 17.710 μs | 0.0381 μs | 0.0423 μs |  1.06 |    0.01 | 0.2441 |  20.99 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  6.356 μs | 0.0077 μs | 0.0079 μs |     ? |       ? |      - |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  6.561 μs | 0.0125 μs | 0.0134 μs |  1.00 |    0.00 | 0.0610 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 15.292 μs | 0.0478 μs | 0.0531 μs |  2.33 |    0.01 | 0.1221 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 24.312 μs | 0.0720 μs | 0.0740 μs |  3.71 |    0.01 | 0.1831 |   16.7 KB |        2.63 |
