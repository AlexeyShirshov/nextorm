# #501 — PDCA process defects

## `501-PROC-BUILD-MEMORY-GATE`

**Symptom.** Two candidate builds for the #501 fix were started below the
repository build memory gate: `MemAvailable` was **2,016,500 kB** (`green-build`)
and **2,245,404 kB** (`final-build`) instead of the required **≥2,621,440 kB**
(2.5 GiB) immediately before a build-capable `dotnet` invocation. Both builds
completed successfully (exit 0, 0 warnings / 0 errors), but a successful exit
does not cure the gate violation — the rule is a launch condition, not an
outcome condition.

**Root cause.** The memory gate was not enforced immediately before those
incremental build-capable invocations: builds were launched on the strength of
earlier compliant measurements (and of the builds being incremental) instead of
re-measuring `MemAvailable` and the capped build settings
(`DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0`,
`--disable-build-servers -m:2`) at the moment of each launch.

**Effect on the cycle.** The first (non-compliant) build evidence was invalid
as gate-compliant evidence and had to be replaced: later compliant builds
supplied the acceptance build evidence (RED/GREEN builds in the re-gathers ran
at/above the gate). No product impact: the accepted candidate bytes were
unaffected, no counter or attempt changed, and CHECK round 3 accepted the item
on the compliant evidence while keeping this finding as a confirmed
high-severity historical process finding. Counters for the cycle stayed
`N=2`, `r=1`, `n=1/3`.

**Evidence.**

- `.pdca/status/issue-501-2.md` §DO result (GREEN build deviation recorded:
  2,016,500 kB and 2,245,404 kB vs the 2,621,440 kB gate) and §Defect history
  (key `501-PROC-BUILD-MEMORY-GATE`).
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/check-report-3.md`
  (findings: high, `confirmed`, historical — memory-gate violation; keep the
  finding and carry the process defect into a separate internal specification).
- `.pdca/collection-milestone-1.1.6-r2/items/issue-501/rv1/regather1-sqlite-live-proof.md`
  (later builds recorded with gate-compliant `MemAvailable` measurements).

**Prevention.** Immediately before **every** build-capable `dotnet` invocation
(including incremental builds and `dotnet test` / `dotnet run` without
`--no-build`): read `MemAvailable` from `/proc/meminfo`, record the measured
value with the run, and start only if it is at least 2,621,440 kB. Below the
gate, wait for memory to recover or report the measured amount — never start
the build. A successful build exit never retroactively cures a launch below
the gate; such evidence must be replaced by a compliant run.
