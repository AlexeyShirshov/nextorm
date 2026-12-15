```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.07GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|----------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  96.66 μs |  21.131 μs |  1.158 μs |  1.00 |    0.01 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 139.64 μs |   8.998 μs |  0.493 μs |  1.44 |    0.02 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 194.15 μs | 167.580 μs |  9.186 μs |  2.01 |    0.08 |  2.9297 |      - |  51.72 KB |        6.25 |
| EFCore_Compiled_SingleOrDefault  | 359.40 μs |  74.780 μs |  4.099 μs |  3.72 |    0.05 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_Compiled_SingleOrDefault | 369.99 μs | 110.702 μs |  6.068 μs |  3.83 |    0.07 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 619.17 μs |  35.079 μs |  1.923 μs |  6.41 |    0.07 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 743.87 μs | 208.183 μs | 11.411 μs |  7.70 |    0.13 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
