```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.24GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean       | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |-----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |   125.3 μs |  1.2207 |      - |  20.78 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |   146.2 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |   252.1 μs |  1.9531 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        |   607.5 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Cte                              | B_Cte             |   220.3 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             |   489.8 μs |  7.8125 |      - | 130.32 KB |
| B_Linq2Db_Cte                             | B_Cte             |   612.7 μs |  4.8828 |      - |  91.33 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        |   175.8 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |   194.0 μs |  2.1973 |      - |  39.06 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |   316.6 μs |  1.9531 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        |   675.6 μs |  6.8359 | 2.9297 | 116.96 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Except                           | B_Except          |   181.1 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |   235.3 μs |  4.1504 |      - |  71.25 KB |
| B_Linq2Db_Except                          | B_Except          |   400.8 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          |   793.1 μs |  8.7891 | 3.9063 | 147.35 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_In                               | B_InList          |   190.2 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          |   463.8 μs |  6.3477 |      - | 104.08 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          |   468.9 μs |  5.8594 |      - |  99.69 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          |   489.4 μs |  4.8828 |      - |  88.36 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          |   490.2 μs |  5.3711 |      - |  92.28 KB |
| B_Linq2Db_In                              | B_InList          |   737.9 μs |  9.7656 |      - | 172.82 KB |
| B_EFCore_In                               | B_InList          | 1,142.1 μs | 11.7188 | 5.8594 | 220.48 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       |   168.0 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |   226.6 μs |  4.1504 |      - |  71.09 KB |
| B_Linq2Db_Intersect                       | B_Intersect       |   385.0 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       |   768.8 μs |  7.8125 | 3.9063 | 138.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Join4                            | B_Join4           |   274.0 μs |  0.9766 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           |   470.4 μs |  6.8359 |      - |  118.6 KB |
| B_Linq2Db_Join4                           | B_Join4           |   701.0 μs |  7.8125 |      - | 141.02 KB |
| B_EFCore_Join4                            | B_Join4           | 1,256.1 μs | 13.6719 | 5.8594 | 240.41 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        |   210.9 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        |   328.6 μs |  3.9063 |      - |  69.14 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        |   754.6 μs |  4.8828 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 1,052.4 μs | 11.7188 | 5.8594 | 200.72 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    |   265.7 μs |  0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    |   561.8 μs |  8.7891 |      - |  152.9 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    |   681.2 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |   137.0 μs |  1.7090 |      - |  28.44 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |   140.8 μs |  1.7090 |      - |  29.77 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |   142.6 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions |   198.3 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions |   315.6 μs |  2.4414 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions |   501.1 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions |   697.3 μs |  7.8125 | 3.9063 | 128.21 KB |
| B_EFCore_Contains                         | B_StringFunctions |   718.0 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Udf                              | B_Udf             |   142.0 μs |  0.7324 |      - |  12.74 KB |
| B_Nextorm_Cached_Udf                      | B_Udf             |   146.7 μs |  1.7090 |      - |  30.08 KB |
| B_Linq2Db_Udf                             | B_Udf             |   505.7 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             |   696.8 μs |  7.8125 | 3.9063 | 128.21 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          |   314.7 μs |  2.4414 |      - |  41.72 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          |   321.3 μs |  2.4414 |      - |  41.49 KB |
| B_Dapper_SumOver                          | B_Window          |   321.4 μs |  0.4883 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          |   331.1 μs |  0.4883 |      - |  15.32 KB |
| B_Linq2Db_SumOver                         | B_Window          |   670.8 μs |  2.9297 |      - |   57.9 KB |
| B_Linq2Db_RowNumber                       | B_Window          |   677.1 μs |  2.9297 |      - |  59.54 KB |
