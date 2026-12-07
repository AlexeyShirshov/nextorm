```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|----------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  91.21 μs |  21.73 μs | 1.191 μs |  1.00 |    0.02 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 117.49 μs |  20.94 μs | 1.148 μs |  1.29 |    0.02 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 136.73 μs |  37.90 μs | 2.077 μs |  1.50 |    0.03 |  3.4180 |      - |  56.57 KB |        6.83 |
| Linq2Db_Compiled_SingleOrDefault | 215.20 μs |  31.96 μs | 1.752 μs |  2.36 |    0.03 |  9.7656 |      - | 159.77 KB |       19.29 |
| EFCore_Compiled_SingleOrDefault  | 246.91 μs |  54.71 μs | 2.999 μs |  2.71 |    0.04 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_SingleOrDefault          | 314.88 μs |  33.26 μs | 1.823 μs |  3.45 |    0.04 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 411.13 μs | 178.71 μs | 9.796 μs |  4.51 |    0.11 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
