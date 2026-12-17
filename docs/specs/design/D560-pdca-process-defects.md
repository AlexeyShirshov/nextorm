# D560 — PDCA process defects (#560 campaign)

One file per campaign per repo rule (AGENTS.md §PDCA: process defects get their own spec).
Source: Step 1 ACT retrospective (`.pdca/issue-560-correlated/rv1/retrospective-s01-r2.md`),
Step 2 ACT retrospective (`.pdca/issue-560-correlated/rv1/attempts/s02-n1/retrospective-s02-r1.md`),
and Step 3 ACT retrospective (`.pdca/issue-560-correlated/rv1/attempts/s03-n1/retrospective-s03-r1.md`),
recorded verbatim in the campaign status. Status `#### Defect history` carries keys + link here only.

## D560-INC-01 — incomplete contract handoff at bootstrap

- Symptom: preparation referenced criteria by ID only (`preparation.md:3–6,43–46` vs `plan-r1.md:8–10` ID-only pin); complete canonical r1 PLAN and r1 CHECK reports never reached the executor (status PLAN/CHECK records mark them missing sources).
- Root cause: entry dispatch forwarded a summary pin instead of the complete planner original / exact accessible reference; transport loss point unknown (retrospective: "неизвестно где сбой").
- Effect on attempts/cycles: r1 criteria had to be judged from issue bullets + r2 revision; r1 restore remains an open transport correction; no counter consumed, no verdict forged.
- Evidence: `.pdca/issue-560-correlated/rv1/preparation.md`, `plan-r1.md`, `plan-r2.md`; status `#### PLAN record` r2 transport-correction note, `#### CHECK record`.
- Prevention: before `ready`, persist the complete PLAN (or exact reference) and record the complete outgoing report; summaries are pointers, never sources.

## D560-INC-02 — evidence-only re-gather consumed an attempt counter

- Symptom: first evidence-only re-gather incremented `n` 1/3→2/3 (status history), contrary to the evidence re-gather rule (counters unchanged); the second targeted re-gather already kept `n` equal.
- Root cause: event type (product attempt vs evidence re-gather) and action ID/round were not recorded distinctly at the increment point.
- Effect: one fewer product attempt in reserve; no STOP resulted. Recorded `n=2/3` stands (history not rewritten); reconciliation note added at ACT close.
- Evidence: status Revision history + Progress log (increment at CHECK→DO re-gather entry vs later targeted re-gather entry with `n` unchanged).
- Prevention: record event type + action ID/round for every counter-relevant event; verify `N/r/n` equality for evidence-only re-gathers before writing.

## D560-INC-03 — inconsistent step-boundary state in status

- Symptom: at CHECK→ACT boundary the status simultaneously held ACT/retrospective-ready fields, a stale "recheck not run yet" CHECK record, and a stale "Step 1 DO" phase line.
- Root cause: boundary updates written across several turns/sections without a single reconciling write.
- Effect: continuation point ambiguous to a fresh reader until ACT close reconciled it; no wrong dispatch resulted this cycle.
- Evidence: status lines cited in retrospective (campaign state, checkpoint, CHECK record, step current state at r2/n2 time).
- Prevention: update phase + handoff reference + continuation point in one write; mark superseded points as history, never leave two live continuation points.

## D560-INC-04 — ambiguous future Git boundary rule

- Symptom: standing instructions simultaneously forbid merge/rebase absolutely and permit merge "only at a step boundary" if origin/1.1.7 moves — two readings.
- Root cause: a one-time verification note (primary fetched 1.1.7; no merge needed) was recorded in the same voice as standing policy.
- Effect: none this cycle (1.1.7 did not move; no merge performed). Risk is future misreading as permission.
- Evidence: status Checkpoint primary-verification entry + campaign Constraints line (never push/merge/rebase) vs boundary merge clause.
- Prevention: separate one-time authorizations from standing policy; ref movement is a trigger to re-verify authorization with the planner, not permission itself. Clarified at ACT close: merge/rebase never without explicit per-merge authorization.

## D560-INC-05 — retry dispatch contradicts persisted state (Step 2 recurrences)

- Symptom: two Step 2 retry dispatches claimed the predecessor executor had errored "before any write / no Step 2 opened" and instructed the retry to open Step 2 as first writer. Persisted state refuted both: Step 2 was already open (2026-12-15T11:38:51Z, N=2 r=1 n=1/3) with candidate edits and s02-n1 evidence; in the second retry the full round-1 re-gather was already complete.
- Root cause: host tool_choice faults killed predecessor turns; the retry dispatch was composed from the intended (empty) predecessor state, not from a read-back of persisted checkpoint/status. "Unknown whether writes happened" was stated as "confirmed no writes".
- Effect on attempts/cycles: none consumed (executor re-anchored, resumed missing work only, no counters reset, no duplicate opening); risk was double-opening the step or discarding valid in-flight evidence.
- Evidence: status Step 2 `#### DO result` re-anchor Notice (2026-12-15T11:49:11Z) and progress-log retry line; retrospective-s02-r1.md (retry re-anchor entry).
- Prevention: before any retry/recovery dispatch, read back checkpoint + status + git state;-open conditionally on persisted state; distinguish "unknown" from "confirmed no-write"; resume only missing work; never reopen/renumber an open step.

## D560-INC-06 — CHECK report transport degraded to summaries (Step 2 recurrence of D560-INC-01)

