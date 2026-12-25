```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.19GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean       | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |-----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |   6.220 ms |  0.17 |  382.8125 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  15.176 ms |  0.41 |  546.8750 |        - |   8.86 MB |        1.43 |
| Nextorm_Cached_AsyncStream          |  28.719 ms |  0.77 | 1906.2500 |        - |   30.6 MB |        4.92 |
| Nextorm_Prepared_ToListAsync        |  37.361 ms |  1.00 |  357.1429 |  71.4286 |   6.21 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  37.742 ms |  1.01 |  357.1429 |  71.4286 |   6.23 MB |        1.00 |
| Dapper_Async                        |  46.263 ms |  1.24 |  545.4545 |  90.9091 |   8.87 MB |        1.43 |
| EFCore_Compiled_ToListAsync         |  57.480 ms |  1.54 |  777.7778 | 111.1111 |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               |  59.099 ms |  1.58 | 1777.7778 | 222.2222 |   29.9 MB |        4.81 |
| Linq2Db_ToListAsync                 | 113.201 ms |  3.03 | 6600.0000 | 200.0000 | 107.44 MB |       17.29 |
