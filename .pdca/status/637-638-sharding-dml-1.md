# Collection status: 637-638-sharding-dml / cycle 1

- collection-id: `637-638-sharding-dml`
- form: collection
- mode: autonomous
- specialized skill: `pdca-dotnet` (includes `pdca-coder`), project overlay `nextorm-pdca`; entry PLAN selected contracts `pdca-collection`, specialization `pdca-dotnet`
- plan_cap: 4
- lane_cap: 4
- cap_reason: отсутствует — lane_cap=4, подтверждённого ограничения нет
- integration mode: Git
- evidence_root: `.pdca/637-638-sharding-dml/rv1/` (attempts under `attempts/`)
- status path: `.pdca/status/637-638-sharding-dml-1.md` · absolute: `/home/alex/sources/nextorm-worktrees/collection-637-638/integration/.pdca/status/637-638-sharding-dml-1.md`
- baseline branch: `1.2.3`
- baseline ref: `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53`
- DO-start baseline (re-verified): actual `1.2.3` HEAD in main checkout `/home/alex/sources/nextorm` re-read at allocation = `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53`, identical to the recorded baseline; alignment/rebase not needed; integration tip at allocation `bb65691cb7e78b27da4eeed83146ce83c2c4ccba`; group branches fork from that tip
- integration worktree: `/home/alex/sources/nextorm-worktrees/collection-637-638/integration` · branch: `collection/637-638/integration`

## Current state

