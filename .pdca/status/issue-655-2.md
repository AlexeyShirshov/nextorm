# Cycle status: issue-655 / cycle 2

## Current state

- task: `issue-655` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=2`
- scope: `issue-655 Объединить BatchBuilder и VariantTemporaryBatch в единый батч-билдер (возобновлённый cycle)` · status path: `.pdca/status/issue-655-2.md`
- goal: один публичный `BatchBuilder` с декларацией, не зависящей от способа исполнения; область задаёт `AcrossBuckets(scope)` — авторитетны §Original task и §PLAN record r1
- phase: `ACT` · record: `completed` · outcome: `accepted` (#655 done; 2026-12-26T04:06:25Z)
- source: `collection issues-653-656 resumed cycle (planner report forwarded by driver)` · context refs: `.pdca/status/collection-issues-653-656.md`; `.pdca/issue-655/rv1/github-issue.md`
- criteria: `655-API, 655-EXEC, 655-REJECT` — exact text in §PLAN record `r1` (source: `.pdca/issue-655/rv2/item-plan.md`), not retyped here
- plan_state: `ready` · plan_handoff: `.pdca/issue-655/rv2/item-plan.md`
- evidence_root: `.pdca/issue-655/rv2/`
- baseline: `17aec90b986356f526211abe28b45229354d32cf` (`17aec90b9`) on `1.2.4`; baseline = тесты, уже присутствующие в этом дереве (tests-present); existing-test compatibility: `non-backward-compatible` ровно для удаления публичных `VariantTemporaryBatch` и `DataContext.ExecuteVariantBatch`; исторический якорь `e3cb873c91b54b6d993bb48b6a02ff159a5359ae` отмечен, но не является baseline этого цикла
- history: закрытый цикл `.pdca/status/issue-655-1.md` (`N=1`, `r=1`, `n=0`, ACT completed, outcome `incomplete`, PLAN-terminal `infeasible` / `authorization conflict`) referenced as history only, not rewritten
- disposition: `finalized` · attempts: `2`
- Предыдущий PLAN → ACT блокер снят явной авторизацией пользователя (§PLAN record); историческая запись сохранена (§ACT record). ACT n=2 завершён по принятому CHECK и закреплённой ретроспективе.

## Original task

`pdca 653-656 автономно автокомит`

Item source verbatim (immutable): `.pdca/issue-655/rv1/github-issue.md` — https://github.com/AlexeyShirshov/nextorm/issues/655 . Этот cycle покрывает только #655; коллекция — `.pdca/status/collection-issues-653-656.md`. Работа #656 этим циклом не затрагивается.

## PLAN record

### r1

Immutable reference to the complete original item PLAN: `.pdca/issue-655/rv2/item-plan.md`. Записано дословно из PLAN ready блока, пересланного драйвером; критерии, резерв, ограничения и остановка — в том файле.

Criteria binding: `655-API, 655-EXEC, 655-REJECT` сохранены без изменений (observable conditions — в `.pdca/issue-655/rv2/item-plan.md` §Приёмка).

Compatibility decision (user): контекст выбора драйвера: «Для #655 явно выбираю `non-backward-compatible` в части удаления публичных `VariantTemporaryBatch` и `DataContext.ExecuteVariantBatch`». Ответ пользователя дословно: «655 да, я в курсе что это изменение публичного апи, это ок». Режим `non-backward-compatible` scoped ровно удалением этих двух публичных API в #655. Предел разрешения для baseline-тестов (`.pdca/issue-655/rv1/item-plan.md:5`, по pinned PLAN): «authorization covers only baseline-test changes directly resulting from that deletion; any such tests named separately». Разрешение не распространяется на иные ломающие изменения или ослабление проверок ради прохождения приёмки.

Clarification (2026-12-26, evidence-only re-gather round 1; counters unchanged N=2 r=1 n=1/3, ACT still open): planner clarification pinned verbatim at `.pdca/issue-655/rv2/plan-clarification-raw-auth-verbatim.md`. Вопрос пользователю дословно: «Разрешаете ли вы для #655 дополнительно, в режиме `non-backward-compatible`, изменить поведение обычного `BatchBuilder` без `AcrossBuckets`, чтобы допустимый по прежним политикам безопасности и ограничениям провайдера `Raw` после `AddQuery` с результатом не отклонялся только из-за своей позиции, и соответственно изменить ожидание в существующем SQLite-тесте `Batch_RawAfterResultQuery_ShouldThrow`?» Ответ пользователя дословно: «Разрешаю, инвертировать тест». Блокер `655-raw-after-result-baseline-authorization` superseded этим решением; прежняя запись PLAN → ACT `authorization conflict` ниже сохраняется как история при прежних полномочиях и не переписывается. Граница: только #655; прежние политики безопасности и ограничения провайдера не отменены; цель и критерии 655-API/655-EXEC/655-REJECT без изменений; попытка не расходуется; тот же замороженный кандидат n=1 возвращается в CHECK, дефект продукта при подтверждении относится к n=2/3.

#### Baseline-test inventory

FINAL baseline-test inventory (DO n=1; baseline = tests present at HEAD 17aec90b9; mode non-backward-compatible ONLY for the two named deletions; every changed existing test below is named project/file/method with nature and reason tied to the deleted API `VariantTemporaryBatch`/`DataContext.ExecuteVariantBatch` or, where marked, to the issue's Raw-anywhere requirement):

tests/nextorm.integration.tests (SQLite in-process):
- Sqlite/Plan/PublicVariantBatchSqliteTests.cs:
  - PublicBatchKeepsTemporaryStateAndVerbatimRawInOneExecution — rewritten routed (file+topology vs :memory: label variants); Create/Update/Read/Drop managed helpers -> CreateTempTable + Raw update + From("work") read + Raw drop; statement count 10->12 (per-variant auto-drop); temp-count probe '__nextorm_temp_*' -> name='work' on manager session. Reason: deleted managed helpers + ExecuteVariantBatch; same-inputs declaration (303/313/515 assertions preserved).
  - ParameterizedRawBetweenCreateAndRead_KeepsPerVariantValuesInOneExecution -> renamed ParameterizedRawBetweenCreateAndRead_BindsInOneExecution — per-variant values/names (p3=313/p5=515) -> same value 42 with engine-uniquified names (@p__v0/@p__v1 asserted); full-table read per variant (2 rows). Reason: delete configure callback; same-inputs contract.
  - ParameterizedRawWithSameNameAcrossVariantsInOneGroup_RefusesBeforeSqlIsSent -> renamed ParameterizedRawWithSameNameAcrossVariants_BindsBothInOneGroup — refusal inverted to binds-both (audit 7,7). Reason: issue isolation requirement (same-named params of variants must not conflict) replaces the old refusal.
  - ParameterizedRawWithCaseDistinctNames_BindsBothNamesInOneBatch — migrated to single-variant scoped declaration; assertions unchanged. Reason: deleted entry/helper surface.
  - ParameterizedRawWithPrefixedDistinctNames_BindsBothInOneBatch — migrated to single-variant scoped declaration; assertions unchanged. Reason: deleted entry/helper surface.
  - ExplicitReadAndSelectedAcrossBucketsUseOneIdenticalBatchOnTheSameConnection — manual declaration migrated to scoped BatchBuilder; SQL-identity assertions unchanged. Reason: deleted entry.
  - (MixedTypedAndRaw*, ParameterizedRawSize*, ParameterizedRawDbTypeAndSize* unchanged; Seed entity gained [ShardKey] Tenant for the routed method only.)
- Sqlite/Plan/VariantTemporaryBatchSqliteTests.cs -> renamed file/class UnifiedVariantBatchSqliteTests:
  - TwoVariantsKeepOrderedStateInOnePhysicalCommand — rewritten routed on the unified builder (was internal ExecuteOrderedVariantBatch callback); assertions preserved (313/515, one execution, audit 1,1, no leftover temp). Reason: deleted type/entry.
  - OrdinaryBatchStillUsesOneSessionWithoutFanOut — unchanged (entity gained Tenant only).
- Sqlite/VariantBatches/OrderedVariantBatchPolicySqliteTests.cs:
  - AllowingPolicy_OrderedVariantBatchPreflightsAndReadsBothVariants — declaration migrated (Create/Read/Drop -> CreateTempTable/From("work")/Raw drop); assertions unchanged.
  - DenyingPolicy_OrderedVariantBatchRefusesBeforeExecuting — declaration migrated; denial assertions unchanged.
- Sqlite/VariantBatches/ParallelVariantBatchSqliteTests.cs:
  - OneBatchPerConnectionOverlapsAndResultsRetainInputOrder — declaration migrated (seed filter -> routed row, typed Update -> Raw update, Read -> From("work"), Drop -> Raw drop); statement assertions 6->7 per variant (auto-drop). Overlap/order/audit assertions preserved.
- Sqlite/VariantBatches/VariantBatchRefusalSqliteTests.cs:
  - EmptyDuplicateVariantsAndNullConfigure_Refuse -> renamed EmptyDuplicateAndNullVariants_Refuse — AcrossBuckets validation; null param configure->variants. Reason: deleted delegate parameter.
  - ForeignContextSource_Refuses — entry migrated to BatchBuilder.AddQuery; message pattern updated to the batch different-context message (still ArgumentException before SQL).
  - IncompleteDeclaration_Refuses -> renamed DeclarationValidation_RefusesAndTempLifetime — empty-batch message updated; former must-drop refusal now executes with leftover-temp probe (managed-drop rule deleted with the type); nested-read-without-create now surfaces the provider no-such-table error instead of a pre-SQL managed-name refusal.
  - BatchRawStepsRejectedUnderDisallowedPolicy_InChildProcess — unchanged.
- Sqlite/VariantBatches/VariantTempViewSqliteTests.cs:
  - OneGroupKeepsTwoViewDefinitionsAndRawInOneSession — CreateView/Read/Drop -> deferred AsTempView source; per-variant +10/+20 offsets removed (results 303/505); Raw-audit assertions replaced by statement-order assertions (create/read/drop per variant); sentinel and no-leftover-view assertions preserved.

tests/nextorm.integration.tests (live providers):
- Postgres/Sharding/PostgresDeferredVariantBatchTests.cs:
  - DeferredReadsUseTheirVariantAndOneNativeBatch — deferred source declared once (full read per variant vs per-variant seed filter); distinct-names assertion -> single generated name; per-name leftover probes -> final table aggregate probe. Statement count (6) and native-batch assertions preserved.
- Postgres/Sharding/PostgresNestedDeferredVariantBatchTests.cs:
  - NestedDeferredReadKeepsItsVariantSource — same migration shape as above (single deferred source, derived read per variant).
- Postgres/Sharding/PostgresManagedCteVariantBatchTests.cs:
  - UpdateCteAndNestedManagedReadUseOneBatchAndSeparateWorkTables — rewritten on routed persistent schema tables (was temp tables + per-variant key); Create/ReadNested/Drop -> CreateTempTable + derived From("work") read + Raw drop; missing-CTE guard message updated to the unified wording; statement assertions 8->10 (auto-drop); results/effects/batch-count assertions preserved (313,303,525,505).
- Postgres/Sharding/PostgresOrderedUpdateCteTests.cs:
  - VariantBatchReturnsAndUpdatesOnlyTheRequestedRows — routed rewrite (per-variant key -> join-on-Id over routed tables; routed entities renamed RoutedCte* to avoid metadata-cache pollution); results/effects preserved.
  - OrdinaryUpdateCteDoesNotFanOut — behavior unchanged (entities reverted to Id/Value only after the routed split).
- Postgres/Sharding/PostgresOrderedUpdateCteFollowUpTests.cs:
  - UpdateCteAndScopedReadReturnResultsInVariantAndStepOrder — routed rewrite; per-variant key pair -> join-on-Id + Value<100 follow-up (results 313,35,525,53 preserved; routed entities renamed RoutedFollowUp*).
  - NonScopedFollowUpRead_RefusesInVariantBatch — scope parameter removed from UpdatedRead(); refusals unchanged (*scoped table read*).
- Postgres/Sharding/PostgresVariantRawParameterTests.cs:
  - ParameterizedRawBetweenCreateAndRead_KeepsPerVariantValuesInOneNativeBatch — name kept; per-variant values/names -> same value 42 both variants, full read; audit 313,515 -> 42,42; declarations-count removed. Reason: same-inputs contract.
- Postgres/Sharding/PostgresVariantTempViewTests.cs:
  - BucketsThreeAndFiveUseSeparateViewsInOneNativeBatch — CreateView/Read/Drop -> AsTempView; offsets removed (303/505); Raw pg_views audit assertions replaced by statement-order assertions; same-manager/sentinel/no-leftover assertions preserved.
- MySql/VariantBatches/MySqlFamilyVariantBatchTests.cs:
  - OnePayloadKeepsVariantTablesAndSharedReadPath (theory x2) — declaration migrated (Create/Update/Read/Drop -> CreateTempTable with distinct tmp name + Raw update + From(tmp) read + Raw drop); statement count 10->12; generated-name regex assertion -> explicit tmp-dropped check; manual-read half migrated with SQL-identity assertions preserved.
- SqlServer/VariantBatches/SqlServerVariantVariableTests.cs:
  - VariableScopesUseOneBatchAndTheSameServerSession — SqlServerVariantVariables.For(bare BatchBuilder); per-variant seed/SetInt values -> same 303/313 both variants; expected sequence 303,313,313,505,515,515 -> 303,313,313,303,313,313; 18-statement/session assertions preserved.
- ClickHouse/OrderedVariantBatchUnsupportedClickHouseTests.cs:
  - ExecuteVariantBatch_RefusesOnUnsupportedProvider -> renamed AcrossBuckets_RefusesOnUnsupportedProvider — unified scoped entry refuses with the same NotSupportedException message.

tests/nextorm.sqlserver.tests:
- VariantBatches/VariantVariableSqlTests.cs:
  - SameLogicalNamesRenderDistinctVariablesAndBindTheirOwnValues — rewritten on BatchBuilder rendered through the scoped engine (reflection over internal PrepareVariantGroups, as before over RenderVariantBatch); parameter values 303,313,503,513 -> same-inputs 303,313,303,313; declaration-name regex updated for per-variant suffixes; statement-shape assertions preserved.

tests/nextorm.sqlite.tests (criteria-driven, not deletion-driven):
- Dml/BatchSqlGenerationTests.cs:
  - Batch_RawAfterResultQuery_ShouldThrow -> renamed Batch_RawAfterResultQuery_ShouldRenderInSequence — Raw-after-AddQuery now renders in sequence (issue Raw-anywhere requirement); the Query()-terminal half (Raw after Query() throws at declaration) is preserved and still asserted. Authorization: planner clarification pinned at `.pdca/issue-655/rv2/plan-clarification-raw-auth-verbatim.md` (user verbatim «Разрешаю, инвертировать тест»); nature: expectation inverted from position-based throw to acceptance of admissible Raw after a result query; reason: #655 Raw-anywhere requirement + this explicit authorization; security/provider policies not waived.

Added tests (additive, no baseline change):
- tests/nextorm.integration.tests/Sqlite/VariantBatches/UnifiedBatchAcrossBucketsSqliteTests.cs (new file): StreamingYieldsPerVariantResultsInSuppliedOrderDespiteCompletionInversion; StreamingGroupErrorRaisesAfterYieldedVariants; AddQueryRawAddQueryWorksInBothModes; ConflictingRoutes_RefuseBeforeSql.

Deletions without migrated equivalent (justified):
- VariantTemporaryBatch managed-lifetime rule (must Drop) and ReadNested helper surface: no direct equivalents by design (no BatchBuilder additions beyond AcrossBuckets/AsAsyncEnumerable); behaviors covered via CreateTempTable + derived reads + Raw drop, deferred sources, and the migrated tests above.
- Per-variant callback values (batch.Variant.Key branching): intentionally replaced by the same-inputs contract; affected tests rewritten as listed, none deleted outright.

История: закрытый `N=1` в `.pdca/status/issue-655-1.md` — `incomplete`, `infeasible` / `authorization conflict`, `attempts=0`; запись и её `rv1` evidence не переписываются, здесь только ссылка.

Constraints/Git policy/Notices (verbatim refs summary): ограничения, Git policy и Notice по GitHub-публикации дословно в `.pdca/status/collection-issues-653-656.md` §PLAN record r1 (Constraints / Git policy) и §Current state; применительно к этому циклу pinned PLAN `.pdca/issue-655/rv2/item-plan.md` §Резерв, ограничения и остановка фиксирует: одна локальная линия на `1.2.4` без нового worktree/merge/параллельного запуска других пунктов; автокоммит только локально принятого кандидата после PASS; push запрещён; merge в main/default не входит; DocFX не запускать; #655 остаётся OPEN даже после локальной приёмки, публикация только после показа и отдельного явного одобрения. В этом dispatch коммитов/push/публикаций нет.

#### PLAN → ACT authorization-blocker outcome (2026-12-25T18:55:08Z; ACT open)

Immutable reference to the complete planner decision: `.pdca/issue-655/rv2/plan-act-decision-verbatim.md`. Correction noted: the driver-forwarded block contained one corrupted word ("explicitly" inserted into the Russian quote); the pin records the corrected original-context quote «Для #655 явно выбираю `non-backward-compatible` в части удаления публичных `VariantTemporaryBatch` и `DataContext.ExecuteVariantBatch`» — semantics unchanged (see §Progress log).

Outcome recorded: cause `infeasible` (`original task is infeasible under the stated constraints`), reason `authorization conflict` (`655-raw-after-result-baseline-authorization`). Changing the expectation in the existing SQLite test `Batch_RawAfterResultQuery_ShouldThrow` is outside current authorization: the user's decision («655 да, я в курсе что это изменение публичного апи, это ок») covers only the deletion of the two named public APIs (`VariantTemporaryBatch`, `DataContext.ExecuteVariantBatch`) and baseline-test changes directly resulting from that deletion; that named test's expectation does not depend on the deleted APIs. Criteria `655-API`, `655-EXEC`, `655-REJECT` unchanged; `N=2`, `r=1`, `n=1/3` unchanged. Candidate n=1 is implemented but NOT accepted: no PASS, no commit.

Exact user question (verbatim): "Разрешаете ли вы для #655 дополнительно, в режиме `non-backward-compatible`, изменить поведение обычного `BatchBuilder` без `AcrossBuckets`, чтобы допустимый по прежним политикам безопасности и ограничениям провайдера `Raw` после `AddQuery` с результатом не отклонялся только из-за своей позиции, и соответственно изменить ожидание в существующем SQLite-тесте `Batch_RawAfterResultQuery_ShouldThrow`?"

## Approval record

`not applicable: autonomous mode`

## DO result

Корректирующий DO n=2: полный отчёт `.pdca/issue-655/rv2/attempts/n2/do-report.md`; кандидат `.pdca/issue-655/rv2/attempts/n2/candidate-manifest.md`; пакет `.pdca/issue-655/rv2/check-recheck2-handoff.md`.

Candidate complete for CHECK (no verdict): one public `BatchBuilder` with `AcrossBuckets(scope)` + `AsAsyncEnumerable()`; `VariantTemporaryBatch`, `DataContext.ExecuteVariantBatch` and the variant configure delegate deleted; `SqlServerVariantVariables.For(BatchBuilder)`. Complete DO report: `.pdca/issue-655/rv2/attempts/n1/do-report.md`. Credited runs: 9 scopes, discovered=executed=116, passed=116, failed=0, skipped=0, native-ID joins exact (`.pdca/issue-655/rv2/attempts/n1/runs/summary.json`, `runs/reconciliation.md`); builds 0 warnings/0 errors. Perf acceptance: 12/12 exit 0, cached/prepared ratio 2.04 vs baseline 1.87 (+9%, within ~20% noise), wall 72.95s (`logs/perf-acceptance-1.log`). Per-criterion implementation/proof status and exact limits are in the DO report. CHECK handoff packaged: `.pdca/issue-655/rv2/check-handoff.md`. Работа #656 этим циклом не затрагивается.

## CHECK record

Итоговый recheck3: `.pdca/issue-655/rv2/check-recheck3-verbatim.md` — `accepted`, `655-API`, `655-EXEC`, `655-REJECT` все `met`. Судья `opencode-go/qwen4-max#high` отличен от обоих исполнителей; прежний same-model recheck2 был ресурсно заблокирован (effort не подтверждён). Досбор round 1 закрыл пробел, round 2 не нужен.

