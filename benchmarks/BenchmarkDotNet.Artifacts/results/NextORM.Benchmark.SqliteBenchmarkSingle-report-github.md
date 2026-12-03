```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.19GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error    | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|---------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  92.53 μs | 10.42 μs | 0.571 μs |  1.00 |    0.01 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 142.57 μs | 19.37 μs | 1.062 μs |  1.54 |    0.01 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 173.10 μs | 37.40 μs | 2.050 μs |  1.87 |    0.02 |  2.9297 |      - |  50.55 KB |        6.10 |
| EFCore_Compiled_SingleOrDefault  | 363.21 μs | 72.02 μs | 3.948 μs |  3.93 |    0.04 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_Compiled_SingleOrDefault | 371.42 μs | 33.55 μs | 1.839 μs |  4.01 |    0.03 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 637.80 μs | 89.12 μs | 4.885 μs |  6.89 |    0.06 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 725.50 μs | 69.75 μs | 3.823 μs |  7.84 |    0.06 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
