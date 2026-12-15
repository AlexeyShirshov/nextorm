# issue-560-aot-correlated

## Campaign state

Status: running
Form: incremental   Overlay: pdca-dotnet+nextorm-pdca (+pdca-coder)
Goal: Zero unexplained residual Nextorm-owned sites in the #560 S16 scope families (full-key v3) per profile (SQLite and combined-server, win-x64) against the fresh both-profile baseline on verified base 0c299beb; third-party/consumer separate; no suppression-only fixes.
Global acceptance: accepted Native AOT stage-1 result for #560 with fresh comparison + ACT handoff; whole-goal CHECK zero unexplained -> final ACT with #561-#569 handoff notes. Criteria S560-01..S560-08 + P560-01 compatibility + P560-02 regression scope (r1, .pdca/issue-560-correlated/rv1/plan-r1.md) + P560-03 decision-grade baseline (r2, .pdca/issue-560-correlated/rv1/plan-r2.md sha256 F6A272CA608CBBB311A39FA9EFE197CDAEC39E5CA299F05F5A1155A3FBD6E430); per-criterion Baseline/Change/Closure applicability in plan-r2.md.
Recipe: distinct v3 key per profile (code + emitting assembly + normalized location); SQLite + Combined-server win-x64; ownership = emitting location; normalize relative file + FQN member/signature + stable message/source feature; denominator = full distinct Nextorm-owned keys in families on fresh base; removed/retained/added by full key; third-party separate; comparability paired profiles; threshold 0 unexplained per profile; #454 counts historical only. Step-1 threshold: valid both-profile baseline (provisional threshold provenance: 0 is issue goal predicate, not baseline-calibrated).
Allowed surface: #560 S16 families — CorrelatedQueryExpressionVisitor (VisitMethodCall, VisitLambda, BuildCollectionCountCommand, TryLowerReferenceScalar, BuildCollectionCorrelation, BuildJunctionChildExistence, BuildReferenceCorrelation, BuildReferencePrefixKey), NavigationExpansion.ExpansionState (BuildPresence, GetOrCreate), NavigationExpansion.RewriteVisitor.CompensateAbsent, NormSqlTranslator.ReadSubqueryOperand. Step 1 allowed surface: evidence/measurement tooling under .pdca/issue-560-correlated/rv1/ only, no product change.
Increment unit: one credited measurement/knowledge increment per step; Step 1 = accepted current-state v3 inventory.
Floor: decision-relevant knowledge (valid comparable baseline)   Target: baseline + floor | next decision (whole-goal zero unexplained)
Preparation ref: .pdca/issue-560-correlated/rv1/preparation.md@r1
Commit policy: auto (explicit caller request for ACCEPTED steps only; candidate digest match; local only, push/merge/rebase never)
Constraints: worktree F:\sources\nextorm-560 branch issue-560-aot-correlated-visitors base 0c299beb0208f1cb74dc9296d13842001b0cefe3; parent F:\sources\nextorm-454 read-only; process defects -> docs/specs/design/D560-pdca-process-defects.md; shared QueryCommand Cache never mutated; live DB run-owned wslc with protocol readiness, credentials private/deleted.
Effort accounting: accounting only, no cutoff (autonomous). Step 1 observed (2026-12-15): publish rounds ~93-188s each (attempts preserved), normalization/probe runs seconds-scale; session elapsed recorded in Progress log timestamps (10:56:39Z start → ACT). No cutoff applied.
Baseline evidence: ACCEPTED (Step 1 ACT 2026-12-15; see ## Baseline record). Accepted basis = 20 scoped v3 keys/profile, 20/20 overlap, coarse-credit rule, run-B regime (8 GiB cap + independent 600s watchdog), probe3 metadata PASS. Evidence: .pdca/issue-560-correlated/rv1/attempts/r2-n2/s02-v3-{sqlite,server}-unique-sites.json.
Evidence root: .pdca/issue-560-correlated/rv1/
Steps: Step 1 (current-state baseline) -> accepted basis: 20 scoped v3 keys/profile (20/20 overlap) on frozen base 0c299beb -> credited: baseline knowledge (accepted) -> verdict: accepted (CHECK r2/n2-rg2, check-s01-accepted.md) -> evidence: .pdca/issue-560-correlated/rv1/attempts/r2-n2/
Current step: — (Step 1 CLOSED/ACT-done; next = Step 2 boundary PLAN)   Phase: ACT   Cycle: 1   Plan revision: r2   Attempt: 2/3
Next-step seed: planner decides Step 2 at boundary (executor proposes ranked families below; planner decides). Ranked fix families from accepted 20-key inventory by expected yield/reachability: 1) CorrelatedQueryExpressionVisitor.VisitMethodCall (6 keys incl IL2060 x1 + residual coarse merge — highest yield, central visitor); 2) VisitLambda<T> (2 keys, split places 1961/1976 — adjacent same-file work); 3) BuildCollectionCountCommand (2) + TryLowerReferenceScalar (2) — collection/reference scalar lowering; 4) single-key members (BuildCollectionCorrelation, BuildJunctionChildExistence, BuildReferenceCorrelation, BuildReferencePrefixKey — batch with correlated cluster); 5) NavigationExpansion ExpansionState.BuildPresence/GetOrCreate + RewriteVisitor.CompensateAbsent (3 keys); 6) NormSqlTranslator.ReadSubqueryOperand (1 key). Reachability: all on same frozen base; per-batch measurement round + freeze + CHECK packet per original task; live parity per affected shape in change steps.
Accepted knowledge: Step 1 baseline knowledge (accepted): 20 scoped keys/profile identical sets; grain = src-discriminator v3 (20 keys, 21 places, 1 residual coarse merge ≤1 credit); run-B regime qualifies (8 GiB cap + independent 600s watchdog); frozen metadata incl ReadSubqueryOperand private static PASS. Scope: both profiles win-x64 on 0c299beb. Limits: probe proves no live parity/regressions/zero-residual (CHECK accepted text).
Assumptions and unknowns: origin/1.1.7 may move during campaign — merge only at step boundary with re-baselined delta; Step 2+ reachability/yield per family unknown until planner/discovery.
Rejected approaches: 2 GiB cap for publish (ILC OOM proven); uncapped publish as qualifying (r2 regime rejects); pooling by row counts; #454 as denominator (format artifact).
Deferred: P560-01 runtime parity + P560-02 affected regressions — change-step scope (baseline applicability met). Retrospective for Step 1 ACT: pending driver dispatch to step checker.
Blockers: none for Step 2 planning (planner decision required at boundary).
Protected/foreign: F:\sources\nextorm-454/** read-only; no product change in Step 1.
Decisions: fresh both-profile baseline re-derivation (issue scope families re-measured on current code); #454 counts historical only; run-B regime (8 GiB cap + independent 600s watchdog) accepted as qualifying; src-discriminator grain accepted (20 keys, residual coarse ≤1); no product commit for unchanged baseline (S560-06). Counter reconciliation (D560-INC-02): recorded n=2/3 stands, history not rewritten; future evidence-only re-gathers keep N/r/n equal (record event type + action ID/round). Git rule clarified (D560-INC-04): merge/rebase NEVER without explicit per-merge authorization; origin ref movement = trigger to re-verify authorization + planner decision, not permission; push never.
Defect history: DEFECTS-CLOSED below (## Step records Step 1 #### Defect history).
Checkpoint: open — see ## Checkpoint.
Stop verdict:

## Original task

Run an autonomous PDCA campaign for GitHub issue #560 in this repository/worktree. User directive (verbatim): "можешь брать в работу следующую задачу 560". Same operating mode as the completed #454 campaign: autonomous cycle, auto-commits on a dedicated branch in a dedicated worktree, self-provision everything needed (wslc containers etc.), no asking the user mid-cycle. Anchor facts: Worktree F:\sources\nextorm-560, branch issue-560-aot-correlated-visitors, base origin/1.1.7 @ 0c299beb0208f1cb74dc9296d13842001b0cefe3; Issue #560 Native AOT stage 1/10 correlated-query and navigation expression visitors, milestone 1.1.8 (https://github.com/AlexeyShirshov/nextorm/issues/560); Stage scope S16 families: CorrelatedQueryExpressionVisitor (VisitMethodCall, VisitLambda, BuildCollectionCountCommand, TryLowerReferenceScalar, BuildCollectionCorrelation, BuildJunctionChildExistence, BuildReferenceCorrelation, BuildReferencePrefixKey), NavigationExpansion.ExpansionState (BuildPresence, GetOrCreate), NavigationExpansion.RewriteVisitor.CompensateAbsent, NormSqlTranslator.ReadSubqueryOperand — re-derive from FRESH both-profile baseline. Parent evidence F:\sources\nextorm-454 read-only + docs/specs/design/D454-pdca-process-defects.md. Goal: zero unexplained residual Nextorm-owned sites in scope (full-key v3) vs fresh baseline; third-party/consumer separate; no suppression-only. Workspace .pdca/status/issue-560-*.md + .pdca/issue-560-*/rv1/ in THIS worktree, process defects -> docs/specs/design/D560-pdca-process-defects.md. Batches: one measurement round per batch, freeze, one CHECK packet per batch. Evidence discipline: streamed immutable logs, run receipts (argv, DOTNET_GCHeapHardLimit=0x80000000, 600s-class deadline/watchdog, exit code), full-key comparator first packet, freeze-bound compat + metadata observation, per-scenario outcomes, actual-state read-backs. Live DB: run-owned wslc, protocol readiness, credentials private/deleted. Git: auto-commit ACCEPTED only, candidate digest match, local only NEVER push/merge/rebase. Shared QueryCommand trap: never mutate shared Cache state. Stop: whole-goal CHECK zero unexplained -> final ACT with #561-#569 handoff notes.

