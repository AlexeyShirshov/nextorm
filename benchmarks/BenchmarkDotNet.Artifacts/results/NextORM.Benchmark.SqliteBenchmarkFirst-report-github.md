```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.61GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  89.80 μs | 14.739 μs | 0.808 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  99.17 μs | 18.004 μs | 0.987 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 111.00 μs |  3.354 μs | 0.184 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 130.35 μs | 59.775 μs | 3.276 μs |  1.9531 |      - |  34.31 KB |
| Dapper_Entity_FirstOrDefault                  | 135.01 μs | 17.964 μs | 0.985 μs |  0.9766 |      - |  19.16 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 135.21 μs | 29.905 μs | 1.639 μs |  2.4414 |      - |  43.27 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 135.51 μs | 45.580 μs | 2.498 μs |  2.9297 |      - |  50.46 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 210.38 μs | 62.048 μs | 3.401 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 239.31 μs | 12.253 μs | 0.672 μs |  4.6387 | 2.1973 |  76.02 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 239.44 μs | 71.017 μs | 3.893 μs | 10.4980 |      - | 172.59 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 255.87 μs | 44.860 μs | 2.459 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 318.67 μs | 12.915 μs | 0.708 μs | 11.7188 |      - | 194.53 KB |
| Linq2Db_Entity_FirstOrDefault                 | 330.19 μs | 14.088 μs | 0.772 μs | 11.7188 |      - | 191.99 KB |
