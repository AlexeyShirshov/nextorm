```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error        | StdDev    | Gen0   | Gen1   | Allocated  |
|----------------- |----------- |-----------:|-------------:|----------:|-------:|-------:|-----------:|
| Nextorm_Prepared |            |   471.8 μs |     16.49 μs |   0.90 μs | 0.9766 |      - |   84.38 KB |
| Nextorm_Cached   | acceptance |   667.8 μs |     70.65 μs |   3.87 μs | 1.9531 |      - |  175.81 KB |
| Dapper           |            |   799.4 μs |     38.18 μs |   2.09 μs | 0.9766 |      - |  138.29 KB |
| Linq2Db_Compiled |            |   874.9 μs |     71.81 μs |   3.94 μs | 1.9531 |      - |  232.82 KB |
| Linq2Db          |            | 1,239.1 μs |    156.09 μs |   8.56 μs | 3.9063 |      - |  400.01 KB |
| EFCore_Compiled  |            | 2,705.8 μs |    287.11 μs |  15.74 μs | 7.8125 | 3.9063 |   763.3 KB |
| EFCore           |            | 3,519.1 μs | 10,955.62 μs | 600.51 μs |      - |      - | 1163.37 KB |
