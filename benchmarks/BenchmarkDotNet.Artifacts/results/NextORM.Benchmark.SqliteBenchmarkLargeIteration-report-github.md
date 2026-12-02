```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.68GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean      | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |----------:|---------:|---------:|---------:|----------:|
| Nextorm_Cached_ToListAsync   |  7.505 ms | 132.8125 |  78.1250 |        - |   2.21 MB |
| Nextorm_Prepared_ToListAsync |  7.561 ms | 132.8125 |  78.1250 |        - |   2.21 MB |
| Nextorm_Prepared_AsyncStream |  7.602 ms | 132.8125 |        - |        - |   2.14 MB |
| Nextorm_Cached_AsyncStream   |  7.858 ms | 132.8125 |        - |        - |   2.14 MB |
| AdoTupleToList               |  8.197 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Dapper_AsyncStream           |  8.289 ms | 156.2500 |        - |        - |   2.59 MB |
| Linq2Db_AsyncStream          |  8.345 ms | 125.0000 |        - |        - |   2.14 MB |
| EFCore_Compiled_AsyncStream  |  8.707 ms | 265.6250 |        - |        - |   4.28 MB |
| EFCore_AsyncStream           |  8.831 ms | 265.6250 |        - |        - |   4.28 MB |
| AdoWithDelegate              |  9.727 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Linq2Db_Compiled_ToList      | 10.368 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Dapper_Async                 | 10.427 ms | 187.5000 | 171.8750 |  62.5000 |   2.85 MB |
| Linq2Db_ToListAsync          | 11.262 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| EFCore_ToListAsync           | 12.201 ms | 296.8750 | 203.1250 |  62.5000 |   4.53 MB |
