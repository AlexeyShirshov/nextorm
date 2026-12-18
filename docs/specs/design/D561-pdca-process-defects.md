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


## D561-s05-final-child-receipt-accuracy

- **Observed:** Step 5, N=5/r=1/n=1/3, incoming CHECK round 1 (verdict `not accepted`, finding 3, confirmed non-product process/evidence finding).
- **Symptom:** `s05-live-driver.py:174-187` computes `secret_in_final_child_argv` before starting the test and includes a constructed argv list, so the recorded count is not a direct observation of the original final child process of the live test run. The receipt described it as `secret_in_final_child_argv=0` beside a direct-argv claim. `attempts/s03-n1/s03-rg1-final-child-argv-summary.md` covers the same SQL Server readiness shell command (`s05-live-driver.py:98-99`) as an equivalent controlled observation, not OS inspection of this run's original child.
- **Root cause (as evidenced):** The driver derived the secret-in-argv count from the argv lists it intended to pass, before spawning the test child, and the receipt wording did not distinguish that constructed-list check from a direct inspection of the actual final child argv. No secret leak is established; the check itself found 0 hits in the constructed lists and the log password-hit count was 0.
- **Effect on attempts/cycles:** No product verdict or measurement value changed; S5-M/S5-R/S5-C met and S5-L remains open only for the separate JIT changed-path proof gap. Effect is an inaccurate receipt description of the secret-argv check; no attempt/counter consumed.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-rg1.md` finding 3; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-live-driver.py` lines 98-99 and 174-187; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-live-driver-<provider>.log` (`secret_in_final_child_argv=0`, `password_hits_in_log=0`); `.pdca/issue-561-joininto/rv1/attempts/s03-n1/s03-rg1-final-child-argv-summary.md`.
- **Prevention:** State the exact observed object and time of a secret check: a constructed-argv pre-spawn scan is not direct inspection of the final child; label it as a pre-spawn constructed-list check and cite any equivalent controlled observation with its scope. When a claim requires the original final child, observe it directly (for example a host process trace) or record the limitation explicitly; append corrections rather than rewriting prior receipts.

## D561-s05-watchdog-receipt-accuracy

- **Observed:** Step 5, N=5/r=1/n=1/3, incoming CHECK round 1 (verdict `not accepted`, finding 4, confirmed non-product process/evidence finding).
- **Symptom:** The Step 5 handoff/receipt blanket statement that every `dotnet` command ran with an independent 600-second watchdog does not match every primary log: `s05-freeze-coretests-full.log:4` and `s05-freeze-gen-mariadb-joininto.log:4` record 900-second watchdogs. Both runs completed normally. The qualified measurement's separately recorded 600-second per-command regime remains applicable.
- **Root cause (as evidenced):** The summary carried a blanket watchdog value from the qualified-measurement template onto the later frozen test/generation logs that were actually invoked with a 900-second timeout; why the summary mismatch escaped review is unverified.
- **Effect on attempts/cycles:** No measurement result, timeout, exit status or product verdict changed; all affected runs ended rc=0 well inside either watchdog. Effect is an inaccurate blanket receipt description; no attempt/counter consumed.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-rg1.md` finding 4; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-freeze-coretests-full.log` line 4; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-freeze-gen-mariadb-joininto.log` line 4; other primary logs retain their own recorded timeout; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-rg1-receipts-addendum.md`.
- **Prevention:** For each receipt row, record the watchdog/timeout value actually present in that run's primary log header (or say `per primary log`), never a blanket value copied from another run; verify summary claims against primary log headers before publishing, and append corrections with pointers when a mismatch is found.

### Second occurrence (Step 5 n=2 recheck, evidence-only round)

- **Observed:** Step 5, N=5/r=1/n=2/3, incoming CHECK recheck on corrected candidate `9EEA2F94…` (evidence-only re-gather; confirmed non-product process symptom). The incoming report is preserved complete and verbatim in this round at `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n2-recheck.md`.
- **Symptom:** The prior handoff called `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-rg1-recheck.md` (sha256 `6CF896BA738716F4630EF46F38B980B41B24C620802A60974FC000CE40FD60E6`) complete and verbatim, but line 37 replaces the five action IDs in the preceding dialogue report with `...`: the file is the driver's abbreviated forward, not the complete original. CHECK preserved the old file untouched and routed append-only preservation of the complete original plus correction of this record; the old fragment is not claimed verbatim.
- **Root cause (as evidenced):** The driver's forwarded recheck text was already abbreviated before the executor pinned it as a verbatim source; the cause of the abbreviation remains unverified.
- **Effect on attempts/cycles:** No product verdict, criterion, measurement, attempt or counter changed for that recheck (the previous report's findings and routing were usable); this round's report is complete and pinned unmodified. Effect is the repeated false verbatim-fidelity claim for one pinned file.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n2-recheck.md` (complete current report; finding `D561-check-report-truncation` repeated); old abbreviated file `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-rg1-recheck.md` sha256 `6CF896BA738716F4630EF46F38B980B41B24C620802A60974FC000CE40FD60E6` kept unchanged and now labelled driver-abbreviated forward, not complete original; original Step 3 entry above preserved.
- **Prevention:** The driver must verify the digest of the complete raw phase report in the host before forwarding any file labelled complete/verbatim; a forwarded excerpt or abbreviated text must be labelled as such and never described as the complete original. Executors should verify the supplied bytes and, if only an abbreviated or digest-mismatched text arrives, pin it as an abbreviated/excerpt record and request the complete original (or the host-verified digest match) before claiming verbatim fidelity. Append-only correction keeps the old file and records the actual state.

