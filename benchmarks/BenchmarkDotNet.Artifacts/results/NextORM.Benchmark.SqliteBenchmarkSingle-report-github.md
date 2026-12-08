```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|----------:|---------:|------:|--------:|-------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  33.75 μs |  5.882 μs | 0.322 μs |  1.00 |    0.01 | 0.0610 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  56.23 μs |  2.837 μs | 0.156 μs |  1.67 |    0.01 | 0.1831 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   |  70.49 μs |  8.088 μs | 0.443 μs |  2.09 |    0.02 | 0.4883 |      - |  56.56 KB |        6.83 |
| Linq2Db_Compiled_SingleOrDefault | 131.36 μs | 22.885 μs | 1.254 μs |  3.89 |    0.05 | 1.9531 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 181.74 μs | 15.775 μs | 0.865 μs |  5.38 |    0.05 | 2.1973 |      - | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 200.13 μs | 52.149 μs | 2.858 μs |  5.93 |    0.09 | 0.7324 | 0.4883 |  76.02 KB |        9.18 |
| EFCore_SingleOrDefault           | 287.02 μs | 66.784 μs | 3.661 μs |  8.50 |    0.12 | 0.9766 |      - | 144.96 KB |       17.50 |
