# Cycle status: issue-561-follow-on-fo1 / cycle 1

## Current state

- task: `issue-561-follow-on-fo1` · form: `incremental` · specialized skill: `pdca-dotnet` + `nextorm-pdca`
- mode: `autonomous`
- cycle: `FO1 / N=1` · revision: `r=1` · attempt: `n=1/3`
- scope: `JoinedReturningProjection.ShapeColumns` only · status path: `.pdca/status/issue-561-follow-on-fo1.md`
- goal: Preserve joined RETURNING behavior and remove the scoped NativeAOT key with a positive net delta.
- phase: `ACT` · record: `completed` · outcome: `blocked / not accepted`
- source: authorized follow-on to `.pdca/status/issue-561-aot-joininto-m2m.md`, not Step 9 · context refs: Step 7 accepted 5/profile, paired 5/5, +17 net; `.pdca/issue-561-joininto/rv1/attempts/s07-n1/s07-accepted-residual-fullkeys.json`
- criteria: FO1-M/R/L/C/P in PLAN r1 below; A1–A4 from `.pdca/issue-561-joininto/rv1/plan-r1.md`.
- Checkpoint: FO1 closed; no successor packet opened. Next continuation is a PLAN-owned boundary decision on the `JoinIntoProjectionFactory.Create` and `JoinIntoStitcher` residuals. This referral does not authorize implementation or create an accepted increment.

## Original task

бери следующую задачу 561

Follow-on authorization: «ок, разрешаю двигаться дальше».

## PLAN record

### r1

`.pdca/issue-561-joininto/rv1/plan-fo1-step1.md`

## Approval record

Not applicable: autonomous mode.

## DO result

Unit `FO1-ShapeColumns`: blocked, no candidate. Complete report: `.pdca/issue-561-joininto/rv1/attempts/fo1-n1/do-report.md`.

## CHECK record

Not run — no candidate.

## ACT record

Completed / closed, blocked / not accepted; zero credit. CHECK not run — no candidate. No candidate established because the reviewed metadata-less shape paths do not furnish guaranteed complete property descriptors. FO1-M removal not delivered; FO1-R/L/C/P unverified. `ShapeColumns` remains open; Step 7 stays paired 5/profile and +17 net. The historical Step 8 outcome and STOP are unchanged. Issue #561 stays In progress.

## Lessons learned

Exact source: `.pdca/issue-561-joininto/rv1/attempts/fo1-n1/retrospective.md`.

```markdown
## FO1 retrospective

Scope: `JoinedReturningProjection.ShapeColumns`; **FO1 / N=1 r=1 n=1/3**.

1. **Metadata flow.** The investigation traced the derived-query and typed read-CTE inputs to the reflection boundary. It did not find an existing guarantee of complete preserved property descriptors for arbitrary projected types. **Next time:** trace the preservation guarantee from each public input through type erasure before treating a helper annotation as a complete solution.
2. **Behavioral equivalence.** The source review distinguished explicit selector members and SQL columns from the full CLR property inventory used for whole-slot expansion. Unselected and inherited properties provide useful distinguishing cases, but the reported examples were source-level reasoning, not observed database failures. **Next time:** account for full-slot membership, filtering and ordering when designing equivalence cases.
3. **Advisory coverage.** The advisory’s descriptor route was conditional, and its scout requests were depth-limited. It referred to three consumers; the subsequent investigation recorded four callers without mapping those counts. This does not establish that a caller was missed, but leaves the advisory’s precise coverage unclear. **Next time:** map advisory terminology explicitly to the caller inventory before relying on its coverage.

**Limits:** CHECK was not run because no candidate existed. No candidate build, publish, test, live parity or benchmark was run; the investigation was not a compiled analyzer reproduction or proof of universal impossibility. No new verification was performed.

**Completion signal:** FO1 retrospective complete.
```

## Revision history

None.

## Defect history

No corrective edit or CHECK finding in FO1. Existing campaign defect history remains in the originating status.

## Changed files

FO1 status, append-only links from originating status, pinned PLAN, investigation, advisory, DO result, retrospective handoff and pinned retrospective. No product or test change.

## Git state

Product `3ada101ddcc731c0fc5edc202e4c48293c9af68b`; bookkeeping HEAD `5a86dc902feb9bea938e38bbc3874c076fc745b0`. FO1 status is untracked; originating status tracked and unstaged, including pre-existing updates. Evidence is local and ignored. No staging, commit, push, merge or rebase.

## Progress log

unknown | PLAN | FO1 N=1 r=1 n=1/3 | plan ready | `.pdca/issue-561-joininto/rv1/plan-fo1-step1.md`
unknown | DO | FO1 N=1 r=1 n=1/3 | DO started on accepted Step 7 seed | Step 7 residual ledger
unknown | DO | FO1 N=1 r=1 n=1/3 | Notice: configured producer `opencode/muse-ember-1.1-free#max` differs from reported `openai/gpt-6.2-sol`; DRIVER authorized continuation, with both distinct from judge `openai/gpt-6.1-terra#max` | corrected dispatch
unknown | DO | FO1 N=1 r=1 n=1/3 | Expert advisory and source trace; no product edit or candidate | `.pdca/issue-561-joininto/rv1/attempts/fo1-n1/investigation.md`
unknown | ACT | FO1 N=1 r=1 n=1/3 | DO → ACT; blocked, zero credit; retrospective pending | `.pdca/issue-561-joininto/rv1/retrospective-handoff-fo1-r1.md`
unknown | ACT | FO1 N=1 r=1 n=1/3 | ACT closed; blocked / not accepted, zero credit, CHECK not run; next is PLAN-owned boundary decision, no packet opened | `.pdca/issue-561-joininto/rv1/attempts/fo1-n1/retrospective.md`