## Preparation record

- preparation_state: ready
- preparation_ref: .pdca/issue-560-correlated/rv1/preparation.md@r1
- plan_ref: .pdca/issue-560-correlated/rv1/plan-r1.md
- base: 0c299beb0208f1cb74dc9296d13842001b0cefe3 (branch issue-560-aot-correlated-visitors, worktree F:\sources\nextorm-560)
- Recorded by pdca-executor (sole status writer) in preparation + Step 1 DO dispatch, 2026-12-15T10:57:50Z. Goal not measured in preparation; product unchanged.

## Baseline record

Accepted baseline (Step 1 ACT, 2026-12-15; CHECK verdict `accepted` at `.pdca/issue-560-correlated/rv1/check-s01-accepted.md`). Baseline only — not campaign closure, not whole-goal met.

- preparation_ref: .pdca/issue-560-correlated/rv1/preparation.md@r1 (plan pin .pdca/issue-560-correlated/rv1/plan-r2.md sha256 F6A272CA608CBBB311A39FA9EFE197CDAEC39E5CA299F05F5A1155A3FBD6E430)
- Frozen surface identity: HEAD 0c299beb0208f1cb74dc9296d13842001b0cefe3 == origin/1.1.7 (rev-list 0/0), branch issue-560-aot-correlated-visitors, product diff empty (`git diff HEAD` empty at every read-back 2026-12-15). PublicAPI.Shipped.txt sha256 1B1B42F9DA24006C5E9326862094D8544EC1CB36926DEA2ED67DF3001AADC9C0; Unshipped.txt 7A2E3ED636931795D7A9E169B58D20AD3EA0067087B55E1CC21929CC2E3B968F.
- Exact accepted value (per profile, full-key v3 = code + emitting assembly + normalized location [relative file :: FQN member/signature :: message feature :: src:<stable source snippet>]): **20 scoped (in-scope-560) Nextorm-owned keys/profile, paired overlap 20/20** (sqlite-only 0, server-only 0).
  - Composition sqlite: IL lines 231, unparsed 0, unique sites 215 = Nextorm 198 (in-scope 20 + other-nextorm 178) + consumer 17; third-party 0.
  - Composition server: IL lines 309, unparsed 0, unique sites 290 = Nextorm 206 (in-scope 20 + other-nextorm 186) + third-party 68 + consumer 16.
  - Scoped by code (both): IL3050 x18, IL2060 x2. Scoped by member (both): CorrelatedQueryExpressionVisitor.VisitMethodCall x6, BuildCollectionCountCommand x2, TryLowerReferenceScalar x2, VisitLambda<T> x2, BuildCollectionCorrelation x1, BuildJunctionChildExistence x1, BuildReferenceCorrelation x1, BuildReferencePrefixKey x1, NavigationExpansion.ExpansionState.BuildPresence x1, ExpansionState.GetOrCreate x1, RewriteVisitor.CompensateAbsent x1, NormSqlTranslator.ReadSubqueryOperand x1.
  - Filtered out of denominator (recorded separately, never credited): other-nextorm (178/186), third-party (0/68), consumer (17/16), unknown 0.
  - Coarse-credit rule (accepted): residual merged key IL3050 VisitMethodCall using:Expression.Lambda places 222+289 identical snippet (occurrences=2) counts as 1 key; retained coarse earns no partial credit; fully-absent coarse retires at most 1 key. 20 = keys, not places (21 distinct places observed r2/n1).
