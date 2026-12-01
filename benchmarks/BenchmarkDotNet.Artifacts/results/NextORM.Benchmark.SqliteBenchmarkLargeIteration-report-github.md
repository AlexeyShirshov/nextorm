```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean     | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |---------:|---------:|---------:|---------:|----------:|
| Nextorm_Prepared_ToListAsync | 10.24 ms |  15.6250 |        - |        - |   2.21 MB |
| Nextorm_Cached_ToListAsync   | 10.26 ms |  15.6250 |        - |        - |   2.21 MB |
| Nextorm_Prepared_AsyncStream | 10.35 ms |  15.6250 |        - |        - |   2.14 MB |
| Nextorm_Cached_AsyncStream   | 10.45 ms |  15.6250 |        - |        - |   2.14 MB |
| AdoWithDelegate              | 10.69 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| Dapper_AsyncStream           | 10.99 ms |  31.2500 |        - |        - |   2.59 MB |
| AdoTupleToList               | 11.05 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Linq2Db_AsyncStream          | 11.27 ms |  15.6250 |        - |        - |   2.14 MB |
| Dapper_Async                 | 11.38 ms |  31.2500 |  31.2500 |  31.2500 |   2.84 MB |
| EFCore_AsyncStream           | 11.50 ms |  46.8750 |        - |        - |   4.28 MB |
| Linq2Db_Compiled_ToList      | 11.57 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| EFCore_Compiled_AsyncStream  | 11.62 ms |  46.8750 |        - |        - |   4.28 MB |
| Linq2Db_ToListAsync          | 11.78 ms |  31.2500 |  31.2500 |  31.2500 |   2.39 MB |
| EFCore_ToListAsync           | 14.04 ms |  62.5000 |  31.2500 |  31.2500 |   4.53 MB |
