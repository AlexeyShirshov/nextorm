# Cycle status: issue-631 / cycle 2

## Current state

- task: `issue-631` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=3`
- scope: `milestone-1.2.4 item #631 cycle 2 — fix 631-ANN-FLOAT32-MATERIALIZATION (QCC-018-CH)` · status path: `.pdca/status/issue-631-2.md`
- goal: Approximate Cosine/Euclidean-L2 materialize correct `double` distances in the existing `double?` contract, preserving ANN participation, Exact behavior and prior refusals — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `done/accepted`
- source: `collection-milestone-1.2.4 item #631 cycle 2 (explicit user authorization recorded in cycle-1 status)` · context refs: `.pdca/status/issue-631-1.md` (N=1 STOP history), `.pdca/issue-631-N2/rv1/item-plan.md`, `.pdca/issue-631-N2/rv1/availability-confirmation.log`, `.pdca/status/collection-milestone-1.2.4.md`
- criteria: `631-N2-LIVE, 631-N2-SHARED, 631-N2-MODES, 631-N2-SQL, 631-N2-DOCS, 631-N2-COMPAT, 631-N2-RED, 631-N2-ENV` — exact text in §PLAN record `r1` (source: `.pdca/issue-631-N2/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (наследует `pdca-coder`)
- selected host skills (from cycle 1, load before DO — record honestly at DO): `dotnet-linq-optimization`, `database-performance`, `dotnet-data-access-strategy`, `dotnet-xunit`, `dotnet-integration-testing`, `dotnet-library-api-compat`, `dotnet-documentation-strategy`; live acceptance also follows project `running-integration-tests`
- evidence_root: `.pdca/issue-631-N2/rv1/`
- baseline: branch `collection/milestone-1.2.4/task-4-1` · HEAD `d688d878e544b3394175dc6978c8818691c31ee1` + preserved uncommitted freeze `3065a4bf86716f7c597d8720cece48f47b52cfd45ecc5dc21e2b5128b8cc91b4` as DO starting point (group-4 worktree)
- iteration: `n=1/3` (DO started this turn; entry n=0 booked 1 at first DO entry per base clauses; freeze 3065a4bf verified before edits: tracked diff sha256 9f21321128b512add50fec37543a9ba75054c2f36fd4dca98f6d08efb81cc35c match, untracked test shas match cycle-1, HEAD d688d878 on collection/milestone-1.2.4/task-4-1 in group-4)
- endpoint: host-raised `nextorm-631-ch-host` RUNNING on `127.0.0.1:15448->8123` + `15449->9000` (ClickHouse 25.8.33.6, availability confirmed prior turn), left for DO; removal only after checker disposition (executor removes container in ACT if still present; pw file `/tmp/nextorm-631-ch.pw` host-removes then); siblings untouched
- constraints: `backward-compatible` preserved; N=1 consent exhausted — no baseline edits relative to N=2 start beyond adding regression tests permitted by `631-N2-COMPAT`; secrets never persisted/logged

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Cycle-2 authorization (verbatim): "исправляй баг, в чем проблема????" — recorded in cycle-1 status `.pdca/status/issue-631-1.md` §Cycle-2 opening (2026-12-25T05:02:56Z) with interpretation: explicit FIX authorization in new cycle `N=2`; r1 STOP at `n=3/3` stands historically, no 4th attempt on r1, no same-revision counter reset.

No user-supplied acceptance criteria beyond the original task; criteria are PLAN-derived (see §PLAN record).

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-631-N2/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-631-N2/rv1/item-plan.md`). Recorded verbatim as returned by pdca-planner; PLAN status `ready`, form `cycle`, `N=2`, `r=1`, attempt `n=0` at entry (DO not opened).

Criteria (one line each; authoritative text in the pinned PLAN):

- `631-N2-LIVE` — live round-trip via NextORM on ClickHouse 25.8; Exact preserves prior distances/order semantics.
- `631-N2-SHARED` — expected nonzero distance materializes as numerically correct `double` in Exact and applicable Approximate combinations; nullable semantics preserved.
- `631-N2-MODES` — Cosine and Euclidean/L2 Approximate materialize with live ANN-index participation per metric (not a scan); filtered/DotProduct Approximate refusals preserved without silent Exact fallback.
- `631-N2-SQL` — SQL forms preserved, or changed forms evidenced against baseline with live ANN plans.
- `631-N2-DOCS` — EN/RU `Distance`/mode claims verified; fixed only if the fix affects described behavior; no DocFX.
- `631-N2-COMPAT` — public contract and N=2-start baseline green (incl. `UnifiedVectorSearchTests`) with no test edits/exclusions beyond adding regression tests.
- `631-N2-RED` — N=1 live RED (`live-round1-tests.log`, Approximate Cosine `InvalidCastException`) credited for the unchanged starting candidate; same-scenario green required.
- `631-N2-ENV` — live evidence bound to this run's confirmed authenticated ClickHouse 25.8.x via the standard NextORM provider; neighboring/unhealthy endpoints untouched; cleanup confirmed after checker disposition.

