```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync | 10.84 μs | 0.928 μs | 0.051 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          | 10.91 μs | 2.686 μs | 0.147 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 11.14 μs | 0.431 μs | 0.024 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 12.64 μs | 0.712 μs | 0.039 μs | 0.1373 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            | 12.70 μs | 1.494 μs | 0.082 μs | 0.1373 |      - |    2344 B |
| DapperAsync                           | 15.58 μs | 4.477 μs | 0.245 μs | 0.0916 |      - |    1896 B |
| Dapper_AsyncStream                    | 15.58 μs | 1.105 μs | 0.061 μs | 0.0916 |      - |    1848 B |
| Linq2Db_Compiled_ToList               | 16.09 μs | 0.214 μs | 0.012 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 16.51 μs | 0.931 μs | 0.051 μs | 0.1221 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 16.70 μs | 3.189 μs | 0.175 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 37.37 μs | 3.015 μs | 0.165 μs | 0.5493 | 0.2441 |    9776 B |
