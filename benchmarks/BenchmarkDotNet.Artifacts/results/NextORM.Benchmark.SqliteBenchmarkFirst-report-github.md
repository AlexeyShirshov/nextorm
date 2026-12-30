```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.99GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  47.68 μs | 10.851 μs | 0.595 μs | 0.0610 |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  59.23 μs |  3.651 μs | 0.200 μs | 0.1221 |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  80.35 μs | 26.583 μs | 1.457 μs | 0.1221 |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  91.47 μs |  8.420 μs | 0.462 μs |      - |  34.55 KB |
| Nextorm_Cached_Entity_FirstOrDefault          |  97.14 μs | 22.133 μs | 1.213 μs | 0.4883 |  43.34 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          |  98.51 μs |  8.643 μs | 0.474 μs | 0.6104 |  49.91 KB |
| Dapper_Entity_FirstOrDefault                  | 101.39 μs | 23.992 μs | 1.315 μs | 0.1221 |  19.16 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 176.07 μs |  8.626 μs | 0.473 μs | 1.9531 | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 210.20 μs | 68.764 μs | 3.769 μs | 1.9531 | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 244.99 μs | 15.899 μs | 0.871 μs | 2.1973 | 192.96 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 249.38 μs | 11.897 μs | 0.652 μs | 0.4883 |  76.03 KB |
| Linq2Db_Entity_FirstOrDefault                 | 251.98 μs | 15.508 μs | 0.850 μs | 1.9531 | 191.99 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 273.16 μs | 42.578 μs | 2.334 μs | 0.4883 |  79.42 KB |
