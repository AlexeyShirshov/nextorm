```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  89.73 μs |  5.899 μs | 0.323 μs |  0.4883 |      - |   8.55 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  98.21 μs | 10.806 μs | 0.592 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 118.99 μs | 10.698 μs | 0.586 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 130.38 μs |  7.996 μs | 0.438 μs |  2.1973 |      - |  39.78 KB |
| Dapper_Entity_FirstOrDefault                  | 131.84 μs |  8.791 μs | 0.482 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 135.48 μs |  8.691 μs | 0.476 μs |  2.9297 |      - |  48.81 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 137.45 μs | 39.516 μs | 2.166 μs |  3.4180 |      - |     56 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 212.28 μs | 26.417 μs | 1.448 μs |  9.7656 |      - | 159.77 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 240.75 μs | 29.199 μs | 1.600 μs | 10.4980 |      - | 172.59 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 242.58 μs | 57.216 μs | 3.136 μs |  4.6387 | 2.1973 |  76.02 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 259.12 μs | 18.384 μs | 1.008 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 319.41 μs | 97.276 μs | 5.332 μs | 11.7188 |      - | 192.96 KB |
| Linq2Db_Entity_FirstOrDefault                 | 322.94 μs | 15.395 μs | 0.844 μs | 11.7188 |      - | 191.99 KB |
