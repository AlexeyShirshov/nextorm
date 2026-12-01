```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.45GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   6.311 ms |  0.34 |   70.3125 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  16.418 ms |  0.89 |   93.7500 |        - |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  18.431 ms |  1.00 |   62.5000 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  18.672 ms |  1.01 |   62.5000 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  29.087 ms |  1.58 |   93.7500 |        - |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  33.193 ms |  1.80 |  375.0000 |        - |  30.98 MB |        4.98 |
| Nextorm_Cached_ToList               |  44.489 ms |  2.41 |  333.3333 |        - |  30.28 MB |        4.87 |
| EFCore_Compiled_ToListAsync         |  45.962 ms |  2.49 |   90.9091 |        - |  13.56 MB |        2.18 |
| Linq2Db_ToListAsync                 | 117.484 ms |  6.37 | 1200.0000 | 200.0000 | 107.44 MB |       17.29 |
