```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.71GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.448 μs | 0.0278 μs | 0.0286 μs |  0.11 |    0.00 | 0.1831 |    3.2 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 41.313 μs | 0.2465 μs | 0.2740 μs |  1.00 |    0.01 | 1.3428 |  22.44 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 50.116 μs | 0.1826 μs | 0.1793 μs |  1.21 |    0.01 | 1.3428 |  22.04 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 10.210 μs | 0.0442 μs | 0.0454 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 11.115 μs | 0.0293 μs | 0.0313 μs |  1.00 |    0.00 | 0.3662 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 30.902 μs | 0.0995 μs | 0.1065 μs |  2.78 |    0.01 | 0.6104 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 63.542 μs | 0.5880 μs | 0.6771 μs |  5.72 |    0.06 | 0.9766 |   16.7 KB |        2.60 |
