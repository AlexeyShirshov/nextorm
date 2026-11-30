```

BenchmarkDotNet v0.15.8, Linux Ubuntu 22.04.5 LTS (Jammy Jellyfish)
AMD Ryzen 7 5800HS with Radeon Graphics 3.19GHz, 1 CPU, 8 logical and 4 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  InvocationCount=16384  
IterationCount=20  LaunchCount=1  WarmupCount=10  

```
| Method                  | Categories            | Mean      | Error     | StdDev    | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------------------------ |---------------------- |----------:|----------:|----------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Batch_Prepared  | NextORM batch cache   |  4.178 μs | 0.0344 μs | 0.0368 μs |  0.12 |    0.00 | 0.3662 |   3.09 KB |        0.14 |
| Nextorm_Batch_Cached    | NextORM batch cache   | 33.876 μs | 0.7562 μs | 0.8405 μs |  1.00 |    0.03 | 2.5635 |  21.31 KB |        1.00 |
| Nextorm_Batch_Uncached  | NextORM batch cache   | 42.449 μs | 1.0220 μs | 1.0936 μs |  1.25 |    0.04 | 2.5635 |  20.99 KB |        0.98 |
|                         |                       |           |           |           |       |         |        |           |             |
| Dapper_RawSql_Batch     | Raw SQL reference     |  9.051 μs | 0.1416 μs | 0.1455 μs |     ? |       ? | 0.3662 |   3.35 KB |           ? |
|                         |                       |           |           |           |       |         |        |           |             |
| Nextorm_Separate_Cached | Separate LINQ queries | 10.067 μs | 0.3842 μs | 0.4424 μs |  1.00 |    0.06 | 0.7324 |   6.34 KB |        1.00 |
| Linq2Db_Separate_Cached | Separate LINQ queries | 30.254 μs | 0.8851 μs | 1.0193 μs |  3.01 |    0.16 | 1.2207 |  10.34 KB |        1.63 |
| EFCore_Separate_Cached  | Separate LINQ queries | 59.747 μs | 1.8906 μs | 2.1772 μs |  5.95 |    0.33 | 2.0142 |   16.7 KB |        2.63 |