- task: `637-638-sharding-dml` · form: `collection` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1` (collection counters; каждый item также `N=1` · `r=1` · `n=1`; item-638: DO round 0 + rg2/rg3 evidence-only re-gathers, CHECK-3 `accepted` по handoff r3, CHECK → ACT, ACT closed/completed after retrospective; item-637 DO завершён (candidate `21ae3f16b9c747685e12a332e5d132ec89c93ad4`), CHECK-1 `not accepted` (evidence-only), re-gather in progress)
- scope: два независимо принимаемых item — item-637 (#637) и item-638 (#638); scheduler PLAN после ALL-barrier определил group-1=[item-637] и group-2=[item-638] без рёбер DAG · status path: `.pdca/status/637-638-sharding-dml-1.md`
- goal: локальная collection-ветка с автокоммитами с обеими возможностями — типизированный UPDATE по всем или выбранным бакетам и типизированный INSERT смешанных строк, с ограниченным параллелизмом между физическими шардами — §PLAN record и §Original task авторитетны
- phase: `DO` (collection; item-638 ACT closed/completed after retrospective, outcome accepted preserved; item-637 re-gather in progress) · record: `open` (collection; item-638 record completed) · outcome: `pending` (collection не финализирована; item-637 не terminal, интеграция и GIT не выполнены)
- next allowed step: item-637 re-gather продолжается параллельно до terminal item-637; integration — только после terminal обеих lanes (group-2 пока `pending` merge, не `merged`); collection retrospective — `pending` на закрытии collection
- source: ORIGINAL TASK verbatim в §Original task; item briefs verbatim там же; entry PLAN, item PLANs и scheduler (schedule) PLAN — immutable refs в §PLAN record
- context refs: loaded pdca base `/home/alex/.agents/skills/pdca`; `pdca-collection` `/home/alex/.agents/skills/pdca-collection/SKILL.md`; repo `/home/alex/sources/nextorm` (main checkout, branch `1.2.3`, clean at pinning); worktrees root `/home/alex/sources/nextorm-worktrees/`
- criteria: per-item критерии в immutable item PLAN originals (item-637: `U637`, `P637`, `COMPAT`, `LIVE`, `DOC`, `GIT`; item-638: `I638`, `P638`, `COMPAT`, `LIVE`, `DOC`, `GIT`; collection: также `P637`/`P638` по каждой операции отдельно) — exact text в §PLAN record refs, не перепечатаны здесь

### Collection batch

- ALL-barrier: пройден — entry PLAN ready; item-637 `plan_state=ready` r1; item-638 `plan_state=ready` r1; PLAN-terminal resolutions нет; scheduler PLAN сохранён verbatim: `.pdca/637-638-sharding-dml/rv1/plan/schedule-plan.md` sha256 `716bd736d55f8c044f7cdd6985e53e0a2c8734b6d095e24f30785cde617e2134`.
- Revision vector: `{item-637: r=1, item-638: r=1}`.
- Dependency record: рёбер DAG нет — ни у item-637, ни у item-638 нет входящих и исходящих рёбер; каждый item образует собственную группу (item-637→group-1, item-638→group-2). Пересечение области sharding/DML — риск интеграции, не зависимость.
- Integration mode: `Git` (изменения дерева продукта). `lane_cap=4`, `cap_reason` отсутствует: подтверждённого ограничения нет. Integration worktree создан на pinned HEAD; group worktrees/branches выделены после scheduler PLAN на integration tip `bb65691cb7e78b27da4eeed83146ce83c2c4ccba`.
- DO-start baseline: actual `1.2.3` HEAD (`git rev-parse 1.2.3` в `/home/alex/sources/nextorm`) перечитан при allocation = `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53`, идентичен записанному baseline; alignment/rebase не потребовался (lanes не начаты, integration holds только status commit).
- Integration: только группы со статусом `done`, после того как обе lanes достигнут terminal, по одной в порядке group-1, затем group-2 среди `done`.
- Coordination note (Notice-level, not a defect): lane executor sessions write evidence only under the integration evidence_root `/home/alex/sources/nextorm-worktrees/collection-637-638/integration/.pdca/637-638-sharding-dml/rv1/` and do NOT edit this shared status file; all status writes are serialized through driver boundary executor calls, so the durable record is updated at lane boundaries.
- notice: substantive DO выполнен для item-638 (candidate `27dd3d6c6790a1dc335547433b69cf7956989404` на `collection/637-638/group-2`); item-637 DO завершён (candidate `21ae3f16b9c747685e12a332e5d132ec89c93ad4` на `collection/637-638/group-1`), CHECK-1 по item-637 — `not accepted` (evidence-only), re-gather in progress (sibling lane); CHECK-1 и CHECK-2 по item-638 — `not accepted` (evidence-only, без подтверждённого продуктового дефекта); rg3 round-2 evidence-only re-gather завершён без изменения кандидата и счётчиков; CHECK-3 по handoff r3 — `accepted` (CHECK → ACT), кандидат без изменений, ACT closed/completed после retrospective (verbatim `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md`); push не выполнялся; слияний нет (group-2 `pending` merge, не `merged`).

### Items

| id | issue | group | branch | status | plan_state | form | cycle_id | status_path | plan_revision | baseline | plan_handoff | footprint | disposition |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| item-637 | #637 | group-1 | collection/637-638/group-1 | in-progress | ready | cycle | 1 | .pdca/status/637-638-sharding-dml-1.md | 1 | 1.2.3@b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 | .pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md sha256 764169913ac967d80c60cf163c13b89c16bcfa5af2d1eb9d11f34138b3c1e473 | DO complete, candidate `21ae3f16b9c747685e12a332e5d132ec89c93ad4` (lane group-1, sibling lane); CHECK-1 not accepted (evidence-only); re-gather in progress | active |
| item-638 | #638 | group-2 | collection/637-638/group-2 | done | ready | cycle | 1 | .pdca/status/637-638-sharding-dml-1.md | 1 | 1.2.3@b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 | .pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md sha256 190c14f1fb75a1d6da86e70671899ba154080c98261d3b41d7bc5776c6e072cb | candidate `27dd3d6c6790a1dc335547433b69cf7956989404` (11 files); CHECK-1+CHECK-2 not accepted (evidence-only); rg3 round-2 re-gather completed; CHECK-3 `accepted` (CHECK → ACT) по handoff r3, verbatim `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-3.md`; reason: accepted; ACT closed/completed after retrospective `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md` | finalized |

Примечание к item rows: status_path указывает на этот единственный collection status record, в котором item rows сейчас размещены; отдельный item runtime status не открыт. Каждый item: `N=1 · r=1 · n=1`; item-638 attempt 1 DO round 0 завершён, evidence-only re-gathers (rg2, rg3 round 2) новый attempt не открывали и счётчики не меняли; CHECK-3 `accepted` перевёл item-638 в ACT, retrospective закрыла ACT item-638 как completed (`status=done`, `disposition=finalized`, reason accepted; retrospective `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md`), новый DO attempt не открывался; item-637 DO завершён, CHECK-1 evidence-only, re-gather in progress; pending approval refs отсутствуют в autonomous mode.

### Groups

| group | queue | worktree | branch | ref | status |
| --- | --- | --- | --- | --- | --- |
| group-1 | [item-637] | /home/alex/sources/nextorm-worktrees/collection-637-638/group-1 | collection/637-638/group-1 | bb65691cb7e78b27da4eeed83146ce83c2c4ccba | in-progress |
| group-2 | [item-638] | /home/alex/sources/nextorm-worktrees/collection-637-638/group-2 | collection/637-638/group-2 | bb65691cb7e78b27da4eeed83146ce83c2c4ccba | pending |

Integration note: integrate only `done` groups, after all lanes are terminal, one at a time in order group-1 then group-2 among `done`. group-2 сейчас `pending` merge (не `merged`, не `done`) после CHECK-3 acceptance item-638 и до terminal item-637 + отдельного merge-шага; `merged` выставляется только после фактического включения в integration.

### Preflight record

- project nextorm; profile deepseek (oc-ds); experimental.subagent_depth=3, so orchestrator -> role nested dispatch is permitted; native subagent transport used (pdca_dispatch_v1 unavailable in this host catalog).
- required roles: pdca-planner, pdca-executor, pdca-check, pdca-scout, pdca-escalate (+ optional pdca-security-auditor). All present in the host subagent catalog.
- effective instructions vs shipped bodies (/home/alex/.agents/skills/pdca/assets/opencode-agents/): pdca-check, pdca-planner, pdca-scout, pdca-escalate identical; pdca-executor differs only by a consolidated prose bullet (PowerShell + shell-scanner), no permission change; pdca-orchestrator differs only by cosmetic wording (e.g. "Confirm distinct producer and judge models" vs "verify CHECK independence under the base §Roles and host requirements"), no permission change.
- effective model bindings: pdca-planner openai/gpt-6.2-sol (variant max), pdca-check openai/gpt-6.2-sol (variant medium), pdca-executor opencode-go/muse-ember-1.1 (variant max), pdca-escalate openai/gpt-6.3-astra (variant xhigh), pdca-scout openai/gpt-6-luna, pdca-security-auditor openai/gpt-6.2-sol (variant xhigh), pdca-orchestrator opencode-go/subq-savant-1.4-free. CHECK independence (DO vs CHECK): different underlying models (muse-ember-1.1 vs gpt-6.2-sol), so independent; recheck on substitution or failover.
- external_directory: /home/alex/sources/nextorm*/** allowed by the project opencode.json, which covers the worktree root.

### General verification and recovery

- independent integration state: `unverified` — integration CHECK не запускался (нет интегрированного кандидата; нужны terminal обеих lanes и принятые группы); item-638 CHECK-3 `accepted` на уровне группы, integration не выполнялась, group-2 `pending` merge; item-637 candidate существует в group-1 (re-gather in progress).
- last result: item-638 CHECK-3 — `accepted` (CHECK → ACT; подтверждённых продуктовых дефектов нет; `I638`/`P638`/`COMPAT`/`LIVE`/`DOC` = `met`, `GIT` = `unverified` как открытое условие сдачи collection; `N=1, r=1, n=1/3` без изменений); rg3 round-2 re-gather + handoff r3 закрыли пробелы CHECK-2 в области группы.
- blocker: нет для ACT closure item-638 (retrospective получен и записан); collection blocker: item-637 не terminal, integration/GIT не выполнены (group-2 pending merge); Notice по conventions вне item сохранён из CHECK-3.
- defect history: `none` — см. §Defect history (без изменений).
- linked corrective-cycle status: `not applicable` — нет integration дефекта.
- next allowed step: item-637 re-gather продолжается до terminal item-637 (ACT item-638 closed); integration — только после terminal обеих lanes и среди eligible групп, затем отдельный CHECK итогового кандидата collection включая `GIT`; collection retrospective — `pending` на закрытии collection.

## Original task

pdca по задачам 637 638 автономно автокомит в отдельной ветке

Отдельных пользовательских критериев нет (все критерии — производные и прямые требования из PLANs ниже).

### Item briefs (verbatim)

#### item-637 (#637)

In NextORM 1.2.2, `source.AcrossBuckets().CreateUpdateBuilder<Row>()` fails with CS1929: `AcrossBuckets()` returns `ShardQuery<Row>`, while `CreateUpdateBuilder<Row>()` requires `IDataContext`. Expected: define a typed UPDATE once and execute it across all or selected buckets, with bounded parallelism across physical shards and per-bucket mapping and filters preserved. Currently callers must resolve each bucket scope and schedule updates themselves.

Binding: item-637 → #637 (https://github.com/AlexeyShirshov/nextorm/issues/637); form cycle; критерии и объём определены immutable item-637 PLAN ref в §PLAN record.

#### item-638 (#638)

In NextORM 1.2.2, `CreateInsertBuilder<Row>().Values(rows).InsertAsync()` throws `InvalidOperationException` if the rows target different buckets, even when those buckets share a physical shard. Expected: a typed API that accepts mixed-bucket rows in one call, groups them by bucket, and executes the per-bucket inserts with bounded parallelism across physical shards. Related: #395 added `GroupByBucket` but leaves execution and parallelism to the caller.

Binding: item-638 → #638 (https://github.com/AlexeyShirshov/nextorm/issues/638); form cycle; критерии и объём определены immutable item-638 PLAN ref в §PLAN record.

## PLAN record

### r1 — entry PLAN (collection batch)

`.pdca/637-638-sharding-dml/rv1/plan/entry-plan.md` sha256 `2fd09b4324dcf98a0700a3877a79d303e7306d6960fbdca38718718c8abf1c4b` — complete entry PLAN original, persisted verbatim; критерии collection в этом файле.

### r1 — item-637 PLAN

`.pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md` sha256 `764169913ac967d80c60cf163c13b89c16bcfa5af2d1eb9d11f34138b3c1e473` — complete item-637 PLAN original, persisted verbatim; это `plan_handoff` для item-637.

### r1 — item-638 PLAN

`.pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md` sha256 `190c14f1fb75a1d6da86e70671899ba154080c98261d3b41d7bc5776c6e072cb` — complete item-638 PLAN original, persisted verbatim; это `plan_handoff` для item-638.

### r1 — schedule PLAN (scheduler)

`.pdca/637-638-sharding-dml/rv1/plan/schedule-plan.md` sha256 `716bd736d55f8c044f7cdd6985e53e0a2c8734b6d095e24f30785cde617e2134` — complete scheduler (schedule) PLAN original, persisted verbatim; revision vector `{item-637: r=1, item-638: r=1}`; рёбер DAG нет; group-1=[item-637], group-2=[item-638]; integration mode Git, lane_cap=4 без cap_reason.

## Approval record

`not applicable: autonomous mode` — routine plan approvals отсутствуют; pending approval refs нет.

## DO result

item-638 (round 0, `N=1 · r=1 · n=1/3`): кандидат `27dd3d6c6790a1dc335547433b69cf7956989404` на ветке `collection/637-638/group-2` (parent `bb65691cb7e78b27da4eeed83146ce83c2c4ccba`; baseline `1.2.3@b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53`), 11 файлов: `src/nextorm.core/Builders/Dml/Insert/InsertBuilder.AcrossBuckets.cs` (новый), `src/nextorm.core/Builders/Dml/Insert/InsertBuilder.cs`, `src/nextorm.core/PublicAPI.Unshipped.txt`, `tests/nextorm.core.tests/Sharding/ShardRoutingTests.cs`, `tests/nextorm.core.tests/Sharding/ShardParallelismTests.cs`, `tests/nextorm.integration.tests/Core/Sharding/ShardingInsertAcrossBucketsLiveTests.cs` (новый), `tests/nextorm.integration.tests/Postgres/Sharding/PostgresShardingLiveTests.cs`, `docs/guide/17-insert-statement.md`, `docs/guide/35-sharding-and-horizontal-partitioning.md`, `docs/ru/guide/17-insert-statement.md`, `docs/ru/guide/35-sharding-and-horizontal-partitioning.md`. Полный отчёт: `.pdca/637-638-sharding-dml/rv1/items/item-638/do-report.md`. Ключевые round-0 прогоны (все логи в той же папке, exact argv в строке 3): `baseline-shardrouting.log` exit 0 (17/17); `unit-green-2.log` exit 0 (34/34); `unit-sharding-namespace.log` exit 0 (110/110); `live-sqlite-insert-5.log` exit 0 (4/4); `live-sqlite-compat.log` exit 0 (9/9); `live-postgres.log` exit 0 (3/3); `build-integration-6.log` exit 0; `red-unit-2.log` exit 1 (CS1061, API отсутствует без продукта); `unit-conventions-2.log` exit 2 (3 passed/1 failed — только `LibSql*` classes вне item, Notice).

item-638 evidence-only re-gather round 1 (кандидат заморожен, счётчики без изменений, продуктовый attempt не открывался): probe `rg2-probe-active-3.log` exit 0 (S0 old-path rejection с полным текстом исключения и 0 записанных строк; S1 exact-once 5/5 по бакетам/шардам с трассой INSERT по провайдеру; S2 sync limit2 peak=2 при ready=3, S4 async limit2 peak=2, S3/S5 limit1 peak=1, S6 два бакета одного шарда peak distinct=1); `rg2-live-exactonce-byid.log` / `rg2-live-async-exactonce-byid.log` exit 0 (1/1 по native ID каждый); `rg2-live-sqlite-compat.log` exit 0 (9/9); `rg2-live-postgres.log` exit 0 (3/3, внешний wslc postgres:18); `rg2-core-candidate-routing-parallelism.log` exit 0 (34/34) и `rg2-core-baseline-routing-parallelism.log` exit 0 (20/20, main checkout @baseline); `rg2-baseline-mixed-rejection-byid.log` и `rg2-candidate-mixed-rejection-byid.log` exit 0 (именованный кейс Pass на обеих версиях); `rg2-compat-pointcheck.log` exit 0 (0 удалённых строк в baseline-тестах/PublicAPI; изменение текста исключения изолировано в добавленную фразу-подсказку); `rg2-reconcile-native-ids.log` exit 0 (`PROBLEMS: none`: candidate core 34=34, baseline 20=20, baseline-имена ⊆ candidate, SQLite compat 9=9, Postgres 3=3). Неудачные probe-сборки сохранены: `rg2-probe-active.log`, `rg2-probe-active-2.log` (exit 1, только ошибки компиляции временной пробы). Все rg2 логи/результаты: `.pdca/637-638-sharding-dml/rv1/items/item-638/rg2-*.log` + `results/`.

item-638 evidence-only re-gather round 2 (кандидат заморожен, счётчики без изменений, продуктовый attempt не открывался): probe `rg3-probe-inner-gate-2.log` exit 0 — интервалы непосредственно вокруг inner `ExecuteNonQuery[/Async]` (timestamp сразу до вызова/после возврата, без ожидания между) плюс in-engine сигнал `rg3_gate` (UDF в CHECK-ограничении таблицы, удерживает исполняемый INSERT внутри SQLite до второго distinct шарда): T2 sync limit2 ready=3 peak_inner=2 peak_engine=2 timeouts=0, третья стартовала через 17.30 ms после earliest end; T4 async limit2 аналогично 2/2, timeouts=0, +4.16 ms; T3/T5 limit1 пик 1/1, timeouts=3 каждый; T6 два бакета одного шарда пик distinct=1. Первая probe-попытка сохранена `rg3-probe-inner-gate-1.log` exit 134 (только probe-seed CREATE TABLE). LIVE: `rg3-live-overlap-byid.log` и `rg3-live-failure-byid.log` exit 0 (1/1 по native ID `871e9a35…` и `e8471cc4…`); `rg3-reconcile-native-ids.log` exit-path `PROBLEMS: none` (dll sha `190379a6…261f` идентичен rg2 frozen, класс 4/4 привязан по native ID на одной конфигурации); `rg3-provider-scope.log` + `rg3-provider-scope.md` — общий путь затронут только в `nextorm.core`, провайдерских ветвлений нет, делегирование в прежний per-bucket `Insert()`/`InsertAsync()`; остальные провайдеры live не исполнялись (остаток для CHECK — применимость scope). Все rg3 логи/скрипты: `.pdca/637-638-sharding-dml/rv1/items/item-638/rg3-*` + `results/`, `probes/rg3-probe/`, `rg3_reconcile.py`, `assemble_handoff_r3.py`.

item-637 (latest known state на этом boundary): DO завершён, candidate `21ae3f16b9c747685e12a332e5d132ec89c93ad4` на `collection/637-638/group-1`; CHECK-1 — `not accepted` (evidence-only); re-gather in progress (sibling lane).

## CHECK record

item-638 CHECK-1 (независимость: DO `opencode-go/muse-ember-1.1` vs CHECK `openai/gpt-6.2-sol`, см. §Preflight record): verdict `not accepted` — CHECK → DO (evidence-only); подтверждённых продуктовых дефектов нет; `I638`/`P638`/`COMPAT`/`LIVE`/`DOC` = `unverified`, `GIT` — условие сдачи collection при приёмке; счётчики `N=1, r=1, n=1/3` без изменений, история дефектов `none`. Полный verbatim-отчёт: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-1.md`. Пять proving actions round 1 (`638-insert-exact-once`, `638-baseline-mixed-rejection`, `638-insert-active-shards`, `638-compat-baseline`, `638-live-native-ids`/`638-live-provider-scope`, `638-doc-en-ru-toc`) закрыты re-gather'ом по ссылкам выше; scout DOC observation закреплено verbatim: `.pdca/637-638-sharding-dml/rv1/items/item-638/doc-observation-scout.md`. Свежий handoff для recheck: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-handoff-item-638-r2.md` (прочитан, end marker присутствует). item-638 CHECK-2 (независимость: DO `opencode-go/muse-ember-1.1` vs CHECK `openai/gpt-6.2-sol`): verdict `not accepted` — CHECK → DO (evidence-only); подтверждённых продуктовых дефектов нет; `I638`/`COMPAT`/`DOC` = `met`, `P638` = `unverified` (интервал обёртки начинался до барьера и inner-вызова — не доказано перекрытие фактических INSERT), `LIVE` = `unverified` (нет покейсовой привязки двух SQLite-кейсов к native ID той же конфигурации и не установлен применимый scope провайдеров), `GIT` — условие сдачи collection; счётчики `N=1, r=1, n=1/3` без изменений, история дефектов `none`. Полный verbatim-отчёт: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-2.md`. Три proving actions round 2 (`638-insert-active-shards`, `638-live-native-ids`, `638-live-provider-scope`) закрыты rg3 re-gather'ом по ссылкам в §DO result; уже подтверждённые прогоны не повторялись. Свежий handoff для recheck: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-handoff-item-638-r3.md` (прочитан, end marker присутствует). Recheck по handoff r3 проведён как CHECK-3: verdict `accepted` — CHECK → ACT для `item-638`, `group-2`; независимость DO `opencode-go/muse-ember-1.1` vs CHECK `openai/gpt-6.2-sol` (метаданные dispatch и §Preflight record, без признаков подмены или failover); `I638`/`P638`/`COMPAT`/`LIVE`/`DOC` = `met`, `GIT` = `unverified` (открытое условие сдачи collection, не условие приёмки группы); подтверждённых продуктовых дефектов нет, **Notice · `confirmed`** по `unit-conventions-2.log` (exit 2, два `LibSql*`-класса вне item; связь с #638 не установлена) сохранён из CHECK-3; счётчики `N=1, r=1, n=1/3` без изменений, история дефектов `none`, повторный сбор кандидатов не менял и новую попытку не открывал. Полный verbatim-отчёт: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-3.md` (pinned verbatim + read back в этом ACT-preparation шаге). Item-638 row: `status=done`, `disposition=finalized`, reason `accepted`; group-2 остаётся `pending` до merge (не `merged`). Для item-637 в этом статусе записан latest known state: DO завершён (candidate `21ae3f16b9c747685e12a332e5d132ec89c93ad4`), CHECK-1 — `not accepted` (evidence-only), re-gather in progress.

