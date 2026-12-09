```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.69GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean     | Gen0    | Gen1   | Allocated |
|------------------------------------------ |------------------ |---------:|--------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        | 107.1 μs |  1.2207 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        | 122.8 μs |  0.7324 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        | 154.2 μs |  2.1973 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 325.4 μs |  5.8594 | 1.9531 | 114.62 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Cte                              | B_Cte             | 166.4 μs |  0.7324 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 270.0 μs |  8.3008 |      - | 139.77 KB |
| B_Linq2Db_Cte                             | B_Cte             | 319.0 μs |  5.3711 |      - |  91.33 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Distinct                         | B_Distinct        | 133.6 μs |  0.7324 |      - |  14.45 KB |
| B_Nextorm_Cached_Distinct                 | B_Distinct        | 139.3 μs |  2.4414 |      - |  43.75 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 173.7 μs |  2.1973 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 362.3 μs |  6.8359 | 3.4180 | 116.96 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Except                           | B_Except          | 144.1 μs |  0.7324 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          | 162.3 μs |  4.6387 |      - |  77.03 KB |
| B_Linq2Db_Except                          | B_Except          | 223.6 μs |  2.9297 |      - |  51.25 KB |
| B_EFCore_Except                           | B_Except          | 444.3 μs |  8.7891 | 4.3945 | 147.35 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_In                               | B_InList          | 139.3 μs |  0.7324 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 219.5 μs |  6.1035 |      - | 101.41 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 225.2 μs |  6.1035 |      - | 103.36 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 235.2 μs |  5.6152 |      - |  92.03 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 241.3 μs |  5.6152 |      - |  93.36 KB |
| B_Linq2Db_In                              | B_InList          | 393.0 μs | 10.2539 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 754.5 μs | 12.6953 | 5.8594 | 220.48 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Intersect                        | B_Intersect       | 135.1 μs |  0.7324 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       | 159.4 μs |  4.6387 |      - |  76.88 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 213.8 μs |  2.9297 |      - |  49.61 KB |
| B_EFCore_Intersect                        | B_Intersect       | 429.9 μs |  8.3008 | 3.9063 | 138.05 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_Join4                            | B_Join4           | 211.0 μs |  1.2207 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 275.7 μs |  7.3242 |      - |  125.4 KB |
| B_Linq2Db_Join4                           | B_Join4           | 384.9 μs |  8.3008 |      - | 138.21 KB |
| B_EFCore_Join4                            | B_Join4           | 795.1 μs | 14.6484 | 5.8594 | 244.23 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 167.1 μs |  1.2207 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 201.5 μs |  4.6387 |      - |  75.94 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 375.3 μs |  5.3711 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 614.4 μs | 11.7188 | 5.8594 | 196.57 KB |
|                                           |                   |          |         |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 180.0 μs |  0.7324 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 308.9 μs |  9.7656 |      - | 160.55 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 342.1 μs |  4.8828 |      - |  83.13 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Contains                 | B_StringFunctions | 113.3 μs |  1.7090 |      - |   28.2 KB |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions | 115.1 μs |  1.7090 |      - |  28.75 KB |
| B_Dapper_ToUpper                          | B_StringFunctions | 117.8 μs |  0.7324 |      - |  12.74 KB |
| B_Dapper_Contains                         | B_StringFunctions | 149.3 μs |  0.9766 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 178.9 μs |  2.9297 |      - |  48.52 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 244.9 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 377.5 μs |  7.3242 | 3.4180 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 395.2 μs |  7.8125 | 3.9063 | 134.77 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             | 115.6 μs |  1.7090 |      - |  29.06 KB |
| B_Dapper_Udf                              | B_Udf             | 118.8 μs |  0.7324 |      - |  12.74 KB |
| B_Linq2Db_Udf                             | B_Udf             | 251.2 μs |  3.9063 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 376.0 μs |  7.3242 | 3.4180 | 127.42 KB |
|                                           |                   |          |         |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 185.9 μs |  2.4414 |      - |  41.25 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 191.1 μs |  2.4414 |      - |  40.24 KB |
| B_Dapper_SumOver                          | B_Window          | 209.3 μs |  0.7324 |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 211.5 μs |  0.7324 |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 362.4 μs |  3.4180 |      - |  57.89 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 367.9 μs |  3.4180 |      - |  59.53 KB |