- Capture (qualifying run B, attempts/r2-n2/): packs x8 rc=0; jit-server rc=0 (4.5s); native-server rc=0 (56.6s); native-sqlite rc=0 (24.3s); outer rc=0 elapsed 93.4s ended 2026-12-15T11:23:00Z. Regime: DOTNET_GCHeapHardLimit=0x200000000 (8 GiB finite cap, basis in attempts/r2-n2/00-preflight.md) on every dotnet invocation + independent 600s watchdog per command (main-thread wait, bounds elapsed w/o output) + 3600s outer watchdog. Streamed logs: attempts/r2-n2/s01-qualified-publish-run2.log, attempts/r2-n2/s01-package-native-{sqlite,server}-publish.log, s01-package-pack.log (all rc recorded in attempts/r2-n2/s02-receipts-and-summary.md).
- Frozen compat/metadata (same packet): probe attempts/r2-n2/metadata-probe/ bound to run-B feed (nextorm.core 1.1.7.0), final log attempts/r2-n2/s02-metadata-probe3.log rc=0 elapsed 1.7s — scoped public surface + internal nested members + NormSqlTranslator.ReadSubqueryOperand (private static QueryCommand(BaseExpressionVisitor, Expression)) PASS at runtime-metadata level. Metadata probe only; proves no live parity/regressions/zero residual.
- Evidence paths: attempts/r2-n2/s02-v3-{sqlite,server}-unique-sites.json (sha256 sqlite E34CBA502294AE48AAA7D961EBD326E478CC832D3FB89080E6BBEBFA8A906F79, server 7AAD4DF8DEFFBC0D1404CBE42D7ADDA7A05CAFABD4067C3DBD27133E660405E7), attempts/r2-n2/s02-fullkey-compare.{json,md}, attempts/r2-n2/s02-receipts-and-summary.md, attempts/r2-n2/s02-metadata-observation-rg2.md.
- Non-qualifying diagnostics preserved (not credited): r1 attempts 1-2 (attempts/s01-publish-probes*.log), run A header-bug log (attempts/r2-n2/s01-qualified-publish.log), probe logs 1-2.

