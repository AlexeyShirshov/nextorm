# PDCA process defects — campaign issue-461-462-pginline, step S-461-DIALECT-REUSE (N=6)

Internal spec (not linked from public docs). One section per defect: stable key, symptom,
root cause, effect on attempts/cycles, evidence pointers, prevention measure.

## `N6-interrupted-do-checkpoint`

- **Symptom:** a resume dispatch stated that no DO candidate existed for step
  S-461-DIALECT-REUSE (N=6, r=1, n=1/3), but the worktree contained an unrecorded partial
  candidate from failed prior executor sessions: a core `PrepareSqlQuery` addition and a
  file move of `PostgresDialect.cs` plus the vector types into `src/nextorm.postgres.sql/`
  with no project file, accompanied by orphan evidence logs (`build-core-1.log`,
  `build-core-2.log`, `shipped-lines-candidate.txt`).
- **Root cause:** two executor sessions terminated with host endpoint errors after writing
  product files but before recording any DO progress in the campaign status. The next
  dispatch was composed from the last persisted checkpoint text, which did not (and could
  not) describe the unrecorded writes.
- **Effect on attempts/cycles:** none on counters — the partial work was reconciled to the
  same plan pin, accepted basis and open attempt (n=1/3) and completed there; no attempt
  was consumed by the interruptions and no step was re-opened or re-pinned. CHECK r1/r2
  confirmed it supports continuation, not a counter reset, and does not by itself
  invalidate later outputs. One stale-pointer hazard remained: historical progress rows
  still read `n=1` while the governing attempt became n=2/3 (reconciled by bookkeeping
  note, history not rewritten).
- **Evidence:** `.pdca/issue-461-462-pginline/rv1/N6-S-461-DIALECT-REUSE/observations-N6.md`
  (Notice, re-anchor section); campaign status step S-461-DIALECT-REUSE DO result and
  `#### Defect history`; preserved interrupted-run records `build-core-1.log`,
  `build-core-2.log`, `shipped-lines-candidate.txt` in the same evidence root.
- **Prevention:** (1) a DO executor records candidate ownership in the status progress log
  at the first product write of a session (before long build/test sequences), so a host
  failure leaves a persisted pointer to the partial state; (2) a resume dispatch must be
  preceded by a `git status`/`git diff --stat` reconciliation against the checkpoint —
  any pre-existing product diff is a Notice to reconcile, never silently assumed absent;
  (3) dispatch briefs must not assert "no candidate exists" from checkpoint text alone.

## `N6-run-supervisor-deadline` (evidence tooling)

- **Symptom:** the local supervised-run launcher (`run-supervised.py`, evidence tooling
  written during attempt 1) checked elapsed time inside its `for line in proc.stdout`
  loop; a silent hung child blocks the read indefinitely, so `timeout_s=600` was logged
  but not enforced. Four credited runs established GC settings and short completions, not
  an enforced wall deadline (CHECK r2, High).
- **Root cause:** deadline enforcement was coupled to output arrival instead of process
  lifetime.
- **Effect:** evidence-only round at n=2/3 (candidate frozen): launcher fixed (reader
  thread + `proc.wait(timeout)` in the main thread, tree kill on expiry), silent-child
  termination demonstrated, still-needed runs re-executed under the fixed supervisor. No
  product attempt consumed.
- **Evidence:** defective launcher preserved as `run-supervised-r1-defective.py`;
  CHECK r2 diagnosis (`check-report-N6-r2.md`); fix demonstration
  `supervisor-silent-demo.log` (silent child terminated at 5.11 s with timeout_s=5);
  supervised rerun logs at n=2/3.
- **Prevention:** any future local supervisor must (1) enforce deadlines independent of
  stdout (wait-with-timeout in the owning thread, reader thread only pumps output) and
  (2) ship with a silent-child termination demonstration before credited use — a logged
  deadline is not an enforced deadline.


## `N9-handoff-brief-omission` (handoff packaging)

- **Symptom:** the ready CHECK handoff for Step S-461-TX-INSERT (`check-handoff-N9-r1.md`) was
  incomplete: it contained the inline contracts (941 lines to EOF) but neither the cycle-specific
  dispatch brief nor the `<!-- end CHECK handoff -->` end marker, so `pdca-check` correctly refused
  to start. The brief existed only in a separate file (`check-handoff-brief-N9-r1.md`).
- **Root cause:** the DO-side assembler concatenated only the contract blocks into the handoff file;
  the brief was written as a sibling artefact and never concatenated, and no end marker was emitted.
  No read-back verification of the assembled packet ran before the DO return.
- **Effect:** one lost CHECK dispatch (packet rebuilt at the same path with the brief appended and
  the contracts preserved byte-for-byte; verification log `handoff-verify-N9-r1.log` 15/15 PASS).
  No product impact; counters `N=9 r=1 n=1/3` unchanged; not an attempt.
- **Evidence:** `.pdca/issue-461-462-pginline/rv1/N9-S-461-TX-INSERT/check-report-N9-r1.md`
  (handoff finding, `confirmed`/fixed); `handoff-verify-N9-r1.log` SHA-256
  `FAE7AC978711678DB993224A755CAC7849E333CEF835A5AA6C557D7B6DBF96A3`; campaign status step
  S-461-TX-INSERT DO result (packaging-defect note) and shared progress log.
