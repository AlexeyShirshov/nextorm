```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_AsyncStream      |            |   855.3 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_Prepared_ToListAsync      |            |   887.9 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   934.6 μs |  6.8359 |  0.9766 |   114.4 KB |
| Dapper_Async                      |            | 1,156.8 μs |  9.7656 |       - |  179.23 KB |
| Dapper_AsyncStream                |            | 1,200.7 μs | 11.7188 |       - |  202.51 KB |
| Linq2Db_Compiled_ToList           |            | 1,222.9 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,365.6 μs | 35.1563 |       - |  579.49 KB |
| Linq2Db_ToListAsync               |            | 1,654.5 μs | 33.2031 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,719.8 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,325.4 μs | 42.9688 | 19.5313 |  745.41 KB |
| EFCore_ToListAsync                |            | 3,931.7 μs | 78.1250 | 39.0625 |  1399.1 KB |
| EFCore_AsyncStream                |            | 3,946.1 μs | 78.1250 | 39.0625 | 1386.08 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,198.2 μs | 21.4844 |       - |  359.17 KB |