## Checkpoint

- disposition: open
- last boundary: Step 1 CLOSED (CHECK accepted → ACT completed with retrospective recorded, 2026-12-15)
- accepted basis: 20 scoped v3 keys/profile, 20/20 overlap, coarse-credit rule (residual IL3050 VisitMethodCall merge ≤1), run-B regime (8 GiB cap + independent 600s watchdog), probe3 metadata PASS — frozen base 0c299beb, empty product diff
- current step: NONE — Step 1 CLOSED (ACT done, retrospective recorded); next = Step 2 boundary PLAN. (Earlier in-flight resume lines above in this file's history are superseded — this bullet is the single live continuation point per D560-INC-03.)
- next-step seed: Step 2 PLAN (planner boundary decision) — ranked families: 1) VisitMethodCall (6 keys, incl residual coarse) 2) VisitLambda<T> (2) 3) BuildCollectionCountCommand (2) + TryLowerReferenceScalar (2) 4) correlated singles (BuildCollectionCorrelation, BuildJunctionChildExistence, BuildReferenceCorrelation, BuildReferencePrefixKey) 5) NavigationExpansion BuildPresence/GetOrCreate/CompensateAbsent (3) 6) NormSqlTranslator.ReadSubqueryOperand (1). One measurement round per batch, freeze, CHECK packet per batch; live parity per affected shape in change steps.
- resume point: planner Step 2 boundary decision from accepted basis recorded here (20/20 + coarse rule + run-B regime + probe3 PASS)
- r2 boundary (2026-12-15T11:15:09Z): CHECK→PLAN applied, N=1 r=2 n=1/3, outgoing r1 verdict preserved; proof blocker stands — no qualifying observation under accepted publish regime; next measurement (separate authorized turn) must run capped + elapsed-bounded with contemporaneous receipts, plus freeze-bound compat/metadata observation in first packet
- r2/n2 boundary (2026-12-15T11:24:31Z): CHECK→DO re-gather complete (n=2/3), qualifying packet in attempts/r2-n2/; resume = recheck from check-handoff-s01-r2-n2.md; on acceptance ACT writes ## Baseline record. Origin-move rule unchanged (merge only at step boundary with re-baselined delta).
- primary verification (2026-12-15, recorded at next status write without disturbing the running measurement): user instruction "влей только сначала 1.1.7" received; primary fetched origin/1.1.7 in F:\sources\nextorm-560 — HEAD == origin/1.1.7 == 0c299beb0208f1cb74dc9296d13842001b0cefe3, rev-list 0/0, no new remote commits since branch creation; no merge needed or permitted (no empty/self merge). Executor read-back 2026-12-15T11:01:41Z confirms HEAD == origin/1.1.7, rev-list 0/0. Rule carried forward: if origin/1.1.7 moves during the campaign, finish/freeze the current step first, then merge only at a step boundary with re-baselined delta — never merge under a running measurement.
- Step 1 attempt 1 diagnostic (2026-12-15T11:01:22Z): publish-probes run rc=1 — combined-server native publish ILC OutOfMemory under DOTNET_GCHeapHardLimit=0x80000000 applied to dotnet publish (adaptation error vs parent instrument, which applies the cap to test hosts, not publish/ILC). Log preserved immutable at .pdca/issue-560-correlated/rv1/attempts/s01-publish-probes.log; corrected re-run follows as attempt 2 in the same step (no new step/plan, no counter change).

## Step records

### Step 1 — current-state baseline (both profiles, no product change)

#### Current state

- task: `issue-560-aot-correlated` · form: `incremental` · specialized skill: `pdca-dotnet (+pdca-coder) + nextorm-pdca overlay`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=2` · attempt: `n=2/3` (CHECK→DO re-gather; outgoing r1 n=1/3 and r2 n=1/3 preserved in Revision history/CHECK record)
- scope: accepted current-state v3 inventory both profiles on verified base 0c299beb0208f1cb74dc9296d13842001b0cefe3 (knowledge increment, no product change) · status path: `.pdca/status/issue-560-aot-correlated.md`
- goal: fresh both-profile NativeAOT v3 baseline + in-scope separation — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (Step 1 baseline knowledge; ACT closed with retrospective recorded 2026-12-15)
- source: autonomous campaign dispatch for GitHub issue #560 · context refs: `.pdca/issue-560-correlated/rv1/plan-r1.md`, `.pdca/issue-560-correlated/rv1/preparation.md`, parent `F:\sources\nextorm-454\.pdca\issue-454-aot-warnings\rv1\` (read-only)
- criteria: `S560-01..S560-08 + P560-01 + P560-02 + P560-03` — exact text in §PLAN record `r1`+`r2` (sources: `.pdca/issue-560-correlated/rv1/plan-r1.md`, `.pdca/issue-560-correlated/rv1/plan-r2.md`), not retyped here

#### Original task

See campaign `## Original task` (single immutable verbatim record; referenced, not repeated).

#### PLAN record

##### r1

Frozen entry plan pinned unchanged at `.pdca/issue-560-correlated/rv1/plan-r1.md` (driver-supplied planner text; persisted by executor per handoff.md). Entry scope, measurement method, criteria IDs and bounds as pinned there. No separate planner session report was supplied in the dispatch beyond that frozen text; no report is reconstructed.