- **Prevention:** (1) the executor's handoff assembler must append the complete cycle brief and the
  `<!-- end CHECK handoff -->` marker into the same file it returns as the ready handoff — a sibling
  brief file is not a handoff; (2) every ready handoff is read back to EOF and verified (contract
  present whole, brief fields present, end marker last, line count/hash recorded, verification log
  persisted) before DO returns; (3) a checker refusal for an incomplete packet is a packaging
  defect, never a product finding and never an attempt.

## `N10-scratch-build-log-overwrite` (evidence tooling)

- **Symptom:** during step S-461-TX-SELECT (N=10) evidence gather round 2/2, the first build of
  the scratch probe (`probes10`, exit 1, CS1503 wrong generic argument in probe source, never
  executed) was redirected to `probe10-build-r2.log`; the corrected rebuild reused the same log
  path, overwriting the failed attempt's primary output. The failure survives only as a transcript
  note and the round-2 observation text.
- **Root cause:** build-retry reused one log path instead of a fresh per-attempt log under the
  evidence root; no preservation step ran between the failed and corrected builds.
- **Effect:** nonblocking process deviation (confirmed at CHECK r3). That failed run is **not
  credited** as evidence; no counters changed (`N=10 r=1 n=1/3` during the gather); the corrected
  build (exit 0) and the supervised runs it produced are unaffected. Recorded here per the
  campaign process-defect rule; preserved in the status DO result, not only in this spec.
- **Evidence:** `rv1/N10-S-461-TX-SELECT/guards-round2-observation-N10.md` (build-history note);
  `rv1/N10-S-461-TX-SELECT/check-report-N10-r3.md` (nonblocking process deviation);
  `probe10-build-r2.log` SHA-256 `AAC65C4478958B8132D67506006602CF35A0C2804FA785B08842F46B6CE3B989`
  (corrected exit-0 build only).
- **Prevention:** every build attempt (including failed inner-loop iterations) gets its own
  immutable log path under the evidence root (attempt/run suffix); a retry never redirects onto a
  previous attempt's log — the failed output is preserved and the new attempt is a new record.

## `N14-closed-evidence-overwrite` (evidence tooling)

- **Symptom:** during step S-461-TX-SAVEPOINT (N=14) DO evidence generation, the adapted
  preservation comparator's output path still pointed at the closed N12 log
  `rv1/N12-S-461-TX-DELETE/preservation-binding-N12-r2.log`; running it overwrote that
  protected closed-step artifact with N14 comparison output. The path substitution had
  searched for a forward-slash variant of a backslash path and silently matched nothing.
- **Root cause:** a copied script's output constant was retargeted by unverified text
  replacement (no assertion that the replacement matched), and no check compared the output
  path against the current step's evidence root before writing. The write therefore landed
  outside the active step's evidence root, in a closed step's protected history.
- **Effect:** nonblocking for the product (confirmed at CHECK r1, medium severity): no
  product/test/doc file changed. The overwritten log was restored byte-identically by
  deterministic regeneration from the committed basis files (the N12 candidate test file is
  exactly committed `01c6ef99…`) and verified SHA-256
  `CB430EEFE9DCB1F4BC6507F82DB44838F13FDCDCF17F6F802CD4FCB9447A2CF8`, equal to the value
  recorded before the incident in N12 `hashes-N12-gather2.txt`. No counters changed
  (`N=14 r=1 n=1/3`); the incident is recorded in the N14 status DO result, the CHECK r1
  report and the N14 retrospective input, not only here.
- **Evidence:** `rv1/N14-S-461-TX-SAVEPOINT/restore-n12-preservation-log.py` (regeneration +
  hash assertion); `rv1/N14-S-461-TX-SAVEPOINT/hashes-N14-r1.txt` (cross-check line with the
  restored SHA-256); `rv1/N12-S-461-TX-DELETE/hashes-N12-gather2.txt:3` (pre-incident hash);
  `rv1/N14-S-461-TX-SAVEPOINT/check-report-N14-r1.md` (finding
  `N14-closed-evidence-overwrite`, confirmed, nonblocking).
- **Prevention:** before any evidence-generating script writes output, verify the output
  path belongs to the current step's evidence root (`.pdca/<task>/rv<k>/N<nn>-<step>/…`) and
  refuse if it resolves into a closed step's evidence tree; retargeting a copied script's
  paths requires an asserted replacement (match count == 1) and a post-write hash/status
  check of neighbouring protected artifacts. A write to closed-step evidence is a
  process defect even when the bytes are later restored.

## `N19-retrospective-handoff-extra-contract` (handoff packaging)

- **Symptom:** the per-step ACT retrospective handoff for S-461-TX-ASYNC-SELECT (N=19)
  included the complete `check.md` inline and the `act.md` Closing order section, although
  the retrospective-mode contract requires only the retrospective section plus the applicable
  scope/inputs. The handoff verifier confirmed those extra blocks as `ALL_PASS` rather than
  flagging them.
- **Root cause:** the handoff was assembled by copying the N18 retrospective assembler
  (which already contained the extra-contract composition) and only retargeting paths; the
  verifier checked presence/completeness of each included block but never checked
  mode-appropriateness (required sections present AND other-mode sections absent).
- **Effect:** extra context was passed to the retrospective checker; no effect on the step
  outcome was established (accepted at CHECK r3 before the handoff was packaged; the
  retrospective report itself records the defect as lesson 3 with no outcome impact).
  Counters unchanged (`N=19 r=1 n=2/3`); recorded by the same checker in retrospective mode
  (`act-retrospective-N19-r1.md`), not by a new CHECK.
