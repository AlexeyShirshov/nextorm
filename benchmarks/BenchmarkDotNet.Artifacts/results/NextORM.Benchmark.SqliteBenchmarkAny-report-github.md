```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.07GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error     | StdDev   | Gen0   | Gen1   | Allocated  |
|----------------- |----------- |-----------:|----------:|---------:|-------:|-------:|-----------:|
| Nextorm_Prepared |            |   344.4 μs |  46.16 μs |  2.53 μs | 0.9766 |      - |   84.38 KB |
| Nextorm_Cached   | acceptance |   485.0 μs |  28.69 μs |  1.57 μs | 1.9531 |      - |  175.03 KB |
| Dapper           |            |   580.1 μs |  20.46 μs |  1.12 μs | 0.9766 |      - |  138.29 KB |
| Linq2Db_Compiled |            |   636.3 μs |  17.59 μs |  0.96 μs | 1.9531 |      - |  232.82 KB |
| Linq2Db          |            |   925.7 μs |  17.44 μs |  0.96 μs | 4.8828 |      - |     400 KB |
| EFCore_Compiled  |            | 2,013.2 μs | 341.48 μs | 18.72 μs | 7.8125 | 3.9063 |   763.3 KB |
| EFCore           |            | 2,510.3 μs | 420.58 μs | 23.05 μs | 7.8125 |      - | 1163.34 KB |
