```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  89.47 μs |   4.201 μs | 0.230 μs |  0.4883 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  97.56 μs |   0.423 μs | 0.023 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 117.37 μs |   5.328 μs | 0.292 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 130.30 μs |  12.396 μs | 0.679 μs |  1.9531 |      - |  34.94 KB |
| Dapper_Entity_FirstOrDefault                  | 133.16 μs |  40.757 μs | 2.234 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 133.74 μs |   2.605 μs | 0.143 μs |  2.9297 |      - |  50.69 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 135.08 μs |   9.010 μs | 0.494 μs |  2.4414 |      - |  43.74 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 209.15 μs |  20.647 μs | 1.132 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 237.35 μs |  39.174 μs | 2.147 μs |  4.6387 | 2.1973 |  76.02 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 239.17 μs |  58.405 μs | 3.201 μs | 10.4980 |      - | 172.59 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 255.52 μs | 139.932 μs | 7.670 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 316.19 μs |  27.486 μs | 1.507 μs | 11.7188 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 318.67 μs | 104.376 μs | 5.721 μs | 11.7188 |      - | 193.08 KB |
