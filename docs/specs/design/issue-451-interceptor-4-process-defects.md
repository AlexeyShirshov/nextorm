# INT-PROC-04 / INT-PROC-05 — N4 evidence-packaging and probe-construction defects

Internal record for PDCA participants on #451, cycle `N=4`, revision `r=1`, attempt `n=1/3`. This is a
separate process record outside the frozen product candidate. It does not change the criteria, the
candidate, the CHECK verdict or the N1–N3 records, and it does not claim a product, test or tooling
fix. Both defects are evidence/process issues found while finalizing DO; the CHECK decides every
criterion independently.

## INT-PROC-04 — the retained benchmark "18 reports" are stale pre-run files

**Key:** `INT-PROC-04` — the benchmark evidence packaging cites 18 per-case reports as run output, but
the retained files are the tracked pre-run artifacts.

**Symptom.** N4's benchmark run (`run-01`, exact command
`dotnet run --project benchmarks/nextorm.benchmark -c Release -- --anyCategories=acceptance`) is
recorded as exit 0, 12/12 executed, 0 failures, wall 165 s, with `run.log` and 18 per-case reports.
`summary.md` says the 18 generated report files are in `benchmark/run-01/bdn-results/`. Inspection
shows `bdn-results/results/*` is byte-identical to the **pre-run** tracked
`benchmarks/BenchmarkDotNet.Artifacts/results/*` (same sha256, e.g. the `SqliteBenchmarkCachedPlan`
GitHub report is `d2e360db…` in both trees) and has mtime `2026-12-06 01:22–01:23 +0500`, while the
run ran `17:31–17:34 +0500`. Their means (`Prepared_ToList 938.2 µs`, `Cached_ToList 1,979.1 µs`,
`Nextorm_Count 2.228 ms`, …) do not match the run's console tables (`1,381.4 µs`, `2,662.1 µs`,
`2.437 ms`, …).

**Cause.** BDN wrote the run's generated reports into the tracked artifacts tree. The run-protocol
restoration then copied the pre-run tree back byte-identically (verified 56/56 `sha256sum -c` `OK`,
`git status` empty). The copy kept under `bdn-results/` was taken from the **pre-run** tree instead of
the run's generated output. The auxiliary `BenchmarkRun-20261206-173251.log` was not retained.
Established from the file hashes and mtimes; why the copy was made after restoration is not recorded.

**Effect.** The run's per-case HTML/CSV/MD reports are unavailable. The complete console log
(`run.log`, 1274 lines, sha256 `13a1e95d…`) and `summary.md` remain and contain the actual metrics, so
the mandatory measurement itself is not invalidated. The "18 reports" pointer must not be used as run
evidence.

**Prevention.** Before restoring a tracked artifacts tree, copy the run's generated artifacts to the
cycle evidence directory and record their sha256 plus the run start/end timestamps; verify that the
copied files' mtimes fall inside the run window. Keep `run.log` as the authoritative raw console
evidence when per-case reports are lost. A post-run manifest check must compare the run-generated files,
not only the restored tracked tree.

## INT-PROC-05 — the row-filter probe was non-discriminating because its filter was never registered

**Key:** `INT-PROC-05` — the `row_filter_context` audit probe registered `HasQueryFilter` on an entity
type already mapped without filters; PostgreSQL's process-wide metadata cache ignored the later
configuration.

**Symptom.** `audit-items.md` recorded remark 4 as a limitation: preparing on context A with filter
`Name=="A"` and executing on context B with filter `Name=="B"` returned `[206,207]` but stored
`[{206,null},{207,null}]`; neither filter filled `Name`, so the probe could not discriminate whose
filter would govern a filled value.

**Cause.** `DataContextExtensions.ResolveMetadata` (`src/nextorm.core/DataContext/DataContextExtensions.cs:315-407`)
returns the existing process-wide metadata when the type already has a non-empty table mapping
(`:365`); the `configEntity` callback runs only on the first mapping. Earlier scenarios in the same
probe process had already mapped `AccessCteRow` without filters, so both `HasQueryFilter` calls in
`row_filter_context` were no-ops. This is established by reading the resolver and by the fact that the
same probe's `count_at_composition` and other scenarios run before `row_filter_context`; the null values
are exactly what an unfiltered mapping produces. It is not a candidate observation.

**Effect.** The recorded limitation was a probe-construction error, not a property of the candidate.
The targeted run-05 uses a fresh `FilterCteRow` first mapped with a context-aware filter and a
per-context property (`A.Properties["n4_owner"]="A"`, `B…="B"`); it stored `Name="A"` with B's `Select` +
`Insert` allow decisions, which is the discriminating observation. The original failed/non-discriminating
runs are preserved; the addendum `audit-items-addendum-rowfilter.md` records the correction.

**Prevention.** For metadata-dependent probes, use a dedicated entity type whose first mapping carries
the configuration, or register the filtered mapping before any other resolve of that type. Assert that
the filter is active (non-null filled value / expected validation) before interpreting a null result. Do
not record a "limitation" until the probe's premise has been verified against the metadata lifetime
rule.
