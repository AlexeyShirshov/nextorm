```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.49GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  4.679 μs | 0.4073 μs | 0.0223 μs | 0.0076 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  4.688 μs | 0.1787 μs | 0.0098 μs | 0.0076 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  4.767 μs | 1.4461 μs | 0.0793 μs | 0.0076 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  5.682 μs | 0.4791 μs | 0.0263 μs | 0.0229 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            |  5.763 μs | 0.3758 μs | 0.0206 μs | 0.0229 |      - |    2344 B |
| DapperAsync                           |  7.387 μs | 0.2445 μs | 0.0134 μs | 0.0153 |      - |    1896 B |
| Dapper_AsyncStream                    |  7.454 μs | 0.4022 μs | 0.0220 μs | 0.0153 |      - |    1848 B |
| Linq2Db_Compiled_ToList               |  7.688 μs | 0.6555 μs | 0.0359 μs | 0.0153 |      - |    2080 B |
| Linq2Db_AsyncStream                   |  7.893 μs | 0.6162 μs | 0.0338 μs | 0.0153 |      - |    2456 B |
| Linq2Db_ToListAsync                   |  8.131 μs | 0.3461 μs | 0.0190 μs | 0.0305 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 22.481 μs | 0.2492 μs | 0.0137 μs | 0.0916 | 0.0610 |    9776 B |
