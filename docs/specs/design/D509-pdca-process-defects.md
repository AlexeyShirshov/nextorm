# D509 — PDCA process defects for issue #509

Internal specification for cycle `N=1`, task `AlexeyShirshov/nextorm#509`, plan revision `r1`. This records process defects identified by the ACT retrospective; it does not alter the accepted #509 result. Public documentation does not link to this internal spec.

## P509-SQLGEN-SUMMARY

- **Stable key:** `P509-SQLGEN-SUMMARY`.
- **Symptom:** An initial SQL-generation summary reported 4/6 although the recorded correction sequence was 2/6 → 5/6 → 6/6.
- **Root cause:** The retrospective identifies the initial count as a reporting defect; a more specific cause is not established in the report.
- **Effect on attempts/evidence:** Minor reporting defect, corrected in the record; the final SQL-generation result was 6/6. The report does not state that an attempt was consumed.
- **Evidence pointers:** `.pdca/issue-509/rv1/attempts/1/check-r1-n1.md:44–48`; `.pdca/issue-509/rv1/attempts/1/test-sqlgen-extremeby-r1-n1-corrective-1.log`; `.pdca/issue-509/rv1/attempts/1/recheck1-server-results.md:7–28`.
- **Prevention:** Reconcile summaries to the individual run receipts and preserve exact selectors, counts, and exits.

## P509-DOC-LINK-SCAN

- **Stable key:** `P509-DOC-LINK-SCAN`.
- **Symptom:** Literal search missed relative targets and root `readme.md`; the broader line scanner included the inputs but missed wrapped Markdown destinations and YAML sequence links.
- **Root cause:** The earlier scans were not sufficiently format-aware and lacked known-positive fixtures for those destination forms.
- **Effect on attempts/evidence:** Blocking proof defect, resolved by a parser cross-check on the same 231 inputs; it checked 7,186 destinations, passed fixtures for both blind spots, and found no forbidden targets.
- **Evidence pointers:** `.pdca/issue-509/rv1/attempts/1/check-recheck1.md:25,32`; `.pdca/issue-509/rv1/attempts/1/recheck2-public-link-coverage-final2.md:9–18`; `.pdca/issue-509/rv1/attempts/1/recheck3-public-link-parser-crosscheck.md:5–21`.
- **Prevention:** Use format-aware target resolution with known-positive fixtures from the start; verify target coverage, not only input-file coverage.

## P509-CHECK-RETURN-MISSING

- **Stable key:** `P509-CHECK-RETURN-MISSING`.
- **Symptom:** The recheck1 CHECK return was initially missing from durable records when preparing the next handoff; the recheck2 scan was a DO artifact, not a CHECK report.
- **Root cause:** The raw CHECK return had not been persisted and recorded before the subsequent dispatch.
- **Effect on attempts/evidence:** Temporary handoff blocker, resolved when recheck1 was restored verbatim. No CHECK report was fabricated for recheck2.
- **Evidence pointers:** `.pdca/status/issue-509-1.md:99–106`; `.pdca/issue-509/rv1/attempts/1/check-recheck1.md`; `.pdca/issue-509/rv1/attempts/1/recheck2-public-link-coverage-final2.md`.
- **Prevention:** Persist each raw phase return and record it before dispatching a subsequent phase; distinguish evidence-only DO artifacts from CHECK reports.

## P509-STALE-CHECK-ROUTE

- **Stable key:** `P509-STALE-CHECK-ROUTE`.
- **Symptom:** The accepted recheck3 report's opening and C-4 row close the parser-scan gap, while its findings still contain the superseded scan request.
- **Root cause:** The report retained the earlier requested route in its findings after later evidence closed the gap.
- **Effect on attempts/evidence:** Nonblocking reporting defect; it did not change the recorded acceptance or authorize another scan.
- **Evidence pointers:** `.pdca/issue-509/rv1/attempts/1/check-recheck3.md:3–5,23,30–32`.
- **Prevention:** Preserve raw reports, but in status/dispatch records mark superseded instructions as superseded and do not act on them.


