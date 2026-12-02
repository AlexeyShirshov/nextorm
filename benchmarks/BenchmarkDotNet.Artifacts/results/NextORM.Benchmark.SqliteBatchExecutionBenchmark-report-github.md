```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.74GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.550 μs | 0.0359 μs | 0.0369 μs |  0.13 |    0.00 | 0.1831 |   3.09 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 35.252 μs | 0.2106 μs | 0.2163 μs |  1.00 |    0.01 | 1.2817 |  21.31 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 44.143 μs | 0.1700 μs | 0.1746 μs |  1.25 |    0.01 | 1.2817 |  20.99 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 10.297 μs | 0.0794 μs | 0.0850 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 10.877 μs | 0.0506 μs | 0.0541 μs |  1.00 |    0.01 | 0.3662 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 32.397 μs | 0.1152 μs | 0.1233 μs |  2.98 |    0.02 | 0.6104 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 63.342 μs | 0.3123 μs | 0.3596 μs |  5.82 |    0.04 | 0.9766 |   16.7 KB |        2.63 |
