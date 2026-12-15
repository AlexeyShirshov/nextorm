```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.61GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync | 10.95 μs | 0.690 μs | 0.038 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          | 10.97 μs | 2.027 μs | 0.111 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 11.05 μs | 1.458 μs | 0.080 μs | 0.0610 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   | 13.05 μs | 0.777 μs | 0.043 μs | 0.1373 |      - |    2416 B |
| Nextorm_Cached_ToListAsync            | 13.35 μs | 5.341 μs | 0.293 μs | 0.1373 |      - |    2408 B |
| Dapper_AsyncStream                    | 16.07 μs | 6.390 μs | 0.350 μs | 0.0916 |      - |    1848 B |
| DapperAsync                           | 16.20 μs | 5.287 μs | 0.290 μs | 0.0916 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 16.41 μs | 0.331 μs | 0.018 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 16.61 μs | 1.508 μs | 0.083 μs | 0.1221 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 16.97 μs | 3.845 μs | 0.211 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 38.29 μs | 4.528 μs | 0.248 μs | 0.5493 | 0.2441 |    9776 B |
