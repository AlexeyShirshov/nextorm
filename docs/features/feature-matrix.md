# Feature support matrix

Use this matrix to choose a provider or check which parts of a query you can move to
another data source. It compares **97 features** across **16 API categories** and
**13 providers**. For versions and modes that affect support, see
[Support requirements](#support-requirements).

[Feature catalog](index.md) · [Provider feature registry](provider-registry.md) · [Русская версия](../ru/features/feature-matrix.md)

## Shared Core and provider family cores

The **shared Core** contains 14 features in seven subcategories used as the baseline for comparison. Family-core tables show additional forms compared for each family. A feature can belong to more than one family core. The matrix also shows
whether providers outside those families support it.

| Family | Providers | Features beyond the shared Core | Total features in the family core |
|---|---|---:|---:|
| Non-relational DBMS | MongoDB, Valkey Search | 1 | 15 |
| Virtual DBMS | OData, CSV/XLSX, In-memory | 3 | 17 |
| RDBMS (relational database management systems) | SQLite, libSQL, PostgreSQL, PgInline, SQL Server, MySQL, MariaDB, ClickHouse | 41 | 55 |

Virtual DBMS groups sources that NextORM queries without connecting directly
to a database management system.

[![Three layers of API support: 13 providers above three family cores and the shared Core at the bottom.](assets/public-api-classification.svg)](assets/public-api-classification.svg)

[![Public API support matrix by provider: 97 features across 13 providers.](assets/public-api-provider-matrix.svg)](assets/public-api-provider-matrix.svg)

## Support matrix

**✓** means the provider supports all features in the row in the forms listed.
**—** means those forms aren't available through NextORM for that provider.
Features in the same category share a row when the same providers support them.

Search by feature name or code. For example, `QCC-001` is a `Where` filter
that compares a property to a value. The code links to its catalog entry and stays the same in every core
where the feature appears. The **Guides** column links each code to its documentation.
For native APIs (`provider.native`), see [Provider-specific SQL](../guide/provider-specific-sql/overview.md)
and the individual provider guides.

For [PgInline](../connecting-providers/pginline.md#limitations), **◐** means partial confirmation and **?** means no support claim. See the registry for the individual forms in partially confirmed rows.

### Shared Core — 13 providers

The PgInline column shows the verified subset. This table contains **14 features**.

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.core` | <a id="qcc-001"></a>[`QCC-001`](index.md#qcc-001) — `Where` filter that compares a property to a value<br><a id="qcc-003"></a>[`QCC-003`](index.md#qcc-003) — `Select` projection of mapped properties<br><a id="qcc-004"></a>[`QCC-004`](index.md#qcc-004) — `OrderBy` on a mapped field<br><a id="qcc-005"></a>[`QCC-005`](index.md#qcc-005) — Pagination with `Offset` and `Limit` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QCC-001`: [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status)<br>`QCC-003`: [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need)<br>`QCC-004`, `QCC-005`: [Sorting and paging](../guide/06-sorting-and-paging.md) |
| `query.execute.core` | <a id="qex-001"></a>[`QEX-001`](index.md#qex-001) — Prepared typed query command<br><a id="qex-002"></a>[`QEX-002`](index.md#qex-002) — Buffered reads with `ToListAsync`<br><a id="qex-003"></a>[`QEX-003`](index.md#qex-003) — Asynchronous enumeration with `ToAsyncEnumerable` | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QEX-001`: [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation)<br>`QEX-002`, `QEX-003`: [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| `query.linq.core` | <a id="qln-001"></a>[`QLN-001`](index.md#qln-001) — `AsQueryable().Where().Select()` with a simple projection<br><a id="qln-002"></a>[`QLN-002`](index.md#qln-002) — `IRepository<T>` as the source of a simple LINQ query | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `QLN-001`, `QLN-002`: [Start from a mapped source](../guide/38-linq-provider.md#start-from-a-mapped-source) |
| `data.context.core` | <a id="dcx-001"></a>[`DCX-001`](index.md#dcx-001) — `IDataContext` and resource disposal<br><a id="dcx-002"></a>[`DCX-002`](index.md#dcx-002) — `IDataContext` registration with dependency injection | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DCX-001`: [Connections](../infrastructure/01-connections.md)<br>`DCX-002`: [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| `data.mapping.core` | <a id="dmp-001"></a>[`DMP-001`](index.md#dmp-001) — Bind mapped CLR properties to data | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DMP-001`: [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| `spi.engine.core` | <a id="spe-001"></a>[`SPE-001`](index.md#spe-001) — `IDataContext` planning and execution roles | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `SPE-001`: [Context and roles](../advanced/api-reference.md#context-and-roles) |
| `package.integration.core` | <a id="pin-005"></a>[`PIN-005`](index.md#pin-005) — Export EDM from a CLR model without a connection | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `PIN-005`: [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

### Non-relational DBMS Core

MongoDB and Valkey Search both support this feature. This table contains **1 feature** beyond the shared Core (**15 features** in total, including the shared Core).

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.mapping.nonrelational.core` | <a id="dmp-002"></a>[`DMP-002`](index.md#dmp-002) — Rename a source field in metadata | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | `DMP-002`: [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |

### Virtual DBMS Core

OData, file, and In-memory providers all support these features. This table contains **3 features** beyond the shared Core (**17 features** in total, including the shared Core).

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.vdbms.core` | <a id="qcc-002"></a>[`QCC-002`](index.md#qcc-002) — Filter using `??` on a nullable property | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | ✓ | ✓ | ✓ | `QCC-002`: [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| `query.functions.vdbms.core` | <a id="qfn-001"></a>[`QFN-001`](index.md#qfn-001) — `SqlFunctions.Sql.count()` without `GroupBy` or pagination<br><a id="qfn-002"></a>[`QFN-002`](index.md#qfn-002) — `SqlFunctions.Sql.avg(x)` on a numeric field | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | ✓ | ✓ | `QFN-001`: [Counting](../guide/05-grouping-and-aggregates.md#counting)<br>`QFN-002`: [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |

### RDBMS Core

These are the RDBMS Core comparison rows. PgInline marks show the verified subset, not full core parity. This table contains **41 features** beyond the shared Core (**55 features** in total, including the shared Core).

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose.rdbms.core` | [`QCC-002`](index.md#qcc-002) — Filter using `??` on a nullable property | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | ✓ | ✓ | ✓ | `QCC-002`: [COALESCE (??) and CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| `query.compose.rdbms.core` | <a id="qcc-006"></a>[`QCC-006`](index.md#qcc-006) — `INNER JOIN`<br><a id="qcc-007"></a>[`QCC-007`](index.md#qcc-007) — `LEFT JOIN`<br><a id="qcc-008"></a>[`QCC-008`](index.md#qcc-008) — `RIGHT JOIN`<br><a id="qcc-010"></a>[`QCC-010`](index.md#qcc-010) — `CROSS JOIN`<br><a id="qcc-014"></a>[`QCC-014`](index.md#qcc-014) — `Union` of two compatible queries<br><a id="qcc-019"></a>[`QCC-019`](index.md#qcc-019) — `UnionAll`<br><a id="qcc-020"></a>[`QCC-020`](index.md#qcc-020) — `Intersect`<br><a id="qcc-021"></a>[`QCC-021`](index.md#qcc-021) — `Except`<br><a id="qcc-022"></a>[`QCC-022`](index.md#qcc-022) — `UnionBy`<br><a id="qcc-023"></a>[`QCC-023`](index.md#qcc-023) — `IntersectBy`<br><a id="qcc-024"></a>[`QCC-024`](index.md#qcc-024) — `ExceptBy` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QCC-006`: [Inner join](../guide/04-joins.md#inner-join)<br>`QCC-007`, `QCC-008`: [Outer joins](../guide/04-joins.md#outer-joins)<br>`QCC-010`: [Cross join](../guide/04-joins.md#cross-join)<br>`QCC-014`, `QCC-019`: [Union and UnionAll](../guide/08-set-operations.md#union-and-unionall)<br>`QCC-020`, `QCC-021`: [Intersect and Except](../guide/08-set-operations.md#intersect-and-except)<br>`QCC-022`, `QCC-023`, `QCC-024`: [Keyed set operations (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#keyed-set-operations-unionby--intersectby--exceptby) |
| `query.compose.rdbms.core` | <a id="qcc-011"></a>[`QCC-011`](index.md#qcc-011) — Group by a field and count rows in each group | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | ✓ | `QCC-011`: [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| `query.compose.rdbms.core` | <a id="qcc-012"></a>[`QCC-012`](index.md#qcc-012) — Non-recursive CTE (`With`)<br><a id="qcc-016"></a>[`QCC-016`](index.md#qcc-016) — `ROW_NUMBER()` with an `OVER` clause | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QCC-012`: [Non-recursive CTE](../guide/10-cte.md#non-recursive-cte)<br>`QCC-016`: [Row number over a partition](../guide/11-window-functions.md#row-number-over-a-partition) |
| `query.execute.rdbms.core` | <a id="qex-004"></a>[`QEX-004`](index.md#qex-004) — JSON export to a stream with `WriteJson` (flat projection)<br><a id="qex-005"></a>[`QEX-005`](index.md#qex-005) — CSV export to a stream with `WriteCsv` (flat projection) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QEX-004`, `QEX-005`: [Streaming data to a Stream: overview](../guide/30-streaming-data.md#overview) |
| `query.functions.rdbms.core` | [`QFN-001`](index.md#qfn-001) — `SqlFunctions.Sql.count()` without `GroupBy` or pagination<br>[`QFN-002`](index.md#qfn-002) — `SqlFunctions.Sql.avg(x)` on a numeric field | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | ✓ | ✓ | `QFN-001`: [Counting](../guide/05-grouping-and-aggregates.md#counting)<br>`QFN-002`: [AVG result types and argument policy](../guide/05-grouping-and-aggregates.md#avg-result-types-and-argument-policy) |
| `query.linq.rdbms.core` | <a id="qln-003"></a>[`QLN-003`](index.md#qln-003) — LINQ `Join` on keys from two mapped sources | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QLN-003`: [Compose with standard operators](../guide/38-linq-provider.md#compose-with-standard-operators) |
| `query.sql.rdbms.core` | <a id="qsl-001"></a>[`QSL-001`](index.md#qsl-001) — Raw SQL table source with `FromSql`<br><a id="qsl-002"></a>[`QSL-002`](index.md#qsl-002) — Replace the SQL of a typed query with `WithSql`<br><a id="qsl-003"></a>[`QSL-003`](index.md#qsl-003) — SQL parameters in `FromSql` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `QSL-001`: [Compositing raw SQL as a FROM source](../guide/14-raw-sql.md#compositing-raw-sql-as-a-from-source)<br>`QSL-002`, `QSL-003`: [Raw SQL: overview](../guide/14-raw-sql.md#overview) |
| `data.context.rdbms.core` | <a id="dcx-003"></a>[`DCX-003`](index.md#dcx-003) — Data source configuration with `DataContextBuilder` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | `DCX-003`: [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| `data.mapping.rdbms.core` | [`DMP-002`](index.md#dmp-002) — Rename a source field in metadata | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | `DMP-002`: [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |
| `data.mapping.rdbms.core` | <a id="dmp-003"></a>[`DMP-003`](index.md#dmp-003) — `MappingVariant` for a SQL source | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DMP-003`: [Runtime mapping variant: terms](../guide/33-runtime-mapping-variant.md#terms) |
| `data.observation.rdbms.core` | <a id="dob-001"></a>[`DOB-001`](index.md#dob-001) — Log executed SQL commands<br><a id="dob-002"></a>[`DOB-002`](index.md#dob-002) — Intercept commands with `IQueryInterceptor`<br><a id="dob-003"></a>[`DOB-003`](index.md#dob-003) — Intercept connection opening with `IConnectionInterceptor`<br><a id="dob-004"></a>[`DOB-004`](index.md#dob-004) — Observe query preparation with `IQueryPreparationInterceptor`<br><a id="dob-005"></a>[`DOB-005`](index.md#dob-005) — Entity read policy with `IEntityAccessPolicy` | ✓ | ✓ | ✓ | ◐ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DOB-001`: [Logging](../infrastructure/04-logging.md)<br>`DOB-002`: [A query interceptor](../infrastructure/02-interceptors.md#a-query-interceptor)<br>`DOB-003`: [A connection interceptor](../infrastructure/02-interceptors.md#a-connection-interceptor)<br>`DOB-004`: [Query preparation diagnostics](../infrastructure/02-interceptors.md#query-preparation-diagnostics)<br>`DOB-005`: [Two kinds of policies: static and dynamic](../advanced/entity-access.md#two-kinds-of-policies-static-and-dynamic) |
| `data.write.rdbms.core` | <a id="dwr-001"></a>[`DWR-001`](index.md#dwr-001) — Insert a row with an explicit key<br><a id="dwr-002"></a>[`DWR-002`](index.md#dwr-002) — Update matching rows with a constant<br><a id="dwr-003"></a>[`DWR-003`](index.md#dwr-003) — Delete rows by predicate | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | `DWR-001`: [Writing values](../guide/17-insert-statement.md#writing-values)<br>`DWR-002`: [Assignments](../guide/19-update-statement.md#assignments)<br>`DWR-003`: [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |
| `data.write.rdbms.core` | <a id="dwr-012"></a>[`DWR-012`](index.md#dwr-012) — `Portable` bulk insert | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DWR-012`: [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| `data.commands.rdbms.core` | <a id="dcm-001"></a>[`DCM-001`](index.md#dcm-001) — Parameterized `ExecuteRaw` command | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCM-001`: [Executing raw commands (ExecuteRaw)](../guide/14-raw-sql.md#executing-raw-commands-executeraw) |
| `spi.engine.rdbms.core` | <a id="spe-002"></a>[`SPE-002`](index.md#spe-002) — SQL provider dialect (`ISqlDialect`)<br><a id="spe-003"></a>[`SPE-003`](index.md#spe-003) — Structural SQL query construction (`IQueryComponent.BuildQuery`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `SPE-002`: [Map of public hooks](../advanced/extensibility.md#map-of-public-hooks)<br>`SPE-003`: [Who implements what, and who calls it](../advanced/extensibility.md#who-implements-what-and-who-calls-it) |
| `package.extensions.rdbms.core` | <a id="pex-001"></a>[`PEX-001`](index.md#pex-001) — `SelectGroup` by property with `count()`<br><a id="pex-002"></a>[`PEX-002`](index.md#pex-002) — `SelectGroupHaving` with a count comparison | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | — | `PEX-001`: [Grouping inferred from the projection: SelectGroup](../guide/05-grouping-and-aggregates.md#grouping-inferred-from-the-projection-selectgroup)<br>`PEX-002`: [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| `package.extensions.rdbms.core` | <a id="pex-003"></a>[`PEX-003`](index.md#pex-003) — `SelectWhereMin` / `SelectWhereMax` for a single key | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `PEX-003`: [Extreme-row selection (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#extreme-row-selection-selectwheremin--selectwheremax) |

### Query differences outside the cores

These query composition, execution, and translation features depend on the provider. This table contains **11 features**.

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `query.compose` | <a id="qcc-009"></a>[`QCC-009`](index.md#qcc-009) — `FULL JOIN` | ✓ | ✓ | ✓ | ? | ✓ | — | — | ✓ | — | — | — | — | ✓ | `QCC-009`: [Outer joins](../guide/04-joins.md#outer-joins) |
| `query.compose` | <a id="qcc-013"></a>[`QCC-013`](index.md#qcc-013) — Typed recursive CTE (`AsRecursiveCte`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `QCC-013`: [Typed recursive CTE](../guide/10-cte.md#typed-recursive-cte) |
| `query.compose` | <a id="qcc-015"></a>[`QCC-015`](index.md#qcc-015) — `INTERSECT ALL` / `EXCEPT ALL` | — | — | ✓ | ? | — | — | ✓ | ✓ | — | — | — | — | ✓ | `QCC-015`: [IntersectAll and ExceptAll](../guide/08-set-operations.md#intersectall-and-exceptall) |
| `query.compose` | <a id="qcc-017"></a>[`QCC-017`](index.md#qcc-017) — Named windows (`WINDOW`) | ✓ | — | ✓ | ✓ | — | ✓ | ✓ | ✓ | — | — | — | — | — | `QCC-017`: [Named windows](../guide/11-window-functions.md#named-windows) |
| `query.compose` | <a id="qcc-018"></a>[`QCC-018`](index.md#qcc-018) — Nearest-vector search with `VectorSearch` | — | — | ✓ | ? | ✓ | — | ✓ | ✓ | — | ✓ | — | — | — | `QCC-018`: [Shared vector and search API](../guide/36-ai-and-vector-search.md#shared-vector-and-search-api) |
| `query.execute` | <a id="qex-006"></a>[`QEX-006`](index.md#qex-006) — Binary stream for one column with `ToStream` | ✓ | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | ✓ | `QEX-006`: [Terminals](../guide/28-large-objects.md#terminals) |
| `query.execute` | <a id="qex-007"></a>[`QEX-007`](index.md#qex-007) — `ToDataReader` for multiple columns | ✓ | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | — | `QEX-007`: [Terminals](../guide/28-large-objects.md#terminals) |
| `query.functions.statistics` | <a id="qfn-003"></a>[`QFN-003`](index.md#qfn-003) — Standard deviation with `SqlFunctions.Sql.stdev(x)`<br><a id="qfn-004"></a>[`QFN-004`](index.md#qfn-004) — Variance with `SqlFunctions.Sql.var(x)` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QFN-003`, `QFN-004`: [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| `query.functions` | <a id="qfn-005"></a>[`QFN-005`](index.md#qfn-005) — Date truncation with `SqlFunctions.Sql.date_trunc` | — | — | ✓ | ? | ✓ | — | — | ✓ | — | — | — | — | — | `QFN-005`: [Date truncation (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#date-truncation-postgresql-sql-server-clickhouse) |
| `query.functions` | <a id="qfn-006"></a>[`QFN-006`](index.md#qfn-006) — `SqlFunctions.Sql.string_agg` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | ✓ | `QFN-006`: [String and array aggregates](../scalar-functions/05-aggregates.md) |

### Shared data service differences outside the cores

Connection, routing, and bucket support depend on the provider. This table contains **4 features**.

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.context` | <a id="dcx-004"></a>[`DCX-004`](index.md#dcx-004) — Application-supplied `DbConnection` | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCX-004`: [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |
| `data.routing.topologies-and-shards` | <a id="drt-001"></a>[`DRT-001`](index.md#drt-001) — Route queries by topology with `UseDataRouting`<br><a id="drt-002"></a>[`DRT-002`](index.md#drt-002) — Select a bucket by key with `WithShardKey` in a SQL context<br><a id="drt-003"></a>[`DRT-003`](index.md#drt-003) — Read across buckets with `AcrossBuckets` | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DRT-001`: [Route by structure](../guide/34-routing-data-to-topologies.md#route-by-structure)<br>`DRT-002`: [Route a single row](../guide/35-sharding-and-horizontal-partitioning.md#route-a-single-row)<br>`DRT-003`: [Fan out over buckets](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-over-buckets) |

### Data operations outside the cores

Compare support for writes, schema operations, commands, and transactions. This table contains **23 features**.

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `data.write` | <a id="dwr-004"></a>[`DWR-004`](index.md#dwr-004) — Insert or update by key (`Merge`) | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | ✓ | `DWR-004`: [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| `data.write` | <a id="dwr-005"></a>[`DWR-005`](index.md#dwr-005) — Full `Merge` with match branches | — | — | ✓ | ? | ✓ | — | — | — | — | — | — | — | — | `DWR-005`: [Full MERGE](../guide/21-merge-statement.md#full-merge) |
| `data.write` | <a id="dwr-006"></a>[`DWR-006`](index.md#dwr-006) — Update from a join (`CreateUpdateJoinBuilder`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DWR-006`: [Updating from a join](../guide/19-update-statement.md#updating-from-a-join) |
| `data.write` | <a id="dwr-007"></a>[`DWR-007`](index.md#dwr-007) — Delete based on an `INNER JOIN` | — | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DWR-007`: [Delete based on a join](../guide/18-delete-statement.md#delete-based-on-a-join) |
| `data.write.insert-delete-returning` | <a id="dwr-008"></a>[`DWR-008`](index.md#dwr-008) — Return rows after insert (`Returning`)<br><a id="dwr-010"></a>[`DWR-010`](index.md#dwr-010) — Return rows after delete (`Returning`) | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | — | — | — | `DWR-008`: [Returning the inserted rows](../guide/17-insert-statement.md#returning-the-inserted-rows)<br>`DWR-010`: [Returning the removed rows](../guide/18-delete-statement.md#returning-the-removed-rows) |
| `data.write` | <a id="dwr-009"></a>[`DWR-009`](index.md#dwr-009) — Return rows after update (`Returning`) | ✓ | ✓ | ✓ | ✓ | ✓ | — | ✓ | — | — | — | — | — | — | `DWR-009`: [Returning the updated rows](../guide/19-update-statement.md#returning-the-updated-rows) |
| `data.write` | <a id="dwr-011"></a>[`DWR-011`](index.md#dwr-011) — Write modified rows into a table (`OutputInto`) | — | — | — | ? | ✓ | — | — | — | — | — | — | — | — | `DWR-011`: [Writing the modified rows into a table (OUTPUT INTO)](../guide/17-insert-statement.md#writing-the-modified-rows-into-a-table-output-into) |
| `data.write` | <a id="dwr-013"></a>[`DWR-013`](index.md#dwr-013) — `Native` bulk insert | — | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DWR-013`: [Execution modes](../guide/22-bulk-insert.md#execution-modes) |
| `data.schema.tables-and-migrations` | <a id="dsc-001"></a>[`DSC-001`](index.md#dsc-001) — Materialize a query into a table (`ToTable`)<br><a id="dsc-006"></a>[`DSC-006`](index.md#dsc-006) — NextORM model migration history | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DSC-001`: [Creating a persistent table](../guide/20-create-table-as.md#creating-a-persistent-table)<br>`DSC-006`: [Providers and sharding](../migrations/providers.md) |
| `data.schema` | <a id="dsc-002"></a>[`DSC-002`](index.md#dsc-002) — Materialize a query into a temporary table (`ToTempTable`) | ✓ | — | ✓ | ? | — | ✓ | ✓ | — | — | — | — | — | — | `DSC-002`: [Creating a temporary table](../guide/20-create-table-as.md#creating-a-temporary-table) |
| `data.schema` | <a id="dsc-003"></a>[`DSC-003`](index.md#dsc-003) — SQL Server session-scoped table (`ToTable("#name")`) | — | — | — | ? | ✓ | — | — | — | — | — | — | — | — | `DSC-003`: [Provider support](../guide/20-create-table-as.md#provider-support) |
| `data.schema` | <a id="dsc-004"></a>[`DSC-004`](index.md#dsc-004) — Temporary view for a bucket group (`CreateView`) | ✓ | — | ✓ | ? | — | — | — | — | — | — | — | — | — | `DSC-004`: [Temporary views on SQLite and PostgreSQL](../guide/20-create-table-as.md#temporary-views-on-sqlite-and-postgresql) |
| `data.schema` | <a id="dsc-005"></a>[`DSC-005`](index.md#dsc-005) — Truncate a table (`CreateTruncateBuilder`) | — | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DSC-005`: [Truncating a table](../guide/18-delete-statement.md#truncating-a-table) |
| `data.commands` | <a id="dcm-002"></a>[`DCM-002`](index.md#dcm-002) — Call a stored procedure (`ExecuteProcedure`) | — | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DCM-002`: [Stored procedures (ExecuteProcedure)](../guide/14-raw-sql.md#stored-procedures-executeprocedure) |
| `data.commands` | <a id="dcm-003"></a>[`DCM-003`](index.md#dcm-003) — Table-valued parameter (`ProcedureParameter.Table`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `DCM-003`: [Table-valued parameters](../guide/14-raw-sql.md#table-valued-parameters) |
| `data.commands` | <a id="dcm-004"></a>[`DCM-004`](index.md#dcm-004) — SQL batch of read queries (`Batch`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DCM-004`: [Executing statements in one batch](../guide/25-sql-batch.md) |
| `data.commands` | <a id="dcm-005"></a>[`DCM-005`](index.md#dcm-005) — Read-only OData request batch (`$batch`) | — | — | — | ? | — | — | — | — | — | — | ✓ | — | — | `DCM-005`: [Batch multiple reads](../connecting-providers/odata.md#batch-multiple-reads) |
| `data.sessions` | <a id="dss-001"></a>[`DSS-001`](index.md#dss-001) — Start, commit, and roll back a transaction | ✓ | ✓ | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DSS-001`: [Starting a transaction](../guide/23-transactions.md#starting-a-transaction) |
| `data.sessions.external-and-savepoints` | <a id="dss-002"></a>[`DSS-002`](index.md#dss-002) — Enlist a transaction from an application-supplied `DbConnection`<br><a id="dss-003"></a>[`DSS-003`](index.md#dss-003) — Create a savepoint and roll back to it | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `DSS-002`: [Enlisting an existing transaction](../guide/23-transactions.md#enlisting-an-existing-transaction)<br>`DSS-003`: [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |
| `data.sessions` | <a id="dss-004"></a>[`DSS-004`](index.md#dss-004) — Release a savepoint on the server | ✓ | — | ✓ | ? | — | ✓ | ✓ | — | — | — | — | — | — | `DSS-004`: [Nested transactions and savepoints](../guide/23-transactions.md#nested-transactions-and-savepoints) |

### Specialized APIs outside the cores

Support for these integrations and tools depends on the provider. This table contains **4 features**.

| Category | Features | [SQLite](../connecting-providers/sqlite.md) | [libSQL](../connecting-providers/libsql.md) | [PostgreSQL](../connecting-providers/postgres.md) | [PgInline](../connecting-providers/pginline.md) | [SQL Server](../connecting-providers/sqlserver.md) | [MySQL](../connecting-providers/mysql.md) | [MariaDB](../connecting-providers/mariadb.md) | [ClickHouse](../connecting-providers/clickhouse.md) | [MongoDB](../connecting-providers/mongodb.md) | [Valkey Search](../connecting-providers/valkey.md) | [OData](../connecting-providers/odata.md) | [CSV/XLSX](../connecting-providers/file.md) | [In-memory](../connecting-providers/in-memory.md) | Guides |
| --- | --- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | --- |
| `package.integration` | <a id="pin-001"></a>[`PIN-001`](index.md#pin-001) — EF Core bridge (`CreateNextOrmContext`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | — | — | — | — | — | — | `PIN-001`: [Entity Framework Core integration: overview](../advanced/integration-efcore.md#overview) |
| `package.integration.linqpad-and-migrations` | <a id="pin-002"></a>[`PIN-002`](index.md#pin-002) — LINQPad driver in dynamic mode<br><a id="pin-003"></a>[`PIN-003`](index.md#pin-003) — LINQPad driver in static mode<br><a id="pin-004"></a>[`PIN-004`](index.md#pin-004) — Model migrations CLI (`nextorm-migrate`) | ✓ | — | ✓ | ? | ✓ | ✓ | ✓ | ✓ | — | — | — | — | — | `PIN-002`: [Dynamic mode: configure a database](../advanced/linqpad-driver.md#dynamic-mode-configure-a-database)<br>`PIN-003`: [Static mode: configure your context](../advanced/linqpad-driver.md#static-mode-configure-your-context)<br>`PIN-004`: [Generate the migration](../migrations/quickstart.md#generate-the-migration) |

## Support requirements

A check mark assumes the following versions, configurations, and modes:

- On [PgInline](../connecting-providers/pginline.md#limitations), `WriteJson` and `WriteCsv` export flat projections, but the engine buffers the result. The numeric `AVG` mark doesn't include `avg(timestamp)`.

- Valkey Search needs a suitable mapping for field sorting. Grouping needs a scalar `NUMERIC` field or a single-valued `TAG` field. An OData service must support the protocol features the query uses, such as `$apply`, `$expand`, `$compute`, and `$batch`. The `??` operator requires OData 4.01.
- `date_trunc` requires SQL Server 2022 or later, and `string_agg` requires SQL Server 2017 or later. For `UPDATE … RETURNING` on MariaDB, configure server version 13.0 or later. Streaming a binary field in SQLite requires an accessible `rowid`.
- `Intersect` and `Except` without `All` require MySQL 8.0.31 or later. On MariaDB, these operations and their `All` forms require 10.4 or later. In-memory set operations run on buffered sources. Whole-row operations require the same result type on both sides.
- Full `Merge` requires PostgreSQL 15 or later. Nearest-vector search requires pgvector on PostgreSQL, vector support in SQL Server 2025, ClickHouse 25.8, or a supported Valkey Search index.
- You can send `CREATE TABLE` through `ExecuteRaw` in libSQL. `ToTable` and model migrations are separate features. `UseLibSql(connectionString)` creates an unrouted direct or replica context. The parameterless `UseLibSql()` creates a context from the builder alone for `UseDataRouting` and sharding, and takes each host string from the topology. libSQL replica routing in a routed or sharded context is refused by name.
- libSQL supports `BeginTransaction`, `Commit`, and `Rollback` in both direct and replica modes. On SQL Server, `ReleaseSavepoint` is a driver no-op; it leaves the savepoint on the server.
- EDM export uses the CLR model and requires neither a provider driver nor OData protocol support. The EF Core bridge for MariaDB requires Pomelo.

For restrictions on individual features, see
[provider feature support in Limitations](../advanced/limitations.md#provider-feature-limitations).
For additional SQL operations and dialect details, see the
[detailed SQL support matrix](../connecting-providers/overview.md#support-matrix).

## API categories

A category describes what an API does. For example, `GroupBy` belongs to
`query.compose` even when a provider rejects grouping. The classification has
17 categories, including native data source APIs. The counts below sum to the 97 catalogued features; `provider.native` adds none.

| API area | Category | Scope | Features |
|---|---|---|---|
| Query | `query.compose` | Sources, builders, joins, filters, grouping, sorting, projections, subqueries, common table expressions, windows, sets, relationship loading, and vector queries | **24 features:** [`QCC-001`](index.md#qcc-001), [`QCC-002`](index.md#qcc-002), [`QCC-003`](index.md#qcc-003), [`QCC-004`](index.md#qcc-004), [`QCC-005`](index.md#qcc-005), [`QCC-006`](index.md#qcc-006), [`QCC-007`](index.md#qcc-007), [`QCC-008`](index.md#qcc-008), [`QCC-009`](index.md#qcc-009), [`QCC-010`](index.md#qcc-010), [`QCC-011`](index.md#qcc-011), [`QCC-012`](index.md#qcc-012), [`QCC-013`](index.md#qcc-013), [`QCC-014`](index.md#qcc-014), [`QCC-015`](index.md#qcc-015), [`QCC-016`](index.md#qcc-016), [`QCC-017`](index.md#qcc-017), [`QCC-018`](index.md#qcc-018), [`QCC-019`](index.md#qcc-019), [`QCC-020`](index.md#qcc-020), [`QCC-021`](index.md#qcc-021), [`QCC-022`](index.md#qcc-022), [`QCC-023`](index.md#qcc-023), [`QCC-024`](index.md#qcc-024) |
| Query | `query.execute` | `QueryCommand` operations, prepared commands, results and scalars, asynchronous enumeration, cancellation, JSON and CSV export, and streams | **7 features:** [`QEX-001`](index.md#qex-001), [`QEX-002`](index.md#qex-002), [`QEX-003`](index.md#qex-003), [`QEX-004`](index.md#qex-004), [`QEX-005`](index.md#qex-005), [`QEX-006`](index.md#qex-006), [`QEX-007`](index.md#qex-007) |
| Query | `query.functions` | `SqlFunctions.Sql.*` (`CommonFunctions`) and other shared function markers, such as `VectorDistance` | **6 features:** [`QFN-001`](index.md#qfn-001), [`QFN-002`](index.md#qfn-002), [`QFN-003`](index.md#qfn-003), [`QFN-004`](index.md#qfn-004), [`QFN-005`](index.md#qfn-005), [`QFN-006`](index.md#qfn-006) |
| Query | `query.linq` | `IQueryable`, `IRepository`, `RepositoryContext`, and repository operators | **3 features:** [`QLN-001`](index.md#qln-001), [`QLN-002`](index.md#qln-002), [`QLN-003`](index.md#qln-003) |
| Query | `query.sql` | `FromSql`, `WithSql`, `PrepareFromSql`, `ToSql`, SQL parameters, and built-in SQL forms | **3 features:** [`QSL-001`](index.md#qsl-001), [`QSL-002`](index.md#qsl-002), [`QSL-003`](index.md#qsl-003) |
| Shared data services | `data.context` | Context registration, dependency injection, `DataContextBuilder`, and resource ownership and disposal | **4 features:** [`DCX-001`](index.md#dcx-001), [`DCX-002`](index.md#dcx-002), [`DCX-003`](index.md#dcx-003), [`DCX-004`](index.md#dcx-004) |
| Shared data services | `data.mapping` | Models, attributes, metadata, relationships, entity filters, columns, converters, and mapping variants | **3 features:** [`DMP-001`](index.md#dmp-001), [`DMP-002`](index.md#dmp-002), [`DMP-003`](index.md#dmp-003) |
| Shared data services | `data.routing` | Topologies, routes, host pinning, shards, buckets, and fan-out | **3 features:** [`DRT-001`](index.md#drt-001), [`DRT-002`](index.md#drt-002), [`DRT-003`](index.md#drt-003) |
| Shared data services | `data.observation` | Interceptors, preparation diagnostics, logging, and access policies | **5 features:** [`DOB-001`](index.md#dob-001), [`DOB-002`](index.md#dob-002), [`DOB-003`](index.md#dob-003), [`DOB-004`](index.md#dob-004), [`DOB-005`](index.md#dob-005) |
| Data operations | `data.write` | Insert, update, delete, merge, bulk insert, `Returning`, and `OutputInto` | **13 features:** [`DWR-001`](index.md#dwr-001), [`DWR-002`](index.md#dwr-002), [`DWR-003`](index.md#dwr-003), [`DWR-004`](index.md#dwr-004), [`DWR-005`](index.md#dwr-005), [`DWR-006`](index.md#dwr-006), [`DWR-007`](index.md#dwr-007), [`DWR-008`](index.md#dwr-008), [`DWR-009`](index.md#dwr-009), [`DWR-010`](index.md#dwr-010), [`DWR-011`](index.md#dwr-011), [`DWR-012`](index.md#dwr-012), [`DWR-013`](index.md#dwr-013) |
| Data operations | `data.schema` | Tables, temporary tables and views, truncate, migration history, and design-time migration APIs | **6 features:** [`DSC-001`](index.md#dsc-001), [`DSC-002`](index.md#dsc-002), [`DSC-003`](index.md#dsc-003), [`DSC-004`](index.md#dsc-004), [`DSC-005`](index.md#dsc-005), [`DSC-006`](index.md#dsc-006) |
| Data operations | `data.commands` | Batches, stored procedures, table-valued parameters, and SQL commands outside `QueryCommand` | **5 features:** [`DCM-001`](index.md#dcm-001), [`DCM-002`](index.md#dcm-002), [`DCM-003`](index.md#dcm-003), [`DCM-004`](index.md#dcm-004), [`DCM-005`](index.md#dcm-005) |
| Data operations | `data.sessions` | Transactions and savepoints through `ITransactionManager` | **4 features:** [`DSS-001`](index.md#dss-001), [`DSS-002`](index.md#dss-002), [`DSS-003`](index.md#dss-003), [`DSS-004`](index.md#dss-004) |
| Specialized APIs | `provider.native` | Provider-specific functions, driver types, context APIs, OData, file queries, and Valkey Search | **0 features** — native provider APIs are not part of the catalog |
| Specialized APIs | `spi.engine` | Engine extension contracts for planning, execution, materialization, query components, expressions, visitors, and dialect rendering | **3 features:** [`SPE-001`](index.md#spe-001), [`SPE-002`](index.md#spe-002), [`SPE-003`](index.md#spe-003) |
| Specialized APIs | `package.extensions` | `nextorm.extensions` operators, including `SelectGroup` and extreme-row selection | **3 features:** [`PEX-001`](index.md#pex-001), [`PEX-002`](index.md#pex-002), [`PEX-003`](index.md#pex-003) |
| Specialized APIs | `package.integration` | EF Core, LINQPad, and EDM export. The migrations command-line interface is separate from the CLR APIs. | **5 features:** [`PIN-001`](index.md#pin-001), [`PIN-002`](index.md#pin-002), [`PIN-003`](index.md#pin-003), [`PIN-004`](index.md#pin-004), [`PIN-005`](index.md#pin-005) |

The **target Query contract** covers built-in `QueryCommand` operations, all
`SqlFunctions.Sql.*` functions, and C# constructs that NextORM translates to SQL.
These include arithmetic and logical operations, `?:`, `??`, type conversions,
and supported member access. Operators from `nextorm.extensions` have their own category.

The **target Data contract** covers `DataContext` and `IDataContext` and shared
context services such as configuration, mapping, routing, and diagnostics.
Writes, schema operations, separate commands, and session management depend on the
data source. Check the [support matrix](#support-matrix) for each feature's implementation.