Constraints (from pinned PLAN):

- backward-compatible; the N=1-consented `UnifiedVectorSearchTests` ClickHouse change is part of the N=2 baseline and consent is exhausted — it must not be edited or reverted in this cycle.
- Autonomous mode; local Git only in ACT after full PASS (commit on `task-4-1`, then permitted local fast-forward of `group-4`; no force, no merge substitute, no push/main/remote changes). GitHub close: `Notice: not attempted` in ACT.
- No live-result credit without a confirmed authenticated standard-provider (ClickHouse.Driver) session to this run-owned server at 25.8.x before crediting; availability probes spent no attempts; `n/3` budget with escalate after a third substantive failed CHECK on one revision.

## Approval record

`not applicable: autonomous mode`

## DO result

`corrective-2 candidate complete, no verdict — N=2 r=1 n=3/3 (history preserved).` Defect `631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION` fixed: discriminated CH Approximate Euclidean custom key-only projection now renders `L2Distance(arrayMap(x -> toFloat64(x), embedding), arrayMap(x -> toFloat64(x), @queryVector))` (internal marker, translator+NormSqlTranslator wiring) — true L2 with or without index substitution; ORDER BY bare preserved (live Skip plans), default/Cosine/Exact/refusals untouched. Red-first permanent tests FAILED pre-fix (live non-indexed id2 0.376060337790153, exit 2), GREEN on final build: builds ×4, SQL-gen 13/13, selector 4/4, Float32 5/5, core 10/10, Unified 11/11 unedited, live 4/4 serialized on 25.8.33.6 (roster 4==execution 4; indexed+non-indexed custom Euclidean true L2, scalar, refusals; scratch dropped). Candidate after: tracked `bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6` (`candidate-after-c2fix.json`); endpoint LEFT RUNNING. Reports: `.pdca/issue-631-N2/rv1/do-cycle2-corrective2.md`, packet `.pdca/issue-631-N2/rv1/check-cycle2-packet-v6.md` sha256 `d08c3f5eb179eca080f799770dbc0a59f389ea1f3e73adc9f85fda40767fa2d7`.

## CHECK record

Re-CHECK ACCEPTED (summary pinned 2026-12-25T10:10:21Z, driver-supplied; full checker text via driver): **all eight criteria met** — `631-N2-LIVE`, `631-N2-SHARED`, `631-N2-MODES`, `631-N2-SQL`, `631-N2-DOCS`, `631-N2-COMPAT`, `631-N2-RED`, `631-N2-ENV-at-check` — on freeze `bcbae35dc309…` at `N=2 r=1 n=3/3`. Defect `631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION` **refuted** (fix1 red exit2 0.376… → green exit0 in corrective-2); no recurrence. Independence host-verified (packet v2 §8): both DO sessions (cycle-1 `ses_d57b06204ffeX83kl0QQQNWOB2`, cycle-2 `ses_d545afa65ffeBHQv6QJlgxVMku`) agent `pdca-executor` model `muse-ember-1.1/max` vs checker `gpt-6.2-sol` variant UNKNOWN. Prior CHECK summaries preserved in progress history (v3 SHARED sole blocker → corrective-2).

## ACT record

`completed 2026-12-25T10:12:33Z — outcome: done/accepted. Counters N=2 r=1 n=3/3. All eight criteria met at re-CHECK on freeze bcbae35d… (packet v6); defects 631-ANN-FLOAT32-MATERIALIZATION (cycle-1 escalated, fixed), 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE (fix1, refuted indexed case), 631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION (fix2, refuted) — no recurrence. ENV cleanup verified prior turn stands: nextorm-631-ch-host (de071a30ea22…6535) stop+rm exit0 by exact id, pw file deleted unread, absent ps/ps-a, ports 15448/15449 closed, 558 siblings presence-only untouched. Commit dfced2f29aa2138df53f592d2e98b6f59b5fd74d on collection/milestone-1.2.4/task-4-1 (26 explicit files, tracked candidate bcbae35d… verified pre-stage; staged tracked subset sha matched), group-4 fast-forwarded (tips equal dfced2f29aa2138df53f592d2e98b6f59b5fd74d, diff empty), worktree clean. Notice: not attempted — no push, no merge to 1.2.4/main, no remote close/comment; issue #631 remains open on GitHub for owner review/merge (PlanningStatus transition is driver's).`

