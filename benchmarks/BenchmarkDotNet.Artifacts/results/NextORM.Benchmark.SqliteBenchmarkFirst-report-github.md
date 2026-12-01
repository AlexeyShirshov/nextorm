```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 2.90GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev   | Gen0   | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  46.34 μs |   3.255 μs | 0.178 μs | 0.0610 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  55.88 μs |   2.285 μs | 0.125 μs | 0.1221 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  77.66 μs |   3.445 μs | 0.189 μs | 0.1221 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  88.70 μs |   1.425 μs | 0.078 μs | 0.3662 |      - |  34.31 KB |
| Nextorm_Cached_Entity_FirstOrDefault          |  94.68 μs |  28.139 μs | 1.542 μs | 0.4883 |      - |  43.27 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          |  94.92 μs |   9.690 μs | 0.531 μs | 0.6104 |      - |  50.45 KB |
| Dapper_Entity_FirstOrDefault                  |  95.72 μs |  15.024 μs | 0.824 μs | 0.1221 |      - |  19.17 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 171.72 μs |   6.533 μs | 0.358 μs | 1.9531 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 201.72 μs |  31.991 μs | 1.754 μs | 1.9531 |      - | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 236.48 μs |   7.763 μs | 0.426 μs | 2.1973 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 242.41 μs |  27.624 μs | 1.514 μs | 2.1973 |      - | 191.99 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 255.35 μs | 109.212 μs | 5.986 μs | 0.7324 | 0.4883 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 262.41 μs |  69.776 μs | 3.825 μs | 0.4883 |      - |  79.42 KB |
