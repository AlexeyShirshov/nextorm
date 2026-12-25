# #512 — PDCA process defects

## 512-MEM-GATE

**Symptom.** The green build for the #512 fix was started at `MemAvailable`
2,565,084 kB, below the required floor of 2,621,440 kB (2.5 GiB). An earlier
reading of 2,642,408 kB was above the floor, but it did not authorize that launch:
the value had dipped below the floor by invocation time. The build itself
succeeded (exit 0, 0 warnings / 0 errors, no OOM).

**Root cause.** The memory floor was not re-checked immediately before that
build-capable invocation. A reading taken earlier in the sequence was treated as
still valid at launch, even though `MemAvailable` had since fallen below the gate.

**Effect.** That build's evidence was inadmissible for acceptance: CHECK rounds
1–3 recorded `512-MEM-GATE` as a confirmed, substantial historical process
violation. A later admitted build — launched at 3,864,672 kB, above the floor,
with the same capped settings (`dotnet build
tests/nextorm.core.tests/nextorm.core.tests.csproj -c Debug
--disable-build-servers -m:2`, exit 0, 0 warnings / 0 errors) — supplied the
usable build evidence. There was no product impact: the candidate code and tests
were unchanged by the violation or by the re-gather; the defect is in process
admission, not in the product. The violation stays in the history without
retroactive exclusion.

**Evidence.** `.pdca/status/issue-512-2.md` §DO result (resource note: 2,642,408 kB
earlier reading dipping to 2,565,084 kB at invocation) and §Defect history
(`512-MEM-GATE`); `.pdca/collection-milestone-1.1.6-r2/items/issue-512/rv1/do1-build-green.log:16–20`;
`.pdca/collection-milestone-1.1.6-r2/items/issue-512/rv1/regather1-build-admitted.log:14–20`;
`.pdca/collection-milestone-1.1.6-r2/items/issue-512/rv1/check-report-3.md` (findings,
`512-MEM-GATE` confirmed as a historical process violation).

**Prevention.** The immediate `MemAvailable` reading — taken immediately before
the build-capable command — controls whether the command starts, and that reading
is recorded alongside the build result. Start only at ≥2,621,440 kB; below the
gate, wait or report instead of launching. An earlier above-floor reading never
authorizes a later launch.
