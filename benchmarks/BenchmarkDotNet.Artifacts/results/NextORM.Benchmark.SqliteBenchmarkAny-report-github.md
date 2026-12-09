```

BenchmarkDotNet v0.15.8, Linux Ubuntu 22.04.5 LTS (Jammy Jellyfish)
AMD Ryzen 7 5800HS with Radeon Graphics 3.19GHz, 1 CPU, 8 logical and 4 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  Categories=acceptance  

```
| Method         | Mean     | Error     | StdDev    | Gen0    | Allocated |
|--------------- |---------:|----------:|----------:|--------:|----------:|
| Nextorm_Cached | 1.694 ms | 0.6138 ms | 0.0336 ms | 21.4844 | 175.82 KB |
