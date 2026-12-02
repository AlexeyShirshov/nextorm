```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error       | StdDev   | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|------------:|---------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   882.4 μs |    11.09 μs |  0.61 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,076.7 μs |   315.83 μs | 17.31 μs |  9.7656 |       - |  175.03 KB |
| Dapper           |            | 1,182.3 μs |   363.31 μs | 19.91 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,258.0 μs |    57.15 μs |  3.13 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,574.1 μs |    74.86 μs |  4.10 μs | 23.4375 |       - |  400.01 KB |
| EFCore_Compiled  |            | 2,420.5 μs |   166.52 μs |  9.13 μs | 42.9688 | 19.5313 |  763.29 KB |
| EFCore           |            | 3,375.4 μs | 1,440.08 μs | 78.94 μs | 62.5000 | 31.2500 | 1163.37 KB |