- Symptom: all three Step 2 CHECK reports arrived at the executor as driver-condensed summaries labelled "forwarded unchanged/verbatim"; complete originals were not persisted in evidence_root before forwarding.
- Root cause: same transport path as D560-INC-01 — summaries travel where exact references/raw returns should; the "verbatim" label was not verified against a persisted artefact.
- Effect: executor persisted the forwarded texts as received (check-incoming-report-rg1.md, check-incoming-report-rg1-recheck.md, check-s02-accepted.md) and judged scope from them; no verdict depended on missing text this step, but the record cannot prove byte-identity with CHECK's returns.
- Evidence: status Step 2 `#### CHECK record` (three entries, each noting verbatim-persisted forwarded text); retrospective-s02-r1.md (report-transport entry).
- Prevention: persist the raw CHECK return (or exact reference to a complete persisted artefact) BEFORE forwarding; label summaries as summaries; never call a digest "verbatim".

## D560-INC-07 — competing continuation pointers at step close (Step 2 recurrence of D560-INC-03)

- Symptom: at Step 2 ACT time the status simultaneously held a stale header phase (`Phase: DO`) and Step-2 seed text, a checkpoint awaiting retrospective, and an ACT record pending — two live continuation points for a fresh reader.
- Root cause: boundary fields updated across turns/sections (opening skeleton, checkpoint, ACT record) without one reconciling write, same mechanism as D560-INC-03.
- Effect: continuation ambiguity until ACT close reconciled it; no wrong dispatch resulted.
- Evidence: status lines cited in retrospective-s02-r1.md (campaign header, checkpoint section, Step 2 current state).
- Prevention: at every boundary/close, update phase + blockers + continuation/seed in ONE writer pass; derive secondary pointers from the single record; mark superseded pointers as history.

## S02 evidence-readiness (Step 2 evidence defects, resolved rounds 1–2)

- Symptom: (a) round-0 logs captured via communicate-buffering helper (no streaming, immediate-process-only kill); (b) round-1 server driver buffered/discarded child output, put generated DB passwords in `wslc.exe` argv despite an env-only claim, counted identical FAIL pairs as MATCH, enforced no exits/inventory; (c) inmem receipts did not identify loaded package contents per arm.
- Root cause: capture/credential/counting mechanics were added ad hoc per probe instead of being fixed contract-level (streaming helper, env-file credentials, explicit inventory + separate counts, sha256 package binding) before the first packet.
- Effect: two evidence-only rounds (no product change, no counters consumed); top-level exit codes proved not to be oracles (verdicts rested on rows/counts/child statuses); no third-party credential disclosure established.
- Evidence: attempts/s02-n1/run_streamed.py; s02-live-server-parity-rg2.py (--env-file, streamed sanitized receipts, EXPECTED inventory); s02-rg2-inmem-binding.md (feed→cache→loaded sha256 chain, arms distinct); CHECK recheck + acceptance texts.
- Prevention: evidence readiness before first packet — streaming capture with tree watchdog, credentials never in argv (env-file/env only, scanned logs), explicit expected sets with success/failure/parity counted separately, package/binary identity bound per arm; baseline-compare any ambiguous failure before attributing it to the candidate.

## D560-INC-08 — retry dispatch contradicts persisted state (Step 3 recurrence of D560-INC-05)

- Symptom: the Step 3 opening transport retry claimed the prior executor "errored on host tool_choice before any write; status still Step 2 CLOSED, Step 3 not opened, no counters consumed" and instructed the retry to open Step 3 as first writer. Persisted state refuted it: Step 3 was already open (2026-12-15T12:54:53Z, N=3 r=1 n=1/3) with the candidate implemented and s03-n1 evidence (investigation, probes, inner-loop logs).
- Root cause: host tool_choice fault killed the predecessor turn; the retry dispatch was composed from the intended (empty) predecessor state, not from a read-back of persisted checkpoint/status. Whether the fault cause is host-side remains unknown (retrospective: "host-fault cause unknown"). Literal follow of the retry risked a duplicate opening / drift; none occurred because the executor reconciled first.
- Effect on attempts/cycles: none consumed (executor re-anchored on the persisted checkpoint, continued the same open step, counters unchanged, no re-implementation); risk was double-opening Step 3 or discarding valid in-flight candidate/evidence.
- Evidence: status Step 3 `#### DO result` transport-retry Notice (2026-12-15T13:05:01Z) and progress-log retry line; checkpoint Step 3 opening entry (12:54:53Z); retrospective-s03-r1.md (retry entry).
- Prevention: a failed dispatch means unknown write state, not confirmed no-write - read the checkpoint/status/git state back first, then open-or-resume exactly as recorded (never rollback-from-fault, never reopen/renumber an open step); distinguish "unknown" from "confirmed no-write" in every retry dispatch.
- Recurrence (Step 4): two transport retries claimed the Step 4 executor had errored pre-write / Step 4 not opened; persisted state refuted both (step open N=4 r=1 n=1/3 with frozen candidate 92ba4692… + qualified round/measurement present). Executor re-anchored each time (one timestamped Notice in status; brief reports two recurrences, host-fault cause unknown), avoided duplicate opening/increment/measurement. Evidence: status Step 4 `#### DO result` notices (13:29:19Z opening + 13:38:25Z re-anchor); retrospective-s04-r1.md lesson 3.

