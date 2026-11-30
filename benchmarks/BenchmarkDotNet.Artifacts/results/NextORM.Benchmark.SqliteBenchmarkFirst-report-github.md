```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.73GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0   | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|-------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  34.14 μs |  0.877 μs | 0.048 μs | 0.0610 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  41.87 μs | 13.021 μs | 0.714 μs | 0.1221 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  |  58.44 μs |  2.628 μs | 0.144 μs | 0.1831 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault |  64.86 μs |  2.736 μs | 0.150 μs | 0.3662 |      - |  34.31 KB |
| Nextorm_Cached_Entity_FirstOrDefault          |  69.77 μs |  2.356 μs | 0.129 μs | 0.4883 |      - |  43.27 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          |  71.55 μs |  3.401 μs | 0.186 μs | 0.6104 |      - |  50.45 KB |
| Dapper_Entity_FirstOrDefault                  |  72.79 μs |  0.719 μs | 0.039 μs | 0.1221 |      - |  19.17 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 135.91 μs |  3.437 μs | 0.188 μs | 1.9531 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 158.54 μs | 11.294 μs | 0.619 μs | 1.9531 |      - | 172.59 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 187.83 μs | 19.230 μs | 1.054 μs | 2.1973 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 191.82 μs | 13.039 μs | 0.715 μs | 2.1973 |      - | 191.99 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 206.69 μs | 33.049 μs | 1.812 μs | 0.7324 | 0.4883 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 219.83 μs | 10.920 μs | 0.599 μs | 0.7324 | 0.4883 |  79.42 KB |
