# Provider feature registry

Choose a provider to look up the features it supports and link to a specific entry.
The registry lists every feature marked **✓** for that provider in the
[feature matrix](feature-matrix.md). Check the
[support requirements](feature-matrix.md#support-requirements) for version and mode restrictions.

[Русская версия](../ru/features/provider-registry.md)

Each entry uses the format `FEATURE-PROVIDER`. For example,
[`QCC-001-PG`](../connecting-providers/postgres.md#qcc-001-pg) identifies
[`QCC-001`](index.md#qcc-001), a `Where` filter that compares a property to a value,
on PostgreSQL. The provider suffix stays the same for every feature on that provider.

## Providers

| Provider | Code suffix |
| --- | --- |
| [SQLite](../connecting-providers/sqlite.md#supported-features) | `SQLITE` |
| [libSQL](../connecting-providers/libsql.md#supported-features) | `LIBSQL` |
| [PostgreSQL](../connecting-providers/postgres.md#supported-features) | `PG` |
| [SQL Server](../connecting-providers/sqlserver.md#supported-features) | `MSSQL` |
| [MySQL](../connecting-providers/mysql.md#supported-features) | `MYSQL` |
| [MariaDB](../connecting-providers/mariadb.md#supported-features) | `MARIADB` |
| [ClickHouse](../connecting-providers/clickhouse.md#supported-features) | `CH` |
| [MongoDB](../connecting-providers/mongodb.md#supported-features) | `MONGO` |
| [Valkey Search](../connecting-providers/valkey.md#supported-features) | `VALKEY` |
| [OData](../connecting-providers/odata.md#supported-features) | `ODATA` |
| [CSV/XLSX](../connecting-providers/file.md#supported-features) | `FILE` |
| [In-memory](../connecting-providers/in-memory.md#supported-features) | `MEM` |

For native APIs (`provider.native`), see the provider pages and the
[provider-specific SQL guides](../guide/provider-specific-sql/overview.md).
