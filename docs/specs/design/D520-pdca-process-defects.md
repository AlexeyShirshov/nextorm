# D520 — PDCA process defects for issue #520

Internal specification for cycle `N=1`, task `AlexeyShirshov/nextorm#520`, plan revision `r2`. This records process defects identified by the ACT retrospective; it does not alter the accepted #520 result. Public documentation does not link to this internal spec.

## 520-PROOF-HANDOFF

- **Stable key:** `520-PROOF-HANDOFF`.
- **Symptom:** Aggregate counts and incomplete writer-to-case evidence left mandatory claims unverified and required a consolidated re-gather. The initial green suites did not exercise two synthesized junction writers under global registration, although the plan required coverage of every first-publication route.
- **Root cause:** The retrospective identifies the handoff’s writer-to-case evidence as incomplete: the actual first-publication writers were not each mapped to a cold-publication, hit, and rebuild oracle, including internal synthesized types reachable through the public global registration overload. The plan’s route-coverage requirement was correct; the proof packaging did not bind it to executable cases.
- **Effect on attempts/evidence:** The re-gather exposed the gap while preserving `n=1`. The junction probe then moved from two failures out of three on the unfixed candidate to three passes on the final candidate; the application-junction case had passed both times and was a proof gap, not another product defect. The corrected product defect `520-JUNCTION-PUBLICATION-BYPASS` is separate and is recorded in the item defect history.
- **Evidence pointers:** `.pdca/issue-520/rv1/item-plan-r2.md:33–42`; `.pdca/issue-520/rv1/attempts/1/check-r1-n2.md:28–38`; `.pdca/issue-520/rv1/attempts/2/check-recheck1.md:26–30`; `.pdca/issue-520/rv1/attempts/2/check-recheck2.md:18,23,29–35`.
- **Prevention:** Map each actual cache writer to executable cold-publication, hit, and rebuild oracles before handoff, including internal types reachable through a public global registration; keep product-defect findings distinct from proof gaps.

## 520-PRODUCT-DIFF-PACKAGING

- **Stable key:** `520-PRODUCT-DIFF-PACKAGING`.
- **Symptom:** The handoff lists product diff copies in `.pdca` despite the inline receipt-only rule.
- **Root cause:** The retrospective reports packaging copied candidate diffs into evidence storage instead of relying on an in-place identity receipt with run logs and targeted observations. A more specific cause is not established in the report.
- **Effect on attempts/evidence:** Confirmed, low-severity, non-blocking packaging deviation. The identity receipt and run evidence suffice; the retrospective did not inspect the diff copies, and no cleanup is requested here.
- **Evidence pointers:** Retrospective handoff `.pdca/issue-520/rv1/check-handoff-r1-n2-retrospective.md:44–48,320`; item status §Changed files and the attempt-2 identity/diff receipt paths referenced there.
- **Prevention:** Future handoffs use an in-place identity receipt (candidate path, branch, base, relevant logs and targeted observations) and do not copy product diffs under `.pdca/**`.

## 520-STATUS-DRIFT

- **Stable key:** `520-STATUS-DRIFT`.
- **Symptom:** The current ACT state and accepted CHECK coexist with stale PLAN and “no accepted CHECK” wording in the item status; the `11:05Z` DO completion timestamp also postdates the recorded CHECK sequence.
- **Root cause:** The retrospective identifies status-field drift across phase transitions; the report does not establish a more specific cause for the timestamp discrepancy.
- **Effect on attempts/evidence:** Low-severity, non-blocking status inconsistency. Historical entries remain valid as history; only current fields need reconciliation in final ACT. The timestamp discrepancy remains unresolved unless existing records establish the correct time.
- **Evidence pointers:** `.pdca/status/issue-520-1.md:72–92,124–144`.
- **Prevention:** Reconcile current fields at each phase boundary while preserving historical entries; verify that recorded phase timestamps are consistent with the actual tool clock and run chronology.
