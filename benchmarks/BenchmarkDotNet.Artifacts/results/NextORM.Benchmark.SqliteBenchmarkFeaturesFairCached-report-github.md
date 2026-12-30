```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  68.61 μs |      - |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  86.05 μs | 0.1221 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 121.43 μs | 0.3662 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 332.57 μs | 0.9766 |      - | 114.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             | 137.38 μs |      - |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 223.20 μs | 1.4648 |      - | 130.31 KB |
| B_Linq2Db_Cte                             | B_Cte             | 273.51 μs | 0.9766 |      - |  91.25 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |  98.25 μs | 0.3662 |      - |  39.06 KB |
| B_Dapper_Distinct                         | B_Distinct        | 102.20 μs | 0.1221 |      - |  14.45 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 139.90 μs | 0.2441 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 358.31 μs | 0.9766 | 0.4883 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          | 118.45 μs | 0.1221 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 133.70 μs | 0.7324 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          | 200.00 μs | 0.4883 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 444.37 μs | 1.4648 | 0.4883 | 147.35 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          | 107.17 μs | 0.1221 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 189.74 μs | 1.2207 |      - | 104.07 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 190.75 μs | 0.9766 |      - |  99.69 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 206.31 μs | 0.9766 |      - |  88.36 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 207.03 μs | 0.9766 |      - |  92.27 KB |
| B_Linq2Db_In                              | B_InList          | 275.29 μs | 1.9531 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 541.56 μs | 1.9531 | 0.9766 | 220.47 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 104.81 μs | 0.1221 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 122.77 μs | 0.7324 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 182.34 μs | 0.4883 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 428.49 μs | 1.4648 | 0.4883 | 138.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 205.65 μs | 0.2441 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 267.34 μs | 0.9766 |      - |  118.6 KB |
| B_Linq2Db_Join4                           | B_Join4           | 378.09 μs | 1.4648 |      - |  139.3 KB |
| B_EFCore_Join4                            | B_Join4           | 745.44 μs | 1.9531 | 0.9766 | 238.99 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 149.93 μs | 0.2441 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 178.03 μs | 0.7324 |      - |  69.14 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 329.89 μs | 0.9766 |      - |  90.16 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 577.53 μs | 1.9531 | 0.9766 | 199.62 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 155.95 μs |      - |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 273.34 μs | 1.4648 |      - | 152.89 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 299.09 μs | 0.9766 |      - |  83.13 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  75.16 μs | 0.2441 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  76.82 μs | 0.2441 |      - |  29.77 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  80.49 μs | 0.1221 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 116.04 μs | 0.1221 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 145.98 μs | 0.4883 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 195.09 μs | 0.7324 |      - |  67.42 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 381.12 μs | 1.4648 | 0.4883 | 128.21 KB |
| B_EFCore_Contains                         | B_StringFunctions | 390.31 μs | 1.4648 | 0.4883 | 134.77 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  76.99 μs | 0.3662 |      - |  30.08 KB |
| B_Dapper_Udf                              | B_Udf             |  80.65 μs | 0.1221 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 196.84 μs | 0.7324 |      - |  67.42 KB |
| B_EFCore_Udf                              | B_Udf             | 372.49 μs | 1.4648 | 0.4883 | 128.21 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 161.78 μs | 0.4883 |      - |  41.49 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 162.81 μs | 0.4883 |      - |  40.47 KB |
| B_Dapper_SumOver                          | B_Window          | 176.50 μs |      - |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 179.21 μs |      - |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 273.01 μs | 0.4883 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 275.98 μs | 0.4883 |      - |  60.71 KB |
