# Cycle status: issue-632 / cycle 1

## Current state

- task: `issue-632` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=0`
- scope: `milestone-1.2.4 item #632 — MariaDB: version-gated VectorSearch (QCC-018-MARIADB)` · status path: `.pdca/status/issue-632-1.md`
- goal: MariaDB configured version 11.7+ supports the eligible VectorSearch metrics, with refusal on unversioned/older contexts and `DotProduct` refused by name — the §PLAN record and §Original task are authoritative
- phase: `PLAN` · record: `open` · outcome: `pending`
- source: `collection-milestone-1.2.4 item #632 (driver dispatch)` · context refs: `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/issue-632/rv1/item-plan.md`
- criteria: `632-A1, 632-A2, 632-A3, 632-VECTOR, 632-DOT, 632-MODE` — exact text in §PLAN record `r1` (source: `.pdca/issue-632/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (inherits `pdca-coder`)
- selected host skills (load before DO; NOT loaded in this pin): `dotnet-linq-optimization`, `database-performance`, `dotnet-data-access-strategy`, `serialization`, `dotnet-xunit`, `dotnet-testing-strategy`, `dotnet-test-quality`, `dotnet-integration-testing`, `testcontainers`, `dotnet-api-surface-validation`, `dotnet-library-api-compat`, `dotnet-documentation-strategy`; live acceptance also follows project `running-integration-tests`
- evidence_root: `.pdca/issue-632/rv1/`
- baseline: branch `1.2.4` · task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1`
- iteration: `n=0` (1/3 not started until DO starts; ALL-barrier still open)
- footprint reservation (detail in pinned PLAN): MariaDB dialect and vector-value surface (`src/nextorm.mariadb`), MariaDB SQL-generation tests, MariaDB coverage in `tests/nextorm.integration.tests`, EN/RU vector guides and applicable TOCs, QCC support matrix; inherited MySQL or shared-core vector surfaces may overlap (exact shared writes not yet known); no milestone dependency edge (#631 overlap is a scheduler conflict, not a prerequisite)

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #632 — MariaDB: version-gated VectorSearch (QCC-018-MARIADB) — https://github.com/AlexeyShirshov/nextorm/issues/632 (milestone 1.2.4 collection item; contract source is the pinned PLAN).

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-632/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-632/rv1/item-plan.md`). Recorded verbatim as returned by pdca-planner; PLAN status `ready`, form `cycle`, `N=1`, `r=1`, attempt `n=0` not started. DO pin report: `.pdca/issue-632/rv1/do-pin-item632.md`.

Criteria (one line each; authoritative text in the pinned PLAN):

- `632-A1` — SQL-generation tests cover Euclidean/Cosine rendering (`VEC_DISTANCE_EUCLIDEAN`/`VEC_DISTANCE_COSINE`) and the version gate, including refused unversioned/older contexts, without live version discovery.
- `632-A2` — Live MariaDB 11.7+ tests round-trip vectors and execute top-K search, retaining actual server product/version, configured version, round-trip values, and search outcome.
- `632-A3` — EN/RU vector-search docs and support matrix mark `QCC-018-MARIADB` with configured MariaDB 11.7+ as the condition.
- `632-VECTOR` — Literal and bound-parameter vector operands usable with native MariaDB `VECTOR` columns, preserving dimensions and ordered values.
- `632-DOT` — On version-gate-passing contexts, `DotProduct` explicitly refused in a diagnostic naming `DotProduct`, with no substitute metric or distance SQL.
- `632-MODE` — `Exact` returns true nearest K (no silent approximate selection, even with an index); `Approximate` permits MariaDB's native index-backed path only for matching conditions and the eligible `ORDER BY VEC_DISTANCE_*(...)` with `LIMIT` form; behavior when the index is not eligible documented and honored.

Constraints (from pinned PLAN):

- backward-compatible; autonomous mode; auto-commit only locally in accepted ACT on an authorized `collection/**` branch in the cycle worktree; no push; no merge into `main`/default; GitHub issue close/comment/remote mutation not attempted — ACT record `Notice: not attempted`.
- .NET 11; `python3 tools/dotnet-capped.py` for every build-capable `dotnet` command on Linux/WSL; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions only; codegraph-first C# navigation with semantic verification and ignore-aware text search; EN/RU docs and TOCs in the same change; no DocFX; no public links to `docs/specs/**`.
- Live connection gap for A2 (per PLAN): qualifying 12.2.2 server reached by probe `.pdca/milestone-1.2.4/rv1/probe-632-mariadb/` but suite connection NOT established — fixture 11.4 default, `NEXTORM_MARIADB_CONNECTION` env unset in executor env, regular login denied 1045, bridge timeout; no Podman without explicit request. A provider opt-out, a successful 11.4 run, or batch evidence cannot replace A2; any mandatory `unmet`/`unverified` blocks PASS.

## Approval record

`not applicable: autonomous mode`

## DO result

`not reached: no DO yet` — PLAN pin only (status writes); ALL-barrier still open; no DO start, no product candidate. Pin report: `.pdca/issue-632/rv1/do-pin-item632.md`.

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

- `.pdca/issue-632/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root rv1)
- `.pdca/issue-632/rv1/do-pin-item632.md` → DO pin report for this PLAN-preservation action
- `.pdca/status/issue-632-1.md` → this item cycle status file created (untracked, not committed)
- `.pdca/status/collection-milestone-1.2.4.md` → item-632 row updated to ready/cycle and Progress log appended (same pin action)

## Git state

`status path: .pdca/status/issue-632-1.md — created this cycle · untracked (durable on disk, not committed)` — no product files changed, no add/stage/commit/push/merge in this pin; auto-commit authorized only for the accepted result in ACT, locally on `collection/**`. Baseline: branch `1.2.4`, HEAD `d688d878e544b3394175dc6978c8818691c31ee1`.

## Progress log

2026-12-24T09:28:41Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: item PLAN pinned verbatim, item status created, collection item-632 row updated; DO not started (ALL-barrier open) | .pdca/issue-632/rv1/item-plan.md
