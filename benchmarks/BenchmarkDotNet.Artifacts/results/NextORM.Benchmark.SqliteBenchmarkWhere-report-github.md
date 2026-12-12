```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.59GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   328.5 μs |  0.9766 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   365.0 μs |  0.9766 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   393.0 μs |  0.9766 |  0.4883 |  114.54 KB |
| Dapper_Async                      |            |   579.1 μs |  1.9531 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   597.6 μs |  1.9531 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   608.1 μs |  2.9297 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            |   763.8 μs |  3.9063 |       - |   583.4 KB |
| Linq2Db_ToListAsync               |            |   896.3 μs |  5.8594 |       - |  548.05 KB |
| Linq2Db_AsyncStream               |            | 1,046.0 μs |  5.8594 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,020.3 μs |  7.8125 |  3.9063 |  745.41 KB |
| EFCore_AsyncStream                |            | 3,006.5 μs | 15.6250 | 11.7188 | 1371.21 KB |
| EFCore_ToListAsync                |            | 3,176.1 μs | 15.6250 | 11.7188 | 1384.24 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   653.5 μs |  3.9063 |       - |  360.73 KB |