## D561-s05-n2-jitminopts-receipt

- **Observed:** Step 5, N=5/r=1/n=2/3, incoming CHECK recheck on corrected candidate `9EEA2F94…` (finding confirmed receipt inconsistency, non-product).
- **Symptom:** `s05-n2-arity-driver.py:103-110` sets `DOTNET_JitMinOpts=1` for the JIT observer child, while its debug-log headers, e.g. `s05-n2-arity-inmem-arity3-jit-debug.log:6-8`, print `DOTNET_JitMinOpts=<unset>`. The traces still record actual JIT outcomes and constructor entries (ctor hits 19), but the header did not establish the effective flag.
- **Root cause (as evidenced):** `s05-n2-arity-jit-debug.py` logged the flag by `.get('DOTNET_JitMinOpts')` on a Windows `os.environ` mapping whose keys are normalized differently (the driver passed the variable in the child environment, and `ctor3=19` vs normal-JIT `ctor=0` shows the flag was effectively present in the .NET child), so the header lookup returned `<unset>` even though the child inherited the effective setting. Why CHECK's review could not establish the effective setting from the header follows from that misreported header. The exact Python Windows key-normalization behavior was not separately investigated.
- **Effect on attempts/cycles:** No product verdict, measurement or attempt/counter changed: the JIT/Native outcomes and constructor-entry hits remained valid; the defect is a receipt-header inconsistency. Effect is that the header alone did not evidence the effective flag; no product change.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n2-rg1-recheck.md` (finding `D561-s05-n2-jitminopts-receipt`); `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-n2-arity-driver.py` lines 103-110; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-n2-arity-inmem-arity3-jit-debug.log` lines 6-8; `.pdca/issue-561-joininto/rv1/attempts/s05-n1/s05-n2-arity-inmem-arity3-jit-debug-nominopts.log` (normal-JIT prototype ctor hits 0).
- **Prevention:** Record effective child settings by reading environment variables case-insensitively or explicitly setting/echoing the exact key the observer passes to the child (or recording the child-observed runtime setting, not just parent `os.environ.get`). For any observation whose validity depends on a runtime/JIT flag, record the effective value in the log header or inside the observed process and verify it against the observed behavior. Correct prior receipt descriptions append-only and retain the raw logs.


## D561-s05-n3b-stale-receipts

