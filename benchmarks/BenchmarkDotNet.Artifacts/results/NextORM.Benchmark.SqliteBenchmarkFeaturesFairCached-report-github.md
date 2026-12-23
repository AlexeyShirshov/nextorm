```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 3.98GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  87.76 μs |  1.2207 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  97.36 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 118.16 μs |  2.3193 |      - |  39.22 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 229.22 μs |  6.8359 | 3.4180 | 117.58 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 132.15 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 182.93 μs |  7.8125 |      - | 130.32 KB |
| B_Linq2Db_Cte                             | B_Cte             | 208.90 μs |  5.3711 |      - |  91.72 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 111.26 μs |  2.3193 |      - |  39.06 KB |
| B_Dapper_Distinct                         | B_Distinct        | 112.00 μs |  0.8545 |      - |  14.45 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 128.65 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 256.33 μs |  6.8359 | 3.4180 | 116.96 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Except                           | B_Except          | 123.96 μs |  0.8545 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 131.28 μs |  4.1504 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          | 167.97 μs |  2.9297 |      - |  51.56 KB |
| B_EFCore_Except                           | B_Except          | 305.76 μs |  8.7891 | 4.3945 |    150 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_In                               | B_InList          | 107.27 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 166.29 μs |  5.8594 |      - |  98.36 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 167.59 μs |  6.1035 |      - | 102.75 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 171.88 μs |  5.6152 |      - |  92.28 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 171.92 μs |  5.3711 |      - |  88.36 KB |
| B_Linq2Db_In                              | B_InList          | 210.09 μs | 10.4980 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 341.60 μs | 13.1836 | 6.3477 | 220.47 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 107.35 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 124.56 μs |  4.2725 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 149.57 μs |  2.9297 |      - |  51.09 KB |
| B_EFCore_Intersect                        | B_Intersect       | 258.31 μs |  8.3008 | 3.9063 | 139.53 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 175.40 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 207.03 μs |  7.0801 |      - | 119.38 KB |
| B_Linq2Db_Join4                           | B_Join4           | 273.73 μs |  8.3008 |      - | 138.99 KB |
| B_EFCore_Join4                            | B_Join4           | 466.58 μs | 14.6484 | 7.3242 | 239.38 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 140.37 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 152.21 μs |  4.1504 |      - |  69.14 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 237.62 μs |  5.3711 |      - |  90.86 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 344.29 μs | 11.7188 | 5.8594 | 197.66 KB |
|                                           |                   |           |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 147.00 μs |  0.7324 |      - |  15.24 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 223.95 μs |  4.8828 |      - |  83.13 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 229.99 μs |  9.2773 |      - | 153.98 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  97.45 μs |  1.7090 |      - |  28.99 KB |
| B_Nextorm_Cached_Contains                 | B_StringFunctions | 100.04 μs |  1.7090 |      - |  28.44 KB |
| B_Dapper_ToUpper                          | B_StringFunctions | 105.05 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 122.68 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 141.38 μs |  2.6855 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 179.63 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 265.46 μs |  7.3242 | 3.4180 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 283.10 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             | 100.39 μs |  1.7090 |      - |   29.3 KB |
| B_Dapper_Udf                              | B_Udf             | 101.07 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 184.22 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 263.63 μs |  7.3242 | 3.4180 | 127.42 KB |
|                                           |                   |           |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          | 147.34 μs |  2.4414 |      - |  40.47 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          | 151.83 μs |  2.4414 |      - |  41.49 KB |
| B_Dapper_SumOver                          | B_Window          | 157.85 μs |  0.7324 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 169.73 μs |  0.7324 |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 206.46 μs |  3.4180 |      - |  59.38 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 214.26 μs |  3.4180 |      - |  59.53 KB |
