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

## `s03-evidence-packaging` — candidate diff copied into `.pdca/**` evidence

- **Symptom:** the S03 DO result in the campaign status recorded the
  candidate's product diff as a saved artefact under the evidence root
  (`.pdca/issue-454-aot-warnings/rv1/s03-candidate-src-tests.diff`, sha256
  `93ae4f01…`). The base handoff contract (`pdca/references/handoff.md:45–48`)
  states that evidence must persist primary logs/results, not copies or diffs
  of changed files; CHECK (`check-s03-r1-not-accepted.md`, finding
  `s03-evidence-packaging`) did not read the saved diff and judged the
  candidate from its identifier (HEAD + diff sha256) and primary logs, which
  were sufficient to identify and verify the frozen candidate.
- **Root cause:** "freeze the candidate identity" was implemented as "save
  the diff bytes as an evidence file" instead of recording the identity
  (hash + primary logs) in the status/packet. The diff file is redundant
  with `git diff` on the preserved tree and invites CHECK to treat a
  `.pdca/**` copy as evidence, contrary to the evidence contract.
- **Effect on the step/attempts:** non-blocking process defect, `confirmed`
  by CHECK r1. No product attempt was opened for it and the measurement was
  not repeated; it is recorded here and in the status defect history, and
  closed by this record. The candidate identity remains the recorded sha256
  plus the primary logs (recovery independently re-verified the live
  `git diff` hash matches).
- **Evidence pointers:** status S03 `#### DO result` / `#### Changed files`
  (candidate diff entry, sha256 `93ae4f01d834618463427898f7c7409fd7b05c57b74a8674673ffbe33c63aa47`);
  CHECK report `.pdca/issue-454-aot-warnings/rv1/check-s03-r1-not-accepted.md`
  (finding `s03-evidence-packaging`); contract
  `pdca/references/handoff.md:45–48`.
- **Prevention measure:** frozen-candidate identity is recorded as
  **identifier + hash + primary evidence pointers** (status and CHECK
  packet), never as a saved copy/diff of product files under `.pdca/**`.
  If a diff is needed for review it stays scratch outside the evidence
  root or is regenerated from the preserved tree; CHECK binds to the hash
  and primary logs.

## `s03-run-log-overwrite` — first-attempt probe logs overwritten by the corrected rerun

- **Symptom:** in S03 re-gather round 1 the first MariaDB/native probe
  attempt restored upstream `nextorm 1.1.7` packages from the global NuGet
  cache (the harness had not set an isolated `NUGET_PACKAGES`), crashed in
  NativeAOT inside the old reflective code, and the corrected reruns
  (isolated candidate feed) were written to the **same log paths**
  (`s03-r1-probe-publish-native.log`, `s03-r1-probe-jit-mariadb.log`,
  `s03-r1-probe-native-mariadb.log`, `s03-r1-probe-native-sqlite.log`),
  overwriting the first-attempt logs. CHECK r2 confirmed this as finding
  `s03-run-log-overwrite` (handoff:881 / status record of the overwrite);
  the first-attempt primary logs are **lost** — no surviving receipt of the
  original failed runs exists in the evidence root.
- **Root cause:** per-run logs were named by probe/provider only, with no
  attempt distinction, and the harness opens logs with truncation; a
  corrected rerun therefore destroyed the evidence of the invalidated run
  instead of archiving it beside the replacement. Run-condition facts
  (memory cap, timeout) also lived only in console output, not in the
  persisted logs.
- **Effect on the step/attempts:** non-blocking process defect, `confirmed`
  by CHECK r2. The lost first-attempt run is **not** regression evidence
  and **not** a red control (it measured upstream packages, not the
  candidate); the cost was one bounded re-gather round 2 repeating only
  the two affected probes with recorded limits and hashed package
  provenance, instead of recovering receipts. No warning measurement,
  build or other provider was repeated; no product attempt was opened.
- **Evidence pointers:** CHECK report
  `.pdca/issue-454-aot-warnings/rv1/check-s03-r2-not-accepted.md`
  (finding `s03-run-log-overwrite`); round-1 packet
  `.pdca/issue-454-aot-warnings/rv1/check-handoff-s03-r2.md` (records the
  discarded first restore and the overwrite); round-2 immutable logs
  `s03-r2-probe-*.log` + `s03-r2-run-receipts.log` +
  `s03-r2-package-receipt.log` (superseding runs on the unchanged
  candidate).
- **Prevention measure:** **immutable per-run logs** — every run gets its
  own new log path (round/attempt-labelled, e.g. `s03-r2-probe-*.log`);
  a corrected rerun never overwrites an earlier log, and run conditions
  (memory cap, wall-clock timeout, env keys, package source/hashes) are
  written into the persisted log/receipt at run time, not left in console
  output.
