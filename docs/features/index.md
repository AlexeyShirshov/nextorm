# Feature catalog

Look up a feature by name or stable code. The catalog covers **97 features**.
The description explains the behavior, the guide shows how to use it, and the
code links to its support row for all 12 providers in the [feature matrix](feature-matrix.md).

[Provider feature registry](provider-registry.md) · [Русская версия](../ru/features/index.md)

## Query composition

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="qcc-001"></a>[`QCC-001`](feature-matrix.md#qcc-001) | `Where` filter that compares a property to a value | Keeps rows whose mapped property satisfies a comparison with a value. | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-002"></a>[`QCC-002`](feature-matrix.md#qcc-002) | Filter using `??` on a nullable property | Substitutes a fallback for `null` when evaluating a filter. | [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003"></a>[`QCC-003`](feature-matrix.md#qcc-003) | `Select` projection of mapped properties | Reads selected source properties into the query result. | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004"></a>[`QCC-004`](feature-matrix.md#qcc-004) | `OrderBy` on a mapped field | Orders the result by the value of a mapped field. | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005"></a>[`QCC-005`](feature-matrix.md#qcc-005) | Pagination with `Offset` and `Limit` | Skips a specified number of rows and limits the page size. | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006"></a>[`QCC-006`](feature-matrix.md#qcc-006) | `INNER JOIN` | Returns pairs of rows that satisfy the join condition. | [Inner join](../guide/04-joins.md#inner-join) |
| <a id="qcc-007"></a>[`QCC-007`](feature-matrix.md#qcc-007) | `LEFT JOIN` | Keeps all left rows, even when there is no match on the right. | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-008"></a>[`QCC-008`](feature-matrix.md#qcc-008) | `RIGHT JOIN` | Keeps all right rows, even when there is no match on the left. | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-009"></a>[`QCC-009`](feature-matrix.md#qcc-009) | `FULL JOIN` | Returns matching pairs and keeps unmatched rows from both sides. | [Outer joins](../guide/04-joins.md#outer-joins) |
| <a id="qcc-010"></a>[`QCC-010`](feature-matrix.md#qcc-010) | `CROSS JOIN` | Forms every pair of rows from two sources. | [Cross join](../guide/04-joins.md#cross-join) |
| <a id="qcc-011"></a>[`QCC-011`](feature-matrix.md#qcc-011) | Group by a field and count rows in each group | Returns the row count for each distinct group key. | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012"></a>[`QCC-012`](feature-matrix.md#qcc-012) | Non-recursive CTE (`With`) | Declares a named table expression for use in the same statement. | [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte) |
| <a id="qcc-013"></a>[`QCC-013`](feature-matrix.md#qcc-013) | Typed recursive CTE (`AsRecursiveCte`) | Builds a recursive table expression from an anchor and a recursive member. | [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| <a id="qcc-014"></a>[`QCC-014`](feature-matrix.md#qcc-014) | `Union` of two compatible queries | Combines two compatible query results and removes duplicate rows. | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-015"></a>[`QCC-015`](feature-matrix.md#qcc-015) | `INTERSECT ALL` / `EXCEPT ALL` | Preserves row multiplicity: intersection takes the smaller count; difference subtracts the right count from the left, down to zero. | [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| <a id="qcc-016"></a>[`QCC-016`](feature-matrix.md#qcc-016) | `ROW_NUMBER()` with an `OVER` clause | Numbers rows in the order specified for each window partition. | [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| <a id="qcc-017"></a>[`QCC-017`](feature-matrix.md#qcc-017) | Named windows (`WINDOW`) | Lets multiple window functions refer to the same named window definition. | [Named windows](../guide/11-window-functions.md#named-windows) |
| <a id="qcc-018"></a>[`QCC-018`](feature-matrix.md#qcc-018) | Nearest-vector search with `VectorSearch` | Finds rows with vectors closest to a query vector under the selected distance metric. | [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |
| <a id="qcc-019"></a>[`QCC-019`](feature-matrix.md#qcc-019) | `UnionAll` | Combines two compatible query results without removing duplicate rows. | [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall) |
| <a id="qcc-020"></a>[`QCC-020`](feature-matrix.md#qcc-020) | `Intersect` | Returns distinct rows that occur in both results. | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-021"></a>[`QCC-021`](feature-matrix.md#qcc-021) | `Except` | Returns distinct left rows that are absent from the right result. | [Intersect and Except](../guide/08-set-operations.md#intersect-and-except) |
| <a id="qcc-022"></a>[`QCC-022`](feature-matrix.md#qcc-022) | `UnionBy` | Keeps one row per key, preferring the left side. | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-023"></a>[`QCC-023`](feature-matrix.md#qcc-023) | `IntersectBy` | Keeps one left row per key that occurs on the right. | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| <a id="qcc-024"></a>[`QCC-024`](feature-matrix.md#qcc-024) | `ExceptBy` | Keeps one left row per key that is absent from the right. | [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |

## Query execution

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="qex-001"></a>[`QEX-001`](feature-matrix.md#qex-001) | Prepared typed query command | Prepares a typed query for repeated execution with explicit parameters. | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002"></a>[`QEX-002`](feature-matrix.md#qex-002) | Buffered reads with `ToListAsync` | Reads the entire query result into a list asynchronously. | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003"></a>[`QEX-003`](feature-matrix.md#qex-003) | Asynchronous enumeration with `ToAsyncEnumerable` | Yields rows through `IAsyncEnumerable<T>` as the source is read. | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-004"></a>[`QEX-004`](feature-matrix.md#qex-004) | Streaming JSON export with `WriteJson` (flat projection) | Writes a flat projection as JSON to a stream without buffering rows into a list first. | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-005"></a>[`QEX-005`](feature-matrix.md#qex-005) | Streaming CSV export with `WriteCsv` (flat projection) | Writes a flat projection as CSV to a stream without buffering rows into a list first. | [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| <a id="qex-006"></a>[`QEX-006`](feature-matrix.md#qex-006) | Binary stream for one column with `ToStream` | Opens a byte stream for a binary value from one query column. | [Terminals](../guide/28-large-objects.md#terminals) |
| <a id="qex-007"></a>[`QEX-007`](feature-matrix.md#qex-007) | `ToDataReader` for multiple columns | Opens a reader that exposes multiple columns without materializing typed rows. | [Terminals](../guide/28-large-objects.md#terminals) |

## Query functions

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="qfn-001"></a>[`QFN-001`](feature-matrix.md#qfn-001) | `SqlFunctions.Sql.count()` without `GroupBy` or pagination | Counts all rows in a query without grouping or pagination. | [Counting](../guide/05-grouping-and-aggregates.md#counting) |
| <a id="qfn-002"></a>[`QFN-002`](feature-matrix.md#qfn-002) | `SqlFunctions.Sql.avg(x)` on a numeric field | Returns the mean of numeric values, including fractional results for integer inputs. | [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| <a id="qfn-003"></a>[`QFN-003`](feature-matrix.md#qfn-003) | Standard deviation with `SqlFunctions.Sql.stdev(x)` | Computes the sample standard deviation of numeric values. | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004"></a>[`QFN-004`](feature-matrix.md#qfn-004) | Variance with `SqlFunctions.Sql.var(x)` | Computes the sample variance of numeric values. | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-005"></a>[`QFN-005`](feature-matrix.md#qfn-005) | Date truncation with `SqlFunctions.Sql.date_trunc` | Truncates a timestamp to the start of the selected calendar interval. | [Date truncation (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#date-truncation-postgresql-sql-server-clickhouse) |
| <a id="qfn-006"></a>[`QFN-006`](feature-matrix.md#qfn-006) | `SqlFunctions.Sql.string_agg` | Concatenates a group's string values into one string with a separator. | [String and array aggregates](../scalar-functions/05-aggregates.md) |

## LINQ and repositories

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="qln-001"></a>[`QLN-001`](feature-matrix.md#qln-001) | `AsQueryable().Where().Select()` with a simple projection | Uses `IQueryable<T>` to filter and project a mapped source. | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002"></a>[`QLN-002`](feature-matrix.md#qln-002) | `IRepository<T>` as the source of a simple LINQ query | Uses a mapped entity repository as the source of a simple LINQ query. | [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-003"></a>[`QLN-003`](feature-matrix.md#qln-003) | LINQ `Join` on keys from two mapped sources | Joins two mapped LINQ sources using key selectors. | [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |

## SQL in queries

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="qsl-001"></a>[`QSL-001`](feature-matrix.md#qsl-001) | Raw SQL table source with `FromSql` | Uses the result of raw SQL as a table source in a query. | [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source) |
| <a id="qsl-002"></a>[`QSL-002`](feature-matrix.md#qsl-002) | Replace the SQL of a typed query with `WithSql` | Replaces the generated SQL of a typed command with supplied SQL text. | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| <a id="qsl-003"></a>[`QSL-003`](feature-matrix.md#qsl-003) | SQL parameters in `FromSql` | Passes parameter values separately from the source SQL text. | [Raw SQL: overview](../guide/14-raw-sql.md#overview) |

## Data contexts

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dcx-001"></a>[`DCX-001`](feature-matrix.md#dcx-001) | `IDataContext` and resource disposal | Provides the common query context interface and releases resources owned by the context on disposal. | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002"></a>[`DCX-002`](feature-matrix.md#dcx-002) | `IDataContext` registration with dependency injection | Makes the query context available through dependency injection. | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003"></a>[`DCX-003`](feature-matrix.md#dcx-003) | Data source configuration with `DataContextBuilder` | Selects and configures a data source before creating the query context. | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| <a id="dcx-004"></a>[`DCX-004`](feature-matrix.md#dcx-004) | Application-supplied `DbConnection` | Creates a SQL context using a `DbConnection` supplied by the application. | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

## Data mapping

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dmp-001"></a>[`DMP-001`](feature-matrix.md#dmp-001) | Bind mapped CLR properties to data | Maps CLR model properties to source columns or fields. | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002"></a>[`DMP-002`](feature-matrix.md#dmp-002) | Rename a source field in metadata | Maps a CLR property to a source field with a different name. | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| <a id="dmp-003"></a>[`DMP-003`](feature-matrix.md#dmp-003) | `MappingVariant` for a SQL source | Selects a mapping variant for a query, such as an alternate physical table. | [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |

## Routing and sharding

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="drt-001"></a>[`DRT-001`](feature-matrix.md#drt-001) | Route queries by topology with `UseDataRouting` | Selects a topology and connection through registered routing rules. | [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure) |
| <a id="drt-002"></a>[`DRT-002`](feature-matrix.md#drt-002) | Select a bucket by key with `WithShardKey` in a SQL context | Routes a query to the bucket selected by a shard-key value. | [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row) |
| <a id="drt-003"></a>[`DRT-003`](feature-matrix.md#drt-003) | Read across buckets with `AcrossBuckets` | Runs a read query for multiple selected buckets. | [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

## Diagnostics and access policies

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dob-001"></a>[`DOB-001`](feature-matrix.md#dob-001) | Log executed SQL commands | Records executed SQL commands through the configured logger. | [Logging](../infrastructure/04-logging.md) |
| <a id="dob-002"></a>[`DOB-002`](feature-matrix.md#dob-002) | Intercept commands with `IQueryInterceptor` | Invokes application callbacks during command execution. | [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor) |
| <a id="dob-003"></a>[`DOB-003`](feature-matrix.md#dob-003) | Intercept connection opening with `IConnectionInterceptor` | Invokes application callbacks when opening a connection. | [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor) |
| <a id="dob-004"></a>[`DOB-004`](feature-matrix.md#dob-004) | Observe query preparation with `IQueryPreparationInterceptor` | Reports query preparation through a dedicated diagnostic callback. | [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics) |
| <a id="dob-005"></a>[`DOB-005`](feature-matrix.md#dob-005) | Entity read policy with `IEntityAccessPolicy` | Restricts entity reads with an access-policy predicate. | [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |

## Data writes

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dwr-001"></a>[`DWR-001`](feature-matrix.md#dwr-001) | Insert a row with an explicit key | Inserts a row with an application-supplied key. | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002"></a>[`DWR-002`](feature-matrix.md#dwr-002) | Update matching rows with a constant | Sets a constant value on rows that match a predicate. | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003"></a>[`DWR-003`](feature-matrix.md#dwr-003) | Delete rows by predicate | Deletes rows that match a predicate. | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| <a id="dwr-004"></a>[`DWR-004`](feature-matrix.md#dwr-004) | Insert or update by key (`Merge`) | Updates the matching row by key or inserts a row if the key is absent. | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-005"></a>[`DWR-005`](feature-matrix.md#dwr-005) | Full `Merge` with match branches | Applies specified actions to matched and unmatched source and target rows. | [Full MERGE](../guide/21-merge-statement.md#full-merge) |
| <a id="dwr-006"></a>[`DWR-006`](feature-matrix.md#dwr-006) | Update from a join (`CreateUpdateJoinBuilder`) | Uses a join to select which rows to update. | [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| <a id="dwr-007"></a>[`DWR-007`](feature-matrix.md#dwr-007) | Delete based on an `INNER JOIN` | Deletes target rows that match an inner join. | [Delete based on a join](../guide/18-delete-statement.md#delete-based-on-a-join) |
| <a id="dwr-008"></a>[`DWR-008`](feature-matrix.md#dwr-008) | Return rows after insert (`Returning`) | Returns inserted rows or selected fields from the same command. | [Returning the inserted rows](../guide/17-insert-statement.md#returning-the-inserted-rows) |
| <a id="dwr-009"></a>[`DWR-009`](feature-matrix.md#dwr-009) | Return rows after update (`Returning`) | Returns updated rows or selected fields from the same command. | [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| <a id="dwr-010"></a>[`DWR-010`](feature-matrix.md#dwr-010) | Return rows after delete (`Returning`) | Returns deleted rows or selected fields from the same command. | [Returning the removed rows](../guide/18-delete-statement.md#returning-the-removed-rows) |
| <a id="dwr-011"></a>[`DWR-011`](feature-matrix.md#dwr-011) | Write modified rows into a table (`OutputInto`) | Writes data about modified rows into an existing table. | [Writing the modified rows into a table (OUTPUT INTO)](../guide/17-insert-statement.md#writing-the-modified-rows-into-a-table-output-into) |
| <a id="dwr-012"></a>[`DWR-012`](feature-matrix.md#dwr-012) | `Portable` bulk insert | Inserts rows in batches using the portable mode. | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| <a id="dwr-013"></a>[`DWR-013`](feature-matrix.md#dwr-013) | `Native` bulk insert | Uses the provider's native bulk insert mechanism. | [Execution modes](../guide/22-bulk-insert.md#execution-modes) |

## Schema and migrations

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dsc-001"></a>[`DSC-001`](feature-matrix.md#dsc-001) | Materialize a query into a table (`ToTable`) | Creates a table and populates it from a query result. | [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table) |
| <a id="dsc-002"></a>[`DSC-002`](feature-matrix.md#dsc-002) | Materialize a query into a temporary table (`ToTempTable`) | Creates and populates a temporary table from a query result. | [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| <a id="dsc-003"></a>[`DSC-003`](feature-matrix.md#dsc-003) | SQL Server session-scoped table (`ToTable("#name")`) | Materializes a query into a SQL Server local temporary table with a name that starts with `#`. | [Provider support](../guide/20-create-table-as.md#provider-support) |
| <a id="dsc-004"></a>[`DSC-004`](feature-matrix.md#dsc-004) | Temporary view for a bucket group (`CreateView`) | Reads a group of buckets through a managed temporary view. | [Temporary views on SQLite and PostgreSQL](../guide/20-create-table-as.md#temporary-views-on-sqlite-and-postgresql) |
| <a id="dsc-005"></a>[`DSC-005`](feature-matrix.md#dsc-005) | Truncate a table (`CreateTruncateBuilder`) | Clears a table with `TRUNCATE`. | [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| <a id="dsc-006"></a>[`DSC-006`](feature-matrix.md#dsc-006) | NextORM model migration history | Records applied NextORM model migrations in the target database. | [Providers and sharding](../migrations/providers.md) |

## Commands and batches

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dcm-001"></a>[`DCM-001`](feature-matrix.md#dcm-001) | Parameterized `ExecuteRaw` command | Runs supplied SQL with separate parameters outside a typed query. | [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| <a id="dcm-002"></a>[`DCM-002`](feature-matrix.md#dcm-002) | Call a stored procedure (`ExecuteProcedure`) | Calls a stored procedure by name with the supplied arguments. | [Stored procedures (ExecuteProcedure)](../guide/14-raw-sql.md#stored-procedures-executeprocedure) |
| <a id="dcm-003"></a>[`DCM-003`](feature-matrix.md#dcm-003) | Table-valued parameter (`ProcedureParameter.Table`) | Passes a set of rows as one table-valued command parameter. | [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| <a id="dcm-004"></a>[`DCM-004`](feature-matrix.md#dcm-004) | SQL batch of read queries (`Batch`) | Sends multiple read queries in one SQL batch. | [Executing statements in one batch](../guide/25-sql-batch.md) |
| <a id="dcm-005"></a>[`DCM-005`](feature-matrix.md#dcm-005) | Read-only OData request batch (`$batch`) | Sends multiple reads in one OData `$batch` request. | [Batch multiple reads](../connecting-providers/odata.md#batch-multiple-reads) |

## Transactions and savepoints

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="dss-001"></a>[`DSS-001`](feature-matrix.md#dss-001) | Start, commit, and roll back a transaction | Groups operations in a transaction that can commit or roll back. | [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| <a id="dss-002"></a>[`DSS-002`](feature-matrix.md#dss-002) | Enlist a transaction from an application-supplied `DbConnection` | Runs NextORM commands inside an application-started transaction. | [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction) |
| <a id="dss-003"></a>[`DSS-003`](feature-matrix.md#dss-003) | Create a savepoint and roll back to it | Rolls back part of the work without ending the surrounding transaction. | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| <a id="dss-004"></a>[`DSS-004`](feature-matrix.md#dss-004) | Release a savepoint on the server | Releases a named savepoint before the transaction ends. | [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

## Engine extension contracts

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="spe-001"></a>[`SPE-001`](feature-matrix.md#spe-001) | `IDataContext` planning and execution roles | Exposes query preparation and execution roles through context interfaces. | [Context and roles](../advanced/api-reference.md#context-and-roles) |
| <a id="spe-002"></a>[`SPE-002`](feature-matrix.md#spe-002) | SQL provider dialect (`ISqlDialect`) | Defines provider-specific SQL rendering rules and dialect capabilities. | [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks) |
| <a id="spe-003"></a>[`SPE-003`](feature-matrix.md#spe-003) | Structural SQL query construction (`IQueryComponent.BuildQuery`) | Lets a component extend the structure of a typed SQL query during preparation. | [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |

## Extension package operators

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="pex-001"></a>[`PEX-001`](feature-matrix.md#pex-001) | `SelectGroup` by property with `count()` | Infers the grouping key from a property projection and returns a count for each group. | [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup) |
| <a id="pex-002"></a>[`PEX-002`](feature-matrix.md#pex-002) | `SelectGroupHaving` with a count comparison | Adds a count predicate to a query with an inferred grouping key. | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003"></a>[`PEX-003`](feature-matrix.md#pex-003) | `SelectWhereMin` / `SelectWhereMax` for a single key | Selects rows whose single key has the minimum or maximum value. | [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

## Integrations and tools

The following features belong to this category:

| Code | Feature | What it does | Guide |
| --- | --- | --- | --- |
| <a id="pin-001"></a>[`PIN-001`](feature-matrix.md#pin-001) | EF Core bridge (`CreateNextOrmContext`) | Creates a NextORM context from the application's configured EF Core `DbContext`. | [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| <a id="pin-002"></a>[`PIN-002`](feature-matrix.md#pin-002) | LINQPad driver in dynamic mode | Reads the configured database schema and builds a model for LINQPad queries. | [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database) |
| <a id="pin-003"></a>[`PIN-003`](feature-matrix.md#pin-003) | LINQPad driver in static mode | Uses the application's existing model and context in LINQPad. | [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context) |
| <a id="pin-004"></a>[`PIN-004`](feature-matrix.md#pin-004) | Model migrations CLI (`nextorm-migrate`) | Generates model migration files from an assembly and factory on the command line. | [Generate the migration](../migrations/quickstart.md#generate-the-migration) |
| <a id="pin-005"></a>[`PIN-005`](feature-matrix.md#pin-005) | Export EDM from a CLR model without a connection | Exports an Entity Data Model (EDM) from entity types without connecting to a source. | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |
