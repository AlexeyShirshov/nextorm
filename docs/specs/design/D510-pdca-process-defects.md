# D510 — PDCA process defects for issue #510

Internal specification for cycle `N=1`, task `AlexeyShirshov/nextorm#510`, plan revision `r1`. This records process defects identified by the ACT retrospective; it does not alter the accepted #510 result. Public documentation does not link to this internal spec.

## P510-LOG-OVERWRITE

- **Stable key:** `P510-LOG-OVERWRITE`.
- **Symptom:** Reusing a log path erased the timed-out build’s raw log; the surviving timeout note is not a replacement.
- **Root cause:** A non-unique output path was reused, overwriting primary run evidence.
- **Effect on attempts/evidence:** Confirmed, nonblocking evidence-retention defect; the lost log was not recreated.
- **Evidence pointers:** `.pdca/issue-510/rv1/attempts/3/timeout-justification.txt:1–8`.
- **Prevention:** Use unique log paths per run; retain raw logs immutably and never recreate a lost log from a summary.

## P510-SQLGEN-RECEIPTS

- **Stable key:** `P510-SQLGEN-RECEIPTS`.
- **Symptom:** Six SQL-generation runs lacked argv, native test IDs and exits, so selection could not be authenticated.
- **Root cause:** Execution-time receipts did not capture command arguments, selected identities and process exit status.
- **Effect on attempts/evidence:** Proof remained blocked until targeted reruns of only the six SQL-generation classes recovered verifiable receipts; no further attempt was consumed.
- **Evidence pointers:** `.pdca/issue-510/rv1/attempts/3/regather3/regather3-results.md:49–68`.
- **Prevention:** Capture argv, candidate/build identity, selected native IDs and exit status at execution time; keep reruns separately logged and link summaries to raw receipts.

## P510-SUMMARY-DRIFT

- **Stable key:** `P510-SUMMARY-DRIFT`.
- **Symptom:** Status retained ClickHouse 19/20 although the raw class run was 18/20, exit 1, followed by a distinct 1/1 retry.
- **Root cause:** The summary was not reconciled to the separate raw class and retry receipts.
- **Effect on attempts/evidence:** Confirmed, nonblocking reporting inconsistency; raw evidence and the separate retry remained available.
- **Evidence pointers:** `.pdca/status/issue-510-1.md:342–348`; `.pdca/issue-510/rv1/attempts/3/green2-live-clickhouse.log:61–64`; `.pdca/issue-510/rv1/attempts/3/check-recheck6.md:29–32`.
- **Prevention:** Keep retries separate and point summaries to the raw receipts; reconcile reported totals against those receipts.

## P510-TRANSPORT

- **Stable key:** `P510-TRANSPORT`.
- **Symptom:** Session-specific `tool_choice` failures interrupted all three attempts.
- **Root cause:** The status records the transport failures but does not establish their underlying cause; no causal diagnosis is asserted here.
- **Effect on attempts/evidence:** Recovered, nonblocking interruption. Failed dispatch did not imply a clean tree or a new attempt; recovery inventoried tracked/untracked work, retained usable evidence and reverted the unproven attempt-3 edit.
- **Evidence pointers:** `.pdca/status/issue-510-1.md:39–46,243–247,294–311`.
- **Prevention:** On same-assignment resume, first inventory tracked and untracked state and identify the last completed checkpoint. Transport prevention belongs with tooling maintainers, outside this cycle.

## P510-FLOCK-FD

- **Stable key:** `P510-FLOCK-FD`.
- **Symptom:** Orphaned build processes inherited fd 9; one lock wait timed out after 600 seconds, and the initial SQLite run proceeded serially outside the lock.
- **Root cause:** The records show lock-descriptor inheritance into persistent build workers; they do not establish a permanent runner fix.
- **Effect on attempts/evidence:** Diagnostic, nonblocking resource/serialization issue. A7 later observed the same inheritance pattern and completed 11/11 under the lock.
- **Evidence pointers:** `.pdca/status/issue-510-1.md:85–88`; `.pdca/issue-510/rv1/attempts/1/regather/A7-integration-flock-note.txt:3–14`.
- **Prevention:** Prevent lock-descriptor inheritance into persistent build workers; treat timeout as a resource blocker, not permission to bypass serialization. Runner prevention belongs with its tooling maintainer, outside this cycle.
