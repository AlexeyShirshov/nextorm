# Cycle status: issue-561-follow-on-fo2 / cycle 1

## Current state

- task: `issue-561-follow-on-fo2` · form: `incremental` · specialized skill: `pdca-dotnet` + `nextorm-pdca`
- mode: `autonomous`
- cycle: `FO2 / N=1` · revision: `r=1` · attempt: `n=1/3`
- scope: `JoinIntoProjectionFactory.Create` / `JoinIntoStitcher` · status path: `.pdca/status/issue-561-follow-on-fo2.md`
- goal: Preserve projection and stitching behavior and remove at least one targeted full key with positive net delta.
- phase: `ACT` · record: `completed` · outcome: `accepted at follow-on scope`
- source: separate follow-on boundary PLAN · context refs: `.pdca/status/issue-561-aot-joininto-m2m.md`, `.pdca/status/issue-561-follow-on-fo1.md#act-record`
- criteria: `FO2-M/R/L/C/P` — exact text in PLAN r1, with original A1–A4 in `.pdca/issue-561-joininto/rv1/plan-r1.md`.
- Checkpoint: FO2 ACT closed and accepted at follow-on scope; next continuation is a boundary decision on the remaining 4 scoped keys/profile (`IsAnonymousType` 2, `JoinedReturningProjection.ShapeColumns` 1, `JoinIntoProjectionFactory.Create` IL3050 1) versus whole-goal CHECK. No successor packet opened; whole-goal #561 remains incomplete.

## Original task

бери следующую задачу 561

## PLAN record

### r1

`.pdca/issue-561-joininto/rv1/plan-fo2-step1.md`

## Approval record

`not applicable: autonomous mode`

## DO result

Final DO state: frozen candidate `7f724bdceb2628e7319ef4eb5da1dec472ea10f7d98ebfa8d3a603a3c4801a51` accepted by CHECK; locked-provider evidence reconciled 172/172; no further DO work. Historical interim lines below retain their recording-time state.

Locked provider proving complete: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-locked-providers.md`. Matched 172/172 expected native results under canonical locking, per-group cleanup verified, product freeze unchanged. The earlier blocked live and transport states are superseded; candidate recheck handoff ready, not dispatched.

Common lock follow-up: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-common-lock.md`. Two independent native clients proved same-file contention through the default WSLC session and ran the separate native CIM preflight under the held lock. Native adapter reconciliation is pending through the driver; five live provider actions remain unlaunched. This supersedes the prior uncertainty about whether the session's actual lock file can coordinate cooperating Windows clients.

Canonical lock recovery: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-lock-route.md`. WSLC engine and images verified; the unresolved prerequisite is the canonical lock domain plus competing-host visibility. Five locked actions remain blocked before launch; blocked ACT continuation prepared for driver, no closure.

Round 2 evidence-only report: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-round2.md`. Cold comparison remeasured with launch receipts; all five locked provider actions blocked before launch.

Current round 1/2 evidence-only result: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-round1.md`. Freeze unchanged; five action observations recorded; recheck not ready.

`FO2-factory-stitcher`: implemented, frozen. Final evidence-only DO report: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-final-evidence.md`; final freeze `--check MATCH` in `freeze-recheck-final.log` under the same attempt. Serial provider reconciliation: PostgreSQL 41/41, SQL Server 41/41, MySQL 41/41, MariaDB 21/21, ClickHouse 28/28; five owned containers removed. Bounded candidate cold measurement covered full arities 3/4/8 (prefixes 2/3/7), no applicable fallback. Initial and continuation reports below are historical.

Initial DO report: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report.md`. Continuation result: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-continuation.md`; candidate identity: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/freeze.json`. Both profiles 5→4, net +1 measured (no acceptance/credit); builds 0/0, unit 4558/4558, SQLite 57/57, parity 4 pairs, cached perf 12/12.

## CHECK record

Accepted FO2 verdict (final CHECK → ACT): `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/check-fo2-r1-accepted.md`, SHA-256 `d9e6c3356279e2f7d7ec84f94e74543d268abc958f004b4ab61029131e86ec96`. Independent `pdca-check` accepted FO2 at follow-on scope on the unchanged candidate; FO2-M/R/L/C/P all met. Host basis recorded in the original: producer `openai/gpt-6.2-sol`, judge `openai/gpt-6.1-terra#max`; supplied handoff digest `98e4a05d139b1801f917ec02b95d09e6fae01746eeb44759a227d51ce2fb5c97`. Whole-goal remains incomplete: factory IL3050, two `IsAnonymousType` keys and `JoinedReturningProjection.ShapeColumns` remain open; issue #561 remains In progress. Prior non-accepted reports below remain unchanged.

