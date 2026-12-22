```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.21GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync |  8.521 μs | 3.5865 μs | 0.1966 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          |  8.599 μs | 0.9544 μs | 0.0523 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  8.736 μs | 2.2219 μs | 0.1218 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  9.665 μs | 2.1730 μs | 0.1191 μs | 0.1373 |      - |    2416 B |
| Nextorm_Cached_ToListAsync            |  9.793 μs | 2.4735 μs | 0.1356 μs | 0.1373 |      - |    2408 B |
| Linq2Db_Compiled_ToList               | 11.079 μs | 2.3893 μs | 0.1310 μs | 0.1221 |      - |    2080 B |
| DapperAsync                           | 11.140 μs | 6.5105 μs | 0.3569 μs | 0.1068 |      - |    1896 B |
| Dapper_AsyncStream                    | 11.154 μs | 5.5914 μs | 0.3065 μs | 0.1068 |      - |    1848 B |
| Linq2Db_AsyncStream                   | 11.470 μs | 4.7814 μs | 0.2621 μs | 0.1373 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 11.509 μs | 1.1720 μs | 0.0642 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 22.215 μs | 8.6007 μs | 0.4714 μs | 0.5798 | 0.2747 |    9776 B |
