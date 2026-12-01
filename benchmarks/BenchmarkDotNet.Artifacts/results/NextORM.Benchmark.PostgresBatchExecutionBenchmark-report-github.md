```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.93GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean     | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |---------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 171.1 μs |  14.72 μs |  16.36 μs |  0.36 |    0.12 |   3.06 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 242.8 μs |  14.67 μs |  16.31 μs |  0.51 |    0.17 |  20.38 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 520.4 μs | 129.24 μs | 148.83 μs |  1.09 |    0.47 |  21.39 KB |        1.00 |
|                         |                       |          |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     | 158.7 μs |   8.30 μs |   9.56 μs |     ? |       ? |   2.07 KB |           ? |
|                         |                       |          |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 311.2 μs |  11.69 μs |  13.46 μs |  1.00 |    0.06 |   5.93 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 324.3 μs |  17.74 μs |  18.99 μs |  1.04 |    0.07 |   9.64 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 364.9 μs |  18.13 μs |  20.88 μs |  1.17 |    0.08 |  16.11 KB |        2.72 |
