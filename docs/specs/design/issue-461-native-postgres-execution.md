# #461: native PostgreSQL execution boundary — first increment

Baseline: Nextorm `f020780bae3671f2a960694922ba1e9943392700`. PgInline [#75](https://github.com/AlexeyShirshov/pginline/pull/75) passed standalone five-RID package and SQL parity gates. The embedded provider must not wrap ADO.NET, depend on Npgsql or fork the query planner.

## SQL dialect reuse

Keep the existing public NextORM.Postgres.PostgresDialect in its original assembly, with the same public members, constructors, cache identity and driver policy. Its shared partial contains PostgreSQL SQL rendering and version gates. A separate partial owns Npgsql parameter, batch, LOB, procedure and optional-extension policies. Range SQL names are driver-independent; Npgsql type IDs and conversions stay with the existing provider. Native providers can import NativePostgresDialect.projitems to compile the shared implementation as an internal type, not a second public dialect or new NuGet package. No new virtual dispatch or execution abstraction is inserted in the existing provider's hot path.

The isolated test project references core and test packages only, verifies actual assembly references and runtime dependency manifest, and tests syntax, type names and PostgreSQL version gates. Execution-specific and optional-extension flags stay off until implemented. Named parameter tokens in the native variant are logical plan markers, not executable native SQL. This increment does not implement a native context.

## Remaining sequence

1. Extract provider-neutral command recipes and invocation-value refresh from the existing render Parameter layout and PreparedCommandFactory. Preserve the existing ADO.NET factory and diagnostic public APIs. Native execution must not use PlanCommand, PlanParameter or new Db* subclasses. Cache SQL shape and ordinal/type metadata, not engine/session handles or captured values. Lower logical parameters to PostgreSQL positional placeholders at plan construction, respecting SQL lexical boundaries (strings, quoted identifiers, comments, dollar quotes), never interpolate values or repeatedly rewrite SQL on a cache hit.
2. Reuse IDataContext planning, execution and row-reader roles. Introduce typed row access for expression and generated materializers without DbDataReader adaptation. Preserve dialect/version/mapping identity, cancellation, ownership and existing provider semantics.
3. Run actual parameterized Nextorm SELECT and DML against the candidate PgInline package, including cache rebind, same PID, materialization and transaction behavior, JIT and AOT.
4. Complete #462 transactions, savepoints, raw/procedure results, batches, COPY, vector and applicable PostgreSQL acceptance tests. Document native and version constraints.

Do not close #461 or #462 based on SQL renderer reuse. Do not claim published-package integration or full parity from this change.
