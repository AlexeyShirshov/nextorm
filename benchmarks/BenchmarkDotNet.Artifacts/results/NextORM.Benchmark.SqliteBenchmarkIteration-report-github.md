```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.19GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  8.425 μs | 0.3975 μs | 0.0218 μs | 0.0458 |      - |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  8.522 μs | 5.9710 μs | 0.3273 μs | 0.0458 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  8.555 μs | 1.0026 μs | 0.0550 μs | 0.0610 |      - |    1056 B |
| Nextorm_Cached_ToListAsync            |  9.497 μs | 0.0716 μs | 0.0039 μs | 0.1373 |      - |    2408 B |
| Nextorm_CachedManualSql_ToListAsync   |  9.499 μs | 1.1003 μs | 0.0603 μs | 0.1373 |      - |    2416 B |
| Dapper_AsyncStream                    | 10.776 μs | 1.6229 μs | 0.0890 μs | 0.1068 |      - |    1848 B |
| DapperAsync                           | 10.978 μs | 8.0043 μs | 0.4387 μs | 0.1068 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 11.034 μs | 1.2159 μs | 0.0666 μs | 0.1221 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 11.174 μs | 1.4883 μs | 0.0816 μs | 0.1373 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 11.219 μs | 3.5121 μs | 0.1925 μs | 0.1526 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 22.047 μs | 1.1301 μs | 0.0619 μs | 0.5798 | 0.2747 |    9776 B |
