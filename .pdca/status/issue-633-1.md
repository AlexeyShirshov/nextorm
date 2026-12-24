# Cycle status: issue-633 / cycle 1

## Current state

- task: `issue-633` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=0`
- scope: `milestone-1.2.4 item #633 — OData: SelectGroup and SelectGroupHaving lowering (PEX-001-ODATA, PEX-002-ODATA)` · status path: `.pdca/status/issue-633-1.md`
- goal: deliver both inferred grouping operators over OData via the existing `$apply` grouping/aggregation and having-filter semantics, preserve pre-request rejection, no client grouping fallback, and document both capabilities — the §PLAN record and §Original task are authoritative
- phase: `PLAN` · record: `open` · outcome: `pending`
- source: `collection-milestone-1.2.4 item #633 (driver dispatch)` · context refs: `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/issue-633/rv1/item-plan.md`
- criteria: `I633-A1, I633-A2, I633-A3, I633-R1, I633-R2, I633-R3, I633-S1, I633-C1` — exact text in §PLAN record `r1` (source: `.pdca/issue-633/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (inherits `pdca-coder`)
- selected host skills (load before DO; load status honestly not loaded at pin): `dotnet-linq-optimization`, `dotnet-data-access-strategy`, `dotnet-xunit`, `dotnet-testing-strategy`, `dotnet-test-quality`, `dotnet-integration-testing`, `dotnet-documentation-strategy`; conditional `dotnet-api-surface-validation` + `dotnet-library-api-compat` if the public API surface is touched (compatibility binding either way). Per pinned PLAN: driver confirmed `nextorm-pdca` loaded, not that selected host skills are loaded — do not claim loaded; driver must satisfy the repo pre-PLAN/DO loading rule before dependent DO and must not dispatch DO with applicable loads outstanding
- evidence_root: `.pdca/issue-633/rv1/`
- baseline: branch `1.2.4` · task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1` · origin `AlexeyShirshov/nextorm`
- iteration: `n=0` (not started until DO starts; ALL-barrier still open)
- footprint reservation (detail in pinned PLAN): inferred grouping extensions and their shared query-state boundary; OData translation and grouped materialization; OData local HTTP tests; EN/RU extensions/grouping docs and applicable TOCs; support matrix; exact writable files not established — shared query state and support matrix flagged as potential write overlaps; no other milestone item's result is a prerequisite, existing explicit OData translation path is present

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #633 — OData: SelectGroup and SelectGroupHaving lowering (PEX-001-ODATA, PEX-002-ODATA) — https://github.com/AlexeyShirshov/nextorm/issues/633 (milestone 1.2.4 collection item; contract source is the complete issue body supplied at intake, recorded in the pinned PLAN).

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-633/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-633/rv1/item-plan.md`). Recorded verbatim as returned by pdca-planner; PLAN status `ready`, form `cycle`, `N=1`, `r=1`, attempt `n=0` not started. DO pin report: `.pdca/issue-633/rv1/do-pin-item633.md`.

Criteria (one line each; authoritative text in the pinned PLAN):

- `I633-A1` — Local HTTP service tests assert both the `$apply` request shape and materialized grouped rows for `SelectGroup` and `SelectGroupHaving` (having filters after grouping).
- `I633-A2` — Existing explicit-`GroupBy` OData tests keep passing unchanged.
- `I633-A3` — EN/RU extensions/grouping docs and the support matrix mark `PEX-001-ODATA` and `PEX-002-ODATA`.
- `I633-R1` — Inferred grouping with a non-mapped key fails before any HTTP request for that invocation.
- `I633-R2` — Inferred grouping with an unsupported aggregate fails before any HTTP request for that invocation.
- `I633-R3` — An invalid grouping condition, where supplied, fails before any HTTP request for that invocation.
- `I633-S1` — Grouping evaluated by the service with no client grouping fallback; non-translatable grouping must not succeed by grouping detail rows locally (ordinary materialization allowed).
- `I633-C1` — If shared paths are affected, existing callers outside newly supported OData cases retain public contracts/behavior; baseline tests not weakened.

Constraints (from pinned PLAN):

- backward-compatible; autonomous mode; auto-commit only locally in accepted ACT on authorized `collection/**` branches in the current repo's persistent cycle worktree (original `автокомит` grant / `M124-ACT` / collection exception; combined local integration targeting `1.2.4` is parent's under that exception, no additional merge authority here); no push to any branch; no merge into `main`/the default branch; no remote issue closure/comment/publication (exact-content approval absent) — ACT record `Notice: not attempted`, do not claim issue closed.
- .NET 11; `python3 tools/dotnet-capped.py` for every build-capable `dotnet` command on Linux/WSL; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions only; ignore-aware search; codegraph-first C# navigation with semantic verification; preserve issue-required local HTTP evidence and applicable project live-provider evidence for affected paths; EN/RU docs and applicable TOCs in same change; no DocFX; no public links to `docs/specs/**`; no new full-suite coverage or mutation gate; version status under `.pdca/status/**`, evidence under `.pdca/<task>/rv<k>/**`.
- Independent item CHECK must report observed outcomes for every mandatory criterion; unmet/unverified blocks PASS and accepted-change commit; unavailable evidence is a gap not a waiver; no part of #633 deferred beyond 1.2.4; parent combined CHECK cannot replace item CHECK; unauthorized public-break conflict returns to driver, contract not weakened.

## Approval record

`not applicable: autonomous mode`

## DO result

`not reached: no DO yet` — PLAN pin only (status writes); ALL-barrier still open; no DO start, no product candidate. Pin report: `.pdca/issue-633/rv1/do-pin-item633.md`.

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

- `.pdca/issue-633/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root rv1)
- `.pdca/issue-633/rv1/do-pin-item633.md` → DO pin report for this PLAN-preservation action
- `.pdca/status/issue-633-1.md` → this item cycle status file created (untracked, not committed)
- `.pdca/status/collection-milestone-1.2.4.md` → item-633 row updated to ready/cycle and Progress log appended (same pin action)

## Git state

`status path: .pdca/status/issue-633-1.md — created this cycle · untracked (durable on disk, not committed)` — no product files changed, no add/stage/commit/push/merge in this pin; auto-commit authorized only for the accepted result in ACT, locally on authorized `collection/**` branches. Baseline: branch `1.2.4`, HEAD `d688d878e544b3394175dc6978c8818691c31ee1`.

## Progress log

2026-12-24T09:27:59Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: item PLAN pinned verbatim, item status created, collection item-633 row updated; DO not started (ALL-barrier open) | .pdca/issue-633/rv1/item-plan.md
