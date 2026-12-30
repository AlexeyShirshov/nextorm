```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
INTEL XEON PLATINUM 8573C 3.00GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  48.66 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  85.03 μs | 0.1221 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        |  88.29 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 253.30 μs | 0.4883 |      - |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  56.59 μs | 0.0610 |      - |   7.34 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 135.38 μs |      - |      - |  17.66 KB |
| A_Dapper_Cte                    | A_Cte             | 135.65 μs |      - |      - |  15.63 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  63.99 μs |      - |      - |   6.49 KB |
| A_Dapper_Distinct               | A_Distinct        |  99.01 μs | 0.1221 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        |  99.39 μs | 0.1221 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 273.23 μs | 0.4883 |      - |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  68.14 μs |      - |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 117.66 μs |      - |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 132.40 μs |      - |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 328.24 μs | 0.9766 | 0.4883 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_In           | A_InList          |  80.26 μs | 0.1221 |      - |  14.92 KB |
| A_Nextorm_Prepared_ListContains | A_InList          |  80.33 μs | 0.1221 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 106.96 μs | 0.1221 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 210.51 μs | 1.4648 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 371.55 μs | 1.4648 | 0.4883 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  57.89 μs | 0.0610 |      - |   6.48 KB |
| A_Dapper_Intersect              | A_Intersect       | 105.22 μs | 0.1221 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 117.97 μs |      - |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 292.61 μs | 0.4883 |      - |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  94.54 μs | 0.1221 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 172.88 μs | 0.2441 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 204.45 μs | 0.2441 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 383.66 μs | 0.9766 | 0.4883 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  92.86 μs | 0.1221 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 148.41 μs | 0.2441 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 150.91 μs | 0.2441 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 336.83 μs | 0.9766 | 0.4883 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  77.99 μs |      - |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 154.45 μs |      - |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 163.40 μs |      - |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  45.95 μs | 0.0610 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  46.74 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  79.75 μs | 0.1221 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  84.08 μs | 0.1221 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  90.83 μs | 0.1221 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 116.44 μs | 0.1221 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 255.42 μs | 0.4883 |      - |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 258.56 μs | 0.4883 |      - |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  46.72 μs | 0.0610 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  79.68 μs | 0.1221 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  83.98 μs | 0.1221 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 251.88 μs | 0.4883 |      - |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          |  97.67 μs |      - |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          |  99.59 μs |      - |      - |   7.89 KB |
| A_Dapper_SumOver                | A_Window          | 176.28 μs |      - |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 179.47 μs |      - |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 180.36 μs |      - |      - |  17.34 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 184.45 μs |      - |      - |  17.27 KB |
