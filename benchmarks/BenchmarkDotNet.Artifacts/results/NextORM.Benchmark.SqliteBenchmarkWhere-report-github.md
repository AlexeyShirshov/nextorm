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
| Nextorm_Prepared_ToListAsync      |            |   889.5 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   896.6 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   934.7 μs |  5.8594 |  1.9531 |  114.98 KB |
| Dapper_Async                      |            | 1,153.4 μs |  9.7656 |       - |  179.23 KB |
| Dapper_AsyncStream                |            | 1,164.4 μs | 11.7188 |       - |  202.51 KB |
| Linq2Db_Compiled_ToList           |            | 1,185.1 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,328.6 μs | 37.1094 |       - |  634.96 KB |
| Linq2Db_ToListAsync               |            | 1,603.0 μs | 33.2031 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,691.0 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,335.0 μs | 42.9688 | 19.5313 |  745.41 KB |
| EFCore_ToListAsync                |            | 3,966.9 μs | 78.1250 | 39.0625 | 1384.25 KB |
| EFCore_AsyncStream                |            | 3,966.9 μs | 78.1250 | 39.0625 | 1371.22 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,145.8 μs | 21.4844 |       - |  359.95 KB |
