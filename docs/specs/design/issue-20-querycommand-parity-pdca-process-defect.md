# PDCA-SWEEP-VISITED-NOT-COMPARED

This internal record explains why the issue #20 `opening-baseline` measurement exhausted cycle N=2/r1/n=3/3 without acceptance. It records a confirmed process defect in the evidence audit, not a proposed change to `QueryCommand`, the adapter, or the acceptance criteria. Evidence paths below are relative to `.pdca/issue-20-querycommand-parity/rv1/N2/`.

## Symptom and scope

The sweep could record a selector as **visited** even though it had not **compared** that selector with another owner on their shared native domain. A successful sweep therefore established that it processed its input rows and ran its configured comparisons. It did not establish that every relevant ownership intersection was compared.

`BL-PAD-EQUAL-WIDTH` is the separate technical measurement defect: two live owners counted the same native outcome within a matched operand, binding, and reader scope. Its initial witness was the PostgreSQL `bpchar` equal-logical-width branch (`canonical-joined-population-r167.tsv:2582–2583`). The recurrence key covers the same ownership pattern, even when a later witness is not an equal-width call. Neither key demonstrates a product or adapter defect.

## Evidence and effect

| Attempt | What was compared or skipped | Observed effect |
| --- | --- | --- |
| n2 | `attempts/n2/correct-baseline-r168.py:90–105` compares r140 column recipes. At lines 136–138 the r139 branch retains a fixed growth/binding label without comparing the typed left/right results for the bound-width empty-fill slice. | The first fix corrected PostgreSQL `bpchar`, but CHECK rejected two remaining same-backend intersections: MySQL yields `""` and MariaDB yields SQL `NULL` in both directions at each replayed width (4 and 5). See `attempts/n2/padding-same-defect-sweep-r168.tsv:40,43,46,49`, `probe-mysql-r139.log:6–9,16–19,24`, and `probe-maria-r139.log:6–9,16–19,24`. |
| n3 | `attempts/n3/reconcile-padding-intersections-r169.py:137–165` transports active selectors, but its exact-result assertions replay the r139/r140 matrix; `effective-fixed` selectors can remain active without a matching peer comparison. | The second fix consolidated the r139 peers (`attempts/n3/padding-owner-migrations-r169.tsv:2–5`). CHECK still found two owners for MySQL `LPAD` and `RPAD` on `abcd` at width 2: both return the prefix `ab` before the directional fill branch. See `attempts/n3/active-padding-predicate-sweep-r169.tsv:9,11` and `mysql-pad-r144.c.txt:2694–2707,2739–2751,2792–2806,2943–2956`. |

The evidenced root cause is a coverage gap in the comparison method: the operands of the comparison came from selected evidence families, while the sweep inventory covered more active selectors. A selector disposition alone did not require a peer comparison or a reason that no comparable peer existed. Both correction audits completed, but independent CHECK found another instance of the technical defect after each fix. After the third `not accepted` verdict and mandatory escalation, the cycle exhausted its attempt budget without an accepted baseline.

## Prevention

For a future authorized semantic-ownership audit:

1. Inventory live selectors and derive comparable intersections from their admitted backend, operands, binding origin, native result type, reader, and consumer. Include fixed, replayed, and generic guards; do not use an owner label or evidence-family tag as a substitute for a discriminator.
2. Record a disposition for each comparable intersection: one live owner on the common guard, a concrete observable difference with disjoint guards, an evidenced exclusion, or **unverified**. An inventory row is **visited**; an intersection is **compared** only when the audit records that disposition and its proof.
3. Recheck the live owner assignments after subtracting any shared guard from directional complements. Make the comparison report identify any admitted overlap it could not resolve. Report inventory coverage and comparison coverage separately; neither a successful exit nor owner-label arithmetic overrides a missing comparison.

## Proof limits

The final audit enumerated 216 prior active padding selectors and compared 90 fixed pairs: 57 common outcomes, 32 distinguishable outcomes, and one native refusal (`attempts/n3/reconcile-padding-intersections-r169.log:1–2`). Those numbers describe the audit that ran, not exhaustive semantic coverage. The independent findings establish the named intersections on their recorded guards; they do not justify extrapolating to other backends, binding origins, or all padding behavior. The final 2,308 labels are not an accepted denominator, and no corrected total follows by subtraction.

The [pinned retrospective](../../../.pdca/issue-20-querycommand-parity/rv1/N2/attempts/n3/report-9c384e1cfe7659cab9394b8b08bc675bdd444851f58aa2d946e202f5bd604838.md) does not establish that parallel execution or a different work order would have changed the outcome. This record introduces no new check, implementation work, or revised criteria. `incomplete/STOP` applies only to this opening-baseline cycle; the campaign remains paused, with no general feasibility conclusion.
