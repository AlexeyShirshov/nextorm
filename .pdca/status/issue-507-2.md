# Cycle status: issue-507 / cycle 2

## Current state

- task: `issue-507` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: whole defect #507 (`new DateTime(2024, 1, x.Id % 2 + 1)` in a SQL projection, day argument row-dependent, SQLite mandatory case) · status path: `.pdca/status/issue-507-2.md`
- goal: проекция из #507 либо корректно транслируется в валидное диалектное выражение построения даты, либо явно отклоняется на этапе preparation (`NotSupportedException`) вместо выдачи невалидного SQL — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (a completed record keeps its last real phase `ACT` plus the final outcome; neither adds a phase)
- act_preparation: ACT finalized — CHECK round 2 `accepted`, retrospective recorded in §Lessons learned, accepted candidate committed in the lane worktree and issue #507 closed (see §ACT record / §Git state) · counters `N=2` · `r=1` · `n=1/3` unchanged — ACT consumed no attempt
- plan_state: `ready` (plan readiness, not approval/completion) · status: `done` · disposition: `finalized`
- contract: `pdca` · overlay: `pdca-dotnet` (coder+.NET; project overlay `nextorm-pdca` applies)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- collection: `milestone-1.1.6-r2` · batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` · evidence root: `.pdca/collection-milestone-1.1.6-r2/rv1/`
- estimated write surface (candidate/uncertain): projection SQL preparation path for unsupported constructor forms (expression translation/refusal at preparation; SQLite projection path; projection tests); candidate only, does not prescribe implementation
- predecessor requirements: none known (#504 referenced only as an analogous defect class, its result not required)
- source: collection input item #507 in `.pdca/status/collection-milestone-1.1.6-r2.md` (§Input, `### issue-507`) · context refs: `.pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md`
- criteria: `RUN-01`, `RUN-02`, `RUN-03`, `507-01` — exact text in §PLAN record `r1` (source: `.pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md`), not retyped here

## Original task

Exact accessible reference: `.pdca/status/collection-milestone-1.1.6-r2.md` §Input, subsection `### issue-507` (input item #507) — the verbatim brief lives there and is not rewritten here.

Orientation excerpt only: [#507](https://github.com/AlexeyShirshov/nextorm/issues/507) — "new DateTime(...) в проекции рендерит невалидный SQL вместо трансляции или отказа на preparation"

## PLAN record

### r1

Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md", "sha256": "bc6d839ce7811053ddfb32434b2c976953d094a43924d333719b075d3c6481d5"}

Complete PLAN text verbatim (the pinned artifact above, CRLF-normalized on disk):

````markdown
## ITEM PLAN — [#507](https://github.com/AlexeyShirshov/nextorm/issues/507)

**Форма:** `cycle`. Известен ограниченный способ устранить дефект на границе подготовки SQL-проекции: неподдерживаемую форму можно отклонить там, не исследуя общую поддержку конструкторов дат. Объём ограничен формой из #507; конкретный вариант исправления PLAN не выбирает.

**Скиллы:** `pdca-dotnet` (наследует `pdca-coder`) и проектный оверлей `nextorm-pdca`.

**Исходная задача, дословно:** «pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459»  
**Указание о запуске, дословно:** «скилы и агенты обновлены, запускай новый прогон»

**Область входа:** #507 целиком — SQL-проекция с `new DateTime(2024, 1, x.Id % 2 + 1)`, где аргумент дня зависит от строки. SQLite — обязательный случай из задачи. Общая поддержка других конструкторов дат и исправление соседних issues в объём не входят.

**Запрошенный и передаваемый результат:** проекция из #507 либо корректно транслируется, либо явно отклоняется на этапе preparation вместо выдачи невалидного SQL.

### Критерии

**Критерии пользователя, дословно (`RUN-01`–`RUN-03` по порядку):**
- autonomous mode (no routine approvals/questions)
- autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user)
- scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch)

**`507-01` — критерий PLAN из раздела «Ожидаемое поведение» #507.** Для проекции из задачи, в том числе на SQLite, допустим один из двух исходов:
- Запрос транслируется в валидное диалектное выражение построения даты и для каждой строки с допустимыми аргументами возвращает `Day`, соответствующий результату указанного конструктора `DateTime`.
- Если форма не поддерживается, preparation завершается `NotSupportedException` до выдачи или отправки SQL для этого запроса.

