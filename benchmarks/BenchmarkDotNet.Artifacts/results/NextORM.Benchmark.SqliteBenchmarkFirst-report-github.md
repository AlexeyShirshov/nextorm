```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.71GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error      | StdDev   | Gen0   | Gen1   | Allocated |
|---------------------------------------------- |----------:|-----------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  50.48 μs |   8.046 μs | 0.441 μs | 0.3052 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  63.06 μs |  25.192 μs | 1.381 μs | 0.4883 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  96.23 μs |  12.866 μs | 0.705 μs | 0.6104 |      - |  16.12 KB |
| Dapper_Entity_FirstOrDefault                  | 116.84 μs |   5.740 μs | 0.315 μs | 0.7324 |      - |  19.17 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 121.84 μs |   6.463 μs | 0.354 μs | 1.2207 |      - |  34.78 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 136.90 μs |  10.072 μs | 0.552 μs | 1.7090 |      - |  43.58 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 138.48 μs |  22.618 μs | 1.240 μs | 1.9531 |      - |  50.38 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 261.80 μs | 100.380 μs | 5.502 μs | 6.3477 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 300.33 μs |  12.646 μs | 0.693 μs | 6.8359 |      - |  172.6 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 306.76 μs |  40.284 μs | 2.208 μs | 2.9297 | 1.4648 |  76.03 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 336.33 μs |  68.481 μs | 3.754 μs | 2.9297 | 1.4648 |  79.42 KB |
| Linq2Db_Entity_FirstOrDefault                 | 404.28 μs |  23.812 μs | 1.305 μs | 7.8125 |      - | 191.99 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 406.87 μs |  97.491 μs | 5.344 μs | 7.8125 |      - | 192.96 KB |
