```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.01GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   447.4 μs |  0.9766 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   454.3 μs |  0.9766 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   490.9 μs |  0.9766 |       - |  114.39 KB |
| Dapper_Async                      |            |   738.0 μs |  1.9531 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   741.9 μs |  1.9531 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   779.3 μs |  2.9297 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            |   952.2 μs |  5.8594 |       - |  577.14 KB |
| Linq2Db_ToListAsync               |            | 1,212.6 μs |  5.8594 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,292.9 μs |  5.8594 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,429.9 μs |  7.8125 |  3.9063 |  745.41 KB |
| EFCore_AsyncStream                |            | 3,681.3 μs | 15.6250 | 11.7188 | 1371.21 KB |
| EFCore_ToListAsync                |            | 3,793.8 μs | 15.6250 |  7.8125 | 1384.26 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   823.1 μs |  3.9063 |       - |  359.17 KB |