Невалидный подготовленный SQL и ошибка синтаксиса от СУБД вместо отказа на preparation не принимаются. Реализовывать оба исхода не требуется.

### Ограничения и совместимость

**`RUN-459` — обязательное ограничение, дословно:**
> #459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run.

- **Снимок и baseline:** `/home/alex/sources/nextorm`, ветка `1.1.6` @ `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; baseline — тесты, существовавшие на этом снимке при старте прогона. Режим по умолчанию — `backward-compatible`. #507 разрешает изменить только описанное ошибочное поведение в пределах `507-01`; иных изменений публичного контракта или отказа от совместимости с исходными тестами пользователь не разрешал.
- Действуют ограничения проекта: warnings-as-errors, CRLF, версии пакетов в `Directory.Packages.props`, codegraph-first, ignore-aware поиск, FluentAssertions, одна сборка затронутых проектов без solution-wide inner loop, порог `MemAvailable ≥ 2621440 kB` и переданные лимиты сборки. Для затронутых SQL-путей обязательно живое интеграционное подтверждение; серверный доступ ограничен существующими локальными инстансами, секреты не выводятся. EN+RU документация обязательна только при применимом изменении публичного API или новой возможности.
- Коммиты разрешены только в рамках веток коллекции и её интеграции, без push и без включения посторонних изменений. Если появятся согласованные срезы, они остаются в milestone `1.1.6`.

### Зависимости, риски и завершение

Явных зависимостей нет: #504 упомянут как аналог класса дефекта, его результат не требуется. Для определения контракта вводных достаточно. Фактический охват общего пути трансляции, отсутствие пересечений с чужими изменениями и готовность требуемых сред не подтверждены; это риски для совместимости и подтверждения результата, а не основания расширять объём.

Закрытие #507 допустимо только после whole-task `CHECK PASS` и ACT-коммита. Если в пределах разрешённого цикла нельзя изолировать правку от чужих путей, сохранить обязательную совместимость или подтвердить обязательный критерий, завершение — без PASS и без закрытия issue. Готовность правки не заменяет подтверждение результата.

**Передача в DO:** неизменённый бриф #507 и этот план целиком — по ссылке, с `507-01`, критериями запуска, границами и запретами. Способ реализации и проверки не фиксируется.
````

## Approval record

`not applicable: autonomous mode` — no routine plan approval; no pending approval ref opened.

## DO result

Candidate ready for CHECK (attempt `n=1`). Chosen permitted outcome for `507-01`: **translation** — a row-dependent `new DateTime(year, month, day)` (3 `int` args, at least one referencing the query parameter) renders via the dialect hook `ISqlDialect.MakeDateFromParts` (`src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs`, `VisitNew`, after the constant-fold branch; param-mode visits the three arguments, render mode sets the column-alias need and appends the dialect expression). Other row-dependent `DateTime` constructor shapes throw `NotSupportedException` at preparation; a dialect without `SupportsDateArithmetic` likewise refuses. Constant constructors keep the existing parameter-fold path unchanged. No other date-constructor types touched.

- Candidate: worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/5`, branch `collection/milestone-1.1.6-r2/group-5`, HEAD `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d` (unchanged; changes uncommitted). Diff stat: `src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs | 37 ++++++++++++++++++++++` (1 file, +37) plus one new untracked test file. Both files CRLF-normalized before the frozen builds.
- Regression (red→green): `tests/nextorm.integration.tests/Sqlite/Projection/Issue507DateTimeConstructorProjectionTests.cs` — fact 1 projects `Day = new DateTime(2024, 1, x.Id % 2 + 1)` over seeded SQLite ids 1..4 expecting days 2,1,2,1; fact 2 (added after the first green, guard for the refusal branch) pins `new DateTime((long)x.Id)` → `NotSupportedException` with the `new DateTime(year, month, day)` message fragment (FluentAssertions only).
- Declared criterion status `507-01`: **implemented; SQLite live-verified** (translation branch). Server-provider live runs were not executed in DO; the same pre-existing `MakeDateFromParts` hook per dialect is already live-covered by existing `date_from_parts` facts (e.g. SQLite `SqliteStep4BuiltinFunctionTests.DateFromParts_ShouldExecuteOnSqlite`, Postgres/MySQL/SQLServer/ClickHouse suites) — CHECK may request a bounded re-gather per provider if its method needs it. No other declared gap.

