# #561 — PDCA process defects

Internal spec. One entry per stable key. Campaign status `#### Defect history`
carries the key and a link to this file; the analysis lives here.

## D561-live-secret-argv

- **Observed:** Step 2, N=2/r=1/n=1 (CHECK incoming round, `not accepted` process finding, confirmed).
- **Symptom:** The DO live-lane driver (`s02-live-driver.py`) passed secret-bearing values in
  subprocess arguments: the generated database password in `wslc run -e KEY=value` argv and the
  full connection string to the streamed runner as `--env KEY=value` argv. Test logs stayed clean
  (the runner records env keys only), but `plan-r1.md` («Секреты не помещаются в argv или журналы;
  записывается только set/not set») forbids secrets in argv regardless of log hygiene.
- **Root cause:** The driver reused the convenient `--env K=V` runner form and docker-style `-e K=V`
  container form inherited from earlier streamed-runner usage, without treating argv as a recorded
  channel (process lists, wrapper logs, crash dumps). Log-side scrubbing was mistaken for
  argv-side compliance.
- **Effect on attempts/cycles:** No Step 2 evidence value changed (live results unaffected); CHECK
  classified S2-L-live receipts as not policy-compliant round 1, requiring a bounded re-gather
  (`S2-L-live-receipts` round 1/2) under corrective n=2/3. No attempt consumed by evidence work.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s02-n1/check-incoming-report-s02-rg1.md`
  (process finding `D561-live-secret-argv`); offending driver lines
  `.pdca/issue-561-joininto/rv1/attempts/s02-n1/s02-live-driver.py` (original n=1 version);
  rule source `.pdca/issue-561-joininto/rv1/plan-r1.md` §Рецепт измерения п.4.
- **Prevention:** Secrets reach child processes only via environment inheritance or env files
  (deleted after use, never echoed): container creation uses name-only `-e KEY` with the value in
  the driver process environment (or `--env-file` where supported); test runs inherit the variable
  through the runner process environment with no `--env` secret argv; receipts record only
  `set/not set`. Any new driver must grep its own argv construction for secret values before first
  live run. Applied in the Step 2 rg1 live re-gather (`s02-live-driver.py` corrective revision).

### Second observation (Step 2 rg1, round 2/2)

- **Symptom:** The rg1-corrected SQL Server readiness probe still expanded
  `$MSSQL_SA_PASSWORD` as the value of `sqlcmd -P` inside the container, so the secret landed in
  the in-container child's argv even though the outer `wslc` argv was clean (CHECK recheck finding).
- **Root cause:** The first correction removed secrets from the host-side argv chain but missed the
  last hop: a shell expansion feeding a password CLI flag inside the container.
- **Effect:** SQL Server rg1 live receipt (`s02-live-rg1-sqlserver-joininto.log`) results stand
  (no log disclosure), but the argv chain was not policy-compliant end to end; bounded recheck
  action `S2-L-live-receipts` round 2/2 required.
- **Fix:** Readiness uses `SQLCMDPASSWORD="$MSSQL_SA_PASSWORD" sqlcmd …` with no `-P` anywhere in
  the chain (secret only via container environment; receipts record `set`/`not set`). Demonstrated
  by a bounded readiness probe (`s02-ss-ready-probe.py` →
  `s02-live-rg1-sqlserver-ready-probe.log`, container removed after probe); driver
  `probe_argv` updated accordingly. Prevention refined: audit every hop of the argv chain,
  including in-container children — a value expansion into a CLI flag counts as secret-in-argv
  even when the expanded text never appears in a log.

## D561-check-report-truncation

- **Observed:** Step 3, N=3/r=1/n=1/3, incoming CHECK recheck round 2 (request forwarded by DRIVER; confirmed non-product process finding in the accepted Step 3 verdict).
- **Symptom:** The handoff called `.pdca/issue-561-joininto/rv1/attempts/s03-n1/check-incoming-report-s03-rg1-round2.md` (sha256 `47A5A35793798DBD61EF91A2F828D476A7EF48F28D50236BD5372B94CA57B446`) a verbatim pinned report, but that file contains six lines with `...`: it is a truncated fragment of the preceding CHECK recheck report, not the complete original.
- **Root cause:** The DRIVER abbreviated the forwarded round-1 recheck report (some table rows/paragraphs replaced by `...`) before the executor pinned it as if verbatim. Truncation cause/ownership within the forward path is recorded from the accepted verdict as driver abbreviation of a forwarded report; no evidence of tool corruption or executor edit.
- **Effect on attempts/cycles:** No product verdict or attempt/counter changed: the complete report was available in the dialogue and was used for the recheck; the fragment did not affect the accepted Step 3 verdict. Effect is a false verbatim-fidelity claim for one pinned fragment; digest `47A5A357…` identifies the truncated fragment, not the original report.
- **Correction:** Complete round-1 recheck preserved append-only as `.pdca/issue-561-joininto/rv1/attempts/s03-n1/check-incoming-report-s03-rg1-round2-complete.md` (sha256 `FEC79286284EE4BACEE8445B50BC04742A00468F31E8DDE3CECD225F50A366FA`); truncated fragment left unchanged; accepted Step 3 verdict pinned at `.pdca/issue-561-joininto/rv1/attempts/s03-n1/check-s03-accepted.md` (sha256 `031BDD2E192B2C8A3D52E4E88812320E75F3F3AA5F3D684EECBA1532CF81092B`). No history rewritten or backfilled.
- **Prevention:** Forward CHECK reports complete (no abbreviation, no `...` substitution) and verify the source digest against the received bytes before pinning any file as verbatim; record the digest of the actual pinned artefact and keep append-only replacements as new files with their own digest when a fragment is discovered. Driver should preserve the complete report and verify `47A5A357…` only as the fragment digest, not as the original report digest.
## D561-parity-multiscenario-warmup

- **Observed:** Step 4, N=4/r=1/n=1/3, incoming CHECK recheck (evidence-only round 1/2; confirmed non-product process finding). The supplied recheck report was delivered as exact excerpts only and preserved as `check-incoming-report-s04-rg2-excerpts.md` (sha256 `A7AFB0CF9B9D32063CE77E30CCF56613C265B3D6C020F262D57D475226D0FDFB`); the complete report was not in this dispatch.
- **Symptom:** The rg1 observation probe (`s04-rg1-probe-src/Program.cs`, lines 24-25 and 317-320) unconditionally executed `RunInMemoryManyToManyPlain()` as a JIT warm-up before the selected multi-declaration scenario when call-site mode was enabled. The debug log recorded the two `BuildLinkCondition` fallback hits and the outcome after arming, but the process had already executed the plain scenario; `DataContextCache.Clear()` does not make it a one-scenario process. Summaries/receipts described the JIT observation as one-scenario-per-process, and S4-L-tail-callsite-parity's plain scenario did not expose the extra-scenario issue because the warm-up scenario equaled the selected one.
- **Root cause (as evidenced):** The shared call-site preparation helper used a real query execution to force JIT compilation of the changed generic methods before scanning code addresses, and was reused by the multi-declaration scenario without gating warm-up on the selected scenario. Why the reports missed this was not established (CHECK: unverified).
- **Effect on attempts/cycles:** No product defect or wrong result was established; the discriminating predicate-outcome data and Native evidence remained valid. CHECK left `S4-L-multidecl-discriminating` open after round 1/2 and routed evidence-only round 2/2 (cold process, selected scenario only); no attempt/counter was consumed.
- **Evidence:** `attempts/s04-n1/check-incoming-report-s04-rg2-excerpts.md`; `attempts/s04-n1/s04-rg1-probe-src/Program.cs`; `attempts/s04-n1/s04-rg1-callsite-jit-inmem-m2m-two-decls-discriminating-debug.log`; round-2 fix probe `attempts/s04-n1/s04-rg2-probe-src/Program.cs` (PrepareMethod-only address resolution, no scenario execution before arming); `attempts/s04-n1/s04-rg2-callsite-jit-inmem-m2m-two-decls-discriminating-cold2-debug.log` (`scenario_executed_before_arm=False`, only selected scenario markers).
- **Prevention:** A one-scenario-per-process claim requires the selected scenario to be the only scenario path executed from process start; resolve/compile method addresses without executing another scenario (e.g. `RuntimeHelpers.PrepareMethod`/reflection scanning), or observe from a cold start without a scenario warm-up. Cross-check probe source control flow and logs for other scenario markers before recording the claim; preserve failed probe logs and record new artifact identities when the probe changes.

## D561-m2m-bench-receipt-accuracy

- **Observed:** Step 4, N=4/r=1/n=1/3, incoming CHECK recheck (evidence-only round 1/2; confirmed non-product process finding).
- **Symptom:** Two receipt statements in the S4-P round were inaccurate: (1) the benchmark summary/DO report used "scenario-per-process" wording while the workload source (`attempts/s04-n1/s04-rg1-bench-src/Program.cs`, lines 9-10) runs `m2m-plain` and `m2m-two-decls` sequentially in one process per arm (candidate/reference run logs show both scenarios in each process); (2) `attempts/s04-n1/s04-rg1-do-report.md` labelled the distinct hashes `177B475E...` / `3A569AFF...` as "core dll", but they are hashes of the probe assembly `s04bench.dll` (`s04-rg1-m2m-bench.py` records `probe_dll_sha256` for `work/out/s04bench.dll`), not `nextorm.core.dll`. Feed binding actually rests on staged source mappings, isolated package directories and recorded feed sha256 identities.
- **Root cause (as evidenced):** Receipt/report wording was written from a generic prior-step template without verifying the actual artifact filenames hashed and the actual scenario execution layout in the workload source/logs. Why the reports missed these discrepancies was not established (CHECK: unverified).
- **Effect on attempts/cycles:** No measurement result or product verdict changed: CHECK closed S4-P at round 1/2 (scenario separation was not an S4-P requirement; feed binding established by the staged source mappings, isolated package dirs and feed identities). Effect is limited to two inaccurate receipt labels; no attempt/counter consumed.
- **Evidence:** `attempts/s04-n1/check-incoming-report-s04-rg2-excerpts.md`; `attempts/s04-n1/s04-rg1-bench-src/Program.cs`; `attempts/s04-n1/s04-rg1-bench-{candidate,reference}-run.log`; `attempts/s04-n1/s04-rg1-m2m-bench.py` (`probe_dll_sha256` for `s04bench.dll`); `attempts/s04-n1/s04-rg1-m2m-bench-summary.{md,json}`; `attempts/s04-n1/s04-rg1-do-report.md`.
- **Prevention:** Before recording receipts, verify every label against the script/source and log: state the actual process/scenario layout from the workload and logs (e.g. "one process per arm, both scenarios sequential"), hash and name the actual files (label probe assembly vs `nextorm.core.dll` or package identity explicitly), and tie feed/package binding only to recorded feed/package/staged-source identities. Do not carry prior-step wording forward unverified.