## ACT record

`completed` для item-638 (ACT closed) — originating outcome CHECK-3 `accepted` (CHECK → ACT) заморожен и сохранён без изменений; candidate `27dd3d6c6790a1dc335547433b69cf7956989404` без изменений, критерии группы `I638`/`P638`/`COMPAT`/`LIVE`/`DOC` = `met`, `GIT` = `unverified` (условие сдачи collection, не условие приёмки группы); retrospective получена, pinned verbatim и прочитана обратно: `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md` (completion signal `retrospective complete`); ACT record, Lessons learned и closure-запись Progress log опубликованы одним обновлением статуса; item-638 record = completed, `status=done`, `disposition=finalized`, reason accepted. Collection ACT — `pending` (item-637 не terminal, integration/GIT не выполнены, group-2 `pending` merge); handoff: дождаться terminal item-637, затем интеграция eligible групп и отдельный CHECK итогового кандидата collection. Новых продуктовых изменений, DO или verification в этом шаге нет.

## Lessons learned

item-638 retrospective — exact reference: `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md` (pinned verbatim, read back; completion signal `retrospective complete`). Содержание (verbatim, заголовок понижен до `###` для вложенности; исходный файл сохраняет `##`):

### Retrospective — item-638 (#638)

**Что сработало.** PLAN отличил бакет от физического шарда и перекрытие INSERT от перекрытия задач. Это позволило уточнить доказательства без пересмотра требований и без изменения кандидата `27dd3d6c6790a1dc335547433b69cf7956989404`. Два раунда сбора доказательств не стали новыми продуктовыми попытками: `N=1, r=1, n=1`. Исход CHECK-3 сохранён, история дефектов — `none`. Источники: `item-638-plan.md:15–22`, `check-reports/check-1.md`–`check-3.md`, статус collection, §DO result и §CHECK record.

