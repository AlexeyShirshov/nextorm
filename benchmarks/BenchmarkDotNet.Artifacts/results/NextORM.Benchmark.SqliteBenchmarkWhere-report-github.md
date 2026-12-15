```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                            | Categories | Mean       | Gen0    | Gen1    | Allocated  |
|---------------------------------- |----------- |-----------:|--------:|--------:|-----------:|
| Nextorm_Prepared_ToListAsync      |            |   941.9 μs |  5.8594 |       - |  102.58 KB |
| Nextorm_Prepared_AsyncStream      |            |   947.2 μs |  6.8359 |       - |   118.2 KB |
| Nextorm_CachedForLoop_ToListAsync |            | 1,014.2 μs |  5.8594 |  1.9531 |   114.6 KB |
| Dapper_Async                      |            | 1,399.0 μs |  9.7656 |       - |  179.23 KB |
| Dapper_AsyncStream                |            | 1,421.8 μs | 11.7188 |       - |  202.51 KB |
| Linq2Db_Compiled_ToList           |            | 1,443.7 μs | 13.6719 |       - |  252.74 KB |
| Nextorm_Cached_AsyncStream        |            | 1,978.6 μs | 35.1563 |       - |  586.53 KB |
| Linq2Db_ToListAsync               |            | 2,641.7 μs | 31.2500 |       - |  548.06 KB |
| Linq2Db_AsyncStream               |            | 2,888.9 μs | 31.2500 |       - |  546.11 KB |
| EFCore_Compiled_AsyncStream       |            | 3,339.6 μs | 42.9688 | 19.5313 |  745.41 KB |
| EFCore_AsyncStream                |            | 7,283.8 μs | 78.1250 | 39.0625 | 1371.23 KB |
| EFCore_ToListAsync                |            | 7,319.4 μs | 62.5000 | 31.2500 | 1384.38 KB |
|                                   |            |            |         |         |            |
| Nextorm_Cached_ToListAsync        | acceptance | 1,542.4 μs | 21.4844 |       - |   362.3 KB |
