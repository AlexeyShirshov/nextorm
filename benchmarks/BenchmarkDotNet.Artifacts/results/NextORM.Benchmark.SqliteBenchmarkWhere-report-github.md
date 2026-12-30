```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   458.9 μs |  0.9766 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   470.3 μs |  0.9766 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   525.9 μs |  0.9766 |       - |  114.86 KB |
| Dapper_Async                      |            |   768.1 μs |  1.9531 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   768.8 μs |  1.9531 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   824.3 μs |  2.9297 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,028.9 μs |  3.9063 |       - |  596.68 KB |
| Linq2Db_ToListAsync               |            | 1,301.0 μs |  5.8594 |       - |  558.99 KB |
| Linq2Db_AsyncStream               |            | 1,362.0 μs |  5.8594 |       - |  557.04 KB |
| EFCore_Compiled_AsyncStream       |            | 2,602.7 μs |  7.8125 |  3.9063 |  745.41 KB |
| EFCore_ToListAsync                |            | 3,927.0 μs | 15.6250 |  7.8125 | 1398.32 KB |
| EFCore_AsyncStream                |            | 3,950.0 μs | 15.6250 | 11.7188 | 1385.28 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance |   858.7 μs |  3.9063 |       - |  376.36 KB |
