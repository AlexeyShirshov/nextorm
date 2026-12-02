```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.22GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean       | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |-----------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |   124.7 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |   146.0 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |   252.6 μs |  1.9531 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        |   601.2 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Cte                              | B_Cte             |   227.7 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             |   468.5 μs |  7.3242 |      - | 125.63 KB |
| B_Linq2Db_Cte                             | B_Cte             |   600.7 μs |  4.8828 |      - |  91.33 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        |   177.5 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |   183.1 μs |  2.1973 |      - |  38.28 KB |
| B_Linq2Db_Distinct                        | B_Distinct        |   314.8 μs |  1.9531 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        |   679.3 μs |  6.8359 | 2.9297 | 116.96 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Except                           | B_Except          |   182.7 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |   221.6 μs |  4.1504 |      - |  67.97 KB |
| B_Linq2Db_Except                          | B_Except          |   408.8 μs |  2.9297 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          |   786.7 μs |  8.7891 | 3.9063 | 147.35 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_In                               | B_InList          |   193.0 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          |   414.0 μs |  5.3711 |      - |  95.63 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          |   436.4 μs |  5.8594 |      - |  97.58 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          |   439.7 μs |  4.8828 |      - |  86.49 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          |   458.4 μs |  5.3711 |      - |  87.81 KB |
| B_Linq2Db_In                              | B_InList          |   747.0 μs |  9.7656 |      - | 172.82 KB |
| B_EFCore_In                               | B_InList          | 1,168.8 μs | 11.7188 | 5.8594 | 222.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       |   169.9 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |   218.4 μs |  4.1504 |      - |  67.81 KB |
| B_Linq2Db_Intersect                       | B_Intersect       |   390.7 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       |   771.2 μs |  7.8125 | 3.9063 | 138.05 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_Join4                            | B_Join4           |   279.0 μs |  0.9766 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           |   448.8 μs |  6.8359 |      - | 116.88 KB |
| B_Linq2Db_Join4                           | B_Join4           |   700.9 μs |  7.8125 |      - | 138.21 KB |
| B_EFCore_Join4                            | B_Join4           | 1,269.4 μs | 13.6719 | 5.8594 | 240.47 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        |   220.8 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        |   307.7 μs |  3.9063 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        |   753.1 μs |  4.8828 |      - |  90.63 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 1,046.8 μs | 11.7188 | 5.8594 | 196.58 KB |
|                                           |                   |            |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    |   263.0 μs |  0.4883 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    |   529.6 μs |  8.7891 |      - | 146.33 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    |   665.2 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |   138.1 μs |  1.7090 |      - |  28.13 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |   141.2 μs |  1.7090 |      - |  28.67 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |   147.5 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions |   198.4 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions |   329.6 μs |  2.4414 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions |   516.1 μs |  3.9063 |      - |  67.82 KB |
| B_EFCore_ToUpper                          | B_StringFunctions |   704.7 μs |  6.8359 | 2.9297 | 127.43 KB |
| B_EFCore_Contains                         | B_StringFunctions |   725.3 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |   144.3 μs |  1.7090 |      - |  28.99 KB |
| B_Dapper_Udf                              | B_Udf             |   147.6 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             |   516.0 μs |  3.9063 |      - |  67.82 KB |
| B_EFCore_Udf                              | B_Udf             |   703.5 μs |  6.8359 | 2.9297 | 127.43 KB |
|                                           |                   |            |         |        |           |
| B_Nextorm_Cached_RowNumber                | B_Window          |   314.7 μs |  2.4414 |      - |  40.24 KB |
| B_Nextorm_Cached_SumOver                  | B_Window          |   314.8 μs |  2.4414 |      - |  41.25 KB |
| B_Dapper_SumOver                          | B_Window          |   327.8 μs |  0.4883 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          |   331.8 μs |  0.4883 |      - |  15.31 KB |
| B_Linq2Db_RowNumber                       | B_Window          |   676.1 μs |  2.9297 |      - |  59.54 KB |
| B_Linq2Db_SumOver                         | B_Window          |   684.5 μs |  2.9297 |      - |   57.9 KB |
