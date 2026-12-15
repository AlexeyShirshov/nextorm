# D532 — PDCA process defects for parent collection milestone-1.1.7-r2

Internal specification for parent COLLECTION `milestone-1.1.7-r2` (cycle `N=1`, plan revision `r=2`; collection container, no collection attempt counter), integrating items #526, #527, #528, #529, #532 (G1 #526/#527/#529/#532, G2 #528) from base anchor `1.1.7@0598d42cdd71118052ece984eb80a5407c21f10c`. Accepted parent candidate tip `eb37e4d49e31fbc01f1b94865f160bcfe6bd1813` (parent integration CHECK recheck 2 accepted, all 11 criteria `met`). This records collection-level process defects identified by the parent-scope retrospective; it does not alter the accepted result, aggregate child lessons, or judge task results. Public documentation does not link to this internal spec. Verbatim retrospective (source of this spec): `.pdca/milestone-1.1.7-r2/rv1/integration-check/collection-retrospective-report.md` (completion signal `retrospective complete`); parent status `.pdca/status/collection-milestone-1.1.7-r2.md`.

## COLL-PD-HANDOFF-TRANSPORT (Handoff transport)

- **Stable key:** `COLL-PD-HANDOFF-TRANSPORT` (category: `Handoff transport`).
- **Symptom:** Repeated `external_directory` blocked-path refusals when a role read its handoff by path under `.pdca/**` in a separate worktree required the driver to transfer the full handoff inline across many item and integration CHECKs. Manual transfer also produced an RU-hash typo (`PDCA-532-HANDOFF-HASH-TRANSCRIPTION`) and a task-wording transcription error substituting «шесть» for «трёх» (`PDCA-INT532-CASE-COUNT`).
- **Root cause:** The evidence-transport path through `.pdca/**` was unavailable to the reading role under the blocked-path limitation; the workaround was manual inline retransmission with host-confirmed hashes, which introduced its own transcription-error surface. (Parent defect-history rows are the symptom source; exact per-episode causes are not separately established.)
- **Effect on attempts/cycles:** Extra handoff-transfer steps across item and integration CHECK rounds; one hash reconciliation on an unchanged candidate and one same-revision wording correction. No attempt consumed and no candidate change attributable to transport alone. Total cost not measured.
- **Evidence pointers:** Parent status `.pdca/status/collection-milestone-1.1.7-r2.md` §Defect history rows `I526-PD-WORKTREE-DISPATCH`, `I527-PD-HANDOFF-ACCESS`, `FIX2-CHECK-HANDOFF-ACCESS`, `PDCA-532-HANDOFF-HASH-TRANSCRIPTION`, `PDCA-INT532-CASE-COUNT`; retrospective report `.pdca/milestone-1.1.7-r2/rv1/integration-check/collection-retrospective-report.md` §Process defects, `Handoff transport` row.
- **Prevention:** When a role's worktree access is known to be closed, immediately transfer the host-verified artefact whole inline without widening permissions; take hashes and task boundaries from the source record — do not retype them. Limit: extra steps and transfer errors observed; total cost not measured.

## COLL-PD-REPORT-PRESERVATION (Report preservation)

- **Stable key:** `COLL-PD-REPORT-PRESERVATION` (category: `Report preservation`).
- **Symptom:** Some interim CHECK reports were initially represented only by a driver summary; the exact independent wording (including per-criterion matrices) was not recoverable from a summary.
- **Root cause:** Round results transferred as summaries rather than the original report verbatim or an exact reference to the full artefact. The point of loss was not established in the parent records.
- **Effect on attempts/cycles:** Bookkeeping loss and requests for the exact originals; no verdict change and no attempt consumed. Which early originals were later fully recovered is unknown from the transmitted records.
- **Evidence pointers:** Parent status §Defect history rows `I526-PD-RAW-REPORT`, `I528-PD01`, `I527-PD-RAW-CHECK`, `I529-PROC-RAW-CHECK-REPORT`, `PDCA-532-CHECK-REPORT-NOT-PRESERVED`; retrospective report `Report preservation` row.
- **Prevention:** At each round-result transfer preserve the original report verbatim or an exact reference to the complete artefact; keep any summary separate and never present it as the original. Limit: which early originals were later fully recovered unknown.

## COLL-PD-EVIDENCE-PACKAGING (Evidence packaging)

- **Stable key:** `COLL-PD-EVIDENCE-PACKAGING` (category: `Evidence packaging`).
- **Symptom:** Gaps in native IDs, scope/no-write observations, and live-applicability justification caused extra evidence-gather rounds; parent integration CHECK round 1 required an evidence-only re-gather on the unchanged frozen candidate.
- **Root cause:** Handoff assembly did not bind already-declared requirements to exact artefacts (executed native case, observed boundary condition, applicable live receipt) and did not mark missing/inapplicable items explicitly. Reasons differed per episode (see item specs); no single cause is established at collection level.
- **Effect on attempts/cycles:** Additional evidence-only rounds on frozen candidates, attempt counters unchanged; parent CHECK round 1 `not accepted` on evidence gaps only (no confirmed product defect), closed by re-gather round 1 without candidate change. Whether repeats were avoidable is not established.
- **Evidence pointers:** Parent status §CHECK record (round 1 `not accepted`, re-gather round 1, recheck 1, recheck 2 `accepted`); `.pdca/milestone-1.1.7-r2/rv1/integration-check/regather1/`; parent status §Defect history rows `I526-PD-EVIDENCE`, `I527-PD-EVIDENCE`, `I529-PROC-PROOF-GAPS`, `PDCA-532-DO-PROOF-GAPS`, `PDCA-INT532-NATIVE-ID`; retrospective report `Evidence packaging` row.
- **Prevention:** When assembling a handoff, match already-declared requirements to exact artefacts and mark missing/inapplicable explicitly — no new criterion and no replacement for independent CHECK. Limit: avoidable-repeat count not established.

