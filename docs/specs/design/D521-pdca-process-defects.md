# D521 — PDCA process defects for issue #521

Internal specification for cycle `N=1`, task `AlexeyShirshov/nextorm#521`, plan revision `r1`. This records process defects identified by the ACT retrospective; it does not alter the accepted #521 result. Public documentation does not link to this internal spec.

## 521-PROOF-DISCRIMINATION

- **Stable key:** `521-PROOF-DISCRIMINATION`.
- **Symptom:** Early probes could pass without testing the required distinction: a wrapper hid the native runtime type in the `IEnumerable<T>` DML cases, a public API comparison could not detect translator changes, and two forwarder comparisons reduced overload identity to name/count or name/arity.
- **Root cause:** The retrospective identifies the evidence design as under-discriminating for the claims it was meant to support; a more specific cause is not established in the report.
- **Effect on attempts/evidence:** Major blocking proof defect, now resolved. Resolution came from passing the same unwrapped query under the relevant static types, comparing executable anchor/candidate cases (19 cases: 10 unchanged, 9 within the authorized scope), and mapping all 18 retired signatures to old and candidate MethodDefs and executed consumer MemberRefs. The re-gathers repaired proof, not product code; no attempt was consumed.
- **Evidence pointers:** `.pdca/issue-521/rv1/attempts/1/check-recheck2.md:15–18`; `.pdca/issue-521/rv1/attempts/1/check-recheck3.md:18–34`; `.pdca/issue-521/rv1/attempts/1/check-recheck4.md:18–20,28–31`.
- **Prevention:** Define what the evidence must distinguish before writing the probe; carry full identities through the final comparison and reuse valid executions.

## 521-STALE-BINARY

- **Stable key:** `521-STALE-BINARY`.
- **Symptom:** A `--no-build` run failed 8 of 16 tests on a stale artifact; the matching integration rebuild passed 16/16. Separately, two build timeouts and a compiler OOM occurred.
- **Root cause:** The retrospective identifies the failed run as a stale-binary provenance defect and the timeouts/OOM as resource failures; it does not establish a more specific underlying cause.
- **Effect on attempts/evidence:** Moderate, resolved. Both logs were retained; the matching rebuild produced the valid 16/16 result. The authorized small harness compiled the unchanged probes against the same candidate projects and supplied live evidence without claiming a full integration-suite run.
- **Evidence pointers:** `.pdca/issue-521/rv1/do-handoff-r1-n1.md:39–56`; `.pdca/issue-521/rv1/attempts/1/check-r1-n1.md:38`; `.pdca/issue-521/rv1/attempts/1/521-probe-receipts.md:3–7`.
- **Prevention:** Bind an artifact to the candidate before interpreting a `--no-build` result; for future lanes, coordinate memory-heavy builds as well as provider runs.

## 521-STATUS-TRACE

- **Stable key:** `521-STATUS-TRACE`.
- **Symptom:** Transport failures and step-limit interruptions did not consume attempts, and preserved checkpoints/primary fallback allowed work to resume. However, the status record places the `10:35Z` primary completion before the `06:55Z` dependent gather and retains a round-4 “CHECK … not yet run” note after recording PASS.
- **Root cause:** The retrospective reports status trace inconsistency across recovery notes; the timestamp cause is unknown, and the record explicitly states it is not evidence of counter drift.
- **Effect on attempts/evidence:** Minor, record follow-up. Historical notes remain valid as history; current state requires separate reconciliation in final ACT.
- **Evidence pointers:** `.pdca/status/issue-521-1.md:50–58,95–110`; retrospective handoff `.pdca/issue-521/rv1/check-handoff-r1-n1-retrospective.md:340–346`.
- **Prevention:** Record the interrupted action and round, the last completed step, and the authoritative current state separately from historical notes.
