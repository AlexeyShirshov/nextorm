```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.75GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean      | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |----------:|---------:|---------:|---------:|----------:|
| Nextorm_Cached_ToListAsync   |  9.372 ms | 125.0000 |  62.5000 |        - |   2.21 MB |
| Nextorm_Prepared_AsyncStream |  9.395 ms | 125.0000 |        - |        - |   2.14 MB |
| Nextorm_Prepared_ToListAsync |  9.507 ms | 125.0000 |  62.5000 |        - |   2.21 MB |
| Nextorm_Cached_AsyncStream   |  9.752 ms | 125.0000 |        - |        - |   2.14 MB |
| AdoTupleToList               |  9.941 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Dapper_AsyncStream           | 10.013 ms | 156.2500 |        - |        - |   2.59 MB |
| Linq2Db_AsyncStream          | 10.619 ms | 125.0000 |        - |        - |   2.14 MB |
| EFCore_AsyncStream           | 10.917 ms | 265.6250 |        - |        - |   4.28 MB |
| EFCore_Compiled_AsyncStream  | 11.357 ms | 265.6250 |        - |        - |   4.28 MB |
| AdoWithDelegate              | 11.814 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Dapper_Async                 | 12.348 ms | 187.5000 | 171.8750 |  62.5000 |   2.85 MB |
| Linq2Db_Compiled_ToList      | 12.353 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Linq2Db_ToListAsync          | 12.894 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| EFCore_ToListAsync           | 14.474 ms | 281.2500 | 187.5000 |  62.5000 |   4.53 MB |
