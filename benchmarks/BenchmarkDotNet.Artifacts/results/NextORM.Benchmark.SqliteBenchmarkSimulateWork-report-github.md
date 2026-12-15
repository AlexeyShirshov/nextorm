```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.22GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   9.552 ms |  0.19 |  375.0000 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  26.824 ms |  0.54 |  531.2500 |        - |   8.86 MB |        1.43 |
| Nextorm_PreparedForLoop_ToListAsync |  49.724 ms |  1.00 |  300.0000 |        - |   6.23 MB |        1.00 |
| Nextorm_Prepared_ToListAsync        |  49.749 ms |  1.00 |  300.0000 |        - |   6.22 MB |        1.00 |
| Dapper_Async                        |  71.117 ms |  1.43 |  500.0000 |        - |   8.87 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  88.602 ms |  1.78 | 1000.0000 |        - |  30.91 MB |        4.97 |
| EFCore_Compiled_ToListAsync         | 106.263 ms |  2.14 |  800.0000 |        - |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               | 135.145 ms |  2.72 | 1750.0000 | 250.0000 |  30.21 MB |        4.86 |
| Linq2Db_ToListAsync                 | 393.432 ms |  7.91 | 6000.0000 |        - | 107.98 MB |       17.37 |
