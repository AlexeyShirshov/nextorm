# Cycle status: issue-20-querycommand-br03-ownership / cycle 1

## Current state

- task: `issue-20-querycommand-br03-ownership` · form: `incremental` · specialized skill: `pdca-dotnet` (includes `pdca-coder`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3` (created at 0/3; DO completed; CHECK not accepted)
- scope: исследовательский инкремент по `BR03-OWN-01`/`BR03-OWN-02` на идентифицированном кандидате; только знание, без продуктового патча · status path: `.pdca/status/issue-20-querycommand-br03-ownership.md`
- goal: установить, можно ли в конкретном `RewriteProjectionSort` однозначно связать отвязанный операнд с проекцией-владельцем и её потреблением; исправление BR-03 — только после положительного CHECK
- phase: `ACT` · record: `completed` · outcome: `incomplete/STOP`
- retrospective: exact raw report persisted under §Lessons learned after the STOP; the earlier `record: completed` label was premature until this persistence.
- source: user instruction «разрешаю исследование и исправление» · context refs: closed task `issue-20-querycommand-br03-compat`, bridge-fixes history
- criteria: `BR03-OWN-01` and `BR03-OWN-02` — exact text, 2-of-2 threshold and non-evidence list in §PLAN record; source: `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-547f53309a131b593d488c2e1648993482290cd4476ab85df65087469404ae5e.md`
- evidence root: `.pdca/issue-20-querycommand-br03-ownership/rv1/`; first step under `N1/`
- baseline anchor: restored pre-N=2 identities `QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`; clean build; `6/8` with composed BR-03 and `StandaloneGroupJoinMaterializesScalarOperands` red with free `value : System.Int32` — starting observation, not accepted base
- defect history: key `BR-03` with four-approach history preserved (`.pdca/issue-20-querycommand-bridge-fixes/rv1/`, `.pdca/issue-20-querycommand-br03-compat/rv1/N2/`); not reset
- expert precondition: `d43f010b…8fe13` already satisfied
- excluded surfaces: EF, `ToNextOrmQueryable`, L20-C-0192, InMemory, linq2db; no Git
- safety gates: CRLF, CPM, `TreatWarningsAsErrors`; `MemAvailable ≥ 2621440 kB` before build-capable commands; SQLite/provider evidence bounded

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task. The parent campaign remains blocked without an accepted baseline; this local result is not full parity. New authorization: «разрешаю исследование и исправление».

## PLAN record

### r1

`{"path":".pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-547f53309a131b593d488c2e1648993482290cd4476ab85df65087469404ae5e.md","sha256":"547f53309a131b593d488c2e1648993482290cd4476ab85df65087469404ae5e"}`

#### Criteria (verbatim from pinned PLAN)

| ID | Принимаемый результат |
|---|---|
| `BR03-OWN-01` | Для отвязанного операнда определено **конкретное вхождение проекции-владельца**: установлена связь между проекцией, подстановкой операнда в конкретный ключ сортировки и свободной ссылкой в рассматриваемом `RewriteProjectionSort`. Для каждого пути различены владелец и контекст, где обнаружена ссылка. Если такой связи нет, её отсутствие должно быть доказано, а не выведено из того, что её не наблюдали. |
| `BR03-OWN-02` | Для **того же вхождения** установлено, потребляет ли его переведённый scalar selector внутри запроса, с однозначной привязкой к рассматриваемому переписыванию. Для standalone подтверждена отрицательная сторона: `row.Value` читается после материализации и не является таким потреблением. Различие только на входе в bridge не доказывает различия в точке переписывания. |

**Мера и порог.** Единица — одно из двух обязательств; знаменатель — **2**, область — только указанная пара на одном идентифицированном кандидате, при сопоставимых входах, конфигурации трансляции и исходной сортировке с лимитом. По каждому обязательству нужен установленный факт, доказанное отсутствие связи либо явное `не доказано`. Для допуска исправления нужны **2 из 2** в требуемом смысле: конкретный владелец и доказанное потребление его вхождения в composed, при доказанном отсутствии такого потребления в standalone. Этот порог следует из поручения и экспертного заключения `d43f010b…8fe13`. Имя или тип `value`, идентичность внутреннего `QueryCommand<GroupJoinScalar<…>>`, наличие внешнего `QueryCommand<int>`, командный маркер выше по цепочке и зелёный тест сами по себе не доказывают ни владения, ни потребления.

## Approval record

not applicable: autonomous mode; no separate approval gate. User instruction, verbatim: «разрешаю исследование и исправление».

## DO result

N=1 knowledge increment completed at `n=1/3`; no product change, no fix, no acceptance. `BR03-OWN-01` established: owner is the wrapper projection `value => new GroupJoinScalar<int> { Value = value }`, `Value` select item (`PropertyName="Value"`, `PropertyType=Int32`, `Expression` reference-identical to `projection.Parameters[0]`); `ProjectionSortRewriter` substitutes that occurrence for `row.Value` in the moved `exists` sort key; the same `value` parameter is the free reference inside the captured `EntityBuilder<int?>.Where(...)` predicate evaluated by `GetQueryCommand`. `BR03-OWN-02`: composed `Matches.Any(v => v >= x.Value)` consumes the projection occurrence in the translated `exists`; the standalone post-materialization `row.Value` read (`NativeQueryableCountTests.cs:1157-1160`) is proven not consumption. Caveat: the standalone `ranked` path (line 1177) is a same-shape positive consumption, so a whole-test "no consumption in standalone" reading is refuted; a compatible distinction at the rewrite point is not proven. Exact report: `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/do-result.md`, SHA-256 `fde5469f20cd318ff5afbeb96bb16cb74092a0d7304ac109af10f776dc574d7d`. Probe `owner3-composed.log` / `owner3-standalone.log`; restored pair `final-pair-composed.log` exit `2` (1 failed, free `value : Int32`, test line 71), `final-pair-standalone.log` exit `2` (1 failed, free `value : Int32`, test line 1177); `final-batch-8.log` total 8 / failed 2 / succeeded 6; `final-build-restored.log` exit `0`, 0 warnings/errors. Tree hashes `4536b993…`, `f0f7895c…`, `84e3be06…`; marker files `ab7826d7…`, `af73277d…`. CHECK dispatch ready: `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/check-7011acfe170d9f1e0020c9f778401a60e8f76f43d95451b4122c74f6c44384ca.md`, SHA-256 `7011acfe170d9f1e0020c9f778401a60e8f76f43d95451b4122c74f6c44384ca`. No criterion verdict is claimed.

## CHECK record

`not accepted` at `N=1/r=1/n=1/3`. Per criterion: `BR03-OWN-01` `met`; `BR03-OWN-02` `unverified`; 1 of 2 obligations met. Exact CHECK report from `ses_db58c4ff3ffeNGefk8U2o5MKaM`: `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-69b28798bc26dda9627838d1cd2f063445c0c1a483abb860c8884b5e52e23ad2.md`, SHA-256 `69b28798bc26dda9627838d1cd2f063445c0c1a483abb860c8884b5e52e23ad2`. Exact gap: the composed `Matches.Any` consumes its exact wrapper parameter in the translated `exists`, but the standalone `ranked` path at `NativeQueryableCountTests.cs:1177` also consumes its wrapper parameter in a comparable translated comparison; the whole-test “no translated consumption in standalone” claim is refuted; a compatible distinction at `RewriteProjectionSort` is not proven. Routing: → ACT `incomplete`/STOP without a patch; no contract defect for PLAN; the fix brief stays closed.

## ACT record

Completed: `incomplete/STOP` (CHECK-directed) at `N=1/r=1/n=1/3`; zero acceptance, no fix, no `N=2`. The N=1 knowledge increment established `BR03-OWN-01` (the owner chain and the substitution of the wrapper `Value` parameter into the moved sort key) and the composed `BR03-OWN-02` consumption, but `BR03-OWN-02` remains `unverified`: the standalone `ranked` path at `NativeQueryableCountTests.cs:1177` is a same-shape positive consumption, and no compatible distinction at `RewriteProjectionSort` is proven. The fix brief remains closed; no product edit, probe or Git action followed. The tree remains the restored pre-N=2 baseline (`QueryCommand.QueryPreparer.cs` `4536b993…`, `NextormQueryProvider.Reprojection.cs` `f0f7895c…`, `BridgeTranslationRegressionTests.cs` `84e3be06…`), build clean, batch `6/8` with composed BR-03 and `StandaloneGroupJoinMaterializesScalarOperands` red on free `value : System.Int32`; it is not a valid product candidate. Parent campaign `.pdca/status/issue-20-querycommand-parity.md` remains blocked and untouched; closed task `.pdca/status/issue-20-querycommand-br03-compat.md` is untouched. Retrospective packet prepared for a fresh checker; the raw retrospective report was not yet recorded at that point (closure blocker), and no fallback analysis is authorized.

Retrospective persistence and completion label: the CHECK-directed STOP was recorded immediately at `N=1/r=1/n=1/3`; at that moment the raw retrospective was pending, so the earlier `record: completed` label was premature (retrospective finding). The exact original report is now pinned at `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e.md` (SHA-256 `548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e`) and persisted under §Lessons learned; final ACT completion is claimed only from this persistence. The STOP outcome, `BR03-OWN-01` met / `BR03-OWN-02` unverified, `N=1/r=1/n=1/3`, no `N=2`, no fix, the tree identity and the parent/closed-task state are unchanged.

## Lessons learned

`pending: retrospective not yet conducted` — retrospective packet prepared for a fresh checker under `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/`; raw retrospective report not yet returned. Closure blocker: ACT retrospective remains incomplete until the raw report is recorded; no fallback analysis by the driver or executor. (Historical state at the CHECK-directed STOP; retained as the step record.)

Resolved after the STOP: the exact original container retrospective from `ses_db5899deeffe5QNC5tFu5C4VLm` is pinned at `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e.md`, SHA-256 `548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e`, and persisted verbatim below. The raw report was pending when the STOP was recorded; it is now persisted. The report is analysis only and does not change the STOP.

Exact original retrospective (verbatim):

````text
### ACT retrospective — `issue-20-querycommand-br03-ownership`

1. **Planning — keep investigation separate from permission to patch.** PLAN specified what had to be shown before a fix could start and what to do if one link remained unproven. That made the STOP decision clear after one knowledge attempt: identifying the owner did not authorize a patch, and unused attempts did not require another probe. *Evidence: pinned PLAN, lines 24–30; pinned CHECK, lines 8–10.*

2. **DO and CHECK — compare operations, not test names.** The paired traces followed the exact projection parameter through substitution. The useful distinction was within the standalone test: its post-materialization `row.Value` read never entered the rewrite, while its later `ranked` query did and showed the same translated consumption as composed. Next time, name the operation and observation point for each side of such a comparison. The client read supports a negative claim about that read only; the matching traces do not prove that no compatible distinction exists. *Evidence: `rv1/N1/do-result.md:125–163`; `rv1/N1/owner3-composed.log:4–6`; `rv1/N1/owner3-standalone.log:12–14`; pinned CHECK, lines 5–8.*

3. **STOP handoff and bookkeeping — distinguish recording the outcome from completing ACT.** The handoff preserved the restored file identities, clean build and unchanged 6/8 batch as baseline evidence, not as a fix. The status retained `N=1/r=1/n=1/3`, the four prior BR-03 approaches, no patch and no `N=2`. One label was premature: `record: completed` appeared while `Lessons learned` still said the raw retrospective was pending. Next time, record the STOP immediately but reserve “ACT completed” for persistence of the raw report. *Evidence: `rv1/N1/do-result.md:186–218`; `.pdca/status/issue-20-querycommand-br03-ownership.md:7–15,51–65,75–81`.*

**Limits:** This analysis uses only the existing local phase records. No new probe or product verification was performed; the compatible distinction remains unproven. The recorded `incomplete/STOP` is unchanged.

**Retrospective complete — raw report returned; executor persistence pending.**
````

## Revision history

`none`

## Defect history

`BR-03` — four approaches preserved (broad skip, narrow transport, node binding, command-level marker); fix count unchanged; no fifth fix attempted. New `N=1/r=1/n=1/3` knowledge increment identifies the owner and the in-query consumption at the wrapper `GroupJoinScalar<int>` rewrite; evidence `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/do-result.md`. CHECK: `BR03-OWN-01` met / `BR03-OWN-02` unverified; ACT `incomplete/STOP`; no `N=2`.

## Changed files

`.pdca/status/issue-20-querycommand-br03-ownership.md` — modified this ACT; `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-547f53309a131b593d488c2e1648993482290cd4476ab85df65087469404ae5e.md` — pinned PLAN; `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/do-result.md` — DO report (`fde5469f…d7d`); `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-69b28798bc26dda9627838d1cd2f063445c0c1a483abb860c8884b5e52e23ad2.md` — exact CHECK report; `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e.md` — exact original retrospective (`548fba…a7e`); `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/check-brief.md`, `check-7011acfe…md` — CHECK handoff; retrospective brief and packet under `.pdca/issue-20-querycommand-br03-ownership/rv1/N1/`; `{owner-*,owner2-*,owner3-*,build-own-debug*,final-*}.log` — probe and restored-tree evidence. Temporary instrumentation in `QueryCommand.QueryPreparer.cs` was removed and its hash is back to `4536b993…`; no product source edit remains.

## Git state

`status path: .pdca/status/issue-20-querycommand-br03-ownership.md — modified this cycle · untracked (durable on disk, not committed)`. Baseline `HEAD cc3ce88276c1b682f9baa709450a8fd407886e91` plus the restored pre-N=2 dirty file set; product files restored to the recorded identities; no product delta from this cycle; no Git add/stage/commit/push.

## Progress log

2026-12-06T08:03:55.651819+00:00 | PLAN | revision 1 | attempt 0 | N=1 local cycle: PLAN pinned; creation counters n=0/3; DO not started | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-547f53309a131b593d488c2e1648993482290cd4476ab85df65087469404ae5e.md
2026-12-06T08:04:26.867179+00:00 | DO | revision 1 | attempt 1 | N=1 knowledge increment: DO started for BR03-OWN-01/02 | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/
2026-12-06T08:22:52.193843+00:00 | DO | revision 1 | attempt 1 | N=1 knowledge increment: BR03-OWN-01/02 findings complete; restored pair re-run (composed exit 2, standalone exit 2, batch 6/8); no product change; ready for independent CHECK | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/do-result.md
2026-12-06T08:26:14.927857+00:00 | CHECK | revision 1 | attempt 1 | N=1 knowledge increment: not accepted; BR03-OWN-01 met, BR03-OWN-02 unverified, 1/2; fix brief closed | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-69b28798bc26dda9627838d1cd2f063445c0c1a483abb860c8884b5e52e23ad2.md
2026-12-06T08:26:14.927884+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: CHECK-directed incomplete/STOP; no patch, no N=2; parents untouched; retrospective packet prepared, raw report pending | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-69b28798bc26dda9627838d1cd2f063445c0c1a483abb860c8884b5e52e23ad2.md
2026-12-06T08:28:14.405072+00:00 | ACT | revision 1 | attempt 1 | N=1 local cycle: exact container retrospective pinned and persisted under §Lessons learned; STOP and counters unchanged; completion recorded after persistence | .pdca/issue-20-querycommand-br03-ownership/rv1/N1/report-548fba53415cda6361a44b7c54cd94724b1f0cba0e0a16c035421db342458a7e.md
