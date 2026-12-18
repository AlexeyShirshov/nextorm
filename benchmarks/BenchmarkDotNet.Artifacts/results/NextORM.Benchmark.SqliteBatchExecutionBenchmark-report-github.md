```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 3.41GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.623 μs | 0.0158 μs | 0.0155 μs |  0.14 |    0.00 | 0.1221 |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 33.033 μs | 0.1297 μs | 0.1388 μs |  1.00 |    0.01 | 0.8545 |  22.26 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 37.723 μs | 0.1153 μs | 0.1282 μs |  1.14 |    0.01 | 0.8545 |  21.86 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 10.375 μs | 0.0628 μs | 0.0698 μs |     ? |       ? | 0.1221 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 10.713 μs | 0.0418 μs | 0.0430 μs |  1.00 |    0.01 | 0.2441 |   6.42 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 27.711 μs | 0.0842 μs | 0.0935 μs |  2.59 |    0.01 | 0.3662 |  10.34 KB |        1.61 |
| EFCore_Separate_Cached  | Separate LINQ queries | 46.592 μs | 0.1205 μs | 0.1238 μs |  4.35 |    0.02 | 0.6714 |   16.7 KB |        2.60 |
