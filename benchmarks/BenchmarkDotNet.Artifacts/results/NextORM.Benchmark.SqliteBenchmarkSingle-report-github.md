```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error     | StdDev   | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|----------:|---------:|------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  46.15 μs |  5.172 μs | 0.283 μs |  1.00 |    0.01 | 0.0610 |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           |  75.93 μs |  5.052 μs | 0.277 μs |  1.65 |    0.01 | 0.1221 |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   |  94.01 μs | 10.309 μs | 0.565 μs |  2.04 |    0.02 | 0.4883 |  50.94 KB |        6.15 |
| Linq2Db_Compiled_SingleOrDefault | 177.44 μs | 30.206 μs | 1.656 μs |  3.85 |    0.04 | 1.9531 | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 240.92 μs |  1.489 μs | 0.082 μs |  5.22 |    0.03 | 2.1973 | 192.96 KB |       23.30 |
| EFCore_Compiled_SingleOrDefault  | 250.51 μs | 47.270 μs | 2.591 μs |  5.43 |    0.06 | 0.4883 |  76.03 KB |        9.18 |
| EFCore_SingleOrDefault           | 375.66 μs | 36.007 μs | 1.974 μs |  8.14 |    0.06 | 0.9766 | 144.96 KB |       17.50 |
