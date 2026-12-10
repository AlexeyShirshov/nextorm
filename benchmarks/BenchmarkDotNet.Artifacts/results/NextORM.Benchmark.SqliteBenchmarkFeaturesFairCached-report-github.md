```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.68GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean     | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |---------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        | 109.5 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        | 122.9 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 158.8 μs |  2.1973 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 338.9 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 167.8 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 256.2 μs |  7.8125 |      - | 128.91 KB |
| B_Linq2Db_Cte                             | B_Cte             | 319.9 μs |  5.3711 |      - |  90.16 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 135.4 μs |  2.1973 |      - |  38.28 KB |
| B_Dapper_Distinct                         | B_Distinct        | 135.5 μs |  0.7324 |      - |  14.45 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 176.5 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 369.8 μs |  6.8359 | 3.4180 | 116.96 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Except                           | B_Except          | 145.6 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 163.0 μs |  4.1504 |      - |  69.69 KB |
| B_Linq2Db_Except                          | B_Except          | 226.6 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 452.7 μs |  8.7891 | 4.3945 | 147.35 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_In                               | B_InList          | 143.0 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 216.2 μs |  5.8594 |      - |  95.94 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 224.7 μs |  5.8594 |      - |  97.89 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 238.9 μs |  5.1270 |      - |  86.56 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 244.1 μs |  5.3711 |      - |  87.89 KB |
| B_Linq2Db_In                              | B_InList          | 392.9 μs | 10.2539 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 773.0 μs | 12.6953 | 5.8594 | 220.48 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 136.5 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 158.7 μs |  4.1504 |      - |  69.53 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 216.2 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 433.5 μs |  8.3008 | 3.9063 | 138.05 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 214.7 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 279.4 μs |  6.8359 |      - | 119.15 KB |
| B_Linq2Db_Join4                           | B_Join4           | 397.2 μs |  8.3008 |      - | 138.21 KB |
| B_EFCore_Join4                            | B_Join4           | 802.1 μs | 13.6719 | 6.8359 | 238.21 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 169.3 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 200.9 μs |  4.1504 |      - |   68.6 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 401.9 μs |  5.3711 |      - |  91.33 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 627.7 μs | 11.7188 | 5.8594 | 197.74 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 183.0 μs |  0.7324 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 308.6 μs |  9.2773 |      - | 152.42 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 361.6 μs |  4.8828 |      - |  86.25 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions | 114.9 μs |  1.7090 |      - |  28.75 KB |
| B_Nextorm_Cached_Contains                 | B_StringFunctions | 116.9 μs |  1.7090 |      - |   28.2 KB |
| B_Dapper_ToUpper                          | B_StringFunctions | 119.3 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 149.5 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 185.6 μs |  2.6855 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 258.1 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 378.8 μs |  7.3242 | 3.4180 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 399.2 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             | 117.2 μs |  1.7090 |      - |  29.06 KB |
| B_Dapper_Udf                              | B_Udf             | 119.6 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 255.5 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 382.0 μs |  7.3242 | 3.4180 | 127.42 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 190.1 μs |  2.4414 |      - |  41.25 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 191.3 μs |  2.4414 |      - |  40.24 KB |
| B_Dapper_SumOver                          | B_Window          | 214.5 μs |  0.7324 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 215.6 μs |  0.7324 |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 370.1 μs |  3.4180 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 379.8 μs |  3.4180 |      - |  60.71 KB |
