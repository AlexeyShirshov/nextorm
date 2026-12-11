# Cycle status: issue-504 / cycle 2

## Current state

- task: `issue-504` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: whole defect #504 (Postgres bare projection of a single-column correlated derived APPLY) · status path: `.pdca/status/issue-504-2.md`
- goal: корректная bare-проекция `p.Item2` в сценарии #504: значение выходной колонки коррелированного источника вместо невалидного SQL — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (a completed record keeps its last real phase `ACT` plus the final outcome; neither adds a phase)
- act_preparation: ACT finalized — CHECK round 3 `accepted`, retrospective recorded in §Lessons learned, accepted candidate committed in the lane worktree and issue #504 closed (see §ACT record / §Git state) · counters `N=2` · `r=1` · `n=1/3` unchanged — ACT consumed no attempt
- plan_state: `ready` (plan readiness, not approval/completion) · status: `done` · disposition: `finalized`
- contract: `pdca` · overlay: `pdca-dotnet` (coder+.NET; project overlay `nextorm-pdca` applies)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- collection: `milestone-1.1.6-r2` · batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` · evidence root: `.pdca/collection-milestone-1.1.6-r2/rv1/`
- estimated write surface (candidate/uncertain): Postgres correlated derived APPLY render path — MemberTranslator.TryRenderBoundSlotValue/TryTranslateProjectionOuterReference, SqlSourceRenderer, QueryPlanner; PostgreSQL SQL-generation tests; candidate only, does not prescribe implementation
- predecessor requirements: none known
- source: collection input item #504 in `.pdca/status/collection-milestone-1.1.6-r2.md` (§Input, `### issue-504`) · context refs: `.pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md`
- criteria: `504-01`–`504-03` — exact text in §PLAN record `r1` (source: `.pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md`), not retyped here

## Original task

