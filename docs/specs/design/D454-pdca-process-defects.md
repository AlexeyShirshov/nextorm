# D454 — PDCA process defects (issue #454 campaign)

Internal defect register for process defects found by PDCA cycles in this
campaign (repo AGENTS.md: process defects get their own spec under
`docs/specs/design/`; the campaign status `#### Defect history` carries the
key and a link here). Product defects do not belong in this file.

## `s02-commit-order` — candidate commit before CHECK vs auto-commit only after acceptance

- **Symptom:** two preserved contract texts prescribe incompatible commit
  order for the same step candidate. The campaign-level plan text
  (`.pdca/issue-454-aot-warnings/rv1/plan-r1.md:46`) requires a Git commit
  **before** CHECK so the candidate is identifiable, while the step plan
  (`.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md:17,33`) allows
  auto-commit **only of the accepted increment**. The S02 DO followed the
  plan-level text and committed commit `2ac4b606…` before CHECK; CHECK then
  had to return `CHECK → PLAN` for the contract contradiction (status
  `.pdca/status/issue-454-aot-warnings-1.md:276,310–311` record the early
  commit and the transition).
- **Root cause:** "candidate must be immutable and uniquely identifiable
  before CHECK" was turned into "candidate must be committed before CHECK".
  Identifiability does not require a commit (a frozen tree/diff identity is
  sufficient), and PLAN texts at two levels (campaign plan vs step plan)
  were not reconciled before DO dispatch.
- **Effect on the step/attempts:** the S02 candidate was committed under
  r1's order, then CHECK (`not accepted`, r1) blocked on the contradiction;
  PLAN issued a substantive revision r1 → r2
  (`.pdca/issue-454-aot-warnings/rv1/plan-r2-s02-commit-order.md`), the
  attempt counter reset per revision rules (N=2 · S02 · r=2 · n=1/3), and
  the step needed a consolidated evidence re-gather round instead of a
  direct verdict. No product behavior was affected; the cost is process
  churn and a retained-but-not-accepted candidate commit.
