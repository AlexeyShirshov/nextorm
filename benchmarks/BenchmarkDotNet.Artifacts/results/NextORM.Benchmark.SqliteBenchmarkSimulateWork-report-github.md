```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.58GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   7.558 ms |  0.16 |  382.8125 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  18.948 ms |  0.41 |  531.2500 |        - |   8.86 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  40.947 ms |  0.88 | 1666.6667 |        - |  31.59 MB |        5.08 |
| Nextorm_Prepared_ToListAsync        |  46.385 ms |  1.00 |  363.6364 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  46.615 ms |  1.00 |  363.6364 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  58.626 ms |  1.26 |  555.5556 | 111.1111 |   8.87 MB |        1.43 |
| EFCore_Compiled_ToListAsync         |  75.536 ms |  1.63 |  714.2857 | 142.8571 |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               |  80.855 ms |  1.74 | 1857.1429 | 142.8571 |  30.89 MB |        4.97 |
| Linq2Db_ToListAsync                 | 211.344 ms |  4.56 | 6666.6667 | 333.3333 | 107.98 MB |       17.37 |
