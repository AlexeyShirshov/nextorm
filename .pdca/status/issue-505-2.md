# Cycle status: issue-505 / cycle 2

## Current state

- task: `issue-505` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=2`
- scope: whole defect #505 (SelectGroup grouping-key parameter binding for nested captured member, e.g. `x.Score > low.Limit`, including the described SQLite case with `int? Score`) · status path: `.pdca/status/issue-505-2.md`
- goal: параметр ключа группирования `SelectGroup` биндится так же, как в plain-проекции, либо форма отклоняется на этапе preparation понятной ошибкой — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (a completed record keeps its last real phase `ACT` plus the final outcome; neither adds a phase)
- act_preparation: ACT finalized — CHECK round 3 `accepted`, retrospective recorded in §Lessons learned, accepted candidate committed in the lane worktree and issue #505 closed (see §ACT record / §Git state) · counters `N=2` · `r=1` · `n=2/3` unchanged — ACT consumed no attempt
- plan_state: `ready` (plan readiness, not approval/completion) · status: `done` · disposition: `finalized`
- contract: `pdca` · overlay: `pdca-dotnet` (coder+.NET; project overlay `nextorm-pdca` applies)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- collection: `milestone-1.1.6-r2` · batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` · evidence root: `.pdca/collection-milestone-1.1.6-r2/rv1/`
- estimated write surface (candidate/uncertain): SelectGroup grouping-key parameter binding path — member translation/parameter binding, SQLite query path; tests for SelectGroup/Select binding; candidate only, does not prescribe implementation
- predecessor requirements: none known (#506 is adjacent but not a prerequisite)
- source: collection input item #505 in `.pdca/status/collection-milestone-1.1.6-r2.md` (§Input, `### issue-505`) · context refs: `.pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md`
- criteria: `505-1`, `505-2` (plus collection G1–G3) — exact text in §PLAN record `r1` (source: `.pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md`), not retyped here

## Original task

Exact accessible reference: `.pdca/status/collection-milestone-1.1.6-r2.md` §Input, subsection `### issue-505` (input item #505) — the verbatim brief lives there and is not rewritten here.

Orientation excerpt only: [#505](https://github.com/AlexeyShirshov/nextorm/issues/505) — "SelectGroup: ключ с вложенным captured member (holder.Limit) падает при исполнении с незанятым параметром $Limit"

## PLAN record

### r1

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md", "sha256": "09be9e987c2c5610dda10ce275c67eb2c9f524f4fba2adf97a9fc9880f909ec3"}

Complete PLAN text verbatim (the pinned artifact above, CRLF-normalized on disk):

````markdown
# ITEM PLAN — [#505](https://github.com/AlexeyShirshov/nextorm/issues/505)

**Форма:** `cycle`. **Специализированный скилл:** `pdca-dotnet` (наследует `pdca-coder`); проектный оверлей — `nextorm-pdca`.

**Обоснование:** узкое исправление поведения `SelectGroup` опирается на известную семантику параметра в обычном `Select`; задача также явно допускает отказ при подготовке. Объём ограничен описанной формой ключа с вложенным захваченным членом, без расширения общей поддержки выражений.

**Исходная задача:** «pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459».  
**Инструкция нового прогона:** «скилы и агенты обновлены, запускай новый прогон».

**Объём цикла:** только #505 — ключ группирования вида `x.Score > low.Limit`, включая описанный случай SQLite с `int? Score`.

**Запрошенный результат:** «Параметр ключа группирования биндится так же, как в plain-проекции, либо форма отклоняется на этапе preparation понятной ошибкой.»  
**Поставляемый результат:** это же исправленное поведение `SelectGroup` в рамках #505.

## Критерии приёмки

**Критерии пользователя дословно (G1–G3 по порядку):**
- autonomous mode (no routine approvals/questions)
- autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)

**H459 — обязательное ограничение дословно:**

> #459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run.

**Критерии, выведенные из #505:**
- **505-1 — результат группировки или ранний отказ.** Для описанной формы допустим один из двух исходов: запрос связывает фактическое значение `low.Limit` по той же семантике, что и обычный `Select`, и возвращает корректные ключи и количества строк; либо форма отклоняется при подготовке, до исполнения запроса, с понятной диагностикой о вложенном захваченном члене в ключе. Поздняя ошибка о несвязанном `$Limit`, подстановка другого значения или игнорирование сравнения неприемлемы.
- **505-2 — сохранение работающего поведения.** Обычный `Select` с тем же выражением по-прежнему связывает значение и возвращает прежний результат. Уже поддерживаемые ключи группирования с простым захватом не отклоняются из-за этого исправления.

Числовой цели нет. Минимальный контракт — один из двух исходов **505-1** при сохранении **505-2**; конкретная ветвь не предписана.

## Ограничения и совместимость

- **Режим:** `backward-compatible` по умолчанию. Снимок и baseline тестов — тесты, существовавшие на старте прогона в `1.1.6` @ `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`. Issue разрешает изменить поведение описанной дефектной формы одним из указанных способов; разрешения на иные изменения публичного контракта или ослабление стартовых тестов нет.
- Действуют правила репозитория: warnings as errors, CRLF, централизованные версии пакетов, codegraph-first и ignore-aware поиск, FluentAssertions, сборка затронутых проектов без solution-wide inner loop и с порогом `MemAvailable ≥ 2621440 kB` и штатными лимитами сборки. Для затронутых изменений SQL, провайдеров или движка обязательно живое интеграционное подтверждение. Доступ ограничен существующим локальным окружением; серверы не перезапускаются и не перенастраиваются, реквизиты не выводятся. Для новых возможностей или изменений публичного API действует требование документации EN+RU.
- Автокоммит разрешён только для работы collection на её ветках и при интеграции. Не индексировать несвязанные изменения. Закрытие issue — только после whole-task `CHECK PASS` и коммита в `ACT`.

## Зависимости, риски и остановка

**Явных зависимостей от других задач нет.** #506 относится к той же области привязки параметров, но его результат не является условием #505. Возможны пересечение правок и регрессии вне описанной формы.

**Допущения и пробелы:** из брифа известны симптом, контраст с обычным `Select` и два допустимых исхода. Внутренняя причина, охват провайдеров и доступность всех ресурсов для обязательного подтверждения не установлены. Эти пробелы не меняют контракт; дополнительных фактов для PLAN не требуется.

**Остановка:** обязательный критерий со статусом `unmet` или `unverified` блокирует PASS. Если результат недостижим без нарушения совместимости или чужого владения, обязательное подтверждение недоступно в пределах полномочий либо исчерпан лимит цикла — STOP без зачёта и закрытия задачи.

**Передача в DO:** исходный бриф #505 и этот план по ссылке: объём, G1–G3, H459, 505-1, 505-2, baseline и ограничения. Реализация и способ проверки не фиксируются.
````

## Approval record

`not applicable: autonomous mode` — no routine plan approval; no pending approval ref opened.

## DO result

completed candidate (attempt `n=1`, lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3`, branch `collection/milestone-1.1.6-r2/group-3`, base HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`, uncommitted diff 5 files +123/-8, CRLF-normalized, not staged):

- Product change (refusal branch of 505-1): `SelectGroupExpressionAnalyzer` now rejects inferred grouping keys containing a nested captured member (`holder.Limit`) at preparation with `QueryPreparationException` ("...nested captured member 'Limit': bind the nested value to a local variable...") before any execution; plain captured locals, row members, aggregate arguments and nested lambdas unchanged. XML docs on `SelectGroup`/`SelectGroupHaving` and the grouping guide (EN+RU) updated.
- Honest repro note: at baseline HEAD the pilot-observed late `$Limit` failure could not be reproduced in any probed path (standalone exact repro in a fresh process; live cold/warm/cross-instance/async/cache-disabled/prepared-first/HAVING sequences; placeholder SQL+parameter dumps on SQLite/Postgres/MySQL/ClickHouse — all bound `Limit` correctly, and the relevant code is unchanged since the pilot base). Refusal was chosen per the criteria disjunction to eliminate the failure class deterministically; probe logs retained under the evidence root.
- Regression facts (`SqliteSelectGroupExpressionShapesLiveTests`): nested-key refusal at preparation; plain `Select` parity (8 non-null rows, 3 above Limit=5); simple-capture key exact groups (3 above / 5 below).
- Runs: red without fix — shapes class exit 2, 1 failed (refusal fact: no exception thrown) / 14 passed (`test-red3.log`); green with fix — shapes class exit 0, 15/15 (`test-green.log`); extensions unit SelectGroup/D362 exit 0, 96/96 (`test-extensions-unit.log`); SQLite SQL-generation SelectGroup exit 0, 16/16 (`test-sqlite-sqlgen.log`); SQLite live oracles exit 0, 9/9 (`test-sqlite-live-oracles.log`); build exit 0, 0 warnings (`build-green.log`). All logs under `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/`.
- Resource waits: first build cancelled by a server restart; `MemAvailable` below the 2621440 kB gate at several checks (2068992 kB at 04:43Z, 1383416 kB at 05:17Z) — builds/tests only ran above the gate.
- Corrective DO (attempt `n=2`, CHECK-directed, defect `505-COMPAT`): the round-1 re-gather confirmed the shared guard also refused `SelectGroupHaving` with the same nested key (baseline working, 3 rows above threshold) — outside the authorized `SelectGroup` form. Narrowing fix: `SelectGroupExpressionAnalyzer.Analyze` takes `rejectNestedCapturedMembers` (step 3b runs only then); `SelectGroupComponent.Prepare` passes it as `_condition is null` (plain `SelectGroup` only; `SelectGroupHaving` and raw-recipe `BindRawHaving` keep baseline binding). XML docs: `SelectGroupHaving` no longer lists the nested-member refusal; guide EN+RU scopes the refusal to `SelectGroup`. Frozen candidate now 5 files +220/-9, CRLF-clean, uncommitted. Red before the narrowing (shapes exit 2, 16/2: the new Having fact throws the guard exception; plus one own wrong control sum 8→9 fixed): `rv1/corrective-red.log`. Green after: shapes 18/18 exit 0 (`rv1/corrective-green.log`), PlanOwnership 10/10 (`rv1/corrective-planownership.log`), SQLite live oracles 9/9 (`rv1/corrective-sqlite-live-oracles.log`), extensions unit full 159+1 env-skip/160 exit 0 (`rv1/corrective-extunits.log`); builds 0 warnings (`rv1/corrective-green-build.log`, `rv1/corrective-extunits-build.log`). Every build-capable start was at/above the 2621440 kB memory gate in this corrective round (3668636–5853792 kB); the round-1 below-gate start (2583764 kB) was not repeated. Non-SQLite live providers not run and not claimed: `wslc.exe ps` exit 1, vsock `accept4 failed 110` (`rv1/corrective-wslc-ps.log`). Full note: `rv1/corrective-round.md`.
- Consolidated evidence gather round 2 (CHECK-directed, counters unchanged `N=2, r=1, n=2/3`, no product change): CHECK report pinned verbatim (`rv1/check-report-2.md` sha256 `df8a573073c13063927c654b6afa5db12a7864a1683a681f262d6069bbc09cac`). `505-test-baseline` for n=2: direct test diff is additions-only in one file (+141/−0, 12→18 facts, no fixture/helper/config change, all baseline lines preserved); in-place re-runs with recovered/recorded argv+caps+300s caps — shapes baseline 12/12 vs candidate 18/18, PlanOwnership 10/10 both, SQLite oracles 9/9 both, extensions unit 159+1skip/160 both (same `T365_EVIDENCE` skip); original corrective runs' exact argv/wall-clock cap unrecoverable from logs (caps + eight gate readings in `corrective-round.md`), superseded by these recorded re-runs. `505-live-<provider>` on the frozen candidate (scratch copy `505-r2-candidate`, probe only there; lane diff hash unchanged `21f37dab…`): authenticated readiness 1/1 on all five providers (PG17 :5433, MSSQL 2025 :41433, MySQL 8.4 :3307, MariaDB 11.4 :3308, ClickHouse 25.8 :8123 version 25.8.33.6); scoped refusal at preparation passed on all five; preservation passed fully on PostgreSQL and ClickHouse (6/6), 5/6 on MySQL/MariaDB (Having boolean-alias form server error), 3/6 on SQL Server (boolean-expression forms server syntax error) — each failure reproduced identically on the baseline scratch tree with the same facts/errors (pre-existing dialect limits, not candidate regressions, not unreachability). Full note: `rv1/regather2-round2.md` sha256 `6bb19670e0b22425e699ee36283e8a622abdd826f259de3c8df69df4e9bbd874`.

## CHECK record

- verdict: `not accepted` · counters unchanged: `N=2, r=1, n=1/3` · bounded re-gather round 1 (`505-guard-scope`, `505-test-baseline`)
- Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-1.md", "sha256": "49853ce345d155119a1e3b4a2844da8b035a38a8c855c64f893605e8263f6e65"}
- verdict: `not accepted` · counters unchanged: `N=2, r=1, n=2/3` · consolidated evidence gather round 2 (`505-test-baseline`, `505-live-<provider>`)
- Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-2.md", "sha256": "df8a573073c13063927c654b6afa5db12a7864a1683a681f262d6069bbc09cac"}
- verdict: `accepted` · counters unchanged: `N=2, r=1, n=2/3` · round 3, routing `CHECK → ACT` (no corrective DO, further gather, or replan indicated; no attempt consumed)
- Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-3.md", "sha256": "d29873b38118cf0663a707c9e79529c69090c9911e887ce8bb667cb549ca827d"}
- matrix (round 3): `505-1` met · `505-2` met · affected-provider live evidence met · existing-test integrity met · `G1` met · `G2` met (commit-only authorization recorded, no push; ACT commit not yet established) · `G3` met · `H459` met. Findings: `505-COMPAT` refuted on this candidate; server dialect failures diagnostic, confirmed pre-existing at baseline; `505-TEST-BASELINE` previously blocking, refuted for `n=2`; `505-REPRO` diagnostic, confirmed. Confidence high for the recorded item scope; no full-suite, release, or integrated-candidate pass claimed; no exception or waiver needed.

## ACT record

accepted / EXIT — whole item #505 accepted and closed in ACT on the frozen candidate, after independent CHECK round 3 (`accepted`; pinned {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-3.md", "sha256": "d29873b38118cf0663a707c9e79529c69090c9911e887ce8bb667cb549ca827d"}; criteria outcome: `505-1` met, `505-2` met, affected-provider live evidence met, existing-test integrity met, `G1`–`G3` met, `H459` met — see §CHECK record matrix summary and recorded limits). Counters unchanged: `N=2`, `r=1`, `n=2/3`; ACT consumed no attempt and changed no accepted product/test bytes (CRLF normalization before staging was a no-op on the 5 candidate files: tracked-diff sha256 `21f37dab5f78a00412a10574283dc47a43430684af3cb1040b92ca883f8c51ac` identical before/after, 5 files +220/−9, bare LF 0 in all 5 files plus the new spec).

Commit (ACT finalization, lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3`, branch `collection/milestone-1.1.6-r2/group-3`, base `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`): `f0e881a98ea6c4783d902ace000a1aef501f598f` — `fix(extensions): refuse nested captured members in SelectGroup keys at preparation (#505)`; staged explicitly by path only (`src/nextorm.extensions/SelectGroupExpressionAnalyzer.cs`, `src/nextorm.extensions/SelectGroupComponent.cs`, `tests/nextorm.extensions.integration.tests/SelectGroup/SqliteSelectGroupExpressionShapesLiveTests.cs`, `docs/guide/05-grouping-and-aggregates.md`, `docs/ru/guide/05-grouping-and-aggregates.md`, `docs/specs/design/D439-pdca-process-defects.md`), 6 files, +268/−9 (candidate 5 files +220/−9 plus the 48-line process-defect spec); no push, no merge, worktree and branch retained. Issue closure: #505 **closed** after the commit — https://github.com/AlexeyShirshov/nextorm/issues/505 (state `CLOSED`, closure comment records the commit hash and CHECK round-3 acceptance).

Retrospective: recorded verbatim in §Lessons learned (`pdca-check` retrospective mode; completion signal `Retrospective complete`). Process-defect spec (ACT hygiene, not a product change): `docs/specs/design/D439-pdca-process-defects.md` in the lane worktree, committed with the candidate, key `505-MEMGATE` linked from §Defect history.

Limits and handoff: the MySQL/MariaDB/SQL Server dialect failures for the tested forms are pre-existing at baseline (diagnostic, confirmed) — not passing forms and not candidate regressions; no full-suite, release, or integrated-candidate pass is claimed. Next authorized action belongs to the collection driver (integration of done groups and the parent integration CHECK); this ACT does not merge group-3, push, or close any other item.

## Lessons learned

Retrospective recorded — `pdca-check` retrospective-mode report verbatim:

## ACT retrospective — #505

1. **Compatibility — test the boundaries of a shared guard before freezing the candidate.** The first candidate passed the focused SQLite tests but also rejected a working `SelectGroupHaving` shape that those tests did not cover. A paired baseline/candidate probe exposed the regression; the narrowed guard preserved that case while retaining the intended `SelectGroup` refusal. Next time, pair the reason-specific refusal test with exact-result controls for adjacent public paths reached by the same guard. The red/green pair proved the new refusal, not reproduction of the historical `$Limit` error.  
   **Evidence:** `rv1/check-report-1.md:9–19`, `rv1/corrective-round.md:9–58`.

2. **Live verification — distinguish endpoint readiness from provider behavior.** The `wslc.exe` vsock failure did not establish that the databases were unreachable. Authenticated fixture checks reached all five authorized endpoints, and matching baseline runs showed that the MySQL, MariaDB, and SQL Server failures were pre-existing for the tested forms—not passes or candidate regressions. Next time, establish readiness from the test process and compare failing cases against the pinned baseline by exact case and error, not by aggregate counts.  
   **Evidence:** `rv1/check-report-2.md:15–21`, `rv1/regather2-round2.md:117–197`.

3. **Evidence capture and resource controls — enforce the existing memory gate in the runner and record invocation details at launch.** One probe started at 2,583,764 kB, below the 2,621,440 kB threshold. Separately, missing exact arguments and timeout records forced reruns of otherwise useful corrective checks. The later runner checked memory before launch and logged arguments, limits, and exit status; the paired reruns and in-place comparison supplied evidence for the frozen candidate. Use that pattern from the first run.  
   **Evidence:** `.pdca/status/issue-505-2.md:125–126`, `rv1/regather2-round2.md:10–16,50–109`.

**Limits:** The historical `$Limit` failure was not reproduced. Only ClickHouse's exact server version was captured in the readiness evidence. The record does not establish a full-suite, release, or integrated-candidate result, an ACT commit, or issue closure. No terminal/STOP payload applies.

**Retrospective complete.** No new verification or attempt; counters unchanged (`N=2, r=1, n=2/3`). ACT recording remains pending.

Retrospective recorded: yes — persisted verbatim above in ACT finalization; completion signal is the report's `Retrospective complete`.

## Revision history

`none`

## Defect history

- `505-COMPAT` (high; confirmed by bounded re-gather round 1, `rv1/regather-round1.md` form C): the shared preparation guard refused the working `SelectGroupHaving` nested-captured-key form, outside the authorized #505 `SelectGroup` form. Observed at `r=1, n=1`; corrective fix applied at `r=1, n=2` (fix count 1): guard narrowed to the no-condition `SelectGroup` form (`rejectNestedCapturedMembers = _condition is null`). Evidence: `rv1/corrective-red.log` (Having fact red, exit 2), `rv1/corrective-green.log` (18/18 exit 0), `rv1/corrective-round.md`. Status: resolved — CHECK round 3 refuted on this candidate (prior defect was real, `rv1/corrective-red.log:2–20` exit 2; corrected candidate preserves that working SQLite case while retaining the authorized refusal); no further correction.
- `505-REPRO` (diagnostic, confirmed round 1, reconfirmed CHECK round 3): red/green pairs prove the guard, not a `$Limit` reproduction. Unchanged; not reclaimed in the corrective round.
- `505-TEST-BASELINE` (previously blocking; CHECK round 3 refuted for `n=2`): the in-place baseline comparison and recorded reruns close the existing-test integrity gap at `n=2` (one test file +141/−0, 12 baseline facts preserved plus six new facts, paired suites shapes 12→18, plan ownership 10/10 each, SQLite live oracles 9/9 each, extensions unit 159 passed plus the same named environment skip on both trees). Evidence: `rv1/regather2-baseline-diff.log:20–52`, `rv1/regather2-{baseline,candidate}-*.log`. Older runs' missing invocation and timeout details were not inferred. Observed at `r=1, n=1–2`; no fix count (evidence gap closed by re-gather, not a product fix); last outcome: refuted at CHECK round 3.
- `505-MEMGATE` (process finding, confirmed round 1): a candidate probe in bounded re-gather round 1 started at `MemAvailable` 2,583,764 kB, below the 2,621,440 kB gate (disclosed in `rv1/regather-round1.md` and §Progress log 2026-12-11T11:52:09Z). Observed at `r=1, n=1`; no product fix; the corrective round's build-capable starts were all at/above the gate (3,668,636–5,853,792 kB, `rv1/corrective-round.md`). Last recurrence/escalation: none recorded after round 1; prevention is the pre-build memory gate already in force. Spec: `docs/specs/design/D439-pdca-process-defects.md` (lane worktree group-3, committed with the accepted candidate in `f0e881a98ea6c4783d902ace000a1aef501f598f`).
- `505-SERVER-DIALECT` (diagnostic, confirmed CHECK round 3): pre-existing baseline dialect failures for the tested forms, not candidate regressions — MySQL and MariaDB each fail the same nested-key `HAVING` control with `Unknown column 'score'`; SQL Server fails the same three boolean-expression controls with `Incorrect syntax near '>'`. Paired baseline preservation runs also exited 2 with those same failures (PostgreSQL and ClickHouse 6/6 exit 0; MySQL/MariaDB 5/6 exit 2; SQL Server 3/6 exit 2 on the candidate). Evidence: `rv1/regather2-live-*-{readiness,scoped}.log`, `rv1/regather2-live-baseline-*-preservation.log`. Not an infrastructure exception and not a claim that those forms work; no fix in this item, no waiver.

## Changed files

- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md` → pinned item PLAN r1 (CRLF-normalized; sha256 recorded on the persisted CRLF file)
- `.pdca/status/issue-505-2.md` → this cycle record, created in item preparation (untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6-r2.md` → item #505 row updated in the same turn (status `pending`, plan_state `ready`, form `cycle`, contract `pdca`, overlay `pdca-dotnet`, cycle_id `2`, plan_revision `1`, baseline ref, plan artifact ref+sha256, footprint/uncertainty ref, predecessor requirements, status link); no other item rows touched
- `tests/nextorm.extensions.integration.tests/SelectGroup/SqliteSelectGroupExpressionShapesLiveTests.cs` (lane worktree group-3, uncommitted) → #505 regression facts (nested-captured key refused at preparation, incl. second-output variant; plain-Select parity; simple-capture key exact groups) + corrective facts (`SelectGroupHaving` nested-key binds exact groups; non-key nested output control; condition-only nested control) + `Threshold` holder (`MinRows` added in corrective round)
- `src/nextorm.extensions/SelectGroupExpressionAnalyzer.cs` (lane worktree group-3, uncommitted) → preparation refusal for nested captured members in inferred grouping keys (#505) + `NestedCapturedMemberFinder` + doc exception text; corrective narrowing via `rejectNestedCapturedMembers` parameter (step 3b only on that branch)
- `src/nextorm.extensions/SelectGroupComponent.cs` (lane worktree group-3, uncommitted) → XML-doc exception clauses for `SelectGroup` (nested-member refusal) / `SelectGroupHaving` (no longer lists it, corrective round); corrective `_condition is null` flag passed to the analyzer
- `docs/guide/05-grouping-and-aggregates.md`, `docs/ru/guide/05-grouping-and-aggregates.md` (lane worktree group-3, uncommitted) → nested-captured-member refusal listed among `QueryPreparationException` combinations (EN+RU), scoped to `SelectGroup` in the corrective round with `SelectGroupHaving` binding preserved noted
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-1.md` + `regather-round1.md` + regather logs (probe-baseline/candidate, shapes/planownership/extunits baseline+candidate) → CHECK report pinned verbatim (sha256 in §CHECK record) and bounded re-gather round 1 evidence; scratch worktrees `505-baseline`/`505-candidate-copy` under `nextorm-worktrees/milestone-1.1.6-r2/` (probe file there only, never in lane); no product files changed, lane diff unchanged (+123/-8)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/corrective-round.md` + corrective logs (`corrective-red.log`, `corrective-green.log`, `corrective-planownership.log`, `corrective-sqlite-live-oracles.log`, `corrective-extunits.log`, `corrective-wslc-ps.log`, builds) → corrective DO (n=2) evidence for defect 505-COMPAT; lane diff now +220/-9 (same 5 files), nothing staged/committed/pushed
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-2.md` (pinned verbatim, sha256 in §CHECK record) + `regather2-round2.md` + `regather2-run.py`/`regather2-baseline-diff.py`/`regather2-readiness.py` + round-2 logs (`regather2-baseline-diff.log`, baseline/candidate shapes+planownership+sqlite-oracles+extunits logs, `regather2-readiness.log`, `regather2-live-build.log`, per-provider readiness/scoped logs, baseline-preservation equivalence logs + `regather2-live-baseline-build.log`) → consolidated evidence gather round 2 (`505-test-baseline`, `505-live-<provider>`); scratch trees `505-r2-candidate` (lane patch applied, files byte-identical) + probe copy in `505-baseline` (probe-only, never in lane); lane diff unchanged (+220/-9, hash `21f37dab…`), no product change, nothing staged/committed/pushed
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-3.md` → CHECK round-3 report pinned verbatim (CRLF, sha256 in §CHECK record; verdict `accepted`, routing `CHECK → ACT`)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/retrospective-brief-505.md` + `.pdca/collection-milestone-1.1.6-r2/items/issue-505/check-58dcded2e3f66e2ffc23bf58db3b978843ad5520d29e7198b9fff5b47b185564.md` → ACT retrospective handoff packaged via `scripts/check_handoff.py retrospective` (complete `check.md` + complete ACT retrospective contract inlined by the script, no overlay proving sections; self-contained brief with frozen accepted candidate identity, criteria met, evidence refs, commit not yet made, counters and analysis-only instruction; sha256 in §Progress log, final line is the end marker)
- `docs/specs/design/D439-pdca-process-defects.md` (lane worktree group-3) → process-defect spec for key `505-MEMGATE` (ACT hygiene per project rule; linked from §Defect history; CRLF)
- ACT finalization commit `f0e881a98ea6c4783d902ace000a1aef501f598f` on `collection/milestone-1.1.6-r2/group-3` → the 5 candidate files above (previously recorded as uncommitted at DO time) plus the D439 spec, staged explicitly by path and committed in ACT; issue #505 closed after the commit (see §ACT record / §Git state)

## Git state

- status path: `.pdca/status/issue-505-2.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- plan artifact: `.pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md` — created this cycle · untracked, not staged
- batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` — modified this cycle (item #505 row only) · tracked state unchanged by this write
- in this dispatch: no staging, no commit, no push; no product files changed; DO not started; no worktrees or branches created; `.pdca/scripts/status_lint.py` already present byte-identical to the canonical helper, not recopied
- #459 hard constraint honoured: #459 not planned, executed, counted or modified here; the other flow's touched paths treated as foreign ownership
- lane candidate (this DO): worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3` on branch `collection/milestone-1.1.6-r2/group-3` at HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d` with the uncommitted 5-file diff above (+123/-8, CRLF-normalized); nothing staged, committed or pushed in this DO; the shared batch status was not written (row-update data returned to the driver)
- lane candidate (corrective DO, n=2): same worktree/branch/base, uncommitted 5-file diff now +220/-9 CRLF-clean (`git diff --check` silent, bare LF 0 in all 5 files); nothing staged, committed or pushed; batch status not touched; #459/foreign paths untouched
- round-2 gather (this dispatch): no product files changed; lane `git diff | sha256sum` unchanged (`21f37dab5f78a00412a10574283dc47a43430684af3cb1040b92ca883f8c51ac`); only `.pdca/**` evidence/status written in the main checkout; scratch worktrees `505-r2-candidate` + probe copy in `505-baseline` hold probe-only files; batch status not touched; nothing staged/committed/pushed; credentials from `/tmp/opencode/integration/nextorm-env.sh` only, never printed
- ACT preparation (this dispatch): only `.pdca/**` written in the main checkout — `check-report-3.md` pinned verbatim (CRLF, sha256 recorded in §CHECK record), retrospective brief + content-addressed retrospective handoff packaged, and this item status updated (§Current state → `ACT`, accepted scope, retrospective pending). No product files changed; frozen lane candidate remains uncommitted on `collection/milestone-1.1.6-r2/group-3` (commit not yet made); batch status not touched; issue not closed; nothing staged, committed, or pushed in this dispatch
- ACT finalization (this dispatch): lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/3` on `collection/milestone-1.1.6-r2/group-3` — CRLF normalization was a no-op on the accepted snapshot (tracked diff sha256 `21f37dab5f78a00412a10574283dc47a43430684af3cb1040b92ca883f8c51ac` unchanged, 5 files +220/−9); staged explicitly by path only (the 5 candidate files + `docs/specs/design/D439-pdca-process-defects.md`) and committed as `f0e881a98ea6c4783d902ace000a1aef501f598f` (`fix(extensions): refuse nested captured members in SelectGroup keys at preparation (#505)`, 6 files +268/−9); lane `git status --porcelain` clean after commit; no push, no merge, worktree and branch retained; #459/foreign paths untouched. Issue #505 closed after the commit: https://github.com/AlexeyShirshov/nextorm/issues/505 (state `CLOSED`). Batch status updated in the same turn (item #505 `done`/`finalized`, group 3 `done` not merged) — see batch §Progress log.

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-11T04:22:59Z | PLAN | revision r1 | attempt n=0 | plan ready (plan_state=ready); item preparation only, DO not started | .pdca/collection-milestone-1.1.6-r2/items/issue-505/plan.md sha256:09be9e987c2c5610dda10ce275c67eb2c9f524f4fba2adf97a9fc9880f909ec3
2026-12-11T04:30:00Z | DO | revision r1 | attempt n=1 | DO started in lane worktree group-3; regression tests for 505-1/505-2 written (red run pending memory gate) | tests/nextorm.extensions.integration.tests/SelectGroup/SqliteSelectGroupExpressionShapesLiveTests.cs
2026-12-11T05:17:31Z | DO | revision r1 | attempt n=1 | resource wait: MemAvailable 1383416 kB < 2621440 kB gate; first build cancelled by server restart; no build/test run yet | /proc/meminfo
2026-12-11T06:23:46Z | DO | revision r1 | attempt n=1 | red captured without fix (exit 2, 1 failed/14 passed), then green with fix (exit 0: shapes 15/15, extensions unit 96/96, SQLite sqlgen 16/16, SQLite live oracles 9/9; build 0 warnings); candidate frozen uncommitted (5 files +123/-8, CRLF-normalized) | .pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/test-red3.log, test-green.log, test-extensions-unit.log, test-sqlite-sqlgen.log, test-sqlite-live-oracles.log, build-green.log
2026-12-11T06:25:25Z | DO | revision r1 | attempt n=1 | CHECK handoff packaged via scripts/check_handoff.py (candidate mode; coder+dotnet sections via --section, nextorm-pdca sections verbatim in brief); receipt verified (sha256sum matches filename; final line is the end marker) | .pdca/collection-milestone-1.1.6-r2/items/issue-505/check-5379b3a41dc10ebcbd7c2667829ba6f38e9eacf0734ddbc5564e1100c49baea2.md sha256:5379b3a41dc10ebcbd7c2667829ba6f38e9eacf0734ddbc5564e1100c49baea2
2026-12-11T11:52:09Z | DO | revision r1 | attempt n=1 | bounded re-gather round 1 (505-guard-scope + 505-test-baseline), counters unchanged N=2 r=1 n=1/3: CHECK report pinned verbatim; live SQLite probe baseline vs candidate-copy — SelectGroupHaving nested-key form newly refused by candidate (corrective DO indicated, not fixed here), other forms unchanged; in-place suites shapes 12→15, PlanOwnership 10/10 both, extensions unit 159+1skip/160 both; lane diff hash unchanged 618d2d2b0500ad04d5e45e9de427e65c4aa873919d7a209cc98c349cbd7c6224; one candidate probe run started below memory gate (2583764 kB) — disclosed in regather-round1.md | .pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-1.md sha256:49853ce345d155119a1e3b4a2844da8b035a38a8c855c64f893605e8263f6e65, regather-round1.md sha256:78d37def52445ed6b650cbc54f213cef1ca6ece660a79f1bf8787387d16598cf
2026-12-11T12:05:13Z | DO | revision r1 | attempt n=2 | corrective DO for 505-COMPAT (CHECK -> DO increment): guard narrowed to plain SelectGroup form (rejectNestedCapturedMembers = _condition is null); red shapes exit 2 (Having nested-key fact threw guard exception; own control sum corrected 8->9), green shapes 18/18 exit 0, PlanOwnership 10/10, SQLite oracles 9/9, extensions unit 159+1skip/160 exit 0; all build-capable starts >= memory gate; wslc vsock failure recorded, non-SQLite not claimed; lane diff +220/-9 uncommitted | .pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/corrective-round.md, corrective-red.log, corrective-green.log, corrective-planownership.log, corrective-sqlite-live-oracles.log, corrective-extunits.log, corrective-wslc-ps.log
2026-12-11T12:06:09Z | DO | revision r1 | attempt n=2 | CHECK handoff packaged via scripts/check_handoff.py (candidate mode; coder+dotnet sections via --section, nextorm-pdca sections verbatim in brief); receipt verified (sha256sum matches filename; final line is the end marker); no verdict, no commit/push | .pdca/collection-milestone-1.1.6-r2/items/issue-505/check-44451be0d8f34076e40f4a00566d9090f0beab457d258de056d5a4a97582f473.md sha256:44451be0d8f34076e40f4a00566d9090f0beab457d258de056d5a4a97582f473
2026-12-11T12:28:10Z | DO | revision r1 | attempt n=2 | consolidated evidence gather round 2 (505-test-baseline + 505-live-<provider>), counters unchanged N=2 r=1 n=2/3, no product change: CHECK report pinned verbatim; n=2 baseline comparison additions-only +141/-0 (12->18 facts, no fixture/config change), in-place suites identical baseline vs candidate (shapes 12 vs 18, PlanOwnership 10/10, oracles 9/9, extunits 159+1skip/160); live readiness 1/1 all five providers, scoped refusal passed all five, preservation full on PG/ClickHouse, baseline-identical dialect failures on MSSQL/MySQL/MariaDB reproduced at baseline; lane diff hash unchanged | .pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-2.md sha256:df8a573073c13063927c654b6afa5db12a7864a1683a681f262d6069bbc09cac, regather2-round2.md sha256:6bb19670e0b22425e699ee36283e8a622abdd826f259de3c8df69df4e9bbd874
2026-12-11T12:33:36Z | ACT | revision r1 | attempt n=2/3 | ACT preparation (not finalized): CHECK round-3 report pinned verbatim (verdict accepted, routing CHECK -> ACT, matrix all met), defect history updated (505-COMPAT resolved/refuted, 505-TEST-BASELINE refuted, 505-MEMGATE process finding recorded, 505-SERVER-DIALECT baseline failures recorded); retrospective handoff packaged via scripts/check_handoff.py retrospective (complete check.md + ACT retrospective contract inlined, no overlay sections), receipt verified; item Current state advanced DO -> ACT (accepted scope, retrospective pending, commit not yet made); counters unchanged N=2 r=1 n=2/3, no attempt consumed, no commit/close/push/batch-status touch | .pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/check-report-3.md sha256:d29873b38118cf0663a707c9e79529c69090c9911e887ce8bb667cb549ca827d, .pdca/collection-milestone-1.1.6-r2/items/issue-505/check-58dcded2e3f66e2ffc23bf58db3b978843ad5520d29e7198b9fff5b47b185564.md sha256:58dcded2e3f66e2ffc23bf58db3b978843ad5520d29e7198b9fff5b47b185564
2026-12-11T12:36:41Z | ACT | revision r1 | attempt n=2 | ACT finalized accepted/done (EXIT): retrospective recorded verbatim in Lessons learned; process-defect spec D439 for 505-MEMGATE created in lane and linked from Defect history; accepted snapshot CRLF-normalized (no-op, diff hash unchanged), staged explicitly by path (5 candidate files + D439 spec) and committed f0e881a98ea6c4783d902ace000a1aef501f598f on collection/milestone-1.1.6-r2/group-3 (no push, no merge, worktree/branch retained); issue #505 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/505; counters unchanged N=2 r=1 n=2/3, ACT consumed no attempt | .pdca/status/issue-505-2.md, docs/specs/design/D439-pdca-process-defects.md in lane commit f0e881a98ea6c4783d902ace000a1aef501f598f
