```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.63GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method           | Categories | Mean       | Error        | StdDev      | Gen0    | Gen1    | Allocated  |
|----------------- |----------- |-----------:|-------------:|------------:|--------:|--------:|-----------:|
| Nextorm_Prepared |            |   963.9 μs |     30.42 μs |     1.67 μs |  4.8828 |       - |   84.38 KB |
| Nextorm_Cached   | acceptance | 1,225.2 μs |     99.30 μs |     5.44 μs |  9.7656 |       - |  175.03 KB |
| Dapper           |            | 1,405.7 μs |     85.36 μs |     4.68 μs |  7.8125 |       - |  138.29 KB |
| Linq2Db_Compiled |            | 1,541.9 μs |    122.91 μs |     6.74 μs | 13.6719 |       - |  232.82 KB |
| Linq2Db          |            | 2,666.5 μs |    280.48 μs |    15.37 μs | 23.4375 |       - |  400.02 KB |
| EFCore_Compiled  |            | 3,763.1 μs |    472.38 μs |    25.89 μs | 42.9688 | 19.5313 |   763.3 KB |
| EFCore           |            | 7,410.2 μs | 29,523.61 μs | 1,618.29 μs | 62.5000 | 31.2500 | 1163.44 KB |
