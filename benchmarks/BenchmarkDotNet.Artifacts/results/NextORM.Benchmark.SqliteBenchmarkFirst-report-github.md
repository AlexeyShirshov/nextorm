```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  94.98 μs |   3.027 μs | 0.166 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        | 106.43 μs |  30.197 μs | 1.655 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 143.59 μs |  26.510 μs | 1.453 μs |  0.9766 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 166.00 μs |  12.255 μs | 0.672 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 169.45 μs |  53.874 μs | 2.953 μs |  1.9531 |      - |  34.31 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 190.95 μs |   5.674 μs | 0.311 μs |  2.4414 |      - |  43.27 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 197.01 μs |  39.016 μs | 2.139 μs |  2.9297 |      - |  50.46 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 365.89 μs |  28.040 μs | 1.537 μs |  4.3945 | 1.9531 |  76.03 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 372.49 μs |   5.694 μs | 0.312 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 412.38 μs |  72.141 μs | 3.954 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 443.80 μs |  40.729 μs | 2.232 μs | 10.2539 |      - |  172.6 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 629.51 μs |  28.252 μs | 1.549 μs | 11.7188 |      - | 192.97 KB |
| Linq2Db_Entity_FirstOrDefault                 | 647.33 μs | 134.858 μs | 7.392 μs | 11.7188 |      - | 191.99 KB |
