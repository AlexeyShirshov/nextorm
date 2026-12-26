```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                           | Mean      | Error      | StdDev   | Ratio | RatioSD | Gen0    | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |----------:|-----------:|---------:|------:|--------:|--------:|-------:|----------:|------------:|
| Nextorm_Prepared_SingleOrDefault |  93.14 μs |   1.891 μs | 0.104 μs |  1.00 |    0.00 |  0.4883 |      - |   8.28 KB |        1.00 |
| Dapper_SingleOrDefault           | 138.25 μs |  29.299 μs | 1.606 μs |  1.48 |    0.02 |  0.9766 |      - |  16.04 KB |        1.94 |
| Nextorm_Cached_SingleOrDefault   | 184.96 μs |  92.982 μs | 5.097 μs |  1.99 |    0.05 |  2.9297 |      - |  50.94 KB |        6.15 |
| EFCore_Compiled_SingleOrDefault  | 347.37 μs |  53.197 μs | 2.916 μs |  3.73 |    0.03 |  4.3945 | 1.9531 |  76.03 KB |        9.18 |
| Linq2Db_Compiled_SingleOrDefault | 358.66 μs |  11.519 μs | 0.631 μs |  3.85 |    0.01 |  9.7656 |      - | 159.77 KB |       19.29 |
| Linq2Db_SingleOrDefault          | 610.83 μs | 149.177 μs | 8.177 μs |  6.56 |    0.08 | 11.7188 |      - | 192.96 KB |       23.30 |
| EFCore_SingleOrDefault           | 719.68 μs | 119.566 μs | 6.554 μs |  7.73 |    0.06 |  7.8125 | 3.9063 | 144.96 KB |       17.50 |
