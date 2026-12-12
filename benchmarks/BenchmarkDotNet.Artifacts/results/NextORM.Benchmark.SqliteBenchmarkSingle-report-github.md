```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 3.63GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|----------:|------:|--------:|-------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  36.23 μs |   7.908 μs |  0.433 μs |  1.00 |    0.01 | 0.0610 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  57.74 μs |  42.854 μs |  2.349 μs |  1.59 |    0.06 | 0.1831 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   |  68.64 μs |  14.189 μs |  0.778 μs |  1.89 |    0.03 | 0.4883 |      - |  51.41 KB |        6.21 |
| Linq2Db_Compiled_SingleOrDefault | 137.75 μs |  28.956 μs |  1.587 μs |  3.80 |    0.05 | 1.9531 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 183.36 μs |  96.445 μs |  5.286 μs |  5.06 |    0.14 | 2.1973 |      - | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 200.10 μs | 200.317 μs | 10.980 μs |  5.52 |    0.27 | 0.7324 | 0.4883 |  76.02 KB |        9.18 |
| EFCore_SingleOrDefault           | 266.43 μs |   7.337 μs |  0.402 μs |  7.36 |    0.08 | 0.9766 |      - | 144.96 KB |       17.50 |