##### r2

Transport correction note (recorded 2026-12-15T11:15:09Z): the complete canonical r1 planner report (beginning `## Entry PLAN — #560, ready on the same pending PLAN`) was **not** forwarded to the executor in this turn and is not present under `.pdca/issue-560-correlated/rv1/` (searched 2026-12-15). It is recorded here as a missing source — never reconstructed. The r1 block above remains the driver-supplied pin actually received. Driver to forward the exact canonical r1 original for verbatim restore; restore is a transport correction, not a revision.

Substantive revision `r+1` persisted unchanged at `.pdca/issue-560-correlated/rv1/plan-r2.md` (sha256 F6A272CA608CBBB311A39FA9EFE197CDAEC39E5CA299F05F5A1155A3FBD6E430), forwarded verbatim by the driver from the CHECK→PLAN planner decision for #560 Step 1: requested result unchanged; same Step 1, baseline remains not accepted, candidate unchanged at 0c299beb, no publish requested, no increment credited; adds P560-03 + per-criterion Baseline/Change/Closure applicability for S560-01..08/P560-01/P560-02, measurement/removal-credit rules (whole-key credit, coarse-key limits, VisitLambda statement), and the accepted publish regime (finite memory cap identified in contemporaneous receipt + 600s-class elapsed-bounding deadline; capped OOM produced no qualifying measurement; uncapped successes do not retroactively certify). Full text lives in the pinned file; this block is its exact reference per handoff.md.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Candidate complete (no product change; candidate = frozen base HEAD 0c299beb0208f1cb74dc9296d13842001b0cefe3, empty product diff). Fresh both-profile NativeAOT publish measurement (attempt 2, rc=0) + v3 normalization + full-key compare under `.pdca/issue-560-correlated/rv1/attempts/`: sqlite IL 231/unique 195 (Nextorm 178, in-scope-560 17, consumer 17); server IL 309/unique 274 (Nextorm 190, in-scope 17, other-nextorm 173, third-party 68, consumer 16); unparsed 0 both; duplicate full keys 0 both; paired in-scope overlap 17/17. Summary: `attempts/s01-baseline-summary.md`; receipts: `attempts/s01-receipts.md`. Attempt 1 failed rc=1 (ILC OOM under publish GC cap) — log preserved, corrected in-step, no attempt consumed. P560-01/P560-02 pending-measurement. CHECK handoff ready at `.pdca/issue-560-correlated/rv1/check-handoff-s01-r1.md` (sha256 7158E55486D16627F0E8C89AA28CE032483A101C21FD7060309A236EB5F2F52B), read back verified; not dispatched by DO.

r2 evidence re-gather (2026-12-15, no new publish, no product change, no attempt consumed): (1) Granularity analysis from retained raw logs (`attempts/s01-granularity-analysis.{json,md}`, sha256 json B1C8B4CCDB0ED5C3629F2A08F74131F5D75E649EBDAD60648D4ECEE6B85082C9): 17 coarse in-scope keys/profile collapse 21 distinct source places (identical both profiles); 4 keys × 2 places — IL2060 VisitMethodCall (180,280), IL3050 VisitMethodCall×2 features (222,289 / 180,280), IL3050 VisitLambda<T> (1961,1976). Supported statement: coarse keys support at most one-key credit each; VisitLambda collapsed row does not establish one site; accepted v3 denominator not established at 17 under revised contract. (2) Freeze-bound compat/metadata identity observation (`attempts/s01-compat-metadata-observation-r2.md`): diff empty, PublicAPI.Shipped/Unshipped sha256 recorded; no runtime metadata/parity observation exists — owed in first qualifying packet. (3) Publish-regime re-judgment: attempt-1 capped (2 GiB) OOM = no qualifying measurement; attempt-2 uncapped rc=0 = publishes happened, NOT qualifying under accepted regime (no finite cap identified, script deadline line-gated); preserved diagnostically, not retroactively certified. **Proof blocker: no qualifying both-profile observation exists under the accepted publish regime; baseline remains unverified/not accepted. Next measurement must run under the accepted regime (finite cap + elapsed-bounding 600s-class deadline, receipts contemporaneous). DO does not claim a ready/accepted baseline.**

r2/n2 CHECK→DO re-gather (round 1 per action, same candidate/Step 1, evidence re-gather not product attempt): preflight recorded before publishes (`attempts/r2-n2/00-preflight.md`, host 31.06 GiB RAM, cap 0x200000000 basis). Qualified publish run B rc=0 all commands (cap on every header, independent 600s watchdog per command + 3600s outer; native-server 56.6s, native-sqlite 24.3s; run A header-display bug preserved+diagnosed, superseded). V3 reconcile on qualifying logs with source discriminator: sqlite Nextorm 198/in-scope 20, server Nextorm 206/in-scope 20, paired overlap 20/20, dup full keys 0; residual coarse merge = IL3050 VisitMethodCall places 222+289 identical snippet (credit ≤1). Frozen compat/metadata probe bound to run-B feed (rc=0; scoped public surface + internal nested members observed; NOT live parity). Receipts+summary: `attempts/r2-n2/s02-receipts-and-summary.md`. Recheck handoff: `.pdca/issue-560-correlated/rv1/check-handoff-s01-r2-n2.md` (not dispatched by DO). DO claims no PASS/accepted baseline — CHECK judges.

