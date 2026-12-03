```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.23GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.484 μs | 0.0186 μs | 0.0199 μs |  0.12 |    0.00 | 0.1831 |    3.1 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 37.677 μs | 0.2543 μs | 0.2611 μs |  1.00 |    0.01 | 1.2817 |  21.42 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 47.484 μs | 0.1673 μs | 0.1790 μs |  1.26 |    0.01 | 1.2817 |  21.09 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 10.719 μs | 0.0214 μs | 0.0220 μs |     ? |       ? | 0.1831 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 11.514 μs | 0.0492 μs | 0.0526 μs |  1.00 |    0.01 | 0.3662 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 32.270 μs | 0.0742 μs | 0.0762 μs |  2.80 |    0.01 | 0.6104 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 64.640 μs | 0.3639 μs | 0.4191 μs |  5.61 |    0.04 | 0.9766 |   16.7 KB |        2.63 |
