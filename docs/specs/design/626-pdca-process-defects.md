# PDCA process defects — #626 (1.2.3-tests)

## PDCA-626-C-COMPAT-SCOPE

- **Key:** `PDCA-626-C-COMPAT-SCOPE`
- **Symptom:** the item PLAN r1 criterion C-COMPAT required that changes relative to the baseline
  "only add tests" (`collection-1.2.3-tests.md:143`: «изменения относительно базы старта только
  добавляют тесты»). During the corrective DO r1/n2 the owner explicitly authorized fixing the
  two confirmed Valkey product defects in `src/nextorm.valkey` («в nextorm? если да — исправляй!»),
  and the candidate `e6fdda7c` therefore contained two src edits. Independent CHECK (recheck n2)
  judged C-COMPAT `unmet` under the literal PLAN r1 wording: the owner permission was confirmed,
  but no recorded reconciliation with the C-COMPAT formulation existed, and green runs did not
  substitute the observation that previous tests were unchanged.
- **Root cause:** the permissible composition of the candidate changed mid-cycle by explicit owner
  input, but the contract was not revised at that moment. The test-only C-COMPAT invariant from
  PLAN r1 and the owner-authorized product fix coexisted without a recorded genuine revision,
  so acceptance had to judge the candidate against a superseded composition rule.
- **Effect on attempts/cycles:** CHECK r1/n2 recorded `C-COMPAT — unmet` for r1 (preserved without
  credit). The planner then issued a genuine revision r=2 scoped to #626 only, permitting exactly
  the two confirmed owner-authorized `nextorm.valkey` fixes while keeping the prohibition on
  changing/deleting/disabling/weakening previous tests and the 16/16 pair threshold.
  Attempt accounting for r2 starts at 1 (genuine new revision); r1 history (n=1, n=2, outgoing
  n=3 dispatch) is preserved unreset in the item status.
- **Evidence:** `.pdca/status/1.2.3-tests-626-1.md` (§PLAN record r1/r2, §CHECK record recheck n2,
  §Revision history, §Defect history), `.pdca/status/collection-1.2.3-tests.md` (§PLAN record r1/r2),
  `.pdca/1.2.3-tests/rv1/items/626/check-report-r1-n2-recheck1.md` (C-COMPAT unmet under r1),
  `.pdca/1.2.3-tests/rv1/items/626/difix/baseline-diff.md` (diff observation 79c26304..HEAD:
  tests only added, src limited to the two valkey files — input for CHECK under r2, not a DO claim).
- **Prevention:** when explicit owner input changes the permissible composition of a candidate
  (e.g. authorizes product fixes inside a tests-only item), record it as a separate planner
  revision before acceptance — never silently extend the old criterion and never patch the skill
  mid-cycle. The unchanged parts of the contract (no weakening of previous tests, thresholds)
  stay binding across the revision.
