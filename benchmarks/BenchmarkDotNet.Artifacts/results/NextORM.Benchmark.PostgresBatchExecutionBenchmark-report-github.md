```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.74GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error    | StdDev   | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|---------:|---------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 118.3 μs |  3.11 μs |  3.06 μs |  0.29 |    0.03 |   3.09 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 172.1 μs |  9.65 μs | 10.73 μs |  0.41 |    0.06 |  21.12 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 420.3 μs | 40.45 μs | 46.58 μs |  1.01 |    0.16 |  22.13 KB |        1.00 |
|                         |                       |          |          |          |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 118.7 μs |  1.33 μs |  1.42 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |          |          |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 214.9 μs | 11.27 μs | 12.98 μs |  1.00 |    0.08 |   5.96 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 217.8 μs | 17.73 μs | 20.42 μs |  1.02 |    0.11 |   9.36 KB |        1.57 |
| EFCore_Separate_Cached  | Separate LINQ queries | 239.4 μs |  7.91 μs |  9.11 μs |  1.12 |    0.08 |  16.11 KB |        2.71 |
