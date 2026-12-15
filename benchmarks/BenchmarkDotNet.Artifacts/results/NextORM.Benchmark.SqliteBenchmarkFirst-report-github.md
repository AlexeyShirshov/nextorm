```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.23GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev    | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|----------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  95.18 μs |   7.050 μs |  0.386 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        | 109.16 μs |  54.285 μs |  2.976 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 150.86 μs |  59.512 μs |  3.262 μs |  0.9766 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 172.61 μs |  33.393 μs |  1.830 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 177.76 μs |  42.692 μs |  2.340 μs |  1.9531 |      - |  34.94 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 191.97 μs |  14.462 μs |  0.793 μs |  2.9297 |      - |  50.69 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 197.37 μs |  19.845 μs |  1.088 μs |  2.4414 |      - |  43.74 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 359.19 μs | 106.357 μs |  5.830 μs |  4.3945 | 1.9531 |  76.03 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 367.74 μs |  94.679 μs |  5.190 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 403.87 μs |  40.708 μs |  2.231 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 428.54 μs |  30.513 μs |  1.673 μs | 10.2539 |      - |  172.6 KB |
| Linq2Db_Entity_FirstOrDefault                 | 629.82 μs | 214.336 μs | 11.748 μs | 11.7188 |      - | 191.99 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 632.74 μs | 302.255 μs | 16.568 μs | 11.7188 |      - | 192.97 KB |