Substitute CHECK recheck2 — авторитетный полный исходный отчёт: `.pdca/issue-655/rv2/check-recheck2-substitute-verbatim.md`. Он заменяет предварительную матрицу по сообщению драйвера; прежние события сохранены. Досбор `655-doc-prescoped-fix-observation-n2`, раунд 1, приложен для следующего CHECK: `.pdca/issue-655/rv2/check-recheck3-handoff.md`. `N=2/r=1/n=2` без изменений.

Recheck n=1, полный исходный отчёт: `.pdca/issue-655/rv2/check-recheck-verbatim.md`. `655-API` met; `655-EXEC` / `655-REJECT` unmet; эквивалентность sync/async/prepared не проверена. CHECK n=2 ещё не проводился.

`not pinned: CHECK verdict verbatim report not present in rv2` — в `rv2` есть только pre-CHECK пакет `.pdca/issue-655/rv2/check-handoff.md`; дословный CHECK-отчёт, per-criterion matrix (`met|unmet|unverified`) и independence evidence в `rv2` не запинены, поэтому здесь не реконструируются, и вердикт/PASS не утверждаются (gap записан честно, не изобретён). Planner PLAN → ACT decision (`.pdca/issue-655/rv2/plan-act-decision-verbatim.md`) опирается на CHECK finding по `Batch_RawAfterResultQuery_ShouldThrow`. Остальные открытые пробелы evidence: (1) authorization blocker `655-raw-after-result-baseline-authorization` — нужен отдельный явный ответ пользователя (§PLAN record); (2) scoped batches refuse OUTPUT INTO captures, typed batch table variables/temp tables and deferred bulk-insert CTE bodies with NotSupportedException before SQL (unscoped behavior unchanged; no pre-existing test combined them with variant fan-out); (3) scoped `Prepare()`/`ToSql()` refuse (no single rendered form); (4) authored referenced subqueries — exotic referenced-query shapes not separately exercised in scoped batches; (5) placeholder-scope pattern limits (documented in guide 25); (6) сам CHECK verdict/matrix не запинен в `rv2` (см. выше). Источник пунктов (2)–(5): `.pdca/issue-655/rv2/attempts/n1/do-report.md` §Limitations and exact gaps. Критерии не изменены.

