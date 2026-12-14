```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 4.03GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev    | Gen0   | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|----------:|-------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  36.61 μs |   2.375 μs |  0.130 μs | 0.0610 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  45.10 μs |  18.720 μs |  1.026 μs | 0.1221 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  61.29 μs |  13.688 μs |  0.750 μs | 0.1831 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  65.56 μs |  19.262 μs |  1.056 μs | 0.3662 |      - |  34.63 KB |
| Nextorm_Cached_Entity_FirstOrDefault          |  69.27 μs |   6.858 μs |  0.376 μs | 0.4883 |      - |  43.66 KB |
| Dapper_Entity_FirstOrDefault                  |  70.40 μs |  10.394 μs |  0.570 μs | 0.1221 |      - |  19.17 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          |  75.95 μs |  39.467 μs |  2.163 μs | 0.6104 |      - |  50.84 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 130.76 μs |  14.794 μs |  0.811 μs | 1.9531 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 151.66 μs |  29.349 μs |  1.609 μs | 1.9531 |      - | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 196.57 μs | 189.815 μs | 10.404 μs | 2.1973 |      - | 194.06 KB |
| Linq2Db_Entity_FirstOrDefault                 | 202.86 μs |  22.540 μs |  1.236 μs | 2.1973 |      - | 191.99 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 212.93 μs |  10.359 μs |  0.568 μs | 0.7324 | 0.4883 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 219.73 μs | 188.670 μs | 10.342 μs | 0.7324 | 0.4883 |  79.42 KB |
