```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.72GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  2.944 μs | 0.0275 μs | 0.0305 μs |  0.17 |    0.00 |      - |   3.15 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 16.882 μs | 0.1133 μs | 0.1304 μs |  1.00 |    0.01 | 0.2441 |  22.18 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 19.038 μs | 0.6624 μs | 0.7628 μs |  1.13 |    0.04 | 0.2441 |  21.86 KB |        0.99 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  6.796 μs | 0.1944 μs | 0.2238 μs |     ? |       ? |      - |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries |  6.623 μs | 0.2077 μs | 0.2309 μs |  1.00 |    0.05 | 0.0610 |   6.39 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 15.123 μs | 0.4225 μs | 0.4865 μs |  2.29 |    0.10 | 0.1221 |  10.34 KB |        1.62 |
| EFCore_Separate_Cached  | Separate LINQ queries | 23.683 μs | 0.6510 μs | 0.6966 μs |  3.58 |    0.16 | 0.1831 |   16.7 KB |        2.61 |