- **Evidence:** `rv1/N19-S-461-TX-ASYNC-SELECT/retrospective-handoff-N19-r1.md:364–366`;
  `rv1/N19-S-461-TX-ASYNC-SELECT/assemble-retrospective-handoff.py:15–28`;
  `rv1/N19-S-461-TX-ASYNC-SELECT/retrospective-handoff-verify-N19-r1.log:1–10` (`ALL_PASS`);
  `rv1/N19-S-461-TX-ASYNC-SELECT/act-retrospective-N19-r1.md` (lesson 3).
- **Prevention:** a handoff verifier for a given mode must assert both directions — the
  sections required for that mode are present byte-intact, and sections belonging to a
  different mode (full `check.md` candidate contract in retrospective mode; closing-order
  material not required by the dispatch) are absent. Copying a prior step's assembler
  requires re-checking its composition against the current mode contract, not only its
  paths. Presence-only `ALL_PASS` is not completeness evidence for mode compliance.

## `N20-probe-resource-and-oracle` (test resources + refusal oracle)

- **Symptom:** for step S-461-TX-ASYNC-UPDATE (N=20), the first boundary-probe launcher
  (`run-probes20.py`) created and deleted a new `postgres:17` container, contrary to the
  project contract to use an already-running `wslc` database after preflight; and the
  refusal probes (`probes20/Program.cs`) verified the target row only after a control
  write on the same key or after rollback, so a snapshot could not distinguish
  "refused without dispatch/change" from "written, then overwritten/rolled back".
- **Root cause:** the probe launcher copied prior steps' disposable-container pattern
  without re-checking the current permitted-resource route (preflight + ownership), and
  the probe oracle was designed around post-cleanup outcomes (equal final state) rather
  than an observation taken before any action capable of erasing the refusal's effect.
- **Effect:** CHECK r1 left S20.3 `unverified` on process/evidence grounds (no product
  defect established, no fix attempted); one evidence-gather round at the same attempt
  (`N=20 r=1 n=1/3`) closed it — preflight recorded that no permitted PostgreSQL endpoint
  existed and nothing was spawned/deleted, and `probes20b` observed each row inside the
  still-open transaction before dispose/detach/control-write/rollback, with real
  in-process ADO transactions (SqliteTransaction on a PostgreSQL-dialect context)
  accepted by CHECK r2 as refusal-boundary proof. Counters unchanged.
- **Evidence:** `rv1/N20-S-461-TX-ASYNC-UPDATE/run-probes20.py:12-17,59-74`;
  `rv1/N20-S-461-TX-ASYNC-UPDATE/probes20/Program.cs:113-125,144-156,173-225`;
  `rv1/N20-S-461-TX-ASYNC-UPDATE/check-report-N20-r1.md` (finding, confirmed);
  `rv1/N20-S-461-TX-ASYNC-UPDATE/wslc-preflight-gather1.log`;
  `rv1/N20-S-461-TX-ASYNC-UPDATE/probe20b-*-supervised.log` (5 modes, exit 0 `ALL_PASS`);
  `rv1/N20-S-461-TX-ASYNC-UPDATE/check-report-N20-r2.md` (S20.3 `met`, closed);
  `rv1/N20-S-461-TX-ASYNC-UPDATE/act-retrospective-N20-r1.md` (lessons 1-2).
- **Prevention:** start evidence runs from preflight and resource-ownership checks —
  absence of a permitted server does not authorize creating one; when a refusal
  condition is provider-independent, a real local equivalent may be proposed but must
  state explicitly what it proves and what it does not. Design probes in four separated
  phases (preparation, target call, observation, cleanup): attribute preparation errors
  (e.g. seed literals) to preparation, and observe the refusal's effect before any
  control write, detach, or rollback that could erase it; a successful control call
  afterwards proves transaction usability, not the absence of a masked write.


## `N21-probe-rollback-oracle` (probe oracle)

- **Symptom:** for step S-461-TX-ASYNC-DELETE (N=21), the first enlist/variant/policy
  probes (`probes21/Program.cs`, copied from the N20 update probe) inserted the control row
  inside the native async transaction, deleted it with a control delete, rolled back, and
  asserted that the row still existed under its name. Rollback correctly restores the
  pre-transaction state (where the row did not exist), so the three probes exited 1 at
  `*-rollback-restores` with `idNN=<none>` (all earlier refusal/observation cases passed).
- **Root cause:** the oracle expectation was copied from an UPDATE probe where rollback
  restores an existing row; for a DELETE probe whose control row existed only inside the
  transaction, the before-image is absence. The probe did not write down the pre-transaction
  state and the expected state after each transaction outcome.
- **Effect:** DO self-detected evidence-probe defect, not a product defect; no attempt or
  counter change (`N=21 r=1 n=1/3`). Failed logs preserved (`probe21-enlist-supervised.log`,
  `probe21-variant-supervised.log`, `probe21-policy-supervised.log`); `fix-probe21b.py`
  seeds control rows before `BeginNativeTransactionAsync`, and all five corrected
  `probe21b-*` runs exited 0.
