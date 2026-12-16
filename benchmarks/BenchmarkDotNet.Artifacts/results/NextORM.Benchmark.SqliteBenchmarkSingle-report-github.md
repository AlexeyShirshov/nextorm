```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  92.16 μs |  50.074 μs | 2.745 μs |  1.00 |    0.04 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 116.50 μs |   8.078 μs | 0.443 μs |  1.26 |    0.03 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 131.01 μs |  12.869 μs | 0.705 μs |  1.42 |    0.04 |  2.9297 |      - |  51.72 KB |        6.25 |
| Linq2Db_Compiled_SingleOrDefault | 211.39 μs |  11.224 μs | 0.615 μs |  2.30 |    0.06 |  9.7656 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 232.78 μs |   1.343 μs | 0.074 μs |  2.53 |    0.06 |  4.6387 | 2.1973 |  76.02 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 311.76 μs |  30.969 μs | 1.698 μs |  3.38 |    0.09 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 402.84 μs | 113.892 μs | 6.243 μs |  4.37 |    0.13 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
