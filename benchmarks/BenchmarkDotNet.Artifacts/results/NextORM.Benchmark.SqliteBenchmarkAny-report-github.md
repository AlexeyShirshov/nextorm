```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.35GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error      | StdDev    | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-----------:|----------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   739.8 μs |   576.4 μs |  31.60 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance |   818.7 μs |   220.8 μs |  12.11 μs | 10.7422 |       - |  175.81 KB |
| Dapper           |            |   880.9 μs |   251.7 μs |  13.80 μs |  7.8125 |       - |  138.28 KB |
| Linq2Db_Compiled |            |   933.3 μs |   171.0 μs |   9.38 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,116.4 μs |   172.9 μs |   9.48 μs | 23.4375 |       - |     400 KB |
| EFCore_Compiled  |            | 2,059.8 μs | 2,159.9 μs | 118.39 μs | 42.9688 | 19.5313 |  763.28 KB |
| EFCore           |            | 2,305.7 μs | 1,162.5 μs |  63.72 μs | 70.3125 | 31.2500 | 1163.33 KB |
