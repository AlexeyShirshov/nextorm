```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.97GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.019 μs | 0.0381 μs | 0.0424 μs |  0.19 |    0.00 |      - |   3.09 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 21.624 μs | 0.1217 μs | 0.1353 μs |  1.00 |    0.01 | 0.2441 |  21.31 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 22.948 μs | 0.1575 μs | 0.1751 μs |  1.06 |    0.01 | 0.2441 |  20.99 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  8.350 μs | 0.0632 μs | 0.0676 μs |     ? |       ? |      - |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  8.510 μs | 0.0761 μs | 0.0846 μs |  1.00 |    0.01 | 0.0610 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 19.516 μs | 0.0996 μs | 0.1107 μs |  2.29 |    0.03 | 0.1221 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 31.631 μs | 0.2956 μs | 0.3404 μs |  3.72 |    0.05 | 0.1831 |   16.7 KB |        2.63 |
