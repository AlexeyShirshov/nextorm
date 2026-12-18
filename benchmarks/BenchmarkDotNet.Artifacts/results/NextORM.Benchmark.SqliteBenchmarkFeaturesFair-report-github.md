```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon Platinum 8370C CPU 2.80GHz (Max: 2.78GHz), 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  51.63 μs | 0.2441 |      - |   6.48 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        | 103.17 μs | 0.4883 |      - |  13.36 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        | 107.31 μs | 0.6104 |      - |  15.86 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 312.11 μs | 2.9297 | 0.9766 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  59.25 μs | 0.2441 |      - |   7.34 KB |
| A_Dapper_Cte                    | A_Cte             | 164.23 μs | 0.4883 |      - |  15.63 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 167.91 μs | 0.4883 |      - |  17.66 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  70.39 μs | 0.2441 |      - |   6.49 KB |
| A_Dapper_Distinct               | A_Distinct        | 126.33 μs | 0.4883 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        | 128.20 μs | 0.4883 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 350.44 μs | 2.9297 | 1.4648 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  73.57 μs | 0.2441 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 138.93 μs | 0.4883 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 160.92 μs | 0.4883 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 383.73 μs | 2.9297 | 1.4648 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_In           | A_InList          |  85.83 μs | 0.4883 |      - |  14.92 KB |
| A_Nextorm_Prepared_ListContains | A_InList          |  86.03 μs | 0.4883 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 134.17 μs | 0.4883 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 311.83 μs | 5.3711 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 465.62 μs | 5.3711 | 2.4414 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  62.37 μs | 0.2441 |      - |   6.49 KB |
| A_Dapper_Intersect              | A_Intersect       | 123.69 μs | 0.4883 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 146.84 μs | 0.4883 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 369.20 μs | 2.9297 | 1.4648 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           |  96.01 μs | 0.3662 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 198.04 μs | 0.7324 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 224.65 μs | 0.7324 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 424.52 μs | 2.9297 | 1.4648 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  95.96 μs | 0.3662 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 170.38 μs | 0.7324 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 173.19 μs | 0.7324 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 371.18 μs | 3.4180 | 1.4648 |  94.85 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  86.05 μs | 0.2441 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 196.37 μs | 0.4883 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 211.56 μs | 0.4883 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  49.26 μs | 0.2441 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  49.76 μs | 0.2441 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  98.10 μs | 0.4883 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions | 104.05 μs | 0.6104 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions | 112.75 μs | 0.6104 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 144.55 μs | 0.4883 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 306.39 μs | 2.4414 | 0.9766 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 326.02 μs | 2.4414 | 0.9766 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  50.07 μs | 0.2441 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  98.85 μs | 0.4883 |      - |  12.74 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             | 105.31 μs | 0.6104 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 307.12 μs | 2.4414 | 0.9766 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          | 106.85 μs | 0.2441 |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          | 108.48 μs | 0.2441 |      - |   7.89 KB |
| A_Dapper_SumOver                | A_Window          | 236.62 μs | 0.4883 |      - |  15.39 KB |
| A_Dapper_RowNumber              | A_Window          | 240.81 μs | 0.4883 |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 247.19 μs | 0.4883 |      - |  17.35 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 248.80 μs | 0.4883 |      - |  17.27 KB |
