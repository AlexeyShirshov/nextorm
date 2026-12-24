# D629 — PDCA process defect: baseline-guard-reachability

- Key: `P629-BASELINE-GUARD-REACHABILITY`
- Campaign: issue-629 (`DRT-001/002/003-LIBSQL`), milestone-1.2.4 collection, Step 1
- Status: recorded at CHECK → PLAN decision (a), 2026-12-24; campaign defect history links here.

## Symptom

The Step-1 (observation-only baseline) contract tied step credit for `629-S1-GUARDS` to operation-level proof (both named guards rejecting before SQL on a supported sharded libSQL context) that the unchanged product at frozen HEAD `d688d878` could not reach through any supported public configuration. Evidence spent: baseline probes ( construction failures for TOP/KEY/FAN/GUARDS in `.pdca/issue-629/rv1/probe629-run.log`), CHECK v1 (`629-S1-GUARDS unverified`), one evidence-only re-gather round (`629-S1-GUARDS-live-dispatch`, `.pdca/issue-629/rv1/do-step1-guards-addendum.md`, CFG-1..4 diagnostics), and CHECK v2 (NOT accepted, Step-1 only) before PLAN corrected the criterion. TOP/KEY/FAN credit was preserved throughout; no attempt was spent by the re-gather (`N=1 r=1→r2 n=1/3` preserved).

## Root cause

The baseline (current-state) step inherited the whole-item guard requirement (preparation `629-D1`: disallowed without a route / unresolvable bucket fail before SQL) as a step-credit criterion without first establishing that the frozen product exposes a supported public entry point reaching those operations. On libSQL at HEAD the only public construction entry always passes a non-null connection string into the base ctor, which rejects it whenever routing/sharding is configured (`src/nextorm.libsql/LibSqlDataContextOptionsBuilderExtensions.cs:9-15`; `src/nextorm.libsql/LibSqlDataContext.cs:13` sealed, internal string ctor only; gate at `src/nextorm.core/DataContext/DataContext.cs:147-155`). Bucket-range validation additionally sits behind the router check (`src/nextorm.core/Builders/Entity/EntityBuilder.cs:531-546`). The criterion therefore demanded operation proof behind an unimplemented construction surface — a classic baseline-contract/reachability mismatch, not an executor or fixture failure (fixtures functioned; direct controls passed on both endpoints).

## Effect on attempts/cycles

- No cycle/attempt counters were reset or spent resolving it: re-gather was evidence-only on the frozen candidate (`n=1/3` unchanged across CHECK v1, re-gather round 1, CHECK v2).
- Cost was latency and one extra CHECK round-trip: Step-1 acceptance was delayed until PLAN replaced only the GUARDS criterion with a baseline-reachability predicate (r2, `.pdca/issue-629/rv2/step1-brief-r2.md`); operation-level `629-D1` proof was deferred to the next product step as a mandatory acceptance condition, not a prerequisite to starting the fix.
- Product finding `629-LIBSQL-ROUTED-CONSTRUCTION` (builder-alone gate) remains the underlying product gap; this spec records only the process defect in criterion formulation.

## Evidence pointers

- Preparation contract: `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1` (first increment + 629-D1).
- Campaign record: `.pdca/status/issue-629-campaign.md` (Step-1 CHECK records v1/v2, defect history `629-LIBSQL-ROUTED-CONSTRUCTION` and `P629-BASELINE-GUARD-REACHABILITY`, revision history r1→r2).
- Baseline probes: `.pdca/issue-629/rv1/do-step1-baseline.md`, `.pdca/issue-629/rv1/probe629-run.log`.
- Re-gather: `.pdca/issue-629/rv1/do-step1-guards-addendum.md`, `.pdca/issue-629/rv1/guards-run.log` (CFG-1..4; B1 stops at missing-router; B3/B4 dispatched in plain mode).
- Code gate: `src/nextorm.libsql/LibSqlDataContextOptionsBuilderExtensions.cs:9-15`, `src/nextorm.libsql/LibSqlDataContext.cs:13`, `src/nextorm.core/DataContext/DataContext.cs:147-155`, `src/nextorm.core/Builders/Entity/EntityBuilder.cs:494-497,531-559`.

## Prevention

1. In observation-only baseline steps, phrase credit predicates as reachability/knowledge ("establish whether X can be reached through supported configuration; if not, identify the gate") whenever operation proof depends on a provider entry point whose existence at frozen HEAD is not already established.
2. Before PLAN credits an operation-level criterion in a baseline step, require a constructibility fact: the supported public entry point exists and constructs at HEAD (scout/code evidence with file:line), separately from core-level behavior in other providers.
3. Keep whole-item operation criteria (e.g. `629-D1`) as later product-step acceptance conditions with mandatory live proof; do not backfill them into the baseline step via evidence re-gathers.
