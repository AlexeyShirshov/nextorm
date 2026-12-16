```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error     | StdDev   | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|----------:|---------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   890.2 μs |  30.48 μs |  1.67 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,083.2 μs |   7.67 μs |  0.42 μs |  9.7656 |       - |  175.81 KB |
| Dapper           |            | 1,173.6 μs |  44.07 μs |  2.42 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,242.7 μs |  19.76 μs |  1.08 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,586.7 μs | 163.86 μs |  8.98 μs | 23.4375 |       - |  400.01 KB |
| EFCore_Compiled  |            | 2,424.5 μs | 300.11 μs | 16.45 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 3,298.3 μs | 762.16 μs | 41.78 μs | 62.5000 | 31.2500 | 1163.37 KB |
