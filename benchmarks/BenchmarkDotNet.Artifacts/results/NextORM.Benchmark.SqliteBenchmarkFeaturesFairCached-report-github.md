```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.65GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean       | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |-----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |   125.2 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |   147.5 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |   248.7 μs |  1.9531 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        |   600.2 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Cte                              | B_Cte             |   223.2 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             |   464.1 μs |  7.3242 |      - | 125.63 KB |
| B_Linq2Db_Cte                             | B_Cte             |   604.1 μs |  4.8828 |      - |  90.16 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        |   179.6 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |   187.2 μs |  2.1973 |      - |  38.28 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |   302.0 μs |  1.9531 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        |   659.5 μs |  6.8359 | 2.9297 | 116.96 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Except                           | B_Except          |   182.7 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |   217.6 μs |  4.1504 |      - |  67.97 KB |
| B_Linq2Db_Except                          | B_Except          |   398.8 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          |   778.8 μs |  8.7891 | 3.9063 | 147.35 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_In                               | B_InList          |   192.7 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          |   426.7 μs |  5.8594 |      - |  96.41 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          |   441.2 μs |  5.8594 |      - |  97.58 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          |   459.0 μs |  4.8828 |      - |  87.27 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          |   475.5 μs |  5.3711 |      - |  87.81 KB |
| B_Linq2Db_In                              | B_InList          |   734.7 μs |  9.7656 |      - | 172.82 KB |
| B_EFCore_In                               | B_InList          | 1,126.4 μs | 11.7188 | 5.8594 | 220.48 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       |   171.9 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |   210.1 μs |  4.1504 |      - |  67.81 KB |
| B_Linq2Db_Intersect                       | B_Intersect       |   383.5 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       |   755.2 μs |  7.8125 | 3.9063 | 138.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Join4                            | B_Join4           |   276.8 μs |  0.9766 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           |   452.9 μs |  6.8359 |      - |  116.1 KB |
| B_Linq2Db_Join4                           | B_Join4           |   695.7 μs |  7.8125 |      - | 139.93 KB |
| B_EFCore_Join4                            | B_Join4           | 1,236.4 μs | 13.6719 | 5.8594 | 238.22 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        |   210.4 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        |   307.4 μs |  3.9063 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        |   742.1 μs |  4.8828 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 1,035.2 μs | 11.7188 | 5.8594 | 196.58 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    |   264.3 μs |  0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    |   526.7 μs |  8.7891 |      - | 146.33 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    |   670.7 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |   136.9 μs |  1.7090 |      - |  28.13 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |   143.5 μs |  1.7090 |      - |  28.67 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |   143.8 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions |   193.8 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions |   323.4 μs |  2.4414 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions |   498.8 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions |   689.9 μs |  6.8359 | 2.9297 | 127.43 KB |
| B_EFCore_Contains                         | B_StringFunctions |   732.8 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Udf                              | B_Udf             |   144.2 μs |  0.7324 |      - |  12.74 KB |
| B_Nextorm_Cached_Udf                      | B_Udf             |   144.4 μs |  1.7090 |      - |  28.99 KB |
| B_Linq2Db_Udf                             | B_Udf             |   497.5 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             |   681.7 μs |  6.8359 | 2.9297 | 127.43 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          |   304.6 μs |  2.4414 |      - |  42.03 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          |   308.3 μs |  2.4414 |      - |  41.02 KB |
| B_Dapper_RowNumber                        | B_Window          |   323.9 μs |  0.4883 |      - |  15.31 KB |
| B_Dapper_SumOver                          | B_Window          |   332.1 μs |  0.4883 |      - |  15.39 KB |
| B_Linq2Db_SumOver                         | B_Window          |   675.1 μs |  2.9297 |      - |   57.9 KB |
| B_Linq2Db_RowNumber                       | B_Window          |   682.9 μs |  2.9297 |      - |  60.71 KB |
