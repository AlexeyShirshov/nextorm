```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.17GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  76.47 μs | 0.3662 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  96.14 μs | 0.7324 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        | 100.99 μs | 0.8545 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 203.70 μs | 4.3945 | 1.9531 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  79.14 μs | 0.3662 |      - |   7.34 KB |
| A_Dapper_Cte                    | A_Cte             | 126.83 μs | 0.7324 |      - |  15.63 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 131.27 μs | 0.9766 |      - |  17.66 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  85.35 μs | 0.3662 |      - |   6.49 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        | 105.42 μs | 0.8545 |      - |  15.86 KB |
| A_Dapper_Distinct               | A_Distinct        | 105.75 μs | 0.8545 |      - |  14.45 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 206.68 μs | 4.3945 | 2.1973 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  85.86 μs | 0.3662 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 116.95 μs | 0.8545 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 124.52 μs | 0.9766 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 226.40 μs | 4.8828 | 2.4414 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_In           | A_InList          |  93.69 μs | 0.8545 |      - |  14.92 KB |
| A_Nextorm_Prepared_ListContains | A_InList          |  93.83 μs | 0.8545 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 107.97 μs | 0.7324 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 162.28 μs | 8.3008 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 232.53 μs | 8.5449 | 4.1504 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  76.95 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Intersect              | A_Intersect       | 103.05 μs | 0.7324 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 115.94 μs | 0.9766 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 206.57 μs | 4.3945 | 2.1973 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  98.17 μs | 0.6104 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 145.26 μs | 1.2207 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 164.44 μs | 1.2207 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 253.17 μs | 4.8828 | 2.4414 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        | 101.88 μs | 0.6104 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 133.36 μs | 1.2207 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 136.44 μs | 1.2207 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 227.71 μs | 5.6152 | 2.6855 |  94.84 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  92.49 μs | 0.3662 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 138.10 μs | 0.7324 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 144.40 μs | 0.9766 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  71.52 μs | 0.3662 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  72.39 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  93.76 μs | 0.7324 |      - |  12.73 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  96.96 μs | 0.9766 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  99.41 μs | 0.9766 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 112.45 μs | 0.9766 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 186.50 μs | 4.1504 | 1.9531 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 191.72 μs | 4.1504 | 1.9531 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  72.16 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  92.54 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  97.36 μs | 0.9766 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 187.45 μs | 4.1504 | 1.9531 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          | 101.31 μs | 0.3662 |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          | 102.82 μs | 0.3662 |      - |   7.89 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 147.00 μs | 0.9766 |      - |  17.27 KB |
| A_Dapper_RowNumber              | A_Window          | 147.70 μs | 0.7324 |      - |  15.31 KB |
| A_Dapper_SumOver                | A_Window          | 149.38 μs | 0.7324 |      - |  15.39 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 150.07 μs | 0.9766 |      - |  17.34 KB |
