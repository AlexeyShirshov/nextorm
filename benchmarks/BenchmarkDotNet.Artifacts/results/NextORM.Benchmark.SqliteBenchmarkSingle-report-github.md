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
| Nextorm_Prepared_SingleOrDefault |  33.61 μs |  3.710 μs | 0.203 μs |  1.00 |    0.01 | 0.0610 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  56.01 μs |  2.223 μs | 0.122 μs |  1.67 |    0.01 | 0.1831 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   |  68.83 μs |  6.309 μs | 0.346 μs |  2.05 |    0.01 | 0.4883 |      - |  51.02 KB |        6.16 |
| Linq2Db_Compiled_SingleOrDefault | 133.06 μs |  7.879 μs | 0.432 μs |  3.96 |    0.02 | 1.9531 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 182.86 μs | 30.420 μs | 1.667 μs |  5.44 |    0.05 | 2.1973 |      - | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 191.28 μs | 14.318 μs | 0.785 μs |  5.69 |    0.04 | 0.7324 | 0.4883 |  76.02 KB |        9.18 |
| EFCore_SingleOrDefault           | 288.69 μs | 18.825 μs | 1.032 μs |  8.59 |    0.05 | 0.9766 |      - | 146.44 KB |       17.68 |
