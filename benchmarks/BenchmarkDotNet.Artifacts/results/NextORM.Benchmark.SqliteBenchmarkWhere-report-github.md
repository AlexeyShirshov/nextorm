```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   334.8 μs |  0.9766 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   337.6 μs |  0.9766 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   365.3 μs |  0.9766 |  0.4883 |  114.39 KB |
| Dapper_Async                      |            |   556.1 μs |  1.9531 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   563.2 μs |  1.9531 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   598.7 μs |  2.9297 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            |   760.0 μs |  3.9063 |       - |   579.5 KB |
| Linq2Db_ToListAsync               |            |   948.9 μs |  5.8594 |       - |  548.05 KB |
| Linq2Db_AsyncStream               |            |   994.4 μs |  5.8594 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 1,935.6 μs |  7.8125 |  5.8594 |   745.4 KB |
| EFCore_AsyncStream                |            | 3,030.7 μs | 15.6250 | 11.7188 | 1371.21 KB |
| EFCore_ToListAsync                |            | 3,053.2 μs | 15.6250 | 11.7188 | 1384.24 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   625.2 μs |  3.9063 |       - |  359.17 KB |
