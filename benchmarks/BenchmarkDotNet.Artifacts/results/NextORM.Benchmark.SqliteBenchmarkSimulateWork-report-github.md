```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   8.811 ms |  0.35 |   62.5000 |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  22.059 ms |  0.86 |   93.7500 |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  25.518 ms |  1.00 |   62.5000 |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  25.831 ms |  1.01 |   62.5000 |   6.23 MB |        1.00 |
| Dapper_Async                        |  40.221 ms |  1.58 |   76.9231 |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  45.165 ms |  1.77 |  333.3333 |   30.6 MB |        4.92 |
| EFCore_Compiled_ToListAsync         |  61.458 ms |  2.41 |  111.1111 |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               |  63.124 ms |  2.47 |  250.0000 |   29.9 MB |        4.81 |
| Linq2Db_ToListAsync                 | 160.451 ms |  6.29 | 1000.0000 | 107.45 MB |       17.29 |
