```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error     | StdDev   | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|----------:|---------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   903.7 μs | 119.86 μs |  6.57 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,089.8 μs | 299.55 μs | 16.42 μs |  9.7656 |       - |  175.81 KB |
| Dapper           |            | 1,145.8 μs | 630.81 μs | 34.58 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,248.8 μs |  25.97 μs |  1.42 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,598.7 μs | 149.73 μs |  8.21 μs | 23.4375 |       - |  400.01 KB |
| EFCore_Compiled  |            | 2,498.3 μs | 460.96 μs | 25.27 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 3,490.5 μs | 969.32 μs | 53.13 μs | 62.5000 | 31.2500 | 1163.37 KB |