- **Observed:** Step 5, N=5/r=1/n=3/3, incoming CHECK recheck on the final n=3b candidate `F8D580DB.` (verdict `not accepted` evidence-only re-gather; confirmed non-product process finding). Incoming report pinned verbatim at `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n3-recheck.md` (sha256 `1BD812771E865B113938CD776464D4A280DD347E6B7C2AF6C8C4E40CB29DE25F`).
- **Symptom:** `attempts/s05-n1/s05-n3b-wide-bench-summary.md` line 3 describes the benchmark as being on the "frozen n=2 candidate feed" with the "wide list-initializer fallback in corrected candidate", and lines 7-8 call it "the corrected candidate's list fallback", while the input line 4 and the driver/raw run logs identify the n=3b candidate feed (`...\nextorm-aot-s561-s05-n3b\nextorm-aot561.wf35hnhb\feed\nextorm.1.1.8.nupkg` sha256 `20D76E8034E00AB545DEFB23792FA173D27EC44BBF42177F7C75CFF64A4D5F7C`) where a five-component key uses the 5-8 allocation-free `WideJoinIntoKey` path, not the list fallback. `attempts/s05-n1/s05-n3b-two-bench-summary.md` lines 3-4 likewise carry conflicting feed descriptions: line 3 says "corrected frozen Step 5 n=2 candidate feed D459." while line 4 records the n=3b candidate feed `20D76E80.` and the reference feed `C8B807B3.`. Raw measured values and feed identities remain usable.
- **Root cause (as evidenced):** the n=3b summary writers reused descriptive method/findings text templates from the n=2 round and regenerated only the input path/hash line and the measured values, without re-verifying the descriptive wording against the n=3b code path and feed. Why the mismatch escaped review is unverified.
- **Effect on attempts/cycles:** no measurement value, exit code, checksum, artifact hash or feed identity changed; the effect is inaccurate receipt descriptions. No product defect; no attempt or counter consumed.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n3-recheck.md`; `attempts/s05-n1/s05-n3b-wide-bench-summary.md` lines 3, 4, 7-8; `attempts/s05-n1/s05-n3b-two-bench-summary.md` lines 3-4; raw run logs `attempts/s05-n1/s05-n3b-wide-bench-{candidate,reference}-run.log` and `attempts/s05-n1/s05-n3b-two-bench-{candidate,reference}-{composite-helpers,composite-filtered}-run.log`; `attempts/s05-n1/s05-n3b-{wide,two}-bench-driver.log`; feed/arm identities `attempts/s05-n1/s05-n3b-arm-identities.md`; append-only correction `attempts/s05-n1/s05-n3b-rg1-receipts-addendum.md`.
- **Prevention:** generate descriptive method/findings text from the actual candidate, feed and code path for the run, and verify every descriptive line against the input line, probe source and raw logs before publishing; never carry prior-round wording forward unverified. Correct receipts append-only and keep raw logs and feed identities intact.

## D561-s05-n3b-arity-hit-receipt

- **Observed:** Step 5, N=5/r=1/n=3/3, incoming CHECK recheck on the final n=3b candidate `F8D580DB.` (confirmed non-product process finding).
- **Symptom:** `attempts/s05-n1/s05-n3b-arity-summary.md` table row for `sqlite-arity5` (and `inmem-arity5`) displays "Native expected ctor hits" as `CreateWideJoinIntoKey5+WideJoinIntoKey_ctor5+JoinIntoKey_ctorIReadOnlyList=19`, grouping three labels under a single count as if each reached 19. The primary `attempts/s05-n1/s05-n3b-arity-sqlite-arity5-native-debug.log:35-40` records `CreateWideJoinIntoKey5 hits=19`, `WideJoinIntoKey_ctor5 hits=0`, `JoinIntoKey_ctorIReadOnlyList hits=0`; the JIT primary log records the three labels at 19 each. The summary Findings also state that under NativeAOT the two small constructors are "inlined into" the factory; that inlining explanation is not independently established by the recorded evidence.
- **Root cause (as evidenced):** the driver's `ctor_check` validated the required factory label and returned `req[labels[0]]` together with the joined label string for Native; the markdown table printed `expected_constructor_label={hits}`, so the grouped label string was paired with only the factory's hit count. The inlining explanation was an unverified inference added to the findings text.
- **Effect on attempts/cycles:** no outcome, expected path entry or product result changed: the factory entry hit 19 and the expected scenario outcome establish the recorded changed path for the recorded cases. The effect is a misleading grouped hit-count display and an unproven compiler-behavior statement; no product defect, attempt or counter consumed.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-incoming-report-s05-n3-recheck.md`; `attempts/s05-n1/s05-n3b-arity-summary.md` table rows and findings; `attempts/s05-n1/s05-n3b-arity-driver.py` lines 40-69 (`ctor_check`), 196-212 (`expected_ctor_hits`), 250-252 (table row); primary `attempts/s05-n1/s05-n3b-arity-sqlite-arity5-native-debug.log:30-44`; `attempts/s05-n1/s05-n3b-arity-sqlite-arity5-jit-debug.log` hit-count lines; append-only correction `attempts/s05-n1/s05-n3b-rg1-receipts-addendum.md`.
- **Prevention:** record per-label hit counts separately for every required label in summary tables and JSON; never print a grouped label string beside one label's count unless every grouped label's count is verified equal. Mark inferred compiler behavior (for example inlining) as a hypothesis or omit it. Correct the receipt append-only while preserving the raw debug logs.


