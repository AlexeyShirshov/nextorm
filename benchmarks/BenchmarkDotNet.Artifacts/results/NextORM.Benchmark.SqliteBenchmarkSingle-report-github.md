```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.21GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|----------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  94.69 μs |   5.713 μs |  0.313 μs |  1.00 |    0.00 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 137.54 μs |  21.071 μs |  1.155 μs |  1.45 |    0.01 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 175.74 μs |   9.921 μs |  0.544 μs |  1.86 |    0.01 |  2.9297 |      - |  51.02 KB |        6.16 |
| EFCore_Compiled_SingleOrDefault  | 355.57 μs | 107.512 μs |  5.893 μs |  3.76 |    0.05 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_Compiled_SingleOrDefault | 370.87 μs |  87.116 μs |  4.775 μs |  3.92 |    0.05 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 612.89 μs | 183.095 μs | 10.036 μs |  6.47 |    0.09 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 725.36 μs |  79.097 μs |  4.336 μs |  7.66 |    0.05 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