Exact accessible reference: `.pdca/status/collection-milestone-1.1.6-r2.md` §Input, subsection `### issue-504` (input item #504) — the verbatim brief lives there and is not rewritten here.

Orientation excerpt only: [#504](https://github.com/AlexeyShirshov/nextorm/issues/504) — "Postgres: bare-проекция single-column derived APPLY (p.Item2) рендерит невалидный SQL"

## PLAN record

### r1

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md", "sha256": "0aa04ab07ce69d54558540806ef6e85810962e88dd1879889b41e49d31f08b20"}

Complete PLAN text verbatim (the pinned artifact above, CRLF-normalized on disk):

````markdown
## ITEM PLAN — [#504: Postgres: bare-проекция single-column derived APPLY (p.Item2) рендерит невалидный SQL](https://github.com/AlexeyShirshov/nextorm/issues/504)

**Форма:** `cycle`. **Оверлеи:** `pdca-dotnet` (наследует `pdca-coder`) и проектный `nextorm-pdca`.  
**Обоснование:** достаточно исправления SQL-трансляции в рамках существующего контракта привязки к выходной колонке derived-слота. Корреляция уже работает для проекции через член; объём ограничен bare-проекцией одноколоночного коррелированного derived `CrossApply` в PostgreSQL.

**Исходная задача:** «pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459»  
**Инструкция нового прогона:** «скилы и агенты обновлены, запускай новый прогон»

**Запрошенный результат:** корректная bare-проекция `p.Item2` в сценарии #504: значение выходной колонки коррелированного источника вместо невалидного SQL.  
**Передаваемый результат:** то же исправленное поведение PostgreSQL.  
**Объём цикла:** #504 целиком, включая отказ для действительно непривязываемой проекции в затронутом сценарии и сохранение рабочего поведения проекции через член. Общий рефакторинг APPLY и новые формы запросов вне объёма.

### Критерии пользователя — дословно

- autonomous mode (no routine approvals/questions)
- autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)

> #459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run.

### Критерии #504 — из ожидаемого поведения issue

- **504-01 — Привязка скалярного слота.** Запрос из #504 выполняется в PostgreSQL: `V` берётся из выходной колонки derived-источника и равен `x.Id` для каждой пары, удовлетворяющей `m.Grp == 1`, `x.Num == m.Num` и `x.Id > m.Id`. Внешняя строка без совпадений не даёт результата. SQL не содержит незавершённой ссылки `Item2.`, запрос не завершается ошибкой синтаксиса `42601`.
- **504-02 — Чистый отказ.** Если bare-проекция в этой форме запроса действительно не допускает однозначной привязки к выходной колонке по действующему контракту, запрос отклоняется с `BuildSqlCommandException` при построении SQL, до отправки невалидного запроса в PostgreSQL. Такой отказ не заменяет успешный результат по **504-01**.
- **504-03 — Сохранение рабочей проекции.** Поддерживаемая проекция через явный член, например `p.Item2.Id` у derived-строки с членом `Id`, по-прежнему возвращает значения источника, коррелированные с каждой внешней строкой.

Числовой цели нет; упомянутые в issue `hits=0` — диагностический контекст, не порог приёмки.

### Ограничения, риски и передача в DO

- **Якорь и совместимость:** `nextorm`, ветка `1.1.6`, HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`. Режим — `backward-compatible` по умолчанию; тестовый baseline — тесты, существовавшие на старте прогона в `1.1.6 @ a4fd5d6`. Issue разрешает исправить описанное поведение; иных изменений публичного контракта пользователь не разрешал.
- **Проектные ограничения:** действуют правила брифа и `AGENTS.md`, включая сборку только затронутых проектов во внутреннем цикле, сборочный порог `MemAvailable ≥ 2621440 kB` и обязательное живое интеграционное подтверждение для SQL-изменений. В брифе указан существующий PG17 на `:5433`; готовность подключения не установлена. Секреты не выводятся.
- **Риски и пробелы:** сбой registry — гипотеза из issue, не установленная причина и не условие выбора формы. Изменение общей трансляции может нарушить корреляцию или рабочую проекцию через член. Недостающих фактов для определения контракта нет.
- **Зависимости:** явных зависимостей от других задач нет. Ссылка из #507 указывает на сходный класс дефектов, а не на обязательную предпосылку.
- **Останов и закрытие:** если результат нельзя получить без нарушения совместимости или границ владения, либо обязательный критерий остаётся неподтверждённым, не объявлять PASS и не закрывать #504. Закрытие — только после CHECK PASS по задаче целиком и ACT-коммита. Коммиты разрешены только в рамках веток коллекции и её интеграции; без push и без включения посторонних изменений.
- **Handoff:** DO получает неизменённый бриф #504, этот объём, критерии **504-01–504-03** и ограничения по ссылке на данный план.
````

## Approval record

`not applicable: autonomous mode` — no routine plan approval; no pending approval ref opened.

## DO result

DO attempt `n=1` candidate frozen in lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/2` (branch `collection/milestone-1.1.6-r2/group-2`, HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`, uncommitted working-tree delta: `MemberTranslator.cs` +9, integration test +37, new SQL-generation test file). No verdict.

Diagnosis: single-entity correlated APPLY carries no `ApplyLeftSlots` (`EntityBuilder.cs:5223-5225`), so `ResolveProjectionSlotSourceIndex` returns `null`; binding on this base comes from the scalar frame fallback in `TryRenderBoundSlotValue` (`MemberTranslator.cs:1003-1005`, added in `ad19cfe5`). Empirically the issue shape binds on this base (SQL-generation and live PG, fresh/cached/after-prior/captured/quoted/string/join-scalar variants all green pre-fix). The remaining defect is the fail-open tail in `VisitMember` (`MemberTranslator.cs:472-475` pre-fix): a bare scalar slot that cannot bind rendered the unfinished `Item2.` fragment instead of refusing.

Fix (minimal, `src/nextorm.core/Visitors/Functions/MemberTranslator.cs`): when `TryRenderBoundSlotValue` does not claim a bare projection item and the item type is scalar (`RawMapperFactory.IsScalarType`), throw `BuildSqlCommandException` naming the bare item before any SQL reaches the server. Non-scalar bare items keep the legacy path (whole-object expansion).

Regression tests authored: `tests/nextorm.postgres.tests/Joins/BareSingleColumnApplyProjectionTests.cs` (9 facts: bare binds t4.id, cached second prepare, after-prior-prepare, captured parameter, shape variants, quoted/anonymous-member/string, join-scalar bare, member `p.Item2.Id`, fabricated unbindable refusal) and live fact `CrossApply_BareSingleColumnProjection_ShouldReturnDerivedValuesPerRow` in `PostgresSourceRenderingBranchCoverage4Tests.cs` (bare + member, expects `[2]`).

Runs (all logs under `.pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/logs/`):
- RED refusal: `red-sqlgen-refusal.log` exit 2 — fabricated unbindable scalar slot threw nothing pre-fix (fail-open).
- RED/GREEN binding pins: pre-fix SQL-generation bare/member/variants exit 0 (`red-sqlgen-bare-apply5.log`, 6/6) and pre-fix live exit 0 (`red-live-bare-apply.log`, 1/1) — binding incidentally fixed by `ad19cfe5` on this base; tests pin it.
- GREEN post-fix builds exit 0 (`green-build-postgres-tests.log`, `green-build-core-tests.log`, `green-build-integration-tests.log`: 0 warnings/0 errors).
- GREEN post-fix: SQL-generation bare suite 9/9 exit 0 (`green-sqlgen-bare-apply.log`); JoinWholeEntity neighbours 8/8 exit 0 (`green-sqlgen-whole-entity.log`); core T324Apply 47/47 exit 0 (`green-core-t324apply.log`); live PG class 3/3 exit 0 (`green-live-pg-class.log`, PG17 `:5433` via `NEXTORM_POSTGRES_CONNECTION` from env file, credentials never printed).
- Resource waits during DO: `MemAvailable` 2081164/2498072/983500/2133244 kB below the 2621440 kB threshold (no build started in those windows); one integration build died `MSB4166` exit 124 under memory pressure (`red-build-integration-tests.log`) and was retried only after headroom recovered.

Declared criterion status (DO declares, CHECK judges): 504-01 met-by-evidence (binding green SQL-gen + live); 504-02 met-by-evidence for the fabricated unbindable shape (red fail-open → green `BuildSqlCommandException` with message fragment `bare projection item 'Item2'`); 504-03 met-by-evidence (member projection green SQL-gen + live + pre-existing class facts). Perf acceptance: not applicable (narrow single-branch refusal; no per-row path change). No docs change (no public API/behaviour-doc surface change; refusal is a build-time diagnostic for an unsupported shape).

## CHECK record

Verdict: `not accepted` · counters unchanged `N=2, r=1, n=1/3` · bounded re-gather round `1/2`

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-1.md", "sha256": "f9af8c3e81aeae64d0b0a5a28f56b95eeb5a8005f1aa342e7da9d2f5435a53ce"}

Bounded re-gather round `1/2` evidence: `.pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/regather1/baseline-and-binding.md` sha256:5d830324b629489d527990be92b6b00e6899c13b62be6be5106cfcc1a8ac7e86 (logs + probe source under the same `regather1/`); counters unchanged, no product change, no verdict, item stays `in-progress`

Round 2 re-CHECK verdict: `not accepted` · counters unchanged `N=2, r=1, n=1/3` · bounded re-gather `504-live-pg-projection` round `2/2` for 504-01 only

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-2.md", "sha256": "2e709dc66a59b4a431f5954df6700e5197203ccf217315f5999080f7941ca2d6"}

Round 3 re-CHECK verdict: `accepted` · counters unchanged `N=2, r=1, n=1/3` · route CHECK → ACT (authorized item commit in a later finalizing ACT step; no corrective DO, replan, or further evidence round)

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-3.md", "sha256": "828640a371c0dac53fcb0f3c710720ebdeff9391e7fcb86a88d5c32f691d98db"}

**Matrix summary (round 3):** `504-01` `met`, `504-02` `met`, `504-03` `met`. Findings: the prior blocking 504-01 evidence gap was `confirmed` for the old fixture and is now closed; the historical 504-02 fail-open defect is `confirmed` on the baseline and `refuted` on the frozen candidate for the tested case; no current blocking finding remains. Limits: confidence high within the declared PostgreSQL scope; red-to-green evidence applies to the refusal fix, scalar binding already passed on the task-start baseline; no exception or full release-gate claim; this verdict accepts the item scope only, not the integrated collection, and #459 remains excluded. ACT preparation recorded in this turn only; the authorized ACT commit and issue closure are a later finalizing step (commit not yet made).

## ACT record

accepted / EXIT — whole item #504 accepted and closed in ACT on the frozen candidate, after independent CHECK round 3 (`accepted`; pinned {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-3.md", "sha256": "828640a371c0dac53fcb0f3c710720ebdeff9391e7fcb86a88d5c32f691d98db"}; criteria outcome: `504-01`–`504-03` `met` — see §CHECK record matrix summary and recorded limits). Counters unchanged: `N=2`, `r=1`, `n=1/3`; ACT consumed no attempt and changed no accepted product/test bytes (CRLF normalization before staging was a no-op on all three candidate files: already CRLF-only; staged diff +298 insertions, 0 deletions).

Commit (ACT finalization, lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/2`, branch `collection/milestone-1.1.6-r2/group-2`, base `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`): `3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8` — `fix(postgres): refuse unbindable bare single-column APPLY projection at SQL build (#504)`; staged explicitly by path only (`src/nextorm.core/Visitors/Functions/MemberTranslator.cs`, `tests/nextorm.integration.tests/Postgres/BranchCoverage/PostgresSourceRenderingBranchCoverage4Tests.cs`, `tests/nextorm.postgres.tests/Joins/BareSingleColumnApplyProjectionTests.cs`), 3 files, +298 lines; no push, no merge, worktree and branch retained. Issue closure: #504 **closed** after the commit — https://github.com/AlexeyShirshov/nextorm/issues/504 (state `CLOSED`, closure comment records the commit and CHECK round-3 acceptance).

Retrospective: recorded verbatim in §Lessons learned (`pdca-check` retrospective mode; completion signal `Retrospective complete`). Remaining limits stand as CHECK recorded them: high confidence within the declared PostgreSQL scope only; red-to-green evidence applies to the refusal fix (scalar binding already passed on the task-start baseline); no exception or full release-gate claim; this acceptance is item scope only, not the integrated collection, and #459 remains excluded.

## Lessons learned

Retrospective recorded — `pdca-check` retrospective-mode report verbatim:

## ACT retrospective — #504

1. **Baseline and attribution.** The original bare projection already worked on the task-start baseline; the unbindable-slot case was the one that went from failing to passing. Next time, run both cases on the baseline before attributing the fix, and label already-green cases as regression coverage. Evidence: `.pdca/status/issue-504-2.md:78–92`; `rv1/check-report-3.md:11–17`.
2. **Test design.** The first live probe could not detect a missing `Grp == 1` filter: the excluded row would not have matched anyway. A row that would match without the filter, paired with an otherwise identical unfiltered control, made the omission observable. For multi-predicate queries, design the fixture so dropping each required predicate changes the expected result. Evidence: `rv1/check-report-2.md:11–16`; `rv1/attempts/n1/regather2/logs/live-probe504-r2.log`.
3. **Evidence capture.** The first handoff’s buffered live output and aggregate pass counts did not establish which tests and assertions ran against the frozen candidate. Capture streaming logs, exact test IDs, decisive assertions, and candidate inputs on the first run. The targeted re-gathers reused unaffected evidence without a product change or another attempt. Evidence: `rv1/check-report-1.md:9–20`; `.pdca/status/issue-504-2.md:99–111,162–163`.

**Limits:** Analysis used existing records only. These lessons concern #504’s PostgreSQL scope, not the integrated collection or full release gate. The ACT commit and issue closure were not yet recorded. The originating CHECK outcome and counters (`N=2, r=1, n=1/3`) are unchanged.

**Completion signal:** Retrospective complete; persistence pending.

Retrospective recorded: yes — persisted verbatim above in ACT finalization; completion signal is the report's `Retrospective complete` line. This recording does not change the originating `accepted` outcome, counters, or acceptance.

## Revision history

`none`

## Defect history

- `issue-504-bare-slot-fail-open` | r1/n1 | fix applied 1 (fail-closed `BuildSqlCommandException` for unbindable bare scalar slot; binding itself already present via `ad19cfe5` scalar frame fallback) | logs: `red-sqlgen-refusal.log` (exit 2 pre-fix), `green-sqlgen-bare-apply.log` (9/9), `green-live-pg-class.log` (3/3) under `.pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/logs/` | first occurrence; not escalated — CHECK round 3: `confirmed` on baseline, `refuted` on frozen candidate for the tested case; 504-02 `met`, closed for the tested case
- `504-01-evidence-gap` | r1/n1 (CHECK rounds 1–2; closed round 3) | fixes applied: 0 product fixes (bounded evidence re-gather round 2/2 only; candidate unchanged) | evidence: `check-report-2.md` (blocking gap `confirmed` for old fixture); `regather2/logs/live-probe504-r2.log` (would-match `Grp != 1` outer row + unfiltered control `(0,1),(0,2),(0,3)`); `check-report-3.md` (504-01 `met`) | last recurrence/escalation: closed in CHECK round 3; no recurrence, no escalation

## Changed files

- `.pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md` → pinned item PLAN r1 (CRLF-normalized; sha256 recorded on the persisted CRLF file)
- `.pdca/status/issue-504-2.md` → this cycle record, created in item preparation (untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6-r2.md` → item #504 row updated in the same turn (status `pending`, plan_state `ready`, form `cycle`, contract `pdca`, overlay `pdca-dotnet`, cycle_id `2`, plan_revision `1`, baseline ref, plan artifact ref+sha256, footprint/uncertainty ref, predecessor requirements, status link); no other item rows touched
- `src/nextorm.core/Visitors/Functions/MemberTranslator.cs` (lane worktree) → fail-closed refusal for unbindable bare scalar projection items (#504-02)
- `tests/nextorm.postgres.tests/Joins/BareSingleColumnApplyProjectionTests.cs` (lane worktree, new) → SQL-generation regression pins for 504-01/504-02/504-03
- `tests/nextorm.integration.tests/Postgres/BranchCoverage/PostgresSourceRenderingBranchCoverage4Tests.cs` (lane worktree) → live PG regression fact for 504-01/504-03
- `.pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-3.md` → CHECK round 3 report pinned verbatim (CRLF; sha256 `828640a371c0dac53fcb0f3c710720ebdeff9391e7fcb86a88d5c32f691d98db`)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-504/retrospective-brief-504.md` + `.pdca/collection-milestone-1.1.6-r2/items/issue-504/check-db3822d9220ff2d14005eb2f612796ac740b615cadc70aa3155528d3fa925626.md` → ACT retrospective brief and content-addressed retrospective handoff (complete `check.md` + ACT retrospective contract inline, no overlay proving sections, end marker final) in the main checkout (no product files changed)
- `.pdca/status/collection-milestone-1.1.6-r2.md` → item #504 row finalized in ACT finalization (status `done`, disposition `finalized`, commit + closure recorded in footprint), group 2 `done` not merged; one progress-log line appended; no other rows touched

## Git state

- status path: `.pdca/status/issue-504-2.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- plan artifact: `.pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md` — created this cycle · untracked, not staged
- batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` — modified this cycle (item #504 row only) · untracked (durable on disk, not committed)
- lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/2` (branch `collection/milestone-1.1.6-r2/group-2`, HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`): candidate delta uncommitted — `src/nextorm.core/Visitors/Functions/MemberTranslator.cs` (+9), `tests/nextorm.integration.tests/Postgres/BranchCoverage/PostgresSourceRenderingBranchCoverage4Tests.cs` (+37), `tests/nextorm.postgres.tests/Joins/BareSingleColumnApplyProjectionTests.cs` (new, untracked); CRLF-normalized; not staged/committed/pushed in DO
- in this dispatch: no staging, no commit, no push; `.pdca/scripts/status_lint.py` already present byte-identical to the canonical helper, not recopied
- #459 hard constraint honoured: #459 not planned, executed, counted or modified here; worktrees `issue-459-4a-base` and `issue-459-query-ir` untouched
- ACT preparation (this dispatch): no staging/commit/push, no product changes, no issue closure, batch status untouched; counters `N=2` · `r=1` · `n=1` unchanged (no attempt consumed)
- ACT finalization: lane worktree branch `collection/milestone-1.1.6-r2/group-2` — explicitly staged only `src/nextorm.core/Visitors/Functions/MemberTranslator.cs`, `tests/nextorm.integration.tests/Postgres/BranchCoverage/PostgresSourceRenderingBranchCoverage4Tests.cs` and `tests/nextorm.postgres.tests/Joins/BareSingleColumnApplyProjectionTests.cs` and committed `3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8` (no push, no merge; worktree/branch retained, worktree clean after commit); issue #504 closed with that commit referenced (https://github.com/AlexeyShirshov/nextorm/issues/504, state `CLOSED`); this status file itself remains in the main checkout `.pdca/status/issue-504-2.md` — created this cycle · untracked (durable on disk, not committed, not part of the item commit); batch status updated in the same finalization turn (item #504 `done`/`finalized`, group 2 `done` not merged — see batch record)

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-11T04:21:22Z | PLAN | revision r1 | attempt n=0 | plan ready (plan_state=ready); item preparation only, DO not started | .pdca/collection-milestone-1.1.6-r2/items/issue-504/plan.md sha256:0aa04ab07ce69d54558540806ef6e85810962e88dd1879889b41e49d31f08b20
2026-12-11T04:53:57Z | DO | revision r1 | attempt n=1 | DO started in lane worktree group-2; regression tests authored; build blocked by resource wait (MemAvailable 2081164/2498072/983500 kB < 2621440 kB), no build started | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/logs/
2026-12-11T06:03:09Z | DO | revision r1 | attempt n=1 | candidate frozen (uncommitted lane delta); red refusal exit 2 pre-fix, green SQL-gen 9/9 + whole-entity 8/8 + T324 47/47 + live PG 3/3 post-fix; ready for CHECK handoff | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/logs/green-live-pg-class.log
2026-12-11T06:04:12Z | DO | revision r1 | attempt n=1 | CHECK handoff packaged via check_handoff.py (coder+dotnet sections; nextorm-pdca sections verbatim in brief) | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-ae9412d964abcd47a3a08b250af131901441f0e8a1451a4140ad387bf9f01910.md sha256:ae9412d964abcd47a3a08b250af131901441f0e8a1451a4140ad387bf9f01910
2026-12-11T06:10:25Z | DO | revision r1 | attempt n=1 | CHECK-directed bounded re-gather round 1/2 on the frozen candidate (504-live-pg-projection, 504-sqlgen-oracles, 504-baseline-and-run-binding); streaming-safe logs, memory gates all passed, counters unchanged, no product change, no verdict | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/regather1/baseline-and-binding.md sha256:5d830324b629489d527990be92b6b00e6899c13b62be6be5106cfcc1a8ac7e86
2026-12-11T06:15:35Z | DO | revision r1 | attempt n=1 | CHECK-directed bounded re-gather 504-live-pg-projection round 2/2 (504-01 only, bare oracle with Grp!=1 outer Id 0 added); streaming capped run exit 0, memory gate passed, counters unchanged, no product change, no verdict | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/attempts/n1/regather2/logs/live-probe504-r2.log
2026-12-11T06:19:50Z | ACT | revision r1 | attempt n=1 | ACT preparation, N=2 r=1 n=1 unchanged (no attempt consumed): CHECK round-3 report persisted verbatim (verdict accepted; 504-01–504-03 met; 504-01 gap closed, 504-02 fail-open confirmed on baseline / refuted on candidate); phase DO→ACT, record open, accepted scope frozen uncommitted (no commit/close yet); retrospective handoff packaged via check_handoff.py retrospective; no product changes, batch status untouched | .pdca/collection-milestone-1.1.6-r2/items/issue-504/rv1/check-report-3.md sha256:828640a371c0dac53fcb0f3c710720ebdeff9391e7fcb86a88d5c32f691d98db, .pdca/status/issue-504-2.md, .pdca/collection-milestone-1.1.6-r2/items/issue-504/check-db3822d9220ff2d14005eb2f612796ac740b615cadc70aa3155528d3fa925626.md sha256:db3822d9220ff2d14005eb2f612796ac740b615cadc70aa3155528d3fa925626
2026-12-11T06:23:12Z | ACT | revision r1 | attempt n=1 | ACT finalized accepted/done, N=2 r=1 n=1/3 unchanged: retrospective recorded verbatim in Lessons learned; accepted candidate committed 3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8 on collection/milestone-1.1.6-r2/group-2 (3 item files staged explicitly, no push/merge); issue #504 closed; batch status updated same turn (item done/finalized, group 2 done not merged) | 3ecd7140f3199fd653fe3fbf3a1f6464309c8ee8, https://github.com/AlexeyShirshov/nextorm/issues/504, .pdca/status/issue-504-2.md
