```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.35GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  73.24 μs |  59.244 μs | 3.247 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  77.53 μs |  33.131 μs | 1.816 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  90.75 μs |   4.544 μs | 0.249 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 101.19 μs |  20.610 μs | 1.130 μs |  1.9531 |      - |  34.78 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 103.60 μs |  28.747 μs | 1.576 μs |  3.0518 |      - |  50.38 KB |
| Dapper_Entity_FirstOrDefault                  | 103.93 μs |  51.863 μs | 2.843 μs |  1.0986 |      - |  19.16 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 104.11 μs |   7.778 μs | 0.426 μs |  2.5635 |      - |  43.58 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 146.52 μs |  42.065 μs | 2.306 μs |  9.7656 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 162.45 μs |  87.447 μs | 4.793 μs | 10.4980 |      - | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 184.68 μs |  43.316 μs | 2.374 μs | 11.7188 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 191.85 μs |  71.368 μs | 3.912 μs | 11.7188 |      - | 191.99 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 202.60 μs | 123.403 μs | 6.764 μs |  4.6387 | 2.1973 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 209.45 μs |  27.607 μs | 1.513 μs |  4.6387 | 2.1973 |  79.42 KB |
