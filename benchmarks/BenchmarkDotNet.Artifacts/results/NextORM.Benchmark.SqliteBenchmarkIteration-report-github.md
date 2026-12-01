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
| Nextorm_Prepared_ToListAsync          | 10.75 μs | 0.340 μs | 0.019 μs | 0.0458 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync | 10.86 μs | 1.083 μs | 0.059 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.97 μs | 0.613 μs | 0.034 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 12.87 μs | 4.268 μs | 0.234 μs | 0.1373 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            | 13.09 μs | 6.893 μs | 0.378 μs | 0.1373 |      - |    2344 B |
| DapperAsync                           | 15.37 μs | 1.471 μs | 0.081 μs | 0.0916 |      - |    1896 B |
| Dapper_AsyncStream                    | 15.42 μs | 1.282 μs | 0.070 μs | 0.0916 |      - |    1848 B |
| Linq2Db_Compiled_ToList               | 15.84 μs | 0.818 μs | 0.045 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 16.03 μs | 3.800 μs | 0.208 μs | 0.1221 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 16.36 μs | 1.703 μs | 0.093 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 36.86 μs | 0.969 μs | 0.053 μs | 0.5493 | 0.2441 |    9776 B |
