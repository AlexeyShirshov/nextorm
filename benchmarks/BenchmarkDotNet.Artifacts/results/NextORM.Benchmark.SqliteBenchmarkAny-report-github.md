```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error        | StdDev      | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-------------:|------------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   964.2 μs |     76.30 μs |     4.18 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,238.9 μs |    219.90 μs |    12.05 μs |  9.7656 |       - |  175.03 KB |
| Dapper           |            | 1,450.4 μs |    261.47 μs |    14.33 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,604.5 μs |     70.68 μs |     3.87 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 2,550.2 μs |    463.02 μs |    25.38 μs | 23.4375 |       - |  400.02 KB |
| EFCore_Compiled  |            | 3,797.7 μs |    283.10 μs |    15.52 μs | 42.9688 | 19.5313 |  763.29 KB |
| EFCore           |            | 7,275.0 μs | 28,056.91 μs | 1,537.89 μs | 62.5000 | 31.2500 | 1163.44 KB |
