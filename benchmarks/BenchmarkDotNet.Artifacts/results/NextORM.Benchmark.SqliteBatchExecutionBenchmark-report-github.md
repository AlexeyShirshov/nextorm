```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.25GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  2.670 μs | 0.0493 μs | 0.0548 μs |  0.19 |    0.00 | 0.1831 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 14.305 μs | 0.1839 μs | 0.1967 μs |  1.00 |    0.02 | 1.3428 |  22.52 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 15.339 μs | 0.3359 μs | 0.3594 μs |  1.07 |    0.03 | 1.3428 |  22.13 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  5.664 μs | 0.0906 μs | 0.1044 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  5.584 μs | 0.0578 μs | 0.0619 μs |  1.00 |    0.02 | 0.3662 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 12.113 μs | 0.1177 μs | 0.1259 μs |  2.17 |    0.03 | 0.6104 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 18.077 μs | 0.3017 μs | 0.3354 μs |  3.24 |    0.07 | 0.9766 |   16.7 KB |        2.60 |
