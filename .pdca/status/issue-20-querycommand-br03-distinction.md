# Cycle status: issue-20-querycommand-br03-distinction / cycle 1

## Current state

- task: `issue-20-querycommand-br03-distinction` · form: `incremental` · specialized skill: `pdca-dotnet` (includes `pdca-coder`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3` (created at 0/3; DO completed; CHECK not accepted)
- scope: planner's `N=1` knowledge step (`BR03-DIST-01`/`BR03-DIST-02`; no product patch) · status path: `.pdca/status/issue-20-querycommand-br03-distinction.md`
- goal: проверяемое заключение о наличии либо отсутствии пригодного различия в разрешённой области BR-03. Положительное заключение открывает только возможность совместимого исправления BR-03; оно не является ни исправлением, ни выполнением исходной задачи
- phase: `ACT` · record: `completed` · outcome: `incomplete/STOP`
- retrospective: exact raw report persisted under §Lessons learned after the STOP; the earlier `record: completed` label was premature until this persistence.
- source: user instruction «разрешаю отдельный шаг, продолжай работу над задачей» · context refs: stopped ownership `.pdca/status/issue-20-querycommand-br03-ownership.md` SHA-256 `cc9f6560…5575` (`incomplete/STOP`, `N=1/r=1/n=1/3`; not reopened), closed compat `.pdca/status/issue-20-querycommand-br03-compat.md` SHA-256 `c26c4e88…d9de` (not reopened), parent campaign `.pdca/status/issue-20-querycommand-parity.md` SHA-256 `fe707773…ab5908` (blocked, untouched)
- criteria: `BR03-DIST-01` and `BR03-DIST-02` — exact text, three-case comparison, positive/refuted/not-established outcomes, non-evidence list and probe bound in §PLAN record; source: `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-5d3df64ae02799a9025534e1382e03eeaa8de17aa70349a7232bfe355333ccaf.md`
- evidence root: `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/`
- baseline anchor: restored pre-N=2 identities `QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`; clean build; `6/8` with composed BR-03 and `StandaloneGroupJoinMaterializesScalarOperands` red with free `value : System.Int32` — starting observation, not accepted base
- defect history: key `BR-03`; four-approach history preserved (`.pdca/issue-20-querycommand-bridge-fixes/rv1/`, `.pdca/issue-20-querycommand-br03-compat/rv1/N2/`); not reset; no fourth pass beyond `3/3`
- expert preconditions: `a7f20c2f…bd00` and `d43f010b…8fe13` already satisfied
- excluded surfaces: EF, `ToNextOrmQueryable`, `L20-C-0192`, `InMemory`, `linq2db`; no Git
- safety gates: CRLF, CPM, `TreatWarningsAsErrors`; `MemAvailable ≥ 2621440 kB` immediately before every build-capable command; SQLite/provider evidence bounded to the original scope

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task. Separate authorization: «разрешаю отдельный шаг, продолжай работу над задачей». The parent campaign remains blocked without an accepted baseline; this local cycle is not full parity.

## PLAN record

### r1

`{"path":".pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-5d3df64ae02799a9025534e1382e03eeaa8de17aa70349a7232bfe355333ccaf.md","sha256":"5d3df64ae02799a9025534e1382e03eeaa8de17aa70349a7232bfe355333ccaf"}`

#### Criteria (verbatim from pinned PLAN)

**Переданное требование к любому продуктовому результату, дословно:** “Preserve: backward compatibility, BR-01/02 green, standalone exact [1,2], original two-key ordering before Take(2), existing tests/expectations, public API/native semantics; no weakened/deleted/skipped tests.”

**Производные критерии `N=1`:**

- **`BR03-DIST-01` — сопоставимое текущее состояние.** Различены три случая: composed с потреблением операнда в переведённом `Matches.Any(v => v >= x.Value)`; standalone `ranked`, который тоже доходит до сопоставимого rewrite и потребляет собственное вхождение; чтение `row.Value` после материализации, которое само не является переведённым потреблением. Отсутствие перевода у последнего чтения нельзя переносить на `ranked`.
- **`BR03-DIST-02` — определённый ответ о пригодности.** Допустим один из двух исходов:
  - **Доказано:** признак доступен в `RewriteProjectionSort` или семантически прослеживается до него из более ранней точки независимо от клона команды. Он связывает именно вхождение скалярной проекции, подставленное в перенесённый ключ сортировки и оставшееся непривязанным, с фактическим потреблением **этого же** вхождения переведённым селектором. Признак выделяет composed, не меняя применимость исходного rewrite для `ranked` и не включая чтение после материализации в перевод. Это доказывает границу применимости, а не прохождение `[1,2]` на красной базе.
  - **Опровергнуто в разрешённой области:** установлено, почему допустимая информация о подстановке и связывании параметров, владении узлом, потреблении вхождения и контексте перевода не позволяет донести до rewrite признак, удовлетворяющий этому разграничению. Совпавшие трассы, неудача отдельного маркера или исчерпание пробы такого вывода не дают. Если граница опровержения не обоснована, итог — **не установлено**, а не «различия нет».

Имя/тип `value`, идентичность внутренней команды, наличие внешнего `QueryCommand<int>`, маркер только выше по цепочке и зелёный тест сами по себе не доказывают различие.

**Мера и граница пробы:** единица сравнения — семантический случай, знаменатель — три указанных случая на одном идентифицированном состоянии продукта при сопоставимых условиях запроса и перевода. Порог положительного исхода задан самой задачей: один целевой случай выделен, ни один из двух нецелевых не захвачен; чтение после материализации — контроль неприменимости, не третий вызов rewrite. Проба одна, ограничена происхождением и потреблением этих вхождений до границы rewrite и не требует аудита всей цепочки QueryCommand. Способ получения и независимой проверки доказательств выбирают DO и CHECK.

## Approval record

not applicable: autonomous mode; no separate approval gate. User instruction, verbatim: «разрешаю отдельный шаг, продолжай работу над задачей».

## DO result

N=1 knowledge step completed at `n=1/3`; no product patch, no fix, no acceptance. `BR03-DIST-01` established on the three cases. `BR03-DIST-02` DO finding **PROVEN**: at `RewriteProjectionSort`, count the translated sort selectors of the command that consume the same wrapper `Value` projection occurrence (the wrapper `Value` member mapped to the projection's `Value` select item; the probe's same `row` parameter hash is evidence, not a clone marker). Composed has 1; standalone `ranked` has 2 (the `Any` `exists` and the following translated `Count`, both on the same `row` parameter); the post-materialization read is outside `cmd._sorting` and not translated. Raw sort counts 2 vs 3 are not the sign; the extra source-scalar `Int32` sorts are excluded by reference identity, not by name/type. The sign is available at the rewrite, independent of command clone, selects composed, leaves the original rewrite applicable to `ranked`, and excludes the post-materialization read. It proves the applicability boundary only; the pair remains red and no `[1,2]` is claimed. Exact report: `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/do-result.md`, SHA-256 `0f154e82ea58949a4244c0c1e5388b10705237871a1a4c2a5880025bd9a14376`. Probe: `dist2-composed.log`, `dist2-standalone.log`; restored: `final-dist-build-restored.log` exit `0`, `final-dist-pair-composed.log` exit `2` (free `value`, line 71), `final-dist-pair-standalone.log` exit `2` (free `value`, line 1177), `final-dist-batch-8.log` total 8 / failed 2 / succeeded 6. Tree hashes: `4536b993…`, `f0f7895c…`, `84e3be06…`; marker files `ab7826d7…`, `af73277d…`. No criterion verdict is claimed.

## CHECK record

`not accepted` at `N=1/r=1/n=1/3`. Per criterion: `BR03-DIST-01` `met`; `BR03-DIST-02` `unverified` — **NOT ESTABLISHED**; 1 of 2 criteria met. Exact CHECK report from `ses_db56e795dffeUdTkgs0i4dCnBZ`: `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-84da7013e7ff5150e2c10d10d9adebc229902ec44368d1f7e388ac527b471d99.md`, SHA-256 `84da7013e7ff5150e2c10d10d9adebc229902ec44368d1f7e388ac527b471d99`. Exact gap: the 1-vs-2 sort-selector count is entirely the ranked sibling `Count` key; it does not show why the scalar substituted into the first key needs different binding treatment, and no clone-independent semantic distinction or boundary refuting all permissible distinctions is established. Routing: → ACT `incomplete`/STOP; the N=2 fix brief threshold is not met; no PLAN defect; no further probe on an unchanged basis.

## ACT record

Completed: `incomplete/STOP` (CHECK-directed) at `N=1/r=1/n=1/3`; N=1 not accepted; zero acceptance, no fix, no `N=2`; the fix brief remains closed. The DO `PROVEN` finding was not accepted: the 1-vs-2 consumer-count difference is explained by the ranked sibling `Count` key, not by an ownership distinction, and no clone-independent semantic distinction at `RewriteProjectionSort` was established. The tree remains the restored pre-N=2 baseline (`QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`), clean build, `6/8` with composed BR-03 and `StandaloneGroupJoinMaterializesScalarOperands` red on free `value : System.Int32`; it is not a valid product candidate. Stopped ownership `.pdca/status/issue-20-querycommand-br03-ownership.md` (`cc9f6560…5575`), closed compat `.pdca/status/issue-20-querycommand-br03-compat.md` (`c26c4e88…d9de`) and parent campaign `.pdca/status/issue-20-querycommand-parity.md` (`fe707773…ab5908`) remain untouched; the campaign remains blocked. Retrospective packet prepared for a fresh checker; the raw retrospective report was not yet recorded at that point (closure blocker), and no fallback analysis is authorized.

Retrospective persistence and completion label: the CHECK-directed STOP was recorded immediately at `N=1/r=1/n=1/3`; at that moment the raw retrospective was pending, so the earlier `record: completed` label was premature (retrospective finding). The exact original report is now pinned at `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a.md` (SHA-256 `9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a`) and persisted under §Lessons learned; final ACT completion is claimed only from this persistence. The STOP outcome, `BR03-DIST-01` met / `BR03-DIST-02` unverified, `N=1/r=1/n=1/3`, no `N=2`, no fix, the tree identity and the stopped/closed/parent state are unchanged.

## Lessons learned

`pending: retrospective not yet conducted` — retrospective packet prepared for a fresh checker under `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/`; raw retrospective report not yet returned. Closure blocker: ACT retrospective remains incomplete until the raw report is recorded; no fallback analysis by the driver or executor. (Historical state at the CHECK-directed STOP; retained as the step record.)

Resolved after the STOP: the exact original container retrospective from `ses_db56cf3a6ffehsV2KwOT0FwaIO` is pinned at `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a.md`, SHA-256 `9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a`, and persisted verbatim below. The raw report was pending when the STOP was recorded; it is now persisted. The report is analysis only and does not change the STOP.

Exact original retrospective (verbatim):

````text
### ACT retrospective — `issue-20-querycommand-br03-distinction`

1. **Planning and STOP discipline.** PLAN separated two questions: can the probe distinguish the three cases, and does that comparison justify different treatment of the first sort key? It also specified what to do if only the first question was answered. That made the partial result useful without authorizing a patch: the cycle stopped after one probe at `N=1/r=1/n=1/3`, not because attempts were exhausted. Keep that distinction explicit in future knowledge steps. **Evidence:** pinned PLAN, lines 22–29, 35–38; pinned CHECK, lines 5–12.

2. **Evidence and independent review.** DO observed one translated selector reading `Value` in composed and two in `ranked`. CHECK identified exactly what the extra count measured: the sibling `Count` key. It did not explain why the scalar in the **first** `Any` key needed different binding. In future DO reports, state the observation separately from the proposed explanation; if the evidence identifies only a sibling difference, leave the binding claim open. This probe neither established nor ruled out another distinction. **Evidence:** `do-result.md:74–89`; `dist2-composed.log:4–7`; `dist2-standalone.log:16–20`; pinned CHECK, lines 6–8.

3. **STOP handoff and bookkeeping.** The handoff retained the `BR-03` history, unchanged fix count, restored baseline, and closed `N=2` brief. One field was premature: the status said `record: completed` while `## Lessons learned` still explicitly awaited the raw retrospective. Record the STOP outcome when known, but reserve the ACT completion marker for when the executor has persisted the report. **Evidence:** `.pdca/status/issue-20-querycommand-br03-distinction.md:7–15,57–71,83–87`.

**Limits:** This analysis uses the existing local phase records only. The restoration evidence covers the named files, not a whole-tree audit. No probe was rerun, no file was edited, and no product or parity conclusion is drawn.

**Retrospective complete — raw report returned for executor persistence.**
````

## Revision history

`none`

## Defect history

`BR-03` — new local cycle `N=1/r=1/n=1/3`; four approaches preserved (broad skip, narrow transport, node binding, command-level marker); fix count unchanged; no `N=2` and no product patch. CHECK: `BR03-DIST-01` met / `BR03-DIST-02` unverified (not established); the DO occurrence-consumer count was not accepted as an ownership distinction; ACT `incomplete/STOP`; evidence `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/`; prior ownership STOP `cc9f6560…5575`.

## Changed files

`.pdca/status/issue-20-querycommand-br03-distinction.md` — modified this ACT; `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-5d3df64ae02799a9025534e1382e03eeaa8de17aa70349a7232bfe355333ccaf.md` — pinned PLAN; `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/do-result.md` — DO report (`0f154e82…4376`); `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-84da7013e7ff5150e2c10d10d9adebc229902ec44368d1f7e388ac527b471d99.md` — exact CHECK report; `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a.md` — exact original retrospective (`9781155c…684a`); `.pdca/issue-20-querycommand-br03-distinction/rv1/N1/{dist2-*,final-dist-*,build-dist-probe-2}.log` — probe and restored-tree evidence; retrospective brief and packet under the same `N1/`. Temporary instrumentation in `QueryCommand.QueryPreparer.cs` was removed and its hash is back to `4536b993…`; no product source edit remains.

## Git state

`status path: .pdca/status/issue-20-querycommand-br03-distinction.md — created this cycle · untracked (durable on disk, not committed)`. Baseline `HEAD cc3ce88276c1b682f9baa709450a8fd407886e91` plus the restored pre-N=2 dirty file set; no product delta; no Git add/stage/commit/push.

## Progress log

2026-12-06T08:41:20.734807+00:00 | PLAN | revision 1 | attempt 0 | N=1 local cycle: PLAN pinned; creation counters n=0/3; DO not started | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-5d3df64ae02799a9025534e1382e03eeaa8de17aa70349a7232bfe355333ccaf.md
2026-12-06T08:43:34.658623+00:00 | DO | revision 1 | attempt 1 | N=1 knowledge step: DO started for BR03-DIST-01/02 | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/
2026-12-06T08:54:51.646004+00:00 | DO | revision 1 | attempt 1 | N=1 knowledge step: BR03-DIST-01 established; BR03-DIST-02 DO finding PROVEN (occurrence-consumer count 1 composed vs 2 ranked); no product change; ready for independent CHECK | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/do-result.md
2026-12-06T08:57:35.533854+00:00 | CHECK | revision 1 | attempt 1 | N=1 knowledge step: not accepted; BR03-DIST-01 met, BR03-DIST-02 unverified/not established; 1/2; N=2 fix brief closed | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-84da7013e7ff5150e2c10d10d9adebc229902ec44368d1f7e388ac527b471d99.md
2026-12-06T08:57:35.533922+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: CHECK-directed incomplete/STOP; no fix/N=2; tree restored; parents untouched; retrospective packet prepared, raw report pending | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-84da7013e7ff5150e2c10d10d9adebc229902ec44368d1f7e388ac527b471d99.md
2026-12-06T08:58:49.890446+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: exact container retrospective pinned and persisted under §Lessons learned; STOP and counters unchanged; completion recorded after persistence | .pdca/issue-20-querycommand-br03-distinction/rv1/N1/report-9781155cce9674aff5694563f22b47abf867ae6b17448a0a51f3330cfe50684a.md
