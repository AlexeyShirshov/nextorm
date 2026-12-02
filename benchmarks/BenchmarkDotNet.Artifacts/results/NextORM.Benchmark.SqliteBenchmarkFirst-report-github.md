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
| Nextorm_Prepared_Scalar_FirstOrDefault        |  94.68 μs |   4.172 μs | 0.229 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        | 108.21 μs |  27.043 μs | 1.482 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 143.63 μs |  21.788 μs | 1.194 μs |  0.9766 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 167.68 μs |   8.171 μs | 0.448 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 169.07 μs |  21.034 μs | 1.153 μs |  1.9531 |      - |  34.31 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 186.74 μs |  21.107 μs | 1.157 μs |  2.9297 |      - |  50.46 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 191.03 μs |  29.077 μs | 1.594 μs |  2.4414 |      - |  43.27 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 350.27 μs |  36.554 μs | 2.004 μs |  4.3945 | 1.9531 |  76.03 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 367.94 μs |  21.065 μs | 1.155 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 404.93 μs | 152.903 μs | 8.381 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 432.07 μs | 116.483 μs | 6.385 μs | 10.2539 |      - |  172.6 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 611.31 μs |  87.223 μs | 4.781 μs | 11.7188 |      - | 192.97 KB |
| Linq2Db_Entity_FirstOrDefault                 | 624.19 μs |  37.667 μs | 2.065 μs | 11.7188 |      - | 191.99 KB |
