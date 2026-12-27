```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.89GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   9.495 ms |  0.20 |  375.0000 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  27.042 ms |  0.56 |  531.2500 |        - |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  48.238 ms |  1.00 |  363.6364 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  49.416 ms |  1.02 |  363.6364 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  69.399 ms |  1.44 |  500.0000 |        - |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  87.869 ms |  1.82 | 1000.0000 |        - |  30.72 MB |        4.94 |
| EFCore_Compiled_ToListAsync         | 109.663 ms |  2.27 |  800.0000 |        - |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               | 126.181 ms |  2.62 | 1750.0000 | 250.0000 |  30.02 MB |        4.83 |
| Linq2Db_ToListAsync                 | 380.884 ms |  7.90 | 6000.0000 |        - | 107.45 MB |       17.29 |
