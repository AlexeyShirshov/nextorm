```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  2.987 μs | 0.0125 μs | 0.0144 μs |  0.17 |    0.00 |      - |   3.12 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 17.204 μs | 0.0560 μs | 0.0599 μs |  1.00 |    0.00 | 0.2441 |  22.15 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 19.174 μs | 0.0875 μs | 0.0972 μs |  1.11 |    0.01 | 0.2441 |  21.83 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  6.455 μs | 0.0432 μs | 0.0462 μs |     ? |       ? |      - |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  6.711 μs | 0.0518 μs | 0.0597 μs |  1.00 |    0.01 | 0.0610 |   6.38 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 15.453 μs | 0.0492 μs | 0.0527 μs |  2.30 |    0.02 | 0.1221 |  10.34 KB |        1.62 |
| EFCore_Separate_Cached  | Separate LINQ queries | 24.578 μs | 0.0754 μs | 0.0807 μs |  3.66 |    0.03 | 0.1831 |   16.7 KB |        2.62 |
