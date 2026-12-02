```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  3.426 μs | 0.0084 μs | 0.0087 μs |  0.18 |    0.00 | 0.1831 |    3.1 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 19.318 μs | 0.0953 μs | 0.1019 μs |  1.00 |    0.01 | 1.2817 |  21.51 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 22.091 μs | 0.0791 μs | 0.0847 μs |  1.14 |    0.01 | 1.2817 |  21.19 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  7.494 μs | 0.0175 μs | 0.0187 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  7.785 μs | 0.0668 μs | 0.0715 μs |  1.00 |    0.01 | 0.3662 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 17.707 μs | 0.1419 μs | 0.1518 μs |  2.27 |    0.03 | 0.6104 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 29.555 μs | 0.1552 μs | 0.1661 μs |  3.80 |    0.04 | 0.9766 |   16.7 KB |        2.63 |
