```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.09GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   8.373 ms |  0.34 |   62.5000 |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  21.649 ms |  0.89 |   93.7500 |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  24.420 ms |  1.00 |   62.5000 |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  25.308 ms |  1.04 |   62.5000 |   6.23 MB |        1.00 |
| Dapper_Async                        |  38.465 ms |  1.58 |   71.4286 |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  42.507 ms |  1.74 |  333.3333 |  30.45 MB |        4.90 |
| Nextorm_Cached_ToList               |  58.787 ms |  2.41 |  333.3333 |  29.75 MB |        4.79 |
| EFCore_Compiled_ToListAsync         |  60.560 ms |  2.48 |  111.1111 |  13.57 MB |        2.18 |
| Linq2Db_ToListAsync                 | 151.401 ms |  6.20 | 1000.0000 | 107.45 MB |       17.29 |
