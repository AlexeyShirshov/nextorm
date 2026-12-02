```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.22GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error       | StdDev      | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|------------:|------------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   952.4 μs |    129.4 μs |     7.09 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,241.1 μs |    364.8 μs |    20.00 μs |  9.7656 |       - |  175.03 KB |
| Dapper           |            | 1,382.5 μs |    147.1 μs |     8.06 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,533.5 μs |    722.9 μs |    39.62 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 2,623.3 μs |    332.3 μs |    18.22 μs | 23.4375 |       - |  400.02 KB |
| EFCore_Compiled  |            | 3,667.5 μs |    559.0 μs |    30.64 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 7,308.1 μs | 31,444.2 μs | 1,723.57 μs | 62.5000 | 31.2500 | 1163.44 KB |
