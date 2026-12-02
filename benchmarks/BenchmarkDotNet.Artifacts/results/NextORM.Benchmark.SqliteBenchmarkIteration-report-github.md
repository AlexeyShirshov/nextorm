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
| Nextorm_Prepared_ToListAsync          | 10.18 μs | 4.833 μs | 0.265 μs | 0.0458 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync | 10.19 μs | 0.385 μs | 0.021 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.32 μs | 3.304 μs | 0.181 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 11.44 μs | 1.925 μs | 0.106 μs | 0.1373 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            | 11.56 μs | 2.393 μs | 0.131 μs | 0.1373 |      - |    2344 B |
| Dapper_AsyncStream                    | 13.19 μs | 1.169 μs | 0.064 μs | 0.1068 |      - |    1848 B |
| DapperAsync                           | 13.44 μs | 1.543 μs | 0.085 μs | 0.1068 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 13.52 μs | 8.028 μs | 0.440 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 13.75 μs | 1.144 μs | 0.063 μs | 0.1373 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 13.93 μs | 2.817 μs | 0.154 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 27.58 μs | 4.301 μs | 0.236 μs | 0.5798 | 0.2747 |    9776 B |
