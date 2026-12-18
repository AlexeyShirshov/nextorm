```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.77GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   492.7 μs |  3.9063 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   527.2 μs |  3.9063 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            |   550.6 μs |  3.9063 |       - |  114.56 KB |
| Dapper_Async                      |            |   922.9 μs |  6.8359 |       - |  179.22 KB |
| Dapper_AsyncStream                |            |   925.2 μs |  7.8125 |       - |   202.5 KB |
| Linq2Db_Compiled_ToList           |            |   969.5 μs |  9.7656 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,420.0 μs | 23.4375 |       - |  582.61 KB |
| Linq2Db_ToListAsync               |            | 1,738.5 μs | 21.4844 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 1,884.5 μs | 21.4844 |       - |   546.1 KB |
| EFCore_Compiled_AsyncStream       |            | 2,955.5 μs | 27.3438 | 11.7188 |  745.41 KB |
| EFCore_AsyncStream                |            | 4,911.8 μs | 54.6875 | 23.4375 | 1371.23 KB |
| EFCore_ToListAsync                |            | 4,956.3 μs | 54.6875 | 23.4375 | 1384.26 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,041.9 μs | 13.6719 |       - |   362.3 KB |