## COLL-PD-RUNNER-CONTINUITY (Runner continuity)

- **Stable key:** `COLL-PD-RUNNER-CONTINUITY` (category: `Runner continuity`).
- **Symptom:** The host step limit interrupted DO for #529 and #532; continuation sessions within the same attempt were required.
- **Root cause:** Host step-limit interruption of long DO runs. Exact threshold and lost time not provided; no counter-rule defect established — continuation stayed within the same attempt (`n=1/3` for #529; #532 closed at `n=2/3`).
- **Effect on attempts/cycles:** Same-attempt continuation without counter drift; no lost accepted progress recorded. Lost time not measured.
- **Evidence pointers:** Driver observation recorded in the retrospective (`Runner continuity` row); `.pdca/status/issue-529-1.md`; `.pdca/status/issue-532-1.md`.
- **Prevention:** In long runs keep a short continuation record: attempt number, last completed action, preserved evidence, next step. Limit: exact threshold and lost time not provided; no counter-rule defect established.

## COLL-PD-INTEGRATED-VERIFY-TIMING (Integrated verification timing)

- **Stable key:** `COLL-PD-INTEGRATED-VERIFY-TIMING` (category: `Integrated verification timing`).
- **Symptom:** `INT-532-SQLITE-SCOPING` was found only after the merge barrier (integrated-tree verification on `f61672e6108febd63894f02765dc65d9f7950bda`, core 4548/4549), and `PARENT-A-DOC-USAGE-COMBINATION` only at parent recheck 1 after the documentation observation round (on `99a9618512da786963db2d4a413209d476566f9f`); two linked corrective cycles were needed (`collection-milestone-1.1.7-r2-integration-fix-1` commits `99a9618512da786963db2d4a413209d476566f9f`; `-fix-2` commits `eb37e4d49e31fbc01f1b94865f160bcfe6bd1813`).
- **Root cause:** Applicable cross-item checks and joint-scenario observations were not planned on the first snapshot already containing the needed combination of changes; they surfaced sequentially at the merge barrier and at parent recheck 1. Whether both problems could have been found before the merge barrier is not proven.
- **Effect on attempts/cycles:** Two linked corrective cycles after the barrier (integration fix-1 `N=1 r=1 n=1/3` accepted/done; integration fix-2 `N=1 r=1 n=1/3` accepted/done); parent collection counters unchanged (`N=1`, `r=2`); items #526/#527/#528/#529/#532 unchanged by the corrective cycles.
- **Evidence pointers:** Parent status §Merge barrier record; §CHECK record (round 1, re-gather round 1, recheck 1 `PARENT-A-DOC-USAGE-COMBINATION`, recheck 2 `accepted`); §Linked corrective cycle records fix-1/fix-2; §Defect history rows `INT-532-SQLITE-SCOPING`, `PARENT-A-DOC-USAGE-COMBINATION`; retrospective report `Integrated verification timing` row.
- **Prevention:** Plan applicable cross-item checks and joint-scenario observations on the first snapshot containing the needed combination of changes; do not substitute per-group results for the integrated observation. Limit: late discovery observed; whether both could have been found before the merge barrier not proven.

## What worked (facts from the retrospective)

- When a separate-worktree read was refused, the driver transferred the full handoff inline without widening CHECK permissions.
- After DO interruptions, work continued within the same attempt.
- The parent record separates evidence re-gather without candidate change from the two linked corrective cycles.
- Integrated verification found problems that earlier checks had not found.
- For the known `NETSDK1100` limitation, individual projects were built; this does not confirm a full solution build on Linux.
- GitHub status changes and their read-backs are recorded; the early `In progress` entry is history, not current state.

## Lessons learned (from the retrospective)

1. Transfer the verified handoff and preserve the original CHECK report as separate artefacts; a summary replaces neither.
2. Bind evidence to requirements as evidence is gathered; record the state of a long attempt before a possible interruption.
3. Verify joint behaviour on the first suitable integrated snapshot instead of substituting per-group results.

## Limits

- Analysis is based on transmitted parent records and driver observations. Child lessons were not aggregated, task results were not judged, and no new verifications were run.
- Costs (extra transfer steps, lost time, avoidable repeats) were observed but not measured; per-episode causes and recovery completeness are limited as recorded per key above.
- This specification is an internal record only; it is not a skill edit, does not reopen the accepted result (parent recheck 2 `accepted`, all 11 criteria `met`, on `eb37e4d49e31fbc01f1b94865f160bcfe6bd1813`), and does not change any item or corrective-cycle outcome.