Incoming round-1 recheck (the source for round-2 work): `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/check-incoming-report-fo2-r1-recheck-complete.md`, SHA-256 `4bb1fe5b6ac0410fb0702565af75445da3870e0ff68190ee3101332c0e1ad7bd`. Host basis in original: producer `openai/gpt-6.2-sol`, judge `openai/gpt-6.1-terra#max`. Driver-forwarded excerpt `round2-check-driver-forwarded.md` unchanged. Candidate recheck handoff ready, not dispatched: `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-locked-recheck.md`, SHA-256 `98e4a05d139b1801f917ec02b95d09e6fae01746eeb44759a227d51ce2fb5c97`.

Round 1 incoming CHECK: complete original `pdca-check` verdict `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/check-incoming-report-fo2-r1-complete.md`, SHA-256 `4930c029deefeeeade698e1922d8dfd4ed8c8bc2bbc686664d4be33f6284f502`. Host basis in original: producer `openai/gpt-6.2-sol`, judge `openai/gpt-6.1-terra#max`. Driver-forwarded excerpt preserved unchanged. Recheck ready, not dispatched: `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-round1-recheck.md`, SHA-256 `c10960adf3651f23da683666657472ccc52263ff1ce6b9cda3078ea8483087d8`.

`not run: final evidence handoff ready, not dispatched by DO`. `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-final-evidence.md`, SHA-256 `7e9530d4d643d15bb833b38495263faa2ffde6b9fa7fa1c14771310b49c53453`. Earlier handoff preserved at `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1.md`, SHA-256 `d45474d6b8275c85dca9681e9067950e99a131d73bfa35eadcd95964ea030216`.

## ACT record

Outcome: accepted at follow-on scope (CHECK → ACT; independent CHECK accepted FO2 on the unchanged candidate). Criteria outcome: FO2-M, FO2-R, FO2-L, FO2-C and FO2-P all `met` per the accepted report reference above. Credited **+1** once (both profiles **5→4** scoped full keys/profile; deduplicated net **+1**); campaign cumulative ledger **+18 net**. Remaining scoped keys/profile: **4**, recorded open/accounted-open and not justified — `IsAnonymousType` (2), `JoinedReturningProjection.ShapeColumns` (1), `JoinIntoProjectionFactory.Create` IL3050 (1). Completed work: metadata-identity resolver replacement in `JoinIntoStitcher.cs` with additions-only regression test; qualified both-profile delta; locked serial provider lane 172/172 native-ID results; evidence-only rooting, domain, compatibility and cold-comparison proofs. Evidence pointers: accepted verdict `check-fo2-r1-accepted.md`; `do-report-locked-providers.md`; `locked-provider-reconciliation.json`; `round2-cold.log`; `round1-source.log`; `round1-api.log`; prior CHECK reports below. Limitations: locked-server evidence is scoped to the recorded host/session coordination domain and run-owned endpoints; parity evidence covers recorded SQLite/in-memory shapes; no server NativeAOT parity or universal projection coverage; cold timings are whole-query batches. Process defects: `D561-fo2-server-shared-lock-missing` confirmed historical deviation with current proof gap closed by the compliant lane; `D561-fo2-cold-output-buffered` confirmed non-product finding with no effect on FO2 acceptance; both recorded in `docs/specs/design/D561-pdca-process-defects.md`. ACT CLOSED at 2026-12-17T19:07:46Z; retrospective recorded verbatim in Lessons learned from `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/retrospective.md` (SHA-256 `b0badcee21f6cd849cb8e981b6ca0c4ae0f23cbc9edbbb4fbd80742bafcd0fee`; completion signal "FO2 retrospective complete."). Handoff: next continuation is a boundary decision on the remaining 4 scoped keys/profile versus whole-goal CHECK; no successor packet opened; whole-goal #561 remains incomplete; issue #561 In progress. Authorized local commit pair recorded in Git state (post-commit record uncommitted per pattern).

## Lessons learned

Exact source: `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/retrospective.md` (SHA-256 `b0badcee21f6cd849cb8e981b6ca0c4ae0f23cbc9edbbb4fbd80742bafcd0fee`).

