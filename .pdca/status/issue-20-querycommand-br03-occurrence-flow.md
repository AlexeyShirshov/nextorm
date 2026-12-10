# Cycle status: issue-20-querycommand-br03-occurrence-flow / cycle 1

## Current state

- task: `issue-20-querycommand-br03-occurrence-flow` · form: `cycle` (ordinary) · specialized skill: `pdca-dotnet` (includes `pdca-coder`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3` (created at 0/3; the plan allows one candidate and one DO pass; DO completed; CHECK not accepted)
- scope: occurrence-flow product probe (one hypothesis, one candidate, one DO pass → independent CHECK) · status path: `.pdca/status/issue-20-querycommand-br03-occurrence-flow.md`
- goal: working BR-03 fix in the LINQ bridge preserving compatibility; one candidate only if all admission conditions hold; a negative probe result is neither a fix nor parity
- phase: `ACT` · record: `completed` · outcome: `incomplete/STOP`
- retrospective: exact raw report persisted under §Lessons learned after the STOP; the earlier `record: completed` label was premature until this persistence.
- source: user mandate «разрешаю отдельный шаг, продолжай работу над задачей» · context refs: stopped ownership `.pdca/status/issue-20-querycommand-br03-ownership.md` SHA-256 `cc9f6560…5575`, stopped distinction `.pdca/status/issue-20-querycommand-br03-distinction.md` SHA-256 `a791145c…c436`, closed compat `.pdca/status/issue-20-querycommand-br03-compat.md` SHA-256 `c26c4e88…d9de`, parent campaign `.pdca/status/issue-20-querycommand-parity.md` SHA-256 `fe707773…ab5908`; prior distinction CHECK `84da7013…1d99`; none reopened
- criteria: `BR03-FLOW-01`/`02`/`03` — exact text, 2-of-2 red→green denominator, exact `[1,2]`, `[2,3]` failure, BR-01/02 preservation and no-weakening rules in §PLAN record; source: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/report-4ae9345437468a295bb480e058fb385a3dd1d9fe424873f2c6f166a403a2c56f.md`
- evidence root: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/`
- baseline anchor: restored pre-N=2 identities `QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`; clean build; `6/8` diagnostic point, not accepted campaign base
- defect history: key `BR-03`; four prior internal experiments preserved (broad skip, narrow transport, node binding, `BindDetachedScalarSort`); not reset; do not repeat on old facts
- expert preconditions: `a7f20c2f…bd00` and `d43f010b…8fe13` (admission assumptions, not established properties of the current tree)
- excluded surfaces: EF, `ToNextOrmQueryable`, `L20-C-0192`, `InMemory`, `linq2db`; no Git
- safety gates: CRLF, CPM, `TreatWarningsAsErrors`; `MemAvailable ≥ 2621440 kB` immediately before every build-capable command; SQLite/provider evidence bounded to the affected scope; sole executor `ses_db97b84ddffeR6T5Rwo7p5WdhQ`, independent CHECK

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task. Separate mandate: «разрешаю отдельный шаг, продолжай работу над задачей». The parent campaign remains blocked; this local product probe does not claim full parity.

## PLAN record

### r1

`{"path":".pdca/issue-20-querycommand-br03-occurrence-flow/rv1/report-4ae9345437468a295bb480e058fb385a3dd1d9fe424873f2c6f166a403a2c56f.md","sha256":"4ae9345437468a295bb480e058fb385a3dd1d9fe424873f2c6f166a403a2c56f"}`

#### Criteria (verbatim from pinned PLAN)

Требования пользователя сохраняются дословно:

- “so that the composed in-query scalar case binds the detached operand, while the standalone `ranked` path and the post-materialization `row.Value` read keep the original rewrite and the exact rank [1,2].”
- “It must preserve BR-01/02 green, the original two-key ordering before Take(2), all existing tests/expectations, public API and native QueryCommand semantics; no weakened/deleted/skipped tests.”
- “The fix may proceed only if the candidate simultaneously satisfies composed and standalone; a green composed bought with [2,3] standalone is a failure.”

| ID | Наблюдаемый исход |
|---|---|
| `BR03-FLOW-01` | `ScalarGroupJoinOrderByCorrelatedAnyKeepsTheOuterScalarBound` и `StandaloneGroupJoinMaterializesScalarOperands` **оба** переходят из red в green на одном кандидате. Ошибка со свободным `value` устранена, существующие ожидания сохранены. |
| `BR03-FLOW-02` | Оба исходных ключа сохраняют свой порядок приоритета и направления **до** `Take(2)`. Самостоятельный `ranked` даёт ровно `[1,2]` в этом порядке; `[2,3]` — отказ независимо от результата composed. Для самостоятельного пути и чтения `row.Value` после материализации сохраняется исходное поведение переписывания, без специальной обработки для in-query потребителя. |
| `BR03-FLOW-03` | BR‑01/02 остаются зелёными. Нет регрессии существующих ожиданий в затрагнутой области, ослабленных, удалённых или пропущенных тестов, изменений публичного API либо нативной семантики `QueryCommand`. |

**Измерение и доказательство.** Для red→green знаменатель — ровно два указанных регрессионных сценария, единица — исход сценария, порог пользователя — **2 из 2**. Ранжирование сравнивается как упорядоченная последовательность, не как множество. Сопоставимость требует неизменных запросов, данных и ожиданий при сопоставимых конфигурациях сборки, обнаружения и провайдера. CHECK должен установить на одном идентифицированном кандидате и обе предпосылки владения, и все поведенческие исходы; зелёный статус сам по себе не доказывает владение. Способ проверки и источники доказательств выбирает CHECK. Обязательное `unverified` не допускает PASS.

## Approval record

not applicable: autonomous mode; no separate approval gate. User mandate, verbatim: «разрешаю отдельный шаг, продолжай работу над задачей».

## DO result

`incomplete/STOP` after the single permitted candidate at `n=1/3`. The candidate added an internal `DetachedScalarLink` from the scalar projection parameter to the consumed nested `row.Value` occurrence and bound it at subquery normalization. It removed the free `value` and made composed GREEN, but standalone `ranked` remained `[2,3]` instead of `[1,2]`; candidate batch `7/8` (only standalone failed; BR-01/02 and composed green). The compatibility open point is the wrapper's own paging `ORDER BY` before the window: it renders the prepared outer-reference markers as indices/constants, so `Take(2)` selects the wrong two outer rows before the correct `Any`/`Count` window order. No accepted product patch; the candidate was reverted and the tree restored to the baseline. Exact report: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/do-result.md`, SHA-256 `217f19a3a862ef3b2ee2d114ee026ae0224d8a6a7e01c7c3e57417429cc17d90`. Candidate diff: `candidate-diff.patch`; candidate logs `candidate-1-*`; restored evidence `final-restored-*`. Tree: `4536b993…`, `f0f7895c…`, `84e3be06…`; clean build; restored batch `6/8` with composed and standalone red on free `value`. No N=2, no fix, no acceptance.

## CHECK record

`not accepted` at `N=1/r=1/n=1/3`. Per criterion: `BR03-FLOW-01` **unmet**; `BR03-FLOW-02` **unmet**; `BR03-FLOW-03` **unverified**; 1 of 2 red→green, not accepted. Exact CHECK report from `ses_db553f745ffeW6NOBFQBOb2hF0`: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-461ac3b1bcdc1aa32a5e203e061225cdf421df3305b8622b8c802b85a1b80491.md`, SHA-256 `461ac3b1bcdc1aa32a5e203e061225cdf421df3305b8622b8c802b85a1b80491`. Exact cause: the paging `EXISTS`/`COUNT` keys use literals while the correlated window uses `t7.Value`; `t2.id desc limit 2` retains IDs 3 and 2, so the window cannot recover ID 1; standalone returns `[2,3]`, not `[1,2]`. Ownership evidence gap: the SQL shows a correlated outer value but does not trace the exact projection occurrence from rewrite to selector; the composed pass does not establish that identity. Routing: ACT `incomplete/STOP`; defect in the candidate, not the contract; one-candidate/one-DO-pass limit exhausted; no accepted patch, no `N=2`, no PLAN revision, no parity claim.

## ACT record

Completed: `incomplete/STOP` (CHECK-directed) at `N=1/r=1/n=1/3`; N=1 not accepted; `BR03-FLOW-01`/`02` unmet, `BR03-FLOW-03` unverified. One candidate/one DO pass exhausted; no accepted patch, no `N=2`, no PLAN revision, no parity claim. The candidate diff is retained as evidence only; the tree is restored to the pre-N=2 baseline (`QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`), clean build, `6/8` with composed BR-03 and `StandaloneGroupJoinMaterializesScalarOperands` red on free `value : System.Int32`; not a valid product candidate. Stopped ownership `.pdca/status/issue-20-querycommand-br03-ownership.md` (`cc9f6560…5575`), stopped distinction `.pdca/status/issue-20-querycommand-br03-distinction.md` (`a791145c…c436`), closed compat `.pdca/status/issue-20-querycommand-br03-compat.md` (`c26c4e88…d9de`) and parent campaign `.pdca/status/issue-20-querycommand-parity.md` (`fe707773…ab5908`) remain untouched; the campaign remains blocked. Retrospective packet prepared for a fresh checker; the raw retrospective report was not yet recorded at that point (closure blocker), and no fallback analysis is authorized.

Retrospective persistence and completion label: the CHECK-directed STOP was recorded immediately at `N=1/r=1/n=1/3`; at that moment the raw retrospective was pending, so the earlier `record: completed` label was premature (retrospective finding). The exact original report is now pinned at `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd.md` (SHA-256 `360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd`) and persisted under §Lessons learned; final ACT completion is claimed only from this persistence. The STOP outcome, FLOW-01/02 unmet, FLOW-03 unverified, `N=1/r=1/n=1/3`, no accepted patch, no `N=2`, the tree identity and the stopped/closed/parent state are unchanged.

### Post-STOP boundary addendum

Pinned expert disposition from `ses_db54fb188ffep4jyPhZjOPFZs2`: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-1a60daeeaf78eea8cef0f5d36c04f409f073200c5010416db5eaa5a6c797c69e.md`, SHA-256 `1a60daeeaf78eea8cef0f5d36c04f409f073200c5010416db5eaa5a6c797c69e`. Pinned planner decision from `ses_db55150d8ffe8XXl2xR6MdAZUY`: `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-db83c33449b14b691803bdca7d44a2b7778f6fb5843c877d30727fb2abb92563.md`, SHA-256 `db83c33449b14b691803bdca7d44a2b7778f6fb5843c877d30727fb2abb92563`.

Planner decision: **(a) LOCAL STOP for BR-03** — no patch, no new cycle, no new step, no DO. The occurrence-flow cycle remains `incomplete/STOP` at `N=1/r=1/n=1/3`; CHECK verdict `461ac3b1…0491` and the acceptance criteria are unchanged.

Exact unresolved provenance gap: it is not established that the scalar substituted into the detached sort operand belongs to the particular projection occurrence at the rewrite, and that the composed in-query selector consumes that very occurrence rather than an equivalent outer value. The correlated `t7.Value` and the green composed case do not establish the scalar's source. The standalone post-materialization `row.Value` read is not an in-query consumer; the exact `[1,2]` remains binding.

The expert consultation satisfied the BR-03 escalation requirement but justified no fix and added no attempt. The one-candidate limit is exhausted; no new research step is justified on the same question after the stopped ownership/distinction cycles. The parent campaign remains blocked with no accepted baseline. This is not proof of infeasibility of the original task.

Unchanged: BR-03 has no retained fix; BR-01/02 retained fixes are separate; the tree is at the restored pre-N=2 identities (`QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`; clean build; `6/8`; not a valid product candidate); stopped ownership `cc9f6560…5575`, stopped distinction `a791145c…c436`, closed compat `c26c4e88…d9de` and parent campaign `fe707773…ab5908` are untouched/blocked.


## Lessons learned

`pending: retrospective not yet conducted` — retrospective packet prepared for a fresh checker under `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/`; raw retrospective report not yet returned. Closure blocker: ACT retrospective remains incomplete until the raw report is recorded; no fallback analysis by the driver or executor. (Historical state at the CHECK-directed STOP; retained as the step record.)

Resolved after the STOP: the exact original container retrospective from `ses_db5521fd4fferov5k0jj0dxhsV` is pinned at `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd.md`, SHA-256 `360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd`, and persisted verbatim below. The raw report was pending when the STOP was recorded; it is now persisted. The report is analysis only and does not change the STOP.

Exact original retrospective (verbatim):

````text
**ACT retrospective — `issue-20-querycommand-br03-occurrence-flow`**

1. **Planning — name the outcomes that must hold together.** PLAN required both named scenarios to pass on the same candidate and specified the exact standalone order. That made the single DO pass decisive: composed passed, but standalone returned `[2,3]` rather than `[1,2]`. The batch total of 7/8 could not obscure that distinction. Keep the paired outcomes, expected order and one-pass limit explicit in similarly bounded work. *(Pinned PLAN:20–30,36–38; `rv1/N1/do-result.md:28–37`.)*

2. **DO and independent CHECK — separate observed behavior from the proposed explanation.** The same-run SQL and assertion showed that paging selected the wrong rows before the window could reorder them. They did not show which projection occurrence the selector consumed. Likewise, the batch recorded seven passes but did not establish unchanged tests, public API or native semantics. CHECK preserved both distinctions where DO had claimed more. In future handoffs, state what each observation demonstrates and label the remaining mechanism or preservation claim as unverified. *(DO:21–26,35–50; pinned CHECK:7–15.)*

3. **STOP handoff — distinguish the terminal decision from completion of its record.** The status kept the candidate’s 7/8 separate from the restored diagnostic baseline’s 6/8, retained the `BR-03` history, and held counters at `N=1/r=1/n=1/3`. No patch or further pass followed. The bookkeeping ambiguity was `record: completed` alongside a pending raw retrospective. Record the STOP when decided, but reserve ACT completion for when the sole executor has appended the raw report. *(`.pdca/status/issue-20-querycommand-br03-occurrence-flow.md:7–15,52–72,84–88`.)*

**Limits:** This analysis uses the local phase records only. The restored runs corroborate rollback of the tested behavior, not byte-for-byte cleanliness of the checkout. No new verification was performed; no parent-cycle or parity conclusion follows.

**Retrospective analysis complete.** Raw report returned for executor persistence; the recorded `incomplete/STOP` is unchanged.
````

## Revision history

`none`

## Defect history

`BR-03` — new ordinary cycle `N=1/r=1/n=1/3`; four prior internal experiments preserved (broad skip, narrow transport, node binding, `BindDetachedScalarSort`); no reset; one candidate/one DO pass exhausted. CHECK: `BR03-FLOW-01`/`02` unmet, `BR03-FLOW-03` unverified; paging literals vs correlated window, `[2,3]`; ownership trace gap; ACT `incomplete/STOP`; no accepted fix, no `N=2`, no PLAN revision, no parity. Prior ownership STOP `cc9f6560…5575`, distinction STOP `a791145c…c436`, prior CHECK `84da7013…1d99`.

## Changed files

`.pdca/status/issue-20-querycommand-br03-occurrence-flow.md` — modified this ACT; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/report-4ae9345437468a295bb480e058fb385a3dd1d9fe424873f2c6f166a403a2c56f.md` — pinned PLAN; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/do-result.md` — DO report (`217f19a3…7d90`); `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-461ac3b1bcdc1aa32a5e203e061225cdf421df3305b8622b8c802b85a1b80491.md` — exact CHECK report; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd.md` — exact original retrospective (`360ab3e4…c6cd`); `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/candidate-diff.patch` and `candidate-*` copies/logs — rejected candidate evidence; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/final-restored-*` — restored baseline evidence; retrospective brief and packet under the same `N1/`; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-1a60daeeaf78eea8cef0f5d36c04f409f073200c5010416db5eaa5a6c797c69e.md` — pinned expert disposition; `.pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-db83c33449b14b691803bdca7d44a2b7778f6fb5843c877d30727fb2abb92563.md` — pinned planner decision; post-STOP boundary sources. No product source edit remains; no Git action.

## Git state

`status path: .pdca/status/issue-20-querycommand-br03-occurrence-flow.md — modified this cycle · untracked (durable on disk, not committed)`. Baseline `HEAD cc3ce88276c1b682f9baa709450a8fd407886e91` plus the restored pre-N=2 dirty file set; candidate reverted, no product delta; no Git add/stage/commit/push.

## Progress log

2026-12-06T09:03:11.877536+00:00 | PLAN | revision 1 | attempt 0 | N=1 ordinary cycle: PLAN pinned; creation counters n=0/3; DO not started | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/report-4ae9345437468a295bb480e058fb385a3dd1d9fe424873f2c6f166a403a2c56f.md
2026-12-06T09:06:33.956987+00:00 | DO | revision 1 | attempt 1 | N=1 ordinary cycle: DO started for the occurrence-flow product probe | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/
2026-12-06T09:24:39.375164+00:00 | DO | revision 1 | attempt 1 | N=1 product probe: incomplete/STOP; composed green, standalone [2,3]; candidate reverted; no fix/N=2; restored tree 6/8 | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/do-result.md
2026-12-06T09:26:59.401658+00:00 | CHECK | revision 1 | attempt 1 | N=1 product probe: not accepted; BR03-FLOW-01 unmet, FLOW-02 unmet, FLOW-03 unverified; 1/2; no N=2 | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-461ac3b1bcdc1aa32a5e203e061225cdf421df3305b8622b8c802b85a1b80491.md
2026-12-06T09:26:59.401812+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: CHECK-directed incomplete/STOP; candidate rejected, tree restored; prior records/parent untouched; retrospective packet prepared, raw pending | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-461ac3b1bcdc1aa32a5e203e061225cdf421df3305b8622b8c802b85a1b80491.md
2026-12-06T09:27:56.730197+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: exact container retrospective pinned and persisted under §Lessons learned; STOP and counters unchanged; completion recorded after persistence | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-360ab3e4833daaf9da03951d46fad1839c0b5a1d04df576d72211b4a3aebc6cd.md
2026-12-06T09:32:01.565916+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: post-STOP boundary addendum recorded; planner (a) LOCAL STOP; expert/planner pinned; no patch/new cycle/step/DO; counters unchanged | .pdca/issue-20-querycommand-br03-occurrence-flow/rv1/N1/report-db83c33449b14b691803bdca7d44a2b7778f6fb5843c877d30727fb2abb92563.md
