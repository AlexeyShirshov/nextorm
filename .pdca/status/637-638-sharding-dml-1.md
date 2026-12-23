# Collection status: 637-638-sharding-dml / cycle 1

- collection-id: `637-638-sharding-dml`
- form: collection
- mode: autonomous
- specialized skill: `pdca-dotnet` (includes `pdca-coder`), project overlay `nextorm-pdca`; entry PLAN selected contracts `pdca-collection`, specialization `pdca-dotnet`
- plan_cap: 4
- lane_cap: 4
- cap_reason: не требуется — штатные значения по умолчанию 4/4
- integration mode: Git
- evidence_root: `.pdca/637-638-sharding-dml/rv1/` (attempts under `attempts/`)
- status path: `.pdca/status/637-638-sharding-dml-1.md` · absolute: `/home/alex/sources/nextorm-worktrees/collection-637-638/integration/.pdca/status/637-638-sharding-dml-1.md`
- baseline branch: `1.2.3`
- baseline ref: `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53`
- integration worktree: `/home/alex/sources/nextorm-worktrees/collection-637-638/integration` · branch: `collection/637-638/integration`

## Current state

- task: `637-638-sharding-dml` · form: `collection` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1` (collection counters; каждый item также `N=1` · `r=1` · `n=1`, DO не начинался)
- scope: два независимо принимаемых item — item-637 (#637) и item-638 (#638); группы и зависимости определяет отдельный scheduler PLAN после ALL-barrier · status path: `.pdca/status/637-638-sharding-dml-1.md`
- goal: локальная collection-ветка с автокоммитами с обеими возможностями — типизированный UPDATE по всем или выбранным бакетам и типизированный INSERT смешанных строк, с ограниченным параллелизмом между физическими шардами — §PLAN record и §Original task авторитетны
- phase: `PLAN` · record: `open` · outcome: `pending` (ALL-barrier сохранён; scheduler PLAN, lanes и substantive DO не начаты)
- source: ORIGINAL TASK verbatim в §Original task; item briefs verbatim там же; entry PLAN и item PLANs — immutable refs в §PLAN record
- context refs: loaded pdca base `/home/alex/.agents/skills/pdca`; `pdca-collection` `/home/alex/.agents/skills/pdca-collection/SKILL.md`; repo `/home/alex/sources/nextorm` (main checkout, branch `1.2.3`, clean at pinning); worktrees root `/home/alex/sources/nextorm-worktrees/`
- criteria: per-item критерии в immutable item PLAN originals (item-637: `U637`, `P637`, `COMPAT`, `LIVE`, `DOC`, `GIT`; item-638: `I638`, `P638`, `COMPAT`, `LIVE`, `DOC`, `GIT`; collection: также `P637`/`P638` по каждой операции отдельно) — exact text в §PLAN record refs, не перепечатаны здесь

### Collection batch

- ALL-barrier: сохранён — entry PLAN ready; item-637 `plan_state=ready` r1; item-638 `plan_state=ready` r1; PLAN-terminal resolutions нет; scheduler PLAN после барьера ещё не выполнялся, schedule/revision vector не установлен (pending scheduler PLAN).
- Ни одна зависимость между item-637 и item-638 в briefs не заявлена; grouping — решение scheduler PLAN, не этого persistence-шага. Групповые worktrees сейчас не создаются.
- Integration mode: `Git` (ожидаются изменения дерева). Integration worktree создан на pinned HEAD; group worktrees/branches — только после scheduler PLAN.
- notice: этот шаг только сохраняет ALL-barrier состояние; substantive DO для items, lanes и group work не выполнялись; product code не менялся; push не выполнялся.

### Items

| id | issue | group | branch | status | plan_state | form | cycle_id | status_path | plan_revision | baseline | plan_handoff | footprint | disposition |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| item-637 | #637 | TBD | TBD | pending | ready | cycle | 1 | .pdca/status/637-638-sharding-dml-1.md | 1 | 1.2.3@b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 | .pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md sha256 764169913ac967d80c60cf163c13b89c16bcfa5af2d1eb9d11f34138b3c1e473 | not yet established — uncertainty recorded; write reservation pending scheduler PLAN and DO | active |
| item-638 | #638 | TBD | TBD | pending | ready | cycle | 1 | .pdca/status/637-638-sharding-dml-1.md | 1 | 1.2.3@b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 | .pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md sha256 190c14f1fb75a1d6da86e70671899ba154080c98261d3b41d7bc5776c6e072cb | not yet established — uncertainty recorded; write reservation pending scheduler PLAN and DO | active |

Примечание к item rows: status_path указывает на этот единственный collection status record, в котором item rows сейчас размещены; отдельный item runtime status не открыт. Каждый item: attempts не начаты (DO не начинался), pending approval refs отсутствуют в autonomous mode.

### Groups

| group | queue | worktree | branch | ref | status |
| --- | --- | --- | --- | --- | --- |
| TBD | TBD — pending scheduler PLAN after ALL-barrier (item-637 and item-638 currently ungrouped) | TBD | TBD | TBD | pending |

### Preflight record

- project nextorm; profile deepseek (oc-ds); experimental.subagent_depth=3, so orchestrator -> role nested dispatch is permitted; native subagent transport used (pdca_dispatch_v1 unavailable in this host catalog).
- required roles: pdca-planner, pdca-executor, pdca-check, pdca-scout, pdca-escalate (+ optional pdca-security-auditor). All present in the host subagent catalog.
- effective instructions vs shipped bodies (/home/alex/.agents/skills/pdca/assets/opencode-agents/): pdca-check, pdca-planner, pdca-scout, pdca-escalate identical; pdca-executor differs only by a consolidated prose bullet (PowerShell + shell-scanner), no permission change; pdca-orchestrator differs only by cosmetic wording (e.g. "Confirm distinct producer and judge models" vs "verify CHECK independence under the base §Roles and host requirements"), no permission change.
- effective model bindings: pdca-planner openai/gpt-6.2-sol (variant max), pdca-check openai/gpt-6.2-sol (variant medium), pdca-executor opencode-go/muse-ember-1.1 (variant max), pdca-escalate openai/gpt-6.3-astra (variant xhigh), pdca-scout openai/gpt-6-luna, pdca-security-auditor openai/gpt-6.2-sol (variant xhigh), pdca-orchestrator opencode-go/subq-savant-1.4-free. CHECK independence (DO vs CHECK): different underlying models (muse-ember-1.1 vs gpt-6.2-sol), so independent; recheck on substitution or failover.
- external_directory: /home/alex/sources/nextorm*/** allowed by the project opencode.json, which covers the worktree root.

### General verification and recovery

- independent integration state: `unverified` — integration CHECK не запускался; lanes не начаты; кандидат отсутствует.
- last result: нет — substantive DO и CHECK не выполнялись на этом шаге; verdict отсутствует, PASS не заявляется.
- blocker: нет блокера ALL-barrier persistence; следующий разрешённый шаг — отдельный scheduler PLAN (groups/schedule/revision vector ещё не установлены).
- defect history: `none` — см. §Defect history.
- linked corrective-cycle status: `not applicable` — нет integration дефекта.
- next allowed step: scheduler PLAN после ALL-barrier (отдельная роль и диспетчерская сессия по правилам collection); allocation, group worktrees и DO — только после сохранённого schedule.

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

## Approval record

`not applicable: autonomous mode` — routine plan approvals отсутствуют; pending approval refs нет.

## DO result

`not reached: no DO yet` — substantive DO не начинался (ни для одного item); candidate отсутствует; attempts не открыты.

## CHECK record

`not run: ALL-barrier persistence only — scheduler PLAN, DO and candidate absent; no verdict, no PASS` — независимость DO/CHECK при будущих запусках сверяется по §Preflight record в Current state (модели различны; при замене модели — перепроверка).

## ACT record

`pending` — collection не завершена; outcome не финализирован; retrospective не проводилась.

## Lessons learned

`pending: retrospective not yet conducted` — invocation не завершён.

## Revision history

`none` — r1 для collection и каждого item; replans не было.

## Defect history

`none`

## Changed files

- `.pdca/status/637-638-sharding-dml-1.md` — создан этот collection status record (единственный versioned файл этого шага, предназначен для автокоммита ниже).
- `.pdca/637-638-sharding-dml/rv1/plan/entry-plan.md`, `.pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md`, `.pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md` — immutable verbatim PLAN originals (evidence under evidence_root; локально, не коммитятся).
- Product files: `none` — не менялись.

## Git state

status path: `.pdca/status/637-638-sharding-dml-1.md` — created this cycle in integration worktree `/home/alex/sources/nextorm-worktrees/collection-637-638/integration` on branch `collection/637-638/integration`; baseline pinned: main checkout `/home/alex/sources/nextorm` clean, `git rev-parse 1.2.3` = `b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53` (совпадает с HEAD main checkout на момент pinning). Автокоммит разрешён исходной задачей («автокомит в отдельной ветке») и исключением `AGENTS.md` для pdca-collection на `collection/**`; в этом шаге коммитится только этот status file. Evidence under `.pdca/637-638-sharding-dml/rv<k>/` stays local (ignored). Push не разрешён и не выполнялся; слияний в `1.2.3`/`main` нет.

## Progress log

2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: entry PLAN persisted verbatim (ALL-barrier) | .pdca/637-638-sharding-dml/rv1/plan/entry-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: item-637 PLAN persisted verbatim; plan_state=ready; plan_handoff recorded | .pdca/637-638-sharding-dml/rv1/plan/item-637-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | plan ready: item-638 PLAN persisted verbatim; plan_state=ready; plan_handoff recorded | .pdca/637-638-sharding-dml/rv1/plan/item-638-plan.md
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | integration worktree created at pinned HEAD b5e2ebf5ba3e0c559ff7b49bcf2693db7e3a7a53 on branch collection/637-638/integration; main checkout clean, untouched | /home/alex/sources/nextorm-worktrees/collection-637-638/integration
2026-12-23T17:53:09Z | PLAN | r=1 | n=1 | collection status record created with items/groups/preflight; scheduler PLAN pending; no DO started | .pdca/status/637-638-sharding-dml-1.md
