```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync | 10.06 μs | 0.369 μs | 0.020 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          | 10.08 μs | 0.592 μs | 0.032 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.22 μs | 1.801 μs | 0.099 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 11.55 μs | 1.474 μs | 0.081 μs | 0.1678 |      - |    2912 B |
| Nextorm_Cached_ToListAsync            | 11.63 μs | 1.067 μs | 0.059 μs | 0.1678 |      - |    2904 B |
| DapperAsync                           | 13.18 μs | 0.465 μs | 0.025 μs | 0.1068 |      - |    1896 B |
| Dapper_AsyncStream                    | 13.27 μs | 2.840 μs | 0.156 μs | 0.1068 |      - |    1848 B |
| Linq2Db_Compiled_ToList               | 13.55 μs | 3.666 μs | 0.201 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 13.65 μs | 1.348 μs | 0.074 μs | 0.1373 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 13.77 μs | 0.579 μs | 0.032 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 26.08 μs | 6.421 μs | 0.352 μs | 0.5798 | 0.2747 |    9776 B |
