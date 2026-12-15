```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.65GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v3

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  96.49 μs | 0.3662 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        | 151.75 μs | 0.7324 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        | 154.23 μs | 0.7324 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 356.64 μs | 4.3945 | 1.9531 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             | 103.28 μs | 0.3662 |      - |   7.34 KB |
| A_Dapper_Cte                    | A_Cte             | 233.05 μs | 0.7324 |      - |  15.63 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 243.08 μs | 0.9766 |      - |  17.66 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        | 116.99 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Distinct               | A_Distinct        | 182.78 μs | 0.7324 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        | 183.13 μs | 0.7324 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 431.04 μs | 4.3945 | 1.9531 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          | 115.56 μs | 0.3662 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 183.87 μs | 0.7324 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 222.17 μs | 0.9766 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 477.30 μs | 4.8828 | 2.4414 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ListContains | A_InList          | 131.20 μs | 0.7324 |      - |  14.92 KB |
| A_Nextorm_Prepared_In           | A_InList          | 131.77 μs | 0.7324 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 195.16 μs | 0.7324 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 486.06 μs | 8.3008 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 687.93 μs | 7.8125 | 3.9063 | 143.37 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       | 109.79 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Intersect              | A_Intersect       | 173.02 μs | 0.7324 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 206.61 μs | 0.9766 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 454.08 μs | 4.3945 | 1.9531 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           | 139.70 μs | 0.4883 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 260.20 μs | 0.9766 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 284.55 μs | 0.9766 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 534.05 μs | 4.8828 | 1.9531 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        | 135.01 μs | 0.4883 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 216.74 μs | 1.2207 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 223.56 μs | 1.2207 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 472.86 μs | 5.3711 | 2.4414 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    | 131.16 μs | 0.2441 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 273.77 μs | 0.4883 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 289.01 μs | 0.9766 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  94.82 μs | 0.3662 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  95.16 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions | 150.12 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions | 159.79 μs | 0.9766 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions | 169.01 μs | 0.9766 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 206.28 μs | 0.9766 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 382.68 μs | 3.9063 | 1.9531 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 393.00 μs | 3.9063 | 1.9531 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  95.94 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             | 152.11 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             | 159.38 μs | 0.9766 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 374.56 μs | 3.9063 | 1.9531 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          | 156.23 μs | 0.2441 |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          | 157.15 μs | 0.2441 |      - |   7.89 KB |
| A_Dapper_SumOver                | A_Window          | 345.14 μs | 0.4883 |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 347.32 μs | 0.4883 |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 354.50 μs | 0.9766 |      - |  17.35 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 361.40 μs | 0.9766 |      - |  17.27 KB |
