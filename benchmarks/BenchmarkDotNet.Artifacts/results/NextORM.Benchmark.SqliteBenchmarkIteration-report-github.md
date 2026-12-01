```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.01GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                | Mean      | Error     | StdDev    | Gen0   | Gen1   | Allocated |
|-------------------------------------- |----------:|----------:|----------:|-------:|-------:|----------:|
| Nextorm_PreparedManualSql_ToListAsync |  6.339 μs | 1.0382 μs | 0.0569 μs | 0.0076 |      - |     968 B |
| Nextorm_Prepared_ToListAsync          |  6.344 μs | 0.9795 μs | 0.0537 μs | 0.0076 |      - |     968 B |
| Nextorm_Prepared_AsyncStream          |  6.460 μs | 0.5720 μs | 0.0314 μs | 0.0076 |      - |    1056 B |
| Nextorm_CachedManualSql_ToListAsync   |  7.596 μs | 0.2745 μs | 0.0150 μs | 0.0229 |      - |    2352 B |
| Nextorm_Cached_ToListAsync            |  8.108 μs | 6.8638 μs | 0.3762 μs | 0.0153 |      - |    2344 B |
| Dapper_AsyncStream                    |  9.992 μs | 0.6064 μs | 0.0332 μs | 0.0153 |      - |    1848 B |
| DapperAsync                           | 10.003 μs | 2.0615 μs | 0.1130 μs | 0.0153 |      - |    1896 B |
| Linq2Db_Compiled_ToList               | 10.248 μs | 0.7244 μs | 0.0397 μs | 0.0153 |      - |    2080 B |
| Linq2Db_AsyncStream                   | 10.444 μs | 0.1212 μs | 0.0066 μs | 0.0153 |      - |    2456 B |
| Linq2Db_ToListAsync                   | 10.697 μs | 1.2142 μs | 0.0666 μs | 0.0305 |      - |    2768 B |
| EFCore_Compiled_ToListAsync           | 30.391 μs | 0.6983 μs | 0.0383 μs | 0.0916 | 0.0610 |    9776 B |