```markdown
## FO2 retrospective

Evidence paths below are relative to `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/`.

1. **Implementation and proof.** Tracing the consumer showed that a generic argument alone could not supply the required closed `PropertyInfo`, particularly with repeated slot types. Metadata-identity binding, candidate-bound parity and full-key reconciliation supported the narrow stitcher result without claiming the factory warning was resolved. **Next time:** establish the required member identity and its consumers before selecting a reflection-replacement approach.
   Evidence: `advisory.md:3–4`, `investigation-r1.md:3–15`, `check-fo2-r1-accepted.md:15–16`.

2. **Integration workflow and shared resources.** The first server lane used isolated resources but omitted the required shared lock; the later lane established contention, held leases through cleanup and reconciled **172/172** native-ID results. **Next time:** establish the applicable lock domain and competing-host checks before the first live lane, not after results are collected. Why the original lock was omitted is not established.
   Evidence: `round1-findings.md:25–27`, `common-lock-reconciliation.md:3–18`, `do-report-locked-providers.md:2–4`; defect `D561-fo2-server-shared-lock-missing`.

3. **Performance evidence and observation.** The original observer constructed a separate command before `ToList`, and initial cold receipts did not adequately bind each process to its arm. The later observer-free comparison recorded launch identities and used a separate control-flow argument. Child output was nevertheless buffered until process return. **Next time:** establish the comparable fixture, execution binding and observation boundary before measurement, and make child output available during execution and on timeout. No output was lost in the 18 completed runs.
   Evidence: `check-incoming-report-fo2-r1-recheck-complete.md:31–37`, `round2-cold-flow.md:3–7`, `check-fo2-r1-accepted.md:25–26`; defect `D561-fo2-cold-output-buffered`.

**Limits:** The lock evidence covers the recorded host/session and owned endpoints; parity covers the recorded SQLite/in-memory shapes. Cold results are bounded whole-query batch measurements, not isolated resolver costs. They do not establish server NativeAOT parity or universal projection coverage.

**Completion signal: FO2 retrospective complete.**
```

## Revision history

None.

## Defect history

