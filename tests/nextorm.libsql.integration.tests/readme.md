# libSQL live acceptance lane

This opt-in project reuses the common integration suite through `CommonTestSuite` and `ITestProvider`. It is not in the default solution test run: the default container fixture does not provision either libSQL endpoint. Set `NEXTORM_LIBSQL_DIRECT` to a connection string for a dedicated empty `sqld` database (0.24.32), `NEXTORM_LIBSQL_SECONDARY` to a second dedicated empty `sqld` database for the routed/sharded live tests, and `NEXTORM_LIBSQL_SYNC` for a separate empty `tursodb --sync-server` database (0.8.4). Both can run on loopback without a cloud account. The caller owns and cleans up servers and the seeded databases. Replica files are isolated and removed by the tests.

Run the exact acceptance methods, not the entire inherited suite. The seed includes the common `simple_entity` rows, the `insert_entity` and `delete_entity` write fixtures, the `merge_entity`, `extrema_entity`, `renamed_entity`, `access_entity`, `alpha_rows` and `beta_rows` fixtures used by #621, and the additive `complex_entity`/`avg_fixture` fixtures for the #620 QueryCommand pairs. Use a fresh database on rerun.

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
  -method '*.LibSqlIntegrationTests.OrderBy_ShouldSortData' \
  -method '*.LibSqlIntegrationTests.Top_ShouldLimitOffsetData' \
  -method '*.LibSqlIntegrationTests.SelectJoin_ShouldReturnData' \
  -method '*.LibSqlIntegrationTests.LeftJoin_ShouldReturnUnmatchedRowsWithNullRight' \
  -method '*.LibSqlIntegrationTests.RightJoin_ShouldReturnUnmatchedRowsWithNullLeft' \
  -method '*.LibSqlIntegrationTests.FullJoin_ShouldReturnBothSides' \
  -method '*.LibSqlIntegrationTests.CrossJoin_ShouldReturnCartesianProduct' \
  -method '*.LibSqlIntegrationTests.TestGroup_ScalarKey' \
  -method '*.LibSqlIntegrationTests.Cte_NonRecursive_FilteredAndJoinedWithTable_ShouldReturnData' \
  -method '*.LibSqlIntegrationTests.Cte_TypedRecursive_ShouldMaterializeBoundedSeries' \
  -method '*.LibSqlIntegrationTests.Union_Selector_ShouldDeduplicateToTen' \
  -method '*.LibSqlIntegrationTests.RowNumber_ShouldNumberRowsWithinPartition' \
  -method '*.LibSqlIntegrationTests.UnionAll_Selector_ShouldKeepThirteen' \
  -method '*.LibSqlIntegrationTests.Intersect_ShouldReturnOnlyCommonRows' \
  -method '*.LibSqlIntegrationTests.Except_ShouldReturnOnlyLeftRows' \
  -method '*.LibSqlIntegrationTests.UnionBy_DuplicateAndNullKeys_ShouldDeduplicateByKey' \
  -method '*.LibSqlIntegrationTests.IntersectBy_DuplicateKey_ShouldKeepOneRowPerKey' \
  -method '*.LibSqlIntegrationTests.ExceptBy_ShouldExcludeMatchingKeysIncludingNull' \
  -method '*.LibSqlIntegrationTests.PreparedCommand_NonePolicy_BufferedAndStreaming_MintAndDisposeOneCommandPerExecution' \
  -method '*.LibSqlIntegrationTests.SelectEntity_ShouldReturnData' \
  -method '*.LibSqlIntegrationTests.WriteJson_Array_ShouldMatchJsonSerializer_ForFlatDto' \
  -method '*.LibSqlIntegrationTests.Csv_Projection_ShouldWriteExactHeaderAndEscapedRows' \
  -method '*.LibSqlIntegrationTests.Count_ShouldReturn10' \
  -method '*.LibSqlIntegrationTests.T291_OrdinaryAverage_ShouldKeepFraction' \
  -method '*.LibSqlDirectQueryTests.CorrelatedPredicate_WithCoalescedNullableColumn_ShouldCompensateNullPerParent' \
  -method '*.LibSqlDirectQueryTests.AsQueryableWhereThenSelect_ExecutesOneEquivalentNativeCommand' \
  -method '*.LibSqlDirectQueryTests.DirectFilteredProjectionMatchesControlAndDefers' \
  -method '*.LibSqlDirectQueryTests.JoinBetweenRepositoriesMatchesControl' \
  -method '*.LibSqlDirectQueryTests.WithSql_ShouldReplaceTypedQuerySqlAndRebindParameters' \
  -method '*.LibSqlIntegrationTests.Merge_ShouldInsertWhenMissing' \
  -method '*.LibSqlIntegrationTests.Merge_ShouldUpdateWhenPresent' \
  -method '*.LibSqlIntegrationTests.Insert_ReturningProjection_ShouldReturnProjection' \
  -method '*.LibSqlIntegrationTests.Update_Returning_ShouldReturnUpdatedRows' \
  -method '*.LibSqlIntegrationTests.Delete_Returning_ShouldReturnRemovedRows' \
  -method '*.LibSqlIntegrationTests.BulkInsert_DefaultPathControl_ShouldKeepTheHistoricalCallShapeAndRows' \
  -method '*.LibSqlIntegrationTests.BulkInsert_MaxParameters_ShouldSplitWithoutDroppingRows' \
  -method '*.LibSqlIntegrationTests.QueryComponents_CapturedFilter_ShouldApplyBeforeRanking' \
  -method '*.LibSqlIntegrationTests.DiRegisteredInterceptor_ObservesProviderQuery' \
  -method '*.LibSqlIntegrationTests.DiRegisteredInterceptor_DeduplicatesByType' \
  -method '*.LibSqlDirectLiveTests.RenamedColumn_MapsPropertyToPhysicalColumn' \
  -method '*.LibSqlDirectLiveTests.AddEntityAccessPolicy_RegistersAPolicyWithoutAnInterceptor' \
  -method '*.LibSqlDirectLiveTests.MappingVariant_SelectsTheAlternateTableOnLibSql' \
  -method '*.LibSqlRoutingConstructionTests.*' \
  -method '*.LibSqlRoutingShardingLiveTests.TopologyRouting_PinHost_ShouldReadFromThePinnedDestination' \
  -method '*.LibSqlRoutingShardingLiveTests.ShardedWritesAndPointReads_ShouldStayInTheResolvedBucket' \
  -method '*.LibSqlRoutingShardingLiveTests.AcrossBuckets_ShouldReturnOneVectorPerBucket' \
  -method '*.LibSqlRoutingShardingLiveTests.D1_UnroutedShardedAccess_ShouldFailBeforeSqlAtEitherDestination' \
  -method '*.LibSqlRoutingShardingLiveTests.D1_UnresolvableBucket_ShouldFailBeforeSqlAtEitherDestination' \
  -method '*.LibSqlReplicaTests.*'
