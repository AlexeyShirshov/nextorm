```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|----------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  93.72 μs |  7.236 μs | 0.397 μs |  1.00 |    0.01 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 143.72 μs | 75.569 μs | 4.142 μs |  1.53 |    0.04 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 177.58 μs | 15.131 μs | 0.829 μs |  1.89 |    0.01 |  2.9297 |      - |  50.55 KB |        6.10 |
| EFCore_Compiled_SingleOrDefault  | 361.35 μs | 49.812 μs | 2.730 μs |  3.86 |    0.03 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_Compiled_SingleOrDefault | 381.34 μs | 59.780 μs | 3.277 μs |  4.07 |    0.03 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 650.02 μs |  6.670 μs | 0.366 μs |  6.94 |    0.03 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 741.79 μs | 83.721 μs | 4.589 μs |  7.92 |    0.05 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