## D561-s05-wide-oracle-validation-claim

- **Observed:** Step 5, N=5/r=1/n=3/3, incoming CHECK final verdict `not accepted — CHECK → ACT, STOP/incomplete` (complete verdict pinned verbatim at `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-s05-stop.md`, sha256 `563A164BB0ECBAF3884FAD3FC56522F2F6D8287042C9FDA7FE8B0E2CE0BB238C`); confirmed receipt overstatement, non-product.
- **Symptom:** `attempts/s05-n1/s05-n3b-recorded-wide-oracle-src/Program.cs:90-130` checks fixed parameters, outcomes, raw repeat count/checksums, raw end codes and summary publish/run codes. It does **not** compare each raw repeat value with its summary row, read the summary `run_end_rc`, or assert the candidate feed against a fixed expected hash. The action receipts/DO report/handoff/status described the comparator as validating raw-vs-summary repeat consistency, summary `run_end_rc` all 0 and feed identities generally (`s05-n3b-recorded-wide-oracle-summary.{md,json}`, `s05-n3b-recorded-wide-oracle-receipts-and-summary.md`, `s05-n3b-recorded-wide-oracle-do-report.md`, `check-handoff-s05-n1-n3-rg3.md`), overstating those specific checks.
- **Root cause (as evidenced):** receipt wording described the intended validation scope rather than the implemented checks; the comparator source lacked per-row raw-vs-summary comparison, did not read summary `run_end_rc`, and did not compare candidate feed against a fixed expected hash. Why the mismatch was not caught before publishing is unverified.
- **Effect on attempts/cycles:** no comparator result, benchmark exit or product verdict changed: actual selected logs, run paths and feed identities were independently checked by CHECK for the verdict, and the three comparator results remain valid (n2 canonical exit 1 red, n2 reversed exit 1 red, n3b exit 0 green; underlying benchmark exits all 0). Effect is an overstated receipt description; no product defect; no attempt or counter spent.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s05-n1/check-s05-stop.md`; `attempts/s05-n1/s05-n3b-recorded-wide-oracle-src/Program.cs:90-130`; `attempts/s05-n1/s05-n3b-recorded-wide-oracle-summary.{md,json}`; `attempts/s05-n1/s05-n3b-recorded-wide-oracle-receipts-and-summary.md`; `attempts/s05-n1/s05-n3b-recorded-wide-oracle-do-report.md`; `check-handoff-s05-n1-n3-rg3.md`; append-only correction `attempts/s05-n1/s05-n3b-rg3-receipts-addendum.md`.
- **Prevention:** before publishing, verify every receipt validation claim line-by-line against the implementation: per-repeat raw-vs-summary comparison, reading every referenced rc field (including `run_end_rc`), and fixed expected feed-hash assertions when claimed. Correct receipt descriptions append-only and preserve comparator source and raw logs.

## D561-s06-outer-watchdog-missing

- **Observed:** Step 6 N=6/r=1/n=1/3, first measurement lacked an independent 3600 s series watchdog despite 600 s command watchdogs. The series completed, but is nonqualifying.
- **Cause:** direct launch of the per-command Python harness; the host's foreground-to-background timeout did not terminate the series. Why the independent wrapper was omitted is not established.
- **Effect:** S6-M evidence gap; a qualifying replacement is authorized on the same frozen candidate, without product attempt, scope or campaign credit changes.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s06-n1/s06-rg1-findings.md:7`, `s06-qualified-publish2.log`, and `.pdca/issue-561-joininto/rv1/s01-publish-probes-win.py:24–66,137–149`.
- **Prevention:** preflight both watchdog levels and the per-dotnet cap, preserve the outer launcher argv and deadline at start and its exit/elapsed trailer at finish, and do not infer an outer deadline from inner exits.

## D561-s06-cap-header

