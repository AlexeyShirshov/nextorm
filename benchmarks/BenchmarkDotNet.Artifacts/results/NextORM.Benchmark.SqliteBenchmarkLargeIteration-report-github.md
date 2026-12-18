```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.79GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Runtime=.NET 11.0  Toolchain=InProcessEmitToolchain  
IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method                       | Mean     | Gen0     | Gen1     | Gen2     | Allocated |
|----------------------------- |---------:|---------:|---------:|---------:|----------:|
| Nextorm_Prepared_ToListAsync | 10.76 ms |  78.1250 |  62.5000 |        - |   2.21 MB |
| Nextorm_Cached_ToListAsync   | 10.83 ms |  78.1250 |  62.5000 |        - |   2.21 MB |
| Nextorm_Cached_AsyncStream   | 10.99 ms |  78.1250 |        - |        - |   2.14 MB |
| Nextorm_Prepared_AsyncStream | 11.31 ms |  78.1250 |        - |        - |   2.14 MB |
| AdoTupleToList               | 11.51 ms | 281.2500 | 281.2500 | 281.2500 |   2.68 MB |
| Dapper_AsyncStream           | 11.70 ms |  93.7500 |        - |        - |   2.59 MB |
| Linq2Db_AsyncStream          | 11.96 ms |  78.1250 |        - |        - |   2.14 MB |
| EFCore_Compiled_AsyncStream  | 12.08 ms | 171.8750 |        - |        - |   4.28 MB |
| EFCore_AsyncStream           | 12.27 ms | 171.8750 |        - |        - |   4.28 MB |
| AdoWithDelegate              | 13.14 ms | 125.0000 | 109.3750 |  31.2500 |   2.39 MB |
| Dapper_Async                 | 14.06 ms | 140.6250 | 125.0000 |  46.8750 |   2.85 MB |
| Linq2Db_Compiled_ToList      | 14.11 ms | 125.0000 | 109.3750 |  31.2500 |   2.39 MB |
| Linq2Db_ToListAsync          | 14.16 ms | 125.0000 | 109.3750 |  31.2500 |   2.39 MB |
| EFCore_ToListAsync           | 17.10 ms | 187.5000 | 156.2500 |  31.2500 |   4.53 MB |
