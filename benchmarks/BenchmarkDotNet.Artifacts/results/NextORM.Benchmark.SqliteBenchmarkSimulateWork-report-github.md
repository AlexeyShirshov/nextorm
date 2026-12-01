```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   9.575 ms |  0.19 |  375.0000 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  27.174 ms |  0.55 |  531.2500 |        - |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  49.252 ms |  1.00 |  363.6364 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  49.706 ms |  1.01 |  363.6364 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  68.877 ms |  1.40 |  500.0000 |        - |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  69.098 ms |  1.40 | 1000.0000 |        - |  30.45 MB |        4.90 |
| EFCore_Compiled_ToListAsync         | 110.664 ms |  2.25 |  800.0000 |        - |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               | 120.849 ms |  2.45 | 1800.0000 | 200.0000 |  29.75 MB |        4.79 |
| Linq2Db_ToListAsync                 | 391.565 ms |  7.95 | 6000.0000 |        - | 107.45 MB |       17.29 |
