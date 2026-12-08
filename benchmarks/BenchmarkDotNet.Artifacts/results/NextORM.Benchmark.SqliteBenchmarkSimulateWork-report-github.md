```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   6.422 ms |  0.35 |   70.3125 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  16.419 ms |  0.89 |   93.7500 |        - |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  18.349 ms |  1.00 |   62.5000 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  18.856 ms |  1.03 |   62.5000 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  29.051 ms |  1.58 |   93.7500 |        - |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  36.565 ms |  1.99 |  357.1429 |        - |  33.15 MB |        5.33 |
| EFCore_Compiled_ToListAsync         |  45.760 ms |  2.49 |   90.9091 |        - |  13.56 MB |        2.18 |
| Nextorm_Cached_ToList               |  49.281 ms |  2.69 |  363.6364 |        - |  32.45 MB |        5.22 |
| Linq2Db_ToListAsync                 | 120.296 ms |  6.56 | 1200.0000 | 200.0000 | 107.44 MB |       17.29 |