- **Evidence:** `rv1/N21-S-461-TX-ASYNC-DELETE/probe-fix-observation-N21.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/probe21-*-supervised.log` (failed runs kept);
  `rv1/N21-S-461-TX-ASYNC-DELETE/fix-probe21b.py`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/probe21b-*-supervised.log` (all modes exit 0);
  `rv1/N21-S-461-TX-ASYNC-DELETE/act-retrospective-N21-r1.md` (lesson 1).
- **Prevention:** when adapting a probe to another operation, first record the initial
  state (seeded before the transaction) and the expected state after each transaction
  outcome; seed control rows outside the transaction when rollback restoration of a
  pre-existing row is asserted.

## `N21-check-report-transcription` (handoff/integrity bookkeeping)

- **Symptom:** the saved `check-report-N21-r1.md:20`, named verbatim, contains the
  impossible `postgres unit 2054/2049`; the original CHECK r1 report and
  `unit-postgres-supervised.log:9-11` give `2054/2054`. The saved r1 file was preserved
  unchanged and a separate errata was added; the cause of the transcription discrepancy
  and host-side verification of the claimed saved-file digest are not established.
- **Root cause:** transcription/verification gap when saving the CHECK report; the saved
  file digest was recorded but the saved numeric text was not reconciled against the
  original report and primary unit log.
- **Effect:** non-product accounting finding confirmed at CHECK r2 (medium); verdict and
  test results unaffected; counters unchanged `N=21 r=1 n=1/3`. Saved r1 report preserved
  unchanged (`SHA-256 DD0366677AC0E0D4B075F5BAF8BAFD7CA0086734AA6345A2E6D5886B072AE4C5`),
  errata added (`check-report-N21-r1-errata.md`, SHA-256
  `7FE025114210EF68CD783590E2AF456B51D08F3EAA01C2D9C18D0C0A90C87743`).
- **Evidence:** `rv1/N21-S-461-TX-ASYNC-DELETE/check-report-N21-r1.md:20`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/unit-postgres-supervised.log:9-11`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/check-report-N21-r1-errata.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/check-report-N21-r2.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/act-retrospective-N21-r1.md` (lesson 3).
- **Prevention:** compare saved report numbers against the original source and primary log;
  keep the original unchanged and express corrections in a separate errata with source
  value, unit and evidence pointer; do not rewrite history silently.

## `N21-perf-handoff-error-label` (handoff transfer labels)

- **Symptom:** `perf-analyst-handoff-N21-r2.md:9-10` labels 88.15 and 77.11 us as
  `StdErr`; the primary benchmark table column is `Error` (half of the 99.9% confidence
  interval). Means, ratio and wall time were correct. A file handoff does not by itself
  prove actual delivery to the ADO perf analyst.
- **Root cause:** the handoff copied statistical column labels inaccurately and treated
  preparation of the handoff as if it were evidence of delivery.
- **Effect:** non-product transfer-label finding confirmed at CHECK r2 (medium); measured
  gate unaffected; counters unchanged. Original handoff preserved unchanged; errata added
  (`perf-analyst-handoff-N21-r2-errata.md`, SHA-256
  `86AC67F5A0C2E91AB7274BEA88B011C8C294EFB5A69BD60F8E1A12B626309935`).
- **Evidence:** `rv1/N21-S-461-TX-ASYNC-DELETE/perf-analyst-handoff-N21-r2.md:9-10`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/perf-acceptance-r2-supervised.log`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/perf-analyst-handoff-N21-r2-errata.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/check-report-N21-r2.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/act-retrospective-N21-r1.md` (lesson 3).
- **Prevention:** copy metric column labels and units exactly from the primary table
  (`Error` = half 99.9% CI, not `StdErr`); keep preparation and actual delivery of a
  handoff as distinct states; preserve original handoff and issue an errata when a label
  is corrected.

## `N21-probe-warning-policy` (scratch probe build policy)

- **Symptom:** `probes21c/probe21c.csproj` sets `TreatWarningsAsErrors=false`, and
  `probe21c-build.log` contains one `CS8321` warning for an unused local function. The
  scratch build therefore did not have zero warnings; product builds have their own
  separate zero-warning receipts.
- **Root cause:** scratch probe project copied a permissive warning policy and left an
  unused local helper; summary reporting could blur scratch build policy with product
  build policy.
- **Effect:** confirmed for scratch probe only at CHECK r2; non-product; executed
  assertions unaffected; counters unchanged. No product change.
- **Evidence:** `rv1/N21-S-461-TX-ASYNC-DELETE/probes21c/probe21c.csproj`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/probe21c-build.log`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/check-report-N21-r2.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/act-retrospective-N21-r1.md` (lesson 3).
- **Prevention:** record the actual warning policy and warning count/result for scratch
  probe builds; do not present scratch warnings as zero; keep product build receipts
  separate and explicitly attributed.

## `N21-host-blocker-recovery` (recovery note)

- **Symptom/context:** per dispatch input, three executor runs ended with host model
  availability error `Model unavailable: opencode-go/muse-ember-1.1-free`; the status
  records the interruption and later recovery, but no separate receipt exists for each
  of the three calls. The cause of unavailability was not established.
- **Handling:** recovery verified plan pin/status/counters from durable state
  (`N=21 r=1 n=1/3`), reconciled the uncommitted 6-path candidate in place, preserved the
  protected N19+N20 edit separately and kept all failed logs, fixed only the scratch
  probe oracle, and corrected stale model-pair profile text in the r2 brief from
  read-only host profile/dispatch. No re-open/re-pin/renumber/reset; no product failure
  inferred from the host blocker.
- **Evidence:** campaign status `issue-461-462-pginline.md` progress log and recovery
  note; `rv1/N21-S-461-TX-ASYNC-DELETE/plan-r1.md`;
  `rv1/N21-S-461-TX-ASYNC-DELETE/act-retrospective-N21-r1.md` (lesson 2).
- **Prevention:** keep host-role launch errors distinct from product failures; after
  recovery bind actual producer, PLAN, counters, candidate and protected changes to the
  persisted state; do not re-open a step or rename an attempt because the session changed.


## `N22-stale-manifest-reference` (handoff/accounting integrity)

- **Symptom:** for step K-461-TX-ASYNC-INSERT-AOT (N=22), the saved
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/observations-N22.md:26` cites an earlier manifest
  digest `1B619FE7…0474F` for `hashes-N22-r1.txt`, while the handoff and final
  verification carry `0E246FDD485B4A9451D0445741E6A4D818DE302880DD170EED4FA1C3E90EB686`
  (after `observations-N22.md` was added to the manifest, the manifest itself changed
  digest again). The recorded hashes were re-verified: freeze checked 21/21 entries with
  no mismatches; the final digest was confirmed by `final-verify-N22.txt` and
  `n22_final_verify.py`. No effect on run results or the accepted outcome.
