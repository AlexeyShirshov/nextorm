```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean       | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |-----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |   126.0 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |   150.4 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |   260.6 μs |  1.9531 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        |   617.8 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Cte                              | B_Cte             |   230.1 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             |   464.1 μs |  7.3242 |      - | 126.49 KB |
| B_Linq2Db_Cte                             | B_Cte             |   611.8 μs |  4.8828 |      - |  90.16 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        |   187.9 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |   191.5 μs |  2.1973 |      - |  38.28 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |   317.0 μs |  1.9531 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        |   669.5 μs |  6.8359 | 2.9297 | 116.96 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Except                           | B_Except          |   184.8 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |   226.4 μs |  4.1504 |      - |  67.97 KB |
| B_Linq2Db_Except                          | B_Except          |   419.4 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          |   789.6 μs |  8.7891 | 3.9063 | 147.35 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_In                               | B_InList          |   195.7 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          |   439.0 μs |  5.8594 |      - |  97.27 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          |   463.2 μs |  5.8594 |      - |  99.22 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          |   476.4 μs |  5.3711 |      - |  87.89 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          |   495.6 μs |  4.8828 |      - |  89.22 KB |
| B_Linq2Db_In                              | B_InList          |   745.9 μs |  9.7656 |      - | 172.82 KB |
| B_EFCore_In                               | B_InList          | 1,169.3 μs | 11.7188 | 5.8594 | 221.89 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       |   174.6 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |   226.5 μs |  4.1504 |      - |  67.81 KB |
| B_Linq2Db_Intersect                       | B_Intersect       |   411.6 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       |   782.7 μs |  7.8125 | 3.9063 | 138.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Join4                            | B_Join4           |   285.6 μs |  0.9766 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           |   455.7 μs |  6.8359 |      - |  116.1 KB |
| B_Linq2Db_Join4                           | B_Join4           |   700.9 μs |  7.8125 |      - | 138.21 KB |
| B_EFCore_Join4                            | B_Join4           | 1,278.7 μs | 13.6719 | 5.8594 | 240.17 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        |   218.5 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        |   321.2 μs |  3.9063 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        |   771.3 μs |  4.8828 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 1,051.3 μs | 11.7188 | 5.8594 | 196.58 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    |   273.8 μs |  0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    |   548.2 μs |  8.7891 |      - | 147.58 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    |   688.9 μs |  4.8828 |      - |  84.69 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |   141.7 μs |  1.7090 |      - |  29.53 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |   143.3 μs |  1.7090 |      - |  28.67 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |   148.4 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions |   198.9 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions |   325.4 μs |  2.4414 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions |   527.4 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions |   694.7 μs |  6.8359 | 2.9297 | 127.43 KB |
| B_EFCore_Contains                         | B_StringFunctions |   726.9 μs |  7.8125 | 3.9063 | 136.18 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |   142.3 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_Udf                              | B_Udf             |   151.3 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             |   524.1 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             |   703.0 μs |  6.8359 | 2.9297 | 127.43 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          |   311.1 μs |  2.4414 |      - |  41.25 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          |   311.4 μs |  2.4414 |      - |  40.24 KB |
| B_Dapper_SumOver                          | B_Window          |   339.6 μs |  0.4883 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          |   339.9 μs |  0.4883 |      - |  15.31 KB |
| B_Linq2Db_RowNumber                       | B_Window          |   692.6 μs |  2.9297 |      - |  59.54 KB |
| B_Linq2Db_SumOver                         | B_Window          |   699.9 μs |  2.9297 |      - |   57.9 KB |
