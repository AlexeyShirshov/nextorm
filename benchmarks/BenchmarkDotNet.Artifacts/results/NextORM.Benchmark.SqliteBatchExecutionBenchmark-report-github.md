```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  3.464 μs | 0.0088 μs | 0.0095 μs |  0.17 |    0.00 | 0.1831 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 20.096 μs | 0.1896 μs | 0.2029 μs |  1.00 |    0.01 | 1.3428 |  22.18 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 22.537 μs | 0.1379 μs | 0.1532 μs |  1.12 |    0.01 | 1.2817 |  21.86 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  7.438 μs | 0.0196 μs | 0.0201 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  7.634 μs | 0.0537 μs | 0.0575 μs |  1.00 |    0.01 | 0.3662 |   6.38 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 17.084 μs | 0.1084 μs | 0.1204 μs |  2.24 |    0.02 | 0.6104 |  10.34 KB |        1.62 |
| EFCore_Separate_Cached  | Separate LINQ queries | 29.051 μs | 0.2110 μs | 0.2258 μs |  3.81 |    0.04 | 0.9766 |   16.7 KB |        2.62 |