Runs (all logs under `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/`; builds gated on `MemAvailable ≥ 2621440 kB` immediately before each, values in logs; build caps `DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0`, `--disable-build-servers -m:2`; test caps `DOTNET_GCHeapHardLimit=0x80000000 DOTNET_gcServer=0`, `timeout 600`):

- `run-01-build-red` — `dotnet build tests/nextorm.integration.tests/nextorm.integration.tests.csproj -c Debug --disable-build-servers -m:2` → rc=0, 0 warnings/0 errors (MemAvailable 6928624 kB).
- `run-02-test-red` — `dotnet test tests/nextorm.integration.tests/nextorm.integration.tests.csproj -c Debug --no-build --filter "FullyQualifiedName~Issue507DateTimeConstructorProjectionTests"` → rc=2, selected 1/1, failed 1 with `Microsoft.Data.Sqlite.SqliteException: SQLite Error 1: 'near "(": syntax error'` (the #507 symptom, pre-fix).
- `run-03-build-green` — same build after the fix → rc=0, 0/0.
- `run-04-test-green` — same test filter → rc=0, selected 1, passed 1.
- `run-05-build-final` — integration build after adding guard fact 2 → rc=0, 0/0 (MemAvailable 3901036 kB).
- `run-06-test-507-final` — Issue507 filter → rc=0, selected 2, passed 2.
- `run-07-test-step4builtins` — `--filter "FullyQualifiedName~SqliteStep4BuiltinFunctionTests"` → rc=0, selected 14, passed 14.
- `run-08-build-sqlite-tests` / `run-09-test-sqlite-literal` — build `tests/nextorm.sqlite.tests` rc=0; `--filter "FullyQualifiedName~DateTimeConstructorLiteral_ShouldBindAsParameterNotConcatenate"` rc=0, selected 1, passed 1 (existing constant-fold behaviour preserved).
- `run-10-build-core-tests` / `run-11-test-conventions` — build `tests/nextorm.core.tests` rc=0; `--filter "FullyQualifiedName~AssertionStyleTests|FullyQualifiedName~IntegrationSuiteScopingTests"` rc=0, selected 4, passed 4.

Evidence root: `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/` (run-01…run-11 logs). DO issued no verdict; CHECK not run.

**Re-gather round 1** (CHECK-directed, evidence only; counters unchanged `N=2`, `r=1`, `n=1/3`; no product change; SQLite checks not repeated). CHECK report persisted verbatim: `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-1.md` sha256 `938f4d6f01bc5c845c2424456948903e33f673e7a973588d12369a2e4edb3e28` (see §CHECK record). Action `507-live-{provider}`: temporary probe classes (`rg1-probe-integration-tests.cs.txt` sha256 `5b211aeadd37df390efa7cd4a75ea4b5d8647101d894bb11b4aa6ec41ac8204c`, created in the candidate tree for the runs and deleted after; runner `rg1-live.py`, credentials only from `/tmp/opencode/integration/nextorm-env.sh` via env, never printed) executed the exact #507 fact (`Day = new DateTime(2024, 1, x.Id % 2 + 1)`, ids 1..4 expecting days 2,1,2,1) live — one native xUnit method per provider, each `Total: 1, Failed: 0`, exit 0: PostgreSQL `NextORM.Integration.Tests.PostgresIssue507RegatherProbeTests.DateTimeConstructor_RowDependentDay_ShouldReturnTheConstructedDatePerRow` (`rg1-live-pg-01.log`, :5433); SQL Server `SqlServerIssue507RegatherProbeTests.…` (`rg1-live-ss-01.log`, :41433); MySQL `MySqlIssue507RegatherProbeTests.…` (`rg1-live-my-01.log`, :3307, env-configured database `nextorm`); MariaDB `MariaDbIssue507RegatherProbeTests.…` (`rg1-live-md-01.log`, :3308); ClickHouse `ClickHouseIssue507RegatherProbeTests.…` (`rg1-live-ch-01.log`, :8123 db `nextorm_test`). Translation branch taken on every provider (both parities returned the constructed dates); no `NotSupportedException` refusal observed. Builds: probe build `rg1-build-01.log` rc=0 0/0, candidate-only rebuild after probe deletion `rg1-build-02-candidate.log` rc=0 0/0; memory gate readings (MemAvailable kB) 4072828 before probe build, 5868816–6169012 before live runs/rebuild, all ≥ 2621440. Action `507-baseline-footprint` (`rg1-baseline-footprint.log`, comparison result only, no diffs): candidate vs baseline `a4fd5d69…` = tracked `src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs` (+37) + new untracked Issue507 test only; no existing test file modified and no fixture/helper/configuration path touched; existing-coverage pointers run-07/run-09/run-11 stand (inputs unchanged). #459 intersection: EMPTY against the foreign flow's uncommitted paths; the only committed-branch overlap since merge-base `b0748477…` is the shared `BaseExpressionVisitor.cs` itself (changed on the #459 branch by `9610e950` in its separate worktree, never written by this round). Frozen candidate restored byte-identical: tree shows only the two candidate paths (sha256 `BaseExpressionVisitor.cs` `1806c418…`, Issue507 test `3cc6f976…`); nothing staged/committed/pushed.

## CHECK record

Verdict: `not accepted` (counters unchanged: `N=2`, `r=1`, `n=1/3`; bounded re-gather round 1 directed, evidence only, no product change). Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-1.md", "sha256": "938f4d6f01bc5c845c2424456948903e33f673e7a973588d12369a2e4edb3e28"}

Round 2 re-CHECK verdict: `accepted` (counters unchanged: `N=2`, `r=1`, `n=1/3`; route CHECK → ACT for the accepted group-5 candidate; no correction or further evidence gathering required). Pinned: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-2.md", "sha256": "2aa19365dd84a731f03d3e2b613773efec60a40250a14dae840271130a9e626a"}

Matrix summary (round 2): `507-01` `met` (SQLite red exit 2 → green 1/1 → frozen 2/2; PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse each 1/1 exit 0 with days 2,1,2,1 for ids 1..4); `RUN-01` `met`; `RUN-02` `met` (autocommit authorized, push not authorized; ACT commit still pending); `RUN-03` `met`; `RUN-459` `met` (empty intersection with #459 uncommitted paths). Both round-2 findings `refuted` (see §Defect history); high confidence within #507 only — general date-constructor support, integrated result and collection completeness not confirmed; closure only after the ACT commit.

## ACT record

accepted / EXIT — whole item #507 accepted and closed in ACT on the frozen candidate, after independent CHECK round 2 (`accepted`; pinned {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-2.md", "sha256": "2aa19365dd84a731f03d3e2b613773efec60a40250a14dae840271130a9e626a"}; criteria outcome: `507-01`, `RUN-01`, `RUN-02`, `RUN-03`, `RUN-459` `met` — see §CHECK record matrix summary and recorded limits). Counters unchanged: `N=2`, `r=1`, `n=1/3`; ACT consumed no attempt and changed no accepted product/test bytes (CRLF normalization before staging was a no-op on both candidate files: already CRLF-only, sha256 unchanged; staged diff +83 insertions, 0 deletions).

Commit (ACT finalization, lane worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/5`, branch `collection/milestone-1.1.6-r2/group-5`, base `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`): `640451c06f481310a614b1df9cf927e15e635cd4` — `fix(core): translate row-dependent DateTime constructor in projection (#507)`; staged explicitly by path only (`src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs`, `tests/nextorm.integration.tests/Sqlite/Projection/Issue507DateTimeConstructorProjectionTests.cs`), 2 files, +83 lines; no push, no merge, worktree and branch retained. Note: `BaseExpressionVisitor.cs` is also touched by the already-committed #506 on group-4 — an ordinary merge risk for the integration barrier, not a reason to change this commit. Issue closure: #507 **closed** after the commit — https://github.com/AlexeyShirshov/nextorm/issues/507 (state `CLOSED`, closure comment records the commit and CHECK round-2 acceptance).

Retrospective: recorded verbatim in §Lessons learned (`pdca-check` retrospective mode; completion signal «ретроспективный анализ завершён»). Remaining limits stand as CHECK recorded them: high confidence within #507 only; the verdict does not confirm general date-constructor support, the integrated result or collection completeness; #459 remains excluded.

## Lessons learned

Retrospective recorded — `pdca-check` retrospective-mode report verbatim:

## Ретроспектива ACT — #507

1. **Регрессия.** Точный сценарий на SQLite воспроизвёл исходную синтаксическую ошибку до правки; после неё тест прошёл, а на замороженном кандидате прошли оба теста, включая проверку отказа для неподдерживаемой формы. Для подобных исправлений стоит сохранять исходный сценарий как тест «красный → зелёный», а отказ проверять отдельно. Доказательства: `rv1/run-02-test-red.log`, `run-04-test-green.log`, `run-06-test-507-final.log`.
2. **Охват проверки.** В первом пакете не было живых прогонов новой проекции на пяти затронутых серверных диалектах. Тесты существующего `date_from_parts` проверяли общий механизм, но не новый вход через конструктор. В следующий раз при изменении общего транслятора стоит собрать живые прогоны точного сценария на затронутых диалектах до первого CHECK. Здесь один досбор закрыл пробел без изменения кандидата, повторного прогона SQLite или расходования попытки. Доказательства: `rv1/check-report-1.md:14–19`, `check-report-2.md:7,17`, `rg1-live-{pg,ss,my,md,ch}-01.log`.
3. **Изоляция параллельной работы.** Отдельный worktree помог изолировать правку, но сам по себе не доказал соблюдение границы #459. Сравнение показало пустое пересечение с незакоммиченными путями #459 и отдельно выявило совпадение относительного пути с уже закоммиченной правкой в другом worktree. Для параллельных задач стоит включать такое сравнение в первый пакет доказательств и не смешивать эти два вида пересечения. Доказательства: `rv1/check-report-1.md:12,17`, `rg1-baseline-footprint.log:50–72`.

**Пределы.** Выводы относятся к сценарию #507, не к общей поддержке конструкторов дат или результату интеграции коллекции. На момент передачи ACT-коммита и закрытия issue ещё не было. Исход CHECK раунда 2 не пересматривался; `N=2`, `r=1`, `n=1/3` не изменились.

**Сигнал завершения:** ретроспективный анализ завершён; отчёт готов к сохранению в `## Lessons learned`.

## Revision history

`none`

## Defect history

- `issue-507-datetime-ctor` | r1/n1 | 1 | rv1 run-02 (red, rc=2, SqliteException near "(") → run-06 (green, rc=0); rg1-live-{pg,ss,my,md,ch}-01.log each 1/1 exit 0 | no recurrence; CHECK round 2 finding High `refuted` (defect recurrence · `507-01`) — original SQLite failure confirmed on baseline, not repeated after fix; five-server-path gap from round 1 closed by live runs (rv1/check-report-2.md)
- `issue-507-compatibility-459-boundary` | r1/n1 | 0 (evidence only) | rv1/rg1-baseline-footprint.log:3–21,50–72; rv1/run-07 (14/14), run-09 (1/1), run-11 (4/4) | CHECK round 2 finding High `refuted` (compatibility / #459 boundary) — one product edit + one new test file vs baseline `a4fd5d69…`, existing tests/fixtures/helpers/config unchanged, #459 uncommitted-path intersection empty; no corrective DO (rv1/check-report-2.md)

## Changed files

- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md` → pinned item PLAN r1 (CRLF-normalized; sha256 recorded on the persisted CRLF file)
- `.pdca/status/issue-507-2.md` → this cycle record, created in item preparation (untracked, not staged)
- `.pdca/status/collection-milestone-1.1.6-r2.md` → item #507 row updated in the same turn (status `pending`, plan_state `ready`, form `cycle`, contract `pdca`, overlay `pdca-dotnet`, cycle_id `2`, plan_revision `1`, baseline ref, plan artifact ref+sha256, footprint/uncertainty ref, predecessor requirements, status link); no other item rows touched
- `src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs` → `VisitNew`: translate row-dependent `new DateTime(year, month, day)` via `MakeDateFromParts`; refuse other row-dependent `DateTime` shapes / no-date-arithmetic dialects with `NotSupportedException` (worktree group-5; committed in ACT finalization `640451c06f481310a614b1df9cf927e15e635cd4` on `collection/milestone-1.1.6-r2/group-5`)
- `tests/nextorm.integration.tests/Sqlite/Projection/Issue507DateTimeConstructorProjectionTests.cs` → new SQLite live regression + refusal guard facts (worktree group-5; committed in ACT finalization `640451c06f481310a614b1df9cf927e15e635cd4`)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/run-01…run-11*.log` → DO build/test evidence logs
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-1.md` → CHECK report round 1 persisted verbatim (CRLF; sha256 in §CHECK record)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-2.md` → CHECK report round 2 (`accepted`) persisted verbatim (CRLF; sha256 in §CHECK record)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/retrospective-brief-507.md` → ACT retrospective brief (frozen accepted result, evidence refs, counters; analysis-only)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/check-16d382dc67e8f1c67a3e80db2b51fa56f9755859535a0596ba49cedae3fc8df5.md` → ACT retrospective handoff materialized via check_handoff.py retrospective (complete check.md + ACT retrospective contract inline)
- `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-*.log`, `rg1-live.py`, `rg1-footprint.py`, `rg1-probe-integration-tests.cs.txt` → re-gather round 1 evidence (live-provider probes, builds, baseline/#459 footprint comparison, runner scripts, temporary probe source)
- temporary probe file `tests/nextorm.integration.tests/CrossProvider/Issue507RegatherProbeTests.cs` (worktree group-5) → created for re-gather runs only, deleted after; final tree equals the frozen candidate

## Git state

- status path: `.pdca/status/issue-507-2.md` — created this cycle · untracked (durable on disk, not committed)
- baseline: `1.1.6 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`
- plan artifact: `.pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md` — created this cycle · untracked, not staged
- batch status: `.pdca/status/collection-milestone-1.1.6-r2.md` — modified this cycle (item #507 row only) · tracked state unchanged by this write
- in this dispatch: no staging, no commit, no push; no product files changed; DO not started; no worktrees or branches created; `.pdca/scripts/status_lint.py` already present, not recopied
- DO update (group-5 lane): product/test changes live only in worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/5` on `collection/milestone-1.1.6-r2/group-5` @ `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`, uncommitted (`M src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs`, `?? tests/.../Issue507DateTimeConstructorProjectionTests.cs`); this status file modified in main checkout (untracked); evidence logs under `.pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/`; shared batch status NOT written by DO; nothing staged/committed/pushed
- #459 hard constraint honoured: #459 not planned, executed, counted or modified here; the other flow's touched paths treated as foreign ownership
- re-gather round 1: temporary probe deleted, candidate-only rebuild rc=0 (`rg1-build-02-candidate.log`); worktree `git status` shows only the two frozen candidate paths, HEAD still `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; #459 worktree observed read-only (git status/diff/log) and never written; nothing staged/committed/pushed in either tree; shared batch status not written (row-update data returned to the driver: item `issue-507` stays `in-progress`, counters unchanged)
- ACT preparation (CHECK round 2 `accepted`): check-report-2 persisted and retrospective handoff packaged only; candidate remains uncommitted in group-5 worktree @ `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`; no staging, no commit, no push, no issue closure; batch status untouched
- ACT finalization: commit `640451c06f481310a614b1df9cf927e15e635cd4` on `collection/milestone-1.1.6-r2/group-5` (2 item files staged explicitly by path, +83 insertions, 0 deletions; CRLF normalization no-op, hashes unchanged; worktree clean after commit, branch/worktree retained, no push, no merge); issue #507 **CLOSED** — https://github.com/AlexeyShirshov/nextorm/issues/507; batch status updated same turn (item `done`/`finalized`, group 5 `done` not merged); `BaseExpressionVisitor.cs` overlap with already-committed #506 on group-4 recorded as integration-barrier merge risk, unchanged here; #459 and foreign worktrees untouched

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-11T04:25:43Z | PLAN | revision r1 | attempt n=0 | plan ready (plan_state=ready); item preparation only, DO not started | .pdca/collection-milestone-1.1.6-r2/items/issue-507/plan.md sha256:bc6d839ce7811053ddfb32434b2c976953d094a43924d333719b075d3c6481d5
2026-12-11T06:09:52Z | DO | revision r1 | attempt n=1 | DO started; regression test authored first (red run pending build); lane worktree group-5 @ a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | tests/nextorm.integration.tests/Sqlite/Projection/Issue507DateTimeConstructorProjectionTests.cs
2026-12-11T06:49:52Z | DO | revision r1 | attempt n=1 | red: build rc=0 (run-01), test rc=2 selected 1 failed 1 SqliteException near "(" (run-02); fix in BaseExpressionVisitor.VisitNew; green: build rc=0 (run-03, run-05), test rc=0 selected 2 passed 2 (run-06); adjacent Step4 rc=0 14/14 (run-07); sqlite literal rc=0 1/1 (run-09); conventions rc=0 4/4 (run-11); candidate frozen, CRLF, uncommitted | .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/run-01…run-11 logs
2026-12-11T07:45:01Z | DO | revision r1 | attempt n=1 | CHECK handoff materialized via check_handoff.py (candidate) + CRLF-normalized, receipt verified | .pdca/collection-milestone-1.1.6-r2/items/issue-507/check-933500436f8538ce8d7a8a0d09af70595b502bb8d3c4795ae69e092a90a72b93.md sha256:933500436f8538ce8d7a8a0d09af70595b502bb8d3c4795ae69e092a90a72b93
2026-12-11T08:12:53Z | CHECK | revision r1 | attempt n=1 | CHECK report round 1 recorded verbatim (verdict not accepted; counters unchanged N=2 r=1 n=1/3; bounded re-gather round 1 directed) | .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-1.md sha256:938f4d6f01bc5c845c2424456948903e33f673e7a973588d12369a2e4edb3e28
2026-12-11T08:12:53Z | DO | revision r1 | attempt n=1 | Re-gather round 1 complete (evidence only, no product change): live #507 projection passed 1/1 exit 0 on PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse (days 2,1,2,1); baseline/#459 footprint comparison recorded (no uncommitted-path intersection); temporary probe deleted, candidate-only rebuild rc=0, frozen tree restored | .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-live-pg-01.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-live-ss-01.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-live-my-01.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-live-md-01.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-live-ch-01.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-baseline-footprint.log .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/rg1-build-02-candidate.log
2026-12-11T08:17:38Z | ACT | revision r1 | attempt n=1 | ACT preparation, N=2 r=1 n=1 unchanged (no attempt consumed): CHECK round-2 report persisted verbatim (verdict accepted; 507-01/RUN-01/RUN-02/RUN-03/RUN-459 met; both findings refuted/resolved); phase DO→ACT, record open, accepted scope frozen uncommitted (no commit/close yet); retrospective handoff packaged via check_handoff.py retrospective; no product changes, batch status untouched | .pdca/collection-milestone-1.1.6-r2/items/issue-507/rv1/check-report-2.md sha256:2aa19365dd84a731f03d3e2b613773efec60a40250a14dae840271130a9e626a, .pdca/status/issue-507-2.md, .pdca/collection-milestone-1.1.6-r2/items/issue-507/check-16d382dc67e8f1c67a3e80db2b51fa56f9755859535a0596ba49cedae3fc8df5.md sha256:16d382dc67e8f1c67a3e80db2b51fa56f9755859535a0596ba49cedae3fc8df5
2026-12-11T08:20:15Z | ACT | revision r1 | attempt n=1 | ACT finalized accepted/done, N=2 r=1 n=1/3 unchanged: retrospective recorded verbatim in Lessons learned; accepted candidate committed 640451c06f481310a614b1df9cf927e15e635cd4 on collection/milestone-1.1.6-r2/group-5 (2 item files staged explicitly, no push/merge); issue #507 closed; batch status updated same turn (item done/finalized, group 5 done not merged) | 640451c06f481310a614b1df9cf927e15e635cd4, https://github.com/AlexeyShirshov/nextorm/issues/507, .pdca/status/issue-507-2.md