- **Observed:** Step 6 N=6/r=1/n=1/3, inherited-cap runner headers could display `<unset>` while the final test child saw `0x200000000`.
- **Cause:** on Windows a copied environment normalizes keys to uppercase; the runner's mixed-case dictionary lookup can miss the inherited entry.
- **Effect:** misleading receipt, not evidence of an uncapped child. No candidate or attempt change.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s06-n1/s06-postgres-rg1-argv-live.log:1–9`, `s06-rg1-observe-r2.log:1`, and `.pdca/issue-561-joininto/rv1/run_streamed.py:48–52`.
- **Prevention:** use a case-insensitive lookup on Windows or pass the explicit cap through the runner option, and validate the reported value against the final child rather than assuming the header is authoritative.

## D561-s06-api-scan-coverage

- **Observed:** Step 6 N=6/r=1/n=1/3, the PE observation reported zero exported declarations for the changed file, but selected only two hard-coded type roots and descendants.
- **Cause:** `rg2-api/Program.cs` limits enumeration to `JoinIntoProjectionFactory` and `JoinIntoStitcher`; the receipt described changed-file coverage not established by that selection. Why this was not caught before handoff is unknown.
- **Effect:** S6-C remained unverified; the two-round scoped observation allowance was spent. No product defect or product attempt was established. The checker authorized a distinct whole-assembly comparison.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s06-n1/{rg2-api/Program.cs,s06-rg2-api.log,s06-rg2-findings.md}` and the driver's incoming recheck finding excerpt.
- **Prevention:** state the exact enumeration and selection predicate in each receipt. For a whole-assembly claim, cover all externally accessible declarations and do not key the comparison to a hard-coded list of roots.

## D561-s06-freeze-digest-missing

- **Observed:** Step 6 N=6/r=1/n=1/3 recorded a frozen source SHA-256 and inventory, but no tracked Git diff or combined candidate digest.
- **Effect:** delayed the authorized commit pair. The authorized substitute raw-blob check also failed because ordinary Git staging converts the CRLF worktree source to an LF index blob. The exact staged name set and worktree source hash matched; both commits were held.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s06-n1/s06-unit-receipt.txt` and `s06-commit-verify.log`.
- **Prevention:** capture the tracked diff and combined candidate digests at freeze, and explicitly distinguish raw worktree bytes from Git-normalized index bytes before selecting a commit verification oracle.

## D561-s07-freeze-recheck-scope

- **Observed:** Step 7 N=7/r=1/n=1/3 described the delta check as repeating freeze verification. The original freeze checks the full tracked inventory; the delta check hashes the selected source/diff and checks untracked inputs, but omits the full tracked inventory. The original `freeze.log` is empty and is not an exit receipt.
- **Cause:** the two scripts implemented different checks, and the report did not delimit the smaller check. Why the empty stream was cited as a receipt is not established.
- **Effect:** the candidate identity needed an append-only complete recheck. No product drift, invalidated run, corrective attempt or acceptance credit established by this finding.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s07-n1/freeze.py:20–23`, `delta.py:31–36`, `do-result.md:8`, `check-incoming-report-s07-rg1.md`, and `identity-rg1-before.log`.
- **Prevention:** enumerate all tracked changes and non-ignored untracked inputs at each identity check, distinguish permitted bookkeeping from frozen product, and emit an explicit end marker with the actual result. Do not retroactively label an empty stream as a receipt.

## D561-s07-server-provenance-oracle-coverage

- **Observed:** Step 7 round 2 used lexical source checks to attribute the server probe’s recorded condition to `ApplyWhereToJoined`. The substring checking a final call and return did not resolve overloads or exclude an earlier reachable return.
- **Cause:** the oracle checked source anchors and the observed shape, not compiled member identity or control-flow coverage.
- **Effect:** server path attribution stayed unverified and required a distinct resolved-flow action. No product defect, product edit or corrective attempt established; the original four-provider outcomes remain evidence of the recorded scenarios.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/s07-n1/server-provenance-rg2.py`, `rg2-server-provenance-v3.log`, `remaining-resolved-flow-r3.log`.
- **Prevention:** for an indirect path claim, resolve actual compiled operands, account for all reachable successful returns on the chosen path and exception-handler limits, and bind the resulting predicate transfer and case identity. Otherwise describe a lexical check only as such.

## D561-fo2-server-shared-lock-missing

- **Observed:** FO2 N=1/r=1/n=1/3, direct Windows server lane, confirmed process deviation.
- **Symptom:** The lane did not hold `/tmp/opencode/integration/run.lock` or perform the competing-integration-host check required by `.opencode/skills/running-integration-tests/SKILL.md` §Run serially.
- **Cause:** The direct `server-fo2.py` runner enforced within-process provider sequencing and isolated owned container names; it had no shared-lock acquisition or competing-host gate. Why the workflow gate was omitted from that invocation is unknown. Endpoint inventory does not inspect competing test hosts or exclude them throughout execution.
- **Effect:** The 172/172 historical native-ID outcomes remain observations, with no competing workload or incorrect product result established. Policy-compliant replacement evidence remains required. No corrective product edit, attempt or counter consumed.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/server-fo2.py`, `do-report-final-evidence.md`, `fo2-server-r1-{preflight,final}.log`, `round1-findings.md`, `round2-check-driver-forwarded.md` and `round2-server-preflight.log` in the same attempt directory.
- **Prevention:** Fail closed before launch unless the applicable workflow's shared lock is acquired and the competing-host and external-endpoint preflights are recorded. Hold the lock across discovery and execution, serialize providers, and record ownership and any cleanup. Do not substitute a local mutex, endpoint inventory, or run-owned resources for the shared lock.


