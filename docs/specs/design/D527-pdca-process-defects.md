# D527 — PDCA process defects for issue #527

Internal specification for collection `milestone-1.1.7-r2` item `issue-527`, cycle `N=1`, plan revision `r1`, attempt `n=1/3`. This records process defects identified by the ACT retrospective; it does not alter the accepted #527 result. Public documentation does not link to this internal spec.

## I527-PD-EVIDENCE

- **Stable key:** `I527-PD-EVIDENCE` (category: `Proof completeness`).
- **Symptom:** The first DO evidence packet for `AC3` referenced search and changed pages but did not state search boundaries or classify residual matches explicitly. For `RB4` it provided diagnostic checks and a diff-based inference but no direct observation that no network connections were made. At the same time DO reported `Missing data: none`; implementation status and proof sufficiency were not separated in the packet status. One evidence-only re-gather and a second CHECK were required, with no new implementation attempt. Similarity with #526 was noted in the handoff, but a collection-level systemic assessment was not established here.
- **Root cause:** Implementation and provability were not separated in the first DO packet; evidence completeness was reported as satisfied before the coverage boundaries, match classification and direct no-connection observation were supplied. Sources: retrospective `I527-PD-EVIDENCE` row; `.pdca/issue-527/rv1/do-report-r1-n1.md:48–60`; `.pdca/status/issue-527-1.md:48–61`; `.pdca/issue-527/rv1/check-report-r1-n1-round2.md:27–30`.
- **Effect on attempts/cycles:** One additional evidence-only re-gather and recheck on the unchanged frozen candidate; no attempt increment (`N=1`, `r=1`, `n=1/3` unchanged), no confirmed product defect, and no change to the accepted result.
- **Evidence pointers:** `.pdca/status/issue-527-1.md:48–63`; `.pdca/issue-527/rv1/do-report-r1-n1.md:29–41,48–60`; `.pdca/issue-527/rv1/attempts/1/regather1/01-doc-spelling-scope.md`; `.pdca/issue-527/rv1/attempts/1/regather1/02-dry-run-diagnostics-offline.md`; `.pdca/issue-527/rv1/check-report-r1-n1-round2.md`; `.pdca/issue-527/rv1/retrospective-report.md`.
- **Prevention:** Separate implementation status from provability in the first DO packet. For coverage requirements record search boundaries and classification of residual matches; for no-side-effect requirements choose direct observation with a positive control. When proof is absent, mark the gap explicitly even if the candidate is implemented.

## I527-PD-PACKAGING

- **Stable key:** `I527-PD-PACKAGING` (category: `Evidence packaging`).
- **Symptom:** The first DO packet saved `candidate.diff` and `baseline-MigrationToolTests.diff` under `.pdca/**`, contrary to the CHECK contract. Per the DO report the copies were used to record candidate identity and compare against the baseline; why this method was chosen was not established. CHECK did not use the copies for behavior judgement, and the evidence-only re-gather added no new copies.
- **Root cause:** Changed product content and diffs were copied into the `.pdca/**` evidence tree instead of keeping changes in the checkout and recording identity/comparison metadata there. Sources: retrospective `I527-PD-PACKAGING` row; `.pdca/issue-527/rv1/do-report-r1-n1.md:38–40`; `.pdca/issue-527/rv1/check-report-r1-n1-round2.md:27–30`; `.pdca/issue-527/rv1/retrospective-handoff.md:12,97`.
- **Effect on attempts/cycles:** Process finding confirmed by CHECK; not a product acceptance blocker; no attempt increment and no change to the accepted result. The prohibited copies remain in the attempt-1 evidence directory as historical artefacts and were not used for behavior assessment.
- **Evidence pointers:** `.pdca/issue-527/rv1/do-report-r1-n1.md:38–40`; `.pdca/issue-527/rv1/check-report-r1-n1-round2.md:27–30`; `.pdca/issue-527/rv1/attempts/1/candidate.diff`; `.pdca/issue-527/rv1/attempts/1/baseline-MigrationToolTests.diff`; `.pdca/issue-527/rv1/retrospective-handoff.md:12,97`; `.pdca/issue-527/rv1/retrospective-report.md`.
- **Prevention:** Keep product changes in the checkout. Under `.pdca/**` store the baseline, candidate fingerprint, touched-file list, build hashes and comparison logs, not diff copies.

## I527-PD-RAW-CHECK

- **Stable key:** `I527-PD-RAW-CHECK` (category: `Report preservation`).
- **Symptom:** The executor received a driver summary instead of the complete original first CHECK report. The exact round-1 wording and per-criterion matrix cannot be traced from preserved materials. The cause of the original's absence was not established; it was requested and not reconstructed. The complete round-2 report does not replace the round-1 record.
- **Root cause:** The complete original round-1 CHECK report was not handed to the executor and was not persisted as a file; only the driver summary is available. Sources: retrospective `I527-PD-RAW-CHECK` row; `.pdca/status/issue-527-1.md:56–63,122–126`; `.pdca/issue-527/rv1/retrospective-handoff.md:91`.
- **Effect on attempts/cycles:** Bookkeeping and retrospective preservation limitation only; no attempt increment, no reconstruction, no new CHECK, and no change to the accepted #527 result.
- **Evidence pointers:** `.pdca/status/issue-527-1.md:56–63,122–126`; `.pdca/issue-527/rv1/check-report-r1-n1-round2.md`; `.pdca/issue-527/rv1/retrospective-handoff.md:91`; `.pdca/issue-527/rv1/retrospective-report.md`.
- **Prevention:** Preserve every CHECK report verbatim or by exact reference to the complete persisted artefact, including interim rounds. A summary never substitutes for the original; when the original is unavailable, mark it missing and request it without reconstruction.

## I527-PD-HANDOFF-ACCESS

- **Stable key:** `I527-PD-HANDOFF-ACCESS` (category: `Dispatch access`).
- **Symptom:** The first read of the ACT handoff failed with `Permission denied: external_directory`; after the workspace directory change the file was read via a relative path up to the final marker. For an earlier CHECK round the driver reported the same refusal and forwarded the full handoff text inline after the directory change did not help. Details of that episode were not confirmed by a separate log, so a single cause for both episodes is not established. Both required extra driver action for handoff delivery.
- **Root cause:** The session context was outside the lane worktree, so the external directory read was denied. The precise cause of the earlier CHECK episode is not independently confirmed. Sources: retrospective `I527-PD-HANDOFF-ACCESS` row; `.pdca/issue-527/rv1/retrospective-handoff.md:98`; current-session observation recorded in `.pdca/issue-527/rv1/retrospective-report.md`.
- **Effect on attempts/cycles:** Dispatch interruption and additional driver intervention for handoff delivery in two episodes; no attempt increment, no product effect, and no change to the accepted result. The inability to read the ACT handoff was resolved.
- **Evidence pointers:** `.pdca/issue-527/rv1/retrospective-handoff.md:98`; `.pdca/issue-527/rv1/retrospective-report.md`; `.pdca/status/issue-527-1.md`.
- **Prevention:** Bind the session to the lane worktree before handoff. When the path is unavailable, transmit the full host-verified handoff inline with its path and SHA-256.

## Limits

- The original first-round CHECK report including its per-criterion matrix is unavailable and was not reconstructed.
- Details of the earlier CHECK `external_directory` episode are not confirmed by a separate log; a single cause for both episodes is not established.
- Whether the evidence and access findings are systemic across the collection was not established in this item's retrospective.
- Journal timestamps are recording times, not operation durations.
