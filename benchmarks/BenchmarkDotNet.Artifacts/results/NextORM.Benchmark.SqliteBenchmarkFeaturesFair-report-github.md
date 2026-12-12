```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6973P-C 4.01GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  37.20 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  61.13 μs | 0.1221 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        |  64.72 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 202.40 μs | 0.7324 | 0.4883 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  41.17 μs | 0.0610 |      - |   7.34 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             |  99.44 μs | 0.1221 |      - |  17.66 KB |
| A_Dapper_Cte                    | A_Cte             | 102.59 μs | 0.1221 |      - |  15.63 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  48.70 μs | 0.0610 |      - |   6.48 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        |  71.34 μs | 0.1221 |      - |  15.86 KB |
| A_Dapper_Distinct               | A_Distinct        |  77.12 μs | 0.1221 |      - |  14.45 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 222.51 μs | 0.7324 | 0.4883 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  51.00 μs | 0.0610 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          |  88.43 μs | 0.1221 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 101.65 μs | 0.1221 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 251.03 μs | 0.9766 | 0.4883 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ListContains | A_InList          |  55.64 μs | 0.1221 |      - |  14.92 KB |
| A_Nextorm_Prepared_In           | A_InList          |  58.72 μs | 0.1221 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          |  76.84 μs | 0.1221 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 150.50 μs | 1.4648 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 270.91 μs | 1.4648 | 0.4883 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  41.17 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_Intersect              | A_Intersect       |  74.68 μs | 0.1221 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       |  90.64 μs | 0.1221 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 226.79 μs | 0.7324 | 0.2441 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  71.18 μs | 0.1221 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 129.22 μs | 0.2441 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 146.55 μs | 0.2441 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 297.30 μs | 0.9766 | 0.4883 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  67.36 μs | 0.1221 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 105.16 μs | 0.2441 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 111.67 μs | 0.2441 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 248.74 μs | 0.9766 | 0.4883 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  55.68 μs | 0.0610 |      - |   6.56 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 114.77 μs |      - |      - |  17.74 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 125.16 μs | 0.1221 |      - |  15.24 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  34.17 μs | 0.0610 |      - |   6.72 KB |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  35.20 μs | 0.0610 |      - |   6.41 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  58.93 μs | 0.1221 |      - |  12.73 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  60.52 μs | 0.1221 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  65.35 μs | 0.1221 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions |  80.47 μs | 0.1221 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 189.22 μs | 0.7324 | 0.2441 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 199.94 μs | 0.7324 | 0.2441 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  35.35 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  55.27 μs | 0.1221 |      - |  12.73 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  62.31 μs | 0.1221 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 188.42 μs | 0.7324 | 0.2441 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RowNumber    | A_Window          |  72.91 μs |      - |      - |   7.89 KB |
| A_Nextorm_Prepared_SumOver      | A_Window          |  73.21 μs |      - |      - |   7.74 KB |
| A_Dapper_SumOver                | A_Window          | 124.48 μs |      - |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 128.02 μs |      - |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 129.04 μs |      - |      - |  17.34 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 134.55 μs |      - |      - |  17.27 KB |