## D560-INC-09 — condensed CHECK text labelled verbatim (Step 3 recurrence of D560-INC-06)

- Symptom: the Step 3 CHECK accepted report reached the executor as a condensed summary (check-s03-accepted.md:1–2), while the status CHECK record and handoff processing labelled the persisted text "verbatim" (status CHECK-record entry + handoff brief references). The summary omits bases/assessment/limits present in a complete CHECK return; the file is not the raw record. The accepted result itself survived intact (criteria matrix, counts, finding disposition all present in the summary).
- Root cause: same transport path as D560-INC-01/06 — a condensed text travelled where the exact return (or exact reference to a persisted artefact) should; the "verbatim" label was attached without verifying byte-identity against a persisted raw return. The condensation point in the chain is unknown (retrospective: "condensation point unknown").
- Effect on attempts/cycles: none on the verdict (CHECK accepted on the summary's complete criteria/counts/finding content; ACT recorded the disposition with the label corrected in the ACT record); the evidence record cannot prove byte-identity with CHECK's raw return.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s03-n1/check-s03-accepted.md:1–2` (persisted forwarded text as received); status Step 3 `#### CHECK record` + `#### ACT record` (verbatim claim + correction); retrospective-s03-r1.md (transport entry).
- Prevention: preserve the exact CHECK return separately from any summary (persist raw return or exact reference before forwarding); label summaries as summaries, never "verbatim"; if the exact return is unrecoverable, record it as a missing source - never reconstruct or upgrade a summary's label.
- Recurrence (Step 4): both stored CHECK texts (check-incoming-report-rg1.md, check-s04-accepted.md) are labelled verbatim in status but are condensed vs the actual CHECK returns; dispositions preserved with no decision effect, full returns absent from durable pointers. Executor persisted forwarded texts as received and recorded the label correction in the retrospective. Evidence: status Step 4 `#### CHECK record` (lines ~361/363); retrospective-s04-r1.md lesson 3.

## D560-INC-10 - green harness not mapped to the changed path (Step 4)

- Symptom: Step 4 round-0 packet claimed SQLite parity from a green PublishedNativeRunner harness (1/1 rc=0) whose `correlated-count` scenario is an explicit correlated-subquery Count terminal, not the declared-navigation lowering (`BuildCollectionCountCommand`) the candidate changed. Scenario name similarity substituted for path mapping.
- Root cause: harness receipt recorded test outcome + executable identity but not the executed-case → changed-code-path mapping; nobody checked whether any harness case traverses LowerCollectionTerminal.
- Effect: one evidence-only round (no product attempt consumed): mapping receipt exposed the mismatch (24 named + 22 catalog cases inventoried, none exercising navigation Count), bounded same-feed SQLite NativeAOT/JIT probe then matched 7 cases incl. zero-child counts and where-filtering on the actual path.
- Evidence: `attempts/s04-n1/s04-sqlite-harness-mapping.md`; `s04-sqlite-count-driver.log` (success=7 parity=7 diff=0); AotNativeRunTests.cs:427-433 (correlated-count shape).
- Prevention: before handoff, map every changed execution path to at least one executed case (file:line of the case) or run a bounded same-feed probe for the uncovered path; favour the actual path over a similar name/shape; a green harness that does not traverse the change is not path evidence.

## D560-INC-11 - test-host envelope without recorded basis (Step 4)

- Symptom: Step 4 freeze receipts for the core/sqlite selectors ran under a 900s watchdog + 8 GiB heap cap copied from the publish envelope, with no recorded test-host basis (why 900s was selected, and whether any run needed it, is absent from the record).
- Root cause: publish-regime values (cap/watchdog justified for ILC compiles) were reused for test-host runs without a separate recorded basis; the two envelopes answer different questions.
- Effect: one evidence-only round (no product attempt consumed): basis recorded pre-launch (600s prescribed watchdog, finite identified cap with host basis), only the two affected selectors rerun streamed rc=0 (311/311, 43/43); build/server-gen receipts already at 600s reused.
- Evidence: `attempts/s04-n1/s04-test-host-envelope.md` (pre-rerun basis); `s04-rg1-core-tests.log` / `s04-rg1-sqlite-tests.log` (600s headers, rc=0).
- Prevention: record each run envelope's basis before launch and keep publish limits and test-host limits as separate recorded decisions (watchdog value + heap cap + why); never carry a raised watchdog/cap into receipts without that basis; rerun only selectors lacking qualified receipts.

## S05-C4-EXEC-PERF - changed-path perf measured after first candidate cleared (Step 5)

- Symptom: the Step 5 round-0 candidate (C4 object outer key + ValueEquals) cleared unit tests and the standard benchmark suite in its first packet, but no exact-path perf measurement existed; CHECK round-1 probing then found a reproducible warm-exec regression on the changed in-memory reference-prefix path (~1.4-1.5x time, ~13.5x allocations vs Step-4 baseline, per-evaluation FK boxing over ~1e6 evaluations).
- Root cause: verification timing - the changed expression's consumers/modes (per-row predicate evaluation count) were not mapped and measured against a bounded baseline before the first qualified round; the standard acceptance suite contains no reference-prefix shape, so its green result could not see per-evaluation costs.
- Effect: one evidence-only round (exact-path perf probe, no attempt consumed) + one corrective product attempt (n=1/3 -> n=2/3: C4 restored to Step-4 baseline, increment moved to C2, retested at baseline cost) + one extra qualified round. The rejected candidate and all its evidence were preserved (no erasure).
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s05-n1/s05-rg1-perf-{cand-jit,cand-jit2,base-jit}.log`; corrective retest `s05-corr-inmem-perf-cand-jit.log` (warm 17.320ms/1,915,224B vs baseline 17.703ms/1,915,736B); retrospective-s05-r1.md (S05-C4-EXEC-PERF entry).
- Prevention: map the changed expression to its consumers/modes BEFORE the qualified round; when a change sits on a per-row/per-evaluation path, gather a bounded exact-path baseline measurement in the first packet (prep/exec/allocations separated); treat a nearby-suite green result as no evidence for the changed path's hot loop.

## S05-C2-SQLITE-M2M-PARITY - harness green without changed-lowering coverage (Step 5 corrective recurrence of D560-INC-10)

- Symptom: the corrective packet's SQLite harness passed 1/1, but its recorded M2M case exercises LoadWith eager loading, not the changed junction-existence lowering (BuildJunctionChildExistence with the new Exp shape); D4/T251 covered JIT execution + SQL generation on all providers, but no SQLite NativeAOT execution of the changed path existed.
- Root cause: same mechanism as D560-INC-10 - scenario-name similarity (M2M) substituted for lowering-path mapping (which code path builds/renders the junction existence predicate per provider/mode).
- Effect: one evidence-only round (no attempt consumed): bounded same-feed SQLite probe (candidate NativeAOT == candidate JIT == Step-4 JIT byte-identical on 6 M2M outcomes incl. dangling junction, duplicates preserved).
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s05-n1/s05-corr-sqlite-m2m-{cand-jit,cand-native,base-jit}.log`; receipts `s05-corr-rg1-receipts-and-summary.md`; retrospective-s05-r1.md (S05-C2-SQLITE-M2M-PARITY entry).
- Prevention: map parity evidence by provider AND lowering path (which builder emits the changed predicate, in which mode), not by scenario name; prefer one small distinguishing fixture that demonstrably traverses the changed lowering (per-case values incl. negative/dangling cases) over broad green suites that may not reach it.

## D560-INC-08 - recurrence (Step 5 transport retry)

- Symptom: the Step 5 opening transport retry claimed the prior executor had errored pre-write / Step 5 not opened / no counters consumed. Persisted state refuted it: Step 5 was open (2026-12-15T14:03:59Z, N=5 r=1 n=1/3) with the candidate frozen and ONE qualified round + experiment evidence present under attempts/s05-n1/.
- Root cause: same as D560-INC-08 - retry dispatch composed from intended empty state rather than a checkpoint read-back; host-fault generation cause unknown (retrospective: "stale premise established, generation unknown").
- Effect on attempts/cycles: none consumed (executor re-anchored on the persisted checkpoint, continued the same open step, no reopen/renumber/second qualified round).
- Evidence: status Step 5 `#### DO result` transport-retry Notice (2026-12-15T14:20:22Z); retrospective-s05-r1.md (D560-INC-08 entry).
- Prevention: unchanged from D560-INC-08 - read checkpoint/status/git state back before any retry open; distinguish unknown write state from confirmed no-write.

## S05-CHECK-REPORT-FIDELITY - condensed CHECK text labelled verbatim (Step 5 recurrence of D560-INC-06/09 family)

- Symptom: status recorded verbatim-persisted claims for Step 5 CHECK texts (status Step 5 #### CHECK record, lines ~456-458 in the retrospective's citation) while the stored forwarded text (check-incoming-report-corr-rg1.md:1-3) is condensed: blocker + required probe preserved, full matrix/reasoning not; the final accepted CHECK likewise arrived summarized with no standalone raw reference. No decision error resulted (dispositions and counts were preserved in each summary).
- Root cause: same transport path as D560-INC-01/06/09 - condensed summaries travelled where exact returns or exact references should; the "verbatim" label was not verified against a persisted raw artefact.
- Effect: the evidence record cannot prove byte-identity with CHECK's raw returns for those rounds; acceptance itself rested on complete criteria/counts dispositions in the summaries plus independently re-readable evidence logs.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s05-n1/check-incoming-report-corr-rg1.md:1-3`; status Step 5 `#### CHECK record`; retrospective-s05-r1.md (S05-CHECK-REPORT-FIDELITY entry).
- Prevention: unchanged from D560-INC-06/09 - persist raw CHECK returns (or exact references) before forwarding; label summaries as summaries; record missing originals as missing, never reconstruct or upgrade a label.

## S06-LIVE-DETERMINISTIC-RETRY - dependency failure retried as readiness (Step 6)

- Symptom: the Step 6 live-parity driver's baseline arm treated any seed failure as retryable: 50 failed launches across 5 providers (10 attempts each, 12s sleeps) from a missing-dependency incomplete baseline publish (`FileNotFoundException` Npgsql / `TypeInitializationException` sqlserver), consuming ~600s of the 671s driver in scheduled wait.
- Root cause: retry loop classified failures by outcome slot ("seed not ready") instead of failure class; a deterministic missing-assembly error cannot become ready by waiting. Upstream cause: NU5037-corrupted isolated NuGet caches produced a rc=0-but-incomplete publish output.
- Effect on attempts/cycles: S560-04 unmet at round-0 CHECK; acceptance ultimately rested on qualifying candidate arms + post-repair baseline (identical=90) with the 50 attempts excluded — confirmed process defect, non-blocking at recheck. No measurement repeated.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s06-n1/s06-live-*-baselinejit-a1..a10.log` (rc=3 deterministic), `s06-rg1-receipt-reconcile.md` (deviation + fail-fast rule), `s06-serverprobe-baseline-jit-publish{,2,3,4}.log`; retrospective-s06-r1.md finding 1.
- Prevention: check probe loads its dependencies before the provider loop; retry only server-starting diagnostics (connection/handshake class); a genuinely missing run/assembly must fail fast on the deterministic error, not be retried as readiness. Driver fix not demonstrated.

## S06-NULLABILITY-PROOF-DESIGN - broadened-rule boundary probed only after CHECK routing (Step 6)

- Symptom: the candidate generalized NavigationNullabilityVisitor compensation to any Equal/NotEqual-vs-null; the first packet's probes covered generated presence/adapter predicates but not explicit user-authored boxed null tests or the neighboring non-nullable guard — CHECK held S560-03/P560-01 unverified (concrete gap, not a confirmed regression), costing one evidence-only round.
- Root cause: proof design matched the generated shapes the change produces, not the full consumer-visible rule the change generalizes; pre-freeze inner loop had already exposed the adjacent adapter-Count boundary (fixed pre-freeze), but the explicit-projection boundary was not probed in the first packet.
- Effect on attempts/cycles: one evidence-only round (candidate/freeze/counters unchanged); round-1 probe (explicit boxed ==/!=, uncompensated and guarded (int)(object)) byte-identical across baseline-JIT/candidate-JIT/candidate-NativeAOT incl. identical A7 rejections — changed outcome refuted as exercised, not every shape.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s06-n1/s06-rg1-nullability-*.log`, `s06-rg1-receipts-and-summary.md`; retrospective-s06-r1.md finding 2.
- Prevention: when a fix generalizes a recognition/compensation rule, include in the first packet a small baseline/candidate probe of explicit user-authored shapes at the rule boundary (positive + neighboring rejection), not only generated shapes.

## S06-HANDOFF-FIDELITY - digest normalization unstated + condensed report labelled verbatim (Step 6 recurrence of D560-INC-06/09 family)

- Symptom: (a) the round-0 handoff cited the plan-r2 LF-normalized pin (F6A272CA…) while the on-disk CRLF bytes hash differently (9DF956F3…) — CHECK flagged digest ≠ status pin; (b) status recorded check-incoming-report-rg1 as verbatim while the stored text is compressed vs the actual round-zero CHECK report; the retrospective packet likewise carried final disposition without a durable full-return pointer.
- Root cause: digest inputs (CRLF vs LF normalization) not labelled at first use; condensed summaries travelling as "verbatim" without a persisted raw artefact — same transport path as D560-INC-01/06/09.
- Effect: actions and dispositions survived intact (no decision error); byte-identity of the round-zero report and digest input is not provable from the stored record alone. Round 1 corrected the digest reference (both digests stated); no PLAN revision.
- Evidence: `.pdca/issue-560-correlated/rv1/plan-r2.md` (raw 9DF956F3… / LF F6A272CA…); status Step 6 `#### CHECK record`; `attempts/s06-n1/check-incoming-report-rg1.md`; retrospective-s06-r1.md finding 3.
- Prevention: label digest input (bytes vs normalized) at first use; save raw returns separately from summaries; never upgrade a condensed text's label to verbatim.

## S07-INTERPRET-ADDED-WARNINGS - candidate shipped with avoidable self-added warnings (Step 7 round-0)

- Symptom: the Step 7 round-0 candidate retired the target IL3050 key but its new `InterpretClosed` helper added 3 Nextorm-owned keys/profile (2xIL2072 `Activator.CreateInstance(Type)` at DefaultExpression/parameterless-New shapes, 1xIL3050 `Array.CreateInstance(Type,Int32[])` at sized-array shape) in other-nextorm scope, identical both profiles. Scoped delta improved 11->10 while total delta was -2 counting all new keys (plan-r1:14: every new key counts against the step).
- Root cause: candidate preparation optimized for the single frozen round - convenience evaluation shapes in the new helper were not scanned for their own warning cost before freeze (no cheap pre-freeze native-publish diagnostic of helper shapes; inner-loop ProjectReference NativeAOT publish is blocked by the source-generator graph, NETSDK1207), and the known additions were disclosed for CHECK disposition instead of eliminated pre-freeze, preserving one-round discipline at the price of a corrective attempt.
- Effect on attempts/cycles: CHECK round-0 not accepted (S560-01 unmet, credit -2); corrective attempt n=1/3 -> n=2/3 routed the 3 shapes to the existing typed fallback at source (no suppression/relocation) and demonstrated added=0 anywhere in one new qualified round (+1 net). Rejected candidate preserved uncredited; cost = one corrective attempt + one qualified round + full re-verification packet.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07-fullkey-delta.md` (rejected: added other scopes), `s07corr-fullkey-delta.md` (corrective: added none); `check-incoming-report-corr.md`; retrospective-s07-r1.md (S07-INTERPRET-ADDED-WARNINGS entry).
- Prevention: before freezing any candidate that introduces helper code, run a cheap native-publish diagnostic of the helper shapes (or reason per-API about RequiresDynamicCode/RequiresUnreferencedCode surfaces of every new callsite: Activator.CreateInstance, Array.CreateInstance, MakeGeneric*, inferring Lambda) — a helper diagnostic is not a qualified round; when a post-freeze regression appears, preserve the rejected candidate and its evidence, never overwrite it.

## S07-LIVE-BRANCH3 - public shapes folded before the changed branch; proof needed a render-time component (Step 7)

- Symptom: round-0 live parity (exists/in/not_in shapes + bounded branch-3 probe) did not bind any live success to branch 3 of ReadSubqueryOperand: public conditional subquery shapes are folded by normalization (baseline NativeAOT passes them identically), and any/all shapes failed at expression construction before reaching the branch. CHECK held S560-03/S560-05/P560-01 unverified.
- Root cause: proof design matched scenario names (exists/in) rather than demonstrable reachability of the changed branch; the branch's real input domain is render-time component-supplied operands, found only after three failed component iterations (registration on the render clone returning null lists, Prepare-phase indices mismatched after cloning, unprepared subcommands rendering 'no tables specified').
- Effect on attempts/cycles: corrective attempt included a branch-bound component probe (render-time conditional operand over a fresh IQueryRegistry parameter, explicitly prepared subcommands): baseline fails duplicate-parameter at ReadSubqueryOperand on SQLite (JIT+NativeAOT) and all 5 servers; candidate returns expected live rows on both arms; any/all equality forms execute live on servers (SQLite-dialect syntax inapplicable identically). One corrective round absorbed the proof redesign.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07corr-sqlite2-cand-{jit,native}.log`, `s07corr-sqlite2-base-{jit,native}.log`, `s07corr2-live-driver.log`, `s07corr-branch3-*-*.log`; retrospective-s07-r1.md (S07-LIVE-BRANCH3 entry).
- Prevention: before expanding live evidence, prove the changed branch is reached (one shape that fails on baseline at the target branch vs passes on candidate, red->green at the branch); treat first identical matches as controls, not branch evidence; matched failures are never successes.

## S07-NUGET-CACHE-COLLISION - same-version feeds silently resolve the wrong core (Step 7)

- Symptom: first Step 7 branch-3 feed arms (candidate feed, version 1.1.7) silently loaded the Step-6 baseline core from the shared global NuGet cache (both feeds publish id `NextORM` 1.1.7): candidate arm showed baseline duplicate-parameter failures and the old IL3050 at ILC, briefly suggesting the candidate did not work.
- Root cause: NuGet global-packages cache keyed by id+version across local feeds; no per-feed isolation, and no dll identity read-back before trusting arms (same family as Step 5/6 NU5037 isolated-cache faults, different mechanism: silent substitution, no error).
- Effect on attempts/cycles: none consumed after diagnosis (dll sha256 identity + signature-failure pattern); all later arms used isolated NUGET_PACKAGES per feed with identity verified (cand f5ad4c89... == corrective feed, base d8af3990... == Step-6 feed). Superseded arms preserved.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07-branch3-cand-{jit,native}.log` (first, colliding arms), `s07corr-branch3-*-publish*.log` (isolated reruns); retrospective-s07-r1.md.
- Prevention: isolate NUGET_PACKAGES per feed arm whenever two feeds share id+version; read back the loaded core dll sha256 against the feed package before trusting any arm result.

## S07-LIVE-HOST-CAP - live arm receipts inherited cap without fixing it (Step 7)

- Symptom: round-0 live arm logs recorded argv + watchdog but not the effective heap cap (helper inherited env; the arm receipt did not fix it), so S560-04 evidence discipline could not be verified from the receipts alone. Absence of a cap in the receipt is not evidence of an uncapped run.
- Root cause: env passed implicitly through the parent process instead of explicitly per arm; header format predated the corrective requirement.
- Effect: corrective driver v3 passes `DOTNET_GCHeapHardLimit=0x200000000` explicitly in every arm's env_extra and prints cap + watchdog + argv + rc in each arm header; CHECK refuted the finding on the new series.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07corr2-live-*-a1.log` headers (`DOTNET_GCHeapHardLimit=0x200000000`, 300s independent watchdog, `# END rc=`), `s07corr-live-server-parity.py`; retrospective-s07-r1.md.
- Prevention: fix cap/watchdog/argv/rc in the arm receipt itself (explicit env per arm, printed in header) for every streamed run; never rely on inherited environment as evidence.

## S07-DISK-FULL-QUALIFIED - host disk exhausted by accumulated campaign temp dirs (Step 7 corrective)

- Symptom: the corrective qualified round's jit-server publish failed MSB3027/MSB3021 'not enough space on the disk' (host free space ~0 GB after seven steps of per-step publish workdirs, caches and parity arms under Temp).
- Root cause: campaign scratch accumulation with no space hygiene between steps; packs had already succeeded, no native measurement was taken from the failed attempt.
- Effect on attempts/cycles: none consumed (superseded step temp dirs freed, 20.6 GB, keeping the s06 baseline feed and the corrective feed; round rerun once on the same freeze; failed log preserved; s06/rejected feeds retained as evidence roots are the .pdca logs, not temp binaries).
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07corr-qualified-publish.log` (rc=1 disk-full), `s07corr-freesp.py`, `s07corr-qualified-publish2.log` (rc=0 rerun); retrospective-s07-r1.md.
- Prevention: check free space before a qualified round; prune superseded step temp workdirs at step boundaries (keep feeds needed for pending baselines; evidence lives under .pdca, not Temp).

## S07-LIVE-PROBE-FAULTS - probe publish flag and idiom faults masquerading as results (Step 7)

- Symptom: (a) SqlClient seed failure on sqlserver native arm under probe-side `-p:InvariantGlobalization=true` ('Globalization Invariant Mode is not supported'); (b) any/all captured-builder idiom and GreaterThan forms failed at expression construction identically on all arms, initially mistaken for branch evidence.
- Root cause: probe publish flags copied from a different probe class (sqlite runner tolerates invariant globalization; SqlClient does not — Step 6 server native publishes omit the flag), and any/all idioms not validated against a working reference shape (T304 equality form) before scaling to five providers.
- Effect on attempts/cycles: none product-side; v1 driver preserved superseded, s07b/corr2 reruns with remedies (no invariant flag on server native; equality forms); identical failures recorded as failures, never successes.
- Evidence: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/s07-live-sqlserver-native-a1.log`, `s07-live-driver.log` (v1), `s07b-live-driver.log`, `s07corr2-live-driver.log`; retrospective-s07-r1.md.
- Prevention: smoke-test the stand (space, cache, dll identity, one-provider probe run, cap header) before expanding to all providers; classify failures product/probe/environment separately before drawing parity conclusions.

## S07-STATE-REPORT-TRANSFER - retry premise vs persisted state + condensed CHECK labelled verbatim (Step 7 recurrence of D560-INC-08 / INC-01 family)

- Symptom: (a) two Step 7 transport retries stated false premises (step not opened / unknown write outcome); persisted status + probe evidence refuted both — checkpoint+digest reconciliation prevented reopen/reset/extra round each time. (b) `check-incoming-report-corr.md` was recorded as verbatim in status while the forwarded CHECK text is condensed (reasons + routing preserved, part of rationale/links lost; full CHECK exists only in dialogue, status carries the outcome without an exact raw reference).
- Root cause: retry dispatches composed from intended state rather than a checkpoint read-back (same as D560-INC-08); condensed summaries travelling under a verbatim label without a persisted raw artefact (same transport path as D560-INC-01/06/09, S05-CHECK-REPORT-FIDELITY, S06-HANDOFF-FIDELITY).
- Effect on attempts/cycles: none consumed (re-anchoring continued the same attempts); byte-identity of the round-0 CHECK report is not provable from the stored record alone — dispositions, counts and routing survived intact and acceptance rested on independently re-readable evidence logs.
- Evidence: status Step 7 `#### DO result` transport-retry re-anchor + corrective re-anchor; `.pdca/issue-560-correlated/rv1/attempts/s07-n1/check-incoming-report-corr.md`; retrospective-s07-r1.md (transfer finding).
- Prevention: unchanged — reconcile step/attempt/digest from persisted state before any retry write; persist raw CHECK returns (or exact references) separately from condensed summaries; never upgrade a condensation's label to verbatim.

## D560-CAMP-BOOTSTRAP - preparation ready != ready (Step 1)

- Symptom: preparation recorded ready while the publish recipe carried a test-host GC cap into dotnet publish (capped ILC OOM; uncapped success non-qualifying); the qualifying regime (run-B: 8 GiB cap + independent 600s watchdog + receipt fields) was pinned only mid-Step-1 via a CHECK->PLAN revision, and no baseline could be credited during preparation.
- Root cause: toolchain (publish/ILC) limits and test-host limits conflated at preparation; qualification criteria (cap basis, watchdog independence, receipt fields) not pinned before the first credited run.
- Effect on attempts/cycles: Step 1 consumed r1 + r2 revisions and one evidence re-gather (n=2/3) to establish a decision-grade baseline; counters preserved, no product credit taken from non-qualifying runs.
- Evidence: `.pdca/issue-560-correlated/rv1/preparation.md:3,48-50`; status Step 1 (lines 123-131, 688-697 in retrospective citation); retrospective-campaign.md (D560-CAMP-BOOTSTRAP).
- Prevention: distinguish toolchain vs test-host limits before the first credited run; pin qualification (cap + watchdog + receipt fields) in preparation; unknown regime -> authorized bounded diagnostic, never a purported baseline; no baseline during preparation.

## D560-CAMP-RECOVERY - retry reconstructed state; bookkeeping pointers drifted (Steps 1-7)

- Symptom: interrupted dispatches repeatedly arrived with false premises (step not opened / unknown write outcome) against checkpoint+evidence already open (status:619-623,745-746 and recurrences); Step-1 evidence-only counter drift (D560-INC-02), a stale Step-7 header pointer (n=1/3) fixed only at ACT, and closeout-era competing pointers (closed vs running) recurred; reconciliation time unmeasured.
- Root cause: retry dispatches composed from intended state rather than a narrow pre-retry read-back; summaries derived from dispatch text instead of persisted continuation/N/r/n/candidate/action-ran facts.
- Effect on attempts/cycles: no reopen/reset/extra rounds resulted (re-anchoring held every time); cost was executor reconciliation effort per retry, unmeasured.
- Evidence: status Step 2/3/4/5/7 retry notices + Step 7 corrective re-anchor; retrospective-campaign.md (D560-CAMP-RECOVERY).
- Prevention: interrupted state-changing dispatch requires one narrow read-back pre-retry (continuation, N/r/n, candidate, action-ran); derive summaries from it; distinguish outcome-recorded/retrospective-pending from ACT-complete; keep post-commit observations out of the live pointer.

## D560-CAMP-HANDOFF - summaries and pins travelled as sources (Steps 1-7)

- Symptom: Step-1 r1 PLAN/CHECK originals absent throughout (status:111-117,133-143); Step-7 incoming CHECK labelled verbatim but condensed (status:627-629,639-641 + check-incoming-report-corr.md); plan-r2 pin recorded in LF form while disk bytes are CRLF, and the recorded pin lost a 10-hex segment (CA299F05F5), detected only at whole-goal transport verification (status:742,753); hop where each degradation occurred unknown.
- Root cause: condensed summaries and transcribed digests travelled in place of raw returns/exact references; digest byte-mode (raw vs LF-normalized) not labelled at first use; full-digest validation not performed at first handoff.
- Effect on attempts/cycles: no decision error (dispositions/counts/routing survived; acceptance rested on independently re-readable evidence); transport repairs consumed no revision/counter (recorded both digests).
- Evidence: status Baseline record pin; `.pdca/issue-560-correlated/rv1/plan-r2.md` raw 9DF956F3... / LF F6A272CA...CA299F05F5...; retrospective-campaign.md (D560-CAMP-HANDOFF).
- Prevention: persist raw return or exact reference pre-dispatch; label summaries as summaries; compute digests from the artifact in explicit byte mode and validate the full digest at first handoff; missing stays absent; transport repair != revision.

## D560-CAMP-STANDING - boundary read as permission (clarified Steps 1-2, held)

- Symptom: standing merge-at-boundary wording (status:84-85) sat next to the explicit-authorization rule; a clarified reading (status:157) was needed. No unauthorized operation was evidenced at any point.
- Root cause: trigger language (boundary reached / ref moved) not separated from authorization language (explicit per-merge permission) in standing instructions.
- Effect on attempts/cycles: none (no merge/rebase/push ever performed; origin-move rule applied as trigger-to-reverify only).
- Evidence: status:84-85,157; retrospective-campaign.md (D560-CAMP-STANDING).
- Prevention: separate trigger vs authorization everywhere standing instructions touch git; ref movement prompts decision + re-verification, never grants; do not carry superseded wordings as live.

## D560-CAMP-EVIDENCE-OPS - stand validation after fan-out (Steps 6-7, whole-goal)

- Symptom: 50 deterministic missing-dependency launches retried as readiness (Step 6, ~600s of a 671s driver in scheduled wait); Step-7 disk cleanup deleted historical probe binaries later named for parity reuse; whole-goal re-gather had to distinguish expected-values evidence from required-path evidence (public shapes folded before the changed branch).
- Root cause: evidence operations validated after fan-out (retry classification by outcome slot, no pre-flight smoke/identity checks, no retention contract for reuse-needed artifacts at step close, scenario-name matching instead of reaching-scenario mapping).
- Effect on attempts/cycles: Step-6 S560-04 unmet at round-0 (recovered by reconciliation, non-blocking at recheck); Step-7 corrective + whole-goal rounds absorbed stand fixes (isolated caches + dll identity, explicit caps, freed space, branch-bound probes); deleted binaries narrowed rg1/rg2 reuse to equivalence-by-trace (exact gap carried to whole-goal CHECK, which accepted it).
- Evidence: status:742,749,753-754 (whole-goal citations); attempts/s06-n1/s06-rg1-receipt-reconcile.md; attempts/s07-n1/wholegoal-rg{1,2}/; retrospective-campaign.md (D560-CAMP-EVIDENCE-OPS).
- Prevention: pre-fan-out smoke per arm (identity/startup/receipt controls; retry only diagnosed transients); pre-freeze map each mandatory behavior to a reaching scenario; at step close retain whole-goal reuse needs with a reclaimable-ID list (neither retain-every-binary nor prescribe CHECK's methods).

## Closure-blocker note (missing sources)

Complete canonical r1 PLAN and r1 CHECK reports remain absent from executor evidence (transport gap, D560-INC-01). This does not block Step 1, Step 2, Step 3, Step 4, Step 5, Step 6, Step 7 or campaign ACT closure (acceptance rests on r2 contract + preserved evidence), but the r1 restore stays open until the driver forwards exact originals or references. Never reconstruct. (Campaign retrospective source: `.pdca/issue-560-correlated/rv1/retrospective-campaign.md`; Step 7 ACT retrospective source: `.pdca/issue-560-correlated/rv1/attempts/s07-n1/retrospective-s07-r1.md`; Step 6 ACT retrospective source: `.pdca/issue-560-correlated/rv1/attempts/s06-n1/retrospective-s06-r1.md`; Step 5 ACT retrospective source: `.pdca/issue-560-correlated/rv1/attempts/s05-n1/retrospective-s05-r1.md`; Step 4 source: `.pdca/issue-560-correlated/rv1/attempts/s04-n1/retrospective-s04-r1.md`; Step 3 source: `.pdca/issue-560-correlated/rv1/attempts/s03-n1/retrospective-s03-r1.md`; Step 2 source: `.pdca/issue-560-correlated/rv1/attempts/s02-n1/retrospective-s02-r1.md`.)
