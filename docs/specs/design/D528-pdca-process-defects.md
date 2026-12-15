# D528 — PDCA process defects for issue #528

Internal specification for collection `milestone-1.1.7-r2` item `issue-528`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`. This records process defects identified by the ACT retrospective; it does not alter the accepted #528 result. Public documentation does not link to this internal spec.

## I528-PD01

- **Stable key:** `I528-PD01` (category: `CHECK report preservation`).
- **Symptom:** The preserved record of the first CHECK round is a driver summary, not the original report with its per-criterion matrix. The first-round statuses for `A528`, `I528-D1`..`I528-D4` cannot be reconstructed from the preserved record; DO did not speculate or assign CHECK statuses. The full matrix from CHECK round 2 does not replace the round-1 record.
- **Root cause:** Not established: the evidence does not show at which step the original round-1 matrix became unavailable. Sources: retrospective `I528-PD01` row; `.pdca/issue-528/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-528/rv1/check-report-r1-n1-round2.md` §Findings and limits; `.pdca/issue-528/rv1/retrospective-handoff.md:70,80,83`.
- **Effect on attempts/cycles:** Bookkeeping and evidence-preservation limitation only; no attempt increment and no change to the accepted #528 verdict; CHECK round 2 supplied the full matrix on the unchanged candidate.
- **Evidence pointers:** `.pdca/issue-528/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-528/rv1/check-report-r1-n1-round2.md` §Findings and limits; `.pdca/issue-528/rv1/retrospective-handoff.md:70,80,83`; `.pdca/status/issue-528-1.md` §CHECK record; `.pdca/issue-528/rv1/retrospective-report.md`.
- **Prevention:** Persist the original CHECK response of every round in full with an exact reference. If the original is unavailable, mark the gap explicitly instead of substituting a driver summary or reconstructing statuses after the fact.

## I528-PD02

- **Stable key:** `I528-PD02` (category: `Evidence retention`).
- **Symptom:** Reuse of the same path `red-core-tests-build.log` overwrote two early test-authoring build logs. The final red log is preserved, but the early iterations cannot be traced through their original logs.
- **Root cause:** A non-unique log output path was reused for successive build runs during test authoring. Sources: retrospective `I528-PD02` row; `.pdca/issue-528/rv1/attempts/1/run-index.md` row `red-core-tests-build`; `.pdca/issue-528/rv1/attempts/1/do-report.md`; `.pdca/issue-528/rv1/retrospective-handoff.md:81`.
- **Effect on attempts/cycles:** Confirmed, nonblocking evidence-retention defect; the impact on the accepted result was not established. The final red log was not recreated and the accepted candidate is unchanged.
- **Evidence pointers:** `.pdca/issue-528/rv1/attempts/1/run-index.md` (row `red-core-tests-build`); `.pdca/issue-528/rv1/attempts/1/do-report.md`; `.pdca/issue-528/rv1/attempts/1/red-core-tests-build.log`; `.pdca/issue-528/rv1/retrospective-handoff.md:81`; `.pdca/issue-528/rv1/retrospective-report.md`.
- **Prevention:** Use a unique log path per run and index the final red log by reference instead of overwriting earlier logs.

## Limits

- The original first-round CHECK matrix is unavailable and was not reconstructed.
- The overwritten early build logs cannot be recovered; the effect of their loss on the accepted result is not established.
- Journal timestamps are recording times, not operation durations.
