```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.05GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  66.19 μs | 0.2441 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  82.64 μs | 0.1221 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 118.48 μs | 0.3662 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 317.44 μs | 0.9766 |      - | 114.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             | 132.91 μs |      - |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 211.41 μs | 1.4648 |      - |  126.8 KB |
| B_Linq2Db_Cte                             | B_Cte             | 264.03 μs | 0.9766 |      - |  90.94 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |  93.79 μs | 0.3662 |      - |  38.28 KB |
| B_Dapper_Distinct                         | B_Distinct        |  95.80 μs | 0.1221 |      - |  14.45 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 139.36 μs | 0.2441 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 341.25 μs | 0.9766 | 0.4883 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          | 115.58 μs | 0.1221 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 125.03 μs | 0.7324 |      - |  69.06 KB |
| B_Linq2Db_Except                          | B_Except          | 198.72 μs | 0.4883 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 433.62 μs | 1.4648 | 0.4883 | 149.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          | 103.14 μs | 0.1221 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 172.34 μs | 0.9766 |      - |  95.63 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 177.47 μs | 0.9766 |      - |  97.58 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 186.97 μs | 0.9766 |      - |  86.49 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 195.25 μs | 0.9766 |      - |  87.81 KB |
| B_Linq2Db_In                              | B_InList          | 269.29 μs | 1.9531 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 520.41 μs | 1.9531 | 0.9766 | 220.48 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 102.62 μs | 0.1221 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 117.06 μs | 0.7324 |      - |  68.91 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 186.56 μs | 0.4883 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 416.14 μs | 1.4648 | 0.4883 | 139.14 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 202.19 μs | 0.2441 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 251.78 μs | 0.9766 |      - |  116.1 KB |
| B_Linq2Db_Join4                           | B_Join4           | 375.89 μs | 1.4648 |      - | 142.27 KB |
| B_EFCore_Join4                            | B_Join4           | 750.34 μs | 2.9297 | 0.9766 | 241.33 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 144.01 μs | 0.2441 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 169.38 μs | 0.7324 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 328.43 μs | 0.9766 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 545.52 μs | 1.9531 | 0.9766 | 198.13 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 150.92 μs |      - |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 259.38 μs | 1.4648 |      - | 146.33 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 297.70 μs | 0.9766 |      - |  84.69 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  73.72 μs | 0.2441 |      - |  28.13 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  73.80 μs | 0.2441 |      - |  28.67 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  75.70 μs | 0.1221 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 109.81 μs | 0.1221 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 145.24 μs | 0.4883 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 196.24 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 355.97 μs | 1.4648 | 0.4883 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 366.25 μs | 1.4648 | 0.4883 | 134.77 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  74.63 μs | 0.2441 |      - |  28.99 KB |
| B_Dapper_Udf                              | B_Udf             |  75.79 μs | 0.1221 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 197.75 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 357.54 μs | 1.4648 | 0.4883 | 127.42 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          | 158.30 μs | 0.4883 |      - |  40.24 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          | 158.55 μs | 0.4883 |      - |  41.25 KB |
| B_Dapper_SumOver                          | B_Window          | 172.77 μs |      - |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 176.76 μs |      - |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 271.26 μs | 0.4883 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 279.09 μs | 0.4883 |      - |  59.53 KB |
