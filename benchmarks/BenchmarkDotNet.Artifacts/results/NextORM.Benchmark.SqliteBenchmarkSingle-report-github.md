```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error    | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|---------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  74.42 μs | 39.31 μs | 2.155 μs |  1.00 |    0.04 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  97.72 μs | 11.62 μs | 0.637 μs |  1.31 |    0.03 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 105.11 μs | 36.92 μs | 2.024 μs |  1.41 |    0.04 |  2.9297 |      - |  50.94 KB |        6.15 |
| Linq2Db_Compiled_SingleOrDefault | 164.69 μs | 73.78 μs | 4.044 μs |  2.21 |    0.07 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 194.61 μs | 23.32 μs | 1.278 μs |  2.62 |    0.07 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 204.24 μs | 52.48 μs | 2.877 μs |  2.75 |    0.08 |  4.6387 | 2.1973 |  76.02 KB |        9.18 |
| EFCore_SingleOrDefault           | 243.63 μs | 59.07 μs | 3.238 μs |  3.28 |    0.09 |  8.7891 | 4.3945 | 144.96 KB |       17.50 |
