```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.68GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   858.7 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   885.7 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   933.1 μs |  6.8359 |  0.9766 |  114.46 KB |
| Dapper_Async                      |            | 1,083.8 μs |  9.7656 |       - |  179.23 KB |
| Dapper_AsyncStream                |            | 1,155.7 μs | 11.7188 |       - |  202.51 KB |
| Linq2Db_Compiled_ToList           |            | 1,189.5 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,363.7 μs | 35.1563 |       - |  580.27 KB |
| Linq2Db_ToListAsync               |            | 1,621.1 μs | 33.2031 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,711.6 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,328.8 μs | 42.9688 | 19.5313 |  745.41 KB |
| EFCore_ToListAsync                |            | 3,875.2 μs | 82.0313 | 39.0625 | 1384.24 KB |
| EFCore_AsyncStream                |            | 3,925.1 μs | 82.0313 | 39.0625 | 1371.21 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,197.9 μs | 21.4844 |       - |  359.95 KB |
