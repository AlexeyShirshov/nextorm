```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error       | StdDev   | Gen0   | Gen1   | Allocated  |
|----------------- |----------- |-----------:|------------:|---------:|-------:|-------:|-----------:|
| Nextorm_Prepared |            |   363.2 μs |    86.86 μs |  4.76 μs | 0.9766 |      - |   84.38 KB |
| Nextorm_Cached   | acceptance |   475.4 μs |    36.82 μs |  2.02 μs | 1.9531 |      - |  175.81 KB |
| Dapper           |            |   556.7 μs |    40.06 μs |  2.20 μs | 0.9766 |      - |  138.29 KB |
| Linq2Db_Compiled |            |   622.1 μs |   124.43 μs |  6.82 μs | 1.9531 |      - |  232.82 KB |
| Linq2Db          |            |   884.5 μs |   465.60 μs | 25.52 μs | 3.9063 |      - |  400.01 KB |
| EFCore_Compiled  |            | 2,059.0 μs | 1,489.87 μs | 81.67 μs | 7.8125 | 5.8594 |  763.29 KB |
| EFCore           |            | 2,459.2 μs |   532.11 μs | 29.17 μs | 7.8125 |      - | 1163.34 KB |
