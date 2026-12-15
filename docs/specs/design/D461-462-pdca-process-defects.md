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
