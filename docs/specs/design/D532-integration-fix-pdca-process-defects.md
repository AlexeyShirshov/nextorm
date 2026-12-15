# D532 — PDCA process defects for the milestone-1.1.7-r2 integration fix

Internal specification for the linked corrective cycle `collection-milestone-1.1.7-r2-integration-fix-1`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`, on the integrated collection tree `milestone-1.1.7-r2` (base `f61672e6108febd63894f02765dc65d9f7950bda`). This records process defects identified by the ACT retrospective; it does not alter the accepted `INT-532-SQLITE-SCOPING` result. Public documentation does not link to this internal spec.

## PDCA-INT532-NATIVE-ID

- **Stable key:** `PDCA-INT532-NATIVE-ID` (category: `Verification evidence`).
- **Symptom:** The initial verification packet presented TRX GUIDs as native xUnit IDs. The error is traceable already to PLAN: three GUIDs from the baseline run were placed in the `Native xUnit ID` column although the same PLAN separately requires reconciliation by runner-native identifiers. The first CHECK showed that `testId` equaled `executionId` within a run and changed between runs for the same methods. The green results kept their value but did not prove set completeness. One additional evidence-only re-gather and one recheck were required for the same unchanged candidate without changing counters or rebuilding.
- **Root cause:** The source and meaning of the identifiers were not verified before use; why that assumption passed packet preparation was not established. Sources: retrospective `PDCA-INT532-NATIVE-ID` row; `item-plan.md:27–38`; `check-report-r1-n1-round1.md:17–22,28,34–38`; `attempts/1/regather1/08-summary.md:3–23` (paths relative to `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/`).
- **Effect on attempts/cycles:** One evidence-only re-gather round (`attempts/1/regather1/`) and one recheck on the frozen candidate, with no candidate change, no rebuild and no attempt increment (`N=1`, `r=1`, `n=1/3` unchanged); no implementation defect was involved. The accepted candidate was unaffected.
- **Evidence pointers:** `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/item-plan.md:27–38`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/check-report-r1-n1-round1.md:17–22,28,34–38`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/attempts/1/regather1/08-summary.md:3–23`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/check-report-r1-n1-round2.md`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/retrospective-report.md`; `.pdca/status/collection-milestone-1.1.7-r2-integration-fix-1.md`.
- **Prevention:** Before the first set of runs, confirm on one selector that discovery `-list full/json` yields `ID` and execution `-reporter json` links `TestCaseUniqueID` and `TestUniqueID` to a terminal outcome. Reconcile separately discovered cases and results on one frozen build, including theory expansion. Keep TRX as a per-run log, never as a source of native xUnit IDs.

## PDCA-INT532-CASE-COUNT

- **Stable key:** `PDCA-INT532-CASE-COUNT` (category: `Scope transcription`).
- **Symptom:** The driver-issued wording attributed the number six to the SQLite class, although six is the number of providers and SQLite has three scenarios. PLAN recorded the driver's correction in the same revision: criteria and population did not change and no additional attempt was required. A number-transfer error is established; where it first appeared is not shown by the materials.
- **Root cause:** A count was copied from the provider-level aggregate into a per-class statement without carrying the named list and unit of count. Sources: retrospective `PDCA-INT532-CASE-COUNT` row; `item-plan.md:20–21,27–33,42–46`; `retrospective-handoff.md:89` (paths relative to `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/`).
- **Effect on attempts/cycles:** Wording corrected in the same PLAN revision (`r=1`); acceptance criteria and test population were unchanged, no extra attempt was consumed and no verification was repeated because of it. The accepted result was unaffected.
- **Evidence pointers:** `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/item-plan.md:20–21,27–33,42–46`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/retrospective-handoff.md:89`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/retrospective-report.md`; `.pdca/status/collection-milestone-1.1.7-r2-integration-fix-1.md`.
- **Prevention:** Carry counts from a named list with an explicit unit of count: `3 SQLite`, `15 for the other five providers`, `18 total`. Never copy an aggregate count into a criterion for an individual class.

## PDCA-INT532-STATUS-DRIFT

- **Stable key:** `PDCA-INT532-STATUS-DRIFT` (category: `Status bookkeeping`).
- **Symptom:** The corrective status retained old pointers to an expected CHECK, and the `## CHECK record` kept a `not run` entry without marking it as a historical snapshot, while the same file recorded both CHECK rounds and an open ACT. When new entries were appended, the old pointers were not separated from the current state. This makes the status harder to read; no wrong transition and no counter drift was recorded.
- **Root cause:** The status kept multiple phase/next-action statements side by side without a single current description and without dating the superseded snapshots. Sources: retrospective `PDCA-INT532-STATUS-DRIFT` row; status at retrospective time `.pdca/status/collection-milestone-1.1.7-r2-integration-fix-1.md:10–15,49–59,87–88`; `retrospective-handoff.md:90–91` (relative to `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/`).
- **Effect on attempts/cycles:** Bookkeeping and readability issue only; no wrong phase transition, no counter drift (`N=1`, `r=1`, `n=1/3`), no new attempt or check, and no change to the accepted result. Closure reconciled the current state and marked prior snapshots as dated history.
- **Evidence pointers:** `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/retrospective-report.md`; `.pdca/milestone-1.1.7-r2/rv1/integration-fix-1/retrospective-handoff.md:90–91`; `.pdca/status/collection-milestone-1.1.7-r2-integration-fix-1.md` (current state and preserved history).
- **Prevention:** Keep one current phase and next-action description in the status; preserve previous states as explicitly dated history. Place the complete contract for the reading role in an accessible handoff from the first dispatch.

## What worked

- Independent CHECK separated the evidence gap from an implementation defect: the first round marked the affected criteria `unverified` solely for missing native xUnit ID reconciliation, not as a product defect, and the recheck closed the gap without reopening the candidate.
- The executor preserved both CHECK reports verbatim (round 1 and round 2) under the cycle evidence root.
- The re-gather was limited to the needed selectors on the same frozen DLLs: 53 results were reconciled without a rebuild, candidate change or attempt increment.
- The `external_directory` blocker noted in the handoff was resolved by delivering the full inline contract in the accessible `.pdca/**` handoff without widening permissions.

## Operational incidents and limits

- No new blockers were identified by the retrospective. Closure still required the executor to persist the retrospective report verbatim, create this process-defect specification and record the defect keys with the specification link in the defect history before marking ACT completed.
- The retrospective noted that ACT was not yet closed at the time of analysis and that `ACT-01` had not been performed by the retrospective; the closure itself was performed by the executor after persisting the report and this specification.
- Whether the case-count error originated in driver wording or earlier transfer is not shown by the materials; only the number-transfer error is established.
- The TRX GUID assumption passed packet preparation for a reason not established by the available evidence.

## Limits

- This specification records process defects of the linked corrective cycle only; it is not a skill edit and does not change the accepted `INT-532-SQLITE-SCOPING` result.
- Evidence line numbers in retrospective citations are those of the referenced artefacts at retrospective time; current status content is maintained in place while the progress log stays append-only.
