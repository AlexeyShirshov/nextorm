# libSQL live acceptance lane

This opt-in project reuses the common integration suite through `CommonTestSuite` and `ITestProvider`. It is not in the default solution test run: the default container fixture does not provision either libSQL endpoint. Set `NEXTORM_LIBSQL_DIRECT` to a connection string for a dedicated empty `sqld` database (0.24.32), and `NEXTORM_LIBSQL_SYNC` for a separate empty `tursodb --sync-server` database (0.8.4). Both can run on loopback without a cloud account. The caller owns and cleans up servers and the seeded databases. Replica files are isolated and removed by the tests.

Run the exact acceptance methods, not the entire inherited suite. The seed includes only the common `insert_entity` and `delete_entity` write fixtures used by this group. Use a fresh database on rerun.

```bash
dotnet build tests/nextorm.libsql.integration.tests
dotnet run --no-build --project tests/nextorm.libsql.integration.tests -- \
  -method '*.LibSqlIntegrationTests.Update_ByPredicate_ShouldChangeMatchingRows' \
  -method '*.LibSqlIntegrationTests.Delete_ByPredicate_ShouldRemoveMatchingRows' \
  -method '*.LibSqlIntegrationTests.Transaction_Commit_ShouldPersistInsert' \
  -method '*.LibSqlIntegrationTests.Transaction_Rollback_ShouldDiscardInsert' \
  -method '*.LibSqlIntegrationTests.ExecuteRaw_Dml_ShouldPersistRowReadableByLinq' \
  -method '*.LibSqlIntegrationTests.DirectMode_ParameterizedFromSql_RebindsCapturedValues' \
  -method '*.LibSqlIntegrationTests.DirectMode_RejectsSyncAndPushWithoutOpeningConnection' \
  -method '*.LibSqlReplicaTests.*'
```

The shared DML and transaction cases cover parameterized LINQ, insert/read/update/delete, commit and rollback. Unsupported cases include client-installed SQLite regex and variance functions, SQLite-specific TVF rendering and emulated table parameters, stored procedures, lateral apply, and `INTERSECT ALL`/`EXCEPT ALL`. Batch, sequential LOB APIs, savepoints and additional dialect-specific query shapes are not exposed by this provider; this run does not claim parity for the rest of the common suite.
