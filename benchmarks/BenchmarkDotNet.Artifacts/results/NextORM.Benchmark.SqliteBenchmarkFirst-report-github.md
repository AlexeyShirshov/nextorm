```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                        | Mean      | Error     | StdDev   | Gen0    | Gen1   | Allocated |
|---------------------------------------------- |----------:|----------:|---------:|--------:|-------:|----------:|
| Nextorm_Prepared_Scalar_FirstOrDefault        |  89.51 μs |  4.205 μs | 0.230 μs |  0.4883 |      - |   8.56 KB |
| Nextorm_Prepared_Entity_FirstOrDefault        |  98.69 μs |  4.103 μs | 0.225 μs |  0.7324 |      - |  12.77 KB |
| Dapper_Scalar_FirstOrDefault                  | 119.31 μs | 29.800 μs | 1.633 μs |  0.9766 |      - |  16.12 KB |
| Nextorm_PreparedForLoop_Entity_FirstOrDefault | 128.59 μs | 13.642 μs | 0.748 μs |  1.9531 |      - |  34.08 KB |
| Dapper_Entity_FirstOrDefault                  | 132.74 μs |  4.558 μs | 0.250 μs |  0.9766 |      - |  19.17 KB |
| Nextorm_Cached_Entity_FirstOrDefault          | 132.75 μs |  8.160 μs | 0.447 μs |  2.4414 |      - |  43.11 KB |
| Nextorm_Cached_Scalar_FirstOrDefault          | 133.30 μs | 18.752 μs | 1.028 μs |  2.9297 |      - |  50.06 KB |
| Linq2Db_Compiled_Scalar_FirstOrDefault        | 206.61 μs | 18.492 μs | 1.014 μs |  9.7656 |      - | 159.77 KB |
| EFCore_Compiled_Scalar_FirstOrDefault         | 238.84 μs | 13.300 μs | 0.729 μs |  4.6387 | 2.1973 |  76.02 KB |
| Linq2Db_Compiled_Entity_FirstOrDefault        | 244.59 μs | 55.342 μs | 3.033 μs | 10.4980 |      - | 172.59 KB |
| EFCore_Compiled_Entity_FirstOrDefault         | 259.17 μs | 12.140 μs | 0.665 μs |  4.3945 | 1.9531 |  79.42 KB |
| Linq2Db_Entity_FirstOrDefault                 | 320.32 μs | 27.595 μs | 1.513 μs | 11.7188 |      - | 191.99 KB |
| Linq2Db_Scalar_FirstOrDefault                 | 321.40 μs | 55.710 μs | 3.054 μs | 11.7188 |      - | 192.96 KB |
