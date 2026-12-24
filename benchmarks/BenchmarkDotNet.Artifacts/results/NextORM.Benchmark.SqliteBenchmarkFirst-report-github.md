```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.50GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  72.98 μs |  15.50 μs | 0.850 μs |  0.4883 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  80.43 μs |  30.40 μs | 1.667 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  88.52 μs |  36.28 μs | 1.989 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  98.64 μs |  14.28 μs | 0.783 μs |  1.9531 |      - |  34.55 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 101.52 μs |  21.85 μs | 1.198 μs |  3.0518 |      - |  51.31 KB |
| Dapper_Entity_FirstOrDefault                  | 103.03 μs |  18.41 μs | 1.009 μs |  1.0986 |      - |  19.16 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 103.24 μs |  40.93 μs | 2.244 μs |  2.5635 |      - |  43.34 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 142.14 μs | 126.14 μs | 6.914 μs |  9.7656 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 154.29 μs |  19.31 μs | 1.058 μs | 10.4980 |      - | 172.59 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 178.81 μs |  66.70 μs | 3.656 μs |  4.6387 | 2.1973 |  76.02 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 180.30 μs |  64.10 μs | 3.513 μs | 11.7188 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 182.52 μs |  30.94 μs | 1.696 μs | 11.7188 |      - | 191.99 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 192.09 μs |  33.61 μs | 1.842 μs |  4.6387 | 2.1973 |  79.42 KB |
