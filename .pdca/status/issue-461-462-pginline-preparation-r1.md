# Preparation record: issue-461-462-pginline / r1

- preparation_state: `ready` (entry PLAN returned `ready`; this document records it once, immutable per revision; no goal measurement, no product change, no runtime status created by this document alone)
- preparation_ref@r1: `F:\sources\nextorm-461-462\.pdca\status\issue-461-462-pginline-preparation-r1.md`
- Entry PLAN pin (verbatim, write-once): `F:\sources\nextorm-461-462\.pdca\issue-461-462-pginline\rv1\entry-plan-r1.md` — SHA-256 `F94BD834AC8FD69FEF16C935EC0B5D14B5A5DA4DC287BA0848F5C54A95973C29` (hash of the CRLF-normalised file bytes)
- Form: `incremental` (contract `pdca-incremental`); specialization `coder+.NET` (`pdca-coder` + `pdca-dotnet`); project overlay `nextorm-pdca`. No runtime status is created by the preparation record; the campaign runtime status is opened against this `preparation_ref@r1`.
- Workspace / head policy: only `F:\sources\nextorm-461-462`, branch `issue-461-462-pginline`, baseline HEAD `ba563854e0bedc9576ff129557fb642d2a3ed843` (clean Nextorm 1.1.7 snapshot per entry PLAN; `c724f1f` is a historical issue reference, not the work base). Never edit `F:\sources\nextorm-117` or other worktrees.
- Evidence root: `F:\sources\nextorm-461-462\.pdca\issue-461-462-pginline\rv1\` (full logs, probe source/csproj/lockfile, commands, exit codes persisted here; scratch outside `.pdca/` is allowed beside the persisted copy, never instead of it)
- Status path (runtime, opened separately by executor): `F:\sources\nextorm-461-462\.pdca\status\issue-461-462-pginline.md`

## Goal predicate

Requested and delivered result (entry PLAN, verbatim): реализованные и принятые #461 и #462 с автокоммитом в выделенном worktree.

Closing condition: `done` only after an independent whole-goal CHECK covering every original mandatory requirement; a step-local acceptance never proves the whole goal. No terminal PLAN outcome.

## Global acceptance (transcribed unchanged from entry PLAN)

### [Nextorm #461](https://github.com/AlexeyShirshov/nextorm/issues/461) — дословно

- **461.1** Design the narrowest provider-native execution contracts needed for PgInline. Reuse existing provider-independent roles, SQL planner, query cache and materializer abstractions where possible; avoid a wholesale rewrite of the relational engine.
- **461.2** Identify and remove or bypass ADO.NET-specific dependencies in the PgInline path, including transactions, raw results, row materialization, prepared statements and batches. Do not create fake DbConnection, DbCommand, DbDataReader, DbParameter or DbTransaction implementations.
- **461.3** Separate PostgreSQL SQL dialect/capability logic from the Npgsql-specific driver implementation so it can be reused without pulling in Npgsql. Preserve public API compatibility and behavior of nextorm.postgres and existing providers.
- **461.4** Document provider-neutral equivalents for existing ADO.NET-specific public entry points where they are required for functional parity; do not silently drop functionality.
- **461.5** Validate an end-to-end parameterized query and DML through a native execution seam, and preserve the existing provider regression suites and Native AOT support.

### [Nextorm #462](https://github.com/AlexeyShirshov/nextorm/issues/462) — дословно

- **462.1** Dedicated package and test project; direct dependency on standalone PgInline, no Npgsql or ADO.NET adapters for the embedded provider.
- **462.2** End-to-end query, mutation and materialization tests over real embedded PostgreSQL, including identical host and backend PID.
- **462.3** Execute the existing applicable PostgreSQL acceptance tests against PgInline and record all version/extension/native-architecture gaps.
- **462.4** JIT default and Native AOT compatibility on supported Windows, Linux and macOS targets.
- **462.5** Document configuration and capability parity; no unsupported operation is advertised as implemented.

### [PgInline #76](https://github.com/AlexeyShirshov/pginline/issues/76) — дословно, в части результата Nextorm

- **76.1** Verify a clean Nextorm consumer restores the published PgInline package, using only the native execution path with no Npgsql or ADO.NET adapters.
- **76.2** Execute real Nextorm query, parameter rebinding/cache, DML, materialization, transaction, streaming, batch, procedure, COPY and extension tests on the applicable supported RIDs in JIT and Native AOT.
- **76.3** Compare applicable behavior against nextorm.postgres on matching engine versions; review the pinned source/test inventory in docs/parity-matrix.json and record actual executable evidence, explicit native constraints and PostgreSQL 18/19 version gates.
- **76.4** Document compatibility, reproducible consumer commands and dependency versions; do not declare full Nextorm parity before the matrix is satisfied or explicit exceptions are agreed.

### Дополнительный обязательный охват

- **D.1 — #462, Scope.** Потребитель может зарегистрировать и настроить контекст PgInline с явным владением движком и сессиями, не передавая объекты ADO.NET/Npgsql. Публичное поведение существующих провайдеров сохраняется; `nextorm.core` не приобретает зависимости от PgInline. Требование переиспользования применимых диалекта, трансляции, планирования, отображений и кэша остаётся в силе.
- **D.2 — #461, целевой паритет; #462, Scope.** На применимой поверхности доступны нативные эквиваленты параметров и подготовленного исполнения, типизированного чтения, запросов, DML/RETURNING, транзакций и savepoints, пакетов операций, raw-команд и процедур, COPY/bulk streaming и поддерживаемых типов и расширений, включая pgvector. Документированный реальный предел версии, расширения или жизненного цикла допустим в условиях исходных требований; отсутствие реализации или доказательства само по себе таким пределом не считается.
- **D.3 — зависимости #462, [PgInline #7](https://github.com/AlexeyShirshov/pginline/issues/7) и [#22](https://github.com/AlexeyShirshov/pginline/issues/22) → #76.** Потребляется совместимый опубликованный standalone PgInline 0.1.8 или новее. PostgreSQL работает в процессе потребителя, без подстановки серверного транспорта или дочернего процесса. Standalone-релиз и его регрессии — предпосылка, а не доказательство интеграции Nextorm; правки или закрытие upstream-задач не входят в доставку.

Цель поведенческая, без добавленного числового порога. Для **462.2** требуется точное совпадение PID приложения и backend у одного и того же встроенного экземпляра. Для **462.3 / 76.3** паритет относится к совпадающим фактическим версиям движка и применимым возможностям. PostgreSQL 17.5 из исходной матрицы не подтверждает возможности, gated на 18/19; версия фактического движка поставки не предполагается по версии NuGet-пакета.

## Recipe, increment unit and limitation

- Recipe (knowledge increment): PLAN's measurement method for the campaign goal is decision-relevant knowledge per step; DO chooses the capture instrument, CHECK chooses verification and comparability. No measured numeric baseline exists for a product metric, so no numeric threshold/floor is set: **floor: none (knowledge credit, no numeric floor)**; **target: next decision** at the step boundary after independent CHECK.
- Increment unit: resolution of the step's bounded question as a justified result change or decision-relevant knowledge, attributed against the pinned baseline above. A positive increment is never refused for size.
- Limitation (entry PLAN): confirmed negative knowledge may be accepted as knowledge, not as accepted implementation; uncertainty is not a negative result; unsuitability of one release/one TFM/one environment does not prove the task infeasible. A probe is not Nextorm implementation and does not satisfy #461 criteria.
- First step (K-01, bounded question): in the allowed environment, does a compatible published PgInline (candidate `0.1.9` from nuget.org) provide, through its actual public API, the minimal #461 need — parameterized query, DML and typed result, in the same process, without ADO.NET/Npgsql? Bound: one release, one compatible TFM (`net11.0`; `net10.0` only if net11.0 cannot restore/run), one environment (current Windows x64 host). No product source changes in K-01.
- Comparability basis: exactly one measurement on the frozen probe candidate (package/version/TFM/host recorded in evidence); run-to-run wobble earns no credit; a frozen set differing from what was built/run earns no credit.

## Allowed surface

- Campaign workspace: `F:\sources\nextorm-461-462` only. K-01 surface: `.pdca/**` records/evidence in this worktree plus exploratory probe code outside product source under the approved scratch root `C:\Users\User\AppData\Local\Temp\opencode\...`, with source/csproj/lockfile/logs persisted under the evidence root. Product source is not changed in K-01.
- Protected/foreign: `F:\sources\nextorm-117`, other worktrees, upstream repos (except the PgInline ticket rule below), historical `docs/specs/status/**` and `artifacts/pdca/**` (read-only evidence).
- Project rules in force (AGENTS.md): TreatWarningsAsErrors=true, Central Package Management, FluentAssertions-only tests, codegraph-first C# navigation with semantic verification, ignore-aware text search only (`rg`/`git grep`; never `grep -r`/`find` over the tree), CRLF normalisation after edits, live integration evidence when SQL/provider/engine changes, EN+RU docs for public API changes, splits stay in milestone 1.1.8.

## Commit policy

- `Commit policy: auto` — explicit authorization: the user's original task wording ("автокомит в отдельном ворктри") under the loaded autonomous auto-commit contract, restricted by the dispatch: commits only on branch `issue-461-462-pginline` in this worktree, only at an accepted step's ACT, only the accepted step's own paths (`git add <paths>`, never `-A`); no commit during DO; no push; no merge — the user pushes. Status-file commit only per `act.md` and this explicit authorization; on failure/prohibition record `no commit` + reason and a `Notice:`.

## New explicit user instruction during the cycle (verbatim, immutable; not a plan revision)

Recorded before this preparation revision was published; it does not change the entry PLAN, form, criteria or counters, and consumes no attempt:

> NEW EXPLICIT USER INSTRUCTION for this cycle (verbatim, immutable; it does not change the entry PLAN, form, criteria or counters — continue the pending K-01 work unchanged otherwise):
>
> "если находишь ошибки в pginline (или гепы), создаешь тикет в pginline"
>
> Apply it through the normal PDCA roles. Meaning: whenever any role (scout/executor/check) establishes a concrete defect or capability gap in PgInline itself (the published standalone provider, current candidate 0.1.9 per scout facts) that blocks or limits #461/#462 acceptance, create a ticket in AlexeyShirshov/pginline (NOT nextorm) instead of silently working around it or faking it.
>
> MANDATORY RULES FOR EACH SUCH TICKET:
> 1. Duplicate search FIRST (open + closed, several keyword variants including symptom, component/API name, likely cause; check related issues) — global rule. If a match exists: do NOT open a duplicate; comment the new evidence (repro, version 0.1.9, environment, nextorm context #461/#462, logs/evidence paths) on the existing ticket and link neighbours.
> 2. New ticket only when nothing covers it: title = symptom/gap; body = PgInline version, environment (OS/TFM/JIT-or-AOT), minimal repro, expected vs actual, file:line/evidence pointers from this worktree cycle, impact on the exact nextorm #461/#462 acceptance criterion it blocks, and link back to nextorm #461/#462.
> 3. One ticket per distinct defect/gap; group only truly same-cause symptoms.
> 4. Record every created/commented pginline ticket URL in the campaign status (`.pdca/status/**`) and under `evidence_root`, and reference it from the affected nextorm criterion as an external dependency/gap — it does not by itself satisfy or waive that criterion; the nextorm issue stays open if its remainder depends on it (invariant 8: remainder stays in milestone 1.1.8).
> 5. Milestone/labels in pginline: follow that repo's existing conventions visible via `gh`; do not invent a future milestone.
> 6. This authorizes `gh issue create`/`gh issue comment` in AlexeyShirshov/pginline ONLY; no push, no pginline code edits, no writes to other repos.
>
> YOUR ACTIONS IN THIS SESSION (do not interrupt or restart K-01):
> - Record this instruction verbatim and its rules in the campaign status (`## Campaign state` Constraints/Decisions and the shared `## Progress log`); if the preparation revision is already published, do not mutate it — record in the runtime status instead. If it is not yet written, include it there too.
> - Include the instruction and these rules in the ready CHECK handoff so `pdca-check` flags any established PgInline defect/gap and returns it for ticket creation through you; CHECK itself cannot run `gh`.
> - During K-01, if the probe establishes a concrete PgInline defect or capability gap that blocks/limits the minimal #461 need (or any later #461/#462 criterion), perform the duplicate search and create/comment the pginline ticket per the rules above, then record the URL(s) and evidence pointers in status/evidence. If no concrete defect/gap is established, record `no pginline ticket — none established` at the appropriate place (do not invent one).
> - `gh` failure/denial: record the exact failure as a `Notice:` plus a blocker, do not bypass or fake the ticket; continue K-01.
> - This instruction is not a plan revision (criteria/result unchanged) and consumes no attempt; do not bump `r`/`n` for it.
>
> Return an acknowledgement with where it was recorded (status section/line) and, if any ticket was created/commented during K-01, its URL and the exact affected #461/#462 criterion. Otherwise keep the existing K-01 return requirements.

## Preparation state

- preparation_state: `ready-revision-published` — criteria and preparation fields recorded here for `preparation_ref@r1`; goal NOT measured here; product NOT changed here; no runtime status in this document.
