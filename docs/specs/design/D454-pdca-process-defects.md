# D454 — PDCA process defects (issue #454 campaign)

Internal defect register for process defects found by PDCA cycles in this
campaign (repo AGENTS.md: process defects get their own spec under
`docs/specs/design/`; the campaign status `#### Defect history` carries the
key and a link here). Product defects do not belong in this file.

## `s02-commit-order` — candidate commit before CHECK vs auto-commit only after acceptance

- **Symptom:** two preserved contract texts prescribe incompatible commit
  order for the same step candidate. The campaign-level plan text
  (`.pdca/issue-454-aot-warnings/rv1/plan-r1.md:46`) requires a Git commit
  **before** CHECK so the candidate is identifiable, while the step plan
  (`.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md:17,33`) allows
  auto-commit **only of the accepted increment**. The S02 DO followed the
  plan-level text and committed commit `2ac4b606…` before CHECK; CHECK then
  had to return `CHECK → PLAN` for the contract contradiction (status
  `.pdca/status/issue-454-aot-warnings-1.md:276,310–311` record the early
  commit and the transition).
- **Root cause:** "candidate must be immutable and uniquely identifiable
  before CHECK" was turned into "candidate must be committed before CHECK".
  Identifiability does not require a commit (a frozen tree/diff identity is
  sufficient), and PLAN texts at two levels (campaign plan vs step plan)
  were not reconciled before DO dispatch.
- **Effect on the step/attempts:** the S02 candidate was committed under
  r1's order, then CHECK (`not accepted`, r1) blocked on the contradiction;
  PLAN issued a substantive revision r1 → r2
  (`.pdca/issue-454-aot-warnings/rv1/plan-r2-s02-commit-order.md`), the
  attempt counter reset per revision rules (N=2 · S02 · r=2 · n=1/3), and
  the step needed a consolidated evidence re-gather round instead of a
  direct verdict. No product behavior was affected; the cost is process
  churn and a retained-but-not-accepted candidate commit.
- **Evidence pointers:** `.pdca/issue-454-aot-warnings/rv1/plan-r1.md:46`
  (pre-CHECK commit requirement) vs
  `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md:17,33` (auto-commit only
  accepted increment; a verified limitation does not authorize committing a
  rejected candidate); CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s02-r1-not-accepted.md`
  (finding `s02-commit-order`); campaign status
  `.pdca/status/issue-454-aot-warnings-1.md:276,310–311`.
- **Prevention measure:** one campaign-wide rule — **acceptance before
  auto-commit**. Before CHECK the candidate is frozen and identified by a
  tree/diff identity, not by a commit; auto-commit happens only after a
  positive independent CHECK and credit, only in the authorized worktree/
  branch, and only for accepted paths (ACT status updates are committed
  after they are made). `not accepted` authorizes no commit of the result
  or of the status-as-accepted. When a campaign plan and a step plan both
  touch commit order, PLAN must reconcile them into this single rule before
  dispatch. Frozen r1 records and skills are not edited retroactively.
