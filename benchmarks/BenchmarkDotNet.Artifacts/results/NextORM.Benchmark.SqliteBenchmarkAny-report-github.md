```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.25GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error      | StdDev   | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-----------:|---------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   737.5 μs |   208.2 μs | 11.41 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance |   859.6 μs |   158.8 μs |  8.70 μs | 10.7422 |       - |   175.8 KB |
| Dapper           |            |   919.7 μs |   190.1 μs | 10.42 μs |  7.8125 |       - |  138.28 KB |
| Linq2Db_Compiled |            |   971.7 μs |   288.5 μs | 15.82 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,150.9 μs |   117.4 μs |  6.44 μs | 23.4375 |       - |  400.01 KB |
| EFCore_Compiled  |            | 1,908.2 μs |   917.3 μs | 50.28 μs | 44.9219 | 21.4844 |  763.29 KB |
| EFCore           |            | 2,331.4 μs | 1,328.3 μs | 72.81 μs | 70.3125 | 31.2500 | 1163.34 KB |
