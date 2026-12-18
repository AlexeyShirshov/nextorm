```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 3.39GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  6.744 μs | 1.3030 μs | 0.0714 μs | 0.0381 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  6.804 μs | 1.1670 μs | 0.0640 μs | 0.0381 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  6.839 μs | 1.8682 μs | 0.1024 μs | 0.0381 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  8.926 μs | 0.8788 μs | 0.0482 μs | 0.0916 |      - |    2416 B |
| Nextorm_Cached_ToListAsync            |  8.992 μs | 0.4701 μs | 0.0258 μs | 0.0916 |      - |    2408 B |
| Dapper_AsyncStream                    | 11.463 μs | 0.2534 μs | 0.0139 μs | 0.0610 |      - |    1848 B |
| DapperAsync                           | 11.572 μs | 2.9771 μs | 0.1632 μs | 0.0610 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 12.008 μs | 0.4164 μs | 0.0228 μs | 0.0763 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 12.365 μs | 4.3405 μs | 0.2379 μs | 0.0916 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 12.501 μs | 0.3530 μs | 0.0193 μs | 0.1068 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 32.568 μs | 6.5864 μs | 0.3610 μs | 0.3662 | 0.1831 |    9776 B |
