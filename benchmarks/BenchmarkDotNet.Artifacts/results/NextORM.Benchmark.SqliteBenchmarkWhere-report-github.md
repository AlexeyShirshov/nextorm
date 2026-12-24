```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.31GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   704.1 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   717.0 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   737.5 μs |  6.8359 |  0.9766 |  114.71 KB |
| Dapper_Async                      |            |   882.2 μs | 10.7422 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   893.5 μs | 11.7188 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   945.7 μs | 14.6484 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,100.2 μs | 35.1563 |       - |  582.62 KB |
| Linq2Db_ToListAsync               |            | 1,162.4 μs | 33.2031 |       - |  548.05 KB |
| Linq2Db_AsyncStream               |            | 1,229.8 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 1,915.2 μs | 44.9219 | 21.4844 |  745.39 KB |
| EFCore_ToListAsync                |            | 2,476.9 μs | 82.0313 | 39.0625 | 1384.22 KB |
| EFCore_AsyncStream                |            | 2,523.0 μs | 82.0313 | 39.0625 | 1371.21 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   949.4 μs | 21.4844 |       - |  362.29 KB |
