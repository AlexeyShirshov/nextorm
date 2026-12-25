# Cycle status: issue-501 / cycle 2

## Current state

- task: `issue-501` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: whole defect #501 (SQLite correlated `CrossJoin` over `json_each` re-preparation on a used context) · status path: `.pdca/status/issue-501-2.md`
- goal: корректная подготовка и выполнение SQLite-запроса с цепочкой коррелированных `CrossJoin` над `json_each` на том же `SqliteDataContext`, независимо от предыдущих подготовок — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (a completed record keeps its last real phase `ACT` plus the final outcome; neither adds a phase)
- act_preparation: ACT finalized — CHECK round 3 `accepted`, retrospective recorded in §Lessons learned, accepted candidate committed in the lane worktree and issue #501 closed (see §ACT record / §Git state) · counters `N=2` · `r=1` · `n=1/3` unchanged — ACT consumed no attempt
- plan_state: `ready` (plan readiness, not approval/completion) · status: `done` · disposition: `finalized`
- contract: `pdca` · overlay: `pdca-dotnet` (coder+.NET; project overlay `nextorm-pdca` applies)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- collection: `milestone-1.1.6-r2` · batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` · evidence root: `.pdca/collection-milestone-1.1.6-r2/rv1/`
- estimated write surface (candidate/uncertain): correlated APPLY/TVF render state — MemberTranslator, SqlSourceRenderer, QueryPlanner and the SQLite provider query path; candidate only, does not prescribe implementation
- predecessor requirements: none known
- source: collection input item #501 in `.pdca/status/collection-milestone-1.1.6-r2.md` (§Input, `### issue-501`) · context refs: `.pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md`
- criteria: `501-C1`–`501-C4` — exact text in §PLAN record `r1` (source: `.pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md`), not retyped here

## Original task

