```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.80GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean      | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |----------:|---------:|---------:|---------:|----------:|
| Nextorm_Prepared_AsyncStream |  7.568 ms |  15.6250 |        - |        - |   2.14 MB |
| Nextorm_Prepared_ToListAsync |  7.760 ms |  15.6250 |        - |        - |   2.21 MB |
| Nextorm_Cached_ToListAsync   |  7.909 ms |  15.6250 |        - |        - |   2.21 MB |
| Nextorm_Cached_AsyncStream   |  8.235 ms |  15.6250 |        - |        - |   2.14 MB |
| AdoWithDelegate              |  8.246 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| Dapper_AsyncStream           |  8.433 ms |  31.2500 |        - |        - |   2.59 MB |
| AdoTupleToList               |  8.614 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Linq2Db_AsyncStream          |  8.697 ms |  15.6250 |        - |        - |   2.14 MB |
| EFCore_Compiled_AsyncStream  |  8.906 ms |  46.8750 |        - |        - |   4.28 MB |
| Dapper_Async                 |  9.065 ms |  31.2500 |  31.2500 |  31.2500 |   2.84 MB |
| Linq2Db_Compiled_ToList      |  9.197 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| Linq2Db_ToListAsync          |  9.206 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| EFCore_AsyncStream           |  9.457 ms |  46.8750 |        - |        - |   4.28 MB |
| EFCore_ToListAsync           | 11.386 ms |  62.5000 |  46.8750 |  31.2500 |   4.53 MB |
