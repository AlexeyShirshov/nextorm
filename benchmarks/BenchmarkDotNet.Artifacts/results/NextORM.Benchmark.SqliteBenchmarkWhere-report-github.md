```

BenchmarkDotNet v0.15.8, Linux Ubuntu 22.04.5 LTS (Jammy Jellyfish)
AMD Ryzen 7 5800HS with Radeon Graphics 3.19GHz, 1 CPU, 8 logical and 4 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  Categories=acceptance  
Error=0.5117 ms  StdDev=0.0280 ms  

```
| Method                     | Mean     | Gen0    | Allocated |
|--------------------------- |---------:|--------:|----------:|
| Nextorm_Cached_ToListAsync | 2.134 ms | 42.9688 | 359.98 KB |