`D561-fo2-server-shared-lock-missing` | FO2 r1/n1/3 | fixes applied: 0 | [process defect and evidence](../../docs/specs/design/D561-pdca-process-defects.md#d561-fo2-server-shared-lock-missing) | confirmed historical deviation; current proof gap closed by compliant locked lane (172/172).
`D561-fo2-cold-output-buffered` | FO2 r1/n1/3 | fixes applied: 0 | [process defect and evidence](../../docs/specs/design/D561-pdca-process-defects.md#d561-fo2-cold-output-buffered) | confirmed non-product; all 18 outputs preserved, no effect on FO2 acceptance.

## Changed files

FO2 status, pinned PLAN, advisory and DO reports; candidate `src/nextorm.core/Builders/Joins/JoinIntoStitcher.cs` and additions-only `tests/nextorm.core.tests/JoinInto/JoinIntoStitchingRegressionTests.cs`; persisted evidence, pinned complete CHECK reports and accepted verdict; `docs/specs/design/D561-pdca-process-defects.md` process-defect append; retrospective handoff. Originating campaign status append-only FO2 acceptance addendum; FO1 historical record unchanged.

## Git state

Post-commit Git state (uncommitted record per pattern): pre-commit HEAD `5a86dc902feb9bea938e38bbc3874c076fc745b0`; product commit `67431ad1fecbbb10142dcd44a0c1b230bbb23e2d` (`fix(aot): #561 JoinInto stitcher slot resolution (+1 key)`) changed only `src/nextorm.core/Builders/Joins/JoinIntoStitcher.cs` and `tests/nextorm.core.tests/JoinInto/JoinIntoStitchingRegressionTests.cs`; raw worktree frozen hashes `084423fe1cbb08651d9d85a109c9f76c9a061bd514b34fb9f71679b979388f6e` / `e51e60d6786e79f753a9a9155807c57114e37446c5a175f287ea5ae6876fd915` matched the freeze manifest, LF-normalized staged and committed blob hashes `ce01a5b32558eb1256d8c5e2743bea5332761a60b274c3784c4aceaa172645e9` / `61af8e37f8ac58ded22bddbf2307ac9a5bbead2fc1820496d468539e9529216c`; staged and committed tracked product diff SHA-256 `c9272abc34259b11ad597d17eea4f888ec69a6ab28715c0be70e4c5059c7742a` matched the frozen tracked-diff identity and combined identity `7f724bdceb2628e7319ef4eb5da1dec472ea10f7d98ebfa8d3a603a3c4801a51` matched `freeze.json`. Bookkeeping commit `260666447adb473851f627ac22fbafb20c99bd6d` (`docs: #561 record FO2 acceptance and retrospective`) has parent `67431ad1fecbbb10142dcd44a0c1b230bbb23e2d` and changed only `.pdca/status/issue-561-aot-joininto-m2m.md`, `.pdca/status/issue-561-follow-on-fo2.md` and `docs/specs/design/D561-pdca-process-defects.md`. Both commits verified with `git show --stat --oneline`; receipt `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/fo2-act-commit.log`. This post-commit status update is deliberately unstaged and uncommitted; FO1 status remains untracked and untouched. No push, merge or rebase.

2026-12-17 ACT open ledger: FO2 candidate files `src/nextorm.core/Builders/Joins/JoinIntoStitcher.cs` and `tests/nextorm.core.tests/JoinInto/JoinIntoStitchingRegressionTests.cs` tracked/unstaged; originating campaign status `.pdca/status/issue-561-aot-joininto-m2m.md` tracked/unstaged; `docs/specs/design/D561-pdca-process-defects.md` tracked/unstaged; FO2 status untracked; HEAD `5a86dc902feb9bea938e38bbc3874c076fc745b0`, branch `issue-561-aot-joininto-m2m`. Entry delta at FO2 start retained below. No staging or commit yet: commit pair only after retrospective; no push/merge/rebase.

Round 2 ledger: `docs/specs/design/D561-pdca-process-defects.md` tracked/unstaged (process bookkeeping, not a product candidate change); FO2 status untracked. No index change.

Product Step 7 `3ada101ddcc731c0fc5edc202e4c48293c9af68b`, bookkeeping HEAD `5a86dc902feb9bea938e38bbc3874c076fc745b0`, branch `issue-561-aot-joininto-m2m`. Entry delta: tracked unstaged campaign status and untracked FO1 status only; FO2 status newly untracked. The two candidate paths listed above are tracked and unstaged. PLAN and proving artifacts are local evidence. No staging or commits.

## Progress log

2026-12-17T17:06:15Z | PLAN | revision r1 | attempt 1/3 | plan ready | `.pdca/issue-561-joininto/rv1/plan-fo2-step1.md`
unknown | DO | revision r1 | attempt 1/3 | DO started on verified Step 7 seed; source anchors re-resolved | `.pdca/issue-561-joininto/rv1/attempts/s07-n1/s07-accepted-residual-fullkeys.json`
unknown | DO | revision r1 | attempt 1/3 | Expert consultation returned; conditional substitution does not supply required closed PropertyInfo; pending driver follow-up, no candidate | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/advisory.md`, `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report.md`
2026-12-17T17:29:32Z | DO | revision r1 | attempt 1/3 | Bounded continuation found metadata-identity binding; froze implementation, no attempt reset | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/investigation-r1.md`, `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/freeze.json`
2026-12-17T17:29:32Z | DO | revision r1 | attempt 1/3 | Qualified both-profile round and local verification complete; prelaunch refusal and parity disk failure preserved; required server prerequisites absent | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-continuation.md`
unknown | DO | revision r1 | attempt 1/3 | Candidate handoff ready with gaps; no CHECK dispatch | `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1.md`
2026-12-17T17:37:45Z | DO | revision r1 | attempt 1/3 | Evidence-only server and bounded cold arity runs complete, final freeze matched; no new publish or attempt | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-final-evidence.md`
unknown | DO | revision r1 | attempt 1/3 | Final evidence handoff read back, ready; no CHECK dispatch | `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-final-evidence.md`
unknown | CHECK → DO | revision r1 | attempt 1/3 | Driver forwarded evidence-only round 1/2; exact complete CHECK source pending | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/round1-check-driver-forwarded.md`
unknown | DO | revision r1 | attempt 1/3 | Five action observations recorded; freeze matched; analyst unavailable and recheck transport blocked | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-round1.md`
unknown | DO | revision r1 | attempt 1/3 | Complete original CHECK source restored and pinned; Notice: driver resolved failed specialist launches as non-blocking under the project overlay, no retry | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/check-incoming-report-fo2-r1-complete.md`
unknown | DO | revision r1 | attempt 1/3 | Candidate recheck handoff read back, ready; no dispatch, counters unchanged | `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-round1-recheck.md`
unknown | CHECK → DO | revision r1 | attempt 1/3 | Driver-forwarded round 2 excerpt pinned; complete recheck source pending | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/round2-check-driver-forwarded.md`
unknown | DO | revision r1 | attempt 1/3 | Cold receipts refreshed; five locked actions blocked before launch; process defect recorded, no corrective product attempt | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-round2.md`
unknown | DO | revision r1 | attempt 1/3 | WSLC engine available; session command works but common lock/process namespace unverified; escalation concurs, no launch or counter change | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-lock-route.md`
2026-12-17T18:39:07Z | DO | revision r1 | attempt 1/3 | Default WSLC lock contention proved; native CIM snapshot had no integration markers; proposed provider-lifetime adapter requires reconciliation, no live launch | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-common-lock.md`
unknown | DO | revision r1 | attempt 1/3 | Driver relayed PLAN adapter admission; serial locked proving started. Initial PostgreSQL holder failed before discovery on an absent lock parent in the active session; targeted acquisition with parent creation in the same invocation succeeded, so the action was retried with new receipts | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/locked-serial1-postgres-lease.log`
unknown | DO | revision r1 | attempt 1/3 | Serial locked run: four provider groups completed; MySQL provisioning failed before tests with WSAEACCES, owned absence confirmed and lock released before independent groups resumed. Targeted loopback bind probe and affected-only retry use separate receipts | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/locked-serial2-summary.log`
unknown | DO | revision r1 | attempt 1/3 | MySQL affected-only retry completed; all five actual locked receipts reconciled against historical roster and expanded IDs, 172/172; final freeze matched. Candidate recheck transport awaits exact CHECK source | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/do-report-locked-providers.md`
unknown | DO | revision r1 | attempt 1/3 | Complete original CHECK recheck pinned and read back; candidate handoff read back and ready, no dispatch and counters unchanged | `.pdca/issue-561-joininto/rv1/check-handoff-fo2-r1-locked-recheck.md`
2026-12-17T19:03:31Z | CHECK → ACT | revision r1 | attempt 1/3 | Accepted FO2 verdict pinned verbatim sha256 `d9e6c3356279e2f7d7ec84f94e74543d268abc958f004b4ab61029131e86ec96`; FO2-M/R/L/C/P all met; +1 credited once, campaign ledger +18 net, 4 scoped keys/profile accounted-open; ACT remains open, retrospective pending | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/check-fo2-r1-accepted.md`
2026-12-17T19:03:31Z | ACT | revision r1 | attempt 1/3 | Process defect `D561-fo2-cold-output-buffered` appended append-only to D561 spec; Defect history updated; previous missing-lock key current proof gap closed by compliant locked lane | `docs/specs/design/D561-pdca-process-defects.md`
2026-12-17T19:03:31Z | ACT | revision r1 | attempt 1/3 | Retrospective handoff prepared; Lessons learned remains pending; no commit and no CHECK dispatch | `.pdca/issue-561-joininto/rv1/retrospective-handoff-fo2-r1.md`
2026-12-17T19:07:46Z | ACT | revision r1 | attempt 1/3 | ACT CLOSED; accepted at follow-on scope; retrospective recorded verbatim in Lessons learned (`b0badcee21f6cd849cb8e981b6ca0c4ae0f23cbc9edbbb4fbd80742bafcd0fee`); +1 credited once, campaign ledger +18 net; no further dispatch; local commit pair per authorized policy | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/retrospective.md`
2026-12-17T19:08:57Z | ACT | revision r1 | attempt 1/3 | Authorized local commit pair verified: pre-commit HEAD `5a86dc902feb9bea938e38bbc3874c076fc745b0`; product `67431ad1fecbbb10142dcd44a0c1b230bbb23e2d`; bookkeeping `260666447adb473851f627ac22fbafb20c99bd6d`; post-commit status record uncommitted | `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/fo2-act-commit.log`

2026-12-17T20:09:02Z | ACT / whole-goal final | revision r1 | attempt 1/3 | Campaign whole-goal STOP blocked / incomplete on final snapshot; FO2 acceptance and +1 retained; four residual keys remain open; final ACT closed; retrospective handoff prepared | `.pdca/issue-561-joininto/rv1/plan-wholegoal-stop.md`, `.pdca/issue-561-joininto/rv1/retrospective-handoff-campaign-final-r1.md`
