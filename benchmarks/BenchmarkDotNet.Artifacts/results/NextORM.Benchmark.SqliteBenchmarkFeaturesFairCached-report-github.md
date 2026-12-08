```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  50.03 μs | 0.2441 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  61.27 μs | 0.1221 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |  87.41 μs | 0.3662 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 245.75 μs | 0.9766 |      - | 114.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             | 100.13 μs | 0.1221 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 166.59 μs | 1.4648 |      - |  138.6 KB |
| B_Linq2Db_Cte                             | B_Cte             | 197.59 μs | 0.9766 |      - |  90.16 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Distinct                         | B_Distinct        |  72.74 μs | 0.1221 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |  74.60 μs | 0.4883 |      - |  43.75 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 101.18 μs | 0.3662 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 272.42 μs | 0.9766 | 0.4883 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          |  85.26 μs | 0.1221 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 100.36 μs | 0.8545 |      - |  77.03 KB |
| B_Linq2Db_Except                          | B_Except          | 144.91 μs | 0.4883 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 339.96 μs | 1.4648 | 0.4883 | 147.35 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          |  77.63 μs | 0.1221 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 135.55 μs | 1.2207 |      - | 101.41 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 143.23 μs | 1.2207 |      - | 103.36 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 147.83 μs | 0.9766 |      - |  92.03 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 154.09 μs | 0.9766 |      - |  93.36 KB |
| B_Linq2Db_In                              | B_InList          | 203.68 μs | 1.9531 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 440.52 μs | 2.4414 | 0.9766 | 220.47 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       |  76.00 μs | 0.1221 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |  92.67 μs | 0.8545 |      - |  76.88 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 132.50 μs | 0.4883 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 329.66 μs | 1.4648 | 0.4883 | 138.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 149.79 μs | 0.2441 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 192.20 μs | 1.4648 |      - | 126.56 KB |
| B_Linq2Db_Join4                           | B_Join4           | 271.34 μs | 1.4648 |      - |    140 KB |
| B_EFCore_Join4                            | B_Join4           | 587.06 μs | 2.9297 | 0.9766 | 239.62 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 106.75 μs | 0.2441 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 130.38 μs | 0.7324 |      - |  75.94 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 236.99 μs | 0.9766 |      - |  90.16 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 435.81 μs | 1.9531 | 0.9766 | 198.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 113.09 μs | 0.1221 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 202.54 μs | 1.7090 |      - | 159.45 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 214.19 μs | 0.9766 |      - |  85.39 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  55.06 μs | 0.3052 |      - |   28.2 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  56.69 μs | 0.1221 |      - |  12.73 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  57.38 μs | 0.3052 |      - |  28.75 KB |
| B_Dapper_Contains                         | B_StringFunctions |  82.53 μs | 0.1221 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 105.99 μs | 0.4883 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 142.61 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 292.80 μs | 1.4648 | 0.4883 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 293.40 μs | 1.4648 | 0.4883 | 134.77 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Udf                              | B_Udf             |  56.55 μs | 0.1221 |      - |  12.73 KB |
| B_Nextorm_Cached_Udf                      | B_Udf             |  56.76 μs | 0.3052 |      - |  29.06 KB |
| B_Linq2Db_Udf                             | B_Udf             | 143.14 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 291.14 μs | 1.4648 | 0.4883 | 127.42 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 118.65 μs | 0.4883 |      - |  42.34 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 119.19 μs | 0.4883 |      - |  40.24 KB |
| B_Dapper_SumOver                          | B_Window          | 129.29 μs |      - |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 130.84 μs |      - |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 198.49 μs | 0.4883 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 199.95 μs | 0.4883 |      - |  59.53 KB |
