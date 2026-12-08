```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.10GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  4.652 μs | 0.2100 μs | 0.0115 μs | 0.0076 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  4.667 μs | 0.9091 μs | 0.0498 μs | 0.0076 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  4.731 μs | 1.9894 μs | 0.1090 μs | 0.0076 |      - |    1056 B |
| Nextorm_Cached_ToListAsync            |  5.948 μs | 0.9661 μs | 0.0530 μs | 0.0305 |      - |    2904 B |
| Nextorm_CachedManualSql_ToListAsync   |  5.958 μs | 1.0557 μs | 0.0579 μs | 0.0305 |      - |    2912 B |
| DapperAsync                           |  7.277 μs | 0.1641 μs | 0.0090 μs | 0.0153 |      - |    1896 B |
| Dapper_AsyncStream                    |  7.378 μs | 0.2233 μs | 0.0122 μs | 0.0153 |      - |    1848 B |
| Linq2Db_Compiled_ToList               |  7.626 μs | 0.1439 μs | 0.0079 μs | 0.0153 |      - |    2080 B |
| Linq2Db_AsyncStream                   |  7.740 μs | 0.1644 μs | 0.0090 μs | 0.0153 |      - |    2456 B |
| Linq2Db_ToListAsync                   |  7.925 μs | 0.2141 μs | 0.0117 μs | 0.0305 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 22.856 μs | 3.2929 μs | 0.1805 μs | 0.0916 | 0.0610 |    9776 B |
