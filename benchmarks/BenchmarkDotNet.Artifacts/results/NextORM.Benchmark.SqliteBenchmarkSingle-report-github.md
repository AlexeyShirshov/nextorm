```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.28GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  72.30 μs |  23.169 μs | 1.270 μs |  1.00 |    0.02 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  88.94 μs |   3.992 μs | 0.219 μs |  1.23 |    0.02 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 104.80 μs |  68.698 μs | 3.766 μs |  1.45 |    0.05 |  3.1738 |      - |  52.03 KB |        6.28 |
| Linq2Db_Compiled_SingleOrDefault | 148.99 μs |  33.397 μs | 1.831 μs |  2.06 |    0.04 |  9.7656 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 186.00 μs |  36.187 μs | 1.984 μs |  2.57 |    0.05 |  4.6387 | 2.1973 |  76.02 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 187.25 μs | 144.095 μs | 7.898 μs |  2.59 |    0.10 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 243.85 μs |  28.015 μs | 1.536 μs |  3.37 |    0.05 |  8.7891 | 4.3945 | 146.05 KB |       17.64 |
