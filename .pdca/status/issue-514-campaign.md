# Campaign status: issue-514 / OfType-Cast type selection

## Campaign state

Status: met
Form: incremental   Overlay: pdca-dotnet (inherited pdca-coder, nextorm-pdca project overlay; per-step selection by PLAN)
Goal: engine-backed OfType<TResult>/Cast<TResult> over mapped sources, exposed through native LINQ once supported, with reasoned refusal bound to mapping limitations for inexpressible shapes; delivered result includes composition with Where/OrderBy/Select; a provider-only rewrite, blanket refusal, or feasibility finding alone is not the delivered result
Global acceptance: U1 autonomous mode (no routine approvals/questions); U2 autocommit explicitly authorized by the user for this work (commits only; NO push — push stays with the user); U3 scope: all CURRENTLY OPEN tasks in milestone 1.1.6, EXCEPT issue #459 (explicitly excluded, never touch); item criteria 514-S1, 514-S2, 514-S3, 514-S4, 514-D1, 514-D2, 514-D3, 514-D4 (exact text in the frozen item plan .pdca/collection-milestone-1.1.6-r2/items/issue-514/plan.md); #459 exclusion: never plan/execute/count/modify/close #459, its files/worktrees are foreign
Recipe: no numeric metric; knowledge increment — the entry scope is a bounded determination of mapping expressibility (same/base/derived targets, incompatible and NULL inputs); outcome is the distinction between expressible behavior and specific mapping limitations, not a choice of API or implementation; credit only an evidenced determination with composition and comparability; no baseline yet exists — this campaign's step 1 computes it
Allowed surface: engine type-selection representation (QueryCommand/builders/SQL renderers), NextormQueryProvider mapping once the capability lands, tests/docs (EN+RU for the eventual public-API change)
Increment unit: decision-relevant knowledge (step 1), later an implemented capability
Floor: — (knowledge increment, no numeric floor)   Target: next decision (which shapes are expressible vs refused on which mapping limitation)
Preparation ref: .pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md@r1
Commit policy: auto (explicit user authorization: "autocommit explicitly authorized by the user for this work (commits only; NO push)")
Constraints: #459 foreign and untouched; nextorm.extensions out of scope; no push; memory gate before any build-capable dotnet (MemAvailable ≥ 2621440 kB, GC caps, --disable-build-servers -m:2 for builds); no credentials in logs; this step changes no product
Effort accounting: no autonomous cutoff; elapsed/observed values are accounting only
Baseline evidence: accepted — see ## Baseline record (step 1 ACT, 2026-12-11T08:19:27Z); evidence: steps/step-1/probe-run.log, regather1-run.log, regather2-run.log + regather2-run-record.md, check-report-3.md (sha256 b432731a…)
Evidence root: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/ (step evidence under steps/step-1/, steps/step-2/, steps/step-3/)
Steps: step 1 → basis: none (current-state step computes it) → credited: baseline as knowledge (accepted determination) → verdict: accepted → evidence: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather2-run-record.md, check-report-3.md; step 2 → basis: recorded step-1 baseline → credited: engine-backed OfType/Cast increment (committed slice 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8) → verdict: accepted (CHECK round 3, all eight criteria met) → evidence: steps/step-2/regather2-oracle-record.md, regather2-oracle-probe.log, regather2-benchmark-record.md, regather2-ttl-record.md, check-report-3.md (sha256 2b1af56e…); step 3 → basis: committed step-2 slice 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 → credited: refusal eligibility parity + downstream NULL-cast semantics + PG pass-through fix (committed slice 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8) → verdict: accepted (CHECK round 3, 514-S1/D1/D2/D4 met) → evidence: steps/step-3/round2-record.md, check-report-3.md (sha256 a5f21dca…)
Current step: 3   Phase: ACT   Cycle: 3   Plan revision: r1   Attempt: 2/3
Next-step seed: none — campaign `met` on whole-goal CHECK PASS (planner decision recorded verbatim in ### Step-boundary decision; pre-set completion condition satisfied); no new step
Accepted knowledge: step 1 accepted baseline — mapping split (same/base/incompatible/scalar-NULL not implemented, no fact missing; derived Person→Employee not expressible without discriminator/union metadata); composition rejection point at construction; evidence: ## Baseline record (scope: SQLite fixture at base a4fd5d69; limits: server providers and implemented semantics unverified; superseded: no); step 2 committed slice 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 — engine-backed OfType/Cast on the expressible mapped scope with typed discriminator-bound refusal for Person→Employee (scope: live SQLite + PostgreSQL 18 evidence; limits: other providers and integrated tree unverified; supersedes the step-1 "not implemented" state for the expressible shapes only); step 3 committed slice 0890a2d14dd30de694b522fabf69812688427a07 — both reported refusal shapes execute (object-over-string retype, identity chain fold, widening Cast→OfType fold), R1 object-conditional refusal re-justified by the demonstrated translation limitation, downstream NULL-cast failure exposed with upstream-exclusion control, PG derived pass-through physical naming fixed (scope: live SQLite + PostgreSQL 18 evidence; limits: other providers/integrated tree unverified; supersedes the step-2 blanket chained/object refusal state for those shapes)
Assumptions and unknowns: server-provider readiness not established (SQLite in-process is the supplied live resource); unknown mapping support is not presumed either way — step 1 probes it
Rejected approaches: none
Deferred: none
Blockers: none open — campaign `met` finalized (whole-goal CHECK PASS on the accepted step-3 slice 0890a2d14dd30de694b522fabf69812688427a07); campaign-level retrospective recorded verbatim and finalized in ## Lessons learned; issue #514 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/514;
Protected/foreign: #459 paths/worktrees (another active flow — never touch); other collection items' files/evidence; nextorm.extensions repository
Decisions: step 1 is a current-state determination only — no product change, no capability implementation (per frozen plan entry scope); step 2 boundary decision (planner, recorded unchanged in ### Step 2 #### PLAN record): implement engine-backed type selection on the expressible mapped scope, typed refusal for inexpressible Person→Employee, no new discriminator/union metadata in this step
Defect history: step-2 process defects `514-proc-pg-log-overwrite`, `514-proc-wrapper-exit-masking` (detail in ### Step 2 #### Defect history; spec docs/specs/design/D438-pdca-process-defects.md)
Checkpoint: campaign finalized `met` — accepted basis = lane 8 commit 0890a2d14dd30de694b522fabf69812688427a07 on `collection/milestone-1.1.6-r2/group-8` (steps 1–3 accepted, whole-goal CHECK PASS, remainder none); final counters N=3, r=1, n=2/3; campaign-level retrospective recorded and finalized in ## Lessons learned; lane worktree clean at the accepted tip, recorded as the completion commit (no new commit); issue #514 CLOSED (https://github.com/AlexeyShirshov/nextorm/issues/514); disposition closed; resume point: none for this campaign (outer collection handles group-8 `done`, not merged — see batch status)
Pending approval ref / Approval record: not applicable — autonomous mode
Stop verdict: `met` — whole-goal CHECK PASS (accepted) on lane 8 commit 0890a2d14dd30de694b522fabf69812688427a07; predicate holds on the accepted state, every original mandatory requirement verified, remainder none; evidence: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/whole-goal-check-report.md", "sha256": "99774deebf95be8bfb5ec572f1d61ffc0aa3033ddac2f85e020aa04e81357e96"}; counters N=3, r=1, n=2/3 (see ## Campaign outcome)

## Original task

Original task (verbatim): “pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459”
New-run instruction (verbatim): “скилы и агенты обновлены, запускай новый прогон”
Hard #459 exclusion (verbatim): "#459 must NOT be done in this run at all. It is being done separately, in parallel, and its status is inprogress (another active flow). Hands off: do not plan it, do not execute it, do not count it in any denominator/completeness criterion, do not modify its files/worktree, do not close it. In-scope = the other open milestone-1.1.6 issues only. If the other flow's in-progress work shares the tree/worktree, treat its touched paths as foreign ownership: never stage/revert/modify them for this run."
Issue #514 brief (verbatim source): the issue-514 section of .pdca/status/collection-milestone-1.1.6-r2.md §Input (title: Engine (QueryCommand): OfType/Cast type selection (LINQ provider currently NotSupported))

## Preparation record

Preparation ref: .pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md@r1 (preparation_state=ready; charter only — goal/search method, allowed surface, criteria, first-step entry scope; no baseline measured there, no runtime status created there)

## Baseline record

Accepted baseline (step 1 ACT, recorded 2026-12-11T08:19:27Z after CHECK round 3 `accepted`; no numeric metric — knowledge baseline bound to the frozen identity below):

- **Frozen identity:** lane 8 worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8`, branch `collection/milestone-1.1.6-r2/group-8`, base `a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d`, clean throughout; `preparation_ref`: .pdca/collection-milestone-1.1.6-r2/items/issue-514/preparation.md@r1.
- **Capture instrument / run record:** probe2 binary (sources `.pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe2/`) built rc 0 under the memory gate, then executed under the explicit shared record `timeout 120 env DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0 dotnet /tmp/opencode/probe514b/bin/Debug/net11.0/probe514b.dll`, exit 0, MemAvailable 5093684 kB at re-run; streamed output `.pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather2-run.log` (24 lines, diff-identical to round 1), record `steps/step-1/regather2-run-record.md`. Round-0 probe evidence: `steps/step-1/probe-run.log` (16/16 uniform refusal, sanity 3/3).
- **Current behavior:** `Queryable.OfType`/`Cast` over mapped sources uniformly throw `System.NotSupportedException` (UnsupportedShape) — 16/16 round-0 probes and 12/12 construction-only cases (rejection at query construction, before enumeration). Sanity controls 3/3 OK (mapped reads + scalar projection incl. NULL).
- **Mapping facts carried:** declared entity types materialize exactly (Person rows GetType()==Person; Employee rows GetType()==Employee incl. inherited Id/Name + own Salary); projected NULL values carried (1 null in Name scalars); `Person` mapping has no discriminator column and no subtype union with the separate `Employee` table (schemas Person(Id,Name) / Employee(Id,Name,Salary); Carol exists only in Employee); `p is Employee` refused at SQL translation (builder + LINQ); `p.GetType()==...` renders invalid SQL (diagnostic only, nonblocking).
- **Determination split:** same-type, base-widening, incompatible and scalar-NULL shapes = **not implemented today, no mapping fact missing (expressible once dispatch exists)**; derived Person→Employee = **not implemented AND not expressible** with the current mapping without new discriminator/union metadata.
- **Composition:** supported LINQ controls pass (Where; OrderBy+Select; Select). Both operators reject at construction (shared rejection point at the type-operator call), so downstream Where/OrderBy/Select after OfType/Cast cannot run today; whole-item `514-S4` remains open.
- **Accepted basis for step 2:** this determination. No product change produced it; delivered-capability criteria (514-S1/S2/S4 whole-item, 514-D1..D4) remain open and are not waived.

## Checkpoint

- Accepted basis: the committed step-2 increment (88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on `collection/milestone-1.1.6-r2/group-8`, 19 files) over the recorded step-1 baseline in `## Baseline record` (accepted current-state determination, step 1 CHECK round 3 `accepted`; step 2 CHECK round 3 `accepted`, all eight criteria met).
- Current step identity/state: step 2 ACT finalized (accepted increment committed; retrospective recorded verbatim in `### Step 2 #### Lessons learned`); campaign `running`, disposition `open`; phase ACT (boundary pending); counters N=2, r=1, n=1/3 unchanged; #514 not closed (campaign continues).
- Counters with outgoing values intact: N=2, r=1, n=1/3; defect history: step-2 process defects `514-proc-pg-log-overwrite`, `514-proc-wrapper-exit-masking` (spec `docs/specs/design/D438-pdca-process-defects.md`, committed with step 2).
- Next-step seed: step-boundary planner decision selects the next step; no next step is invented here.
- Resume point: step-boundary planner decision (next step opens only on that recorded decision; lane worktree group-8 HEAD = 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93).
- Step 3 opened (DO, N=3, r=1, n=1/3): planner decision recorded in ### Step 3 #### PLAN record — refusal eligibility parity (object-over-string-projection + OfType<Person>().Cast<Person>() chain) and downstream NULL-cast semantics; accepted basis remains committed step-2 slice 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; disposition open; resume point = step 3 DO in lane group-8.
- Step 3 DO blocked — host resource failure (two sessions, invalid_request_error tool_choice); no step-3 work confirmed; resume from step-2 committed basis 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; disposition open (pause, not a terminal outcome); counters N=3, r=1, n=1/3 unchanged; lane worktree 8 last verified clean at the step-2 commit.
- Step 3 DO recovered (post-blocker retry): prior unrecorded step-3 work found in lane group-8 (10 files, diff sha256 ef10edf3…) and adopted as-found; re-verified fresh (core/sqlite-tests/integration/core-tests builds 0/0; sqlgen 13/13, live SQLite 33/33, in-memory refusal 3/3, PostgreSQL 18 matrix 1/1, all EXIT=0); DO result recorded in ### Step 3 #### DO result; CHECK pending; counters N=3, r=1, n=1/3 unchanged; disposition open; resume point = step 3 CHECK.
- Step 3 boundary accepted (ACT finalized): accepted basis = committed step-3 increment 0890a2d14dd30de694b522fabf69812688427a07 on `collection/milestone-1.1.6-r2/group-8` (refusal eligibility parity + downstream NULL-cast semantics + PG pass-through fix; CHECK round 3 accepted, 514-S1/D1/D2/D4 met; counters N=3, r=1, n=2/3 unchanged); disposition open; resume point = step-boundary planner decision (next step or whole-goal STOP); #514 not closed; lane worktree clean at 0890a2d1….
- Step-boundary planner decision (recorded verbatim in ### Step-boundary decision below): STOP — `met` only on whole-goal CHECK PASS; accepted basis = lane 8 commit 0890a2d14dd30de694b522fabf69812688427a07 (steps 1–3 accepted, N=3, r=1, n=2/3, no new step); whole-goal final-CHECK brief + pre-set completion condition recorded there; counters unchanged; resume point = whole-goal CHECK verdict (PASS → ACT records `met`; otherwise return to PLAN at the boundary).
- Campaign finalized `met` (ACT preparation, 2026-12-11T14:15:56Z): whole-goal CHECK PASS recorded verbatim at {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/whole-goal-check-report.md", "sha256": "99774deebf95be8bfb5ec572f1d61ffc0aa3033ddac2f85e020aa04e81357e96"} (all eight criteria `514-S1`–`514-S4`, `514-D1`–`514-D4` met; 17/17 sqlgen, 37/37 live SQLite, 2/2 live PostgreSQL 18); Campaign state `Status: met`, ## Campaign outcome = `met`, remainder none; final counters N=3, r=1, n=2/3 unchanged; accepted basis = lane 8 commit 0890a2d14dd30de694b522fabf69812688427a07 (steps 1–3 accepted); disposition closed for this invocation except the campaign-level retrospective — handoff packaged at {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/check-bd70d538976cbc01f616cf76903eaf47eaa216c1eb4f2f83a7e88b3af54b603a.md", "sha256": "bd70d538976cbc01f616cf76903eaf47eaa216c1eb4f2f83a7e88b3af54b603a"}, dispatch pending; resume point = campaign-level retrospective report recording in ## Lessons learned (no commit/close/push in this preparation session).

### Step-boundary decision (planner, recorded verbatim)

**STOP — `met` only on whole-goal CHECK PASS.**
**Accepted basis:** #514, lane 8, commit `0890a2d14dd30de694b522fabf69812688427a07`. Steps 1–3 remain accepted; `N=3`, `r=1`, `n=2/3`. No new step.
**Reason:** Step 3 addressed both blockers from the prior whole-goal CHECK. The widening chain and compatible `Person` control execute, and the retained plain object-conditional refusal is tied to the underlying projection's demonstrated SQL translation failure. A downstream predicate no longer hides the NULL-to-`int` cast failure, while upstream exclusion succeeds. No known gap warrants another increment; step 3's local PASS does not substitute for a whole-goal verdict.
**Whole-goal final-CHECK brief:** Judge the accepted basis against the original #514 task and all canonical criteria `514-S1`–`514-S4` and `D1`–`D4`, under the unchanged scope and constraints. Cover engine-backed `OfType`/`Cast` over mapped sources, native LINQ exposure, and composition with `Where`, `OrderBy`, and `Select`. Apply the original NULL-skip and cast-failure requirements. A refusal is acceptable only when justified by a demonstrated mapping or translation limitation, not missing implementation.
**Pre-set completion condition:** PASS on every mandatory criterion and original requirement routes this STOP directly to ACT to record `met`. If any mandatory requirement is unmet or unverified, do not record `met`; return the finding to PLAN for a new boundary decision without reopening steps 1–3.

## Step records

### Step 1

#### Current state

- task: `issue-514` · form: `incremental` (campaign item in collection milestone-1.1.6-r2, group 8) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: current-state (first) step — bounded determination of what the current mapped-source contract can express for OfType/Cast over same-, base- and derived-type targets, including incompatible and NULL inputs; no product change
- status path: `.pdca/status/issue-514-campaign.md`
- goal: establish the current-state / mapping-expressibility boundary (basis → observable) for #514
- phase: `ACT` · record: `completed` · outcome: `accepted` (current-state step; baseline recorded; awaiting step-boundary planner decision)
- source: collection item #514, group 8, lane worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8 on branch collection/milestone-1.1.6-r2/group-8, base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d · context refs: preparation.md@r1, plan.md (frozen item plan)
- criteria: step-1 acceptance = knowledge increment: an evidenced determination with composition and comparability, bound to the frozen base; a forecast substituted for a result, denominator drift or a dropped row is a failure (exact step brief in the DO dispatch; global criteria in the frozen plan)

#### Original task

By reference to the single verbatim ## Original task of this campaign file (source: collection input item #514 in .pdca/status/collection-milestone-1.1.6-r2.md §Input, issue-514 section).

#### PLAN record

By reference to the frozen item plan (complete persisted artefact): .pdca/collection-milestone-1.1.6-r2/items/issue-514/plan.md (sha256 96ac339c7e1b93eea03e91c82bc468ff2d0174e0e31d6be308a75563b0af83e0, as pinned in the preparation charter). Step 1 brief (six blocks) is the initial-PLAN entry scope: current-state determination only; no implementation.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Completed (no product change; executable probes only, bound to base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d in lane worktree group-8):

- Probe program (source persisted at .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe/Program.cs and probe514.csproj; built from /tmp/opencode/probe514 against the worktree's nextorm.sqlite project) exercised 3 sanity queries and 16 OfType/Cast probes over a temp-file SQLite database (Person table with a NULL Name row; Employee derived table). Full log: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe-run.log (run rc 0; build rc 0 with 0 warnings/0 errors under the memory gate, MemAvailable 3978468 kB at build; worktree `git status --porcelain` clean after the run).
- Sanity (all OK): From<Person>().ToList() → 1,2,3; From<Employee>().ToList() → 1:100,2:200; Name scalar projection incl NULL → Alice,<null>,Bob. The mapped-source harness itself is sound, so the refusals below are attributable to the operators, not the fixture.
- Current LINQ behavior: every OfType/Cast probe — same-type (Person→Person), derived (Person→Employee), base (Person→object, Employee→Person), same-type-from-derived-source (Employee→Employee), incompatible (Person→string, objectified Id→string), then-Where composition, Count terminal, and scalar sources incl. the NULL Name row — throws System.NotSupportedException with the uniform UnsupportedShape message "NextORM IQueryable supports non-indexed Queryable.Select directly on its own root or after non-indexed Queryable.Where operators on that root, optionally followed by Distinct, ordering, or paging." The refusal happens at CreateQuery time (when Queryable.OfType/Cast builds the expression), before any SQL or execution; no probe returned rows, so no skip/failure/NULL semantics exist today for any target relation.
- Why (source-bound): src/nextorm.core/Query/Linq/NextormQueryProvider.cs defines MethodInfo only for Select/Where/Distinct/OrderBy/ThenBy/Skip/Take/Count-family etc. (lines 9-50); IsCommand (lines 245-251) has no OfType/Cast arm, so RequireCommand → UnsupportedShape (lines 241-243). `git grep` over src/** finds zero OfTypeDefinition/CastDefinition/Queryable.OfType/Queryable.Cast dispatch references (rc 1, no matches).
- Engine surface: reflection over the built assemblies shows EntityBuilder<Person> and QueryCommand<Person> expose no public OfType/Cast methods (empty result), so there is no builder/engine entry point either.
- Mapping expressibility: IEntityMetadata members are Properties/TableName/Schema/IsTableNameAuto/DynamicColumnsStore/Filters/Relationships — nothing carries a discriminator, base/derived or subtype concept; no type in NextORM.Core is named *Discriminator*/*Inheritance*. The engine states the boundary explicitly in src/nextorm.core/Visitors/Core/BaseExpressionVisitor.cs:963-970: "the engine has no discriminator and no runtime type switch", and type-test expressions (TypeIs/TypeEqual) are refused unconditionally. A derived CLR type (Employee : Person) maps conventionally to its own table (probe From<Employee> read the Employee table incl. inherited columns) — there is no single-table-inheritance discriminator and no union-of-subtype-tables mechanism in the current contract.
- Incompatible / NULL findings: with no dispatch at all, incompatible targets and NULL elements are indistinguishable today — both hit the same blanket NotSupportedException at query construction; OfType skip semantics and Cast failure semantics (incl. NULL passes-as-null vs failure) are therefore currently inexpressible in every shape, and the refusal is not bound to any specific mapping limitation (it is the generic unsupported-shape message).

Determination (candidate knowledge for CHECK): expressible today = nothing for OfType/Cast (any source/target relation, incl. same-type identity and scalar sources); the mapping limitations to bind a future refusal to are (a) no discriminator/runtime-type metadata in IEntityMetadata, (b) one conventional table per mapped type with no subtype union, (c) engine type-tests refused by design (BaseExpressionVisitor.cs:963-970). A future engine step must add the representation (and then the provider dispatch) or refuse with reasons bound to (a)-(c); a same-type identity shortcut would still need NULL handling per 514-D2/D3.

**Re-gather round 1 (CHECK → DO, actions `514-bootstrap-mapping` + `514-bootstrap-composition`; same frozen base a4fd5d69, no product change).** Probe 2 sources persisted at .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe2/ (Program.cs, probe514b.csproj); build rc 0 (0 warn/err, MemAvailable 4073420 kB ≥ gate); run rc 0 under `timeout 120`; full log: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather1-run.log; worktree clean after.
Mapping-fact positive controls (all OK): C1 Person rows materialize exactly as declared type (3 rows, all GetType()==Person); C2 Employee rows materialize as Employee carrying inherited Id/Name plus own Salary (salaries 100,200; names Alice,Carol); C3 NULL values carried (names Alice,<null>,Bob; nullCount=1); C4/C4b table schemas Person(Id,Name) / Employee(Id,Name,Salary) — no discriminator/type column; C5 subtype rows live in separate tables (Carol exists only in Employee, invisible to a Person source) — no subtype union. Type-test boundary: C6 builder `Where(p is Employee)` and C7 LINQ same both throw NotSupportedException "SQL translation of type-test expressions (TypeIs/TypeEqual) is not supported" at translation; C8 `p.GetType()==typeof(Employee)` is not cleanly refused (renders invalid SQL, SqliteException near "=") — diagnostic only, recorded honestly, out of this step's scope.
Case-by-case determination (not implemented vs not expressible): same-type Person→Person — NOT IMPLEMENTED today, no mapping fact missing (declared type carried C1; entity rows never NULL — NULL occurs only inside columns C3), expressible as identity once dispatch exists (scalar-source NULL-element handling still per 514-D2/D3). Base Person→object and Employee→Person widening — NOT IMPLEMENTED, no subtype fact needed (every row assignable by declared type). Derived Person→Employee — NOT IMPLEMENTED and NOT EXPRESSIBLE with the current mapping: it needs a per-row subtype fact the mapping does not carry (C4 no discriminator column, C5 separate tables, C6/C7 type tests refused); requires new mapping metadata (discriminator or union), not dispatch alone. Incompatible Person→string — NOT IMPLEMENTED; assignability decidable from declared types at construction (OfType empty / Cast always-fail), no subtype fact missing. NULL inputs — entity sources have no NULL elements (C1); scalar NULLs are carried (C3), so OfType NULL-skip (IS NOT NULL) and Cast NULL pass-through are expressible in principle — NOT IMPLEMENTED today (I10/I11 below).
Composition (`514-bootstrap-composition`): matched supported LINQ controls K1 Where (count 2), K2 OrderByDescending+Select (3,2,1), K3 Select scalar (Alice,<null>,Bob) all pass. Construction-isolated cases I1–I12 (both operators × same/derived/base/incompatible, Where-filtered upstream source, scalar NULL sources, Employee→Person widening) ALL throw NotSupportedException at query CONSTRUCTION (provider CreateQuery), before any enumeration — a shared rejection point at the type-operator call itself. Downstream Where/OrderBy/Select after OfType/Cast are therefore never invoked and are redundant to probe further; upstream composition does not change the rejection point (I9).

**Re-gather round 2 (run-safety record only).** Original round-1 record did not establish the probe-process memory cap (GC caps were on the build command only), so compliance was not recoverable; the focused probe was re-run once on the unchanged base a4fd5d69 (lane 8, clean) with both caps explicit: `timeout 120 env DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0 dotnet /tmp/opencode/probe514b/bin/Debug/net11.0/probe514b.dll` → exit 0; effective cap 0x60000000 = 1610612736 bytes GC heap per probe process. Streamed output: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather2-run.log (24 lines, diff-identical to regather1-run.log); shared run record: .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather2-run-record.md. No new mapping/composition cases; not-implemented vs not-expressible distinction unchanged. Recheck pending.

#### CHECK record

Verdict: `not accepted` (step 1 criteria `unverified`; `514-S3` pre-engine clause, `G1`, `G2`, `G3` met). Counters unchanged: N=1, r=1, n=1/3. Routed CHECK → DO as bounded re-gather round 1 with two blocking actions (`514-bootstrap-mapping`, `514-bootstrap-composition`). Report persisted verbatim: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-1.md", "sha256": "7f913d96a1675c1daccd880275cfaea5db728bf80c1a274a4c5b648cba411618"}. Baseline NOT recorded; no change-producing step started.

Re-CHECK round 2: verdict `not accepted` again (step-1 criterion still `unverified` on run-safety record only; `514-S3`/`G1`/`G2`/`G3` met; both prior substantive gaps resolved, no further mapping/composition cases requested). Routed CHECK → DO re-gather round 2/2: one shared run record with exact probe invocation + effective runtime memory cap. Report persisted verbatim: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-2.md", "sha256": "0fb75e956c465e7fe603434d2bfd52569ae58628baf7d43cf6d92b53227b3804"}. Counters unchanged N=1 r=1 n=1/3; baseline still not recorded.

Re-CHECK round 3: verdict `accepted`. Matrix: step-1 determination `met`; `514-S3` pre-engine clause `met` (12/12 construction refusal); `G1`/`G2`/`G3` `met`. Run-safety gap resolved by the capped replacement run (older run cap remains unverified; acceptance rests on the replacement). C8 confirmed nonblocking diagnostic. Routed CHECK → ACT. Report persisted verbatim: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-3.md", "sha256": "b432731a356df5cd95ea1ecfc3ed154eb8c9ce03bb48687ec92fc629fb11d89b"}. Counters unchanged N=1 r=1 n=1/3. Baseline recording is ACT's next write (not done in this preparation turn).

#### ACT record

Record: completed; outcome: accepted (current-state step). The accepted determination is recorded as the campaign `## Baseline record` (above) — the credited increment is the baseline as decision-relevant knowledge, not goal/capability progress. No product change, no commit (nothing to commit at this step). Counters: N=1, r=1, n=1/3 unchanged across all rounds (evidence-only re-gathers consumed no attempt). Remaining open: whole-item capability criteria 514-S1/S2/S4 + 514-D1..D4 (514-S4 composition explicitly not satisfied by this refusal evidence); server-provider behavior unverified. Handoff: step-boundary planner decision selects the first change-producing step (engine OfType/Cast capability candidate per plan); no next step is invented here.

#### Lessons learned

Recorded (retrospective report verbatim below; ACT completed on this record):

## ACT retrospective — #514, step 1

1. **Verification design — distinguish missing support from missing mapping information.** The first probe showed that both operators were refused, but the same refusal could not explain what the mappings could express. Positive controls on the same fixture showed which facts the engine already carried; construction-only probes showed where both operators stopped, without repeating downstream combinations that could never run. For future bootstraps, pair refusal probes with controls that demonstrate the relevant mapping facts. Evidence: `check-report-1.md`, `regather1-run.log:1–24`.
2. **Run provenance — record limits on the process that executes the probe.** The build’s GC settings did not establish a memory cap for the separately launched probe. That gap required one rerun, which reproduced all 24 outcomes. Capture the exact invocation, probe-process limits, exit status and streamed-log path together on the first run. Evidence: `check-report-2.md`, `regather2-run-record.md:4–12`.

**Limits and uncertainty:** The evidence covers one SQLite fixture. Server-provider behavior and implemented skip, cast-failure, NULL and composition semantics were not exercised. The older probe’s memory cap remains unverified; the replacement run supplied that evidence. The `GetType()` SQL error was an out-of-scope diagnostic. The ACT record is still pending in the supplied status; no STOP payload applies.

**Retrospective complete.** Analysis only; no changes to the originating result or counters.

#### Revision history

none

#### Defect history

none

#### Changed files

- .pdca/status/issue-514-campaign.md → created (campaign runtime status)
- .pdca/status/collection-milestone-1.1.6-r2.md → item #514 row + one progress-log line (batch mirror)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe-run.log → probe run log (new)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe/Program.cs, probe514.csproj → probe sources (new)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-1.md → CHECK report verbatim (new)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather1-run.log + probe2/Program.cs, probe2/probe514b.csproj → re-gather round 1 evidence (new)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-2.md, regather2-run.log, regather2-run-record.md → re-CHECK round 2 report + round-2 run-safety evidence (new)
- no product files changed

#### Git state

status path: .pdca/status/issue-514-campaign.md — created this cycle · untracked (durable on disk, not committed) · task-owned delta: the files listed under Changed files; no product change pending commit; no staging or commit performed in this step (current-state step; auto-commit applies only after an accepted change-producing step)

#### Progress log

Pointer to the shared campaign log: ## Progress log of this file (single chronology). This step: Step 1, Cycle N=1, r1, n=1.

### Step 2

#### Current state

- task: `issue-514` · form: `incremental` (campaign item in collection milestone-1.1.6-r2, group 8) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: product increment — engine-backed type selection (`OfType<TResult>`/`Cast<TResult>`) on the expressible mapped scope established in step 1, exposed through native LINQ where engine-backed, with typed refusal for the inexpressible `Person` → `Employee` shape; no new discriminator/union metadata
- status path: `.pdca/status/issue-514-campaign.md`
- goal: working engine-backed `OfType<TResult>` and `Cast<TResult>` behavior on existing mappings (basis: accepted step-1 determination in ## Baseline record)
- phase: `ACT` · record: `completed` · outcome: `accepted (committed 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; #514 not closed, campaign continues)`
- source: collection item #514, group 8, lane worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8 on branch collection/milestone-1.1.6-r2/group-8, base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d · context refs: preparation.md@r1, plan.md (frozen item plan), ## Baseline record (accepted step-1 basis)
- criteria: `514-S1`–`514-S4`, `514-D1`–`514-D4` (exact text in the frozen item plan .pdca/collection-milestone-1.1.6-r2/items/issue-514/plan.md; step-2 acceptance per #### PLAN record below)

#### Original task

By reference to the single verbatim ## Original task of this campaign file (source: collection input item #514 in .pdca/status/collection-milestone-1.1.6-r2.md §Input, issue-514 section).

#### PLAN record

NEXT STEP — #514, Step 2: engine-backed type selection on existing mappings
Incremental · `N=2` · `r=1` · `n=1/3`

1. **GOAL / PLACE IN CHAIN.** Turn Step 1's accepted finding into working `OfType<TResult>` and `Cast<TResult>` behavior in the query engine. Native LINQ exposes the behavior only where the engine backs it. This is a product increment under the unchanged `514-S1`–`514-S4` and `D1`–`D4`, not another feasibility step.

2. **CURRENT STATE / ACCEPTED BASIS.** Step 1 is CHECK-accepted and ACT-recorded in `.pdca/status/issue-514-campaign.md`. Both LINQ operators currently refuse. Same-type, base-widening, statically incompatible, and scalar-NULL cases lack implementation, not mapping facts. The tested `Person` → `Employee` selection additionally lacks discriminator or subtype-union metadata. Existing `Where`/`OrderBy`/`Select` controls pass. Do not reopen the baseline.

3. **HARD CONSTRAINTS.** Scope is limited to engine type selection in QueryCommand/builders/SQL rendering, LINQ mapping only when engine-backed, direct builder/SQL and live tests, and EN+RU documentation for public API changes. Protect #459 paths and worktrees, other collection items' files, and the `nextorm.extensions` repository. Commit policy is authorized `auto` for accepted in-scope changes only; no push and no autonomous cutoff. Project rules apply, including warnings as errors, CRLF, CPM, codegraph-first, FluentAssertions, the build memory gate, and required live integration evidence. A provider-only rewrite, blanket refusal, or feasibility note is not a product increment.

4. **SCOPE / CONTROLS.** Bound the change to the expressible cases established in Step 1. Preserve ordinary `Where`/`OrderBy`/`Select` without type selection and keep `Person` → `Employee` as the negative mapping control. Compare behavior qualitatively under equivalent mapping, input, and NULL conditions; baseline probe counts are not thresholds. The frozen live-test requirement applies; DO and CHECK choose their methods.

5. **ACCEPTANCE / CREDIT.** The increment unit is an independently accepted engine-backed capability on the bounded mapped scope.
   - Under `514-S1`/`D1`, expressible cases execute through the engine. Inexpressible `Person` → `Employee` selection gives a typed refusal identifying the missing subtype mapping, not a generic refusal or invalid SQL.
   - Under `514-S2`/`D2`–`D3`, `OfType` yields only assignable, non-NULL rows. `Cast` retains compatible rows, preserves NULL where the target permits it, and fails according to CLR cast semantics on an incompatible row or a NULL that the target cannot represent. It neither filters nor coerces a failed cast.
   - Under `514-S3`–`514-S4`/`D4`, native `Queryable.OfType` and `Queryable.Cast` use the landed engine capability and compose with `Where`, `OrderBy`, and `Select`. Unbacked shapes remain typed refusals.

   Credit positive independent CHECK results without a size floor. An unmet or unverified mandatory outcome blocks product credit; confirmed learning from a rejected candidate can earn knowledge credit only. A local PASS advances the basis; only a whole-goal CHECK PASS permits `done`.

6. **TARGETS / EXCLUSIONS.** Engine anchors: `src/nextorm.core/Query/Commands/QueryCommand.cs:859`, `QueryCommand<TResult>` in `QueryCommand.TResult.cs`, and `DataContext/Sql/SqlBuilder.cs`. LINQ anchors: `NextormQueryProvider.cs:9–50,52–64,69–108,226–243`. Mapping context: `BaseExpressionVisitor.cs:963–970` and `DataContext/Meta/Entities/IEntityMetadata.cs`. Public contract anchors: the PublicAPI manifests, `docs/guide/32-inheritance-and-derived-entities.md:3–6,13–22,185`, `docs/advanced/limitations.md:73–74`, and their RU counterparts. New discriminator/union metadata, general `is`/`GetType()` translation, and unrelated provider work are not part of this step.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Recovered after host error (same DO attempt; counters unchanged N=2, r=1, n=1/3; no product repair was needed — the candidate was adopted as-found and re-verified on its current frozen state).

Prior host-interrupted session (reconstructed from the lane-worktree diff and the 18 unrecorded logs in steps/step-2/; all candidate files carry mtime 2026-12-11 14:24:10 +0500):
- Implementation (14 modified + 4 new test files; lane group-8, HEAD = base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d): engine `OfType`/`Cast` on `QueryCommand<TResult>` and `EntityBuilder<TEntity>` — same-type/widening/statically-incompatible/scalar cases execute through the source SQL shape (scalar `OfType` folds an element `IS NOT NULL` filter over a derived source; incompatible `OfType` selects no rows), per-element CLR conversion at materialization (`RowMapperFactory`, `MapperCacheKey`/`TypeSelectionKey`, plan-hash folding, Clone carry), and a typed `NotSupportedException` for narrowing derived targets naming the missing discriminator/subtype-union metadata. Native LINQ `Queryable.OfType`/`Queryable.Cast` dispatch in `NextormQueryProvider` onto the engine methods (engine refusal reaches the caller unwrapped; incompatible `Cast` also fails Count/Any instead of counting uncast rows). `PublicAPI.Unshipped.txt` +4 entries; EN+RU docs (`docs/guide/32-*`, `docs/advanced/limitations.md` and RU counterparts). New tests: in-memory refusal (3), SQLite SQL-generation (11), SQLite live matrix (25), PostgreSQL live matrix (1).
- Prior log progression (asserted there, not relied on here): build-core-1 failed (RS0016/CS9135) then builds passed; sqlgen 10/11 → 11/11; SQLite live 25/25; Postgres auth/column iterations → 1/1; core-full 4477/4477; sqlite-full 2458 pass / 3 fail / 1 skip. Because all 18 candidate files were CRLF-normalized together after those runs and the host failed before any status write, this recovery re-verified the frozen state (all 18 files checked LF-only=0 before the builds below).

Recovery verification on the frozen candidate (memory gate at every build-capable run: MemAvailable 5.09M–6.05M kB ≥ 2621440 kB; caps `DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0`; builds `--disable-build-servers -m:2`; logs streamed under steps/step-2/):
- build `nextorm.core` rc 0, 0 warnings/0 errors (`recovery-build-core.log`); build `nextorm.core.tests` rc 0 (`recovery-build-core-tests.log`); `TypeSelectionInMemoryRefusalTests` 3/3 rc 0 (`recovery-test-core-typeselection.log`).
- full `nextorm.core.tests` rc 2: 4476/4477 — sole failure `QueryCacheControlsTests.SlidingExpiration_Should_Evict_After_Ttl` (TTL timing under full-suite load); isolated rerun 1/1 rc 0 (`recovery-test-core-sliding-single.log`); the prior full run was 4477/4477. Declared a timing flake for CHECK to judge (`recovery-test-core-full.log`).
- build `nextorm.sqlite.tests` rc 0; `TypeSelectionSqlGenerationTests` 11/11 rc 0 (`recovery-test-sqlite-sqlgen.log`).
- classes `T275MaxRecursionHoistTests` + `ImplicitNavigationD5Tests` on the candidate: 4 pass / 3 fail rc 2 (`recovery-test-sqlite-3fail-classes.log`). Identical filter at clean base a4fd5d69 in the main checkout: same 4 pass / same 3 failures with the same messages rc 2 (`recovery-baseline-build-sqlite-tests.log`, `recovery-baseline-test-sqlite-3fail-classes.log`) — pre-existing baseline failures, unchanged by this candidate (baseline test files untouched). The prior sqlite-full log (2458/2462, same 3) is pre-normalization evidence and is not relied on.
- build `nextorm.integration.tests` rc 0, 0/0 (`recovery-build-integration-tests.log`).
- Live SQLite (file DB, in-process provider; run under `/tmp/opencode/integration/run.lock`): `TypeSelectionLiveTests` 25/25 rc 0 (`recovery-test-integration-sqlite-ts514.log`).
- Live server provider PostgreSQL 18.7 (existing wslc pg18 endpoint; connection via `NEXTORM_POSTGRES_CONNECTION` sourced from pg18-env.sh, credentials never logged): `TypeSelectionPostgresLiveTests` 1/1 rc 0, 0 skipped (`recovery-test-integration-postgres18-ts514.log`). Transparency: a first recovery attempt failed rc 2 with a connection-string format `ArgumentException` from my harness (product code not reached); corrected by sourcing the env file in bash, rerun passed — the passing rerun overwrote that attempt's recovery log file.

Candidate identity: lane worktree group-8 at HEAD a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d, uncommitted; `git diff` sha256 4f074f54e0b5478ae2fa65fd4924c62689cad8e55da1d51f76ced9569cd57575 (14 files, +451/−13); untracked test file sha256s are recorded in the CHECK handoff packet.

Declared per-criterion status (DO declaration, not a verdict — CHECK judges):
- `514-S1`/`514-D1` declared met on the bounded expressible scope: engine representation + direct SQL-generation tests; `Person`→`Employee` typed refusal bound to missing discriminator/subtype-union metadata (builder, command, and LINQ).
- `514-S2`/`514-D2`/`514-D3` declared met: live SQLite (25) + PostgreSQL 18 (1) pin `OfType` = exactly the non-NULL assignable rows (NULL scalars skipped, entity rows never NULL) and `Cast` = retain compatible rows, NULL preserved for nullable targets, CLR failure (`InvalidCastException`; `NullReferenceException` for a NULL unboxed to a non-nullable target) on incompatible rows — never filtered or coerced; empty-source incompatible `Cast` yields no rows.
- `514-S3`/`514-S4`/`514-D4` declared met: native `Queryable.OfType`/`Cast` map onto the landed engine capability (unwrapped typed refusals for unbacked shapes) and compose with `Where`/`OrderBy`/`Select` before and after the selection in the live suites.

Limits declared: in-memory provider refuses type selection with a typed `NotSupportedException` (SQL-backed only); `OfType` over object-typed elements and chained type selections refuse with typed reasons; server live coverage is SQLite + PostgreSQL 18 (other server providers not run this step); the 3 pre-existing SQLite baseline failures and the 1 core-full TTL timing failure above are recorded, not hidden. No commit (auto-commit only at ACT after CHECK acceptance); no push; #459/foreign files untouched.

**Re-gather round 1 (CHECK → DO directed evidence; same frozen candidate, no product change, counters unchanged N=2, r=1, n=1/3):**
- `514-type-selection-oracles`: verbose focused reruns on the frozen candidate (exact capped invocations in the record) — core 3/3, sqlgen 11/11, live SQLite 25/25, live PostgreSQL 1/1, all EXIT=0 with expected-vs-selected native IDs matching and per-case assertion bindings; LINQ→engine dispatch observed at `NextormQueryProvider.cs:51-56,257,357-358,499-542`. Record: `steps/step-2/regather1-oracle-record.md` (+ `regather1-test-*.log`, `regather1-*.xml`).
- `514-cached-path-acceptance`: acceptance benchmark EXIT=0, 12/12 cases (7 baseline + 5 CSV params now in the category); BDN totals 91.95s/74.62s candidate, 85.99s same-session base; Cached/Prepared time ratio 2.68→1.98 (Sep baseline 1.87, base same-session 1.25), alloc ratio 5.83 candidate = 5.82 base; investigation outcome noise/not reproduced, no comparable alloc growth. Record: `steps/step-2/regather1-benchmark-record.md`.
- `514-public-contract-baseline`: zero tracked baseline-test modifications (4 new test files only); PublicAPI.Unshipped exactly +4, shipped manifests untouched, 5 deleted src lines all internal; EN/RU guide 32:310-331 + limitations rows match API/refusal/NULL limits, no stale claims (minor note: guide omits Cast-fails-on-Count/Any nuance, nothing false). Record: `steps/step-2/regather1-compat-docs-record.md`.
- `514-core-ttl-attribution`: clean-base full core suite EXIT=0 4474/4474 incl. TTL (disposable base worktree, removed after); candidate full history pass-then-fail; class-level candidate/base both 11/11 EXIT=0. Attribution remains unverified on this record; not labeled infrastructure; no product defect confirmed. Record: `steps/step-2/regather1-ttl-record.md`.
- Process finding: first PostgreSQL recovery attempt recorded separately (EXIT=2 harness connection-string ArgumentException, raw log LOST after overwrite, searched unrecoverable); surviving pass preserved; round-1 reruns use fresh `regather1-*` filenames. Record: `steps/step-2/regather1-postgres-first-attempt-record.md`.
- Benchmark hygiene: benchmark runs rewrote 4 tracked `benchmarks/BenchmarkDotNet.Artifacts` files in lane/main; restored via `git checkout -- benchmarks/`; lane diff re-verified identical sha256 4f074f54…57575 (frozen candidate unchanged).

**Re-gather round 2/2 (CHECK → DO; no product change; counters unchanged N=2, r=1, n=1/3):**
- `514-type-selection-oracles`: complete verbatim assertion chains (incl. continuation lines) for direct-mapping, in-memory, object-source and chained refusals (`steps/step-2/regather2-oracle-record.md`); NULL-to-non-nullable failure bound by matched controls + row-restricted probe cases (null-row-only throws NullReferenceException, non-null-rows-only passes [10,30]); focused live probe covers Where/OrderBy/Select around `Cast` (before/after, NULL retained, incompatible still InvalidCastException, widening runtime preserved) and the `Any`/`AnyAsync` guard (incompatible Cast throws engine+LINQ+async, compatible true, OfType false) — 20/20 PASS EXIT=0 (`regather2-oracle-probe.log`, source retained `regather2-probe/`). Round-1 passing cases reused; matrix not rerun. No defect found.
- `514-cached-path-acceptance`: bounded matched WARM pair (quiet-host poll, back-to-back, `--no-build`): candidate Cached/Prepared 1.71 vs base 1.87, alloc ratio 5.89 vs 5.88, Cached mean −5.4%; both EXIT=0. Round-1 timing signal not reproduced under matched conditions. Record: `steps/step-2/regather2-benchmark-record.md`.
- `514-core-ttl-attribution`: controlled eviction diagnostic identical candidate==base in all 4 cases (A evicted, B present, C evicted, D present; `regather2-ttl-probe-*.log`); failure branches are assembly-fixture window-restore interference (`TimedDictionary.cs:39,51-53`); relevant files byte-identical both trees (sha256 verified). Candidate causation not established; mechanism is candidate-independent timing interference. Record: `steps/step-2/regather2-ttl-record.md`.
- Process defects recorded in #### Defect history (`514-proc-pg-log-overwrite`, `514-proc-wrapper-exit-masking`); separate spec owed in ACT.

#### CHECK record

Verdict: `not accepted` (all eight criteria `514-S1`–`514-S4`, `514-D1`–`514-D4` `unverified` on proof-completeness gaps; no implementation defect established). Routed CHECK → DO as bounded evidence re-gather round 1 with four actions (`514-type-selection-oracles`, `514-cached-path-acceptance`, `514-public-contract-baseline`, `514-core-ttl-attribution`) plus the PostgreSQL overwritten-log process finding. Counters unchanged: N=2, r=1, n=1/3. Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-1.md", "sha256": "75c13f8e517cb9a6cdcf3e26c06b9b9052569e37f063aecc13ebd38c616d8f57"}.

Re-gather round 1 complete (2026-12-11T10:10:55Z, same attempt, no product change): oracle record + benchmark record + compat/docs record + TTL record + PostgreSQL first-attempt record under `steps/step-2/regather1-*` (see #### DO result). Recheck handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-7bfd3a3b46446d6cd6a681b37ed4c0f487d25786d2dbc1a9b2fe35fca8fea296.md", "sha256": "7bfd3a3b46446d6cd6a681b37ed4c0f487d25786d2dbc1a9b2fe35fca8fea296"}. Counters unchanged N=2, r=1, n=1/3; recheck pending.

Re-CHECK round 2: verdict `not accepted` again. Matrix now: `514-S2`, `514-S3`, `514-D2` met; `514-S1`, `514-S4`, `514-D1`, `514-D3`, `514-D4` unverified (refusal reason bindings incl. continuation lines, NULL-to-non-nullable binding, `Cast` composition, `Any` path); cached-path timing and TTL attribution still unverified (both >20% over same-session base 1.25 in candidate runs; TTL failure confirmed, attribution open). Routed CHECK → DO round 2/2 with three actions (`514-type-selection-oracles`, `514-cached-path-acceptance`, `514-core-ttl-attribution`) + process-defect recording. Counters unchanged: N=2, r=1, n=1/3. Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-2.md", "sha256": "2748939555f6e04e262597fa138afe1c4175579d5ea0dbe7d0266f4e46533afc"}.

Re-gather round 2/2 complete (2026-12-11T10:21:29Z, no product change): oracle bindings + probe, warm matched benchmark pair, TTL eviction diagnostic, process defects in #### Defect history (see #### DO result). Recheck handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-dc4dfd7d5d13ff60bca2c55cb1af26aca2ab61a6b865f04d1bdc600ddb0d9795.md", "sha256": "dc4dfd7d5d13ff60bca2c55cb1af26aca2ab61a6b865f04d1bdc600ddb0d9795"}. Counters unchanged N=2, r=1, n=1/3; recheck pending.

Re-CHECK round 3: verdict `accepted`. Matrix: all eight `met` (`514-S1`–`514-S4`, `514-D1`–`514-D4`) on the unchanged candidate — core 3/3, sqlgen 11/11, live SQLite 25/25, live PostgreSQL 18 1/1, probe 20/20, all exit 0 no skips. Nonblocking dispositions: cached-path signal not reproduced (warm pair 1.71 vs 1.87, alloc 5.89 vs 5.88); TTL failure + baseline fixture fragility confirmed, exact historical interleaving unverified, no candidate regression, full run not relabeled green; compatibility/docs verified, 3 SQLite baseline failures refuted as regression; PG overwrite/wrapper process defects confirmed (ACT to record both keys in the separate internal process-defect spec and link it). Routed CHECK → ACT. Counters unchanged: N=2, r=1, n=1/3. Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-3.md", "sha256": "2b1af56e3b28400d88a73101fa5e48497d04d1aaffe4b784401d97441dea3d1e"}.

#### ACT record

Record: completed; outcome: accepted (engine-backed type-selection increment). The accepted candidate was committed on `collection/milestone-1.1.6-r2/group-8` as 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 (19 files: 14 modified + 4 new tests + `docs/specs/design/D438-pdca-process-defects.md`; CRLF-normalized before staging; explicit-path staging only). No push. Issue #514 is NOT closed — the campaign continues; this step credits only the bounded engine-backed OfType/Cast slice (live evidence SQLite + PostgreSQL 18; TTL failure preserved as recorded, benchmark signal not reproduced). Counters: N=2, r=1, n=1/3 unchanged. Retrospective recorded verbatim in #### Lessons learned. Handoff: step-boundary planner decision selects the next step; no next step invented here.

#### Lessons learned

Recorded (retrospective report verbatim below; ACT completed on this record):

## ACT retrospective — #514, step 2

1. **Verification design — capture what each test proves, not just that it passed.** The first handoff had passing totals but no selected test IDs or assertion details. The next record captured the IDs but omitted assertion continuations, making reason-specific refusals look like bare exception checks. For future handoffs, record expected versus executed IDs, complete failure assertions, and matched positive controls from the first run. The focused SQLite probe filled the remaining NULL and composition gaps without rerunning the unchanged matrix.  
   *Evidence:* `check-report-1.md`, `check-report-2.md`, `regather2-oracle-record.md`, `regather2-oracle-probe.log`.

2. **Regression attribution — match conditions for performance and isolate mechanisms for intermittent failures.** The early timing signal did not recur in a matched warm comparison. The TTL probe reproduced the failed eviction pattern on both base and candidate by controlling when the fixture reset the expiry window. For future cycles, compare warm builds under comparable load from the start and use a targeted diagnostic for intermittent assertions rather than rerunning until green.  
   *Evidence:* `regather1-benchmark-record.md`, `regather2-benchmark-record.md`, `recovery-test-core-full.log`, `regather2-ttl-record.md`.

3. **Run provenance — preserve each attempt and propagate the runner's exit code.** The corrected PostgreSQL run overwrote the first attempt's raw log, and the wrapper returned 0 even though the runner exited 2. Use a fresh log path for every execution and return the runner's actual status through every wrapper layer. Later gathers used separate logs and corrected exit propagation.
   *Evidence:* `regather1-postgres-first-attempt-record.md:3–11`; campaign defect history `514-proc-pg-log-overwrite` and `514-proc-wrapper-exit-masking`.

**Limits:** Live evidence covers SQLite and PostgreSQL 18, not other providers or the integrated tree. The original PostgreSQL failure log is absent, the exact historical TTL interleaving is unknown, and the benchmark does not establish a speedup. No STOP payload applies.

**Retrospective complete.** Analysis only; no new verification, edits, or changes to the originating outcome or counters.

#### Revision history

none

#### Defect history

- `514-proc-pg-log-overwrite` — symptom: the first PostgreSQL recovery attempt's raw log was overwritten when the corrected rerun tee'ed to the same `recovery-test-integration-postgres18-ts514.log` path; root cause: DO reused one log filename for a corrected rerun instead of a fresh record. Effect: raw log lost (searched evidence root + /tmp/opencode, unrecoverable); reconstructed exit-2/diagnostic record substituted. Evidence: `steps/step-2/regather1-postgres-first-attempt-record.md`, `check-report-2.md`. Observed: step 2, n=1 (recovery round); applied fix count: 0 in product (prevention applied in-process: fresh `regather1-*`/`regather2-*` filenames). Spec: `docs/specs/design/D438-pdca-process-defects.md` (created in lane group-8 and committed with step 2 as 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93).
- `514-proc-wrapper-exit-masking` — symptom: the python wrapper around the first PostgreSQL attempt reported rc 0 although the inner `dotnet test` exited 2, because the inner bash ended with `echo EXIT=…` instead of `exit $rc`. Effect: wrapper-level exit masked the runner failure (the in-log EXIT=2 line + transcript preserved the true status). Evidence: `steps/step-2/regather1-postgres-first-attempt-record.md`. Observed: step 2, n=1 (recovery round); prevention applied in-process (later wrappers end `exit $rc` and verify PIPESTATUS). Separate process-defect spec owed in ACT.

#### Changed files

Candidate (authored by the prior session in lane worktree group-8; adopted and verified by recovery, no product repair):
- docs/advanced/limitations.md, docs/guide/32-inheritance-and-derived-entities.md, docs/ru/advanced/limitations.md, docs/ru/guide/32-inheritance-and-derived-entities.md → modified (EN+RU type-selection docs)
- src/nextorm.core/Builders/Entity/EntityBuilder.cs, src/nextorm.core/DataContext/Mapping/MapperCache.cs, src/nextorm.core/DataContext/Mapping/RowMapperFactory.cs, src/nextorm.core/PublicAPI.Unshipped.txt, src/nextorm.core/Query/Commands/QueryCommand.Clone.cs, src/nextorm.core/Query/Commands/QueryCommand.Prepare.cs, src/nextorm.core/Query/Commands/QueryCommand.TResult.cs, src/nextorm.core/Query/Commands/QueryCommand.cs, src/nextorm.core/Query/Linq/NextormQueryProvider.Existence.cs, src/nextorm.core/Query/Linq/NextormQueryProvider.cs → modified (engine type selection + LINQ mapping + PublicAPI)
- tests/nextorm.core.tests/InMemory/TypeSelectionInMemoryRefusalTests.cs, tests/nextorm.integration.tests/Postgres/Live/TypeSelectionLiveTests.cs, tests/nextorm.integration.tests/Sqlite/TypeSelectionLiveTests.cs, tests/nextorm.sqlite.tests/SqlGeneration/Guards/TypeSelectionSqlGenerationTests.cs → new (untracked in the lane worktree)
Recovery writes (this session):
- .pdca/status/issue-514-campaign.md → step-2 DO result / changed files / git state / progress recorded (main checkout, on disk)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/recovery-*.log → recovery build/test/baseline evidence (new; prior session's 18 logs preserved untouched)
- no other source files changed; builds wrote only ignored bin/obj artifacts (lane worktree, plus the main checkout for the baseline comparison run — its src/tests/docs stayed clean)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-1.md → CHECK round-1 report verbatim (CRLF, new); regather1-*.log/.xml/.md → re-gather round-1 evidence (new: oracle record, benchmark + baseline-base logs/records, compat/docs + TTL + PostgreSQL-first-attempt records, check-brief-step2-regather1.md + pinned recheck handoff check-7bfd3a3b….md); disposable baseline worktree created for the TTL/benchmark base runs and removed afterwards; benchmark-rewritten tracked artifacts restored (candidate diff sha unchanged)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-2.md → re-CHECK round-2 report verbatim (CRLF, new); regather2-* → round-2/2 evidence (new: oracle record + probe source/logs, warm benchmark pair logs/record, TTL diagnostic logs/record + probe source, check-brief-step2-regather2.md + pinned handoff check-dc4dfd7d….md); disposable baseline worktree recreated for TTL/warm-base runs and removed again; benchmark artifacts restored again (candidate diff sha re-verified 4f074f54…57575)
- docs/specs/design/D438-pdca-process-defects.md → new in lane worktree (process-defect spec for keys `514-proc-pg-log-overwrite`, `514-proc-wrapper-exit-masking`; D435/D436/D437 taken on other lane branches, D438 next free)
- commit 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8 (19 files staged explicitly: the 14 modified + 4 new tests above + D438 spec) — ACT finalization; no push, worktree/branch retained

#### Git state

status path: .pdca/status/issue-514-campaign.md — modified this cycle (ACT finalization) · untracked on disk in the main checkout (durable, not in the lane commit) · lane worktree group-8: committed 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8 (19 files, explicit-path staging, CRLF-normalized first), worktree clean afterwards; no push, no merge, branch/worktree retained; batch row #514 updated by this ACT (in-progress kept, commit hash in footprint, one progress line)

#### Progress log

Pointer to the shared campaign log: ## Progress log of this file (single chronology). This step: Step 2, Cycle N=2, r1, n=1.
Recovered after host error (2026-12-11T09:46:11Z): prior session's unconfirmed candidate adopted as-found (no product repair), re-verified on the frozen CRLF state; see #### DO result. Counters unchanged N=2, r=1, n=1/3.


### Step 3

#### Current state

- task: `issue-514` · form: `incremental` (campaign item in collection milestone-1.1.6-r2, group 8) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=3` · revision: `r=1` · attempt: `n=2` (CHECK→DO correction increment)
- scope: refusal eligibility parity (linq2db parity for the reported `object` selection over the concrete `string` projection and the exact `OfType<Person>().Cast<Person>()` chain, with matched mapped-source controls) + downstream NULL-cast semantics on the nullable-score fixture; only the engine type-selection representation, `NextormQueryProvider` mapping, tests, and EN/RU docs in scope
- status path: `.pdca/status/issue-514-campaign.md`
- goal: close the two remaining gaps in the engine-backed OfType/Cast result — whether the two SQL refusals are justified by mapping limitations, and whether a downstream predicate can hide a NULL cast failure
- phase: `ACT` · record: `completed` · outcome: `accepted (committed 0890a2d14dd30de694b522fabf69812688427a07; #514 not closed, campaign continues)`
- source: collection item #514, group 8, lane worktree /home/alex/sources/nextorm-worktrees/milestone-1.1.6-r2/8 on branch collection/milestone-1.1.6-r2/group-8, comparison anchor step 2 commit 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 (clean) · context refs: preparation.md@r1, plan.md (frozen item plan), steps 1–2 accepted
- criteria: frozen `514-S1`/`514-D1`/`514-D2` (refusal eligibility) and `514-D4` (downstream NULL-cast) per #### PLAN record below; exact frozen criteria text in plan.md

#### Original task

By reference to the single verbatim ## Original task of this campaign file (source: collection input item #514 in .pdca/status/collection-milestone-1.1.6-r2.md §Input, issue-514 section).

#### PLAN record

NEXT STEP — #514, step 3 | N=3, r=1, n=1/3

1. **Accepted basis.** Steps 1–2 remain accepted. The comparison anchor is step 2 on lane 8, commit `88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93`. The whole-goal CHECK was `not accepted`, so the conditional STOP did not take effect. The goal, recipe, and frozen criteria are unchanged; this is a new step, not a revision of step 2.

2. **Requested and delivered result.** Close the two remaining gaps in the engine-backed OfType/Cast result: whether the two SQL refusals are justified by mapping limitations, and whether a downstream predicate can hide a NULL cast failure.

3. **Acceptance under the frozen criteria.**
   - **514-S1 / 514-D1 / 514-D2:** Resolve the applicable linq2db translation and parity for the reported `object` selection over the concrete `string` projection and the exact `OfType<Person>().Cast<Person>()` chain, with matched mapped-source controls on the frozen step-2 candidate. An in-scope, expressible shape must achieve parity instead of refusing and have reason-specific regression coverage. Any retained refusal must identify the concrete mapping limitation that makes that exact shape inexpressible. The `object-typed` and `single type selection` markers alone do not establish one.
   - **514-D4:** On the existing nullable-score fixture, engine and native LINQ must both expose the NULL cast failure for `Cast<int>()` followed by a predicate that would discard the NULL row if applied first. With explicit upstream NULL exclusion and otherwise identical composition, both must return the expected values without that failure.

4. **Scope and constraints.** Only the engine type-selection representation, `NextormQueryProvider` mapping, tests, and EN/RU docs are in scope. Preserve the accepted behavior; do not reopen the discriminator case or repeat the nonblocking findings. Leave #459, other items, and `nextorm.extensions` untouched. Project rules and the auto-commit-only policy remain in force: no push and no autonomous cutoff.

5. **Gaps and risks.** The refusals are observed, but their eligibility is unverified. The prior composition probe did not establish a product failure. Neither gap is grounds to assume parity, infeasibility, or a defect before the targeted comparison.

6. **Handoff and stop condition.** Carry the original task, frozen criteria, and constraints by reference. DO chooses implementation; CHECK chooses verification. STOP as `done` only after a whole-goal CHECK passes every mandatory criterion and original requirement. Otherwise return to PLAN at the boundary without marking the goal `met` or closing #514.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Recovered after host blockers (same DO attempt; counters unchanged N=3, r=1, n=1/3; prior unrecorded candidate adopted as-found and re-verified, no product repair). Full record: `.pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/adopt-record.md`.

Reconciliation: campaign status said "no step-3 work confirmed", but lane group-8 (HEAD `88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93`) held 10 modified files (362 insertions, 32 deletions; `git diff` sha256 ef10edf3fd0067df9f44d193f378727f831bf7e177c67c7cb1a9d3b583c55c1d, all CRLF) plus prior probe/linq2db/diag evidence under `steps/step-3/`. Coherent; adopted.

Implementation (prior session, adopted): object-source `OfType` over a projection boxing one concrete type retypes to it and executes (engine + LINQ); undetermined runtime-typed object elements keep a refusal naming the concrete limitation (no single concrete element type ⇒ no expressible null test/assignability fold). Chained selections fold where semantics are preserved (same-target identity; `OfType`→`Cast` keeps the filter; `OfType`→`OfType`; widening `Cast`→`Cast`); `Cast`→`OfType` and narrowing `Cast`→`Cast` keep typed refusals naming the cast-failure ordering limitation. Downstream `Where` after a NULL-failing scalar `Cast<int>()` passes NULL rows through (`predicate OR element IS NULL`) so the failure surfaces from the materializer. New tests: sqlgen 13 (was 11), live SQLite 33 (was 25); EN+RU docs updated (guide 32 + limitations).

linq2db parity (probes `probe-run3.log`, `linq2db-probe2-run3.log`, `diag-run2.log`): linq2db translates both reported shapes to SQL — candidate now does too. Declared divergences follow the frozen criteria, not linq2db: linq2db keeps the NULL row for object `OfType<object>` and applies downstream `Where` before the cast ([30]); native LINQ-to-objects oracle and frozen `514-D2`/`514-D4` require NULL skip and failure exposure respectively, and the candidate matches those.

Fresh verification (memory-gated, GC caps, streamed `adopt-*.log` under `steps/step-3/`; one sqlite-tests build started at MemAvailable 2369756 kB < gate, EXIT=0 — recorded in adopt-record): builds nextorm.core / nextorm.sqlite.tests / nextorm.integration.tests / nextorm.core.tests all EXIT=0 0/0; `TypeSelectionSqlGenerationTests` 13/13; live SQLite `TypeSelectionLiveTests` 33/33; `TypeSelectionInMemoryRefusalTests` 3/3; PostgreSQL 18 `TypeSelectionPostgresLiveTests` 1/1 EXIT=0 0 skipped.

Declared per-criterion status (DO declaration, not a verdict — CHECK judges): `514-S1`/`514-D1`/`514-D2` declared met for the step-3 shapes (object-over-string-projection and `OfType<Person>().Cast<Person>()` execute through the engine instead of refusing; retained refusals name concrete limitations); `514-D4` declared met (`Cast<int>()` + downstream `Where` throws `NullReferenceException` engine and LINQ; upstream NULL exclusion returns [30] both). Limits: new shapes' server evidence is SQLite + unchanged PG18 matrix; no commit in DO; no push; #459/foreign untouched.

**Re-gather round 1 (CHECK → DO; counters unchanged N=3, r=1, n=1/3).** Record: `steps/step-3/regather1-record.md` (+ `regather1-*.log`/`.xml`, probe sources `regather1-probe/`, `regather1-pgdiag/`). Every run gate-rechecked immediately before starting (refused once at 2613436 kB, exit 42, no run started).
- `514-step3-sqlgen-safe-run`: build gate 3491788 kB EXIT=0; 13-case selector gate 3728720 kB EXIT=0 13/13 on the unmodified adopted candidate (`regather1-build-sqlite-tests.log`, `regather1-test-sqlite-sqlgen.log` + XML 13 Pass exact-match). Sub-floor adopt build preserved, not relied on.
- `514-step3-retained-refusal-oracles`: probe 10/10 PASS EXIT=0 (nonzero-exit-on-fail design) — R1 undetermined-object, R2 Cast→OfType, R3 narrowing Cast→Cast each bound to its concrete fragment (engine+LINQ where applicable) with matched supported controls; 3 durable sqlgen tests added with the same fragments; suite 16/16 EXIT=0 (regather1 logs + XMLs).
- `514-step3-server-null-semantics`: new PG fact `Step3ServerNullSemantics_BoxedStringSkipAndDownstreamNullCastFailure` (boxed skip engine+LINQ, identity chain, Cast<int>→Where NRE engine+LINQ, upstream exclusion [30] both) — final run EXIT=0 2/2 0 skipped (`regather1-test-integration-postgres18-fix2.log` + XML).
- **Confirmed product defect found + fixed in-round (reported):** PG derived pass-through rendered member-name identifiers (`"Name"`/`"Score"`, 42703) vs emitted bare physical columns. Fix in `QueryCommand.QueryPreparer.cs` (boxing-unwrap in `TryGetUnconvertedMember`; physical-name rule inside `DerivedPassThroughColumn` for all branches). Red runs preserved (`regather1-test-integration-postgres18.log`, `-fix.log` EXIT=1; pgdiag run1→run4). Infra failures preserved (gate refusal exit 42; MSB4166 build EXIT=124 retried EXIT=0).
- Final candidate reruns after the fix: sqlgen 16/16, live SQLite 33/33, PG 2/2, all EXIT=0 (`regather1-*-fix2.log` + XMLs). Diff sha256 now 18da63e7cc5cd54b22e0a1ff4468c86a708bc3b1e08884a919a27a79d477049f (12 files). No commit; #459/foreign untouched.

**Correction round 2 (CHECK → DO product correction, n=2/3).** Record: `steps/step-3/round2-record.md` (+ `round2-*.log`/`.xml`, probe `round2-probe/`).
- R2 defect `514-step3-cast-oftype-widening-refusal` fixed: widening Cast→OfType now folds via the retype route to the original source type's normal OfType shape. Red pre-fix probe EXIT=1 (`round2-probe-run1.log`) → green ALL-PASS EXIT=0 (`round2-probe-run5.log`): engine+LINQ `Cast<object>().OfType<string>()` empty, `OfType<Person>` ids [1,2,3], scalar names [Alice,Bob] + LINQ Count 2; fail-capable `Cast<int>().OfType<long>()` keeps the ordering refusal. Durable tests replaced/added in sqlgen (17), live SQLite (37), PG fact.
- R1 determination: plain object-conditional projection renders invalid SQL (`selec…`, execution fails) while homogeneous string conditional and object-computed controls pass — the specific limitation is object-boxed conditional translation, independent of OfType. Refusal retained with corrected reason naming that limitation (+ homogeneous concrete conditional guidance); refusal tests updated with the new fragments (sqlgen/live/PG). EN+RU guide bullets updated.
- Final runs (gate-checked, diff sha256 296c8a55…7717e): sqlgen 17/17 EXIT=0, live SQLite 37/37 EXIT=0, PG 18 2/2 EXIT=0 0 skipped. Historical PG 42703 reds preserved. No commit; #459/foreign untouched.

#### CHECK record

Verdict: `not accepted` (step-3 criteria: `514-D2`/`514-D4` met for the scoped SQLite cases; `514-S1`/`514-D1` unverified on the sub-floor build start and unexercised retained-refusal reasons; `514-S2` server null paths unverified). No product defect established; linq2db NULL divergence accepted as informational (SQL-translation parity, not identical results). Routed CHECK → DO as bounded evidence re-gather round 1 with three actions (`514-step3-sqlgen-safe-run`, `514-step3-retained-refusal-oracles`, `514-step3-server-null-semantics`). Counters unchanged: N=3, r=1, n=1/3. Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-1.md", "sha256": "9d07e55cdb4ff40d2819ee890b700c8c4efcc079332f0c497f8cda6c2b596b38"}. Prior CHECK handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-6cfabe7f811e40044dd60905b71d0b807ddfe43e24f39264b47687fa41767f83.md", "sha256": "6cfabe7f811e40044dd60905b71d0b807ddfe43e24f39264b47687fa41767f83"}.

Re-gather round 1 complete (2026-12-11T13:41:29Z, same attempt; test additions + one confirmed-defect preparer fix, diff sha256 18da63e7…): safe-run 13/13 EXIT=0 above floor; retained-refusal probe 10/10 PASS + sqlgen 16/16; PG step-3 null-semantics fact 2/2 EXIT=0; live SQLite 33/33 EXIT=0 (see #### DO result). Recheck handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-07808e4f31eb48f500a743876e5cea328fc4f2a56a20e83da4f4306dfb5fb6f4.md", "sha256": "07808e4f31eb48f500a743876e5cea328fc4f2a56a20e83da4f4306dfb5fb6f4"}. Counters unchanged N=3, r=1, n=1/3; recheck pending.

Re-CHECK round 2: verdict `not accepted` again. Matrix: `514-D2`/`514-D4` met (PG fix verified, scoped NULL behavior verified, 514-S2 server gap closed by PG 2/2); `514-S1`/`514-D1` `unmet` — confirmed product defect `514-step3-cast-oftype-widening-refusal`: `Cast<object>().OfType<string>()` over mapped rows refuses on a premise refuted by matched controls (widening first cast cannot fail). R1 heterogeneous-conditional eligibility left unverified (proof gap). Routed CHECK → DO product correction (attempt n=1/3 → n=2/3): make R2 chain execute empty with red→green regression + fail-capable control; R1 round-2 evidence (plain projection + matched NULL-filter control; support if expressible). Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-2.md", "sha256": "d466e59e410a8aac80a0c967fa9d173f54d96d8aee39fdc68662d0fff75d010e"}. Recheck handoff (round 1): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-07808e4f31eb48f500a743876e5cea328fc4f2a56a20e83da4f4306dfb5fb6f4.md", "sha256": "07808e4f31eb48f500a743876e5cea328fc4f2a56a20e83da4f4306dfb5fb6f4"}.

Correction round 2 complete (2026-12-11T14:03:21Z, n=2/3, diff sha256 296c8a55…7717e): R2 widening Cast→OfType executes (probe red EXIT=1 → green ALL-PASS EXIT=0; sqlgen 17/17, live SQLite 37/37, PG 2/2 all EXIT=0); R1 limitation demonstrated (plain object-conditional projection invalid SQL; refusal retained with corrected reason). Recheck handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-db224403c214667f319c98ca42505ca3522f7e9ae49a0cb313503f4d6553b465.md", "sha256": "db224403c214667f319c98ca42505ca3522f7e9ae49a0cb313503f4d6553b465"}. Counters N=3, r=1, n=2/3; recheck pending.

Re-CHECK round 3: verdict `accepted` for this increment (`514-S1`/`514-D1`/`514-D2`/`514-D4` met; R2 defect confirmed fixed, fix count 1; R1 confirmed nonblocking limitation of the tested projection path; PG 42703 fix and memory-gate process defect carried as recorded). Routed CHECK → ACT preparation (retrospective handoff packaged; ACT record/commit not yet written). Report persisted verbatim (CRLF): {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-3.md", "sha256": "a5f21dcada6b69ceac3dcfe5a7afde954aff5e9a2fa2caf5bae25bece312e5ad"}. Counters unchanged N=3, r=1, n=2/3.

#### ACT record

Record: completed; outcome: accepted (refusal eligibility parity + downstream NULL-cast semantics). The accepted candidate was committed on `collection/milestone-1.1.6-r2/group-8` as 0890a2d14dd30de694b522fabf69812688427a07 (13 files: 12 modified + `docs/specs/design/D440-pdca-process-defects.md`; CRLF-normalized before staging; explicit-path staging only). No push. Issue #514 is NOT closed — the campaign continues to the step-boundary planner decision (whole-goal CHECK pending); this step credits only the bounded refusal-eligibility/NULL-semantics slice (live evidence SQLite + PostgreSQL 18). Counters: N=3, r=1, n=2/3 unchanged. Retrospective recorded verbatim in #### Lessons learned; process-defect spec D440 created for `514-step3-build-memory-gate` and linked from #### Defect history. Handoff: step-boundary planner decision selects the next step (or whole-goal STOP); no next step invented here.

#### Lessons learned

Recorded (retrospective report verbatim below; ACT completed on this record):

## ACT retrospective — #514, step 3

1. **Verification design — test the premise of a refusal, not just its message.** The first probe matched the expected exception, but its controls showed that the widening cast could not fail. The next probe isolated the object-conditional limitation by running the projection without `OfType` and testing a derived NULL filter. For future refusal tests, pair the reason assertion with a control that can disprove the reason. Evidence: `check-report-2.md:12–15`, `round2-probe-run5.log:2–23`.

2. **Provider coverage — run the changed query shape on the server, not just the existing matrix.** The old PostgreSQL matrix passed without exercising the new path. The focused test exposed SQLSTATE `42703` for quoted `"Name"` and `"Score"` where the derived source exposed lowercase columns. Preserving the failing runs and rerunning the same case after the fix tied the result to the correction. Evidence: `regather1-record.md:41–73`, `round2-test-integration-postgres18.log:6–13`.

3. **Run safety — check memory immediately before each build.** An earlier reading did not protect the next build: it started below the floor and exited `0`, but its evidence could not be used. A per-invocation check prevented a later sub-floor launch and made the replacement run usable. Evidence: `adopt-record.md:84–96`, `regather1-record.md:11–15,67–73`.

**Limits:** The evidence covers the tested projection and composition paths on SQLite and PostgreSQL 18, not other providers or the integrated tree. The supplied status has no finalized ACT record or commit, and no step-level STOP payload applies.

**Retrospective complete.** Analysis only; no new verification, edits, or changes to the originating outcome or counters.

#### Revision history

none

#### Defect history

- `514-step3-build-memory-gate` — symptom: `tests/nextorm.sqlite.tests` build in the step-3 adoption verification started at MemAvailable 2,369,756 kB, below the 2,621,440 kB (2.5 GiB) project floor; root cause: DO read the gate before the preceding `nextorm.core` build consumed headroom and started the next build-capable command without re-reading/rechecking the floor (exit 0 does not cure the violation). Effect: that build's evidence (`adopt-build-sqlite-tests.log`, EXIT=0) is not admissible as safe-run proof; the run is preserved. Evidence: `steps/step-3/adopt-record.md` (gate disclosure), `steps/step-3/check-report-1.md`. Observed: step 3, r=1, n=1/3 (DO adoption round); applied fix count: 0 in product (prevention: re-gather round 1 re-reads MemAvailable immediately before every build-capable run and refuses below floor). Spec: `docs/specs/design/D440-pdca-process-defects.md` (created in lane group-8, committed with step 3).
- `514-step3-cast-oftype-widening-refusal` — symptom (product defect, confirmed by re-CHECK round 2): `Cast<object>().OfType<string>()` over mapped `Person` rows threw NotSupportedException claiming an OfType after Cast would skip elements the cast already failed on; root cause: `TypeSelectChained` refused every non-same-target Cast→OfType chain unconditionally, without checking whether the first cast is widening (cannot fail). Effect: an expressible mapped-source shape refused (514-S1/D1 unmet). Evidence: `steps/step-3/check-report-2.md`, `steps/step-3/regather1-probe-run.log` (controls). Observed: step 3, r=1, n=1/3 (round-1 evidence), routed at n=2/3 correction; applied fix count: 1 (round-2 correction: widening-Cast→OfType fold via retype route; fail-capable first-cast chains keep the refusal). Evidence: `steps/step-3/round2-record.md`, `round2-probe-run1.log` (red EXIT=1) → `round2-probe-run5.log` (green ALL-PASS EXIT=0), sqlgen 17/17, live SQLite 37/37, PG 2/2. Last outcome: fix applied, pending recheck.

#### Changed files

Candidate (authored by prior sessions in lane worktree group-8; adopted as-found and re-verified by this recovery session — no product repair):
- src/nextorm.core/Builders/Entity/EntityBuilder.cs, src/nextorm.core/Query/Commands/QueryCommand.TResult.cs, src/nextorm.core/Query/Commands/QueryCommand.cs, src/nextorm.core/Visitors/Functions/MemberTranslator.cs → modified (engine type-selection folds, concrete-projection retype, downstream NULL pass-through)
- tests/nextorm.integration.tests/Sqlite/TypeSelectionLiveTests.cs, tests/nextorm.sqlite.tests/SqlGeneration/Guards/TypeSelectionSqlGenerationTests.cs → modified (step-3 cases; two former refusal tests replaced by behavior tests for the newly-expressible shapes)
- docs/guide/32-inheritance-and-derived-entities.md, docs/ru/guide/32-inheritance-and-derived-entities.md, docs/advanced/limitations.md, docs/ru/advanced/limitations.md → modified (EN+RU type-selection docs)
Recovery writes (this session):
- .pdca/status/issue-514-campaign.md → step-3 DO result / changed files / git state / progress recorded (main checkout, on disk)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/adopt-record.md + adopt-*.log/.xml → recovery verification evidence (new; prior probe/linq2db/diag logs preserved untouched)
- src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs → modified (round-1 PG defect fix: derived pass-through physical column naming)
- tests/nextorm.integration.tests/Postgres/Live/TypeSelectionLiveTests.cs → modified (step-3 server null-semantics fact); tests/nextorm.sqlite.tests/.../TypeSelectionSqlGenerationTests.cs → retained-refusal tests (round 1)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-1.md → CHECK round-1 report verbatim (CRLF); regather1-* → round-1 evidence (record, probe/pgdiag sources+logs, safe-run/sqlgen/PG/SQLite logs+XMLs)
- .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-2.md → re-CHECK round-2 report verbatim (CRLF); round2-record.md + round2-* → correction evidence (probe red→green logs, sqlgen/live/PG logs+XMLs); product fix in `QueryCommand.TResult.cs` (widening Cast→OfType fold, R1 refusal reason) + test/doc updates in the same 12 files
- no other source files changed; builds wrote only ignored bin/obj artifacts in lane group-8

#### Git state

status path: .pdca/status/issue-514-campaign.md — modified this cycle (ACT finalization) · untracked on disk in the main checkout (durable, not committed) · lane worktree group-8: committed 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8 (13 files, explicit-path staging, CRLF-normalized first), worktree clean afterwards; no push, no merge, branch/worktree retained; batch row #514 updated by this ACT (in-progress kept, commit hash in footprint, one progress line)

#### Progress log

Pointer to the shared campaign log: ## Progress log of this file (single chronology). This step: Step 3, Cycle N=3, r1, n=1.

## Campaign outcome

`met` — the goal predicate holds on the accepted state and every original mandatory requirement is verified (whole-goal CHECK, pre-set completion condition satisfied). Final result: lane 8 commit `0890a2d14dd30de694b522fabf69812688427a07` on `collection/milestone-1.1.6-r2/group-8` (steps 1–3 accepted; step-3 slice = refusal eligibility parity + downstream NULL-cast semantics + PG pass-through fix). Remainder: none. Final counters: N=3, r=1, n=2/3 (unchanged by ACT preparation).

Final-check record: whole-goal CHECK `accepted` (PASS), all eight frozen criteria `514-S1`–`514-S4`, `514-D1`–`514-D4` `met`; final capped runs 17/17 SQL-generation, 37/37 live SQLite, 2/2 live PostgreSQL 18, all exit 0, no skips. Evidence refs: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/whole-goal-check-report.md", "sha256": "99774deebf95be8bfb5ec572f1d61ffc0aa3033ddac2f85e020aa04e81357e96"}; per-step accepted evidence in ### Step 1/2/3 #### CHECK record (`rv1/steps/step-*/check-report-3.md`) and ## Baseline record. Limits (from the whole-goal report): no live behavior on other providers or acceptance of the integrated collection tree is established by this verdict; it does not authorize a push.

Campaign-level retrospective handoff: {"path": ".pdca/collection-milestone-1.1.6-r2/items/issue-514/check-bd70d538976cbc01f616cf76903eaf47eaa216c1eb4f2f83a7e88b3af54b603a.md", "sha256": "bd70d538976cbc01f616cf76903eaf47eaa216c1eb4f2f83a7e88b3af54b603a"} (brief: `.pdca/collection-milestone-1.1.6-r2/items/issue-514/retrospective-brief-campaign.md`); its report is recorded verbatim and finalized in ## Lessons learned below.

ACT finalized (2026-12-11T14:18:07Z): lane worktree group-8 verified clean at the accepted tip, so `0890a2d14dd30de694b522fabf69812688427a07` on `collection/milestone-1.1.6-r2/group-8` is recorded as the collection item's completion commit (no new/empty commit; no product change). Issue #514 CLOSED: https://github.com/AlexeyShirshov/nextorm/issues/514 — Group 8 `done` (not merged; no push, no merge, worktree/branch retained), recorded in the batch status in the same turn.

## Lessons learned

Recorded (retrospective report verbatim below; ACT completed on this record):

## ACT retrospective — #514 campaign orchestration

1. **Boundary handoff — record the decision that opened the next step.** The campaign log records the step-2 conditional STOP and then the opening of step 3. Step 3's PLAN says the intervening whole-goal CHECK did not pass, but the parent record does not give an exact reference to that report. The transition is understandable, but its basis cannot be traced directly from the checkpoint. Next time, record the boundary CHECK receipt and the planner's resulting decision together in the existing status before opening a step. Evidence: `.pdca/status/issue-514-campaign.md:351–355,492–493`; item `wholegoal-brief.md:5–10`.

2. **Recovery bookkeeping — separate the current resume point from historical checkpoints.** The top-level `Checkpoint` still describes step 3 as blocked with no work confirmed, while the detailed checkpoint records recovery and the final campaign state. A reader relying on the summary could resume work that already finished; no such misrouting was observed. Keep one current resume point and retain superseded blocker entries in the existing chronology. At recovery, distinguish the last accepted commit from any unconfirmed work left in the lane. Evidence: campaign status `:26–32,64–69`; `rv1/steps/step-3/adopt-record.md:3–17`.

3. **Counter bookkeeping — record mixed evidence and correction work explicitly.** The parent chronology calls step 3 round 1 a same-attempt re-gather even though the return includes a product fix. It records the later correction at `n=2/3`, but a step summary still shows `n=1`. That makes it unclear whether the first fix was deliberately classified or simply inherited the re-gather label. Next time, record the classification and counter effect when a re-gather returns a changed candidate, and use the current counter tuple consistently in summaries. This is a recordkeeping finding, not a recalculation. Evidence: campaign status `:387–405,459–465,496–500`.

**Limits:** The earlier whole-goal CHECK is attested in PLAN, but its raw report was not available by exact reference in the supplied parent record; that does not establish it was lost. The first PostgreSQL recovery log is explicitly absent, with a substitute record retained; the underlying child execution defects are outside this retrospective's scope. The records establish bookkeeping gaps, not that the skill wording caused them.

**Retrospective complete.** The originating `met` outcome and counters `N=3`, `r=1`, `n=2/3` are unchanged.

## Progress log

2026-12-11T08:08:55Z | PLAN | revision r1 | attempt 1 | campaign bootstrap; runtime status created referencing preparation r1 and frozen item plan; step 1 (current-state) opened | .pdca/status/issue-514-campaign.md
2026-12-11T08:08:55Z | DO | revision r1 | attempt 1 | step 1 DO started; executable OfType/Cast current-state probes against base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d (no product change) | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe-run.log
2026-12-11T08:08:55Z | DO | revision r1 | attempt 1 | step 1 DO complete; 16/16 OfType/Cast probes uniform NotSupportedException at CreateQuery, sanity 3/3 OK, no discriminator/subtype metadata, engine type-tests refused by design; CHECK pending | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/probe-run.log
2026-12-11T08:12:59Z | CHECK | revision r1 | attempt 1 | step 1 CHECK verdict not accepted (criteria unverified; 514-S3/G1/G2/G3 met); routed CHECK to DO bounded re-gather round 1 (514-bootstrap-mapping, 514-bootstrap-composition); counters unchanged N=1 r=1 n=1/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-1.md
2026-12-11T08:12:59Z | DO | revision r1 | attempt 1 | re-gather round 1 complete (no product change); mapping controls C1-C5 OK, type-test boundary C6/C7 refused, composition controls K1-K3 OK, construction-isolated I1-I12 all throw at construction; same/base/incompatible/NULL not-implemented, derived-subtype not-expressible; recheck pending | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather1-run.log
2026-12-11T08:15:27Z | CHECK | revision r1 | attempt 1 | re-CHECK round 2 verdict not accepted (run-safety record gap only; mapping/composition gaps resolved); routed CHECK to DO re-gather round 2/2 shared run record; counters unchanged N=1 r=1 n=1/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-2.md
2026-12-11T08:15:27Z | DO | revision r1 | attempt 1 | re-gather round 2/2 complete (no product change, cap not recoverable so focused probe re-run once with timeout 120 + DOTNET_GCHeapHardLimit=0x60000000 explicit, exit 0, output identical to round 1); recheck pending | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/regather2-run-record.md
2026-12-11T08:15:27Z | CHECK | revision r1 | attempt 1 | re-CHECK round 3 verdict accepted (step-1 determination met; 514-S3/G1/G2/G3 met; C8 nonblocking diagnostic); routed CHECK to ACT; counters unchanged N=1 r=1 n=1/3; baseline recording pending ACT retrospective | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-1/check-report-3.md
2026-12-11T08:19:27Z | ACT | revision r1 | attempt 1 | step 1 ACT complete; baseline recorded (accepted current-state determination, no numeric metric); retrospective recorded verbatim; no product change, no commit; checkpoint disposition open, next step awaiting planner decision | .pdca/status/issue-514-campaign.md
2026-12-11T08:28:05Z | DO | revision r1 | attempt 1 | step 2 opened (N=2, r=1, n=1/3): planner boundary decision recorded unchanged in ### Step 2 #### PLAN record; DO started — engine-backed type selection on existing mappings in lane group-8, base a4fd5d69c49d1a0fefacd6a598c7a7f945d34f2d | .pdca/status/issue-514-campaign.md
2026-12-11T09:46:11Z | DO | revision r1 | attempt 1 | Recovered after host error: prior session candidate (14 modified + 4 new) adopted as-found, CRLF-frozen and re-verified (core build/tests, sqlite sqlgen 11/11, live SQLite 25/25, live PostgreSQL18 1/1; 3 sqlite baseline failures proven pre-existing at base; 1 core-full TTL flake passes isolated); DO result recorded, CHECK pending; no commit | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/recovery-build-core.log
2026-12-11T10:10:55Z | DO | revision r1 | attempt 1 | CHECK round 1 not accepted (proof gaps); re-gather round 1 complete, no product change: oracle IDs/assertions (3+11+25+1 PASS), cached-path benchmark investigated (ratio 2.68->1.98, not reproduced; allocs = base), compat/docs baseline clean, TTL attribution unverified (base full 4474/4474 pass), PG first-attempt log recorded lost; recheck handoff packaged; counters unchanged | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/regather1-oracle-record.md
2026-12-11T10:21:29Z | DO | revision r1 | attempt 1 | Re-CHECK round 2 not accepted (S2/S3/D2 met; refusal/Cast/Any bindings, warm timing, TTL open); round 2/2 complete, no product change: complete refusal bindings + 20-case Cast-composition/Any/NULL probe PASS, warm matched pair cand 1.71 vs base 1.87 (not reproduced), TTL diagnostic identical both trees (fixture window interference), 2 process defects recorded; recheck handoff packaged; counters unchanged | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/regather2-oracle-record.md
2026-12-11T10:23:50Z | ACT | revision r1 | attempt 1 | Re-CHECK round 3 accepted (all eight criteria met); step 2 ACT preparation started: status Current state -> ACT, retrospective handoff packaged (analysis only, ACT record not yet written); no commit, #514 not closed; counters unchanged N=2 r=1 n=1/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-3.md
2026-12-11T10:26:14Z | ACT | revision r1 | attempt 1 | Step 2 ACT finalized: retrospective recorded verbatim, process-defect spec D438 created, accepted slice committed 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93 on collection/milestone-1.1.6-r2/group-8 (19 files, no push); campaign running, basis advances to committed slice, next step awaiting planner decision; #514 not closed | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-2/check-report-3.md
2026-12-11T10:28:17Z | PLAN | revision r1 | attempt 1 | Step-boundary planner decision recorded verbatim in ## Checkpoint: STOP — done, conditional on a whole-goal CHECK PASS; no next step; counters unchanged N=2 r=1 n=1/3; whole-goal CHECK handoff packaged, verdict pending | .pdca/status/issue-514-campaign.md
2026-12-11T10:34:33Z | DO | revision r1 | attempt 1 | step 3 opened (N=3, r=1, n=1/3): planner NEXT STEP recorded unchanged in ### Step 3 #### PLAN record; DO started — refusal eligibility parity (object-over-string + OfType/Cast chain) and downstream NULL-cast probe on lane group-8 at anchor 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; no commit | .pdca/status/issue-514-campaign.md
2026-12-11T11:03:23Z | DO | revision r1 | attempt 1 | step 3 DO blocked — host resource failure (two executor sessions failed before any confirmed work with invalid_request_error tool_choice); no step-3 work confirmed; resume from step-2 committed basis 88a9e930dbd7006d10b3c0fe1eeb22d5e6af0c93; disposition open (pause, not a terminal outcome); counters N=3 r=1 n=1/3 unchanged | .pdca/status/issue-514-campaign.md
2026-12-11T12:48:44Z | DO | revision r1 | attempt 1 | Recovered after host blockers (counters unchanged N=3, r=1, n=1/3): prior unrecorded step-3 candidate in lane group-8 (10 files, diff sha256 ef10edf3…) adopted as-found, CRLF-verified, re-verified fresh — builds 0/0, sqlgen 13/13, live SQLite 33/33, in-memory refusal 3/3, PostgreSQL 18 1/1 all EXIT=0; linq2db parity recorded (both reported shapes now execute; NULL divergences follow frozen D2/D4); DO result recorded, CHECK pending; no commit | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/adopt-record.md
2026-12-11T12:52:22Z | CHECK | revision r1 | attempt 1 | step 3 CHECK verdict not accepted (514-D2/D4 met scoped SQLite; 514-S1/D1 unverified sub-floor build + retained refusals unexercised; 514-S2 server null paths unverified; linq2db divergence informational); routed CHECK to DO evidence re-gather round 1 (514-step3-sqlgen-safe-run, 514-step3-retained-refusal-oracles, 514-step3-server-null-semantics) + defect 514-step3-build-memory-gate recorded; counters unchanged N=3 r=1 n=1/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-1.md
2026-12-11T13:41:29Z | DO | revision r1 | attempt 1 | re-gather round 1 complete (counters unchanged N=3 r=1 n=1/3): safe-run build gate 3491788 EXIT=0 + sqlgen 13/13 EXIT=0; retained-refusal probe 10/10 PASS EXIT=0 + durable tests sqlgen 16/16; PG step-3 null-semantics 2/2 EXIT=0 + live SQLite 33/33 EXIT=0 on fixed candidate; confirmed PG derived pass-through naming defect (42703) found+fixed in QueryCommand.QueryPreparer, red logs preserved; gate refusal (exit 42) + MSB4166 (exit 124, retried EXIT=0) preserved; recheck handoff packaged; no commit | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/regather1-record.md
2026-12-11T13:44:18Z | CHECK | revision r1 | attempt 1 | re-CHECK round 2 verdict not accepted (514-D2/D4 met, PG fix verified; 514-S1/D1 unmet confirmed product defect 514-step3-cast-oftype-widening-refusal; R1 eligibility unverified); routed CHECK to DO product correction at n=2/3; counters N=3 r=1 n=2/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-2.md
2026-12-11T13:44:18Z | DO | revision r1 | attempt 2 | correction started (n=2/3): R2 widening Cast->OfType fold red->green + R1 conditional-projection eligibility round 2; no commit | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-2.md
2026-12-11T14:03:21Z | DO | revision r1 | attempt 2 | correction round 2 complete (n=2/3): R2 probe red EXIT=1 -> green ALL-PASS EXIT=0 (Cast<object>().OfType<string>() empty engine+LINQ; fail-capable Cast<int> control still refuses); R1 plain object-conditional projection invalid SQL demonstrated (string-conditional + object-computed controls pass), refusal retained with corrected reason; sqlgen 17/17, live SQLite 37/37, PG18 2/2 all EXIT=0; recheck handoff packaged; no commit | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/round2-record.md
2026-12-11T14:06:22Z | CHECK | revision r1 | attempt 2 | re-CHECK round 3 verdict accepted (514-S1/D1/D2/D4 met; R2 defect confirmed fixed fix-count 1; R1 confirmed nonblocking limitation; PG 42703 fix + memory-gate process defect carried); routed CHECK to ACT preparation: step Current state -> ACT, retrospective handoff packaged (analysis only, ACT record not yet written); counters unchanged N=3 r=1 n=2/3; no commit, #514 not closed | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-3.md
2026-12-11T14:08:14Z | ACT | revision r1 | attempt 2 | Step 3 ACT finalized: retrospective recorded verbatim, process-defect spec D440 created, accepted slice committed 0890a2d14dd30de694b522fabf69812688427a07 on collection/milestone-1.1.6-r2/group-8 (13 files, no push); campaign running, basis advances to committed step-3 slice, next step awaiting planner decision; #514 not closed | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/steps/step-3/check-report-3.md
2026-12-11T14:11:11Z | PLAN | revision r1 | attempt 2 | Step-boundary planner decision recorded verbatim in ## Checkpoint: STOP — met only on whole-goal CHECK PASS; no new step; counters unchanged N=3 r=1 n=2/3; whole-goal CHECK handoff packaged, verdict pending | .pdca/status/issue-514-campaign.md
2026-12-11T14:15:56Z | CHECK | revision r1 | attempt 2 | whole-goal CHECK verdict accepted (PASS): all eight criteria 514-S1–514-S4, 514-D1–514-D4 met on lane 8 commit 0890a2d14dd30de694b522fabf69812688427a07 (17/17 sqlgen, 37/37 live SQLite, 2/2 live PostgreSQL 18, exit 0, no skips); pre-set completion condition satisfied; routed CHECK to ACT to record met; counters unchanged N=3 r=1 n=2/3 | .pdca/collection-milestone-1.1.6-r2/items/issue-514/rv1/whole-goal-check-report.md
2026-12-11T14:15:56Z | ACT | revision r1 | attempt 2 | Campaign outcome met recorded (ACT preparation): Status: met, remainder none, final-check record + evidence refs in ## Campaign outcome; campaign-level retrospective handoff packaged (analysis only, dispatch pending, Lessons learned stays pending); no commit, no #514 close, no batch-status change, no push | .pdca/status/issue-514-campaign.md
2026-12-11T14:18:07Z | ACT | revision r1 | attempt 2 | Campaign ACT finalized: met confirmed, campaign-level retrospective recorded verbatim and finalized in ## Lessons learned, checkpoint resume point closed; lane clean at accepted tip 0890a2d14dd30de694b522fabf69812688427a07 recorded as completion commit (no new commit, no product change); issue #514 CLOSED https://github.com/AlexeyShirshov/nextorm/issues/514; group 8 done (not merged, no push); counters unchanged N=3 r=1 n=2/3 | .pdca/status/issue-514-campaign.md