- **Evidence pointers:** `.pdca/issue-454-aot-warnings/rv1/plan-r1.md:46`
  (pre-CHECK commit requirement) vs
  `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md:17,33` (auto-commit only
  accepted increment; a verified limitation does not authorize committing a
  rejected candidate); CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s02-r1-not-accepted.md`
  (finding `s02-commit-order`); campaign status
  `.pdca/status/issue-454-aot-warnings-1.md:276,310–311`.
- **Prevention measure:** one campaign-wide rule — **acceptance before
  auto-commit**. Before CHECK the candidate is frozen and identified by a
  tree/diff identity, not by a commit; auto-commit happens only after a
  positive independent CHECK and credit, only in the authorized worktree/
  branch, and only for accepted paths (ACT status updates are committed
  after they are made). `not accepted` authorizes no commit of the result
  or of the status-as-accepted. When a campaign plan and a step plan both
  touch commit order, PLAN must reconcile them into this single rule before
  dispatch. Frozen r1 records and skills are not edited retroactively.

## `s03-evidence-packaging` — candidate diff copied into `.pdca/**` evidence

- **Symptom:** the S03 DO result in the campaign status recorded the
  candidate's product diff as a saved artefact under the evidence root
  (`.pdca/issue-454-aot-warnings/rv1/s03-candidate-src-tests.diff`, sha256
  `93ae4f01…`). The base handoff contract (`pdca/references/handoff.md:45–48`)
  states that evidence must persist primary logs/results, not copies or diffs
  of changed files; CHECK (`check-s03-r1-not-accepted.md`, finding
  `s03-evidence-packaging`) did not read the saved diff and judged the
  candidate from its identifier (HEAD + diff sha256) and primary logs, which
  were sufficient to identify and verify the frozen candidate.
- **Root cause:** "freeze the candidate identity" was implemented as "save
  the diff bytes as an evidence file" instead of recording the identity
  (hash + primary logs) in the status/packet. The diff file is redundant
  with `git diff` on the preserved tree and invites CHECK to treat a
  `.pdca/**` copy as evidence, contrary to the evidence contract.
- **Effect on the step/attempts:** non-blocking process defect, `confirmed`
  by CHECK r1. No product attempt was opened for it and the measurement was
  not repeated; it is recorded here and in the status defect history, and
  closed by this record. The candidate identity remains the recorded sha256
  plus the primary logs (recovery independently re-verified the live
  `git diff` hash matches).
- **Evidence pointers:** status S03 `#### DO result` / `#### Changed files`
  (candidate diff entry, sha256 `93ae4f01d834618463427898f7c7409fd7b05c57b74a8674673ffbe33c63aa47`);
  CHECK report `.pdca/issue-454-aot-warnings/rv1/check-s03-r1-not-accepted.md`
  (finding `s03-evidence-packaging`); contract
  `pdca/references/handoff.md:45–48`.
- **Prevention measure:** frozen-candidate identity is recorded as
  **identifier + hash + primary evidence pointers** (status and CHECK
  packet), never as a saved copy/diff of product files under `.pdca/**`.
  If a diff is needed for review it stays scratch outside the evidence
  root or is regenerated from the preserved tree; CHECK binds to the hash
  and primary logs.

## `s03-run-log-overwrite` — first-attempt probe logs overwritten by the corrected rerun

- **Symptom:** in S03 re-gather round 1 the first MariaDB/native probe
  attempt restored upstream `nextorm 1.1.7` packages from the global NuGet
  cache (the harness had not set an isolated `NUGET_PACKAGES`), crashed in
  NativeAOT inside the old reflective code, and the corrected reruns
  (isolated candidate feed) were written to the **same log paths**
  (`s03-r1-probe-publish-native.log`, `s03-r1-probe-jit-mariadb.log`,
  `s03-r1-probe-native-mariadb.log`, `s03-r1-probe-native-sqlite.log`),
  overwriting the first-attempt logs. CHECK r2 confirmed this as finding
  `s03-run-log-overwrite` (handoff:881 / status record of the overwrite);
  the first-attempt primary logs are **lost** — no surviving receipt of the
  original failed runs exists in the evidence root.
- **Root cause:** per-run logs were named by probe/provider only, with no
  attempt distinction, and the harness opens logs with truncation; a
  corrected rerun therefore destroyed the evidence of the invalidated run
  instead of archiving it beside the replacement. Run-condition facts
  (memory cap, timeout) also lived only in console output, not in the
  persisted logs.
- **Effect on the step/attempts:** non-blocking process defect, `confirmed`
  by CHECK r2. The lost first-attempt run is **not** regression evidence
  and **not** a red control (it measured upstream packages, not the
  candidate); the cost was one bounded re-gather round 2 repeating only
  the two affected probes with recorded limits and hashed package
  provenance, instead of recovering receipts. No warning measurement,
  build or other provider was repeated; no product attempt was opened.
- **Evidence pointers:** CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s03-r2-not-accepted.md`
  (finding `s03-run-log-overwrite`); round-1 packet
  `.pdca/issue-454-aot-warnings/rv1/check-handoff-s03-r2.md` (records the
  discarded first restore and the overwrite); round-2 immutable logs
  `s03-r2-probe-*.log` + `s03-r2-run-receipts.log` +
  `s03-r2-package-receipt.log` (superseding runs on the unchanged
  candidate).
- **Prevention measure:** **immutable per-run logs** — every run gets its
  own new log path (round/attempt-labelled, e.g. `s03-r2-probe-*.log`);
  a corrected rerun never overwrites an earlier log, and run conditions
  (memory cap, wall-clock timeout, env keys, package source/hashes) are
  written into the persisted log/receipt at run time, not left in console
  output.

## `s04-buffered-probe-logs` - probe output buffered in memory, log written only after process exit

- **Symptom:** in S04 round 1 the JIT control, the Native AOT publish and
  the published-exe execution were run through
  `subprocess.run(..., capture_output=True)` (`s04-run.py:63-74` in the
  round-1 driver): stdout/stderr were collected in memory and written to
  the evidence log only after each process finished, instead of being
  streamed live. The persisted r2 logs contain the full output and the
  recorded caps/timeouts, but the run violated the coder handoff streaming
  requirement (stream output to immutable per-run logs, redact secrets).
  CHECK r1 confirmed this as finding `s04-buffered-probe-logs` (confirmed,
  blocking, S04-01/S04-02); the JIT/native divergence itself was confirmed
  by CHECK, but S04-01/S04-02 stayed `unverified` solely for the logging
  violation.
- **Root cause:** the evidence driver reused a buffered
  `capture_output=True` pattern (convenient for redaction after the fact)
  instead of piping subprocess output line-by-line to the log file with
  redaction at write time. Recording the memory cap and timeout in the
  log header did not cure the streaming violation.
- **Effect on the step/attempts:** non-blocking for the product (no
  product/test change in S04; the defect is evidence collection only and
  is **not** a product regression), blocking for acceptance:
  S04-01/S04-02 `unverified`, one bounded re-gather round 1/2
  (`s04-multirange-int-streamed-pair`) repeating only the JIT/publish/
  native pair with streamed redacted logs on the same frozen
  product/probe. No canonical warning measurement, normal build or
  unrelated test was repeated; counters unchanged N=4/S04/r=1/n=1/3; no
  commit before acceptance (r2).
- **Evidence pointers:** CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s04-r1-not-accepted.md`
  (finding `s04-buffered-probe-logs`, route CHECK -> DO); round-1 driver
  `s04-run.py:63-74,102-124`; preserved buffered logs
  `s04-probe-jit-postgres-r2.log`, `s04-probe-publish-native-r2.log`,
  `s04-probe-native-postgres-r2.log` (kept unchanged); streamed re-gather
  logs `s04-probe-*-r3-streamed.log` (superseding evidence, same frozen
  product `9fb2362a`/HEAD `ae119ed5` and probe).
- **Prevention measure:** **stream, do not buffer** - pipe subprocess
  stdout/stderr live (line-by-line) to a new immutable per-run log with
  secret redaction applied at write time; `capture_output=True` (or
  equivalent collect-then-write) is not acceptable evidence of a streamed
  run even when the final log content is complete. Keep the original
  buffered logs preserved and mark them superseded, never as regression
  evidence. **Resolution:** fixed and verified at CHECK r2 (S04 round-1
  re-gather streamed logs `s04-probe-*-r3-streamed.log` confirmed
  line-by-line streaming; the key stays registered as the prevention
  record).

## `s04-probe-wall-clock-limit` - deadline checked only after output arrives; untimed wait, no independent watchdog

- **Symptom:** in S04 re-gather round 1 the streamed evidence runner
  (`s04-run-streamed.py:87-100`) iterated `for line in proc.stdout` and
  checked the wall-clock deadline only **after** a line arrived, then
  called `proc.wait()` with no timeout. A process that hangs silently
  (emits no output) would block the read forever and never be stopped.
  The logs recorded `timeout_s=600/300`, `timed_out=False` and the
  `DOTNET_GCHeapHardLimit` 2 GiB cap, but no independent wall-clock
  watchdog was applied to the completed JIT/native executions, so no
  watchdog receipt exists for them. CHECK r2 confirmed this as finding
  `s04-probe-wall-clock-limit` (confirmed, blocking, S04-01/S04-02);
  buffering itself was confirmed fixed in the same round. No hang
  actually occurred in the affected runs.
- **Root cause:** streaming and timeout enforcement were coupled in one
  loop: the deadline test lived inside the output-reading path, so its
  firing depended on the process producing output, and the final wait
  had no bound at all. A header value (`timeout_s=...`) records intent,
  not enforcement.
- **Effect on the step/attempts:** non-blocking for the product (no
  product/test change in S04; evidence collection only, **not** a
  product regression), blocking for acceptance: S04-01/S04-02
  `unverified`, corrective re-gather round 2/2 repeats **only** the JIT
  control and the published-exe execution on the same frozen
  product/probe (published exe + its streamed publish log reused,
  artifact binding recorded) with an independent watchdog. No canonical
  warning measurement, normal build or unrelated test was repeated;
  counters unchanged N=4/S04/r=1/n=1/3; no commit before acceptance
  (r2).
- **Evidence pointers:** CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s04-r2-not-accepted.md`
  (finding `s04-probe-wall-clock-limit`, route CHECK -> DO round 2/2);
  round-1 streamed driver `s04-run-streamed.py:87-100`; preserved
  streamed logs `s04-probe-jit-postgres-r3-streamed.log`,
  `s04-probe-native-postgres-r3-streamed.log` (kept unchanged);
  watchdog re-gather driver `s04-run-watchdog.py` + logs
  `s04-probe-*-r4-watchdog.log` + `s04-watchdog-selftest.log`
  (superseding evidence, same frozen product `9fb2362a`/HEAD
  `ae119ed5` and probe).
- **Prevention measure:** **independent watchdog that fires on
  silence** - enforce wall-clock limits outside the output path (e.g. a
  reader thread streaming lines while the main thread waits with a
  bounded timeout and kills the process tree on deadline), record the
  watchdog mechanism and its actual firing state per run, and self-test
  the mechanism on a silent sleeper. A deadline checked only after
  received output, an untimed `wait()`, or a recorded header value alone
  is not a wall-clock limit.

## `s05-unit-buffered-diagnostics` — buffered diagnostic script output (S05, CHECK r3)

- **Key:** `s05-unit-buffered-diagnostics`
- **Symptom:** the S05 corrective unit-flake diagnostic script
  (`s05-unit-flake-diag.py:22-33`) captured each test run with
  `subprocess.run(capture_output=True)` and persisted only the last six
  lines per run to `s05-unit-flake-diag.log`. The isolated-rerun series
  therefore had no streamed complete logs, no recorded cap/timeout and
  no independent watchdog, so CHECK r3 confirmed the diagnostics as a
  process defect and refused them as acceptance evidence. The red
  `BeSameAs` result itself (`s05-postgres-tests-rg1.log`, 2046/2047)
  was recorded by a streamed watchdog run and is preserved unchanged;
  it is not acceptance evidence either way.
- **Root cause:** the diagnostic helper reused collect-then-tail
  capturing instead of the watchdog streaming pattern established in
  S04 (`s04-buffered-probe-logs`, `s04-probe-wall-clock-limit` above):
  output was buffered in memory, truncated to a tail, and run
  conditions were not recorded at run time.
- **Effect on attempts/cycles:** evidence-collection only (no product
  effect); the flake diagnostics from that script carry no acceptance
  weight. Corrective evidence round supplies one standard bounded
  full unit run with a proper receipt (`s05-corr-unit-receipt.log`:
  exact argv, cap `0x80000000`, timeout 600s, rc=0, 2047/2047,
  streamed complete log). Counters unchanged N=5/S05/r=1/n=2/3.
- **Evidence pointers:** CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s05-r3-not-accepted.md`
  (finding `s05-unit-buffered-diagnostics` confirmed);
  `s05-unit-flake-diag.py:22-33`; preserved red result
  `s05-postgres-tests-rg1.log`; replacement receipt
  `s05-corr-unit-receipt.log`.
- **Prevention measure:** diagnostic and acceptance runs stream output
  live to immutable per-run logs with recorded cap/timeout/watchdog
  state (never `capture_output`/collect-then-write, never tail-only
  persistence); a buffered diagnostic series is discovery only and is
  never cited as run receipt evidence.

## `s17-warning-selfcompare` - first S17 delta summary self-compared candidate vs candidate (S17, CHECK r1)

- **Key:** `s17-warning-selfcompare`
- **Symptom:** the first S17 v3 reconciliation summary
  (`s17-v3-delta-summary-selfcompare-bug.md`) reported server
  200 vs 200 (removed 0, new 0) and SQLite likewise flat against
  itself, instead of the accepted S16 sets (server 205, SQLite 192).
  The preserved candidate publish logs were correct; only the
  comparison inputs were wrong.
- **Root cause:** adapting the S16 reconcile script by global text
  replacement (`s16-v3-...` -> `s17-v3-...` for candidate outputs)
  also rewrote the `BASELINE_V3` input paths defined at the top of
  the same script, so the baseline key set became the candidate key
  set and the full-key delta degenerated to a self-comparison
  (the S09 self-compare pattern recurring through script adaptation
  rather than a fresh comparator).
- **Effect on attempts/cycles:** evidence-collection only (no
  product effect, no re-publish, counters unchanged
  N=17/S17/r=1/n=1/3). The corrected named-set comparison on the
  preserved raw logs shows the five removed
  `BuildMultirangeConverter` keys (server 205 -> 200, SQLite flat
  192); both summaries are preserved. CHECK r1 confirmed the
  defect as non-blocking and fixed in evidence.
- **Evidence pointers:** preserved buggy summary
  `.pdca/issue-454-aot-warnings/rv1/s17-v3-delta-summary-selfcompare-bug.md:27-40`;
  corrected summary and machine delta
  `.pdca/issue-454-aot-warnings/rv1/s17-v3-delta-summary.md`
  (server baseline 290 total / 205 Nextorm vs candidate 285 / 200)
  and `s17-v3-delta.json`; CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s17-r1-not-accepted.md`
  (finding `s17-warning-selfcompare`, confirmed, non-blocking).
- **Prevention measure:** when adapting a prior step's reconcile or
  measurement script, bind baseline and candidate paths by explicit
  named variables (never one global rename over both), print the
  resolved baseline/candidate source paths and totals in the run
  log header, and sanity-check the first delta line against the
  accepted basis numbers (baseline total must equal the accepted
  set size) before recording any summary. A delta whose baseline
  equals the candidate by construction is a packaging defect, not a
  measurement result; preserved raw logs allow repair without
  re-publication.