Evidence-only re-gather round 1 (2026-12-26, candidate frozen, no attempt spent): authorization blocker superseded by the explicit user decision above; targeted evidence gathered under `.pdca/issue-655/rv2/attempts/n1/regather/` (API delta observation, exact 3,5,7 A:{3,7}/B:{5} topology probe, sync/async/prepared comparison, scoped Prepare/ToSql baseline comparison, zero-SQL refusal counters, streaming yield-then-error log, EN/RU doc excerpts, issue-656-2.md note); recheck handoff `.pdca/issue-655/rv2/check-recheck-handoff.md`. Verdict remains with CHECK; no PASS/commit in this dispatch.

## ACT record

`completed; outcome: accepted` — 2026-12-26T04:06:25Z, #655 only, `N=2/r=1/n=2/3`. Все критерии met (`.pdca/issue-655/rv2/check-recheck3-verbatim.md`); принятый кандидат `.pdca/issue-655/rv2/attempts/n2/candidate-manifest.md` (42/42 SHA-256; staged R100 до авторизованного коммита). Независимый судья `opencode-go/qwen4-max#high`. Закрыты streaming-order и doc-prescoped (исправления №1, проверены в n=2); Raw-авторизация сняла исторический блокер «Разрешаю, инвертировать тест». GitHub #655 остаётся OPEN: #656 pending, публикация не разрешена. Локальный коммит выполняется отдельным Git-шагом; хэш фиксируется после него. Историческая запись ниже не является действующим блокером.

