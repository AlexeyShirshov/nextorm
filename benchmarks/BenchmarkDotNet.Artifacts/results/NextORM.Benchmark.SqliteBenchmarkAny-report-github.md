```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 3.41GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error       | StdDev   | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|------------:|---------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   530.5 μs |   114.70 μs |  6.29 μs |  2.9297 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance |   785.8 μs |    88.33 μs |  4.84 μs |  6.8359 |       - |  175.81 KB |
| Dapper           |            |   970.8 μs |   144.27 μs |  7.91 μs |  4.8828 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,051.8 μs |    57.89 μs |  3.17 μs |  7.8125 |       - |  232.82 KB |
| Linq2Db          |            | 1,744.8 μs |   285.59 μs | 15.65 μs | 15.6250 |       - |  400.01 KB |
| EFCore_Compiled  |            | 3,178.7 μs |   215.38 μs | 11.81 μs | 27.3438 | 11.7188 |   763.3 KB |
| EFCore           |            | 4,407.6 μs | 1,761.42 μs | 96.55 μs | 46.8750 | 15.6250 | 1163.37 KB |