## Lessons learned

Model ID: `gpt-6.2-sol` · effort/variant: `UNKNOWN`

## ACT retrospective — issue #631, cycle 2

**Scope.** Analysis only, based on the supplied 83-line handoff (`retrospective-cycle-handoff.md`, supplied SHA-256 `527ad882707bc3482fb30958dffdd1705628bde568cff717501ae2e5529a865f`). The accepted result is unchanged. Cycle 2 finished at `N=2 r=1 n=3/3`; the evidence rounds did not consume attempts. Cycle 1’s STOP remained historical, not a fourth attempt.

**What worked.** Reader-side Float32 widening addressed the materialization failure without changing the SQL. CHECK-driven probes then separated that failure from a second one: ClickHouse could return squared L2 for an indexed custom projection while the plain-table query returned true L2. The final correction used a permanent live regression that failed on the plain-table case before the fix and passed afterward. The indexed case also passed with ANN participation evidenced separately by the Skip plan. The cleanup receipts record removal of the exact owned container and its password file, closed ports, and unchanged sibling-container presence.

**What did not work.** The first green run did not cover the custom selector that exposed squared L2. The next correction, projection-side `sqrt`, passed the indexed case but corrupted the plain-table case, turning a true distance of about `0.14142` into about `0.37606`. The early probes also needed tie-order and tolerance corrections before they isolated the product defect. Separately, concurrent build pressure caused refused starts and interrupted builds; the handoff records these as infrastructure failures, not product failures.

### Lessons learned

1. **Test both execution paths before correcting provider-dependent values.** For an optimizer-sensitive distance projection, test the same parameterized custom-selector query on indexed and plain tables. Assert the distance against a known value on both paths, and check the indexed plan separately. A correct value alone does not prove ANN participated; a Skip plan alone does not prove the value is correct. Evidence: `check-cycle2-packet-v3.md` §9, `-v5.md` §11, `-v6.md` §12.
2. **Promote the smallest probe that distinguishes the failure into the permanent regression.** Avoid incidental tie-order assumptions, choose a tolerance that still separates true L2 from squared L2 and `sqrt(true L2)`, and retain the before-fix failure and after-fix pass. That makes the regression a test of the defect rather than merely a test that the query runs. Evidence: `n2-shared-*`, `corrective2-red-*`, `c2fix-*`.
3. **Keep infrastructure retries tied to the same candidate.** If shared memory pressure interrupts verification, retry through the capped wrapper on the same frozen candidate after capacity is available. Record the interruption separately from test outcomes and leave other lanes’ build servers alone. Evidence: handoff §Counters, defects and infrastructure notes; candidate identity in `candidate-after-c2fix.json`.

**Limits.** The handoff summarizes the final re-CHECK and points to the underlying artifacts; those were not independently reread, and no verification or endpoint contact was performed for this retrospective. The recorded ClickHouse mechanism was demonstrated on `25.8.33.6`, not across versions. The acceptance benchmark did not exercise the ClickHouse materializer and does not establish its performance.

**Completion signal:** Retrospective analysis complete; raw report ready for executor pinning in `## Lessons learned`.

Source: `.pdca/issue-631-N2/rv1/retrospective-cycle-report.md` (verbatim as received, pinned at this ACT closure).

## Revision history

`none`

## Defect history

- `631-ANN-FLOAT32-MATERIALIZATION | N=1 r=1 n=3/3 observed | fixes=0 in N=1 | .pdca/issue-631/rv1/live-round1-tests.log; .pdca/status/issue-631-1.md §§CHECK record/Defect history | escalate-bound implementation defect; N=1 terminal STOP; successor N=2 authorized to fix`
- `631-DOCS-VERSION-SCOPE | N=1 r=1 n=1/3 observed | fixes=1 (n=2/3) | .pdca/issue-631/rv1/do-corrective.md | closed at Re-CHECK v2 (631-DOCS met in N=1)`
- `631-BASELINE-TEST-ASSERTION | N=1 r=1 n=1/3 observed | fixes=1 restore (n=2/3) + consented scoped fix (n=3/3) | .pdca/issue-631/rv1/do-corrective.md; test-postgres-unified-consent.log | closed under recorded consent at Re-CHECK v3; consent exhausted, baseline at N=2 start includes that change`

