```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.18GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  83.60 μs |  1.2207 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  95.67 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 113.96 μs |  2.1973 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 224.24 μs |  6.8359 | 3.4180 | 114.61 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 122.48 μs |  0.8545 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 174.39 μs |  7.8125 |      - | 130.32 KB |
| B_Linq2Db_Cte                             | B_Cte             | 194.24 μs |  5.3711 |      - |  91.72 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        | 102.54 μs |  0.8545 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 102.93 μs |  2.3193 |      - |  39.06 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 128.90 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 235.39 μs |  7.0801 | 3.4180 | 116.95 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Except                           | B_Except          | 112.48 μs |  0.8545 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 120.78 μs |  4.1504 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          | 156.61 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 268.15 μs |  8.7891 | 4.3945 | 147.34 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_In                               | B_InList          | 107.92 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 149.37 μs |  6.3477 |      - | 105.56 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 151.04 μs |  5.8594 |      - |  99.69 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 160.22 μs |  5.3711 |      - |  88.36 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 164.43 μs |  5.6152 |      - |  93.76 KB |
| B_Linq2Db_In                              | B_InList          | 194.03 μs | 10.7422 |      - | 175.78 KB |
| B_EFCore_In                               | B_InList          | 324.34 μs | 13.1836 | 6.3477 | 220.47 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 108.07 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 122.82 μs |  4.2725 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 142.27 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 264.27 μs |  8.3008 | 3.9063 | 138.05 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 155.38 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 193.71 μs |  7.0801 |      - |  118.6 KB |
| B_Linq2Db_Join4                           | B_Join4           | 257.05 μs |  8.3008 |      - | 141.57 KB |
| B_EFCore_Join4                            | B_Join4           | 431.59 μs | 14.6484 | 7.3242 | 239.61 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 132.41 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 150.54 μs |  4.1504 |      - |  69.14 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 225.80 μs |  5.3711 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 337.31 μs | 11.7188 | 5.8594 | 196.57 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 132.97 μs |  0.7324 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 212.51 μs |  9.2773 |      - | 152.89 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 214.39 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  90.76 μs |  1.7090 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  91.22 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  94.86 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 114.88 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 135.71 μs |  2.9297 |      - |  48.91 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 160.97 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 243.51 μs |  7.3242 | 3.4180 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 256.82 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  92.55 μs |  1.7090 |      - |   29.3 KB |
| B_Dapper_Udf                              | B_Udf             |  95.70 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 163.24 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 241.84 μs |  7.3242 | 3.4180 | 127.42 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          | 138.56 μs |  2.4414 |      - |  40.47 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          | 139.46 μs |  2.4414 |      - |  41.49 KB |
| B_Dapper_SumOver                          | B_Window          | 148.28 μs |  0.7324 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 149.58 μs |  0.7324 |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 194.19 μs |  3.4180 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 194.77 μs |  3.4180 |      - |  59.53 KB |
