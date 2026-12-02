```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev    | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|----------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  89.68 μs |   5.232 μs |  0.287 μs |  1.00 |    0.00 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 117.52 μs |   8.460 μs |  0.464 μs |  1.31 |    0.01 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 130.74 μs |  22.540 μs |  1.235 μs |  1.46 |    0.01 |  2.9297 |      - |  51.02 KB |        6.16 |
| Linq2Db_Compiled_SingleOrDefault | 210.86 μs |   9.265 μs |  0.508 μs |  2.35 |    0.01 |  9.7656 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 235.67 μs |  21.269 μs |  1.166 μs |  2.63 |    0.01 |  4.6387 | 2.1973 |  76.02 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 320.58 μs |  86.538 μs |  4.743 μs |  3.57 |    0.05 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 397.79 μs | 221.813 μs | 12.158 μs |  4.44 |    0.12 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
