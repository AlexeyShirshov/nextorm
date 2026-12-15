```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.68GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync | 10.07 μs | 0.251 μs | 0.014 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          | 10.13 μs | 0.936 μs | 0.051 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.35 μs | 2.927 μs | 0.160 μs | 0.0610 |      - |    1056 B |
| Nextorm_Cached_ToListAsync            | 11.49 μs | 0.355 μs | 0.019 μs | 0.1373 |      - |    2408 B |
| Nextorm_CachedManualSql_ToListAsync   | 11.50 μs | 1.510 μs | 0.083 μs | 0.1373 |      - |    2416 B |
| DapperAsync                           | 13.11 μs | 0.801 μs | 0.044 μs | 0.1068 |      - |    1896 B |
| Dapper_AsyncStream                    | 13.14 μs | 1.181 μs | 0.065 μs | 0.1068 |      - |    1848 B |
| Linq2Db_AsyncStream                   | 13.51 μs | 0.140 μs | 0.008 μs | 0.1373 |      - |    2456 B |
| Linq2Db_Compiled_ToList               | 13.52 μs | 2.344 μs | 0.129 μs | 0.1221 |      - |    2080 B |
| Linq2Db_ToListAsync                   | 13.69 μs | 1.546 μs | 0.085 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 26.09 μs | 4.064 μs | 0.223 μs | 0.5798 | 0.2747 |    9776 B |
