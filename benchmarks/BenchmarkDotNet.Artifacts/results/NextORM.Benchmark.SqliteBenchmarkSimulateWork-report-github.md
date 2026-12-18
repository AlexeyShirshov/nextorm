```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 3.37GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                              | Mean      | Median    | Ratio | Gen0      | Gen1     | Allocated | Alloc Ratio |
|------------------------------------ |----------:|----------:|------:|----------:|---------:|----------:|------------:|
| Nextorm_Prepared_AsyncStream        |  10.93 ms |  10.89 ms |  0.39 |  250.0000 |        - |   6.21 MB |        1.00 |
| Dapper_AsyncStream                  |  27.09 ms |  27.00 ms |  0.97 |  343.7500 |        - |   8.86 MB |        1.43 |
| Nextorm_Prepared_ToListAsync        |  27.95 ms |  27.96 ms |  1.00 |  250.0000 |  31.2500 |   6.22 MB |        1.00 |
| Nextorm_PreparedForLoop_ToListAsync |  28.15 ms |  28.09 ms |  1.01 |  250.0000 |  31.2500 |   6.23 MB |        1.00 |
| Dapper_Async                        |  47.25 ms |  47.20 ms |  1.69 |  363.6364 |        - |   8.87 MB |        1.43 |
| EFCore_Compiled_ToListAsync         |  78.21 ms |  78.12 ms |  2.80 |  428.5714 |        - |  13.57 MB |        2.18 |
| Nextorm_Cached_ToList               |  90.79 ms |  90.74 ms |  3.25 | 1166.6667 | 166.6667 |  30.02 MB |        4.83 |
| Nextorm_Cached_AsyncStream          | 133.53 ms | 101.93 ms |  4.78 | 1000.0000 |        - |  30.72 MB |        4.94 |
| Linq2Db_ToListAsync                 | 262.53 ms | 261.42 ms |  9.39 | 4000.0000 |        - | 107.45 MB |       17.29 |
