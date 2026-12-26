```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error        | StdDev      | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-------------:|------------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   942.1 μs |      9.44 μs |     0.52 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,249.7 μs |    147.27 μs |     8.07 μs |  9.7656 |       - |  175.81 KB |
| Dapper           |            | 1,373.9 μs |     38.87 μs |     2.13 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,521.5 μs |    164.91 μs |     9.04 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 2,577.9 μs |  1,058.08 μs |    58.00 μs | 23.4375 |       - |  400.02 KB |
| EFCore_Compiled  |            | 3,720.0 μs |    511.88 μs |    28.06 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 6,835.0 μs | 22,066.92 μs | 1,209.56 μs | 62.5000 | 31.2500 | 1163.44 KB |
