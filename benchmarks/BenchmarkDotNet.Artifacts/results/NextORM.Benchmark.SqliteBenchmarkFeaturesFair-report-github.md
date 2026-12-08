```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 2.70GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  35.38 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  61.89 μs | 0.1221 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        |  63.83 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 201.74 μs | 0.7324 | 0.4883 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  40.78 μs | 0.0610 |      - |   7.34 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             |  99.79 μs | 0.1221 |      - |  17.66 KB |
| A_Dapper_Cte                    | A_Cte             |  99.87 μs | 0.1221 |      - |  15.63 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  46.74 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_Distinct               | A_Distinct        |  72.15 μs | 0.1221 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        |  72.85 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 211.36 μs | 0.7324 | 0.4883 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  49.56 μs | 0.0610 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          |  86.82 μs | 0.1221 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          |  98.03 μs | 0.1221 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 252.54 μs | 0.9766 | 0.4883 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ListContains | A_InList          |  57.24 μs | 0.1221 |      - |  14.92 KB |
| A_Nextorm_Prepared_In           | A_InList          |  57.74 μs | 0.1221 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          |  78.51 μs | 0.1221 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 150.87 μs | 1.4648 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 280.31 μs | 1.4648 | 0.4883 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  42.61 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_Intersect              | A_Intersect       |  75.50 μs | 0.1221 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       |  87.12 μs | 0.1221 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 229.86 μs | 0.7324 | 0.2441 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  68.38 μs | 0.1221 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 125.36 μs | 0.2441 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 148.66 μs | 0.2441 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 290.36 μs | 0.9766 | 0.4883 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  66.26 μs | 0.1221 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 106.67 μs | 0.2441 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 110.53 μs | 0.2441 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 255.98 μs | 0.9766 | 0.4883 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  57.20 μs | 0.0610 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 113.86 μs | 0.1221 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 119.11 μs | 0.1221 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  32.99 μs | 0.0610 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  33.72 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  56.78 μs | 0.1221 |      - |  12.73 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  61.78 μs | 0.1221 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  66.14 μs | 0.1221 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions |  82.88 μs | 0.1221 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 202.45 μs | 0.7324 | 0.2441 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 203.61 μs | 0.7324 | 0.2441 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  33.69 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  57.10 μs | 0.1221 |      - |  12.73 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  61.83 μs | 0.1221 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 191.83 μs | 0.7324 | 0.2441 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          |  71.59 μs |      - |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          |  72.55 μs |      - |      - |   7.89 KB |
| A_Dapper_SumOver                | A_Window          | 129.33 μs |      - |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 130.19 μs |      - |      - |  15.31 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 134.51 μs |      - |      - |  17.27 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 135.51 μs |      - |      - |  17.34 KB |
