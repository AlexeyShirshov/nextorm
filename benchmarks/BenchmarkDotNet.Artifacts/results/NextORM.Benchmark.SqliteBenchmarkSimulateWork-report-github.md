```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   7.598 ms |  0.16 |  382.8125 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  20.057 ms |  0.43 |  531.2500 |        - |   8.86 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  39.371 ms |  0.85 | 1666.6667 |        - |  30.49 MB |        4.91 |
| Nextorm_Prepared_ToListAsync        |  46.196 ms |  1.00 |  363.6364 |        - |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  46.605 ms |  1.01 |  363.6364 |        - |   6.23 MB |        1.00 |
| Dapper_Async                        |  59.024 ms |  1.28 |  555.5556 | 111.1111 |   8.87 MB |        1.43 |
| EFCore_Compiled_ToListAsync         |  76.036 ms |  1.65 |  714.2857 | 142.8571 |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               |  78.617 ms |  1.70 | 1857.1429 | 142.8571 |  29.79 MB |        4.79 |
| Linq2Db_ToListAsync                 | 224.754 ms |  4.87 | 6666.6667 | 333.3333 | 108.55 MB |       17.46 |
