# Nextorm embedded PostgreSQL provider

Install `nextorm.pginline` to run Nextorm queries on embedded PostgreSQL without Npgsql or `nextorm.postgres`.

Build queries with `PostgresSqlDataContext` from `nextorm.postgres.sql` and execute them through `PgInlinePostgresExecutor` (namespace `NextORM.Postgres`). The executor owns the engine for its data directory. Dispose the executor before reopening the directory. The planning context does not execute queries itself.

Call `BeginNativeTransaction()` or `BeginNativeTransactionAsync()` on that executor and pass the returned transaction to its matching execution overloads. End the transaction explicitly with the matching commit or rollback method. Transactional reads support simple single-table queries; the native path buffers results rather than streaming them.

Existing consumers of `nextorm.postgres` can keep their package reference and existing source imports. The two public PgInline types now live in `nextorm.pginline.dll` and are forwarded from `nextorm.postgres.dll`; reflection that enumerates only types defined in the old assembly will no longer list them.
