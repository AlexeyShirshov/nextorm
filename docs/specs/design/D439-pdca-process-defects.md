# #505 — PDCA process defects

## `505-MEMGATE`

**Symptom.** One candidate probe — a build-capable run in bounded
re-gather round 1 of item #505 — started at `MemAvailable` **2,583,764 kB**,
below the repository build memory floor of **2,621,440 kB** (2.5 GiB) that
must hold immediately before a build-capable `dotnet` invocation. The
failure mode observed in that run was not memory-caused per the logs: the
run completed and produced its findings, but a completed run below the
floor does not cure the gate violation — the rule is a launch precondition,
not an outcome condition.

**Root cause.** The memory floor was not bound as a launch precondition for
that probe invocation: the run was started without the immediate
`MemAvailable` reading (re-measured at the moment of launch and recorded
with the run) gating the launch. Earlier resource waits and compliant
measurements elsewhere in the cycle did not substitute for the
per-invocation check.

**Effect on attempts/cycles.** That run's evidence was inadmissible as
gate-compliant evidence and could not be relied on for the gate-compliant
record; later compliant reruns (every build-capable start in the corrective
round at/above the floor, 3,668,636–5,853,792 kB, and the recorded round-2
re-runs) supplied the evidence the accepted candidate stands on. No product
impact: the accepted candidate bytes were unaffected, no counter or attempt
changed (`N=2`, `r=1`, `n=2/3`), and CHECK round 3 accepted the item on the
compliant evidence while this finding stands as a confirmed process defect.

**Evidence.**

- `.pdca/status/issue-505-2.md` §Defect history (key `505-MEMGATE`) and
  §Progress log (2026-12-11T11:52:09Z: one candidate probe run started
  below the memory gate, 2583764 kB, disclosed).
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/regather-round1.md`
  (round-1 disclosure of the below-gate start).
- `.pdca/collection-milestone-1.1.6-r2/items/issue-505/rv1/corrective-round.md`
  (corrective-round build-capable starts recorded at/above the gate).

**Prevention.** Bind the immediate `MemAvailable` reading to the run record
and prevent launch below the floor: immediately before **every**
build-capable `dotnet` invocation (including probes and incremental
builds, and `dotnet test` / `dotnet run` without `--no-build`), read
`MemAvailable` from `/proc/meminfo`, record the measured value with the
run's argv/caps in its log, and start only if it is at least 2,621,440 kB.
Below the floor, wait for memory to recover or report the measured amount —
never launch. A successful exit never retroactively cures a launch below
the floor; such evidence must be replaced by a compliant rerun.
