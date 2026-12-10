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
| Nextorm_Prepared_SingleOrDefault |  90.41 μs |   9.262 μs | 0.508 μs |  1.00 |    0.01 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 116.43 μs |   4.669 μs | 0.256 μs |  1.29 |    0.01 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 132.43 μs |  11.272 μs | 0.618 μs |  1.46 |    0.01 |  2.9297 |      - |   51.1 KB |        6.17 |
| Linq2Db_Compiled_SingleOrDefault | 210.63 μs |  31.527 μs | 1.728 μs |  2.33 |    0.02 |  9.7656 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 242.43 μs |  23.395 μs | 1.282 μs |  2.68 |    0.02 |  4.6387 | 2.1973 |  76.02 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 326.50 μs |   8.522 μs | 0.467 μs |  3.61 |    0.02 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 402.72 μs | 159.420 μs | 8.738 μs |  4.45 |    0.09 |  7.8125 | 3.9063 | 144.95 KB |       17.50 |