**Что не сработало и что изменить в следующий раз:**

1. **Наблюдаемость конкурентности.** Первая трасса начинала интервал до барьера и внутреннего вызова провайдера. Она могла показать перекрытие обёрток даже при последовательных INSERT. Для подобных задач стоит сразу выбирать сигнал внутри исполняемой команды или эквивалентную точку наблюдения и проверять, что проба различает последовательность, допустимое перекрытие и превышение лимита. Здесь это удалось для sync и async при трёх готовых шардах с лимитом 2 и контрольным лимитом 1. Источники: `check-reports/check-2.md:12,20`, `check-reports/check-3.md:12`.
2. **Пакет доказательств.** Первичные зелёные сводки не показывали, какие именно кейсы исполнились, куда попали строки и почему выбранных СУБД достаточно. При первом сборе стоит сохранять вместе с итогами прогона native-ID discovery и результаты той же закреплённой сборки, сопоставление исходных кейсов с кандидатом и покейсовые наблюдения. Область live-проверок лучше обосновывать по затронутым путям исполнения, а не по списку изменённых проектов. Источники: `check-reports/check-1.md:15–19`, `check-reports/check-3.md:11–15`.
3. **Ресурсы сборки.** DO зафиксировал отказы обёртки по памяти, SIGTERM и OOM на фоне параллельной сборки; итоговая сборка прошла с `-m:1` в менее загруженное окно. При повторении такого симптома стоит согласовать окна тяжёлых сборок между lanes. Отчёт не позволяет отделить эффект `-m:1` от эффекта снижения нагрузки и не обосновывает постоянный запрет параллельных сборок. Источник: `do-report.md:40–59,97–98`.

