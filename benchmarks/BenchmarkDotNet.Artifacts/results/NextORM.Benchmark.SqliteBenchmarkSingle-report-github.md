```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.79GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|----------:|---------:|------:|--------:|-------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  50.98 μs |  0.817 μs | 0.045 μs |  1.00 |    0.00 | 0.3052 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  96.72 μs | 12.441 μs | 0.682 μs |  1.90 |    0.01 | 0.6104 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 133.25 μs | 17.412 μs | 0.954 μs |  2.61 |    0.02 | 1.9531 |      - |  50.94 KB |        6.15 |
| Linq2Db_Compiled_SingleOrDefault | 257.99 μs |  4.952 μs | 0.271 μs |  5.06 |    0.01 | 6.3477 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 314.30 μs |  8.191 μs | 0.449 μs |  6.17 |    0.01 | 2.9297 | 1.4648 |  76.03 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 400.59 μs | 79.569 μs | 4.361 μs |  7.86 |    0.07 | 7.8125 |      - | 194.37 KB |       23.47 |
| EFCore_SingleOrDefault           | 502.57 μs | 73.878 μs | 4.049 μs |  9.86 |    0.07 | 5.8594 | 1.9531 | 144.96 KB |       17.50 |
