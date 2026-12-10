# SQLite native extensions

Status: The user approved the written design on 2026-12-03. Ready for planning; implementation has not started. This approval does not cover the implementation plan or authorize implementation.

Tracking: [#452](https://github.com/AlexeyShirshov/nextorm/issues/452), milestone [1.1.4](https://github.com/AlexeyShirshov/nextorm/milestone/15).

## Goal and scope

Let applications opt in to user-supplied SQLite native extensions on NextORM-created connections. Support sqlite-vec through the existing vector search and scalar distance contracts, and expose the official sqlean bundle through typed SQLite queries. This is a SQLite provider design, not a new cross-provider API.

## Approaches considered

| Decision | Chosen approach | Alternative not taken |
|---|---|---|
| Vector queries | Reuse the existing search and scalar distance contracts. | A new search DSL would duplicate the existing contract. |
| `vec0` schema | Create virtual tables in application migrations, as with SQLite FTS. | A new SQLite DDL surface is out of scope. |
| Native module loading | Use a separate opt-in ordered list of file paths in SQLite provider settings. | Do not invent a Microsoft.Data.Sqlite connection-string keyword or download, bundle, or ship native dependencies. |

## Contract

### Connection setup

The application supplies the trusted native binaries and configures an ordered list of file paths. Each path names exactly one loadable native library: for sqlean, this can be the official all-in-one binary or an individual module supplied by the caller. The provider preserves configuration order and loads the libraries in that order on each SQLite connection it creates. It does not scan directories, map module names to paths, auto-discover libraries, or download them.

Without configured paths, the ordinary connection path stays unchanged. Externally supplied connections retain their existing ownership and setup semantics. An application that needs to control the driver's loading directly can still supply its own `DbConnection`.

### sqlite-vec

[Issue #392](https://github.com/AlexeyShirshov/nextorm/issues/392) established the existing unified vector API. It is precedent, not tracking for this draft. The shared provider contract is [`IVectorSearchProvider.cs`](../../../src/nextorm.core/Query/VectorSearch/IVectorSearchProvider.cs). SQLite currently participates in the unsupported-dialect evidence recorded in [D392-1.md, line 352](../../../.pdca/status/D392-1.md#L352) and [UnifiedVectorSearchTests.cs, line 128](../../../tests/nextorm.postgres.tests/PgVector/UnifiedVectorSearchTests.cs#L128). Adapt the SQLite provider without changing the shared contract, and preserve the unsupported behavior where the feature is unavailable.

Use [sqlite-vec v0.1.9](https://github.com/asg017/sqlite-vec/releases/tag/v0.1.9) as the reference compatibility baseline. Inventory the existing SQLite vector backend before planning changes: trace the search and scalar distance operators through provider translation and type mapping, and compare the supported behavior with that release. The PostgreSQL and SQL Server examples in the public vector guide do not establish whether SQLite already implements a behavior. Keep working behavior and fill only verified gaps needed by the existing contract. Advertise only version, metric, vector type, and search mode combinations that the native module and the provider actually support.

Applications create `vec0` tables in their migrations when needed. Query support does not create virtual tables, infer an index mapping or join, or redesign the existing vector API.

### sqlean

Use [sqlean 0.29.1](https://github.com/nalgeon/sqlean/releases/tag/0.29.1) as the reference compatibility baseline. Inventory every module and function by shape (scalar, aggregate, window, or table-valued) using the [registration sources at tag 0.29.1](https://github.com/nalgeon/sqlean/tree/0.29.1/src) and the [documentation at tag 0.29.1](https://github.com/nalgeon/sqlean/tree/0.29.1/docs). Follow each registration to its implementation. Use that inventory as the completeness checklist for typed C# query access; regex is part of the bundle, not the boundary of support. Follow existing NextORM SQLite/provider patterns for each applicable shape. Preserve extension-specific data in its real form, including regex patterns and text as strings.

The typed call to `eval` accepts a raw SQL string. Its contents remain SQLite SQL interpreted by the extension, not a C# expression or a language NextORM parses, translates, or validates. This does not add a SQLite DDL API.

## Acceptance

The version pins apply to documentation and verification. They neither restrict which library files the caller can configure nor add a runtime dependency, and they do not establish compatibility with other versions.

- On live SQLite, use independently created NextORM connections with module paths configured and verify that the configured modules are usable on each connection.
- Verify the behavior and results of the existing vector search and scalar distance operators against native sqlite-vec within the inventoried provider and module support. Use migration-managed schema where `vec0` is needed.
- Reconcile typed query access against every module and function in the sqlean 0.29.1 inventory. Use a build of the pinned release and live SQLite tests to verify the applicable shapes and behavior with real extension-specific data, including regex strings and a raw SQL string passed to `eval`.
- Verify that existing SQLite behavior still works without configured extensions.

These are acceptance directions, not runtime or test evidence.

## References

- NextORM: [AI and vector search](../../guide/36-ai-and-vector-search.md) and [SQLite-specific SQL](../../guide/provider-specific-sql/sqlite.md).
- Upstream: [sqlite-vec documentation](https://alexgarcia.xyz/sqlite-vec/) and [official sqlean releases](https://github.com/nalgeon/sqlean/releases).
- Driver: [Microsoft.Data.Sqlite `SqliteConnection.LoadExtension`](https://learn.microsoft.com/dotnet/api/microsoft.data.sqlite.sqliteconnection.loadextension).
