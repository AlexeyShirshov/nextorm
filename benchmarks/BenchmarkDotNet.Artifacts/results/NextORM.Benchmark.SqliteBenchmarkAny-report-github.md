```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.75GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error     | StdDev   | Gen0   | Gen1   | Allocated  |
|----------------- |----------- |-----------:|----------:|---------:|-------:|-------:|-----------:|
| Nextorm_Prepared |            |   339.6 μs |  86.53 μs |  4.74 μs | 0.9766 |      - |   84.38 KB |
| Nextorm_Cached   | acceptance |   478.5 μs |  11.29 μs |  0.62 μs | 1.9531 |      - |  175.81 KB |
| Dapper           |            |   582.8 μs |  40.27 μs |  2.21 μs | 0.9766 |      - |  138.29 KB |
| Linq2Db_Compiled |            |   649.6 μs |  75.33 μs |  4.13 μs | 1.9531 |      - |  232.82 KB |
| Linq2Db          |            |   918.1 μs |  31.54 μs |  1.73 μs | 4.8828 |      - |     400 KB |
| EFCore_Compiled  |            | 2,047.4 μs | 474.86 μs | 26.03 μs | 7.8125 | 3.9063 |   763.3 KB |
| EFCore           |            | 2,560.1 μs | 422.95 μs | 23.18 μs | 7.8125 |      - | 1163.34 KB |