`pending` для n=2: независимый CHECK ещё не выполнен. Ниже — историческая запись n=1 при прежних полномочиях.

`open — PLAN → ACT authorization blocker recorded, NOT closed (2026-12-25T18:55:08Z)` — outcome recorded: cause `infeasible` (`original task is infeasible under the stated constraints`), reason `authorization conflict` (`655-raw-after-result-baseline-authorization`). Counters unchanged: `N=2`, `r=1`, `n=1/3`. Completed: candidate n=1 implemented (DO report `.pdca/issue-655/rv2/attempts/n1/do-report.md`; credited runs 116/116 per §DO result) but NOT accepted — no PASS, no commit; candidate preserved uncommitted in tree (`.pdca/issue-655/rv2/attempts/n1/candidate-preservation.md` + `candidate-tracked.patch`); criteria `655-API`, `655-EXEC`, `655-REJECT` unchanged. Remaining: exact user decision on the verbatim question in §PLAN record (changing `Batch_RawAfterResultQuery_ShouldThrow` expectation is outside current authorization, which covers only the two named API deletions and directly resulting test changes); other CHECK evidence gaps remain open (§CHECK record). ACT stays open pending that explicit user decision; retrospective is deferred to final closure after the decision/resolution and is NOT recorded now. Planner records this as the `honest terminal outcome` for the #656 serialization condition; it does not accept #655 and does not itself authorize DO for #656. Evidence: `.pdca/issue-655/rv2/plan-act-decision-verbatim.md`; `.pdca/issue-655/rv2/attempts/n1/do-report.md`; §§PLAN/CHECK above.

