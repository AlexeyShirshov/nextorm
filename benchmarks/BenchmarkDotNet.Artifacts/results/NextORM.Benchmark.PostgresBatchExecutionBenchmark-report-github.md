```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.25GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=256  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   | 111.92 μs | 12.271 μs | 14.131 μs |  0.28 |    0.05 |   3.11 KB |        0.14 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 176.04 μs | 21.033 μs | 24.221 μs |  0.44 |    0.08 |  21.51 KB |        0.95 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 407.09 μs | 42.389 μs | 48.815 μs |  1.01 |    0.18 |  22.74 KB |        1.00 |
|                         |                       |           |           |           |       |         |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  99.29 μs |  2.338 μs |  2.401 μs |     ? |       ? |   2.05 KB |           ? |
|                         |                       |           |           |           |       |         |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 193.95 μs |  5.252 μs |  5.393 μs |  1.00 |    0.04 |   5.98 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 211.03 μs |  6.289 μs |  6.459 μs |  1.09 |    0.04 |   9.36 KB |        1.56 |
| EFCore_Separate_Cached  | Separate LINQ queries | 244.35 μs |  6.942 μs |  7.995 μs |  1.26 |    0.05 |  16.11 KB |        2.69 |