Targeted re-gather (S01-FROZEN-COMPAT-METADATA round 2, evidence-only, n stays 2/3, no publish/normalization redo): probe extended on same run-B feed artifacts; new log `attempts/r2-n2/s02-metadata-probe3.log` rc=0 (cap 0x200000000 + 600s watchdog): assembly nextorm.core 1.1.7.0; `NormSqlTranslator.ReadSubqueryOperand` PASS — `QueryCommand ReadSubqueryOperand(BaseExpressionVisitor, Expression)`, IsPrivate=True, IsStatic=True. Observation: `attempts/r2-n2/s02-metadata-observation-rg2.md`. Prior probe logs preserved. DO claims no PASS — CHECK judges.

#### CHECK record

Outgoing r1 (N=1 r=1 n=1/3): CHECK ran (driver-dispatched from `.pdca/issue-560-correlated/rv1/check-handoff-s01-r1.md`) and routed CHECK→PLAN; baseline not accepted. The complete CHECK report was not forwarded verbatim to the executor in the r2 turn — recorded as missing source, never reconstructed; the forwarded r+1 planner decision above is the routing source. r2 CHECK (N=1 r=2 n=1/3, complete report persisted verbatim at `.pdca/issue-560-correlated/rv1/check-r2-report.md`): verdict `not accepted`; matrix S560-01 unverified, S560-02 met, S560-03 unverified, S560-04 unmet, S560-05 met, S560-06 met, S560-07 met, S560-08 met, P560-01 unverified, P560-02 met (baseline), P560-03 unverified; findings S01-PUBLISH-REGIME + S01-GRAIN-VISITLAMBDA + S560-04/P560-01 compat-metadata confirmed; route CHECK→DO re-gather round 1 per action (S01-QUALIFIED-PUBLISH, S01-V3-KEY-RECONCILE, S01-FROZEN-COMPAT-METADATA), budget not exhausted. Recheck r2/n2 (complete report persisted verbatim at `.pdca/issue-560-correlated/rv1/check-r2-n2-report.md`): verdict `not accepted`; matrix S560-01 met, S560-02 met, S560-03 met, S560-04 unverified, S560-05 met, S560-06 met, S560-07 met, S560-08 met, P560-01 unverified, P560-02 met, P560-03 met; S01-PUBLISH-REGIME + S01-GRAIN-VISITLAMBDA refuted; sole confirmed blocking gap = S01-FROZEN-COMPAT-METADATA round 2 (NormSqlTranslator.ReadSubqueryOperand runtime-metadata check owed). Route CHECK→DO targeted re-gather only (evidence-only, no counter increment beyond n=2/3). Recheck after re-gather: `not run yet — packet ready at .pdca/issue-560-correlated/rv1/check-handoff-s01-r2rg2.md, not dispatched by DO.`

#### ACT record

