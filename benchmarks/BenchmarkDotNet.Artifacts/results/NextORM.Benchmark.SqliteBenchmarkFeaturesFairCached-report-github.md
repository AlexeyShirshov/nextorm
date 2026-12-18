```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 3.37GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  78.68 μs | 0.7324 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        | 101.18 μs | 0.4883 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 167.46 μs | 1.4648 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 422.82 μs | 3.9063 | 1.9531 | 114.62 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             | 164.01 μs | 0.4883 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 334.74 μs | 5.3711 |      - | 131.96 KB |
| B_Linq2Db_Cte                             | B_Cte             | 392.92 μs | 3.4180 |      - |  91.33 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Distinct                         | B_Distinct        | 125.71 μs | 0.4883 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 130.00 μs | 1.4648 |      - |   39.3 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 197.46 μs | 1.4648 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 454.79 μs | 4.3945 | 1.9531 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          | 139.16 μs | 0.4883 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 170.40 μs | 2.9297 |      - |  71.95 KB |
| B_Linq2Db_Except                          | B_Except          | 267.21 μs | 1.9531 |      - |  51.64 KB |
| B_EFCore_Except                           | B_Except          | 551.55 μs | 5.8594 | 2.9297 | 147.35 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          | 137.20 μs | 0.4883 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 286.68 μs | 3.9063 |      - | 103.22 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 289.40 μs | 3.9063 |      - |  98.83 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 314.18 μs | 3.4180 |      - |  88.13 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 315.62 μs | 3.4180 |      - |  92.04 KB |
| B_Linq2Db_In                              | B_InList          | 471.20 μs | 6.8359 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 794.46 μs | 8.7891 | 3.9063 | 220.48 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 123.22 μs | 0.4883 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 165.59 μs | 2.9297 |      - |   71.8 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 253.09 μs | 1.9531 |      - |  51.17 KB |
| B_EFCore_Intersect                        | B_Intersect       | 534.16 μs | 4.8828 | 1.9531 | 138.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 223.25 μs | 0.7324 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 344.77 μs | 4.8828 |      - | 121.41 KB |
| B_Linq2Db_Join4                           | B_Join4           | 489.16 μs | 4.8828 |      - | 141.41 KB |
| B_EFCore_Join4                            | B_Join4           | 940.22 μs | 8.7891 | 3.9063 | 238.21 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 173.28 μs | 0.7324 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 237.59 μs | 2.6855 |      - |  69.85 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 499.88 μs | 2.9297 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 762.64 μs | 7.8125 | 3.9063 | 196.57 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 195.44 μs | 0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 396.87 μs | 6.3477 |      - | 156.56 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 435.32 μs | 2.9297 |      - |  83.13 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  91.29 μs | 1.0986 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  92.11 μs | 1.0986 |      - |  28.99 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  97.87 μs | 0.4883 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 142.32 μs | 0.4883 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 204.27 μs | 1.7090 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 298.31 μs | 2.4414 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 482.96 μs | 4.8828 | 2.4414 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 488.99 μs | 5.3711 | 2.4414 | 134.77 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  95.22 μs | 1.0986 |      - |   29.3 KB |
| B_Dapper_Udf                              | B_Udf             |  99.28 μs | 0.4883 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 299.96 μs | 2.4414 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 478.98 μs | 4.8828 | 2.4414 | 127.42 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 213.54 μs | 1.4648 |      - |  41.49 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 216.38 μs | 1.4648 |      - |  41.56 KB |
| B_Dapper_SumOver                          | B_Window          | 235.50 μs | 0.4883 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 238.18 μs | 0.4883 |      - |  15.31 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 416.67 μs | 1.9531 |      - |  59.53 KB |
| B_Linq2Db_SumOver                         | B_Window          | 424.05 μs | 1.9531 |      - |  57.89 KB |
