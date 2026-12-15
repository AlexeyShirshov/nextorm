```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   877.1 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   882.4 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   930.0 μs |  6.8359 |  0.9766 |   114.6 KB |
| Dapper_AsyncStream                |            | 1,141.3 μs | 11.7188 |       - |  202.51 KB |
| Dapper_Async                      |            | 1,148.2 μs |  9.7656 |       - |  179.23 KB |
| Linq2Db_Compiled_ToList           |            | 1,165.4 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,381.2 μs | 31.2500 |       - |  586.55 KB |
| Linq2Db_ToListAsync               |            | 1,586.8 μs | 33.2031 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,659.7 μs | 33.2031 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,251.8 μs | 42.9688 | 19.5313 |  745.41 KB |
| EFCore_AsyncStream                |            | 3,724.0 μs | 82.0313 | 39.0625 | 1371.21 KB |
| EFCore_ToListAsync                |            | 3,747.4 μs | 82.0313 | 39.0625 | 1384.23 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,193.5 μs | 21.4844 |       - |   362.3 KB |
