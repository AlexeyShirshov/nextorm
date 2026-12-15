# D560 — PDCA process defects (#560 campaign)

One file per campaign per repo rule (AGENTS.md §PDCA: process defects get their own spec).
Source: Step 1 ACT retrospective (`.pdca/issue-560-correlated/rv1/retrospective-s01-r2.md`),
recorded verbatim in the campaign status. Status `#### Defect history` carries keys + link here only.

## D560-INC-01 — incomplete contract handoff at bootstrap

- Symptom: preparation referenced criteria by ID only (`preparation.md:3–6,43–46` vs `plan-r1.md:8–10` ID-only pin); complete canonical r1 PLAN and r1 CHECK reports never reached the executor (status PLAN/CHECK records mark them missing sources).
- Root cause: entry dispatch forwarded a summary pin instead of the complete planner original / exact accessible reference; transport loss point unknown (retrospective: "неизвестно где сбой").
- Effect on attempts/cycles: r1 criteria had to be judged from issue bullets + r2 revision; r1 restore remains an open transport correction; no counter consumed, no verdict forged.
- Evidence: `.pdca/issue-560-correlated/rv1/preparation.md`, `plan-r1.md`, `plan-r2.md`; status `#### PLAN record` r2 transport-correction note, `#### CHECK record`.
- Prevention: before `ready`, persist the complete PLAN (or exact reference) and record the complete outgoing report; summaries are pointers, never sources.

## D560-INC-02 — evidence-only re-gather consumed an attempt counter

- Symptom: first evidence-only re-gather incremented `n` 1/3→2/3 (status history), contrary to the evidence re-gather rule (counters unchanged); the second targeted re-gather already kept `n` equal.
- Root cause: event type (product attempt vs evidence re-gather) and action ID/round were not recorded distinctly at the increment point.
- Effect: one fewer product attempt in reserve; no STOP resulted. Recorded `n=2/3` stands (history not rewritten); reconciliation note added at ACT close.
- Evidence: status Revision history + Progress log (increment at CHECK→DO re-gather entry vs later targeted re-gather entry with `n` unchanged).
- Prevention: record event type + action ID/round for every counter-relevant event; verify `N/r/n` equality for evidence-only re-gathers before writing.

## D560-INC-03 — inconsistent step-boundary state in status

- Symptom: at CHECK→ACT boundary the status simultaneously held ACT/retrospective-ready fields, a stale "recheck not run yet" CHECK record, and a stale "Step 1 DO" phase line.
- Root cause: boundary updates written across several turns/sections without a single reconciling write.
- Effect: continuation point ambiguous to a fresh reader until ACT close reconciled it; no wrong dispatch resulted this cycle.
- Evidence: status lines cited in retrospective (campaign state, checkpoint, CHECK record, step current state at r2/n2 time).
- Prevention: update phase + handoff reference + continuation point in one write; mark superseded points as history, never leave two live continuation points.

## D560-INC-04 — ambiguous future Git boundary rule

- Symptom: standing instructions simultaneously forbid merge/rebase absolutely and permit merge "only at a step boundary" if origin/1.1.7 moves — two readings.
- Root cause: a one-time verification note (primary fetched 1.1.7; no merge needed) was recorded in the same voice as standing policy.
- Effect: none this cycle (1.1.7 did not move; no merge performed). Risk is future misreading as permission.
- Evidence: status Checkpoint primary-verification entry + campaign Constraints line (never push/merge/rebase) vs boundary merge clause.
- Prevention: separate one-time authorizations from standing policy; ref movement is a trigger to re-verify authorization with the planner, not permission itself. Clarified at ACT close: merge/rebase never without explicit per-merge authorization.

## Closure-blocker note (missing sources)

Complete canonical r1 PLAN and r1 CHECK reports remain absent from executor evidence (transport gap, D560-INC-01). This does not block Step 1 ACT closure (acceptance rests on r2 contract + preserved evidence), but the r1 restore stays open until the driver forwards exact originals or references. Never reconstruct.
