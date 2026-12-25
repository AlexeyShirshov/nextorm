# D511 — PDCA process defects for issue #511

Internal specification for cycle `N=1`, task `AlexeyShirshov/nextorm#511`, plan revision `r1`. This records process defects identified by the ACT retrospective; it does not alter the accepted #511 result. Public documentation does not link to this internal spec.

## P511-CHECK-RAW

- **Stable key:** `P511-CHECK-RAW`.
- **Symptom:** The raw recheck1 CHECK report is absent from durable evidence; the later handoff records its outcome but only as a summary, not the matrix and findings.
- **Root cause:** The raw CHECK return was not persisted before the follow-up dispatch; the report existed only inline in the dispatch exchange.
- **Effect on attempts/evidence:** The intermediate CHECK matrix and findings cannot be read from durable evidence, and the later summary cannot substitute for them. The records also cannot establish the exact intermediate CHECK rationale or the interruption mechanics.
- **Evidence pointers:** `check-handoff-r1-n1-recheck2.md:595–598`; item §CHECK record history in `.pdca/status/issue-511-1.md`; persisted initial report `.pdca/issue-511/rv1/attempts/1/check-r1-n1.md`.
- **Prevention:** Persist each raw CHECK return verbatim in the item evidence before dispatching any follow-up. Preserve the original when available; do not reconstruct a missing raw report from a summary.

## P511-EVIDENCE-SCOPE

- **Stable key:** `P511-EVIDENCE-SCOPE`.
- **Symptom:** The first handoff did not distinguish several missing semantic assertions from covered cases; later, a guide-only literal `docs/specs` scan did not cover all published documentation roots.
- **Root cause:** Evidence packaging summarized coverage instead of binding each missing assertion to a case-specific receipt, and the documentation scan was scoped to the guides rather than derived from the published roots.
- **Effect on attempts/evidence:** Additional evidence gathers were required (re-gather 1 and re-gather 3). This was a proof-packaging gap, not a defect in the PLAN criteria; no counter or attempt was consumed by the re-gathers.
- **Evidence pointers:** `check-r1-n1.md:14–24`, `51`–`53`; `53-docs-public-link-coverage.md`; `51-setop-boundary-result.txt`.
- **Prevention:** Use case-specific receipts for each claimed or missing assertion and state the actual scan scope. Derive documentation scans from the publishing configuration's roots and exclusions rather than a guide-only literal search.

## P511-DIFF-PACKAGING

- **Stable key:** `P511-DIFF-PACKAGING`.
- **Symptom:** The status and handoffs record staged candidate diffs under `.pdca/**` despite the inline prohibition on copying product diffs there.
- **Root cause:** Packaging copied candidate diffs into evidence storage instead of using an in-place identity receipt with logs and targeted observations.
- **Effect on attempts/evidence:** A confirmed, low-severity packaging deviation. No cleanup is requested here; the accepted candidate identity and evidence remain available.
- **Evidence pointers:** `.pdca/status/issue-511-1.md:39,46,58`; retrospective handoff `.pdca/issue-511/rv1/check-handoff-r1-n1-retrospective.md:51–57,339–341`.
- **Prevention:** Future handoffs use an in-place identity receipt (candidate path, branch, base, relevant logs and targeted observations) and do not copy product diffs under `.pdca/**`.
