# Cycle status: issue-649 / cycle 2

## Current state

- task: `issue-649` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1/3`
- scope: `milestone-1.2.4 item #649 cycle 2 — fix the EN/RU Raw documentation prefix contradiction (649-SQLITE-RAW-DOC-PREFIX-CONTRADICTION) on the preserved cycle-1 candidate freeze` · status path: `.pdca/status/issue-649-2.md`
- goal: EN/RU Raw sections of `docs/guide/25-sql-batch.md` consistently describe the actual `ProcedureParameter` rules — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `done`
- source: `collection-milestone-1.2.4 item #649, cycle-2 authorization recorded in .pdca/status/issue-649-1.md §Cycle-2 opening (2026-12-25T05:04:17Z)` · context refs: `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/status/issue-649-1.md`, `.pdca/issue-649-N2/rv1/item-plan.md`
- criteria: `649-DOCS, 649-A3, 649-NAMES, 649-BIND, 649-REGRESSION, 649-COMPAT` — exact text in §PLAN record `r1` (source: `.pdca/issue-649-N2/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (inherits `pdca-coder`)
- host skills (selection per cycle 1, **not loaded at pin** — load before DO, honest record): `dotnet-data-access-strategy` (not loaded at pin), `database-performance` (not loaded at pin), `dotnet-xunit` (not loaded at pin), `dotnet-testing-strategy` (not loaded at pin), `dotnet-test-quality` (not loaded at pin), `dotnet-integration-testing` (not loaded at pin), `testcontainers` (not loaded at pin), `dotnet-api-surface-validation` (not loaded at pin), `dotnet-library-api-compat` (not loaded at pin), `dotnet-api-versioning` (not loaded at pin), `dotnet-xml-docs` (not loaded at pin), `dotnet-documentation-strategy` (not loaded at pin). Project `running-integration-tests` applies for any live observation.
- evidence_root: `.pdca/issue-649-N2/rv1/`
- baseline: candidate freeze `6f22b19a11222ace62fa6afcb18c2ee2bdea6c10567192997533cdcbf619ddac` on branch `collection/milestone-1.2.4/task-9-1` @ `d688d878e544b3394175dc6978c8818691c31ee1` (19 tracked files +826/−18, 1 untracked test file), preserved uncommitted in group-9 worktree as the DO starting point; cycle-1 terminal record remains in `.pdca/status/issue-649-1.md`
- iteration: `n=1/3` (DO started 2026-12-25T05:12:56Z; freeze 6f22b19a… re-verified in group-9 worktree task-9-1 @d688d878, 20 porcelain entries)
- footprint reservation (expected overlap area per pinned PLAN, not prescribed edits): EN/RU `docs/guide/25-sql-batch.md` Raw sections (and builder XML docs only if the same wording is repeated there), SQLite observation probes/tests under evidence root; code changes only under the plan's boundary condition (`dependencies: []`)

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #649 — Batch Raw: параметры для BatchBuilder.Raw и VariantTemporaryBatch.Raw — https://github.com/AlexeyShirshov/nextorm/issues/649 (milestone 1.2.4 collection item; cycle-1 contract source is the complete issue body supplied at intake, recorded in `.pdca/issue-649/rv1/item-plan.md`).

Cycle-2 authorization (verbatim user instruction, recorded in full at `.pdca/status/issue-649-1.md` §Cycle-2 opening): "ты сделал новый функционал - исправляй документацию!!!!!!!!!!!"

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-649-N2/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-649-N2/rv1/item-plan.md`). Recorded verbatim as relayed by the planner session; PLAN status `ready`, form `cycle`, compatibility `backward-compatible`, overlays `pdca-dotnet` + `nextorm-pdca`, `N=2`, `r=1`, attempt `n=0` not started. Expected change is documentation only (code changes only under the plan's boundary condition).

Criteria (one line each; authoritative text in the pinned PLAN):

- `649-DOCS` — EN:411/RU:415 vs :417/:421 contradiction eliminated; guides state the actual per-provider prefix/case binding identity (SQLite written prefix preserved, case-sensitive; SQLServer/PG prefix-stripped case-insensitive), physical-batch uniqueness incl. mixed typed/Raw, and Raw Input scope.
- `649-A3` — SQLite mixed typed `$name` + Raw other explicit prefix bind two distinguishable values to their placeholders, with names/input/fact recorded.
- `649-NAMES` — mixed aliasing observed: distinct explicit prefixes accepted, identical full name collides, unprefixed-Raw alias collides; guard non-duplicate of the reverse pair is not a driver guarantee; prior rules not weakened.
- `649-BIND` — SQLite (Microsoft.Data.Sqlite 10.0.12) Size truncation discriminating Raw vs ExecuteRaw; DbType parity at command-property level in a discriminating case (binder basis recorded; SQL `typeof` not a criterion; no driver TypeName).
- `649-REGRESSION` — affected suites green, pass/fail/skip distinguished.
- `649-COMPAT` — backward-compatible against the whole cycle-2 freeze as baseline; existing tests/expectations unchanged, additions only.

Constraints (from pinned PLAN):

- Documentation-first expected change; code changes only for a reproducible contract violation distinguishable from docs/driver limitation, without breaking compatibility; diff = docs + such a fix + added tests. SQLite local; server databases only if needed via authorized routes without new provisioning; no DocFX.
- Git: cycle-2 auto-commit coverage confirmed in facts (original auto-commit grant + return confirmation) — commit on `task-9-1` + fast-forward group-9 only in ACT after PASS; push/main/remote prohibited.
- STOP condition: PASS requires CHECK `met` on all criteria; at `n=3/3` without PASS, ACT incomplete/STOP + escalation, no fourth attempt.

## Approval record

`not applicable: autonomous mode`

## DO result

`candidate ready for CHECK (DO n=1/3 complete, no verdict): EN/RU Raw guide sections + BatchBuilder XML fixed (omit-prefix removed, per-provider identity); reproducible mixed typed/Raw violation fixed in BatchRunner (explicit rendered-prefix typed binding in mixed plans) + DataContext guard (typed effective prefix $, same-full/unprefixed refuse pre-send); additive tests (integration PublicVariantBatchSqliteTests +4, sqlite BatchSqlGenerationTests +2 facts); regressions green — sqlite batch unit 35/35, sqlite integration variant 10/10, sqlserver batch 7/7, postgres batch 20/20, core batch 32/32, sqlite BatchMultipleResult 21/21 (0 failed/0 skipped each); full per-criterion implementation-vs-proof + gaps + delta-vs-freeze in .pdca/issue-649-N2/rv1/do-cycle2.md; uncommitted on task-9-1 (19 tracked +1055/-23 vs HEAD, 1 untracked)`

## CHECK record

`ACCEPTED (summary pinned by DO executor at ACT preparation; full checker text via driver): all six cycle-2 criteria met — 649-DOCS, 649-A3, 649-NAMES, 649-BIND, 649-REGRESSION, 649-COMPAT — on candidate freeze 1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe, counters N=2 r=1 n=1/3. Doc-prefix contradiction defect 649-SQLITE-RAW-DOC-PREFIX-CONTRADICTION refuted for N=2. Freeze reconstruction exact hash match recorded (scratch hash == freeze 6f22b19a…, packet v5 §7). Independence: checker openai/gpt-6.2-sol UNKNOWN vs producer host opencode-go/muse-ember-1.1 variant max.`

## ACT record

`completed 2026-12-25T08:12:14Z — outcome done/accepted (all six cycle-2 criteria met on freeze 1b8f8227…; counters N=2 r=1 n=1/3 preserved). Accepted changes committed on collection/milestone-1.2.4/task-9-1 and group-9 branch fast-forwarded (hashes in §Git state). Notice: not attempted (no push/merge-to-1.2.4/remote action; issue #649 remote status untouched). record: completed`

## Lessons learned

`.pdca/issue-649-N2/rv1/retrospective-cycle-report.md`

## Revision history

`none`

## Defect history

- `649-SQLITE-RAW-DOC-PREFIX-CONTRADICTION` (carried from cycle 1) | first observed `N=1 r=1 n=3/3` (re-CHECK v3), fixes=0 in cycle 1 | 0 | `.pdca/status/issue-649-1.md` §Defect history + §CHECK record | blocking at cycle-1 STOP; to close in cycle 2 (`649-DOCS`). | **Refuted for N=2** by accepted re-CHECK (all six cycle-2 criteria met on freeze 1b8f8227…; see §CHECK record). Prior keys `649-SQLITE-RAW-ALIAS-FALSE-COLLISION` and `649-SQLITE-RAW-PREFIX-COLLAPSE` refuted after fix1 in cycle 1 (preserved in `.pdca/status/issue-649-1.md`, do not reopen).

## Changed files

- `.pdca/issue-649-N2/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root N2 rv1)
- `.pdca/status/issue-649-2.md` → this successor cycle status file created (untracked, not committed)
- `.pdca/status/collection-milestone-1.2.4.md` → item-649 row updated to successor pointers (same pin action)
- `docs/guide/25-sql-batch.md`, `docs/ru/guide/25-sql-batch.md` (group-9 worktree) → DO cycle2: Raw omit-prefix wording replaced with per-provider identity + typed `$b{i}_…` rule (CRLF)
- `src/nextorm.core/Builders/Bulk/BatchBuilder.cs` → DO cycle2: Raw XML doc same wording fix (text only)
- `src/nextorm.core/DataContext/Bulk/BatchRunner.cs` → DO cycle2: explicit rendered-prefix typed binding in mixed plans (prefix-preserving dialect)
- `src/nextorm.core/DataContext/DataContext.cs` → DO cycle2: SQLite guard typed effective prefix = rendered `$`
- `tests/nextorm.integration.tests/Sqlite/Plan/PublicVariantBatchSqliteTests.cs` → DO cycle2: +4 additive tests (A3 execution, `$` refusal, Size parity, DbType property parity) + additive parameter capture in observed command
- `tests/nextorm.sqlite.tests/Dml/BatchSqlGenerationTests.cs` → DO cycle2: +2 additive guard facts (distinct `@` renders, same `$` refuses)
- `.pdca/issue-649-N2/rv1/do-cycle2.md` → DO close-out (per-criterion proof/gaps, delta vs freeze, runs, model self-report)

## Git state

`status path: .pdca/status/issue-649-2.md — created this cycle · untracked (durable on disk, not committed)` — FINAL ACT 2026-12-25T08:12:14Z: candidate tracked-diff sha256 `1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe` verified before staging; explicit paths staged (19 tracked modified + untracked PG test; staged stat 20 files +1113/−23 = candidate +1055/−23 plus PG test +58); committed `c74a3408f9064a989f9cf4c39e3b8f3944a8898a` on `collection/milestone-1.2.4/task-9-1` (message `#649 Batch Raw parameters + SQLite binding identity fix (cycle issue-649 N=2)`, body notes cycle-2 CHECK accepted packet v5, freeze-compat refuted doc defect, no push); group-9 branch fast-forwarded to same tip (tips equal, diff empty); worktree clean post-commit (0 porcelain). Notice: not attempted (no push/merge-to-1.2.4/remote closure).

## Progress log

2026-12-25T05:11:36Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: cycle-2 PLAN pinned verbatim, successor status .pdca/status/issue-649-2.md created, collection row plan_state=ready cycle_id=2 plan_revision=1 attempts=0 status_path successor; DO not started (cycle-1 status untouched, candidate freeze 6f22b19a… unchanged) | .pdca/issue-649-N2/rv1/item-plan.md
2026-12-25T05:12:56Z | DO | revision r1 | attempt 1/3 | DO started n=1/3 successor-item+collection; freeze 6f22b19a11222ace62fa6afcb18c2ee2bdea6c10567192997533cdcbf619ddac verified (git diff sha256, branch collection/milestone-1.2.4/task-9-1 @d688d878, 19 tracked +826/-18, 1 untracked); host skills FULL pack reads before first edit (12 skills, inventory .pdca/issue-649-N2/rv1/host-skills-inventory.txt); no commits | .pdca/issue-649-N2/rv1/host-skills-inventory.txt
2026-12-25T05:36:41Z | DO | revision r1 | attempt 1/3 | DO n=1/3 candidate complete (no verdict/commits): docs EN/RU + BatchBuilder XML omit-prefix fix; BatchRunner explicit typed rendered-prefix binding + DataContext guard typed-effective-prefix fix for reproducible mixed typed/Raw driver failure (probe pre/post); additive tests +6; regressions sqlite-batch 35/35, integration-variant 10/10, sqlserver-batch 7/7, postgres-batch 20/20, core-batch 32/32, sqlite-batchmultiple 21/21; close-out .pdca/issue-649-N2/rv1/do-cycle2.md; uncommitted 19 tracked +1055/-23 +1 untracked on task-9-1 | .pdca/issue-649-N2/rv1/do-cycle2.md
2026-12-25T05:37:51Z | DO | revision r1 | attempt 1/3 | CHECK packet packaged (packaging only, no runs/edits/verdicts/dispatch): .pdca/issue-649-N2/rv1/check-cycle2-packet.md 815 lines sha256 d96aa621c519010dab205ab5237b31507a1a832f5542eae395830ad635441a54 (check.md verbatim + pdca-coder/pdca-dotnet/nextorm-pdca overlay sections verbatim + packet data; head/tail read back, final line marker exact) | .pdca/issue-649-N2/rv1/check-cycle2-packet.md
2026-12-25T05:38:52Z | DO | revision r1 | attempt 1/3 | CHECK packet v2 transport repair (packet repair only, no runs/edits/verdicts/dispatch; candidate frozen, diff sha256 1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe unchanged +1055/-23): host-model evidence for ses_d5462a29bffeQISHwEhHKywu5Q probed read-only schema-first whitelisted (agent=pdca-executor, model id=muse-ember-1.1 providerID=opencode-go variant=max, tokens_reasoning=24665) in .pdca/issue-649-N2/rv1/host-model-evidence.txt; packet v2 = v1 minus marker + addendum + marker, 840 lines sha256 82e7270d4896ba9aff6c92936abb23b4c0996b6c72feec3133c999572b39e74e | .pdca/issue-649-N2/rv1/check-cycle2-packet-v2.md
2026-12-25T08:01:15Z | DO | revision r1 | attempt 1/3 | evidence-only round (candidate frozen diff sha256 1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe verified before/after, counters unchanged, no product/test edits): CHECK v2 pin recorded (A3/NAMES/REGRESSION met; DOCS/BIND/COMPAT unverified; no confirmed defect); docs EN/RU parity observation with full paragraphs + @p/$p walkthrough; BIND2 DbType property discriminating probe (Int32 explicit vs String control, Raw+ExecuteRaw parity, probe-run6-bind2.log); GREEN mixed rerun 2/2 (run-mixed-green-1.log); RED scratch reconstruction BLOCKED environmental (server restart cancelled scratch build at restore, run-mixed-red-scratch-1.log only MemAvailable line, no retry under one-build-at-a-time with foreign lane test active; probe-run3 corroboration noted); freeze-compat equivalence table vs 6f22b19a (no live reruns, equivalence-by-code-path flagged); packet v3 935 lines sha256 bc2f4148fc7215b2c8f6a09cdbaedb76c1a7390380b1e6b514156fab5d6dfcbf (v2 minus marker + round addendum + marker) | .pdca/issue-649-N2/rv1/check-cycle2-packet-v3.md
2026-12-25T08:05:39Z | DO | revision r1 | attempt 1/3 | RED receipt retry in retained scratch copy (evidence only; candidate group-9 untouched, diff sha256 1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe verified after): scratch revert verified (BatchRunner TypedBindName/ExplicitTypedPrefix absent, scratch-vs-candidate diffs BatchRunner 37 / DataContext 38 lines); same MixedTypedAndRaw selection via capped wrapper in scratch → exit 2, total 2 failed 2 (distinct-prefix: driver InvalidOperationException Must add values; same-$: expected conflicts, actual Must add values $p0) — run-mixed-red-scratch-2.log; packet v4 = v3 minus marker + RED addendum + marker, 950 lines sha256 ac8d6ff44362783c03a484cd560756bb44a5263995bf875d8d6bdf8292521118 | .pdca/issue-649-N2/rv1/check-cycle2-packet-v4.md
2026-12-25T08:09:25Z | DO | revision r1 | attempt 1/3 | freeze-compat round 2 evidence-only (candidate frozen 1b8f822719c688f2a23c9cdbc7bd8005c0676baca2e0feb826749d2661850dfe verified before/after; CHECK v4 pin DOCS/A3/NAMES/BIND/REGRESSION met, COMPAT unverified sole remaining, doc-contradiction refuted for N=2): freeze reconstructed EXACT in scratch-only clone+overlay (initial mismatch 60e37411… +828 from 2 surplus blank lines recorded+corrected; final scratch git diff sha256 == freeze 6f22b19a11222ace62fa6afcb18c2ee2bdea6c10567192997533cdcbf619ddac +826/-18); freeze->candidate full-tree compare: exactly 7 differing files, integration tests removed=2 helper lines added=146, sqlite unit removed=0 added=33, untracked PG test sha256 188ea0df…52b identical to cycle-1 record; packet v5 990 lines sha256 a675b57ea6aa40936095fc8a5ff23a58fe9d01309ec2e84c1592c797a6fcf90d | .pdca/issue-649-N2/rv1/check-cycle2-packet-v5.md
2026-12-25T08:11:07Z | DO | revision r1 | attempt 1/3 | ACT preparation (status writes only, no commits/verdicts/dispatch by executor): ACCEPTED re-CHECK summary pinned in §CHECK record (all six criteria met on freeze 1b8f8227… N=2 r=1 n=1/3; doc-contradiction refuted for N=2; freeze reconstruction exact; independence checker openai/gpt-6.2-sol UNKNOWN vs producer opencode-go/muse-ember-1.1 variant max); retrospective handoff prepared (.pdca/issue-649-N2/rv1/retrospective-cycle-handoff.md 86 lines sha256 9e0b2166784514bb94b7c19ede58ca5936daf98c38850267f17bd10b6bbfce94, act.md §Retrospective verbatim + scope inputs); §ACT record open, §Lessons learned pending handoff ref; candidate hash 1b8f8227… re-verified unchanged | .pdca/issue-649-N2/rv1/retrospective-cycle-handoff.md
2026-12-25T08:12:14Z | ACT | revision r1 | attempt 1/3 | FINAL ACT completed: retrospective pinned verbatim (.pdca/issue-649-N2/rv1/retrospective-cycle-report.md) + §Lessons learned exact reference + §ACT record completed together (done/accepted, N=2 r=1 n=1/3, Notice: not attempted); candidate hash 1b8f8227… verified before staging; committed c74a3408f9064a989f9cf4c39e3b8f3944a8898a on task-9-1 (20 files +1113/-23 explicit paths), group-9 fast-forwarded tips equal diff empty, worktree clean; no push/merge-to-1.2.4 | .pdca/issue-649-N2/rv1/retrospective-cycle-report.md
