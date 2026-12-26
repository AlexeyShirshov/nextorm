```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.02GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean      | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |----------:|---------:|---------:|---------:|----------:|
| Nextorm_Prepared_AsyncStream |  9.040 ms | 125.0000 |        - |        - |   2.14 MB |
| Nextorm_Cached_ToListAsync   |  9.117 ms | 125.0000 |  62.5000 |        - |   2.21 MB |
| Nextorm_Prepared_ToListAsync |  9.136 ms | 125.0000 |  62.5000 |        - |   2.21 MB |
| Nextorm_Cached_AsyncStream   |  9.549 ms | 125.0000 |        - |        - |   2.14 MB |
| AdoTupleToList               |  9.793 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Dapper_AsyncStream           | 10.038 ms | 156.2500 |        - |        - |   2.59 MB |
| Linq2Db_AsyncStream          | 10.232 ms | 125.0000 |        - |        - |   2.14 MB |
| EFCore_Compiled_AsyncStream  | 10.541 ms | 265.6250 |        - |        - |   4.28 MB |
| EFCore_AsyncStream           | 10.678 ms | 265.6250 |        - |        - |   4.28 MB |
| AdoWithDelegate              | 11.496 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Linq2Db_Compiled_ToList      | 12.008 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| Dapper_Async                 | 12.299 ms | 187.5000 | 171.8750 |  62.5000 |   2.85 MB |
| Linq2Db_ToListAsync          | 12.545 ms | 187.5000 | 171.8750 |  46.8750 |   2.39 MB |
| EFCore_ToListAsync           | 13.876 ms | 281.2500 | 187.5000 |  62.5000 |   4.53 MB |
