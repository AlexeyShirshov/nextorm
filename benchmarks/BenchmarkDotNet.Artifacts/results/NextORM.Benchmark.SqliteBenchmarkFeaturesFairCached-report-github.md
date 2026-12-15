```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.60GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean       | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |-----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |   128.5 μs |  1.2207 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |   149.2 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |   262.4 μs |  1.9531 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        |   611.9 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Cte                              | B_Cte             |   230.5 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             |   511.2 μs |  7.8125 |      - | 131.34 KB |
| B_Linq2Db_Cte                             | B_Cte             |   619.7 μs |  4.8828 |      - |  91.57 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        |   190.4 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |   200.7 μs |  2.1973 |      - |  39.06 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |   310.9 μs |  1.9531 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        |   686.9 μs |  6.8359 | 2.9297 | 116.96 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Except                           | B_Except          |   183.5 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |   241.2 μs |  4.1504 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          |   404.9 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          |   804.2 μs |  8.7891 | 3.9063 | 147.35 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_In                               | B_InList          |   197.4 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          |   471.6 μs |  5.8594 |      - | 103.53 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          |   489.1 μs |  5.8594 |      - | 100.63 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          |   498.1 μs |  4.8828 |      - |  92.36 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          |   517.1 μs |  4.8828 |      - |  89.93 KB |
| B_Linq2Db_In                              | B_InList          |   775.6 μs |  9.7656 |      - |  174.3 KB |
| B_EFCore_In                               | B_InList          | 1,169.3 μs | 11.7188 | 5.8594 | 221.97 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       |   171.0 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |   241.6 μs |  4.1504 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       |   396.4 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       |   773.9 μs |  7.8125 | 3.9063 | 138.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Join4                            | B_Join4           |   282.6 μs |  0.9766 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           |   488.2 μs |  6.8359 |      - | 119.38 KB |
| B_Linq2Db_Join4                           | B_Join4           |   721.6 μs |  7.8125 |      - | 141.96 KB |
| B_EFCore_Join4                            | B_Join4           | 1,276.9 μs | 13.6719 | 3.9063 |  242.5 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        |   219.5 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        |   342.9 μs |  3.9063 |      - |   71.1 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        |   781.6 μs |  4.8828 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 1,071.3 μs | 11.7188 | 5.8594 | 197.83 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    |   261.9 μs |  0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    |   580.6 μs |  8.7891 |      - | 154.15 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    |   683.4 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |   143.5 μs |  1.7090 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |   147.7 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |   148.0 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions |   203.5 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions |   327.2 μs |  2.4414 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions |   519.7 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions |   707.5 μs |  6.8359 | 2.9297 | 127.43 KB |
| B_EFCore_Contains                         | B_StringFunctions |   738.2 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |   144.7 μs |  1.7090 |      - |   29.3 KB |
| B_Dapper_Udf                              | B_Udf             |   148.9 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             |   521.2 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             |   701.7 μs |  6.8359 | 2.9297 | 127.43 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          |   326.5 μs |  2.4414 |      - |  40.47 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          |   327.1 μs |  2.4414 |      - |  42.74 KB |
| B_Dapper_SumOver                          | B_Window          |   328.4 μs |  0.4883 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          |   329.5 μs |  0.4883 |      - |  15.31 KB |
| B_Linq2Db_RowNumber                       | B_Window          |   690.9 μs |  2.9297 |      - |  59.54 KB |
| B_Linq2Db_SumOver                         | B_Window          |   701.0 μs |  2.9297 |      - |   57.9 KB |
