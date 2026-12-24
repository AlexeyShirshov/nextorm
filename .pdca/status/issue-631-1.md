# Cycle status: issue-631 / cycle 1

## Current state

- task: `issue-631` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=0`
- scope: `milestone-1.2.4 item #631 — ClickHouse: VectorSearch support (QCC-018-CH)` · status path: `.pdca/status/issue-631-1.md`
- goal: общий `VectorSearch` работает на поддерживаемом ClickHouse в рамках #631 — the §PLAN record and §Original task are authoritative
- phase: `PLAN` · record: `open` · outcome: `pending`
- source: `collection-milestone-1.2.4 item #631 (driver dispatch)` · context refs: `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/issue-631/rv1/item-plan.md`
- criteria: `631-SQL, 631-LIVE, 631-DOCS, 631-SHARED, 631-MODES` — exact text in §PLAN record `r1` (source: `.pdca/issue-631/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (наследует `pdca-coder`)
- selected host skills (load before DO, not now): `dotnet-linq-optimization`, `database-performance`, `dotnet-data-access-strategy`, `dotnet-xunit`, `dotnet-integration-testing`, `dotnet-library-api-compat`, `dotnet-documentation-strategy`; live acceptance also follows project `running-integration-tests`; `pdca-incremental` not needed
- evidence_root: `.pdca/issue-631/rv1/`
- baseline: branch `1.2.4` · task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1`
- iteration: `n=0` (1/3 not started until DO starts; ALL-barrier still open)
- footprint reservation (detail in pinned PLAN): `src/nextorm.clickhouse/**`, общий участок dialect/`VectorDistance` в `src/nextorm.core` как возможная общая зона записи, `tests/nextorm.clickhouse.tests/**`, ClickHouse-часть `tests/nextorm.integration.tests/**`, EN/RU страницы vector search, матрица и затронутый `toc`; зависимостей от других item нет; #452 вне scope

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #631 — ClickHouse: VectorSearch support (QCC-018-CH) — https://github.com/AlexeyShirshov/nextorm/issues/631 (milestone 1.2.4 collection item; contract source is the full issue text in the original dispatch brief, recorded in the pinned PLAN).

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-631/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-631/rv1/item-plan.md`). Recorded verbatim as returned by pdca-planner; PLAN status `ready`, form `cycle`, `N=1`, `r=1`, attempt `n=0` not started. DO pin report: `.pdca/issue-631/rv1/do-pin-item631.md`.

Criteria (one line each; authoritative text in the pinned PLAN):

- `631-SQL` — SQL-generation tests assert the emitted distance functions and ordering/limit shape.
- `631-LIVE` — live ClickHouse tests round-trip vectors and execute exact search (and approximate search where the baseline supports the index form, with observable `vector_similarity` participation).
- `631-DOCS` — EN/RU vector-search docs and the support matrix mark `QCC-018-CH`, with Exact/Approximate scope and limits.
- `631-SHARED` — source filters constrain candidates before `topK`; results ordered by ascending emitted distance; selector receives entity + distance; default `Entity` + nullable `Distance` contract preserved.
- `631-MODES` — `Exact` returns true topK (not ANN candidates); `Cosine`/`Euclidean`/`DotProduct` keep native distance semantics; `Approximate` only with actual compatible ANN-index participation, unsupported combinations rejected naming metric and mode, no scan passed off as ANN.

Constraints (from pinned PLAN):

- backward-compatible; autonomous mode; auto-commit only locally in accepted ACT on an authorized `collection/**` branch in the cycle worktree; no push; no merge into `main`/default; GitHub issue close/comment/remote publication not attempted — ACT record `Notice: not attempted`.
- .NET 11; `python3 tools/dotnet-capped.py` for every build-capable `dotnet` command on Linux/WSL; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions only; codegraph-first C# navigation with semantic verification and ignore-aware text search.
- Live acceptance via the standard `wslc` workflow (`running-integration-tests`: preflight, serialization, ownership, native xUnit IDs); EN/RU docs and `toc` consistency in the same change; no DocFX; no public links to `docs/specs/**`; no new coverage or mutation gates.
- Acceptance requires independent item CHECK `met` on all five criteria; unavailable runner, unconfirmed mandatory live scenario, or no distinguishable ANN-index evidence does not yield PASS and does not turn ANN into `N/A`.

## Approval record

`not applicable: autonomous mode`

## DO result

`not reached: no DO yet` — PLAN pin only (status writes); ALL-barrier still open; no DO start, no product candidate. Pin report: `.pdca/issue-631/rv1/do-pin-item631.md`.

## CHECK record

`not run: no candidate exists (PLAN pin only; ALL-barrier open)`

## ACT record

`pending`

## Lessons learned

`pending: retrospective not yet conducted`

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/issue-631/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root rv1)
- `.pdca/issue-631/rv1/do-pin-item631.md` → DO pin report for this PLAN-preservation action
- `.pdca/status/issue-631-1.md` → this item cycle status file created (untracked, not committed)
- `.pdca/status/collection-milestone-1.2.4.md` → item-631 row updated to ready/cycle and Progress log appended (same pin action)

## Git state

`status path: .pdca/status/issue-631-1.md — created this cycle · untracked (durable on disk, not committed)` — no product files changed, no add/stage/commit/push/merge in this pin; auto-commit authorized only for the accepted result in ACT, locally on `collection/**`. Baseline: branch `1.2.4`, HEAD `d688d878e544b3394175dc6978c8818691c31ee1`.

## Progress log

2026-12-24T09:16:38Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: item PLAN pinned verbatim, item status created, collection item-631 row updated; DO not started (ALL-barrier open) | .pdca/issue-631/rv1/item-plan.md