## Lessons learned

Полный дословный отчёт и сигнал завершения: `.pdca/issue-655/rv2/retrospective.md`.

## Revision history

`none`

## Defect history

`655-streaming-order-nonadjacent-groups` | observed `N=2 r=1 n=1` | fixes applied: `1` (N=2/r=1/n=2; src/nextorm.core/DataContext/DataContext.cs, src/nextorm.core/Sharding/FanOut/VariantBatchGroup.cs) | evidence: `.pdca/issue-655/rv2/check-recheck-verbatim.md` | первое подтверждение, повторения нет; исправление №1 проверено, resolved: `.pdca/issue-655/rv2/check-recheck3-verbatim.md`

`655-doc-prescoped-step-rejection` | observed `N=2 r=1 n=1` | fixes applied: `1` (N=2/r=1/n=2; docs/guide/25-sql-batch.md, docs/ru/guide/25-sql-batch.md) | evidence: `.pdca/issue-655/rv2/check-recheck-verbatim.md` | первое подтверждение, повторения нет; исправление №1 проверено, resolved: `.pdca/issue-655/rv2/check-recheck3-verbatim.md`

`655-raw-after-result-baseline-authorization` | observed `N=2 r=1 n=1` (CHECK finding via planner PLAN → ACT decision `.pdca/issue-655/rv2/plan-act-decision-verbatim.md`) | fixes applied: `0` | evidence: §PLAN record PLAN → ACT outcome; §CHECK record gap | last recurrence/escalation: pending explicit user decision; ACT open, retrospective deferred; superseded 2026-12-26 by explicit user decision «Разрешаю, инвертировать тест» (clarification pin above), ACT open