- `631-ANN-EUCLIDEAN-SELECTOR-DISTANCE | N=2 r=1 n=1/3 observed | fixes=0 at observation; corrective DO n=2/3 fixes=1 candidate complete (new SQL-gen tests 4/4 + live custom numeric 3/3 green on final build; CHECK re-judgement pending) | .pdca/issue-631-N2/rv1/n2-shared-observations-r3.log; check-cycle2-packet-v3.md §9.1 | CHECK v3 confirmed defect, SHARED sole blocker; corrective minimal fix at projection/materialization seam, ANN participation preserved`

- `631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION | N=2 r=1 n=2/3 observed | fixes=0 at observation; corrective-2 DO n=3/3 fixes=1 candidate complete (Float64 projection form; red failed pre-fix, live 4/4 green; CHECK re-judgement pending) | .pdca/issue-631-N2/rv1/n2r2-observations.log; check-cycle2-packet-v5.md §11.2 | CHECK v4 confirmed; sqrt projection corrupts when no index substitution; corrective-2 seeks projection expression true in both cases`

## Changed files

- `.pdca/issue-631-N2/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root N2 rv1)
- `.pdca/status/issue-631-2.md` → this successor cycle status file created (untracked, not committed)
- `.pdca/issue-631-N2/rv1/verify_freeze.py` + `.pdca/issue-631-N2/rv1/freeze-verify.json` → freeze/RED binding verification (DO start)
- `.pdca/status/collection-milestone-1.2.4.md` → item-631 row updated to successor pointers (same pin action)

## Git state

`status path: .pdca/status/issue-631-2.md — created this cycle · untracked (durable on disk, not committed)` — accepted candidate committed locally 2026-12-25T10:12:33Z: commit `dfced2f29aa2138df53f592d2e98b6f59b5fd74d` on `collection/milestone-1.2.4/task-4-1` in group-4 worktree (26 explicit files: 22 tracked candidate files + 4 additive test files; staged tracked-subset sha256 `bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6` verified pre-commit). Local fast-forward of `collection/milestone-1.2.4/group-4` from `d688d878e544b3394175dc6978c8818691c31ee1` to `dfced2f29aa2138df53f592d2e98b6f59b5fd74d` via update-ref with old-value guard; tips equal, diff empty. Worktree clean post-commit. No push, no merge toward 1.2.4/main, no remote changes. Notice: not attempted.

## Progress log

2026-12-25T05:20:01Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: cycle-2 PLAN pinned verbatim, successor status .pdca/status/issue-631-2.md created (N=2 r=1 n=0), collection item-631 row updated to successor pointers; DO not opened | .pdca/issue-631-N2/rv1/item-plan.md
2026-12-25T05:21:53Z | DO | revision r1 | attempt 1 | DO started n=1/3 (entry n=0 -> first DO books 1): freeze 3065a4bf... verified before edits (tracked diff sha 9f213211... match, untracked shas match, HEAD d688d878 task-4-1 group-4); RED binding verified to live-round1-tests.log Approximate Cosine InvalidCast Single->Double at ToList (current line207, test sha unchanged) — credited per 631-N2-RED, no fresh RED reproduced; host-raised CH endpoint left running, no edits yet | .pdca/issue-631-N2/rv1/freeze-verify.json
2026-12-25T08:01:16Z | DO | revision r1 | attempt 1 | DO resume-check: background live build (sh_2ac0a678...) cancelled by server restart during integration build (07:13:08Z gate passed, providers built, no EXIT/live receipt); endpoint UP 25.8.33.6 left running; fix+unit proof complete, live receipt is the sole gap; no retry beyond recorded logic this turn, no edits/commits/verdict/removal | .pdca/issue-631-N2/rv1/do-cycle2.md; .pdca/issue-631-N2/rv1/resume-check.json; .pdca/issue-631-N2/rv1/build-integration.log
2026-12-25T08:08:15Z | DO | revision r1 | attempt 1 | DO completed (no verdict): live receipt on host endpoint 25.8.33.6 — build exit0, discovery roster 2 == execution 2/2 (Exact + Approximate Cosine/L2 PASSED, EXPLAIN Skip idx631_cos/idx631_l2, refusals live, scratch dropped); fix reader-side widening only, SQL unchanged; endpoint left running; candidate tracked sha a2c6496c...; CHECK packet assembled | .pdca/issue-631-N2/rv1/do-cycle2.md; .pdca/issue-631-N2/rv1/live-cycle2-run-tests.log; .pdca/issue-631-N2/rv1/live-cycle2-run-done.json
2026-12-25T08:08:35Z | DO | revision r1 | attempt 1 | CHECK packet ready (packaging only, no runs/verdict): .pdca/issue-631-N2/rv1/check-cycle2-packet.md 894 lines sha256 13c54429d0c52eb87b6f3a129358249f913e3c32a056c3299f3096b505396719 marker-verified last line; candidate unchanged uncommitted on task-4-1; endpoint left running; driver forwards packet path to fresh checker | .pdca/issue-631-N2/rv1/check-cycle2-packet.md
2026-12-25T08:09:45Z | DO | revision r1 | attempt 1 | CHECK packet v2 assembled (transport repair only, no runs/edits/verdicts): .pdca/issue-631-N2/rv1/check-cycle2-packet-v2.md 929 lines sha256 debeae0cf25e31460c98cbaef4d15649a3d8ef86a38b5365be48fa54d3cb0a9f marker-verified last line, prefix identical to v1 minus marker; host-model evidence addendum (cycle-2 ses_d545afa65ffeBHQv6QJlgxVMku + cycle-1 ses_d57b06204ffeX83kl0QQQNWOB2, whitelisted id/agent/model, both muse-ember-1.1/pdca-executor); candidate tracked sha unchanged a2c6496cdc6ffddacd4c3099b12b2c24d4a6c1e9dfaac955e29d4a5e46140f4e; driver forwards to checker | .pdca/issue-631-N2/rv1/check-cycle2-packet-v2.md
2026-12-25T08:36:24Z | DO | revision r1 | attempt 1 | Evidence round1 (CHECK-driven, frozen candidate, no verdict): shared-distance matrix probe attempts disclosed (tie/ANN-tol probe defects; r3 finding Approximate/custom/Euclidean squared-L2 from index, Double/ascending; scalar-Euclid gap); affected baseline CH selections 15+34+12 exit0; acceptance benchmark exit0 wall128.3s<=240s ratios improved, CH materializer not in acceptance scope; probe deleted, BDN artifacts restored, candidate tracked sha unchanged a2c6496cdc6ffddacd4c3099b12b2c24d4a6c1e9dfaac955e29d4a5e46140f4e; packet v3 979 lines sha256 825f1f7941070be65e06583064dba7be1a59a053ad1fc0d5cb65f891b7bfc9a0 | .pdca/issue-631-N2/rv1/check-cycle2-packet-v3.md
2026-12-25T09:28:15Z | DO | revision r1 | attempt 2 | CORRECTIVE DO started n=2/3 for 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE (CHECK v3: SHARED unmet sole blocker, all else met, cached-path met; n=1/3 history preserved, fixes=1 corrective in progress); candidate frozen a2c6496c... + this fix only; mechanism investigation first (default vs custom paths + live index probes), no product edits yet; endpoint left running | .pdca/issue-631-N2/rv1/do-cycle2.md
2026-12-25T09:44:29Z | DO | revision r1 | attempt 2 | CORRECTIVE complete (no verdict): 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE fixed via builder sqrt-decided projection (CH Approx Euclid custom key-only selectors; ORDER BY bare preserved); final build all green (SQLgen13/selector4/regression5/core10/Unified11/live3of3 on 25.8.33.6, plans Skip preserved, scratch dropped); candidate tracked 642ea2c8d7d6dc6d7c96244b7f223638847863736c9cc908404da49d023de925; packet v4 991 lines sha256 e30494ac3687de1ea579d544d8ee0ea48a42bd3b1f92052120b7245cd1e1717e; endpoint left running | .pdca/issue-631-N2/rv1/do-cycle2-corrective.md; .pdca/issue-631-N2/rv1/check-cycle2-packet-v4.md
2026-12-25T09:46:24Z | CHECK | revision r1 | attempt 2 | CHECK verdict summary pinned (driver-supplied, evidence round 2 start): SHARED/SQL unverified; LIVE/MODES/DOCS/COMPAT/RED met (defect 631-ANN-EUCLIDEAN-SELECTOR-DISTANCE refuted for the reproduced indexed case); ENV met-at-check (container still running); counters unchanged N=2 r=1 n=2/3; candidate frozen tracked 642ea2c8d7d6dc6d7c96244b7f223638847863736c9cc908404da49d023de925 verified before round; endpoint left running | .pdca/issue-631-N2/rv1/check-cycle2-packet-v3.md
2026-12-25T09:52:01Z | DO | revision r1 | attempt 2 | Evidence round2 complete (no verdict/edits): indexed corrected custom Euclid GREEN (Skip idx631_l2 param-form plan bound, true-L2 rows Double); NON-indexed same query CORRUPTED to sqrt(true L2) (id2 0.376060337790153, deltaVsSqrtTrue 4.7e-09) — finding routed to CHECK for corrective n=3, not fixed; probe deleted, candidate tracked 642ea2c8d7d6dc6d7c96244b7f223638847863736c9cc908404da49d023de925 verified after; packet v5 1055 lines sha256 234f7c5bd0237fcf6d0fb0db960fdff0d46888ccd881cc4bc07b84a746818bb0; endpoint left running | .pdca/issue-631-N2/rv1/check-cycle2-packet-v5.md; .pdca/issue-631-N2/rv1/n2r2-observations.log
2026-12-25T09:53:37Z | DO | revision r1 | attempt 3 | CORRECTIVE-2 DO started n=3/3 (last attempt this revision; n=1/3,n=2/3 history preserved) for 631-ANN-EUCLIDEAN-SELECTOR-NOSUBSTITUTION (CHECK v4: SHARED sole blocker, fix1 refuted indexed case, non-indexed sqrt corruption id2 0.37606034 vs true 0.14142137); candidate frozen 642ea2c8d7d6dc6d7c96244b7f223638847863736c9cc908404da49d023de925 verified + this fix only; mechanism probes first, red-first regression before fix; endpoint left running | .pdca/issue-631-N2/rv1/check-cycle2-packet-v5.md
2026-12-25T10:08:44Z | DO | revision r1 | attempt 3 | CORRECTIVE-2 complete (no verdict): non-substitution sqrt corruption fixed via Float64 arrayMap projection form (indexed+plain true L2, ORDER BY Skip preserved); red exit2 pre-fix -> final build all green (live 4/4 roster==execution); candidate tracked bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6; packet v6 1067 lines sha256 d08c3f5eb179eca080f799770dbc0a59f389ea1f3e73adc9f85fda40767fa2d7; endpoint left running | .pdca/issue-631-N2/rv1/do-cycle2-corrective2.md; .pdca/issue-631-N2/rv1/check-cycle2-packet-v6.md
2026-12-25T10:10:21Z | ACT | revision r1 | attempt 3 | ACT preparation: ACCEPTED verdict summary pinned (all eight met on bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6, defect NOSUBSTITUTION refuted, independence host-verified packet v2 §8); candidate hash verified unchanged bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6; ENV cleanup + retrospective handoff follow this turn; ACT record open pending retrospective, no commits yet | .pdca/status/issue-631-2.md
2026-12-25T10:10:50Z | ACT | revision r1 | attempt 3 | ACT preparation (status writes + authorized cleanup only, no commits/edits/runs): ACCEPTED-all-eight verdict pinned (candidate bcbae35dc3090da07859a1c9fa1b751c9ebf4f5b8f32381408456c0a40a18af6 verified unchanged); ENV cleanup complete — nextorm-631-ch-host de071a30ea22…6535 stop+rm exit0 by exact id, pw file deleted unread, absent ps/ps-a, ports 15448/15449 closed, 558 siblings presence-only untouched; retrospective handoff prepared 83 lines sha256 527ad882707bc3482fb30958dffdd1705628bde568cff717501ae2e5529a865f; ACT open pending retrospective report, Lessons pending | .pdca/issue-631-N2/rv1/retrospective-cycle-handoff.md; .pdca/issue-631-N2/rv1/n2-act-cleanup.log
2026-12-25T10:12:33Z | ACT | revision r1 | attempt 3 | FINAL ACT completed: retrospective pinned verbatim in Lessons learned (source .pdca/issue-631-N2/rv1/retrospective-cycle-report.md), ACT record completed done/accepted N=2 r=1 n=3/3 (ENV cleanup verified prior turn stands, Notice: not attempted); commit dfced2f29aa2138df53f592d2e98b6f59b5fd74d on task-4-1 (26 explicit files, tracked bcbae35d... verified) + group-4 fast-forwarded tips equal diff empty, worktree clean; collection item-631+group-4 done (merge barrier later) | .pdca/issue-631-N2/rv1/retrospective-cycle-report.md; .pdca/issue-631-N2/rv1/final-act-commit.json
