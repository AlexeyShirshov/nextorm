```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean     | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |---------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        | 102.2 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        | 116.9 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 155.5 μs |  2.1973 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 338.3 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 167.3 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 253.4 μs |  7.3242 |      - | 126.49 KB |
| B_Linq2Db_Cte                             | B_Cte             | 319.6 μs |  5.3711 |      - |  91.25 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        | 134.2 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 136.2 μs |  2.1973 |      - |  38.28 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 174.1 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 360.6 μs |  6.8359 | 3.4180 | 116.96 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Except                           | B_Except          | 146.1 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 160.5 μs |  4.1504 |      - |  67.97 KB |
| B_Linq2Db_Except                          | B_Except          | 225.0 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 447.2 μs |  8.7891 | 4.3945 | 147.35 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_In                               | B_InList          | 139.8 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 216.9 μs |  5.8594 |      - |  95.86 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 228.3 μs |  5.8594 |      - |  97.82 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 234.2 μs |  5.1270 |      - |  86.49 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 244.7 μs |  5.3711 |      - |  87.81 KB |
| B_Linq2Db_In                              | B_InList          | 409.3 μs | 10.2539 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 755.1 μs | 12.6953 | 5.8594 | 220.48 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 136.9 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 152.4 μs |  4.1504 |      - |  67.81 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 215.8 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 432.1 μs |  8.3008 | 3.9063 | 138.05 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 212.3 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 264.0 μs |  6.8359 |      - | 117.27 KB |
| B_Linq2Db_Join4                           | B_Join4           | 395.4 μs |  8.3008 |      - |  140.4 KB |
| B_EFCore_Join4                            | B_Join4           | 790.5 μs | 14.6484 | 6.8359 | 239.62 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 160.9 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 196.4 μs |  3.9063 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 393.0 μs |  5.3711 |      - |  90.55 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 632.0 μs | 11.7188 | 5.8594 | 199.93 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 181.1 μs |  0.7324 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 292.8 μs |  8.7891 |      - | 146.49 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 348.2 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions | 115.3 μs |  1.7090 |      - |  28.13 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions | 116.6 μs |  1.7090 |      - |  28.67 KB |
| B_Dapper_ToUpper                          | B_StringFunctions | 119.9 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 149.6 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 185.1 μs |  2.6855 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 249.6 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 381.7 μs |  7.3242 | 3.4180 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 402.3 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             | 109.5 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_Udf                              | B_Udf             | 120.0 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 253.2 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 386.7 μs |  7.3242 | 3.4180 | 127.42 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 185.8 μs |  2.4414 |      - |  41.25 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 189.3 μs |  2.4414 |      - |  41.33 KB |
| B_Dapper_RowNumber                        | B_Window          | 203.7 μs |  0.7324 |      - |  15.31 KB |
| B_Dapper_SumOver                          | B_Window          | 208.6 μs |  0.7324 |      - |  15.39 KB |
| B_Linq2Db_SumOver                         | B_Window          | 361.8 μs |  3.4180 |      - |  58.67 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 362.7 μs |  3.4180 |      - |  60.71 KB |
