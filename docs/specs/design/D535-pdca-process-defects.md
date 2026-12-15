# D535 — PDCA process defects (issue #535, cycles N=1..N=3)

Internal process record. Product defects are tracked on GitHub issues; this file
records only confirmed PDCA process defects observed during the #535 cycles.
Related skill-side tracking: https://github.com/AlexeyShirshov/skills/issues/9

Closed cycle records (immutable evidence): `.pdca/status/535.md` (N=1 STOP),
`.pdca/status/535-2.md` (N=2 STOP). Current cycle: `.pdca/status/535-3.md` (N=3).

## D535-PDCA-ESC-01 — no registered intermediate escalation between cycle2 n=2 and n=3

- Symptom: the N=2 status record moves from attempt n=2
  (`.pdca/status/535-2.md:74`) directly to attempt n=3 (`:108`) with corrective
  fixes, without a registered intermediate escalation receipt between them. The
  mandatory escalate disposition appears only after CHECK n=3
  (`.pdca/status/535-2.md:124`).
- Root cause: not established in the records; no cause is asserted here.
- Effect: n=3 repeated the local-fix direction (construction-body elimination)
  while the confirmed physical counterexample (skeleton and navigation double
  entries) survived, consuming the last attempt of the cycle.
- Evidence: `.pdca/status/535-2.md:74` (n=2 frozen), `:100-104` (rg3 round,
  counters unchanged), `:108` (n=3 complete), `:124` (escalate after CHECK).
- Prevention: when a physical counterexample persists after an attempt, register
  the escalation (question, evidence, attempted routes) in the status file
  before opening the next attempt; do not spend the final attempt on the same
  direction without it.

## D535-PDCA-POS-01 — incomplete position matching (reference-based counting)

- Symptom: early visit counting was per expression reference, so shared-instance
  occurrences (sources/12+15, sources/20+21, select/4,7,8) and wrapper/declaration
  positions were unmatched or conflated with processing entries until the later
  rg rounds introduced occurrence-mapped per-position tables.
- Root cause (established): the counter oracle keyed entries by node reference
  instead of authored occurrence path, so mark/emit/declaration events could not
  be distinguished from actual processing entries on the same instance.
- Effect: repeated disputes over whether positions 17/18, 15/21 were skipped,
  repeated, or wrapper-only; C03 closure required per-position rg3/rg1 rounds
  (`.pdca/status/535-2.md:66`, `:90`, `:97`, `:102`).
- Evidence: `.pdca/status/535-2.md:66` (6 previously unmatched resolved),
  `:97` (entry-point-tagged trace), `:102` (occurrence mapping without reference
  dedup); `.pdca/535/rv1/cycle2/attempts/n3/physical-visits-n3.json`.
- Prevention: build the occurrence-mapped oracle (actual processing entries
  before consumption filters; mark/emit/created kept separate) and capture the
  red trace before implementing fixes in this area.

## D535-PDCA-LOG-01 — incomplete logs and missing probe receipts

- Symptom: cycle2 n=3 run receipts referenced missing `probe-on`/`probe-off`
  logs and an empty `probe-run.log` under `attempts/n3/logs`, contributing to
  C05 `unverified` at CHECK (`.pdca/status/535-2.md:124`, `:138`).
- Root cause (established): receipts were written from intended run records
  rather than verified against persisted log files under `evidence_root`.
- Effect: evidence binding (C05) could not be established from receipts alone;
  recovery was recorded as unverified without rerun.
- Evidence: `.pdca/status/535-2.md:124` (missing probe-on/off.log refs, empty
  probe-run.log), `:138` (C05 unverified on receipts); correction round at
  `:92` shows the append-only recovery pattern used for n=2.
- Prevention: generate run receipts from the actual persisted logs (existence,
  non-empty, exit status, dll hash) and read them back before freezing a
  candidate; keep full logs under the cycle `evidence_root`, never only in
  scratch outside `.pdca/`.