**Пределы.** Наблюдение перекрытия не доказывает ускорение. Live-прогоны ограничены SQLite и PostgreSQL; по остальным СУБД результатов нет. Отказ проверки `LibSql*` зафиксирован вне области item: ни его предсуществование, ни связь с #638 не установлены. Интеграция и `GIT` не входят в эту ретроспективу. Новых проверок не проводилось.

**Completion signal:** `retrospective complete` — отчёт item-638 готов к сохранению в `## Lessons learned`. Этот сигнал сам по себе не закрывает ACT.

collection retrospective — `pending` на фактическом завершении collection (parent-level, однократно); invocation collection не завершён (item-637 не terminal, integration/GIT pending), collection record остаётся `open`.

## Revision history

`none` — r1 для collection и каждого item; replans не было.

## Defect history

`none`

## Changed files

- `.pdca/status/637-638-sharding-dml-1.md` — создан этот collection status record (единственный versioned файл этого шага, предназначен для автокоммита ниже).
- `.pdca/637-638-sharding-dml/rv1/plan/entry-plan.md`, `.pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md`, `.pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md` — immutable verbatim PLAN originals (evidence under evidence_root; локально, не коммитятся).
- `.pdca/637-638-sharding-dml/rv1/plan/schedule-plan.md` — immutable verbatim scheduler PLAN original sha256 `716bd736d55f8c044f7cdd6985e53e0a2c8734b6d095e24f30785cde617e2134` (evidence under evidence_root; локально, не коммитится); `.pdca/637-638-sharding-dml/rv1/persist-schedule.py` + `.log` — запись доказательства persist/sha256/read-back.
- Group worktrees/branches созданы: `/home/alex/sources/nextorm-worktrees/collection-637-638/group-1` (`collection/637-638/group-1` @ `bb65691cb7e78b27da4eeed83146ce83c2c4ccba`) и `/home/alex/sources/nextorm-worktrees/collection-637-638/group-2` (`collection/637-638/group-2` @ `bb65691cb7e78b27da4eeed83146ce83c2c4ccba`).
- Product files (allocation step): `none` — не менялись.
- item-638 candidate commit `27dd3d6c6790a1dc335547433b69cf7956989404` на `collection/637-638/group-2` — 11 файлов списка в §DO result (994 insertions, 3 deletions по `git show --stat`); rg2 re-gather product/test/doc исходники не изменял (candidate worktree чист на обоих якорях; временная probe — вне candidate worktree, под evidence_root).
- item-638 evidence round 1: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-1.md`, `doc-observation-scout.md`, `rg2-*.log`, `results/*.xml|trx`, `probes/rg2-probe/`, `compat_pointcheck.py`, `reconcile_native_ids.py`, `assemble_handoff_r2.py`, `check-handoff-r2-brief.md`, `check-handoff-item-638-r2.md`, `run_logged_generic.py` (локально под evidence_root, не коммитятся).
- item-638 evidence round 2: `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-2.md`, `rg3-probe-inner-gate-1.log`, `rg3-probe-inner-gate-2.log`, `rg3-discovery-insert.log`, `rg3-live-overlap-byid.log`, `rg3-live-failure-byid.log`, `rg3-reconcile-native-ids.log`, `rg3-provider-scope.log`, `rg3-provider-scope.md`, `results/rg3-live-overlap.*`, `results/rg3-live-failure.*`, `probes/rg3-probe/`, `rg3_reconcile.py`, `assemble_handoff_r3.py`, `check-handoff-r3-brief.md`, `check-handoff-item-638-r3.md` (локально под evidence_root, не коммитятся); этот status file в этом шаге коммитится на `collection/637-638/integration` (автокоммит разрешён, только этот файл).
- item-638 ACT preparation (CHECK-3): `.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-3.md` (verbatim pinned + read back), `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective-handoff.md` (только §Retrospective из act.md verbatim + фактические входы item-638, read back, end marker), `.pdca/637-638-sharding-dml/rv1/items/item-638/assemble_act_retrospective_handoff.py` (скрипт экстракции/проверки handoff; локально под evidence_root, не коммитится); product/test/doc файлы не менялись; этот status file коммитится этим шагом на `collection/637-638/integration` (только этот файл; автокоммит разрешён брифом ACT preparation для pdca-collection).
- item-638 ACT closure (after retrospective): `.pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md` (verbatim pinned + read back, локально под evidence_root, не коммитится); product/test/doc файлы не менялись; этот status file коммитится этим шагом на `collection/637-638/integration` (только этот файл; автокоммит разрешён брифом этого шага).

## Git state

status path: `.pdca/status/637-638-sharding-dml-1.md` — created this cycle in integration worktree `/home/alex/sources/nextorm-worktrees/collection-637-638/integration` on branch `collection/637-638/integration`; baseline pinned: main checkout `/home/alex/sources/nextorm` clean, `git rev-parse 1.2.3` = `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53` (совпадает с HEAD main checkout на момент pinning). Автокоммит разрешён исходной задачей («автокомит в отдельной ветке») и исключением `AGENTS.md` для pdca-collection на `collection/**`; в этом шаге коммитится только этот status file. Evidence under `.pdca/637-638-sharding-dml/rv<k>/` stays local (ignored). Push не разрешён и не выполнялся; слияний в `1.2.3`/`main` нет. Allocation update: DO-start baseline re-verified — actual `1.2.3` HEAD `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53` identical to recorded baseline, so no alignment/rebase was performed; integration tip remains `bb65691cb7e78b27da4eeed83146ce83c2c4ccba` and both group branches fork from it (verified via `git worktree list` / `git branch --list 'collection/637-638/*'`). This allocation step commits only this status file on `collection/637-638/integration` (auto-commit authorized); no merges; no push; item DO not started.

Boundary update (item-638 rg2, единственный писатель статуса в этом шаге): integration HEAD на момент записи `85e76c2ab5175916d3bc4082e77c3f0e70b0e90f` (`collection/637-638/integration`); этот файл — tracked, modified этим обновлением, этим шагом не коммитится и не стейджится (коммит статуса — на границе driver'а по существующей политике); candidate item-638 уже закоммичен в своей group-ветке (`27dd3d6c…`), слияния в integration не было и не разрешено до принятия; push не выполнялся; main checkout `/home/alex/sources/nextorm` после baseline-прогонов чист на `b5e2ebf5…`; candidate worktree group-2 чист на `27dd3d6c…`.

Boundary update (item-638 rg3 round 2 + CHECK-2 record, единственный писатель статуса в этом шаге): integration HEAD на момент записи `85e76c2ab5175916d3bc4082e77c3f0e70b0e90f` (`collection/637-638/integration`); этот файл — tracked, modified этим обновлением и коммитится этим шагом (только этот файл; автокоммит разрешён исходной задачей «автокомит в отдельной ветке» и исключением `AGENTS.md` для pdca-collection); candidate item-638 не изменён и чист на `27dd3d6c6790a1dc335547433b69cf7956989404`, group-1 HEAD `21ae3f16b9c747685e12a332e5d132ec89c93ad4`; слияний нет, push не выполнялся.

Boundary update (item-638 ACT preparation after CHECK-3 acceptance, единственный писатель статуса в этом шаге): integration HEAD на момент записи `26f48e9c4418b74f7468e1c4b4fdd957ccbd612e` (`collection/637-638/integration`); этот файл — tracked, modified этим обновлением и коммитится этим шагом (только этот файл; автокоммит разрешён брифом этого шага для pdca-collection, push не разрешён); candidate item-638 не изменён на `27dd3d6c6790a1dc335547433b69cf7956989404`, group-2 `pending` merge (не `merged`); слияний нет, push не выполнялся, `1.2.3`/`main` не затронуты; evidence под `.pdca/637-638-sharding-dml/rv1/` остаётся локальным (ignored), включая `check-3.md` и `act-retrospective-handoff.md`.

Boundary update (item-638 ACT closed after retrospective, единственный писатель статуса в этом шаге): integration HEAD на момент записи `c8a677047df704c45105bf3dc4e25db0b4a7ca91` (`collection/637-638/integration`); этот файл — tracked, modified этим обновлением и коммитится этим шагом (только этот файл; автокоммит разрешён брифом этого шага для pdca-collection, push не разрешён); candidate item-638 не изменён на `27dd3d6c6790a1dc335547433b69cf7956989404`, group-2 `pending` merge (не `merged`); слияний нет, push не выполнялся, `1.2.3`/`main` не затронуты; retrospective evidence под `.pdca/637-638-sharding-dml/rv1/` остаётся локальным (ignored).

## Progress log

2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: entry PLAN persisted verbatim (ALL-barrier) | .pdca/637-638-sharding-dml/rv1/plan/entry-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: item-637 PLAN persisted verbatim; plan_state=ready; plan_handoff recorded | .pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: item-638 PLAN persisted verbatim; plan_state=ready; plan_handoff recorded | .pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | integration worktree created at pinned HEAD b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 on branch collection/637-638/integration; main checkout clean, untouched | /home/alex/sources/nextorm-worktrees/collection-637-638/integration
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | collection status record created with items/groups/preflight; scheduler PLAN pending; no DO started | .pdca/status/637-638-sharding-dml-1.md
2026-12-23T18:00:29Z | PLAN | r=1 | n=1 | plan ready: scheduler (schedule) PLAN persisted verbatim; revision vector {item-637: r=1, item-638: r=1}; no DAG edges | .pdca/637-638-sharding-dml/rv1/plan/schedule-plan.md sha256 716bd736d55f8c044f7cdd6985e53e0a2c8734b6d095e24f30785cde617e2134
2026-12-23T18:00:29Z | DO | r=1 | n=1 | DO-start baseline re-verified: actual 1.2.3 HEAD b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 identical to recorded baseline; no alignment/rebase needed | /home/alex/sources/nextorm
2026-12-23T18:00:29Z | DO | r=1 | n=1 | lanes allocated pending: group-1 [item-637] and group-2 [item-638] worktrees/branches created at bb65691cb7e78b27da4eeed83146ce83c2c4ccba; phase DO (prepared); next allowed step = lane dispatch; item DO not started; no merge; no push | /home/alex/sources/nextorm-worktrees/collection-637-638/group-1,.pdca/status/637-638-sharding-dml-1.md
2026-12-23T21:01:13Z | DO | r=1 | n=1 | item-638 DO round 0 completed and recorded at this boundary: candidate 27dd3d6c6790a1dc335547433b69cf7956989404 on collection/637-638/group-2, 11 files; key logs exit 0 (baseline 17/17, unit-green-2 34/34, live SQLite 4/4+9/9, Postgres 3/3) | .pdca/637-638-sharding-dml/rv1/items/item-638/do-report.md
2026-12-23T21:01:13Z | CHECK | r=1 | n=1 | CHECK-1 item-638: not accepted (CHECK → DO evidence-only), no confirmed product defect, I638/P638/COMPAT/LIVE/DOC unverified, GIT = collection hand-off; counters unchanged N=1 r=1 n=1 | .pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-1.md
2026-12-23T21:01:13Z | DO | r=1 | n=1 | item-637 lane DO dispatched/in progress (sibling lane group-1); item-638 remains in-progress | .pdca/status/637-638-sharding-dml-1.md
2026-12-23T21:01:13Z | DO | r=1 | n=1 | evidence-only re-gather round 1 completed on frozen candidate: probe exact-once + provider-boundary active-shard trace (sync/async), baseline/candidate native-ID reconciliation, compat pointcheck, live SQLite/Postgres rg2 receipts; candidate and counters unchanged, no new attempt | .pdca/637-638-sharding-dml/rv1/items/item-638/rg2-reconcile-native-ids.log,.pdca/637-638-sharding-dml/rv1/items/item-638/rg2-probe-active-3.log
2026-12-23T21:01:13Z | DO | r=1 | n=1 | fresh CHECK handoff r2 published and read back (end marker present); scout DOC observation pinned verbatim; item-638 awaiting recheck | .pdca/637-638-sharding-dml/rv1/items/item-638/check-handoff-item-638-r2.md,.pdca/637-638-sharding-dml/rv1/items/item-638/doc-observation-scout.md
2026-12-23T21:01:13Z | DO | r=1 | n=1 | collection status updated at lane boundary by sole writer (this step): item-638 DO result + CHECK-1 + rg2 re-gather + item-637 in-progress recorded; N/r/n and defect history unchanged; no commit/push/merge in this step | .pdca/status/637-638-sharding-dml-1.md
2026-12-23T21:09:16Z | CHECK | r=1 | n=1 | CHECK-2 item-638: not accepted (CHECK → DO evidence-only), no confirmed product defect, I638/COMPAT/DOC met, P638/LIVE unverified (round 2 actions: 638-insert-active-shards, 638-live-native-ids, 638-live-provider-scope); counters unchanged N=1 r=1 n=1 | .pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-2.md
2026-12-23T21:09:16Z | DO | r=1 | n=1 | item-637 latest known state recorded at this boundary (sibling lane): DO complete commit 21ae3f16b9c747685e12a332e5d132ec89c93ad4 on collection/637-638/group-1, CHECK-1 not accepted (evidence-only), re-gather in progress | /home/alex/sources/nextorm-worktrees/collection-637-638/group-1
2026-12-23T21:09:16Z | DO | r=1 | n=1 | evidence-only re-gather round 2 completed on frozen candidate: rg3 probe inner+in-engine gate trace sync/async exit 0 (peaks 2/2 at limit 2 timeouts 0; 1/1 at limit 1 timeouts 3), rg3 live overlap+failure by native ID exit 0 each, reconcile PROBLEMS none, provider-scope log+observation; candidate and counters unchanged, no new attempt | .pdca/637-638-sharding-dml/rv1/items/item-638/rg3-probe-inner-gate-2.log,.pdca/637-638-sharding-dml/rv1/items/item-638/rg3-reconcile-native-ids.log
2026-12-23T21:09:16Z | DO | r=1 | n=1 | CHECK-2 pinned verbatim; fresh CHECK handoff r3 published and read back (end marker present); item-638 awaiting recheck | .pdca/637-638-sharding-dml/rv1/items/item-638/check-handoff-item-638-r3.md,.pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-2.md
2026-12-23T21:09:16Z | DO | r=1 | n=1 | collection status updated at lane boundary by sole writer (this step): item-638 DO result + CHECK-2 + rg3 round-2 re-gather + item-637 latest known state recorded; N/r/n and defect history unchanged; status file committed this step on collection/637-638/integration, no push/merge | .pdca/status/637-638-sharding-dml-1.md
2026-12-23T21:12:40Z | CHECK | r=1 | n=1 | CHECK-3 item-638: accepted (CHECK → ACT), candidate 27dd3d6c6790a1dc335547433b69cf7956989404 unchanged, I638/P638/COMPAT/LIVE/DOC met, GIT unverified as collection hand-off condition, no confirmed product defect; counters unchanged N=1 r=1 n=1 | .pdca/637-638-sharding-dml/rv1/items/item-638/check-reports/check-3.md
2026-12-23T21:12:40Z | ACT | r=1 | n=1 | ACT open for item-638 after CHECK-3 acceptance: item row done/finalized reason accepted, group-2 pending merge (not merged); retrospective handoff prepared and read back (end marker present), dispatch to pdca-check retrospective mode pending, ACT stays open; no product changes | .pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective-handoff.md
2026-12-23T21:12:40Z | ACT | r=1 | n=1 | collection status updated at ACT-preparation boundary by sole writer (this step): item-638 CHECK-3 + ACT-open + retrospective handoff ref recorded; N/r/n and defect history unchanged; status file committed this step on collection/637-638/integration, no push/merge | .pdca/status/637-638-sharding-dml-1.md
2026-12-23T21:14:21Z | ACT | r=1 | n=1 | ACT closed for item-638 after retrospective: accepted outcome CHECK-3 preserved, candidate unchanged, retrospective pinned verbatim and read back, ACT record + Lessons learned + item-638 completed published in this single status update; collection remains open (item-637 re-gather, integration/GIT pending, group-2 pending merge); N/r/n and defect history unchanged; status committed this step on collection/637-638/integration, no push/merge | .pdca/637-638-sharding-dml/rv1/items/item-638/act-retrospective.md,.pdca/status/637-638-sharding-dml-1.md
