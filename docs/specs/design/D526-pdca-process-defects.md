# D526 — PDCA process defects for issue #526

Internal specification for collection `milestone-1.1.7-r2` item `issue-526`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`. This records process defects identified by the ACT retrospective; it does not alter the accepted #526 result. Public documentation does not link to this internal spec.

## I526-PD-EVIDENCE

- **Stable key:** `I526-PD-EVIDENCE`.
- **Symptom:** The first DO evidence packet summarized run totals and test names but did not bind each substantial criterion to an executed case, its asserted condition and the final DLL. Baseline comparison and documentation observations were missing. The first re-gather closed part of the gaps, but a second re-gather was still required: filesystem state before/after at refusal, a distinguishing control for explicit lookup versus discovery, and #525 coordination.
- **Root cause:** Incomplete evidence handoff. The retrospective records no data that the PLAN itself was defective or that all CHECK clarifications could have been foreseen. Sources: retrospective `I526-PD-EVIDENCE` row; `.pdca/issue-526/rv1/do-report-r1-n1.md:53–73`; `.pdca/issue-526/rv1/check-report-r1-n1-round1.md:7–11`; status `.pdca/status/issue-526-1.md:46–75`.
- **Effect on attempts/cycles:** Two additional evidence-only rounds on the same frozen candidate, without consuming an attempt (`n=1/3` unchanged). No confirmed product defect; the confirmed defect is incomplete evidence handoff.
- **Evidence pointers:** `.pdca/status/issue-526-1.md:46–75`; `.pdca/issue-526/rv1/do-report-r1-n1.md:53–73`; `.pdca/issue-526/rv1/check-report-r1-n1-round1.md:7–11`; `.pdca/issue-526/rv1/attempts/1/regather1/`; `.pdca/issue-526/rv1/attempts/1/regather2/`; `.pdca/issue-526/rv1/check-report-r1-n1-round2.md`.
- **Prevention:** Before handoff, DO binds build identity, executed case, observed condition and exact artifact per declared criterion. For properties such as "no write" or "discovery not run", include an observation distinguishing the required behavior from the alternative. Describe known neighbour-PR overlap separately with the integration ownership boundary.

## I526-PD-RAW-REPORT

- **Stable key:** `I526-PD-RAW-REPORT`.
- **Symptom:** The full source report of interim `recheck 1` was not handed over or persisted; only a driver summary with five observations remained.
- **Root cause:** Unknown where the report was lost or not handed over. The summary allowed evidence gathering to continue but does not replace the original report. Sources: retrospective `I526-PD-RAW-REPORT` row; status `.pdca/status/issue-526-1.md:66–75,131–139`.
- **Effect on attempts/cycles:** Bookkeeping loss only; the first and final reports were preserved in usable form; no attempt increment and no verdict change.
- **Evidence pointers:** `.pdca/status/issue-526-1.md:66–75,131–139`; `.pdca/issue-526/rv1/check-report-r1-n1-round1.md`; `.pdca/issue-526/rv1/check-report-r1-n1-round2.md`; `.pdca/issue-526/rv1/check-handoff-r1-n1-recheck1.md`.
- **Prevention:** Hand over and persist every CHECK report in full, including interim ones; mark absence explicitly and never present a summary as the original.

## I526-PD-WORKTREE-DISPATCH

- **Stable key:** `I526-PD-WORKTREE-DISPATCH`.
- **Symptom:** CHECK's read of the lane-worktree handoff failed with `external_directory` both times until the driver moved the session directory into the worktree. In the current retrospective the same refusal occurred on the exact handoff; after changing the working directory the read completed to the final marker.
- **Root cause:** Confirmed cause of the current failure is session context outside the required worktree. The effect of the earlier episode on the evidence scope is not established. Sources: retrospective `I526-PD-WORKTREE-DISPATCH` row; `.pdca/issue-526/rv1/retrospective-handoff.md:104`.
- **Effect on attempts/cycles:** Interrupted read and additional driver intervention; no attempt increment recorded.
- **Evidence pointers:** `.pdca/issue-526/rv1/retrospective-handoff.md:104`; current session history (retrospective report); status `.pdca/status/issue-526-1.md`.
- **Prevention:** Bind the checking session to the lane worktree before handoff; fix the session context, never widen permissions.

## Limits

- Journal timestamps are recording times, not operation durations; delays were not estimated from them.
- Preserved memory refusals and auxiliary run errors explain individual repeats but do not prove a separate process defect.
- The interim report was not reconstructed.
