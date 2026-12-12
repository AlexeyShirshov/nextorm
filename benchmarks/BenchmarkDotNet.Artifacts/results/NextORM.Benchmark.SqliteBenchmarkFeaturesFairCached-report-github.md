```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 4.09GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  48.57 μs | 0.2441 |      - |  20.63 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  63.92 μs | 0.1221 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |  84.79 μs | 0.3662 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 240.44 μs | 0.9766 |      - | 114.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             |  96.51 μs | 0.1221 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 163.91 μs | 1.4648 |      - | 131.33 KB |
| B_Linq2Db_Cte                             | B_Cte             | 194.91 μs | 0.9766 |      - |  91.56 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Distinct                         | B_Distinct        |  70.17 μs | 0.1221 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |  73.10 μs | 0.3662 |      - |  38.44 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |  97.83 μs | 0.3662 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 268.27 μs | 0.9766 | 0.4883 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          |  84.28 μs | 0.1221 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |  98.23 μs | 0.8545 |      - |     70 KB |
| B_Linq2Db_Except                          | B_Except          | 147.48 μs | 0.4883 |      - |  51.56 KB |
| B_EFCore_Except                           | B_Except          | 338.55 μs | 1.4648 | 0.4883 | 147.35 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          |  77.28 μs | 0.1221 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 129.77 μs | 0.9766 |      - |  96.25 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 134.54 μs | 0.9766 |      - |  98.21 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 141.55 μs | 0.9766 |      - |  86.88 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 149.56 μs | 0.9766 |      - |   88.2 KB |
| B_Linq2Db_In                              | B_InList          | 194.19 μs | 1.9531 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 411.91 μs | 2.4414 | 0.9766 | 220.47 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       |  74.78 μs | 0.1221 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |  91.77 μs | 0.8545 |      - |  69.84 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 134.18 μs | 0.4883 |      - |  51.88 KB |
| B_EFCore_Intersect                        | B_Intersect       | 319.75 μs | 1.4648 | 0.4883 | 138.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 149.99 μs | 0.2441 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 190.96 μs | 1.2207 |      - | 118.13 KB |
| B_Linq2Db_Join4                           | B_Join4           | 265.89 μs | 1.4648 |      - | 138.99 KB |
| B_EFCore_Join4                            | B_Join4           | 551.24 μs | 1.9531 | 0.9766 | 238.21 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 107.01 μs | 0.2441 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 129.76 μs | 0.7324 |      - |  68.67 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 246.08 μs | 0.9766 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 412.08 μs | 1.9531 | 0.9766 | 196.57 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 110.38 μs | 0.1221 |      - |  15.24 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 213.32 μs | 0.9766 |      - |  83.91 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 225.07 μs | 1.7090 |      - | 153.99 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  54.09 μs | 0.3052 |      - |  28.83 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  55.58 μs | 0.1221 |      - |  12.73 KB |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  58.13 μs | 0.3052 |      - |  28.28 KB |
| B_Dapper_Contains                         | B_StringFunctions |  80.10 μs | 0.1221 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 104.09 μs | 0.4883 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 149.53 μs | 0.7324 |      - |  67.11 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 271.66 μs | 1.4648 | 0.4883 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 282.40 μs | 1.4648 | 0.4883 | 134.77 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  55.41 μs | 0.3052 |      - |  29.14 KB |
| B_Dapper_Udf                              | B_Udf             |  56.65 μs | 0.1221 |      - |  12.73 KB |
| B_Linq2Db_Udf                             | B_Udf             | 139.09 μs | 0.7324 |      - |  67.11 KB |
| B_EFCore_Udf                              | B_Udf             | 273.98 μs | 1.4648 | 0.4883 | 127.42 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          | 113.38 μs | 0.4883 |      - |  40.31 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          | 115.97 μs | 0.4883 |      - |  41.33 KB |
| B_Dapper_SumOver                          | B_Window          | 124.60 μs |      - |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 136.28 μs |      - |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 189.80 μs | 0.4883 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 197.87 μs | 0.7324 |      - |   60.7 KB |
