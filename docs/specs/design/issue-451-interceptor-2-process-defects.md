# INT-PROC-02 — build memory gate violated before the SQLite test build

Internal record for PDCA participants on #451, cycle `N=2`, revision `r=1`, attempt `n=3/3`. This is a
separate process record outside the frozen product candidate. It does not change the criteria, the
candidate, the CHECK verdict or the N1 record, and it does not claim a product or tooling fix.

## Key

`INT-PROC-02` — mandatory build memory gate violated.

## Observed symptom

Before the SQLite test-project build, the executor recorded `MemAvailable = 2 317 208 kB`. The
repository gate requires at least `2 621 440 kB` immediately before a build-capable command, so the
measured value was `304 232 kB` below the threshold. The build started anyway:

```text
dotnet build tests/nextorm.sqlite.tests/nextorm.sqlite.tests.csproj -c Debug --no-dependencies --no-restore
```

The build exited `0` with 0 warnings and 0 errors in 23.50 s, and no OOM/exit 137 was reported. The
build log records the successful output but not the memory measurement or an explicit process exit
code. See [the attempt summary](../../../.pdca/issue-451-interceptor-2/rv1/attempts/3/attempt-summary.md)
lines 20–23 and 45, and [the build log](../../../.pdca/issue-451-interceptor-2/rv1/attempts/3/build-sqlite-tests-n3.log).

The latest independent CHECK confirmed this as a separate process violation:

- [CHECK `report-f8a88490…`](../../../.pdca/issue-451-interceptor-2/rv1/report-f8a884901f2c9b1ec228937e28b293b8a84ca8f8ce5ff7473b82df17ad616a37.md),
  pin `{"path": ".pdca/issue-451-interceptor-2/rv1/report-f8a884901f2c9b1ec228937e28b293b8a84ca8f8ce5ff7473b82df17ad616a37.md", "sha256": "f8a884901f2c9b1ec228937e28b293b8a84ca8f8ce5ff7473b82df17ad616a37"}`,
  line 14: `MemAvailable = 2 317 208 kB`, on `304 232 kB` below the required `2 621 440 kB`;
  the process violation is `confirmed`, `unmet`, and is called out as not an interceptor defect and
  not a basis to repeat the build.

## Cause and uncertainty

The build started after the executor had recorded the measured value and the threshold was known.
The operational reason for starting below the gate is not established by the available records.
No permission bypass, instruction conflict or measured memory pressure during the build is recorded.
Treat the reason as unknown rather than inferred.

## Effect

- A build exit status of `0` is a build result, not authorization to start a build below the gate.
- No OOM, exit 137 or other resource failure was reported for this build.
- Do not declare all evidence invalid because of this process violation. The CHECK that confirmed
  the violation separately found the test placement fixed and kept the moved-test results; the N3
  product/test candidate remains the recorded candidate.
- This process record creates no new attempt, plan revision, product fix or verdict. N1 remains
  read-only.

## Evidence pointers

- [Latest CHECK `report-f8a88490…`](../../../.pdca/issue-451-interceptor-2/rv1/report-f8a884901f2c9b1ec228937e28b293b8a84ca8f8ce5ff7473b82df17ad616a37.md),
  line 14 (threshold and measurement; process violation).
- [Attempt summary](../../../.pdca/issue-451-interceptor-2/rv1/attempts/3/attempt-summary.md),
  lines 20–23 and 45 (recorded memory deviation; no further build at low memory).
- [SQLite test-project build log](../../../.pdca/issue-451-interceptor-2/rv1/attempts/3/build-sqlite-tests-n3.log)
  (successful build output; no memory measurement or process exit code).
- [N3 candidate identity](../../../.pdca/issue-451-interceptor-2/rv1/attempts/3/candidate-identity.md).
- [Cycle status](../../../.pdca/status/issue-451-interceptor-2.md#defect-history), `INT-PROC-02` row.

## Prevention

Verify the measured memory gate immediately before every build-capable command:

1. Read `MemAvailable` from `/proc/meminfo` immediately before the command.
2. Start the command only when the value is at least `2 621 440 kB`.
3. If the value is below the gate, do not start. Record the measured value and the decision, and
   wait for the host to recover or free the measured shortfall before rechecking.
4. Record the measurement and the start/abort decision with the run evidence.

This measure is documented, not implemented in the tooling. It does not claim a launcher fix.
