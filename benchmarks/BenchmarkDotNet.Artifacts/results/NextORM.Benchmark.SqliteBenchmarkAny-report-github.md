```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.08GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error        | StdDev      | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-------------:|------------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   961.5 μs |    225.37 μs |    12.35 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,249.9 μs |     71.68 μs |     3.93 μs |  9.7656 |       - |  175.81 KB |
| Dapper           |            | 1,415.8 μs |    103.56 μs |     5.68 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,556.3 μs |    140.09 μs |     7.68 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 2,581.6 μs |    411.54 μs |    22.56 μs | 23.4375 |       - |  400.02 KB |
| EFCore_Compiled  |            | 3,755.6 μs |    670.86 μs |    36.77 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 7,349.2 μs | 31,286.38 μs | 1,714.91 μs | 62.5000 | 31.2500 | 1163.44 KB |