## Changed files

DO n=2: `.pdca/issue-655/rv2/attempts/n2/candidate-manifest.md`; один дополнительный тестовый файл; корректировки двух core-файлов и EN/RU guide 25. Baseline inventory unchanged.

- `.pdca/issue-655/rv2/item-plan.md` → item PLAN r1 (cycle N=2) pinned verbatim (evidence_root rv2)
- `.pdca/status/issue-655-2.md` → этот item status record (cycle N=2), создан в этом dispatch
- `src/nextorm.core/Builders/Bulk/BatchBuilder.cs` + `BatchBuilder.TableVariables.cs` → unified BatchBuilder: AcrossBuckets(scope) scoped copy, AsAsyncEnumerable(), Raw anywhere, scoped guards on Query/ToSql/Prepare, result-factory (executor,plan,index) form, provider-step accessors
- `src/nextorm.core/DataContext/DataContext.cs` → scoped fan-out engine (PrepareVariantGroups, per-variant clone/stamp/uniquify, validation/routing reuse, sync/async/streaming execution), RenderBatch Raw-order exemption + trailing drain; public ExecuteVariantBatch deleted
- `src/nextorm.core/Builders/Cte/CteQuery.cs`, `DataContext/QueryExecutor.cs`, `Expressions/FromExpression.cs`, `Expressions/JoinExpression.cs`, `Query/Commands/QueryCommand.Clone.cs`, `Query/Mutations/MutationCommand.cs`, `Sharding/FanOut/VariantBatchGroup.cs` → internal clone/execution helpers for the scoped engine
- `src/nextorm.core/Sharding/FanOut/VariantTemporaryBatch.cs` → deleted (authorized public-API deletion)
- `src/nextorm.core/PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt` → removed ExecuteVariantBatch + VariantTemporaryBatch block (*REMOVED* records); added BatchBuilder.AcrossBuckets + AsAsyncEnumerable
- `src/nextorm.sqlserver/Extensions/SqlServerVariantVariables.cs` → For(BatchBuilder) over provider steps; `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt` → signature delta (*REMOVED* old + added new)
- `docs/guide/25-sql-batch.md`, `33-runtime-mapping-variant.md`, `35-sharding-and-horizontal-partitioning.md` + `docs/ru/guide/` mirrors + `docs/advanced/api-reference.md` → unified scoped-batch documentation EN/RU
- 17 migrated test files (see FINAL inventory above) + renamed `tests/nextorm.integration.tests/Sqlite/Plan/VariantTemporaryBatchSqliteTests.cs` -> `UnifiedVariantBatchSqliteTests.cs` + added `tests/nextorm.integration.tests/Sqlite/VariantBatches/UnifiedBatchAcrossBucketsSqliteTests.cs`
- `.pdca/issue-655/rv2/attempts/n1/` → DO evidence (inventory, migrate scripts, run logs, runs/ credited receipts, do-report.md); `.pdca/issue-655/rv2/check-handoff.md` → packaged CHECK handoff
- `.pdca/issue-655/rv2/plan-act-decision-verbatim.md` → planner PLAN → ACT decision pinned verbatim (corrected-quote note in §PLAN record / §Progress log)
- `.pdca/issue-655/rv2/attempts/n1/candidate-preservation.md` + `candidate-tracked.patch` → candidate preservation evidence vs HEAD 17aec90b9 (path lists, diff stat, tracked patch; untracked contents remain in tree)

