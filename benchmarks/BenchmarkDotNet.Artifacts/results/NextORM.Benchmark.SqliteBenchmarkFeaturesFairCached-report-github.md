```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.13GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                                    | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|------------------------------------------ |------------------ |----------:|-------:|-------:|----------:|
| B_Nextorm_Cached_CaseWhen                 | B_CaseWhen        |  49.12 μs | 0.2441 |      - |  20.55 KB |
| B_Dapper_CaseWhen                         | B_CaseWhen        |  62.24 μs | 0.1221 |      - |  13.36 KB |
| B_Linq2Db_CaseWhen                        | B_CaseWhen        |  87.33 μs | 0.3662 |      - |  37.74 KB |
| B_EFCore_CaseWhen                         | B_CaseWhen        | 249.56 μs | 0.9766 |      - | 114.61 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Cte                              | B_Cte             |  99.90 μs | 0.1221 |      - |  15.63 KB |
| B_Nextorm_Cached_Cte                      | B_Cte             | 157.24 μs | 1.4648 |      - | 125.63 KB |
| B_Linq2Db_Cte                             | B_Cte             | 193.34 μs | 0.9766 |      - |  90.16 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Distinct                 | B_Distinct        |  69.97 μs | 0.3662 |      - |  38.28 KB |
| B_Dapper_Distinct                         | B_Distinct        |  72.30 μs | 0.1221 |      - |  14.45 KB |
| B_Linq2Db_Distinct                        | B_Distinct        | 100.69 μs | 0.3662 |      - |  38.75 KB |
| B_EFCore_Distinct                         | B_Distinct        | 269.71 μs | 0.9766 | 0.4883 | 116.96 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Except                           | B_Except          |  86.13 μs | 0.1221 |      - |   14.3 KB |
| B_Nextorm_Cached_Except                   | B_Except          |  96.19 μs | 0.7324 |      - |  67.97 KB |
| B_Linq2Db_Except                          | B_Except          | 141.45 μs | 0.4883 |      - |  50.08 KB |
| B_EFCore_Except                           | B_Except          | 342.77 μs | 1.4648 | 0.4883 | 147.35 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_In                               | B_InList          |  78.90 μs | 0.1221 |      - |  12.58 KB |
| B_Nextorm_Cached_In_AtIn_Captured         | B_InList          | 132.61 μs | 0.9766 |      - |  96.72 KB |
| B_Nextorm_Cached_In_ListContains_Captured | B_InList          | 138.08 μs | 0.9766 |      - |  98.67 KB |
| B_Nextorm_Cached_In_AtIn_Inline           | B_InList          | 145.31 μs | 0.9766 |      - |  87.58 KB |
| B_Nextorm_Cached_In_ListContains_Inline   | B_InList          | 148.03 μs | 0.9766 |      - |  88.91 KB |
| B_Linq2Db_In                              | B_InList          | 200.77 μs | 1.9531 |      - | 172.81 KB |
| B_EFCore_In                               | B_InList          | 416.79 μs | 2.4414 | 0.9766 | 221.57 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Intersect                        | B_Intersect       |  76.02 μs | 0.1221 |      - |  12.81 KB |
| B_Nextorm_Cached_Intersect                | B_Intersect       |  86.77 μs | 0.7324 |      - |  67.81 KB |
| B_Linq2Db_Intersect                       | B_Intersect       | 133.84 μs | 0.4883 |      - |  50.78 KB |
| B_EFCore_Intersect                        | B_Intersect       | 328.79 μs | 1.4648 | 0.4883 | 138.05 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_Join4                            | B_Join4           | 149.70 μs | 0.2441 |      - |  20.16 KB |
| B_Nextorm_Cached_Join4                    | B_Join4           | 183.67 μs | 1.2207 |      - | 117.19 KB |
| B_Linq2Db_Join4                           | B_Join4           | 272.94 μs | 1.4648 |      - | 141.17 KB |
| B_EFCore_Join4                            | B_Join4           | 594.43 μs | 2.9297 | 0.9766 | 243.37 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_LeftJoin                         | B_LeftJoin        | 107.61 μs | 0.2441 |      - |  22.11 KB |
| B_Nextorm_Cached_LeftJoin                 | B_LeftJoin        | 124.06 μs | 0.7324 |      - |   66.8 KB |
| B_Linq2Db_LeftJoin                        | B_LeftJoin        | 233.65 μs | 0.9766 |      - |  89.38 KB |
| B_EFCore_LeftJoin                         | B_LeftJoin        | 428.65 μs | 1.9531 | 0.9766 | 198.83 KB |
|                                           |                   |           |        |        |           |
| B_Dapper_RecursiveCte                     | B_RecursiveCte    | 112.75 μs | 0.1221 |      - |  15.24 KB |
| B_Nextorm_Cached_RecursiveCte             | B_RecursiveCte    | 194.99 μs | 1.7090 |      - | 146.33 KB |
| B_Linq2Db_RecursiveCte                    | B_RecursiveCte    | 211.83 μs | 0.9766 |      - |  83.91 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_ToUpper                  | B_StringFunctions |  54.71 μs | 0.3052 |      - |  28.67 KB |
| B_Nextorm_Cached_Contains                 | B_StringFunctions |  54.82 μs | 0.3052 |      - |  29.22 KB |
| B_Dapper_ToUpper                          | B_StringFunctions |  56.94 μs | 0.1221 |      - |  12.73 KB |
| B_Dapper_Contains                         | B_StringFunctions |  83.02 μs | 0.1221 |      - |  17.11 KB |
| B_Linq2Db_Contains                        | B_StringFunctions | 104.19 μs | 0.4883 |      - |  47.42 KB |
| B_Linq2Db_ToUpper                         | B_StringFunctions | 140.21 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_ToUpper                          | B_StringFunctions | 291.03 μs | 1.4648 | 0.4883 | 127.42 KB |
| B_EFCore_Contains                         | B_StringFunctions | 300.40 μs | 1.4648 | 0.4883 | 135.86 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_Udf                      | B_Udf             |  54.76 μs | 0.3052 |      - |  28.98 KB |
| B_Dapper_Udf                              | B_Udf             |  57.17 μs | 0.1221 |      - |  12.73 KB |
| B_Linq2Db_Udf                             | B_Udf             | 141.36 μs | 0.7324 |      - |  66.33 KB |
| B_EFCore_Udf                              | B_Udf             | 290.49 μs | 1.4648 | 0.4883 | 127.42 KB |
|                                           |                   |           |        |        |           |
| B_Nextorm_Cached_SumOver                  | B_Window          | 115.98 μs | 0.4883 |      - |  41.25 KB |
| B_Nextorm_Cached_RowNumber                | B_Window          | 117.09 μs | 0.4883 |      - |  40.24 KB |
| B_Dapper_SumOver                          | B_Window          | 129.04 μs |      - |      - |  15.39 KB |
| B_Dapper_RowNumber                        | B_Window          | 130.12 μs |      - |      - |  15.31 KB |
| B_Linq2Db_SumOver                         | B_Window          | 196.62 μs | 0.4883 |      - |  59.06 KB |
| B_Linq2Db_RowNumber                       | B_Window          | 198.74 μs | 0.4883 |      - |  59.53 KB |
