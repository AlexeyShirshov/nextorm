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