## Git state

DO n=2: индекс RM и HEAD без изменений; новый тест untracked; ledger `.pdca/issue-655/rv2/attempts/n2/candidate-manifest.md`. No commit/push/publication.

`status path: .pdca/status/issue-655-2.md — created this cycle · untracked (durable on disk, not committed)` — в этом dispatch не было commit, add, stage, push, merge или GitHub-публикации. Executor перепроверил: ветка `1.2.4`, HEAD `17aec90b986356f526211abe28b45229354d32cf`; продукт чист, единственное рабочее изменение до этого dispatch — строка с хешем в `.pdca/status/collection-issues-653-656.md`. Baseline этого цикла — `17aec90b9` (tests-present); `e3cb873c91b54b6d993bb48b6a02ff159a5359ae` — исторический якорь, не baseline. Git policy — по точной ссылке на `.pdca/status/collection-issues-653-656.md` §PLAN record r1 и pinned PLAN выше. DO n=1 (2026-12-25T18:51:29Z): candidate uncommitted on 1.2.4 vs HEAD 17aec90b9 (43 tracked paths changed/deleted + 1 added test file; VariantTemporaryBatchSqliteTests rename staged by git mv during DO); benchmark artifacts restored clean; no commit/push/merge/GitHub publication in DO. PLAN → ACT recording 2026-12-25T18:55:08Z: no candidate edits, revert, stash or commit in this dispatch; candidate n=1 preserved uncommitted in tree (tracked patch `.pdca/issue-655/rv2/attempts/n1/candidate-tracked.patch`, inventory `.pdca/issue-655/rv2/attempts/n1/candidate-preservation.md`); staged rename from DO `git mv` remains as-is (not unstaged here); HEAD still `17aec90b986356f526211abe28b45229354d32cf` on `1.2.4`.

## Progress log