- **Root cause:** the evidence manifest includes the observations file that in turn cites
  the manifest's digest; the digest was recorded inside a file listed in the manifest, so
  updating the manifest invalidated the citation in the evidence text preserved after
  CHECK. The cause of the stale reference itself was not otherwise established.
- **Effect:** confirmed nonblocking accounting error (low) at CHECK r1; saved evidence
  preserved unchanged; counters unchanged `N=22 r=1 n=1/3`; no product change, no commit.
- **Evidence:** `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/observations-N22.md:26`;
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/hashes-N22-r1.txt`;
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/freeze-verify-N22.txt`;
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/final-verify-N22.txt` /
  `n22_final_verify.py`;
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/check-report-N22-r1.md`;
  `rv1/N22-K-461-TX-ASYNC-INSERT-AOT/act-retrospective-N22-r1.md` (lesson 3).
- **Prevention:** record the final manifest digest in a separate, stable external record
  (status, handoff verification log, etc.) outside the files listed in the manifest;
  avoid a circular reference between a manifest and a file it lists; preserve saved
  evidence unchanged and express corrected references outside it.

## `N23-check-introduced-delivery-gate` (CHECK-added acceptance prerequisite)

- **Symptom:** at CHECK r2/r3 for step S-461-AOT-INSERT-METADATA (N=23) CHECK made confirmation of delivery of performance numbers/conclusions to the profile ADO perf analyst (`nextorm-db-perf-analyst`) a separate acceptance gate, although no such criterion existed in the pinned step PLAN or the listed cached-path acceptance gate. The driver attempted the requested dispatch with the prepared payload `perf-analyst-dispatch-payload-N23.md`; the host rejected that specific call with exact `{"error":{"type":"permission.rejected","message":"Permission denied: subagent"}}`; no delivery occurred and no recipient confirmation or analyst opinion exists. CHECK r4 withdrew the added gate as CHECK-introduced, not in PLAN, and accepted the step; the r3 recoverable blocker is retained as history. Delivery remains NOT performed and NOT claimed.
- **Root cause / tension:** the CHECK r2/r3 decision treated an overlay handoff expectation (`.opencode/skills/nextorm-pdca/SKILL.md:191` and `:337–339`) as an N23 acceptance prerequisite, while `:15–18` states subject agents are for interactive work and are not dispatched in-cycle; the overlay wording is ambiguous. From one rejected call a blanket prohibition of all subagents cannot be concluded either.
- **Effect:** process/workflow only; no product, test, documentation, benchmark or commit effect; 0 product fixes; counters unchanged `N=23 r=1 n=1/3`; no retry, no workaround, no widened permissions; delivery attempt/diagnostic preserved for possible authorized interactive follow-up.
- **Evidence:** `rv1/N23-S-461-AOT-INSERT-METADATA/check-report-N23-r2.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/perf-analyst-dispatch-diagnostic-N23-r2.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/check-report-N23-r3.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/check-report-N23-r4.md:1–13`; `rv1/N23-S-461-AOT-INSERT-METADATA/blocker-N23-perf-analyst-delivery.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/act-retrospective-N23-r1.md` (lesson 2).
- **Prevention:** derive acceptance prerequisites strictly from the pinned PLAN/approved criteria and the existing applicable gate; verify specialist-handoff wording against the role-policy lines before making it a blocker; do not dispatch subject agents inside the cycle when the project overlay forbids it; keep handoff preparation, delivery attempt and delivered receipt as distinct states and never substitute checker/executor opinion for the specialist's.

## `N23-candidate-hash-transcription` (handoff hash and verifier)

- **Symptom:** the r1 CHECK handoff/brief and r1 status entries transcribed `EntityMetadataBuilder.cs` as `77A2011087C2FB1D642DE9EAED7A39016724B129E8C2E98B03D49D550D516B` (omitting `ED`), while the manifest, in-place preservation and final verify carried `77A2011087C2FB1D642DE9EAED7A39016724B129E8C2E98B03D49DED550D516B`; `verify-handoff23.py:29` checked the same wrong literal, so `candidate_hashes=True` did not bind the handoff to the actual file.
- **Root cause:** manual transcription of a long digest into the brief and a hard-coded expected literal in the verifier instead of computing from the frozen file.
- **Effect:** confirmed process/transcription error (medium, low impact) at CHECK r1; no product/evidence corruption beyond the transcription; r1 handoff, brief and old verifier/log preserved unchanged; host rebind and corrected r2 handoff/verifier applied; status entries corrected.
- **Evidence:** `rv1/N23-S-461-AOT-INSERT-METADATA/check-report-N23-r1.md` finding 4; `rv1/N23-S-461-AOT-INSERT-METADATA/host-freeze-rebind-N23-r1.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/erratum-handoff-N23-r1-hash.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/verify-handoff23-r2.py`; `rv1/N23-S-461-AOT-INSERT-METADATA/act-retrospective-N23-r1.md` (lesson 3).
- **Prevention:** compute hashes from the actual frozen files in verifiers; compare handoff literals against computed values; correct via separate errata preserving originals; host-verify candidate hashes before delivery.

