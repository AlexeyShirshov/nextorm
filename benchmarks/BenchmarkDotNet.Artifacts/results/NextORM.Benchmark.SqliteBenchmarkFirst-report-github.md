```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0   | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  33.97 μs |  0.834 μs | 0.046 μs | 0.0610 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  41.79 μs | 10.629 μs | 0.583 μs | 0.1221 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  57.37 μs |  2.118 μs | 0.116 μs | 0.1831 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  66.54 μs |  2.342 μs | 0.128 μs | 0.3662 |      - |  39.55 KB |
| Dapper_Entity_FirstOrDefault                  |  71.10 μs |  5.787 μs | 0.317 μs | 0.1221 |      - |  19.17 KB |
| Nextorm_Cached_Entity_FirstOrDefault          |  72.21 μs | 10.404 μs | 0.570 μs | 0.4883 |      - |  48.58 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          |  73.54 μs | 14.620 μs | 0.801 μs | 0.6104 |      - |  55.53 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 133.24 μs |  6.748 μs | 0.370 μs | 1.9531 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 156.76 μs | 16.829 μs | 0.922 μs | 1.9531 |      - | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 183.77 μs |  2.467 μs | 0.135 μs | 2.1973 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 187.99 μs |  8.560 μs | 0.469 μs | 2.1973 |      - | 191.99 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 197.07 μs | 48.284 μs | 2.647 μs | 0.7324 | 0.4883 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 207.01 μs | 30.978 μs | 1.698 μs | 0.7324 | 0.4883 |  79.42 KB |
