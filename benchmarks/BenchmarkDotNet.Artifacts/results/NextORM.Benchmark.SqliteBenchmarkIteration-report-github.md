```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          | 10.07 μs | 0.500 μs | 0.027 μs | 0.0458 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync | 10.18 μs | 1.344 μs | 0.074 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.28 μs | 1.835 μs | 0.101 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 11.37 μs | 0.530 μs | 0.029 μs | 0.1373 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            | 11.66 μs | 2.078 μs | 0.114 μs | 0.1373 |      - |    2344 B |
| DapperAsync                           | 13.09 μs | 0.803 μs | 0.044 μs | 0.1068 |      - |    1896 B |
| Dapper_AsyncStream                    | 13.22 μs | 1.138 μs | 0.062 μs | 0.1068 |      - |    1848 B |
| Linq2Db_Compiled_ToList               | 13.39 μs | 0.388 μs | 0.021 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 13.68 μs | 1.655 μs | 0.091 μs | 0.1373 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 13.76 μs | 1.677 μs | 0.092 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 26.32 μs | 2.869 μs | 0.157 μs | 0.5798 | 0.2747 |    9776 B |