## `N23-perf-handoff-duration` (BDN total vs command wall)

- **Symptom:** `perf-analyst-handoff-N23-r1.md:6` reported 90.34 s as both BDN global total and command wall; primary `perf-acceptance-supervised.log:1290–1293` records BDN global total 84.54 s and command wall 90.34 s.
- **Root cause:** supervisor footer wall time was copied onto both duration fields without reading the BDN summary line.
- **Effect:** confirmed low process/transcription error at CHECK r2; benchmark output/gate unchanged (12/12, exit 0, wall 90.34 s, ratio 1.19); corrected handoff r2 and erratum preserve original.
- **Evidence:** `rv1/N23-S-461-AOT-INSERT-METADATA/perf-analyst-handoff-N23-r1.md:6`; `rv1/N23-S-461-AOT-INSERT-METADATA/perf-acceptance-supervised.log:1290–1293`; `rv1/N23-S-461-AOT-INSERT-METADATA/erratum-perf-handoff-N23-r1-duration.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/perf-analyst-handoff-N23-r2.md`.
- **Prevention:** take each timing value from its signed primary field (BDN summary vs supervisor wall footer); do not infer or duplicate duration labels; issue errata for corrected numbers.

## `N23-aot-pid-reporting` (PID claim overgeneralized)

- **Symptom:** `trim-warning-impact-N23-r1.md:29` generalized `host=backend PID` to the new AOT preservation executions; primary logs show only the canonical INSERT runs print both host and backend PID, UPDATE/DELETE/SELECT AOT logs print only `HOST_PID`, and the SQLite ADO smoke has no PostgreSQL backend PID.
- **Root cause:** a header copied from the canonical INSERT probe was applied as a narrative claim to all AOT logs without checking each log's fields.
- **Effect:** confirmed low process wording error at CHECK r2; runtime results and profiles unchanged; clarification added preserving original note.
- **Evidence:** `rv1/N23-S-461-AOT-INSERT-METADATA/trim-warning-impact-N23-r1.md:29`; `rv1/N23-S-461-AOT-INSERT-METADATA/gather1/aot-{update,delete,select,sqlite-ado}-run-supervised.log` PIDs; `rv1/N23-S-461-AOT-INSERT-METADATA/clarification-pid-reporting-N23-r1.md`.
- **Prevention:** state only PID/equality fields actually present in each primary log; never propagate an observed equality to runs that did not record both values.

## `N23-perf-case-label` (benchmark class name)

- **Symptom:** `perf-analyst-handoff-N23-r2.md:17` named the async case `SqliteBenchmarkAny.Nextorm_Cached_ToListAsync`; primary `perf-acceptance-supervised.log:1247–1250` names it `SqliteBenchmarkWhere.Nextorm_Cached_ToListAsync` (Mean 1.498 ms, StdErr 0.009 ms, N=3, StdDev 0.015 ms); the value 1.498 ms is unchanged.
- **Root cause:** class name inferred from another table instead of copying the qualified name from the primary log.
- **Effect:** confirmed low process finding at CHECK r3; no benchmark restart needed; erratum added and any future/resumed delivery must use the correct qualified name.
- **Evidence:** `rv1/N23-S-461-AOT-INSERT-METADATA/perf-analyst-handoff-N23-r2.md:17`; `rv1/N23-S-461-AOT-INSERT-METADATA/perf-acceptance-supervised.log:1247–1250`; `rv1/N23-S-461-AOT-INSERT-METADATA/erratum-perf-case-label-N23-r2.md`; `rv1/N23-S-461-AOT-INSERT-METADATA/check-report-N23-r3.md`.
- **Prevention:** copy qualified benchmark names and values verbatim from the primary log; preserve handoff original and correct via erratum; carry the corrected name into any resumed delivery.

## N23 note — missing primary host step-limit event record

- **Symptom/context:** per dispatcher report, the executor of step S-461-AOT-INSERT-METADATA was interrupted by a host step limit during DO; the transmitted phase records contain no separate primary timestamped log with the exact host event text/time. Saved records show subsequent recovery (benchmark artifacts restored, freeze in the same checkout, evidence preserved), but do not establish the interruption moment or its impact on the separate process.
- **Handling:** the missing primary event record is recorded as an evidence gap only; recovery evidence was preserved and no product failure or delivery claim was inferred from it.
- **Evidence:** campaign status progress log/checkpoint; `rv1/N23-S-461-AOT-INSERT-METADATA/perf-supervision-receipt-N23.log`; `rv1/N23-S-461-AOT-INSERT-METADATA/freeze-verify-N23-r5.txt`; `rv1/N23-S-461-AOT-INSERT-METADATA/act-retrospective-N23-r1.md` ("Восстановление и фиксация").
- **Prevention:** when a host-level interruption is known, persist the exact host event text/time as a separate primary record when available; distinguish missing primary event records from product/process failures; after recovery verify candidate, benchmark artifacts and protected paths in place.

