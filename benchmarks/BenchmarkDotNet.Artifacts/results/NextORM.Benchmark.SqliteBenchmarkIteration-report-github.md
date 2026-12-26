```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean     | Error    | StdDev   | Gen0   | Gen1   | Allocated |
|-------------------------------------- |---------:|---------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          | 10.81 μs | 1.021 μs | 0.056 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          | 10.98 μs | 3.163 μs | 0.173 μs | 0.0610 |      - |    1056 B |
| Nextorm_PreparedManualSql_ToListAsync | 10.99 μs | 3.700 μs | 0.203 μs | 0.0458 |      - |     968 B |
| Nextorm_CachedManualSql_ToListAsync   | 12.97 μs | 1.310 μs | 0.072 μs | 0.1373 |      - |    2416 B |
| Nextorm_Cached_ToListAsync            | 13.00 μs | 0.240 μs | 0.013 μs | 0.1373 |      - |    2408 B |
| DapperAsync                           | 15.46 μs | 2.172 μs | 0.119 μs | 0.0916 |      - |    1896 B |
| Dapper_AsyncStream                    | 15.85 μs | 4.945 μs | 0.271 μs | 0.0916 |      - |    1848 B |
| Linq2Db_Compiled_ToList               | 16.18 μs | 2.484 μs | 0.136 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 16.30 μs | 5.219 μs | 0.286 μs | 0.1221 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 16.90 μs | 6.297 μs | 0.345 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 37.28 μs | 6.546 μs | 0.359 μs | 0.5493 | 0.2441 |    9776 B |