Step 1 ACT COMPLETED 2026-12-15 (retrospective recorded in #### Lessons learned; source retrospective-s01-r2.md). Accepted result (per CHECK `accepted`, check-s01-accepted.md): baseline knowledge credited — 20 scoped v3 keys/profile, 20/20 overlap, coarse-credit rule, run-B regime, probe3 metadata PASS (full record in campaign ## Baseline record). Criteria outcome: all met at baseline applicability (S560-01..08, P560-01..03 per accepted matrix). Completed: fresh both-profile inventory + reconcile + frozen compat/metadata + retrospective. Unfinished: Step 2 PLAN (planner boundary decision from accepted basis). Limitations: probe proves no live parity/regressions/zero residual; probe3 = metadata only. Handoff: Step 2 starts only on planner decision; campaign remains running.

#### Lessons learned

Retrospective completed (recorded verbatim at `.pdca/issue-560-correlated/rv1/retrospective-s01-r2.md`; completion signal: "Ретроспектива завершена; отчёт готов к записи в ## Lessons learned."). Defects D560-INC-01..04 analysed in `docs/specs/design/D560-pdca-process-defects.md` (linked from #### Defect history; full analysis not duplicated here). Transferable lessons recorded in the source report: (1) handoff/restore — source before summary, honest missing-source marking; (2) attempt accounting — evidence vs product attempts distinct; (3) step boundary — one live continuation point + standing permissions. Closure-blocker note: complete canonical r1 PLAN/CHECK reports remain missing sources (D560-INC-01); recorded as missing, never reconstructed — does not block Step 1 ACT closure.

#### Revision history

- `2026-12-15T11:15:09Z | r1 → r2 | CHECK→PLAN for Step 1 (outgoing N=1 r=1 n=1/3; verdict not accepted, baseline not accepted; n resets to 1 under r2, no attempt consumed by revision) | .pdca/issue-560-correlated/rv1/plan-r2.md`

#### Defect history

- `S01-PUBLISH-REGIME | observed r1/n1, r2/n1 (CHECK confirmed blocking); r2/n2 re-gather | fixes applied 1 (qualified regime run B) | evidence: attempts/r2-n2/00-preflight.md, attempts/r2-n2/s01-qualified-publish-run2.log | last recurrence: CHECK r2/n2 refuted (accepted 2026-12-15); no escalation needed`
- `S01-GRAIN-VISITLAMBDA | observed r1/n1, r2/n1; r2/n2 re-gather | fixes applied 1 (src-discriminator grain; residual coarse merge recorded ≤1) | evidence: attempts/r2-n2/s02-v3-*-unique-sites.json | last recurrence: CHECK r2/n2 refuted (accepted); no escalation needed`
- `S560-04-METADATA-GAP (NormSqlTranslator.ReadSubqueryOperand) | observed r2/n1 (identity-only obs), r2/n2 (type-only probe, CHECK confirmed blocking) | fixes applied 1 (probe2 full enumeration + probe3 targeted PASS private static) | evidence: attempts/r2-n2/s02-metadata-probe3.log, attempts/r2-n2/s02-metadata-observation-rg2.md | last recurrence: CHECK accepted 2026-12-15 (probe3 closes gap); no escalation needed`
- `D560-INC-01 | observed r1-r2 transport | fixes applied 0 (prevention recorded) | evidence: docs/specs/design/D560-pdca-process-defects.md#D560-INC-01 | last recurrence: Step 1 ACT retrospective 2026-12-15; r1 restore still owed by driver`
- `D560-INC-02 | observed r2/n1→n2 increment | fixes applied 0 (n=2/3 stands; equality rule recorded for future evidence-only re-gathers) | evidence: docs/specs/design/D560-pdca-process-defects.md#D560-INC-02 | last recurrence: Step 1 ACT retrospective 2026-12-15`
- `D560-INC-03 | observed r2/n2 boundary | fixes applied 1 (single continuation point written at ACT close) | evidence: docs/specs/design/D560-pdca-process-defects.md#D560-INC-03 | last recurrence: Step 1 ACT retrospective 2026-12-15`
- `D560-INC-04 | observed standing instructions | fixes applied 1 (clarified: merge/rebase never without explicit per-merge authorization) | evidence: docs/specs/design/D560-pdca-process-defects.md#D560-INC-04 | last recurrence: Step 1 ACT retrospective 2026-12-15`

#### Changed files

`.pdca/status/issue-560-aot-correlated.md (created) · .pdca/issue-560-correlated/rv1/plan-r1.md, preparation.md (pinned) · rv1/s01-*.py (publish/normalize/compare/handoff tooling) · rv1/check-handoff-s01-r1.md + s01-check-brief.md · rv1/attempts/* (streamed logs, v3 JSONs, summaries, receipts). No product files; git diff HEAD empty.`

#### Git state

`status path: .pdca/status/issue-560-aot-correlated.md — created this cycle · untracked (durable on disk, not committed) · baseline at creation: clean tree at 0c299beb0208f1cb74dc9296d13842001b0cefe3 on branch issue-560-aot-correlated-visitors (git status --porcelain empty, verified 2026-12-15). ACT Step 1 (2026-12-15): NO product commit (unchanged baseline, S560-06); bookkeeping commit of status file deferred to ACT retrospective closure write (retrospective still pending this turn) — status left untracked deliberately, exact state reported here per ACT instruction branch 2. No push/merge/rebase ever. HEAD at ACT: 0c299beb0208f1cb74dc9296d13842001b0cefe3 (== origin/1.1.7), product diff empty.`

#### Progress log

Pointer only: shared campaign `## Progress log` (last section of this file), filtered by Step 1 / Cycle 1 / r1 / n=1. No second chronology.

## Campaign outcome

`pending: campaign running (Step 1 DO).`

## Lessons learned

`pending: campaign-level final retrospective not yet conducted (campaign running). Step 1 retrospective recorded in Step 1 #### Lessons learned (.pdca/issue-560-correlated/rv1/retrospective-s01-r2.md); it is not aggregated into this container slot.`

## Progress log

2026-12-15T10:56:39Z | DO | r1 | n=1/3 | campaign preparation record + frozen plan pin persisted | .pdca/issue-560-correlated/rv1/preparation.md@r1, .pdca/issue-560-correlated/rv1/plan-r1.md
2026-12-15T10:57:50Z | DO | r1 | n=1/3 | Step 1 started: fresh both-profile baseline measurement, no product change | .pdca/status/issue-560-aot-correlated.md
2026-12-15T11:01:22Z | DO | r1 | n=1/3 | attempt 1 publish-probes rc=1: server native ILC OutOfMemory under 2GB GC cap on publish (parent instrument applies cap to test hosts only); packs rc=0, jit-server rc=0 | .pdca/issue-560-correlated/rv1/attempts/s01-publish-probes.log
2026-12-15T11:01:41Z | DO | r1 | n=1/3 | primary verification recorded: HEAD == origin/1.1.7 == 0c299beb, rev-list 0/0, no merge needed/permitted; merge only at step boundary with re-baselined delta if origin moves | .pdca/status/issue-560-aot-correlated.md ## Checkpoint
2026-12-15T11:04:06Z | DO | r1 | n=1/3 | attempt 2 publish-probes rc=0 (8 packs, jit-server, native-server 56.2s, native-sqlite 58.0s; no GC cap on publish per attempt-1 counterproof) | .pdca/issue-560-correlated/rv1/attempts/s01-publish-probes-attempt2.log, attempts/s01-receipts.md
2026-12-15T11:04:54Z | DO | r1 | n=1/3 | v3 normalization + full-key compare done: sqlite Nextorm 178/in-scope 17, server Nextorm 190/in-scope 17, unparsed 0, dup full keys 0, paired overlap 17/17; wslc ps rc=0 empty | .pdca/issue-560-correlated/rv1/attempts/s01-baseline-summary.md, s01-fullkey-compare.json
2026-12-15T11:06:40Z | DO | r1 | n=1/3 | DO complete: candidate frozen at HEAD 0c299beb (product diff empty), CHECK handoff written+read back, ready for driver dispatch (not dispatched by DO) | .pdca/issue-560-correlated/rv1/check-handoff-s01-r1.md
2026-12-15T11:15:09Z | PLAN | r2 | n=1/3 | CHECK→PLAN revision persisted (r+1 report verbatim plan-r2.md sha256 F6A272CA…); canonical r1 full text + r1 CHECK report recorded as missing sources (not forwarded, not reconstructed); outgoing N=1 r=1 n=1/3 preserved, n reset under r2 | .pdca/issue-560-correlated/rv1/plan-r2.md, .pdca/status/issue-560-aot-correlated.md ## PLAN record
2026-12-15T11:16:09Z | DO | r2 | n=1/3 | evidence re-gather (no publish): granularity 17 coarse = 21 places both profiles (VisitLambda 1961/1976), compat identity observation recorded; publish-regime proof blocker stands (no qualifying observation; baseline NOT ready/accepted); r2 CHECK packet ready (sha256 9C5D99CA…), not dispatched by DO | .pdca/issue-560-correlated/rv1/attempts/s01-granularity-analysis.md, attempts/s01-compat-metadata-observation-r2.md, check-handoff-s01-r2.md
2026-12-15T11:23:00Z | DO | r2 | n=2/3 | CHECK→DO re-gather round 1: qualified publishes rc=0 (cap 0x200000000 every command, independent 600s watchdog/cmd + 3600s outer; run A header bug preserved+diagnosed, run B clean); v3 reconcile in-scope 20/profile paired 20/20; frozen metadata probe rc=0 bound to run-B feed | .pdca/issue-560-correlated/rv1/attempts/r2-n2/s01-qualified-publish-run2.log, attempts/r2-n2/s02-receipts-and-summary.md
2026-12-15T11:24:31Z | DO | r2 | n=2/3 | recheck packet ready (sha256 8B9A307A…), read-back verified, not dispatched by DO; HEAD 0c299beb, product diff empty, no commit | .pdca/issue-560-correlated/rv1/check-handoff-s01-r2-n2.md
2026-12-15T11:28:00Z | DO | r2 | n=2/3 | CHECK r2/n2 recorded (not accepted; publish+grain refuted, sole gap S560-04/P560-01 NormSqlTranslator method); routed targeted re-gather S01-FROZEN-COMPAT-METADATA round 2, evidence-only no counter increment | .pdca/issue-560-correlated/rv1/check-r2-n2-report.md
2026-12-15T11:31:02Z | DO | r2 | n=2/3 | targeted probe3 rc=0 (cap 0x200000000+600s watchdog, same run-B artifacts, no publish): NormSqlTranslator.ReadSubqueryOperand PASS private static; recheck packet ready sha256 982DD9CC…, read-back verified, not dispatched | .pdca/issue-560-correlated/rv1/attempts/r2-n2/s02-metadata-probe3.log, attempts/r2-n2/s02-metadata-observation-rg2.md, check-handoff-s01-r2rg2.md
2026-12-15T11:33:39Z | ACT | r2 | n=2/3 | Step 1 baseline accepted (CHECK→ACT): Baseline record written (20 scoped keys/profile 20/20, coarse rule, run-B regime, probe3 PASS); Steps index/knowledge/defects/checkpoint updated; retrospective handoff packaged sha256 B66DB713…, Lessons learned left pending for step checker; no product commit, status untracked deferred to ACT closure | .pdca/issue-560-correlated/rv1/check-s01-accepted.md, retrospective-handoff-s01-r2.md, .pdca/status/issue-560-aot-correlated.md ## Baseline record
2026-12-15T11:35:31Z | ACT | r2 | n=2/3 | Step 1 ACT CLOSED: retrospective recorded (#### Lessons learned, source retrospective-s01-r2.md), D560-INC-01..04 spec opened (docs/specs/design/D560-pdca-process-defects.md), counter reconciliation (n=2/3 stands) + Git clarification recorded, single continuation point = Step 2 boundary PLAN; bookkeeping commit follows (pre-commit HEAD 0c299beb) | .pdca/status/issue-560-aot-correlated.md ## Checkpoint, docs/specs/design/D560-pdca-process-defects.md
