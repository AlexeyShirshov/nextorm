# Cycle status: issue-20-querycommand-bridge-fixes / cycle 1

## Current state

- task: `issue-20-querycommand-bridge-fixes` · form: `cycle` (Bounded Execution) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3`
- scope: три подтверждённых дефекта SQL-трансляции моста на замороженном N3 checkout; без расширения на baseline кампании · status path: `.pdca/status/issue-20-querycommand-bridge-fixes.md`
- goal: исправить BR-01–03 с red/green-регрессиями при сохранении BR-04–05 — §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `incomplete/STOP` (BR-03/BR-04 unmet; BR-02 is met in the latest separation run)
- supersession: the earlier header/progress entry listing BR-02 as unmet is retained in the chronology; `sep-batch-1.log` and the pinned DO report supersede it for BR-02 (`BR-02 met`).
- source: user instruction «да, исправляй, разрешаю» · context refs: campaign status `.pdca/status/issue-20-querycommand-parity.md`, N3 evidence `.pdca/issue-20-querycommand-parity/rv1/N3/attempts/n1/`
- criteria: `BR-01–05` — exact text in §PLAN record `r1`; source: `.pdca/issue-20-querycommand-bridge-fixes/rv1/report-de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987.md`

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task. The campaign remains `blocked` with its baseline unfinished; this local cycle is not a replacement for that baseline.

## PLAN record

### r1

`{"path":".pdca/issue-20-querycommand-bridge-fixes/rv1/report-de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987.md","sha256":"de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987"}`

## Approval record

not applicable: autonomous mode; no separate approval gate. User authorization, verbatim: «да, исправляй, разрешаю».

## DO result

`cannot-finish: separation experiment completed. BR-01 and BR-02 are green; BR-03 still fails with the free value : Int32 expression, and NativeQueryableCountTests.StandaloneGroupJoinMaterializesScalarOperands fails on the same shape (the batch is 6 passed / 2 failed: BR-03 and that existing scalar test). A broad sort-rewrite skip made BR-03 green but changed the existing ranked ordering to 2,3 instead of 1,2, so it is not separable within the allowed surface. Final build is clean, 0 warnings/errors. CHECK not run.`

## CHECK record

`not run: DO ended without a candidate; step ACT is incomplete/STOP.`

## ACT record

Completed: `incomplete/STOP` on the routed DO → ACT, `N=1/r=1/n=1/3`, zero acceptance. CHECK not run.

Per criterion: **BR-01 met**; **BR-02 met**; **BR-03 unmet**; **BR-04 unmet** (existing `NativeQueryableCountTests.StandaloneGroupJoinMaterializesScalarOperands` is red); **BR-05 met** (clean build, 0 warnings/errors).

Residual: BR-03 needs a deeper binding of the substituted GroupJoin scalar sort key for the composed projection shape while keeping existing standalone ranked ordering `1,2`. The two tested variants are preserved as evidence: broad skip fixes BR-03 but changes existing standalone ranked ordering to `2,3`; narrow BR-02 transport leaves BR-03 and the existing scalar test red.

Changed files remain uncommitted: `src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs` (BR-01 raw-column fix), `src/nextorm.core/Query/Linq/NextormQueryProvider.Reprojection.cs` (BR-02 identity/non-identity sort transport), and `tests/nextorm.integration.tests/Core/NativeQueryable/BridgeTranslationRegressionTests.cs` (three regressions). No Git actions. The campaign status `.pdca/status/issue-20-querycommand-parity.md` is untouched and remains blocked. Exact DO identity: `.pdca/issue-20-querycommand-bridge-fixes/rv1/report-290b882f51d6dcefa6b215bfb4725ffca47ecb277d868c564bd9b51ae4172d6d.md`, SHA-256 `290b882f51d6dcefa6b215bfb4725ffca47ecb277d868c564bd9b51ae4172d6d`.


### Expert advisory addendum

Exact original expert report from `ses_db61b9921ffe1oMtqWn0INGgB4`: `.pdca/issue-20-querycommand-bridge-fixes/rv1/report-beac6a9d959e236bb70d956738278e4370fc429965e9350c03d2c1e3680697e5.md`, SHA-256 `beac6a9d959e236bb70d956738278e4370fc429965e9350c03d2c1e3680697e5`.

BR-03 remains **unresolved, not a limitation or deferred item**. The binding defect is the detached sort operand retaining a free `value` owned by the projection, not the sort (`sort-identity-and-owner.md:3,7`). The standalone native rank with its original keys and `Take(2)` has not been observed: the native `1,2` result was observed for buffered scalar IDs, while standalone `2,3` came only from the broad-skip bridge. Before any separately authorized fix, verify the exact standalone native rank reading `Value` only after materialization.

The advisory also rules that the earlier broad-skip and narrow-transport evidence does not establish that a compatible fix is impossible. The `incomplete/STOP` outcome, counters, criteria and changed files are unchanged; no new attempt, product edit, probe or Git action is created by this addendum.
## Lessons learned

Exact original retrospective from `ses_db61c8d58ffenzcnkhUiHbnH28`: `.pdca/issue-20-querycommand-bridge-fixes/rv1/report-1e2e2642d25764fbd133162dbd2f300459b42a8e09022d4f0be1f853e4301dbb.md`, SHA-256 `1e2e2642d25764fbd133162dbd2f300459b42a8e09022d4f0be1f853e4301dbb`. Retrospective complete; analysis only.

## Revision history

`none`

## Defect history

`none`

## Changed files

`.pdca/status/issue-20-querycommand-bridge-fixes.md` — created and updated through ACT finalization; `.pdca/issue-20-querycommand-bridge-fixes/rv1/report-de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987.md` — pinned PLAN; `.pdca/issue-20-querycommand-bridge-fixes/rv1/` — build/test logs; `src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs` — BR-01 raw-column identifier fix; `src/nextorm.core/Query/Linq/NextormQueryProvider.Reprojection.cs` — BR-02 identity/non-identity derived sort-key transport; `tests/nextorm.integration.tests/Core/NativeQueryable/BridgeTranslationRegressionTests.cs` — three focused regressions (BR-01/BR-02 green, BR-03 red). These product/test files remain uncommitted; no Git actions. No debug instrumentation remains. Campaign status untouched and still blocked.

## Git state

`status path: .pdca/status/issue-20-querycommand-bridge-fixes.md — created this cycle · untracked (durable on disk, not committed)`. Baseline: `HEAD cc3ce88276c1b682f9baa709450a8fd407886e91` plus the six protected files; no Git add/stage/commit/push.

## Progress log

2026-12-06T04:53:42.353583+00:00 | PLAN | revision 1 | attempt 0 | N=1 local cycle: PLAN pinned; autonomous authorization recorded | .pdca/issue-20-querycommand-bridge-fixes/rv1/report-de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987.md
2026-12-06T04:53:42.353583+00:00 | DO | revision 1 | attempt 1 | N=1 local cycle: DO started | .pdca/issue-20-querycommand-bridge-fixes/rv1/report-de5193aa81c4c03148ea159ffa37b696f096e91a4a63151f3bb8467edbef8987.md
2026-12-06T05:15:44.376327+00:00 | DO | revision 1 | attempt 1 | N=1 local cycle: resumed after host cap; BR-01/BR-02 intermediate only, BR-03 free value and existing GroupJoin failures remain open | .pdca/issue-20-querycommand-bridge-fixes/rv1/check-br03-existing.log
2026-12-06T05:41:24.869214+00:00 | DO | revision 1 | attempt 1 | N=1 local cycle: cannot-finish; BR-01 green, BR-02/BR-03 red, existing scalar GroupJoin test red; no CHANGE candidate | .pdca/issue-20-querycommand-bridge-fixes/rv1/final-three-regressions.log
2026-12-06T05:45:19.430133+00:00 | DO | revision 1 | attempt 1 | N=1 local cycle: separation result BR-01/BR-02 green, BR-03 red; existing scalar GroupJoin red; no clean candidate | .pdca/issue-20-querycommand-bridge-fixes/rv1/sep-batch-1.log
2026-12-06T05:47:14.552595+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: ACT finalized incomplete/STOP; BR-01/BR-02 met, BR-03/BR-04 unmet; event retained after DO supersession | .pdca/issue-20-querycommand-bridge-fixes/rv1/report-1e2e2642d25764fbd133162dbd2f300459b42a8e09022d4f0be1f853e4301dbb.md
2026-12-06T05:54:52.374074+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: expert advisory addendum recorded; BR-03 unresolved, outcome unchanged | .pdca/issue-20-querycommand-bridge-fixes/rv1/report-beac6a9d959e236bb70d956738278e4370fc429965e9350c03d2c1e3680697e5.md
