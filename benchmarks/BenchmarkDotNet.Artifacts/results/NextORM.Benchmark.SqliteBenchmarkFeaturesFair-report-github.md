```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V45 4.21GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.101
  [Host] : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

Job=ShortRun  Toolchain=InProcessEmitToolchain  IterationCount=3  
LaunchCount=1  WarmupCount=3  

```
| Method                          | Categories        | Mean      | Gen0   | Gen1   | Allocated |
|-------------------------------- |------------------ |----------:|-------:|-------:|----------:|
| A_Nextorm_Prepared_CaseWhen     | A_CaseWhen        |  70.69 μs | 0.3662 |      - |   6.48 KB |
| A_Linq2Db_Compiled_CaseWhen     | A_CaseWhen        |  95.66 μs | 0.8545 |      - |  15.86 KB |
| A_Dapper_CaseWhen               | A_CaseWhen        |  96.33 μs | 0.7324 |      - |  13.36 KB |
| A_EFCore_Compiled_CaseWhen      | A_CaseWhen        | 196.16 μs | 4.3945 | 2.1973 |  74.61 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Cte          | A_Cte             |  78.63 μs | 0.3662 |      - |   7.34 KB |
| A_Linq2Db_Compiled_Cte          | A_Cte             | 123.82 μs | 0.9766 |      - |  17.66 KB |
| A_Dapper_Cte                    | A_Cte             | 129.60 μs | 0.7324 |      - |  15.63 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Distinct     | A_Distinct        |  81.49 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Distinct               | A_Distinct        | 102.49 μs | 0.8545 |      - |  14.45 KB |
| A_Linq2Db_Compiled_Distinct     | A_Distinct        | 104.10 μs | 0.8545 |      - |  15.86 KB |
| A_EFCore_Compiled_Distinct      | A_Distinct        | 206.42 μs | 4.3945 | 2.1973 |  72.27 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Except       | A_Except          |  84.37 μs | 0.3662 |      - |   6.64 KB |
| A_Dapper_Except                 | A_Except          | 115.66 μs | 0.8545 |      - |   14.3 KB |
| A_Linq2Db_Compiled_Except       | A_Except          | 124.76 μs | 0.9766 |      - |  16.72 KB |
| A_EFCore_Compiled_Except        | A_Except          | 231.65 μs | 4.8828 | 2.4414 |  83.75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_ListContains | A_InList          |  91.27 μs | 0.8545 |      - |  14.92 KB |
| A_Nextorm_Prepared_In           | A_InList          |  92.23 μs | 0.8545 |      - |  14.92 KB |
| A_Dapper_In                     | A_InList          | 109.47 μs | 0.7324 |      - |  12.58 KB |
| A_Linq2Db_Compiled_In           | A_InList          | 161.99 μs | 8.3008 |      - | 136.33 KB |
| A_EFCore_Compiled_In            | A_InList          | 246.30 μs | 8.5449 | 4.1504 | 143.36 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Intersect    | A_Intersect       |  77.28 μs | 0.3662 |      - |   6.49 KB |
| A_Dapper_Intersect              | A_Intersect       | 104.40 μs | 0.7324 |      - |  12.81 KB |
| A_Linq2Db_Compiled_Intersect    | A_Intersect       | 112.52 μs | 0.9766 |      - |  16.25 KB |
| A_EFCore_Compiled_Intersect     | A_Intersect       | 214.33 μs | 4.3945 | 2.1973 |     75 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Join4        | A_Join4           | 100.67 μs | 0.6104 |      - |  10.31 KB |
| A_Linq2Db_Compiled_Join4        | A_Join4           | 143.47 μs | 1.2207 |      - |  20.63 KB |
| A_Dapper_Join4                  | A_Join4           | 158.66 μs | 1.2207 |      - |  20.16 KB |
| A_EFCore_Compiled_Join4         | A_Join4           | 247.97 μs | 4.8828 | 2.4414 |  80.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_LeftJoin     | A_LeftJoin        |  98.37 μs | 0.6104 |      - |  11.64 KB |
| A_Dapper_LeftJoin               | A_LeftJoin        | 131.76 μs | 1.2207 |      - |  22.11 KB |
| A_Linq2Db_Compiled_LeftJoin     | A_LeftJoin        | 137.15 μs | 1.2207 |      - |  23.13 KB |
| A_EFCore_Compiled_LeftJoin      | A_LeftJoin        | 224.14 μs | 5.6152 | 2.6855 |  94.84 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_RecursiveCte | A_RecursiveCte    |  89.81 μs | 0.3662 |      - |   6.56 KB |
| A_Dapper_RecursiveCte           | A_RecursiveCte    | 135.39 μs | 0.7324 |      - |  15.24 KB |
| A_Linq2Db_Compiled_RecursiveCte | A_RecursiveCte    | 137.88 μs | 0.9766 |      - |  17.74 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Contains     | A_StringFunctions |  70.61 μs | 0.3662 |      - |   6.41 KB |
| A_Nextorm_Prepared_ToUpper      | A_StringFunctions |  71.45 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_ToUpper                | A_StringFunctions |  90.06 μs | 0.7324 |      - |  12.74 KB |
| A_Linq2Db_Compiled_ToUpper      | A_StringFunctions |  91.46 μs | 0.9766 |      - |  16.33 KB |
| A_Linq2Db_Compiled_Contains     | A_StringFunctions |  98.04 μs | 0.9766 |      - |  16.09 KB |
| A_Dapper_Contains               | A_StringFunctions | 116.32 μs | 0.9766 |      - |  17.11 KB |
| A_EFCore_Compiled_ToUpper       | A_StringFunctions | 181.04 μs | 4.1504 | 1.9531 |  70.55 KB |
| A_EFCore_Compiled_Contains      | A_StringFunctions | 185.71 μs | 4.1504 | 1.9531 |  70.31 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_Udf          | A_Udf             |  73.74 μs | 0.3662 |      - |   6.72 KB |
| A_Dapper_Udf                    | A_Udf             |  92.32 μs | 0.7324 |      - |  12.73 KB |
| A_Linq2Db_Compiled_Udf          | A_Udf             |  93.39 μs | 0.9766 |      - |  16.33 KB |
| A_EFCore_Compiled_Udf           | A_Udf             | 194.47 μs | 4.1504 | 1.9531 |  70.55 KB |
|                                 |                   |           |        |        |           |
| A_Nextorm_Prepared_SumOver      | A_Window          |  97.23 μs | 0.3662 |      - |   7.74 KB |
| A_Nextorm_Prepared_RowNumber    | A_Window          |  98.62 μs | 0.3662 |      - |   7.89 KB |
| A_Dapper_RowNumber              | A_Window          | 141.16 μs | 0.7324 |      - |  15.31 KB |
| A_Linq2Db_Compiled_SumOver      | A_Window          | 141.54 μs | 0.9766 |      - |  17.34 KB |
| A_Dapper_SumOver                | A_Window          | 141.87 μs | 0.7324 |      - |  15.39 KB |
| A_Linq2Db_Compiled_RowNumber    | A_Window          | 144.23 μs | 0.9766 |      - |  17.27 KB |
