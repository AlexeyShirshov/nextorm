```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.22GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   720.7 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   731.6 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   756.2 μs |  6.8359 |  0.9766 |  114.56 KB |
| Dapper_AsyncStream                |            |   898.0 μs | 11.7188 |       - |   202.5 KB |
| Dapper_Async                      |            |   927.2 μs | 10.7422 |       - |  179.22 KB |
| Linq2Db_Compiled_ToList           |            |   935.5 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,048.1 μs | 35.1563 |       - |  580.27 KB |
| Linq2Db_ToListAsync               |            | 1,208.6 μs | 33.2031 |       - |  548.05 KB |
| Linq2Db_AsyncStream               |            | 1,234.6 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 1,894.6 μs | 44.9219 | 21.4844 |  745.39 KB |
| EFCore_ToListAsync                |            | 2,544.0 μs | 82.0313 | 39.0625 | 1384.23 KB |
| EFCore_AsyncStream                |            | 2,581.1 μs | 82.0313 | 39.0625 | 1371.21 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   935.7 μs | 21.4844 |       - |  362.29 KB |
