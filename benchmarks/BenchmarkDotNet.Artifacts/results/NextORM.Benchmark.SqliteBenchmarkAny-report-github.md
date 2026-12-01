```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.06GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error     | StdDev   | Gen0   | Gen1   | Allocated  |
|----------------- |----------- |-----------:|----------:|---------:|-------:|-------:|-----------:|
| Nextorm_Prepared |            |   455.5 μs |   1.22 μs |  0.07 μs | 0.9766 |      - |   84.38 KB |
| Nextorm_Cached   | acceptance |   646.5 μs |  20.82 μs |  1.14 μs | 1.9531 |      - |  175.03 KB |
| Dapper           |            |   792.0 μs |  53.27 μs |  2.92 μs | 0.9766 |      - |  138.29 KB |
| Linq2Db_Compiled |            |   873.5 μs | 110.58 μs |  6.06 μs | 1.9531 |      - |  232.82 KB |
| Linq2Db          |            | 1,240.3 μs |  54.92 μs |  3.01 μs | 3.9063 |      - |  400.01 KB |
| EFCore_Compiled  |            | 2,687.5 μs | 109.99 μs |  6.03 μs | 7.8125 | 3.9063 |   763.3 KB |
| EFCore           |            | 3,423.7 μs | 486.97 μs | 26.69 μs | 7.8125 |      - | 1163.34 KB |