```

Accepted `nextorm.extensions` live methods for the same endpoint (project `tests/nextorm.extensions.integration.tests`; run with the same `NEXTORM_LIBSQL_DIRECT`):

```bash
dotnet run --no-build --project tests/nextorm.extensions.integration.tests -- \
  -method '*.LibSqlSelectGroupLiveTests.KeyedGrouping_ExactRows' \
  -method '*.LibSqlExtensionsQueryComponentsTests.MinOne_And_MaxAll_Scalar_Global' \
  -method '*.LibSqlExtensionsQueryComponentsTests.CompositeKey_Grouped_ComparesLexicographicallyPerGroup' \
  -method '*.LibSqlExtensionsQueryComponentsTests.Projection_All_KeepsTheTiedWinners' \
  -method '*.LibSqlExtensionsQueryComponentsTests.GroupedAll_KeepsTheNullGroup'
```

Not accepted (not in the list above): the global `SelectGroupHaving` oracles `GlobalAggregation_ExactTotalAndHavingOutcome` and `SelectGroupHaving_GlobalAggregation_ExactTotalAndHavingOutcome` are runtime-skipped under defect key `621-PEX-GLOBAL-HAVING-LIBSQL` (sqld 0.24.32 rejects bare `HAVING` without `GROUP BY`); pair PEX-002 stays unmapped until a verified fix. The other passed `LibSqlSelectGroupLiveTests` oracles (constant projection, having-combined, nullable key, ordering) are covered by that class run but are not named acceptance methods of #621.

The shared DML and transaction cases cover parameterized LINQ, insert/read/update/delete, commit and rollback. Unsupported cases include client-installed SQLite regex and variance functions, SQLite-specific TVF rendering and emulated table parameters, stored procedures, lateral apply, and `INTERSECT ALL`/`EXCEPT ALL`. Batch, sequential LOB APIs, savepoints and additional dialect-specific query shapes are not exposed by this provider; this run does not claim parity for the rest of the common suite.