## `N24-preservation-report` (preservation log counts and exit codes)

- **Symptom:** r1 N24 CHECK handoff/status wording said all preservation Git commands exited `0` and reported `changed_paths=0` for `docs`; primary `preservation-binding-N24-r1.log:40–44` records `git diff --quiet 7deaf0d5… -- docs` exiting `1` (correctly indicating the single protected bookkeeping-spec change) and the `changed_paths=0` came from quiet-command stdout while the path was listed.
- **Root cause:** `capture-preservation-N24.py:61–67` derived the changed-path count from a `--quiet` command's stdout rather than from the name list, and the summary generalized exit codes instead of reporting per command.
- **Effect:** confirmed Low non-blocking process reporting defect (F3) at CHECK r1; no product or preservation impact: the primary path listing plus protected spec SHA-256 `389FD1445D787AE1B06800FEC1E6EFA00C3E66F89B9723D6EB66273E442C6340` supported K24.2; r1 logs preserved unchanged; reporting corrected in gather/r2 documentation; protected spec edit not altered.
- **Evidence:** `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/preservation-binding-N24-r1.log:40–44`; `capture-preservation-N24.py:61–67`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r1.md` F3; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r2.md` F3; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/act-retrospective-N24-r1.md` (What did not work).
- **Prevention:** derive counts from primary name lists rather than quiet-command stdout; record and interpret each command's exit code (including expected nonzero for the protected bookkeeping edit); never write a blanket "all commands exit 0" claim.

## `N24-preparation-log-attribution` (defective verifier log attribution)

- **Symptom:** status attributed missing `## Cycle brief` / `mode: candidate` markers to `handoff-verify-N24-r1-defective-check.log`; the preserved log instead records `step_identity=False` with `mode_candidate=True` and `brief_present=True` (`handoff-verify-N24-r1-defective-check.log:6–10`), and whether an earlier draft omitted those markers remains unknown.
- **Root cause:** draft-stage corrections were not persisted as separate logs; the status attribution was written from the sequence of edits rather than from the saved log fields.
- **Effect:** confirmed Low non-blocking process attribution defect (F4) at CHECK r1/r2; final r1/r2 verifiers record all three checks true; original log preserved unchanged; exact observed fields recorded in r2 brief/status; no product effect.
- **Evidence:** `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/handoff-verify-N24-r1-defective-check.log:6–10`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r1.md` F4; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r2.md`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/act-retrospective-N24-r1.md` (What did not work).
- **Prevention:** describe saved verifier failures by their recorded fields; persist each intermediate verifier log or state explicitly when an earlier draft is not evidenced; do not rewrite original logs.

## `N24-n7-size-baseline-report` (current sizes used as historical baseline)

- **Symptom:** `gather1/n7-compare-N24.py:29–34` set `expected_bytes` for `manifest.md` and `diffstat-vs-head.txt` from the current files instead of independent historical byte-count references; the log's claim of independent pre-N24 hash/bytes references for every file was too broad. Historical SHA-256 references existed in N8 `probe-evidence-index.md:37` and all 10 matched; byte counts were historically tabulated only for the patch and seven working-tree copies.
- **Root cause:** the script filled `expected_bytes` from current file sizes where the historical reference provided only a hash.
- **Effect:** confirmed Low non-blocking process reporting defect at CHECK r2 (F2 recheck); the 10/10 historical SHA-256 matches remain sufficient for the preservation conclusion; no re-gather needed; original comparison log/script preserved unchanged; reporting note added.
- **Evidence:** `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/n7-compare-N24.py:29–34`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/n7-preservation-binding-N24-r1.log`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r2.md` F2 additional finding; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/act-retrospective-N24-r1.md` (Transferable lessons 3).
- **Prevention:** distinguish historical baseline fields from current observations; use only historically recorded references and name unavailable baselines; where byte baselines do not exist, rely on the recorded hash matches and state that limit.

## `N24-probe-evidence-binding` (binding scratch inputs and protected snapshot content)

