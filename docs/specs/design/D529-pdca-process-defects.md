# D529 — PDCA process defects for issue #529

Internal specification for collection `milestone-1.1.7-r2` item `issue-529`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`. This records process defects identified by the ACT retrospective; it does not alter the accepted #529 result. Public documentation does not link to this internal spec.

## I529-PROC-PROOF-GAPS

- **Stable key:** `I529-PROC-PROOF-GAPS` (category: `Evidence scope`).
- **Symptom:** The first DO packet lacked direct observation of the manual offline branch, the exact EN/RU instruction quote, and live regression of five server provider paths. The reasons differed: the offline trace covered the baseline path only, the cited documentation fragment showed a caveat rather than the required instruction, and the server runs were offline. One evidence-only re-gather and recheck were required; no new implementation attempt was needed.
- **Root cause:** Mandatory claims were not matched to the concrete observation that proved each one. Implementation status and proof completeness were not separated: the packet treated neighbouring or baseline-only evidence as sufficient for distinct branches, exact instructions and live application. Sources: retrospective `I529-PROC-PROOF-GAPS` row; `.pdca/issue-529/rv1/do-report-r1-n1.md:145–162`; `.pdca/issue-529/rv1/check-report-r1-n1-round1.md:29–33`; `.pdca/issue-529/rv1/attempts/1/regather1/08-summary.md`.
- **Effect on attempts/cycles:** One additional evidence-only re-gather and a second CHECK on the unchanged frozen candidate; no attempt increment (`N=1`, `r=1`, `n=1/3` unchanged), no confirmed product or documentation defect, and no change to the accepted result.
- **Evidence pointers:** `.pdca/issue-529/rv1/do-report-r1-n1.md:145–162`; `.pdca/issue-529/rv1/check-report-r1-n1-round1.md:29–33`; `.pdca/issue-529/rv1/attempts/1/regather1/08-summary.md`; `.pdca/issue-529/rv1/retrospective-report.md`; `.pdca/status/issue-529-1.md`.
- **Prevention:** Before the first handoff, match every mandatory claim to a concrete observation: distinguish CLI branches, an exact instruction from a neighbouring caveat, and an offline check from live application. Mark anything unclosed explicitly as a proof gap separate from implementation readiness.

## I529-PROC-COMMAND-RECEIPTS

- **Stable key:** `I529-PROC-COMMAND-RECEIPTS` (category: `Evidence provenance`).
- **Symptom:** The exact original `argv` and separate exit codes of the initial tool build and tool test runs were not persisted at run time. A late `exit 0` status note for the build does not replace the primary process exit receipt. CHECK relied on build logs and xUnit results; reproducibility of the exact commands remained limited.
- **Root cause:** Execution-time receipts did not capture exact command arguments and individual process exit codes. No data indicates that the omission was caused by the host step limit. Sources: retrospective `I529-PROC-COMMAND-RECEIPTS` row; `.pdca/issue-529/rv1/do-report-r1-n1.md:159–162`; `.pdca/issue-529/rv1/check-report-r1-n1-round2.md:32`; `.pdca/status/issue-529-1.md:38–39`.
- **Effect on attempts/cycles:** Evidence and reproducibility limitation only; no attempt increment, no new verification, no product effect, and no change to the accepted result. Build logs and xUnit logs remained available for the acceptance decision.
- **Evidence pointers:** `.pdca/issue-529/rv1/do-report-r1-n1.md:159–162`; `.pdca/issue-529/rv1/check-report-r1-n1-round2.md:32`; `.pdca/status/issue-529-1.md:38–39`; `.pdca/issue-529/rv1/attempts/1/`; `.pdca/issue-529/rv1/retrospective-report.md`.
- **Prevention:** Persist exact `argv`, configuration, primary log and process exit code at run time. Keep a brief candidate and bookkeeping state note during DO so continuation after a step limit requires neither guesses nor reruns.

## I529-PROC-RAW-CHECK-REPORT

- **Stable key:** `I529-PROC-RAW-CHECK-REPORT` (category: `Report preservation`).
- **Symptom:** The driver passed a summary rather than the full CHECK round-1 report to the re-gather dispatch. The executor requested the original; until ACT preparation the status held only the summary. The report was later restored verbatim from the original, not reconstructed from the summary.
- **Root cause:** The complete original round-1 CHECK report was not handed over at the first re-gather dispatch; only a driver summary was supplied. The report was preserved verbatim once the original was requested and supplied. Sources: retrospective `I529-PROC-RAW-CHECK-REPORT` row; `.pdca/status/issue-529-1.md:108–114`; `.pdca/issue-529/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-529/rv1/check-report-r1-n1-round2.md:37`.
- **Effect on attempts/cycles:** Bookkeeping and report-preservation delay only; the original was restored verbatim and no report was reconstructed; no attempt increment, no new CHECK beyond the planned recheck, and no change to the accepted result.
- **Evidence pointers:** `.pdca/status/issue-529-1.md:108–114`; `.pdca/issue-529/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-529/rv1/check-report-r1-n1-round2.md:37`; `.pdca/issue-529/rv1/retrospective-report.md`.
- **Prevention:** At the first handoff, pass the full original report or an exact reference to the already-saved original, not just a summary. When the lane is unavailable to the role, use a driver-confirmed full-text transfer without widening permissions.

## Operational incidents

Recorded as observed facts, not as established skill defects:

- The host step limit interrupted DO bookkeeping; a fresh executor continued the same attempt `n=1/3` with no rerun and no product change. Sources: `.pdca/status/issue-529-1.md:44,106`; `.pdca/issue-529/rv1/retrospective-report.md`.
- CHECK `external_directory` refusal was reported by the driver; the round-1 report confirms the full handoff was received through the driver, but no primary log of that refusal exists in the CHECK materials. Sources: `.pdca/issue-529/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-529/rv1/retrospective-report.md`.
- The ACT handoff read was denied on an absolute path and then read on the exact relative path after the working directory changed to the lane, up to the end marker. Source: `.pdca/issue-529/rv1/retrospective-report.md`; `.pdca/issue-529/rv1/retrospective-handoff.md`.

## Limits

- Exact initial `argv` and separate exit receipts of the original tool build/test runs were not preserved and were not reconstructed.
- The CHECK `external_directory` refusal episode has no primary log in this item's materials.
- Whether the evidence-scope and report-preservation findings are systemic across the collection was not established in this item's retrospective.
- Journal timestamps are recording times, not operation durations.