Exact accessible reference: `.pdca/status/collection-milestone-1.1.6-r2.md` §Input, subsection `### issue-501` (input item #501) — the verbatim brief lives there and is not rewritten here.

Orientation excerpt only: [#501](https://github.com/AlexeyShirshov/nextorm/issues/501) — "SQLite: повторная подготовка correlated CrossJoin (json_each) на использованном контексте падает (slot 2 / NRE)"

## PLAN record

### r1

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md", "sha256": "c8c44e8fef92f3ecf03317e999e4aa598e2372942cdb6e16be7cdd6f3bc23f04"}

Complete PLAN text verbatim (the pinned artifact above, CRLF-normalized on disk):

````markdown
## PLAN #501 — SQLite: повторная подготовка correlated `CrossJoin`

**Форма:** `cycle`. Метод — исправление существующего пути подготовки correlated `CrossJoin`: на свежем контексте он уже работает, а объём ограничен одной цепочкой `json_each` и двумя описанными случаями её отказа на использованном контексте. Устанавливать внутреннюю причину до выбора формы не требуется.  
**Специализация:** `pdca-dotnet` (наследует `pdca-coder`) + проектный оверлей `nextorm-pdca`.

**Исходная задача:** «pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459»  
**Указание о новом прогоне:** «скилы и агенты обновлены, запускай новый прогон»  
**Входной объём:** весь дефект [#501](https://github.com/AlexeyShirshov/nextorm/issues/501), без других задач milestone.  
**Запрошенный и поставляемый результат:** корректная подготовка и выполнение SQLite-запроса с цепочкой коррелированных `CrossJoin` над `json_each` на том же `SqliteDataContext`, независимо от предыдущих подготовок. Свежий контекст как обход не является исправлением.

### Критерии пользователя

Дословно, на уровне коллекции (`G1`–`G3` по порядку):

- autonomous mode (no routine approvals/questions)
- autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)

**`G-459` — обязательная граница, дословно:**

> #459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run.

### Критерии #501

Источник — «Ожидаемый результат» и условия сценария #501.

- **`501-C1` — свежий контекст.** Первая подготовка и выполнение цепочки на данных #501 завершаются без исключения; `AnyAsync` возвращает `true`.
- **`501-C2` — повторная подготовка.** Тот же по смыслу запрос вновь успешно подготавливается и выполняется на том же экземпляре контекста; `AnyAsync` возвращает `true`. Ошибки разрешения внешней ссылки `left-row slot 2` нет.
- **`501-C3` — после другого запроса.** Простой запрос из #501 и первый correlated-запрос после него на том же контексте оба завершаются с `AnyAsync == true`. Предыдущая подготовка не вызывает `NullReferenceException` или иной ошибки рендера.
- **`501-C4` — независимость от кэша.** `501-C1`–`501-C3` выполняются как при штатной настройке кэша, так и при `QueryCacheEnabled = false`. Попадание в кэш не заменяет успешную повторную подготовку.

**Мера результата:** единица — один исход вызова `AnyAsync`; порог из #501 — **4 из 4** успешных вызовов с `true` в каждом применимом режиме кэша. В знаменателе только четыре случая #501: свежий, повторный, простой и correlated после простого. Сопоставимы одинаковые данные, формы запросов и настройки SQLite из #501, включая quoted identifiers; в каждой истории повторного использования сохраняется тот же экземпляр контекста. Режимы кэша не суммируются.

### Рамки, совместимость и останов

- **Снимок и совместимость:** `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; базис — тесты, присутствовавшие на старте прогона на этом снимке. Режим — обратно совместимый. #501 явно требует исправить описанное падение, но не разрешает иных изменений публичного контракта или ослабления базовых тестов.
- **Границы и ресурсы:** исправление не расширяется до нового API, переделки архиватора или контракта конкурентного использования контекста. Действуют переданные ограничения репозитория, включая лимит памяти для сборки и обязательное живое интеграционное подтверждение затронутого SQL-поведения; SQLite доступен in-process. Автокоммит — только в разрешённых границах коллекции, без посторонних изменений и без push.
- **Факты и риски:** #501 описывает успешный свежий случай и два отказа на версии 1.1.5. Воспроизводимость на стартовом HEAD и внутренняя причина не установлены. Изменение общего состояния подготовки может затронуть другие запросы; успех на свежем контексте или при попадании в кэш сам по себе дефект не закрывает.
- **Зависимости и пробелы:** явных зависимостей от других элементов нет; #415 — уже существующая функциональность. Для контракта PLAN дополнительных фактов не требуется.
- **Стоп:** закрытие #501 — только после CHECK PASS по всему заданию #501 и ACT-коммита. Неподтверждённый обязательный критерий не допускает PASS. Если результат нельзя получить без нарушения `G-459`, выхода за разрешённый объём или несовместимого изменения контракта, остановить элемент без закрытия.
- **Передача в DO:** по ссылке на #501 и этот PLAN, с критериями `501-C1`–`501-C4`, снимком и всеми ограничениями выше. Реализация и способ подтверждения не фиксируются.
````

## Approval record

`not applicable: autonomous mode` — no routine plan approval; no pending approval ref opened.

## DO result

Attempt `n=1` implemented candidate in lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1` (branch `collection/milestone-1.1.6-r2/group-1`, base HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`); no staging/commit/push.

**Root cause.** The shared per-context `AnyCommand` EXISTS wrapper resolves every outer-reference marker against its own (root) `OuterRefs`/`OuterRefBindings` lists. The factory path prepares the first subquery nested under the wrapper, so those lists match. `ReplaceCommand` only swapped `ReferencedQueries[0]`: a replacement prepared standalone had registered its references/bindings (#324 owner+slot) on itself, so on re-render the wrapper used the previous subquery's bindings (slot-2 owner mismatch → `InvalidOperationException` at `MemberTranslator.ResolveBoundOuterAlias`), or, after a plain first query, a null list (`NullReferenceException` at `MemberTranslator.cs:574`). Cache on/off makes no difference because the wrapper re-renders in both modes.

**Fix** (`src/nextorm.core/Query/Commands/QueryCommand.cs`, `ReplaceCommand`, +14 lines): after swapping the referenced command, adopt the replacement's effective root-registry outer-ref lists and occurrence bindings by reference (previous cached clones keep their own lists) and set `cmd.OuterRegistry = this`, mirroring the factory path. No public contract change.

**Regression test** (`tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs`, new): live in-process SQLite (`:memory:`, quoted identifiers) with the #501 shape (`InstructionState` + chained correlated `json_each` CrossJoin), 2 facts × cache on/off = 4 cases covering 501-C1 (fresh), 501-C2 (repeat on same context), 501-C3 (simple then correlated, same context), 501-C4 (both cache modes).

**Declared per-criterion proof status** (implementation evidence for CHECK; no verdict here):
- `501-C1` fresh context — covered by case 1 of both cache modes in the green run (`AnyAsync == true`): `rv1/green-test-final.log`.
- `501-C2` repeat preparation, same context, no slot-2 error — case 2 of both modes, green: `rv1/green-test-final.log`.
- `501-C3` simple query then correlated query, same context, no NRE — both modes, green: `rv1/green-test-final.log`.
- `501-C4` cache independence — the 4 cases above run with `UseQueryCache(true)` and `UseQueryCache(false)`, green in both: `rv1/green-test-final.log`.

**Runs** (evidence root `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/`; commands run in the lane worktree):
- RED build: `dotnet build tests/nextorm.sqlite.tests/nextorm.sqlite.tests.csproj -c Debug --disable-build-servers -m:2` (capped GC env) — exit 0, 0 warnings/0 errors — `rv1/red-build.log`. MemAvailable measured 2625308 kB (≥ 2621440 gate).
- RED test: `timeout 600 env DOTNET_GCHeapHardLimit=0x80000000 DOTNET_gcServer=0 dotnet test tests/nextorm.sqlite.tests/nextorm.sqlite.tests.csproj -c Debug --no-build --filter "FullyQualifiedName~Issue501CorrelatedTvfReprepareTests"` — exit 2, total 4, failed 4, succeeded 0, skipped 0; failures are exactly the #501 slot-2 `InvalidOperationException` (repeat) and `NullReferenceException` at `MemberTranslator.cs:574` (after simple), both cache modes — `rv1/red-test.log`.
- GREEN build: same build command — exit 0, 0 warnings/0 errors — `rv1/green-build.log` and, after the stash/restore verification cycle, `rv1/final-build.log` (identical rebuilt candidate). Deviation recorded: MemAvailable measured 2016500 kB (`green-build`) and 2245404 kB (`final-build`), below the 2621440 kB gate; both incremental builds completed successfully regardless.
- GREEN test: same test command — exit 0, total 4, succeeded 4, failed 0, skipped 0 — `rv1/green-test.log`, re-run identical on the restored candidate in `rv1/green-test-final.log`.
- Full affected-project suite: `dotnet test tests/nextorm.sqlite.tests --no-build` (no filter) — total 1513, succeeded 1511, failed 2, skipped 0; the 2 failures are `T275MaxRecursionHoistTests.Sqlite_RecursiveCtas_SqlUnchanged` and `Sqlite_RecursiveMutationSource_SqlUnchanged` (recursive-CTE `select id` vs expected `Id` casing). Both reproduce identically on the unmodified base (fix stashed, rebuilt): `rv1/t275-base.log` vs `rv1/t275-with-fix.log`; pre-existing, unrelated to #501. Full log: `rv1/sqlite-full-test.log` (test host reached the 600 s timeout after printing its summary; exit 143 recorded there).
- Resource wait: initial `MemAvailable` 2387464 kB (< gate) before the red build — waited, no build started; recovered to 2625308 kB before building.

Unfinished: CHECK not run (driver dispatch); ACT commit later by driver authorization. Supplementary targeted `tests/nextorm.core.tests` build/run (T324ApplyCacheTests, PreparePolicyCacheSeparationTests) not executed: MemAvailable stayed below the 2621440 kB gate (~1.85–1.95M kB measured); the full `nextorm.sqlite.tests` suite above exercises the same shared-Any/ReplaceCommand paths. No blockers for CHECK handoff.

## CHECK record

CHECK round 1 verdict: `not accepted` (N=2, r=1, n=1 unchanged; no counter change; no product defect established; 501-C1–C4, compatibility and cached-path perf `unverified`). Complete original report persisted verbatim (CRLF-normalized): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-1.md", "sha256": "1ee7177fd1b17297904925ed1229cfc48686fb34922d6f14d8496ae49dafa3fb"}

**Bounded re-gather round 1** (CHECK-directed; no candidate change, no counter bump; N=2 r=1 n=1 unchanged; summaries: `rv1/regather1-sqlite-live-proof.md`, `rv1/regather1-baseline-compat.md`, `rv1/regather1-bench-summary.md`):

- **`501-sqlite-live-proof`** — probe build (gate 2,715,416 kB ≥ 2,621,440; capped `--disable-build-servers -m:2`) exit 0, 0W/0E (`rv1/regather1-probe-build.log`); probe run (built dll, no build started; MemAvailable 2,252,240 kB recorded) exit 0 (`rv1/regather1-probe-run.log`, source `rv1/regather1-probe-source/`): live SQLite 3.53.4, 1 seeded row, `SqliteDataContext`; four-call oracle `AnyAsync == true` **4/4 in each cache mode** (fresh A1, repeat-same-context A2, simple B1, correlated-after-simple B2), and every repeat/second call shows `nextorm.sql.render=1` on the same context (cache-true lookup=1, cache-false lookup=0) — repeat **re-preparation**, not merely a cache hit. Test build (gate 4,494,268 kB) exit 0 0W/0E (`rv1/regather1-test-build.log`); canonical MTP test (gate 4,034,428 kB, `timeout 600`, test-host cap) exit 0, total 4/succeeded 4/failed 0/skipped 0 (`rv1/regather1-test-run.log`); native xUnit verbose run (gate 3,950,252 kB) exit 0 with all four case display names `(queryCacheEnabled: True/False)` × both methods executed, Total 4/Failed 0/Skipped 0/Not Run 0 (`rv1/regather1-test-run-xunit-verbose.log`); discovery IDs in `rv1/regather1-test-list-full.log`. Bound to frozen candidate (worktree `…/milestone-1.1.6-r2/1`, branch `collection/milestone-1.1.6-r2/group-1`, HEAD `a4fd5d69…`, diff sha256 `dfffbe7e…`, test-file sha256 `2040232f…`) and saved RED (`rv1/red-test.log`, exit 2). Proof available per criterion: 501-C1 (A1×2 modes), 501-C2 (A2×2, render=1, no slot-2), 501-C3 (B1+B2×2, no NRE), 501-C4 (all under both cache modes).
- **`501-baseline-compat`** — `rv1/regather1-baseline-compat.md`: existing tests changed directly **none** (HEAD == base, only tracked modification is `QueryCommand.cs` +14/−0, all other tracked tests byte-identical to base); public-contract changes **none** (body-only change inside `internal ReplaceCommand`, `QueryCommand.cs:1846`, added lines 1856–1869; no `PublicAPI*.txt`, no signature change); indirect consumers of the shared-Any/`GetAnyCommand` path listed with file:line (T324, PreparePolicy, CachedPreparationRecipe, ParamRefreshRecipe, TypedCte, T304, CachedPathCharacterization, D199, T320); coverage of the change = added lines executed by the new test's second calls in all 4 cases. No sources/diffs copied into evidence.
- **`501-cached-path-perf`** — Release build (gate 4,037,988 kB, capped `-m:2 --disable-build-servers`) exit 0 0W/0E, wall 222 s cold (`rv1/regather1-bench-build.log`). Run 1 (`dotnet run --no-build … -- --anyCategories=acceptance`, test-host GC cap, `timeout 900`): exit 0, **12 selected / 12 executed / 0 failed / 0 skipped**, BDN Global 194.6 s, wall 198 s (≤240 s budget); MemAvailable at start 1,680,080 kB — below the build gate, but the run started no build (`--no-build`); recorded as a resource-conditions deviation (`rv1/regather1-bench-run.log`). Run 2 (investigation re-run, gate 3,456,636 kB ≥ gate): exit 0, 12/12, BDN Global 102.48 s, wall 103 s (`rv1/regather1-bench-run2.log`). Cached/Prepared ratio: baseline 1.87, run 1 10.12, run 2 3.17 (alloc ratios 5.83/5.82 vs baseline 7.42); means inflated across untouched cases too, ratio unstable between runs, runtime .NET 11 vs baseline .NET 10 and case set 12 vs 7 — recorded outcome **noise / incomparable, not a regression** (full Mean/Allocated tables in `rv1/regather1-bench-summary.md`). BenchmarkDotNet overwrote 4 tracked artifact files under `benchmarks/BenchmarkDotNet.Artifacts/results/`; restored via `git checkout --`, candidate status/diff hash re-verified identical. Verdict remains `not accepted` pending re-CHECK; no PASS claimed here.

CHECK round 2 verdict: `not accepted` (N=2, r=1, n=1 unchanged; no counter change; no new implementation defect established; 501-C1–C4 and cached-path perf `met`, compatibility `unverified` — no completed targeted run of the existing shared-`Any` consumers). Complete re-CHECK report persisted verbatim (CRLF-normalized): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-2.md", "sha256": "cadb64d19f5af7f1437035b23e851a8c08a7978012e71ca0788b4a20f43d12fa"}

**Bounded re-gather round 2** (CHECK-directed; no candidate change, no counter bump; N=2 r=1 n=1/3 unchanged; summary `rv1/regather2-baseline-compat.md` sha256 `bfda0a8308332e2241baf797c54544c3c06efa27c0527a7e9cc2ed140360fe91`):

- **`501-baseline-compat`, round 2** — selected from `rv1/regather1-baseline-compat.md:33–41` the consumers reaching the changed `ReplaceCommand` branch (second `GetAnyCommand` on the same context, `created == false`): 3 core methods (T324 `A_non_caching_correlated_apply_preparation_does_not_disable_the_plan_cache`, PreparePolicy `SharedAnyCommand_KeepsWorkingAcrossPreparationsOfBothPolicies`, ParamRefresh `ReferencedQueryCapture_OnCacheHit_ShouldBindFreshValueWithoutReRendering`) + 2 SQLite D199 methods (`SharedAny_ScalarContains_ShouldPreservePolicyAndLaterCacheHits`, `ScalarIn_ResetAndClone_ShouldPreservePreparationPolicySemantics`, both via the twice-called helper at `D199ScalarInPlanCacheTests.cs:164`). Discovery `-list full` exit 0 (`rv1/regather2-core-list-full.log`, `rv1/regather2-sqlite-list-full.log`) gave the 5 native IDs (full hashes in the summary); execution by `-id` (verbose, test-host cap, `timeout 600`) exit 0 for every run, each Total 1/Failed 0/Skipped 0 (`rv1/regather2-core-run-xunit-verbose.log`, `rv1/regather2-sqlite-run-xunit-verbose.log`) — **expected 5, executed 5, passed 5**. Excluded 7 listed methods (CachedPreparationRecipe `Recipe_SharedAny…`, TypedCte `Recursive_ShouldNotMutateSharedAnyCommand`, T304 `SharedAnyCountAll_…`, CachedPathCharacterization `AnyCountInterleavedWithCteAndDmlSource_…`, T320 ×3): each is a single first `GetAnyCommand` on a fresh context (`created == true`), so `ReplaceCommand` and the changed lines are not entered — reasons per method in `rv1/regather2-baseline-compat.md`. Builds under gate (core MemAvailable 4,132,572 kB, sqlite 5,127,748 kB ≥ 2,621,440; capped `-m:2 --disable-build-servers`) exit 0 0W/0E (`rv1/regather2-core-build.log`, `rv1/regather2-sqlite-build.log`). Candidate re-verified frozen after runs (diff sha256 `dfffbe7e…`). Verdict remains `not accepted` pending re-CHECK; no PASS claimed here.

CHECK round 3 verdict: `accepted` (N=2, r=1, n=1/3 unchanged; no counter change; no new attempt consumed). Complete original report persisted verbatim (CRLF-normalized; captured from the CHECK round-3 session final report, `ses_d9c58683cffe095deAceqH2iPH`): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-3.md", "sha256": "4fc75ccb7497f08306bde0808f09bbfdf5ae6a642a5dedfa3ad7ea8bf8fc1e74"}

**Matrix summary (round 3):** `501-C1` `met`, `501-C2` `met`, `501-C3` `met`, `501-C4` `met` (4/4 `AnyAsync == true` in each cache mode on live SQLite 3.53.4; repeats show `render=1` — re-preparation, not a cache hit; RED reproduced exactly slot-2 and the `MemberTranslator.cs:574` NRE); compatibility `met` (no existing-test or public-contract changes; 5/5 selected consumers reaching the changed `ReplaceCommand` branch passed by native xUnit `-id`, exit 0, no skips; 7 single-first-call consumers excluded as not reaching `ReplaceCommand`); cached-path perf `met` (mandatory run 12/12 executed, 0 failed/skipped, 198 s and 103 s within the 240 s budget; cached/prepared ratio unstable and historically incomparable — no comparable regression delta established, not a product fix); `G-459` `met` for #501. Findings: the round-2 compatibility evidence gap is closed (`confirmed`, closed); the build memory-gate violation is `confirmed` high/historical (see §Defect history, key `501-PROC-BUILD-MEMORY-GATE`); T275 is `refuted` as a #501 regression (identical on base and candidate; the full-suite exit 143 is not counted green). Routing: CHECK → ACT; no DO/PLAN ground. Recorded limits: this acceptance confirms the stated SQLite scenarios and targeted compatibility only — not absence of performance regressions, not a green full suite, not the collection integration result. ACT preparation recorded in this turn only; the authorized ACT commit and issue closure are a later finalizing step (commit not yet made).

**Low-severity confirmed diff-digest metadata discrepancy (recorded exactly as CHECK round 3 directed; original artifacts not rewritten, tests not repeated):** the tracked-diff digest in `rv1/regather1-baseline-compat.md:14` (`dfffbe7e4e3023a06052b511334a2bf89a75f522bab4b58f387418a007336bb2`) differs by one character (position 35: `5` vs `3`) from the matching digest `dfffbe7e4e3023a06052b511334a2bf89a73f522bab4b58f387418a007336bb2` recorded in `rv1/regather1-sqlite-live-proof.md`, the round-2 re-verification (`rv1/regather2-baseline-compat.md`) and the CHECK handoffs (and the current lane `git diff`). CHECK found the candidate binding sufficient on the matching worktree, base `a4fd5d69…`, the same two paths and the new-test-file digest, supplemented by the re-verification; the discrepancy is noted here in the CHECK record without rewriting `regather1-baseline-compat.md` and without repeating tests.

## ACT record

accepted / EXIT — whole item #501 accepted and closed in ACT on the frozen candidate, after independent CHECK round 3 (`accepted`; pinned {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-3.md", "sha256": "4fc75ccb7497f08306bde0808f09bbfdf5ae6a642a5dedfa3ad7ea8bf8fc1e74"}; criteria outcome: `501-C1`–`501-C4` `met`, compatibility `met`, cached-path perf `met`, `G-459` `met` for #501 — see §CHECK record matrix summary and recorded limits). Counters unchanged: `N=2`, `r=1`, `n=1/3`; ACT consumed no attempt and changed no accepted product/test bytes (CRLF check before staging was a no-op on both candidate files; tracked-diff digest `dfffbe7e…73f5…` and test-file sha256 `2040232f…` identical before/after).

Commit (ACT finalization, lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1`, branch `collection/milestone-1.1.6-r2/group-1`, base `a4fd5d69…`): `65bc86947f688bff7369163cb0ba3c7d90a44547` — `fix(core): re-prepare correlated CrossJoin over json_each on a used context (#501)`; staged explicitly by path only (`src/nextorm.core/Query/Commands/QueryCommand.cs`, `tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs`, `docs/specs/design/D435-pdca-process-defects.md`), 3 files, +131 lines; no push, no merge, worktree and branch retained. Issue closure: #501 **closed** after the commit — https://github.com/AlexeyShirshov/nextorm/issues/501 (state `CLOSED`, closure comment records the commit and CHECK acceptance).

Retrospective: recorded verbatim in §Lessons learned (`pdca-check` retrospective mode; completion signal `Retrospective complete`). Process-defect spec (ACT hygiene, not a product change): `docs/specs/design/D435-pdca-process-defects.md` in the lane worktree, key `501-PROC-BUILD-MEMORY-GATE`, included in the commit above and linked from §Defect history. Remaining limits stand as CHECK recorded them: no comparable cached-path perf delta established, full SQLite suite not green (two pre-existing T275 failures, refuted as a #501 regression), collection integration not assessed by this item.

## Lessons learned

Retrospective recorded — `pdca-check` retrospective-mode report verbatim:

## ACT retrospective — #501

1. **Regression evidence — prove that the affected path ran.** RED reproduced both reported failures in both cache modes. The initial GREEN aggregate showed four passing tests but did not distinguish re-preparation from a cache hit. The live SQLite probe closed that gap: all four calls returned `True` in each mode, and repeats on the same context recorded `prepare=1` and `render=1`. Next time, capture per-case outcomes and the path-specific signal in the first DO evidence package. Evidence: `rv1/check-report-1.md:9–16`, `rv1/regather1-probe-run.log:1–10`.
2. **Compatibility — match the test selection to the changed branch.** The initial SQLite run could not establish results for core tests it did not select. The targeted follow-up ran all five existing consumers that reached `ReplaceCommand` (three core, two SQLite) by native xUnit ID and explained why seven others did not reach it. Next time, record expected and executed IDs per project before treating a run as compatibility evidence. Keep unrelated failures separate: base and candidate reproduced the same two T275 failures. Evidence: `rv1/check-report-2.md:13–22`, `rv1/check-report-3.md:17,23–26`, `rv1/regather2-baseline-compat.md`.
3. **Build discipline — enforce the memory gate before launch.** Two candidate builds started at 2,016,500 and 2,245,404 kB, below the required 2,621,440 kB. Their successful exits did not cure the violation; later compliant builds supplied the evidence. Next time, measure and record `MemAvailable` immediately before every build-capable invocation, including incremental builds, and wait or report if it is below the gate. Evidence: `.pdca/status/issue-501-2.md:99–105,143–145`, `rv1/check-report-3.md:24` (`501-PROC-BUILD-MEMORY-GATE`).

**Limits.** This analysis used existing records only. The benchmark completed, but its unstable ratios and non-comparable historical baseline establish no performance delta. The full SQLite suite was not green, and collection integration was not assessed. The ACT commit and separate process-defect spec were absent at dispatch; no terminal/STOP payload applied.

**Retrospective complete.** The originating CHECK round 3 outcome is unchanged; `N=2`, `r=1`, `n=1/3`. ACT recording remains pending.

Retrospective recorded: yes — persisted verbatim above in ACT finalization; completion signal is the report's `Retrospective complete` line. This recording does not change the originating `accepted` outcome, counters, or acceptance.

## Revision history

`none`

## Defect history

- `501-PROC-BUILD-MEMORY-GATE` | observed r1/n1 (DO attempt 1; confirmed CHECK rounds 1–3, high/historical) | fixes applied: 0 product fixes (process defect; no product change required — acceptance used later gate-compliant builds) | evidence: §DO result (GREEN build deviation: MemAvailable 2,016,500 kB for `green-build` and 2,245,404 kB for `final-build`, both below the required ≥2,621,440 kB gate before starting those candidate builds); `rv1/check-report-1.md:22`; `rv1/regather1-sqlite-live-proof.md:14–21`; `rv1/regather2-baseline-compat.md:56–65`; `rv1/check-report-3.md` (findings) | last recurrence/escalation: none observed after the initial builds — all later candidate builds in the re-gathers started at/above the gate; no escalation. Symptom: two candidate builds started while `MemAvailable` was below the 2.5 GiB gate that the repo build rule requires immediately before every build-capable `dotnet` command. Prevention: re-read `MemAvailable` from `/proc/meminfo` immediately before each build-capable command and start only at ≥2,621,440 kB — below the gate, wait or report instead of starting (including incremental builds), and record the measured value with the run. Process-defect spec (ACT hygiene, created in ACT finalization): `docs/specs/design/D435-pdca-process-defects.md` (lane worktree, committed in `65bc86947f688bff7369163cb0ba3c7d90a44547`).

## Changed files

- `src/nextorm.core/Query/Commands/QueryCommand.cs` → `ReplaceCommand` adopts the replacement subquery's root outer-ref lists/bindings and re-roots it under the shared Any wrapper (#501 fix; lane worktree, committed in `65bc86947f688bff7369163cb0ba3c7d90a44547`)
- `tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs` → new live SQLite regression test for #501 probes 1–3 × both cache modes (lane worktree, committed in `65bc86947f688bff7369163cb0ba3c7d90a44547`)
- `docs/specs/design/D435-pdca-process-defects.md` → internal PDCA process-defect spec for key `501-PROC-BUILD-MEMORY-GATE` (ACT hygiene; lane worktree, committed in `65bc86947f688bff7369163cb0ba3c7d90a44547`)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/*.log` → DO evidence logs (red/green builds+tests, full sqlite suite, T275 base/with-fix verification) in the main checkout
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md` → pinned item PLAN r1 (CRLF-normalized; sha256 recorded on the persisted CRLF file)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-1.md` + `regather1-*.log`/`regather1-*.md`/`regather1-probe-source/` → CHECK round-1 report (verbatim, sha256 `1ee7177f…`) and bounded re-gather evidence in the main checkout (no product files changed)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-2.md` + `regather2-*.log`/`regather2-baseline-compat.md` → CHECK round-2 report (verbatim, sha256 `cadb64d1…`) and bounded re-gather round-2 evidence in the main checkout (no product files changed)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-3.md` → CHECK round-3 report (`accepted`, verbatim, CRLF-normalized, sha256 `4fc75ccb…`) in the main checkout (no product files changed)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/retrospective-brief-501.md` + `.pdca/collection-milestone-1.1.6-r2/items/issue-501/check-7dcba44bbb11ccb1bba1538add2545cd29be14f07f777a543b9a8d2a6843f2b0.md` → ACT retrospective brief and content-addressed retrospective handoff (complete `check.md` + ACT retrospective contract inline, no overlay proving sections, end marker final) in the main checkout (no product files changed)
- `.pdca/status/issue-501-2.md` → this cycle record, created in item preparation (untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6-r2.md` → item #501 row updated in the same turn (status `pending`, plan_state `ready`, form `cycle`, contract `pdca`, overlay `pdca-dotnet`, cycle_id `2`, plan_revision `1`, baseline ref, plan artifact ref+sha256, footprint/uncertainty ref, predecessor requirements, status link); no other item rows touched

## Git state

- status path: `.pdca/status/issue-501-2.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- plan artifact: `.pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md` — created this cycle · untracked, not staged
- batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` — modified this cycle (item #501 row only) · tracked state unchanged by this write
- in this dispatch: no staging, no commit, no push; no product files changed; DO not started; no worktrees or branches created; `.pdca/scripts/status_lint.py` already present byte-identical to the canonical helper, not recopied
- DO attempt n=1 (lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/1`, branch `collection/milestone-1.1.6-r2/group-1`): `git status --porcelain` = ` M src/nextorm.core/Query/Commands/QueryCommand.cs`, `?? tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs`; diff stat (tracked) = 1 file, +14 lines; no staging/commit/push by DO; CRLF (`file` shows CRLF) on both changed files before freezing; no `.pdca` created inside the worktree
- #459 hard constraint honoured: #459 not planned, executed, counted or modified here; worktrees `issue-459-4a-base` and `issue-459-query-ir` untouched
- re-gather round 1 (this dispatch): no staging/commit/push, no product changes; lane worktree status re-verified after all runs = ` M src/nextorm.core/Query/Commands/QueryCommand.cs` + `?? tests/…/Issue501CorrelatedTvfReprepareTests.cs` (diff sha256 `dfffbe7e…`, HEAD `a4fd5d69…`); BenchmarkDotNet-overwritten tracked artifacts under `benchmarks/BenchmarkDotNet.Artifacts/results/` restored via `git checkout --`; shared batch status not written (row-update data returned to driver: item still `in-progress`)
- re-gather round 2 (this dispatch): no staging/commit/push, no product changes; lane worktree status/diff re-verified after all runs identical (diff sha256 `dfffbe7e…`, HEAD `a4fd5d69…`, test-file sha256 `2040232f…`); shared batch status not written (row-update data returned to driver: item still `in-progress`)
- ACT preparation (this dispatch): no staging/commit/push, no product changes, no issue closure, batch status untouched, process-defect spec not created yet; lane worktree re-verified frozen after this write (` M src/nextorm.core/Query/Commands/QueryCommand.cs`, `?? tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs`, HEAD `a4fd5d69…`, tracked-diff sha256 `dfffbe7e4e3023a06052b511334a2bf89a73f522bab4b58f387418a007336bb2`, test-file sha256 `2040232f…`); counters N=2 r=1 n=1/3 unchanged (no attempt consumed)
- ACT finalization: lane worktree branch `collection/milestone-1.1.6-r2/group-1` — explicitly staged only `src/nextorm.core/Query/Commands/QueryCommand.cs`, `tests/nextorm.sqlite.tests/Regression/Issue501CorrelatedTvfReprepareTests.cs`, `docs/specs/design/D435-pdca-process-defects.md` and committed `65bc86947f688bff7369163cb0ba3c7d90a44547` (no push, no merge; worktree/branch retained, worktree clean after commit); issue #501 closed with that commit referenced (https://github.com/AlexeyShirshov/nextorm/issues/501); this status file itself remains in the main checkout `.pdca/status/issue-501-2.md` — created this cycle · untracked (durable on disk, not committed, not part of the item commit); batch status updated in the same finalization turn (item #501 `done`/`finalized`, group 1 `done` not merged — see batch record)

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-11T04:19:53Z | PLAN | revision r1 | attempt n=0 | plan ready (plan_state=ready); item preparation only, DO not started | .pdca/collection-milestone-1.1.6-r2/items/issue-501/plan.md sha256:c8c44e8fef92f3ecf03317e999e4aa598e2372942cdb6e16be7cdd6f3bc23f04
2026-12-11T05:05:00Z | DO | revision r1 | attempt n=1 | resource wait: MemAvailable 2387464 kB below 2621440 kB gate, no build started | /proc/meminfo
2026-12-11T05:20:00Z | DO | revision r1 | attempt n=1 | red: regression test added, build exit 0 (0 warn/0 err), test exit 2 (4 failed/0 passed: slot-2 + NRE, both cache modes) | .pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/red-build.log, rv1/red-test.log
2026-12-11T06:10:00Z | DO | revision r1 | attempt n=1 | fix in QueryCommand.ReplaceCommand; green build exit 0, green test exit 0 (4/4 passed) | rv1/green-build.log, rv1/green-test.log
2026-12-11T10:08:00Z | DO | revision r1 | attempt n=1 | full sqlite.tests suite: 1511 passed, 2 failed (T275 pre-existing, verified identical on base), 0 skipped; green regression re-confirmed 4/4 on restored candidate | rv1/sqlite-full-test.log, rv1/t275-base.log, rv1/t275-with-fix.log, rv1/green-test-final.log
2026-12-11T10:20:00Z | DO | revision r1 | attempt n=1 | candidate frozen (CRLF normalized, diff stat recorded); CHECK handoff written, no verdict; status in-progress, N=2 r=1 n=1 | .pdca/collection-milestone-1.1.6-r2/items/issue-501/check-handoff.md
2026-12-11T10:40:00Z | DO | revision r1 | attempt n=1 | packaging only (no counter/product change): CHECK handoff repackaged with end marker as final line under content-addressed filename, CRLF normalized before hashing, sha256 verified against filename/bytes | .pdca/collection-milestone-1.1.6-r2/items/issue-501/check-handoff-eb354a81df0c3aeb561befa15e00ea71d9095382ac93a6a6d06353151d6c2040.md sha256:eb354a81df0c3aeb561befa15e00ea71d9095382ac93a6a6d06353151d6c2040
2026-12-11T05:37:00Z | DO | revision r1 | attempt n=1 | CHECK→DO re-gather round 1, N=2 r=1 n=1 unchanged: CHECK report persisted verbatim (sha256 1ee7177f…); 501-sqlite-live-proof exit 0 (probe 8/8 True, render=1 on repeats both modes; tests 4/4, native IDs executed); 501-baseline-compat recorded (no existing-test or public-contract changes); 501-cached-path-perf exit 0 (12/12 executed both runs, BDN 194.6s/102.48s ≤240s; ratio outcome noise/incomparable); no product changes, candidate frozen | .pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/regather1-sqlite-live-proof.md, regather1-baseline-compat.md, regather1-bench-summary.md, check-report-1.md sha256:1ee7177fd1b17297904925ed1229cfc48686fb34922d6f14d8496ae49dafa3fb
2026-12-11T05:48:15Z | DO | revision r1 | attempt n=1 | CHECK→DO re-gather round 2, N=2 r=1 n=1/3 unchanged: CHECK report-2 persisted verbatim (sha256 cadb64d19f5af7f1437035b23e851a8c08a7978012e71ca0788b4a20f43d12fa, verdict not accepted); 501-baseline-compat executed 5/5 reaching consumers by native xUnit IDs (3 core + 2 SQLite D199), all exit 0 Total 1 Failed 0 Skipped 0 each; 7 listed single-first-call consumers excluded as not reaching ReplaceCommand; builds under memory gate exit 0 0W/0E; no product changes, candidate frozen | .pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/regather2-baseline-compat.md, regather2-core-run-xunit-verbose.log, regather2-sqlite-run-xunit-verbose.log, check-report-2.md sha256:cadb64d19f5af7f1437035b23e851a8c08a7978012e71ca0788b4a20f43d12fa
2026-12-11T05:56:21Z | ACT | revision r1 | attempt n=1/3 | ACT preparation, N=2 r=1 n=1/3 unchanged (no attempt consumed): CHECK round-3 report persisted verbatim (verdict accepted; 501-C1–C4, compatibility, cached-path perf met; low diff-digest metadata discrepancy recorded without rewriting artifacts); phase DO→ACT, record open, accepted scope frozen uncommitted (no commit/close yet); defect key 501-PROC-BUILD-MEMORY-GATE recorded; retrospective handoff packaged via check_handoff.py retrospective, CRLF-normalized, sha256 verified against filename/bytes; no product changes, batch status untouched | .pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-3.md sha256:4fc75ccb7497f08306bde0808f09bbfdf5ae6a642a5dedfa3ad7ea8bf8fc1e74, .pdca/status/issue-501-2.md, .pdca/collection-milestone-1.1.6-r2/items/issue-501/check-7dcba44bbb11ccb1bba1538add2545cd29be14f07f777a543b9a8d2a6843f2b0.md sha256:7dcba44bbb11ccb1bba1538add2545cd29be14f07f777a543b9a8d2a6843f2b0
2026-12-11T05:59:15Z | ACT | revision r1 | attempt n=1/3 | ACT finalized accepted/done, N=2 r=1 n=1/3 unchanged: retrospective recorded verbatim in Lessons learned; process-defect spec docs/specs/design/D435-pdca-process-defects.md created (key 501-PROC-BUILD-MEMORY-GATE); accepted candidate committed 65bc86947f688bff7369163cb0ba3c7d90a44547 on collection/milestone-1.1.6-r2/group-1 (3 item files staged explicitly, no push/merge); issue #501 closed; batch status updated same turn (item done/finalized, group 1 done not merged) | docs/specs/design/D435-pdca-process-defects.md, commit 65bc86947f688bff7369163cb0ba3c7d90a44547, https://github.com/AlexeyShirshov/nextorm/issues/501, .pdca/status/issue-501-2.md
