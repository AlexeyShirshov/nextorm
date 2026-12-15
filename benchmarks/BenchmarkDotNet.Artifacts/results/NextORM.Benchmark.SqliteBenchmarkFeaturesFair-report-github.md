```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 3.64GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  90.72 μs | 0.3662 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        | 122.36 μs | 0.7324 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        | 127.78 μs | 0.7324 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 235.36 μs | 4.3945 | 1.9531 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  96.48 μs | 0.3662 |      - |   7.34 KB |
| A_Dapper_Cte                    | A_Cte             | 165.75 μs | 0.7324 |      - |  15.63 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 168.40 μs | 0.9766 |      - |  17.66 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        | 102.00 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Distinct               | A_Distinct        | 133.01 μs | 0.7324 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        | 135.13 μs | 0.7324 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 251.52 μs | 4.3945 | 1.9531 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          | 105.83 μs | 0.3662 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 144.62 μs | 0.7324 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 162.93 μs | 0.9766 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 283.09 μs | 4.8828 | 2.4414 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_In           | A_InList          | 113.35 μs | 0.8545 |      - |  14.92 KB |
| A_Nextorm_Prepared_ListContains | A_InList          | 114.01 μs | 0.8545 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 139.82 μs | 0.7324 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 253.95 μs | 8.3008 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 371.28 μs | 8.3008 | 3.9063 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  98.48 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Intersect              | A_Intersect       | 135.25 μs | 0.7324 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 152.47 μs | 0.9766 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 269.44 μs | 4.3945 | 1.9531 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           | 123.79 μs | 0.4883 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 188.28 μs | 1.2207 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 211.03 μs | 1.2207 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 320.99 μs | 4.8828 | 2.4414 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        | 120.03 μs | 0.6104 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 167.95 μs | 1.2207 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 168.56 μs | 1.2207 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 282.24 μs | 5.3711 | 2.4414 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    | 113.34 μs | 0.3662 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 178.87 μs | 0.7324 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 187.24 μs | 0.9766 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  89.24 μs | 0.3662 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  89.64 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions | 118.26 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions | 124.56 μs | 0.9766 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions | 129.47 μs | 0.9766 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 148.09 μs | 0.9766 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 232.55 μs | 4.1504 | 1.9531 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 240.04 μs | 4.1504 | 1.9531 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  89.70 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             | 119.19 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             | 124.25 μs | 0.9766 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 233.23 μs | 4.1504 | 1.9531 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          | 129.01 μs | 0.2441 |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          | 130.00 μs | 0.2441 |      - |   7.89 KB |
| A_Dapper_RowNumber              | A_Window          | 201.16 μs | 0.7324 |      - |  15.31 KB |
| A_Dapper_SumOver                | A_Window          | 207.48 μs | 0.7324 |      - |  15.39 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 217.23 μs | 0.9766 |      - |  17.27 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 217.68 μs | 0.9766 |      - |  17.34 KB |
