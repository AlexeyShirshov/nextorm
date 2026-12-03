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
| Nextorm_PreparedManualSql_ToListAsync | 10.71 μs | 0.797 μs | 0.044 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          | 10.95 μs | 2.243 μs | 0.123 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 11.12 μs | 2.328 μs | 0.128 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 12.71 μs | 0.544 μs | 0.030 μs | 0.1373 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            | 13.14 μs | 5.167 μs | 0.283 μs | 0.1373 |      - |    2344 B |
| Dapper_AsyncStream                    | 15.67 μs | 0.819 μs | 0.045 μs | 0.0916 |      - |    1848 B |
| DapperAsync                           | 15.68 μs | 2.364 μs | 0.130 μs | 0.0916 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 16.16 μs | 1.164 μs | 0.064 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 16.85 μs | 2.065 μs | 0.113 μs | 0.1221 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 17.28 μs | 3.573 μs | 0.196 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 37.94 μs | 6.002 μs | 0.329 μs | 0.5493 | 0.2441 |    9776 B |