2026-12-25T16:59:20Z | PLAN | revision r1 | attempt 0 | plan ready; PIN resumed item-655 cycle N=2: item-plan pinned verbatim, item status .pdca/status/issue-655-2.md created form=cycle plan_state=ready attempts=0 baseline 17aec90b9 tests-present compatibility=non-backward-compatible scoped deletion VariantTemporaryBatch+DataContext.ExecuteVariantBatch user decision verbatim recorded; closed N=1 record referenced as history not rewritten; DO not started | .pdca/issue-655/rv2/item-plan.md
2026-12-25T17:01:13Z | DO | revision r1 | attempt 1 | DO started n=1: workdir /home/alex/sources/nextorm branch 1.2.4 HEAD 17aec90b986356f526211abe28b45229354d32cf verified product clean (only .pdca/status/** pending); producer model opencode-go/muse-ember-1.1 effort not-exposed; contracts pdca/pdca-coder/pdca-dotnet/pdca-collection/nextorm-pdca confirmed; baseline inventory before API deletion | .pdca/status/issue-655-2.md
2026-12-25T18:51:29Z | DO | revision r1 | attempt 1 | DO complete n=1: candidate frozen for CHECK (uncommitted tree vs 17aec90b9 on 1.2.4, no verdict/commit); credited runs 9 scopes discovered=executed=116 passed=116 failed=0 skipped=0 native-ID joins exact (all checks true), builds 0 warnings/0 errors, perf acceptance 12/12 exit 0 ratio 2.04 vs baseline 1.87 wall 72.95s; DO report + CHECK handoff packaged | .pdca/issue-655/rv2/attempts/n1/runs/summary.json
2026-12-25T18:55:08Z | ACT | revision r1 | attempt 1 | PLAN→ACT authorization blocker recorded: outcome=infeasible reason=authorization conflict key=655-raw-after-result-baseline-authorization; candidate n=1 implemented NOT accepted no PASS no commit criteria unchanged N=2 r=1 n=1/3; ACT open pending explicit user decision retrospective deferred to final closure; CHECK verdict verbatim not pinned in rv2 gap recorded in CHECK record; correction note driver-forwarded planner block corrupted word "explicitly" pinned corrected to «явно» semantics unchanged | .pdca/issue-655/rv2/plan-act-decision-verbatim.md
2026-12-25T18:55:08Z | ACT | revision r1 | attempt 1 | candidate preservation recorded: tracked patch + exact path inventory vs HEAD 17aec90b9 saved under attempts/n1 (untracked contents remain in tree); no revert/stash/commit/candidate edits in this dispatch | .pdca/issue-655/rv2/attempts/n1/candidate-preservation.md
2026-12-26T03:16:35Z | DO | revision r1 | attempt 1 | evidence-only re-gather round 1 complete (candidate frozen, no candidate edits, attempt unspent n=1/3): API delta observed; exact 3,5,7 A:{3,7} B:{5} buffered PASS sync+async (probe-topology-buffered); streaming CONFIRMED DEFECT group-order yields 311,711,511 recorded for CHECK (fix belongs to corrective n=2); prepared/refusal zero-SQL/docs observations packaged; recheck handoff .pdca/issue-655/rv2/check-recheck-handoff.md | .pdca/issue-655/rv2/attempts/n1/regather/summary.json
2026-12-26T03:19:37Z | CHECK | revision r1 | attempt 1 | #655 recheck not accepted; два впервые подтверждённых дефекта; Notice: «при сборе B» исправлено при закреплении на «при сбое B», смысл не изменён | .pdca/issue-655/rv2/check-recheck-verbatim.md
2026-12-26T03:19:37Z | DO | revision r1 | attempt 2 | DO started N=2 #655; 1.2.4 HEAD 17aec90b9, 43 физических пути (42 строки Git, включая RM), индекс сохранён; #656 не начат | .pdca/issue-655/rv2/check-recheck-verbatim.md
2026-12-26T03:27:11Z | DO | revision r1 | attempt 2 | #655 655-streaming-order-nonadjacent-groups fix #1 applied; проверки в работе | src/nextorm.core/DataContext/DataContext.cs, src/nextorm.core/Sharding/FanOut/VariantBatchGroup.cs
2026-12-26T03:27:11Z | DO | revision r1 | attempt 2 | #655 655-doc-prescoped-step-rejection fix #1 applied; проверки в работе | docs/guide/25-sql-batch.md, docs/ru/guide/25-sql-batch.md
2026-12-26T03:48:43Z | DO | revision r1 | attempt 2 | #655 DO complete N=2; исправления №1 обоих ключей, 119/119 native-ID, 0 пропусков; кандидат заморожен, #656 не начат | .pdca/issue-655/rv2/attempts/n2/do-report.md
2026-12-26T03:49:30Z | CHECK | revision r1 | attempt 2 | Notice: evidence-only verification N=2; producer binding openai/gpt-6.2-sol confirmed from own exposed session model (GPT-6.2 Sol); variant and effort not exposed; packet unchanged, independent judge remains to be supplied | .pdca/issue-655/rv2/check-recheck2-handoff.md:514
2026-12-26T03:57:38Z | CHECK | revision r1 | attempt 2 | #655 N=2 substitute recheck2 по сообщению драйвера: `655-API` met; `655-EXEC` met; `655-REJECT` unverified (только наблюдение исправленного текста); судья-замена `qwen4-max#high` отличается от `opencode-go/muse-ember-1.1` (n=1) и `openai/gpt-6.2-sol` (n=2); прежний судья не подтвердил независимость (та же модель, effort не раскрыт). Исходный отчёт запрошен, не реконструирован | .pdca/issue-655/rv2/check-recheck3-handoff.md
2026-12-26T03:57:38Z | DO | revision r1 | attempt 2 | #655 N=2 evidence-only 655-doc-prescoped-fix-observation-n2 round 1 opened; candidate frozen | .pdca/issue-655/rv2/attempts/n2/regather-doc/scout-observation.md
2026-12-26T03:57:38Z | DO | revision r1 | attempt 2 | #655 N=2 evidence-only round 1 completed; EN/RU 2/2 SHA-256 match, all 42 candidate hashes match; counters unchanged; CHECK handoff prepared but source pending | .pdca/issue-655/rv2/attempts/n2/regather-doc/hash-binding.md
2026-12-26T03:59:22Z | DO | revision r1 | attempt 2 | #655 N=2 evidence packaging: substitute CHECK recheck2 закреплён дословно, сообщение драйвера заменено источником; блокер источника снят, продукт и счётчики неизменны | .pdca/issue-655/rv2/check-recheck2-substitute-verbatim.md; .pdca/issue-655/rv2/check-recheck3-handoff.md
2026-12-26T04:03:57Z | CHECK | revision r1 | attempt 2 | #655 N=2 accepted; API/EXEC/REJECT met; RA evidence round 1 gap closed, round 2 не нужен | .pdca/issue-655/rv2/check-recheck3-verbatim.md
2026-12-26T04:03:57Z | ACT | revision r1 | attempt 2 | #655 N=2 accepted pending ACT closure/local commit; retrospective prepared, no commit, #656 unchanged | .pdca/issue-655/rv2/act-retrospective-handoff.md
2026-12-26T04:06:25Z | ACT | revision r1 | attempt 2 | #655 N=2 ACT completed, outcome accepted; ретроспектива закреплена; локальный коммит в этом dispatch, #656 не запущен | .pdca/issue-655/rv2/retrospective.md
2026-12-26T04:06:26Z | ACT | revision r1 | attempt 2 | #655 N=2 локальный коммит edab42c922220c773cb1eb738283c2826e5cbba3; 45 staged Git entries, 46 физических путей; переименование после индексации правок распознано при -M20%; single lane свободна для следующего DO #656 по dispatch драйвера (не запущен здесь); #655 OPEN, без push/merge/GitHub | .pdca/issue-655/rv2/attempts/n2/act-closure.log
