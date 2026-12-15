```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.480 μs | 0.0175 μs | 0.0172 μs |  0.11 |    0.00 | 0.1831 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 41.798 μs | 0.2314 μs | 0.2476 μs |  1.00 |    0.01 | 1.3428 |   22.4 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 50.700 μs | 0.2969 μs | 0.3177 μs |  1.21 |    0.01 | 1.3428 |  22.02 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 10.429 μs | 0.0255 μs | 0.0251 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 11.509 μs | 0.0636 μs | 0.0653 μs |  1.00 |    0.01 | 0.3662 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 32.799 μs | 0.3402 μs | 0.3782 μs |  2.85 |    0.04 | 0.6104 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 63.818 μs | 0.3191 μs | 0.3547 μs |  5.55 |    0.04 | 0.9766 |   16.7 KB |        2.60 |