## D561-fo2-cold-output-buffered

- **Observed:** FO2 N=1/r=1/n=1/3, cold-comparison runner; confirmed non-product process finding in the accepted CHECK report.
- **Symptom:** `round1-observe.py:28–34`, inherited by `round2-run.py:21–35`, captures each child with `subprocess.run(..., stdout=PIPE, stderr=STDOUT)` and writes the per-child log only after the process returns. The log is not available during execution, and a timeout path does not write partial child output into that per-child log.
- **Cause (as evidenced):** the runner used buffered `subprocess.run` capture and post-return file writing. Why this form was chosen rather than streaming is not separately established.
- **Effect:** no measured process result or comparison value changed; all 18 paired cold processes completed and their stdout logs were preserved, so no loss affecting this comparison is shown. A timed-out child would lack partial child output in its per-child log.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/fo2-n1/round1-observe.py:28–34`, `round2-run.py:21–35`, `round2-cold.log`, `check-fo2-r1-accepted.md`, and `.pdca/status/issue-561-follow-on-fo2.md#defect-history`.
- **Prevention:** when a per-child log must be contemporaneous, stream the child's stdout/stderr to the log and flush each row while it runs; preserve partial output during timeout cleanup. A launch receipt alone is not a partial output log.


## D561-wg-a3-derived-outcome-summary-misattribution

- **Observed:** Whole-goal CHECK evidence-only round 1/2 recheck (confirmed non-product process finding).
- **Symptom:** `attempts/wholegoal-n1/wg-a3-final-path-binding.md` server table and `wg-a3-action-outcomes.json` used the Step 7 derived-join probe's `argv-secret=absent ... dynamic=... gc_runtime_available_bytes=...` diagnostic line as the outcome column/field instead of the probe's raw `scenario=derived-join path=condition-Item1.Country rows=2,5` line. Raw per-child logs record the expected `rows=2,5` and exit `0` for every provider/arm (`wg-a3-{postgres,sqlserver,mysql,mariadb,clickhouse}-step7-derived-join-{jit,native}.log`).
- **Cause (as evidenced):** `build-wg-a3-matrix.py` selected the stored `dynamic` field from `wg-a3-action-outcomes.json` (the only per-arm string captured for derived-join) as the outcome label; the summary did not carry the raw scenario line separately. Why the mislabelled column was not caught before publication is unknown.
- **Effect:** No raw result, measurement, exit status, cap, artifact/feed identity, lock/cleanup receipt, product code, attempt or acceptance criterion changed; raw logs already record `rows=2,5`. The defect is a misattributed summary label; the original matrix is preserved and the correction is append-only.
- **Evidence:** `.pdca/issue-561-joininto/rv1/attempts/wholegoal-n1/wg-a3-final-path-binding.md`, `wg-a3-action-outcomes.json`, `build-wg-a3-matrix.py`, raw logs `attempts/wholegoal-n1/wg-a3-{postgres,sqlserver,mysql,mariadb,clickhouse}-step7-derived-join-{jit,native}.log`, provider receipts `attempts/wholegoal-n1/wg-a3-{provider}-receipt.json`, append-only correction `attempts/wholegoal-n1/round2/wg-a3-derived-outcome-summary-correction.md`, and the Defect history link in `.pdca/status/issue-561-aot-joininto-m2m.md`.
- **Prevention:** build outcome columns from explicit parsed raw-output fields (`scenario=... status=... values=...` or probe exit/oracle) and keep diagnostic lines in separate fields; verify each summary label against the raw log line before publishing; correct append-only and preserve raw logs.
