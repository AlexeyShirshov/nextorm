```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.78GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  94.36 μs | 11.765 μs | 0.645 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        | 104.76 μs |  3.148 μs | 0.173 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 141.27 μs | 47.049 μs | 2.579 μs |  0.9766 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 166.90 μs | 38.115 μs | 2.089 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 170.88 μs | 11.671 μs | 0.640 μs |  1.9531 |      - |  34.78 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 197.18 μs | 45.019 μs | 2.468 μs |  2.4414 |      - |  43.58 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 197.35 μs | 24.993 μs | 1.370 μs |  2.9297 |      - |  50.38 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 356.53 μs | 40.356 μs | 2.212 μs |  4.3945 | 1.9531 |  76.03 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 361.42 μs | 38.404 μs | 2.105 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 401.05 μs | 80.461 μs | 4.410 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 421.39 μs | 29.272 μs | 1.604 μs | 10.2539 |      - |  172.6 KB |
| Linq2Db_Entity_FirstOrDefault                 | 627.34 μs | 25.788 μs | 1.414 μs | 11.7188 |      - | 191.99 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 630.12 μs | 99.021 μs | 5.428 μs | 11.7188 |      - | 192.97 KB |
