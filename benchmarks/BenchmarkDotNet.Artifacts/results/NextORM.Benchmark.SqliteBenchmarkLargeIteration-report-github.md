```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean      | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |----------:|---------:|---------:|---------:|----------:|
| Nextorm_Prepared_ToListAsync |  7.384 ms |  23.4375 |   7.8125 |        - |   2.21 MB |
| Nextorm_Prepared_AsyncStream |  7.427 ms |        - |        - |        - |   2.14 MB |
| Nextorm_Cached_ToListAsync   |  7.693 ms |  23.4375 |   7.8125 |        - |   2.21 MB |
| Nextorm_Cached_AsyncStream   |  7.757 ms |  15.6250 |        - |        - |   2.14 MB |
| AdoWithDelegate              |  7.850 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| Dapper_AsyncStream           |  8.081 ms |  31.2500 |        - |        - |   2.59 MB |
| AdoTupleToList               |  8.180 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Linq2Db_AsyncStream          |  8.308 ms |  15.6250 |        - |        - |   2.14 MB |
| Linq2Db_Compiled_ToList      |  8.353 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| Dapper_Async                 |  8.645 ms |  31.2500 |  31.2500 |  31.2500 |   2.84 MB |
| Linq2Db_ToListAsync          |  8.778 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| EFCore_AsyncStream           |  8.836 ms |  46.8750 |        - |        - |   4.28 MB |
| EFCore_Compiled_AsyncStream  |  9.312 ms |  46.8750 |        - |        - |   4.28 MB |
| EFCore_ToListAsync           | 11.024 ms |  62.5000 |  46.8750 |  31.2500 |   4.53 MB |
