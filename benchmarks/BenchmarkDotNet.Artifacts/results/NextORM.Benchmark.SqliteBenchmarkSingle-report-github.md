```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.09GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev   | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|---------:|------:|--------:|-------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  45.52 μs |  22.509 μs | 1.234 μs |  1.00 |    0.03 | 0.0610 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  74.62 μs |  22.885 μs | 1.254 μs |  1.64 |    0.04 | 0.1221 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   |  89.21 μs |   5.954 μs | 0.326 μs |  1.96 |    0.05 | 0.4883 |      - |  51.02 KB |        6.16 |
| Linq2Db_Compiled_SingleOrDefault | 170.92 μs |   6.097 μs | 0.334 μs |  3.76 |    0.09 | 1.9531 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 235.86 μs |  13.965 μs | 0.765 μs |  5.18 |    0.12 | 2.1973 |      - | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 252.11 μs |  22.542 μs | 1.236 μs |  5.54 |    0.13 | 0.7324 | 0.4883 |  76.02 KB |        9.18 |
| EFCore_SingleOrDefault           | 360.58 μs | 128.275 μs | 7.031 μs |  7.92 |    0.23 | 0.9766 |      - | 144.96 KB |       17.50 |
