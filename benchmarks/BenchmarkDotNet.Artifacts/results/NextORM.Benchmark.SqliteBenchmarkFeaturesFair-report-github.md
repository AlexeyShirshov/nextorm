```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host] : .NET 11.0.0 (11.0.0, 11.0.26.53018), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  46.92 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  81.90 μs | 0.1221 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        |  85.20 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 252.43 μs | 0.4883 |      - |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  54.25 μs | 0.0610 |      - |   7.34 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 132.05 μs |      - |      - |  17.66 KB |
| A_Dapper_Cte                    | A_Cte             | 132.26 μs |      - |      - |  15.63 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  62.47 μs |      - |      - |   6.49 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        |  97.70 μs | 0.1221 |      - |  15.86 KB |
| A_Dapper_Distinct               | A_Distinct        |  99.02 μs | 0.1221 |      - |  14.45 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 271.46 μs | 0.4883 |      - |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  67.53 μs |      - |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 113.81 μs | 0.1221 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 128.78 μs |      - |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 333.85 μs | 0.9766 | 0.4883 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ListContains | A_InList          |  75.90 μs | 0.1221 |      - |  14.92 KB |
| A_Nextorm_Prepared_In           | A_InList          |  76.89 μs | 0.1221 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 104.49 μs | 0.1221 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 195.39 μs | 1.4648 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 366.40 μs | 1.4648 | 0.4883 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  56.36 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_Intersect              | A_Intersect       |  99.77 μs | 0.1221 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 114.58 μs | 0.1221 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 285.98 μs | 0.4883 |      - |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  95.34 μs | 0.1221 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 167.50 μs | 0.2441 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 198.77 μs | 0.2441 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 371.18 μs | 0.9766 | 0.4883 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  89.46 μs | 0.1221 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 143.17 μs | 0.2441 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 147.38 μs | 0.2441 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 332.19 μs | 0.9766 | 0.4883 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  74.96 μs |      - |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 152.83 μs |      - |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 158.79 μs |      - |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  44.56 μs | 0.0610 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  45.03 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  77.33 μs | 0.1221 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  82.43 μs | 0.1221 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  86.93 μs | 0.1221 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 111.75 μs | 0.1221 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 246.45 μs | 0.4883 |      - |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 254.56 μs | 0.4883 |      - |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  45.20 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  76.06 μs | 0.1221 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  81.03 μs | 0.1221 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 251.91 μs | 0.4883 |      - |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          |  94.32 μs |      - |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          |  95.50 μs |      - |      - |   7.89 KB |
| A_Dapper_SumOver                | A_Window          | 173.71 μs |      - |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 176.46 μs |      - |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 177.48 μs |      - |      - |  17.34 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 178.86 μs |      - |      - |  17.27 KB |
