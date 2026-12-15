# D532 — PDCA process defects for issue #532

Internal specification for collection `milestone-1.1.7-r2` item `issue-532`, cycle `N=1`, plan revision `r1`, attempt `n=2/3`. This records process defects identified by the ACT retrospective; it does not alter the accepted #532 result. Public documentation does not link to this internal spec.

## PDCA-532-DO-PROOF-GAPS

- **Stable key:** `PDCA-532-DO-PROOF-GAPS` (category: `Proof completeness`).
- **Symptom:** The first DO packet had run references but they were insufficient for six targeted checks. A dedicated evidence-only re-gather on `n=1` was required: five actions closed without fixes, and the sixth exposed the already-recorded product defect `532-mixed-upgrade-dry-run-unchanged`. Observed cause of the repeat work: some references did not show the exact scenario and expected result per criterion; why those gaps appeared was not established.
- **Root cause:** Mandatory scenarios were not matched to the expected result from PLAN and the concrete observation. The retrospective records no data that the PLAN itself was defective. Sources: retrospective `PDCA-532-DO-PROOF-GAPS` row; `.pdca/issue-532/rv1/do-report-r1-n1.md`; `.pdca/status/issue-532-1.md:40,50–57,70–76`; `.pdca/issue-532/rv1/attempts/1/regather1/07-summary.md:6–21`.
- **Effect on attempts/cycles:** One evidence-only re-gather round on the frozen candidate without consuming an attempt (`N=1`, `r=1`, `n=1/3` unchanged); five actions closed without fixes and the sixth confirmed product defect `532-mixed-upgrade-dry-run-unchanged`, fixed in corrective attempt `n=2`.
- **Evidence pointers:** `.pdca/status/issue-532-1.md:40,50–57,70–76`; `.pdca/issue-532/rv1/attempts/1/regather1/07-summary.md:6–21`; `.pdca/issue-532/rv1/attempts/1/regather1/05-mixed-dry-unchanged.md`; `.pdca/issue-532/rv1/retrospective-report.md`.
- **Prevention:** In DO, match every mandatory scenario to the expected result from PLAN and a concrete observation; mark gaps explicitly.

## PDCA-532-HANDOFF-HASH-TRANSCRIPTION

- **Stable key:** `PDCA-532-HANDOFF-HASH-TRANSCRIPTION` (category: `Handoff integrity`).
- **Symptom:** The RU hash in the driver-forwarded text was distorted (`b6c3eff8…` instead of `b6bb3eff8…`). This required reconciliation during the re-gather although the file and ledger matched and the candidate was unchanged.
- **Root cause:** Localized to text transfer; the exact typo mechanism was not established. Sources: retrospective `PDCA-532-HANDOFF-HASH-TRANSCRIPTION` row; `.pdca/issue-532/rv1/attempts/1/regather1/02-docs-proof.md:5–16`.
- **Effect on attempts/cycles:** Additional reconciliation during the evidence-only re-gather; transport/bookkeeping issue only, no attempt increment, no file change, accepted candidate unaffected.
- **Evidence pointers:** `.pdca/issue-532/rv1/attempts/1/regather1/02-docs-proof.md:5–16`; `.pdca/issue-532/rv1/attempts/2/candidate-identity.md`; `.pdca/issue-532/rv1/retrospective-report.md`.
- **Prevention:** Transfer the original handoff without retyping; on a discrepancy, reference the ledger as the source of the exact value.

## PDCA-532-CHECK-REPORT-NOT-PRESERVED

- **Stable key:** `PDCA-532-CHECK-REPORT-NOT-PRESERVED` (category: `Report preservation`).
- **Symptom:** The executor received only the CHECK round 1 summary, not the full original. Actions are traceable via the summary, but exact early CHECK wording cannot be recovered from it. The original was requested and not reconstructed; no separate recheck 1 report existed.
- **Root cause:** The complete original round-1 CHECK report was not handed over to the executor; only a driver summary was supplied. The accepted round-2 report was persisted verbatim, and the gap was recorded explicitly without reconstruction. Sources: retrospective `PDCA-532-CHECK-REPORT-NOT-PRESERVED` row; `.pdca/status/issue-532-1.md:70–76`; `.pdca/issue-532/rv1/retrospective-handoff.md:33–36,99–101`.
- **Effect on attempts/cycles:** Report-preservation limitation only; actions remained traceable and the accepted round-2 result was not affected; no attempt increment and no recheck-1 report fabricated.
- **Evidence pointers:** `.pdca/status/issue-532-1.md:70–76`; `.pdca/issue-532/rv1/retrospective-handoff.md:33–36,99–101`; `.pdca/issue-532/rv1/check-report-r1-n2-round2.md`; `.pdca/issue-532/rv1/retrospective-report.md`.
- **Prevention:** Persist every actually returned CHECK report verbatim or pass an exact reference to the full saved original, including interim regathers.

## Operational incidents and limits

Recorded as observed facts, not as established skill defects:

- Two host step-limit interruptions occurred; continuation in fresh sessions resumed the same attempts without losing work (same attempts worked: `n=1/3` and `n=2/3`), and no rule defect was established. Sources: `.pdca/status/issue-532-1.md:49,59`; `.pdca/issue-532/rv1/retrospective-report.md`.
- CHECK's `external_directory` refusal was resolved via full inline transfer per the driver; the details of the original denial are not stored in the item materials. Sources: `.pdca/issue-532/rv1/retrospective-handoff.md:101`; `.pdca/issue-532/rv1/retrospective-report.md`.
- Roslyn OOM occurred under parallel external load; the `-m:1` retry passed; the contribution of external load was not separately established. Sources: `.pdca/issue-532/rv1/attempts/2/build-integration-01.*`; `.pdca/issue-532/rv1/attempts/2/build-integration-02.*`.
- The cause of the single `tests-green-01` ordinary CLI failure is unknown; it is preserved as a failed run, subsequent passes are separate, and there is no basis to call it infrastructure. Source: `.pdca/issue-532/rv1/attempts/2/tests-green-01.log:18–28`.

## Limits

- The original CHECK round-1 report was not preserved; exact early wording is not recoverable and was not reconstructed.
- Why the DO proof gaps appeared and the exact typo mechanism of the RU hash were not established.
- Journal timestamps are recording times, not operation durations.
