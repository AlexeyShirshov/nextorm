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
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        | 109.9 μs |  1.2207 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        | 123.3 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 155.1 μs |  2.1973 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 325.4 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 168.3 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 256.9 μs |  7.8125 |      - |  132.5 KB |
| B_Linq2Db_Cte                             | B_Cte             | 309.3 μs |  5.3711 |      - |  91.57 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        | 134.9 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 135.3 μs |  2.1973 |      - |  39.06 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 173.9 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 362.5 μs |  6.8359 | 3.4180 | 116.96 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Except                           | B_Except          | 146.3 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 160.9 μs |  4.1504 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          | 223.8 μs |  2.9297 |      - |  51.64 KB |
| B_EFCore_Except                           | B_Except          | 427.6 μs |  8.7891 | 4.3945 | 147.35 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_In                               | B_InList          | 141.4 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 234.7 μs |  6.1035 |      - | 103.53 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 235.6 μs |  5.8594 |      - |  99.14 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 248.5 μs |  5.3711 |      - |  93.06 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 253.0 μs |  5.3711 |      - |  89.14 KB |
| B_Linq2Db_In                              | B_InList          | 385.4 μs | 10.2539 |      - | 172.82 KB |
| B_EFCore_In                               | B_InList          | 756.1 μs | 12.6953 | 5.8594 | 220.48 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 136.5 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 151.7 μs |  4.1504 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 211.4 μs |  2.9297 |      - |  51.17 KB |
| B_EFCore_Intersect                        | B_Intersect       | 423.6 μs |  8.3008 | 3.9063 | 138.05 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 215.0 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 267.2 μs |  6.8359 |      - |  118.6 KB |
| B_Linq2Db_Join4                           | B_Join4           | 390.8 μs |  8.3008 |      - | 141.33 KB |
| B_EFCore_Join4                            | B_Join4           | 786.3 μs | 14.6484 | 6.8359 | 240.71 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 171.0 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 200.0 μs |  4.1504 |      - |  69.14 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 386.7 μs |  5.3711 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 609.8 μs | 11.7188 | 5.8594 | 196.57 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 181.5 μs |  0.7324 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 295.0 μs |  9.2773 |      - | 154.14 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 347.0 μs |  4.8828 |      - |  83.91 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions | 114.9 μs |  1.7090 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions | 115.8 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_ToUpper                          | B_StringFunctions | 120.3 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 149.7 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 182.2 μs |  2.6855 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 257.9 μs |  3.9063 |      - |  67.42 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 374.8 μs |  7.8125 | 3.9063 | 128.91 KB |
| B_EFCore_Contains                         | B_StringFunctions | 387.3 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             | 117.2 μs |  1.7090 |      - |   29.3 KB |
| B_Dapper_Udf                              | B_Udf             | 120.2 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 257.1 μs |  3.9063 |      - |  67.42 KB |
| B_EFCore_Udf                              | B_Udf             | 367.3 μs |  7.8125 | 3.9063 | 128.91 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          | 189.0 μs |  2.4414 |      - |  40.47 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          | 189.9 μs |  2.4414 |      - |  41.49 KB |
| B_Dapper_RowNumber                        | B_Window          | 206.3 μs |  0.7324 |      - |  15.31 KB |
| B_Dapper_SumOver                          | B_Window          | 208.6 μs |  0.7324 |      - |  15.39 KB |
| B_Linq2Db_SumOver                         | B_Window          | 351.3 μs |  3.4180 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 351.8 μs |  3.4180 |      - |  59.53 KB |