- **Symptom/context:** the first N24 probe saved `probe-src/Program.cs` and its csproj plus a build log of a scratch copy, but the preserved evidence lacked a build-time receipt binding the scratch source/project to the actual compiled inputs and executed output (CHECK r1 F1, High unverified). The initial N7 preservation check likewise established existence and a count of 10 files, not byte preservation (CHECK r1 F2, Medium unverified).
- **Root cause:** `n24_normalize.py:13–33` hashed the preserved source files after copying to scratch rather than hashing the actual scratch build inputs at build time; the preservation capture counted N7 directory entries only.
- **Effect:** evidence-only gather round 1/2 consumed no attempt (counters unchanged `N=24 r=1 n=1/3`): fresh bounded rebuild + live probe with build-time hashing (`gather1/build-input-hashes-N24-r1.txt`: scratch inputs equal preserved `574E3B61…424213A` / `54F78641…F7165C3`; build exit 0; `gather1/built-output-hashes-N24-r1.txt`: exe `B2A1882D658FE1B57C1B76D418E85BB9D11149BFF08E563889CEA84D7C625661`, dll `BB00911EFF36EB928D362051CCF47231CB5BFEB7A440E5BE18AC6D0BA80BDF78`; `gather1/bound-probe-run.log` PID `36860`, 23/23 PASS; output hashes unchanged before/after run); N7 in-place comparison `gather1/n7-preservation-binding-N24-r1.log` 10/10 historical SHA-256 matches against N8 `manifest.md:7–18` and `probe-evidence-index.md:37`, 0 mismatched/missing. Original r1 run/logs retained unchanged; CHECK r2 accepted.
- **Evidence:** `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r1.md` F1/F2; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r2.md` F1/F2; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/probe-executed-input-binding-N24-r1.md`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/bound-probe-run.log`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/n7-preservation-binding-N24-r1.log`; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/act-retrospective-N24-r1.md` (Transferable lessons 2).
- **Prevention:** when a probe is built from a scratch copy, hash the actual build inputs after copy and before build, hash built outputs, identify the executed output and confirm its hash unchanged around the run; for explicitly protected snapshots compare against recorded historical content references rather than inferring preservation from a file count; keep the binding targeted to the evidence dependency, not a blanket hashing gate.

## N24 note — driver ticket assessment (sync-only `Engine.Open`)

- **Context:** CHECK r1 flagged the documented sync-only `Engine.Open` (no `OpenAsync` in PgInline `0.1.10`) to the driver for assessment under the user's PgInline ticket instruction; `ReleaseAsync` was reflection-only and not exercised.
- **Assessment:** sync-only `Engine.Open` is a documented absence/API-shape boundary, and an untested mode or documented absence is not itself a defect; no new concrete PgInline defect/gap blocking K24.1–K24.2 was established. NO ticket was created or commented in `AlexeyShirshov/pginline`; PgInline `#80` remains CLOSED and was not duplicated or reopened; no `gh` action was taken. The boundary is retained for future requirements.
- **Evidence:** `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r1.md` ticket flag; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/check-report-N24-r2.md` limits; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/api-run.log` signatures; `rv1/N24-K-461-TX-ASYNC-SAVEPOINT/gather1/probe-executed-input-binding-N24-r1.md`; step defect history ticket assessment.
- **Prevention:** record documented absences as boundaries and assess ticket-worthiness against the mandatory scenario; never create duplicate tickets or reopen closed upstream issues.
## `N25-prohibited-basis-worktree` (prohibited linked worktree for baseline verification)

- **Stable key:** `N25-prohibited-basis-worktree` (confirmed high severity process/scope defect; historical record retained unchanged, continuation disposition recorded below).
- **Symptom:** during the original N25 DO (`sig25.py`), a separate detached Git worktree `basis-wt` was created under the evidence directory, `src/nextorm.postgres` was built inside it (outputs written there), and it was then removed; the pinned N25 PLAN hard constraint prohibited writes in other worktrees ("Без записи в ... другие worktree"). Removal does not make the historical prohibition satisfied; no pre-existing foreign worktree was modified and no product defect is inferred.
- **Root cause:** the executor chose a linked detached worktree as a convenience to build the pinned baseline commit for a decoded API set comparison, overlooking that the PLAN constraint covered creation/building in another Git worktree regardless of location; the prohibition was not enforced by a guard in the sig-comparison tooling.
- **Effect on attempts/cycles:** confirmed by CHECK r1 as a confirmed high process/scope finding (PLAN other-worktrees hard constraint `unmet`); no product attempt consumed (counters unchanged `N=25 r=1 n=1/3`, no PLAN revision, no STOP declared solely from the finding); one evidence gather round 1/2 was used to exclude/replace the affected proof and close the two evidence gaps; dependent signature evidence (`sig-compare-N25-r1.log`, `sigs-basis-net*.log`, basis-wt build claims) was EXCLUDED from acceptance evidence and replaced with permitted read-only proof (`gather1/api-compat-replacement-N25-r1.log`); incident logs preserved unchanged.
- **Evidence:** `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/basis-worktree-add.log` (SHA-256 `7D3C8E82CEE708EC9A5885D61595D4B2A06E6825BA43260E752331351A9DAE6C`); `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/build-basis-postgres.log` (SHA-256 `47B4C72FFD065893FBAE50669FDEFD0D00AA939862A8F412C37A91F13E1893DF`); `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/basis-worktree-remove.log` (SHA-256 `CDD1E51AF284F028F6A33BBCD2EC23709FD5B567262115B333C7D80EE605054E`); `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/check-report-N25-r1.md` (SHA-256 `5CAEA07FF7BA59F3A8F5380993FE01F702E6DE095D250263FF0DF1187BC7F3A7`) finding `N25-prohibited-basis-worktree`; `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/gather1/exclusion-and-basis-worktree-record-N25.md`; `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/owner-disposition-N25-r1.md`.
- **Prevention:** prohibit Git linked-worktree creation for baseline verification under this PLAN constraint; use permitted read-only/diff evidence (git diff/show, baseline API text records, main-tree candidate decode, existing accepted baseline evidence) instead of creating another worktree; add an explicit preflight guard/deny rule for worktree creation into baseline-comparison tooling; preserve incident logs unchanged and exclude dependent evidence pending disposition.
- **Continuation disposition:** campaign owner, 2026-12-17, disposition verbatim «продолжай с кандидатом, нарушение фиксируй»; binding scope (verbatim): "This authorizes continuing with this candidate only; it does not retroactively authorize the breach, permit any new worktrees, or reinstate excluded basis-wt evidence." Authority: campaign owner via driver. The confirmed violation remains recorded as a process defect (not authorized, not waived, not cured); excluded basis-wt evidence remains excluded; no new worktrees were created for the disposition or gather evidence. Record: `rv1/N25-S-461-TX-ASYNC-SAVEPOINT/owner-disposition-N25-r1.md`.
