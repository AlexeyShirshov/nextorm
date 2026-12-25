# Cycle status: issue-20-querycommand-br03-provenance-paging-fix / cycle 1

## Current state

- task: `issue-20-querycommand-br03-provenance-paging-fix` · form: `cycle` (ordinary) · specialized skill: `pdca-dotnet` (includes `pdca-coder`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3` (created at 0/3; DO completed; CHECK not accepted)
- scope: provenance/paging BR-03 fix on composed and standalone, preserving correlation and exact ordering · status path: `.pdca/status/issue-20-querycommand-br03-provenance-paging-fix.md`
- goal: working, compatible BR-03 fix for composed and standalone in one candidate accepted by independent CHECK; not a claim of full parity
- phase: `ACT` · record: `completed` · outcome: `incomplete/STOP`
- retrospective: exact raw report persisted under §Lessons learned after the STOP; the earlier `record: completed` label was premature until this persistence.
- source: user instruction «надо исправить ошибку» · context refs: stopped ownership `.pdca/status/issue-20-querycommand-br03-ownership.md` SHA-256 `cc9f6560…5575`, stopped distinction `.pdca/status/issue-20-querycommand-br03-distinction.md` SHA-256 `a791145c…c436`, stopped occurrence-flow `.pdca/status/issue-20-querycommand-br03-occurrence-flow.md` SHA-256 `b87ac1e9…75f4`, closed compat `.pdca/status/issue-20-querycommand-br03-compat.md` SHA-256 `c26c4e88…d9de`, parent campaign `.pdca/status/issue-20-querycommand-parity.md` SHA-256 `fe707773…ab5908`; expert `1a60daee…c69e`; boundary decision `db83c334…2563`; none reopened
- criteria: `BR03-OWNER`, `BR03-PAGING`, `BR03-STANDALONE`, `BR03-PAIR`, `BR03-ROWS`, `BR03-BR0102`, `BR03-NOREG`, `BR03-TESTS`, `BR03-COMPAT` — exact text, threshold `8/8` and exactly `[1,2]` in §PLAN record; source: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/report-24dbf8ca06c258fed16aeb90267a16c1968c343b579da219d3f37cb85d1d58fe.md`
- evidence root: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/`
- baseline anchor: restored pre-N=2 identities `QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`; clean build; `6/8` baseline observation, not accepted campaign base
- defect history: key `BR-03`; four prior internal experiments (broad skip, narrow transport, node binding, `BindDetachedScalarSort`) and the occurrence-flow rejected candidate preserved; no reset; occurrence-flow `incomplete/STOP` remains unchanged
- expert/boundary: occurrence-flow expert `1a60daee…c69e` and planner boundary decision `db83c334…2563` remain unchanged; the provenance/consumption gap is the starting risk, not a proven impossibility
- excluded surfaces: EF, `ToNextOrmQueryable`, `L20-C-0192`, `InMemory`, `linq2db`; no Git
- safety gates: CRLF, CPM, `TreatWarningsAsErrors`; `MemAvailable ≥ 2621440 kB` immediately before every build-capable command; SQLite and required provider evidence bounded; sole executor `ses_db97b84ddffeR6T5Rwo7p5WdhQ`, independent CHECK

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task. New mandate: «надо исправить ошибку». The parent campaign remains blocked without an accepted baseline; this local fix cycle does not claim full parity.

## PLAN record

### r1

`{"path":".pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/report-24dbf8ca06c258fed16aeb90267a16c1968c343b579da219d3f37cb85d1d58fe.md","sha256":"24dbf8ca06c258fed16aeb90267a16c1968c343b579da219d3f37cb85d1d58fe"}`

#### Criteria (verbatim from pinned PLAN)

> The design must make provenance explicit: the composed in-query scalar selector's operand must be tied to the particular projection occurrence at the rewrite (not merely an equivalent outer scalar), and the paging sort under LIMIT 2 must preserve the correlated expressions rather than rendering them as literals, so the original two-key ordering determines membership before Take(2).

ID двух условий соответственно: `BR03-OWNER`, `BR03-PAGING`.

> The standalone ranked path and the post-materialization row.Value read must keep the original rewrite and exact [1,2]; the standalone path must not receive special handling for an in-query consumer.

ID: `BR03-STANDALONE`.

> Acceptance: composed BR-03 and StandaloneGroupJoinMaterializesScalarOperands both red→green on the same candidate; standalone exact [1,2]; BR-01/02 green; no regression; no weakened/deleted/skipped tests; public API and native QueryCommand semantics unchanged.

ID частей по порядку: `BR03-PAIR`, `BR03-ROWS`, `BR03-BR0102`, `BR03-NOREG`, `BR03-TESTS`, `BR03-COMPAT`.

**Мера:** число прошедших сценариев из тех же восьми случаев локальной регрессионной области, без исключений, плюс точная упорядоченная последовательность двух ID для standalone. Сравнимы исходный снимок и один кандидат при одинаковых входных данных, провайдере, конфигурации и составе случаев. Наблюдаемая точка отсчёта — `6/8`: оба целевых сценария красные. Порог — `8/8` и ровно `[1,2]`: оба отказа устранены, остальные случаи не регрессируют. `7/8` отклонённого кандидата не является базой. Зелёные результаты сами по себе не закрывают `BR03-OWNER` и `BR03-PAGING`.

## Approval record

not applicable: autonomous mode; no separate approval gate. User instruction, verbatim: «надо исправить ошибку».

## DO result

Candidate complete at `n=1/3`; all pinned criteria met on the same candidate, no acceptance claimed. Focused composed and standalone passed; standalone exact `[1,2]`; affected batch `8/8` with 0 failed/0 skipped. Provenance: the scalar projection occurrence link is explicit and the paging subquery is rewritten to the paging command's scalar source expression; SQL shows paging `EXISTS`/`COUNT` using the row scalar while the window uses correlated `t7.Value`, so both keys determine membership before `LIMIT 2`. Exact report: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/do-result.md`, SHA-256 `f10e44cdee41e788330c556770785d6a916a52d7093bf9a16155b6abdd86ef4f`. Candidate diff: `candidate-final.diff` (SHA-256 `534a6631e8f8517072515a4834885a1eda1746f4cc3d08fe381d739f1f42e862`); candidate copies/logs `candidate-*`, `attempt1-*`, `final-focused-*`, `final-batch-8-gated.log`. Product changes retained pending CHECK: `QueryCommand.QueryPreparer.cs` `a21992a4…5665`, `ExpressionExtensions.cs` `b561379b…82fe`; other listed files baseline. No Git. Independent CHECK not started.


### Evidence re-gather (CHECK request)

One consolidated re-gather completed without incrementing `n`; `N=1/r=1/n=1/3` and the candidate are unchanged. Evidence report: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/regather-evidence.md`, SHA-256 `bc76b9416c0b925bb61e0913a6cfb7ccd0731cbe7fd930a3a6addee1c01be17e`. It records: (1) same-instance projection-parameter/member/owner identity through `TRACE_REGISTER` → `TRACE_BIND` → `TRACE_PAGING_GATE`/`TRACE_PAGING_MAP` in composed and standalone; the standalone shares the paging rewrite and has no composed-only branch; the post-materialization read emits no translation trace; (2) native xUnit unique IDs/selectors and 8/8 per-case outcomes, including the previous nested-collection failure, with the standalone pass bound to the unchanged `[1,2]` assertion; (3) gated-candidate paging SQL using the row scalar (`id`) and window SQL using `t7.Value`, baseline-relative scope/test-integrity/public-API observations, and the native QueryCommand branch without the bridge link. Candidate hashes re-verified `QueryCommand.QueryPreparer.cs` `a21992a4…5665` and `ExpressionExtensions.cs` `b561379b…82fe`; test files unchanged; build `regather-final-candidate-build.log` exit 0; post-restore focused runs pass. Prior stopped/closed/parent records untouched.


## CHECK record

`not accepted` at `N=1/r=1/n=1/3`: eight criteria met, **`BR03-OWNER` unverified**. Exact independent CHECK report from `ses_db4a203b4ffe3gq6SRASLe52kO`: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-e257b04139279ff8814305ba8f01110c390977620ee1c251aebea530b18a9cbf.md`, SHA-256 `e257b04139279ff8814305ba8f01110c390977620ee1c251aebea530b18a9cbf`. Exact proof gap: the frozen record identifies the scalar at registration, binding and paging, but does not link the composed in-query selector's operand to the owner occurrence registered at rewrite; equivalent SQL and rows do not establish that link. Routing: ACT `incomplete/STOP`; no second gather, implementation retry, further CHECK, PLAN revision or acceptance.

## ACT record

Completed: `incomplete/STOP` (planner-directed) at `N=1/r=1/n=1/3`; CHECK remains **not accepted**; eight criteria met, `BR03-OWNER` unverified. Pinned final expert disposition from `ses_db48fbdacffe7pvAi4VkOGuvef`: `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-5287ee375d709f733cda1c32bf5f10d6c763b0b4b32ebb2bd53038b1d145a98c.md`, SHA-256 `5287ee375d709f733cda1c32bf5f10d6c763b0b4b32ebb2bd53038b1d145a98c`. Candidate untouched and uncommitted: diff `534a6631e8f8517072515a4834885a1eda1746f4cc3d08fe381d739f1f42e862`; `QueryCommand.QueryPreparer.cs` `a21992a4…5665`; `ExpressionExtensions.cs` `b561379b…82fe`. Pre-ACT status snapshot retained at `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/status-pre-act-f107f6fd846943dd4f0dcfb0b6d02d34eeea05a5e56224be70a564231f46f9e5.md`, SHA-256 `f107f6fd846943dd4f0dcfb0b6d02d34eeea05a5e56224be70a564231f46f9e5`. No accepted baseline or increment; parent campaign remains blocked, not closed. No retry, new evidence round, further CHECK, PLAN revision, acceptance or Git action. Process lesson: the spent re-gather established parameter identity through registration/binding/paging but not the selector-to-owner link.

Retrospective persistence and completion label: the planner-directed STOP was recorded at `N=1/r=1/n=1/3`; at that moment the raw retrospective was pending, so the earlier `record: completed` label was premature (retrospective finding). The exact original report is now pinned at `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094.md` (SHA-256 `8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094`) and persisted under §Lessons learned; final ACT completion is claimed only from this persistence. The STOP outcome, eight criteria met / `BR03-OWNER` unverified, `N=1/r=1/n=1/3`, candidate pins, pre-ACT snapshot, no accepted baseline/increment and the parent-blocked state are unchanged.

## Lessons learned

`pending: retrospective not yet conducted` — retrospective packet prepared for a fresh checker under `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/`; raw retrospective report not yet returned. Closure blocker: ACT retrospective remains incomplete until the raw report is recorded; no fallback analysis by the driver or executor. (Historical state at the planner-directed STOP; retained as the step record.)

Resolved after the STOP: the exact original container retrospective from `ses_db48cbeafffe0F43bWKQSRiy7H` is pinned at `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094.md`, SHA-256 `8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094`, and persisted verbatim below. The raw report was pending when the STOP was recorded; it is now persisted. The report is analysis only and does not change the STOP.

Exact original retrospective (verbatim):

````text
### ACT retrospective — BR‑03 provenance/paging fix

1. **Planning and DO reporting — separate behavior from identity.** PLAN explicitly distinguished the expected rows and paging order from the origin of the composed selector’s operand. DO had evidence for the former: the eight scoped cases passed and standalone returned exactly `[1,2]`. Its statement that all criteria were met went beyond those observations. In future handoffs, report the observed behavior and name any unobserved link separately. *Evidence:* pinned PLAN, lines 23–41; `rv1/N1/do-result.md:7–24,39–46`.

2. **Verification — observe the consumer named by the criterion.** The single re-gather followed the same parameter through registration, sort binding and paging. Independent CHECK identified the decisive limit: standalone emitted the same kinds of events without an in-query selector. Seeing those events during the composed test therefore did not identify what its selector consumed. For future provenance checks, frame the observation around both endpoints: which operand did the selector consume, and what ties it to the particular owner registered at rewrite? Equivalent SQL and rows cannot distinguish that owner from an equivalent scalar. *Evidence:* `rv1/N1/regather-evidence.md:10–38`; pinned CHECK report, lines 7, 17–19.

3. **Closure — distinguish a spent evidence allowance from exhausted implementation attempts.** The expert consultation clarified why neither a different observer nor a revision solely to collect another trace would resolve the gap within the existing rules. The planner-directed `incomplete/STOP` preserved the candidate untouched and uncommitted at `N=1`, `r=1`, `n=1/3`. Recording **which allowance was spent** kept the missing proof from being misreported as a failed implementation or an impossible requirement. *Evidence:* pinned expert report, lines 1–12; cycle status, lines 62–66.

**Limits:** This analysis uses the local cycle’s existing phase records only. The selector-to-owner observation is absent; whether the candidate actually preserved that link remains unknown. No new verification was performed, and no parity conclusion follows.

**Retrospective complete.**
````

## Revision history

`none`

## Defect history

`BR-03` — new ordinary cycle `N=1/r=1/n=1/3`; four prior internal experiments plus occurrence-flow rejected candidate preserved; no reset. Candidate: eight criteria met, 8/8 and exact `[1,2]`, but `BR03-OWNER` unverified; ACT `incomplete/STOP`; no accepted fix, no baseline/increment, no N=2. Prior occurrence-flow STOP, expert `1a60daee…c69e`, boundary `db83c334…2563` unchanged.

## Changed files

`.pdca/status/issue-20-querycommand-br03-provenance-paging-fix.md` — modified; `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/report-24dbf8ca06c258fed16aeb90267a16c1968c343b579da219d3f37cb85d1d58fe.md` — pinned PLAN; `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/do-result.md` — DO report (`f10e44cd…ef4f`); `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/candidate-final.diff`, `candidate-*` copies and `attempt1-*`/`final-*` logs — candidate evidence; `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/regather-evidence.md` and `regather-*` logs/JSON — CHECK-requested re-gather evidence (`bc76b941…e17e`). Product candidate edits retained untouched: `src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs` and `src/nextorm.core/Utilities/ExpressionExtensions.cs`; exact CHECK report `report-e257b041…9cbf`, expert `report-5287ee37…a98c`, pre-ACT snapshot `status-pre-act-f107f6fd…f9e5`, retrospective packet under N1; `.pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094.md` — exact original retrospective (`8ac05d36…b094`); no Git action.

## Git state

`status path: .pdca/status/issue-20-querycommand-br03-provenance-paging-fix.md — modified this cycle · untracked (durable on disk, not committed)`. Baseline `HEAD cc3ce88276c1b682f9baa709450a8fd407886e91` plus the restored pre-N=2 dirty file set; candidate product edits retained untouched and uncommitted; CHECK not accepted; no Git add/stage/commit/push.

## Progress log

2026-12-06T12:02:56.886590+00:00 | PLAN | revision 1 | attempt 0 | N=1 ordinary cycle: PLAN pinned; creation counters n=0/3; DO not started | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/report-24dbf8ca06c258fed16aeb90267a16c1968c343b579da219d3f37cb85d1d58fe.md
2026-12-06T12:04:47.818326+00:00 | DO | revision 1 | attempt 1 | N=1 fix cycle: DO started for provenance/paging BR-03 candidate | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/
2026-12-06T12:39:00.350701+00:00 | DO | revision 1 | attempt 1 | N=1 fix cycle: candidate complete; focused pair green, standalone [1,2], 8/8; product changes retained pending CHECK | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/do-result.md
2026-12-06T12:56:12.454415+00:00 | DO | revision 1 | attempt 1 | N=1 fix cycle: evidence re-gather complete; native 8/8, identity chain and gated SQL captured; N=1/r=1/n=1/3 unchanged; candidate hashes re-verified | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/regather-evidence.md
2026-12-06T13:02:19.165316+00:00 | CHECK | revision 1 | attempt 1 | N=1 fix cycle: not accepted; eight criteria met, BR03-OWNER unverified; proof gap; no further CHECK | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-e257b04139279ff8814305ba8f01110c390977620ee1c251aebea530b18a9cbf.md
2026-12-06T13:02:19.165394+00:00 | ACT | revision 1 | attempt 1 | N=1 fix cycle: planner-directed incomplete/STOP; candidate untouched; pre-ACT snapshot retained; expert/CHECK pinned; no retry/evidence/check/revision/Git; retrospective packet prepared | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-5287ee375d709f733cda1c32bf5f10d6c763b0b4b32ebb2bd53038b1d145a98c.md
2026-12-06T13:04:07.093249+00:00 | ACT | revision 1 | attempt 1 | N=1 fix cycle: exact container retrospective pinned and persisted under §Lessons learned; STOP, candidate pins and counters unchanged; completion recorded after persistence | .pdca/issue-20-querycommand-br03-provenance-paging-fix/rv1/N1/report-8ac05d36c3834b84ac9588376dbe2be7c6eff828fc111fc18cd9ee9563a9b094.md
