```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error      | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|-----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  4.870 μs |  0.8648 μs | 0.0474 μs | 0.0076 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  4.906 μs |  0.8739 μs | 0.0479 μs | 0.0076 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  4.982 μs |  1.4521 μs | 0.0796 μs | 0.0076 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  6.199 μs |  1.3748 μs | 0.0754 μs | 0.0229 |      - |    2384 B |
| Nextorm_Cached_ToListAsync            |  6.285 μs |  2.0988 μs | 0.1150 μs | 0.0229 |      - |    2376 B |
| Dapper_AsyncStream                    |  7.760 μs |  0.3567 μs | 0.0196 μs | 0.0153 |      - |    1848 B |
| DapperAsync                           |  7.922 μs |  5.0030 μs | 0.2742 μs | 0.0153 |      - |    1896 B |
| Linq2Db_ToListAsync                   |  8.102 μs |  0.9772 μs | 0.0536 μs | 0.0305 |      - |    2768 B |
| Linq2Db_Compiled_ToList               |  8.257 μs |  3.7832 μs | 0.2074 μs | 0.0153 |      - |    2080 B |
| Linq2Db_AsyncStream                   |  8.266 μs |  0.7140 μs | 0.0391 μs | 0.0153 |      - |    2456 B |
| EFCore_Compiled_ToListAsync           | 23.147 μs | 11.1116 μs | 0.6091 μs | 0.0916 | 0.0610 |    9776 B |
