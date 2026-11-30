```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  94.22 μs |  5.677 μs | 0.311 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        | 106.53 μs | 13.503 μs | 0.740 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 145.89 μs | 78.705 μs | 4.314 μs |  0.9766 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 167.67 μs | 15.221 μs | 0.834 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 168.17 μs | 20.555 μs | 1.127 μs |  1.9531 |      - |  34.31 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 189.23 μs | 13.058 μs | 0.716 μs |  2.4414 |      - |  43.27 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 190.98 μs | 21.027 μs | 1.153 μs |  2.9297 |      - |  50.46 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 360.43 μs | 17.349 μs | 0.951 μs |  4.3945 | 1.9531 |  76.03 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 373.64 μs | 54.180 μs | 2.970 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 406.81 μs | 29.616 μs | 1.623 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 439.33 μs | 76.268 μs | 4.180 μs | 10.2539 |      - |  172.6 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 627.40 μs | 90.358 μs | 4.953 μs | 11.7188 |      - | 192.97 KB |
| Linq2Db_Entity_FirstOrDefault                 | 635.70 μs | 18.365 μs | 1.007 μs | 11.7188 |      - | 191.99 KB |
