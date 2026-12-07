# INT-PROC-03 — INT-C4 re-gather exercised fresh RETURNING instances instead of the requested one

Internal record for PDCA participants on #451, cycle `N=3`, revision `r=1`, attempt `n=2/3`. This is a
separate process record outside the frozen product candidate. It does not change the criteria, the
candidate, the CHECK verdict or the N1/N2 records, and it does not claim a product, test or tooling
fix. It documents a confirmed process issue: the `INT-C4` re-gather did not exercise the same
`RETURNING` instance that the CHECK requested.

## Key

`INT-PROC-03` — the `INT-C4` re-gather created a fresh builder, source and `Returning(...)` expression
for every execution instead of repeating one public `RETURNING` instance on the same context.

## Observed symptom

The `INT-C4` CHECK request asked to repeat execution of one public `RETURNING` on one context while
`Select` changed `allow → deny → allow`, and to record the handler calls, source enumeration and DB
effects separately for each execution. The request is in the CHECK report
`report-f2ca3d92…`, line 14.

The later independent CHECK `report-8f5ad440…` establishes that the probe did not exercise the same
`RETURNING` instance. Before each `ToList()`, the probe constructs a new builder, a new source and a
new `Returning(...)` expression:

```csharp
// attempts/2/intc4-probe/Program.cs:179–192,228–238 (abridged)
rows = context.CreateBulkInsertBuilder<AccessBulkRow>(...)
    .Values(source)
    .Returning(row => row.Id)
    .ToList();
```

The recorded result therefore covers **three fresh builders on one context**, not the requested
repeated execution of one `RETURNING` instance. The final probe run exited `0` with the observed
sequence `1 → 1 → 2` rows, six fresh decisions and zero source reads/commands on denial; those facts
are correct for what was exercised, but they answer a different question. `INT-C4` remains
`unverified` on the requested observation.

The first probe run exited `2` because the scratch assertions expected a different returned key and a
connection re-open on the third execution. That expectation error is preserved, and its correction did
not change how the builder/source/`Returning` expression is created.

The later CHECK also records a separate audit uncertainty about the mutating CTE authorization order.
That is the audit's `INT-C3` observation, not this process issue; it remains `unverified` and is not a
confirmed product defect.

## Cause and uncertainty

**Established root cause:** the probe source creates a fresh builder, source and `Returning(...)`
expression before every execution (`attempts/2/intc4-probe/Program.cs:179–192,228–238`). The executed
object graph is therefore different on each call, so the requested same-instance repetition was never
exercised.

**Unknown deeper cause:** why the probe was written with fresh instances is not established by the
available records. The request wording, the author's interpretation, an implementation choice and a
missing pre-return review are all consistent with the evidence; do not infer one of them without
evidence. The first run's expectation error is not the cause: its correction did not change the object
creation.

## Effect

- `INT-C4` remains `unverified` on the exact requested observation. The probe evidence applies only to
  fresh `RETURNING` builders on one context; it neither proves nor refutes grant reuse on a repeated
  same-instance execution.
- No product defect is established. The audit's grant-locality observations are advisory; the CHECK
  describes the probe/request mismatch as a high-confidence process finding, not product reuse of the
  grant.
- Both `INT-C3` and `INT-C4` re-gathers in revision `r=1` are spent. The CHECK does not permit a second
  re-gather or a transition under Recovery; no new DO attempt is established. Counters, candidate and
  verdict are unchanged, and no acceptance, autocommit or #451 close is authorized.
- This record adds no test, criterion, attempt, revision or verdict. It documents process evidence only.

## Evidence pointers

- Initial `INT-C4` CHECK request: [CHECK `report-f2ca3d92…`](../../../.pdca/issue-451-interceptor-3/rv1/report-f2ca3d92ead6764a7cc102935a153ae1fa3dff261b15251ef9d96bcaa2ee4275.md),
  line 14. Pin:
  `{"path": ".pdca/issue-451-interceptor-3/rv1/report-f2ca3d92ead6764a7cc102935a153ae1fa3dff261b15251ef9d96bcaa2ee4275.md", "sha256": "f2ca3d92ead6764a7cc102935a153ae1fa3dff261b15251ef9d96bcaa2ee4275"}`.
- Later CHECK confirming the mismatch: [CHECK `report-8f5ad440…`](../../../.pdca/issue-451-interceptor-3/rv1/report-8f5ad44078e4b7d0b15c59350bf14cb83ff8be9d97c1b607bfebb667fa175cc9.md),
  lines 1, 8, 12 and 14. Pin:
  `{"path": ".pdca/issue-451-interceptor-3/rv1/report-8f5ad44078e4b7d0b15c59350bf14cb83ff8be9d97c1b607bfebb667fa175cc9.md", "sha256": "8f5ad44078e4b7d0b15c59350bf14cb83ff8be9d97c1b607bfebb667fa175cc9"}`.
- Probe source: [Program.cs](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-probe/Program.cs),
  lines 179–192 and 228–238 (fresh builder/source/`Returning` per execution).
- Final probe result: [intc4-result.json](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-result.json)
  and [intc4-run-02.log](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-run-02.log)
  (exit 0; fresh-instance evidence).
- First run expectation error (preserved): [intc4-result-01-expectation-fail.json](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-result-01-expectation-fail.json)
  and [intc4-run-01-expectation-fail.log](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-run-01-expectation-fail.log).
- Re-gather reconciliation: [intc4-reconciliation.md](../../../.pdca/issue-451-interceptor-3/rv1/attempts/2/intc4-reconciliation.md).
- Cycle status: [issue-451-interceptor-3.md](../../../.pdca/status/issue-451-interceptor-3.md#defect-history),
  `INT-PROC-03` row.

## Prevention

Before returning a gather, verify that the exercised object(s) match the requested object(s), and
record the verification as a receipt in the evidence:

1. Read the dispatch request literally. If it asks for the **same** builder or **same** `RETURNING`
   instance across executions, construct the builder, source and `Returning(...)` terminal **once** and
   reuse that instance; a run that creates fresh instances is a different scenario and must be labeled
   as such, not returned as the requested evidence.
2. Record a receipt before packaging the gather: requested instance label, exercised instance label, a
   stable object identity/receipt (for example, a per-object label plus a sequence marker in the event
   log), and a `matches` result. The receipt is evidence, not a new test or a new verdict.
3. If the receipt does not match, report the gather as incomplete to the driver and CHECK before
   returning it; do not claim the requested evidence and do not describe fresh-instance observations as
   same-instance proof.
4. Keep the receipt with the run evidence so a later CHECK can verify the object identity without
   rerunning an unrelated gather.

This measure is documented, not implemented in the tooling. It does not change the product candidate,
the criteria, the counters or the CHECK verdict, and it creates no new test or exception to CHECK.
