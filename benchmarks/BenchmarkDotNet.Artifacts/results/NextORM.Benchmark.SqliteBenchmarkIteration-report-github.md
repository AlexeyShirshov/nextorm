```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|----------:|
| Nextorm_Prepared_ToListAsync          |  6.409 μs | 1.8667 μs | 0.1023 μs | 0.0076 |     968 B |
| Nextorm_PreparedManualSql_ToListAsync |  6.422 μs | 0.5179 μs | 0.0284 μs | 0.0076 |     968 B |
| Nextorm_Prepared_AsyncStream          |  6.433 μs | 0.3178 μs | 0.0174 μs | 0.0076 |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  7.930 μs | 1.0246 μs | 0.0562 μs | 0.0153 |    2416 B |
| Nextorm_Cached_ToListAsync            |  8.087 μs | 2.9000 μs | 0.1590 μs | 0.0153 |    2408 B |
| DapperAsync                           |  9.958 μs | 0.1904 μs | 0.0104 μs | 0.0153 |    1896 B |
| Dapper_AsyncStream                    | 10.151 μs | 2.2524 μs | 0.1235 μs | 0.0153 |    1848 B |
| Linq2Db_Compiled_ToList               | 10.402 μs | 0.7188 μs | 0.0394 μs | 0.0153 |    2080 B |
| Linq2Db_AsyncStream                   | 10.663 μs | 0.5467 μs | 0.0300 μs | 0.0153 |    2456 B |
| Linq2Db_ToListAsync                   | 10.796 μs | 2.1421 μs | 0.1174 μs | 0.0305 |    2768 B |
| EFCore_Compiled_ToListAsync           | 29.450 μs | 3.6732 μs | 0.2013 μs | 0.0610 |    9776 B |
