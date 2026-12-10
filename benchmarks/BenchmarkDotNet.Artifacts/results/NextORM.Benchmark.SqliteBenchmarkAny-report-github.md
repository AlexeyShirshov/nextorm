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
| Nextorm_Prepared |            |   891.0 μs | 139.09 μs |  7.62 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,033.9 μs | 468.68 μs | 25.69 μs |  9.7656 |       - |  175.81 KB |
| Dapper           |            | 1,173.4 μs |  61.88 μs |  3.39 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,257.8 μs | 321.36 μs | 17.61 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 1,606.1 μs | 228.25 μs | 12.51 μs | 23.4375 |       - |  400.01 KB |
| EFCore_Compiled  |            | 2,492.7 μs | 631.52 μs | 34.62 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 3,459.4 μs | 711.31 μs | 38.99 μs | 62.5000 | 31.2500 | 1163.37 KB |
