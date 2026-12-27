# issue-628 campaign

## Campaign state

Status: met
Form: incremental   Overlay: pdca-dotnet
Goal: libSQL model-migration history generation and `nextorm-migrate` dispatch from a design-time factory (DSC-006-LIBSQL, PIN-004-LIBSQL); generation produces SQL and snapshots offline, application remains external through Goose against a supported direct or replica endpoint — specification in preparation_ref below.
Global acceptance: 628-A1, 628-A2, 628-A3, 628-D1, 628-D2, 628-D3, 628-R1, 628-R2 — exact text in `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`, not retyped here.
Recipe: PLAN predicate evidence per preparation — for Step 1 knowledge: which existing SQLite-family initial/additive shapes material to libSQL generation are admitted by the authorized sqld target vs need provider-specific handling; unchanged replay = no-new-migration reference; distinguish admitted / observed incompatibility / unknown with shape+target conditions; sufficient to decide reuse; fixture readiness/failure is not baseline and earns no credit.
Allowed surface: reservation per preparation (shared design-time provider kind, migration history and CLI dispatch surfaces in `src/nextorm.migrations.design` and `src/nextorm.migrations.tool`; relevant provider history code and tests; EN/RU migration docs, support matrix, and affected TOCs) — Step 1 dirty scope: none (observation only, no product edits).
Increment unit: independently accepted decision-relevant knowledge for the current-state baseline (Step 1); thereafter one credited step result per step PLAN.
Floor: —   Target: whole-goal acceptance per preparation criteria 628-A1..R2 (628-R1 mandatory live sqld evidence; mandatory unverified/unmet blocks PASS).
Preparation ref: `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`
Commit policy: per preparation — original `автокомит` grant and M124-ACT authorize accepted changes only, at ACT, locally on authorized `collection/**` branches in the cycle worktree; no push or merge into `main`/the default branch; no remote close or comment. Step 1 (observation-only baseline): no product change, no commit this step.
Constraints: autonomous mode; .NET 11 via `python3 tools/dotnet-capped.py` on Linux/WSL for every build-capable dotnet command, one build at a time; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions; no DocFX; no public links to `docs/specs/**`; disposable sqld in wslc for #628 only (existing wslc services untouched; no Podman switch); generation offline (no DB connection/application by generator).
Effort accounting: no estimate recorded as cutoff; elapsed values are accounting only.
Baseline evidence: accepted baseline knowledge recorded at Step-1 CHECK->ACT (see `## Baseline record`); evidence under evidence root below. Formal Step-1 ACT closure (with retrospective lessons) still pending.
Evidence root: `/home/alex/sources/nextorm/.pdca/issue-628/rv1/`
Steps: Step 1 → basis `no baseline yet` → credited: 628-K1 knowledge (independent CHECK `met`) → verdict: CHECK accepted → evidence: `.pdca/issue-628/rv1/do-step1-baseline.md`, `check-step1-packet-v2.md`; Step 2 → basis `baseline knowledge` → credited: whole-goal 628-A1/A2/A3/D1/D2/D3/R1/R2 met → verdict: CHECK v3 ACCEPTED all met → evidence: `.pdca/issue-628/rv1/do-step2.md`, `do-step2-corrective.md`, `check-step2-packet-v3.md`
Current step: 2   Phase: ACT   Cycle: 1   Plan revision: r1   Attempt: 3/3
Next-step seed: none — boundary STOP `done` (`met`); campaign finalized. Parent collection integration + combined CHECK separate.
Accepted knowledge: 628-K1 baseline (CHECK `met`, Step-1 credit only): initial/PK-FK/nullable-add/new-table admitted on sqld 0.24.32, both replays null, rename + REAL/BLOB admitted with schema effects — details in `## Baseline record`. Limits (no credit): rename+FK interactions, exact removal/Down forms, Goose application, other targets unverified.
Assumptions and unknowns: accepted baseline conditions are the recorded authorized sqld 0.24.32 primary/no-auth fixture; limits above remain unknown; exact test/doc filenames unconfirmed per preparation.
Rejected approaches: none recorded.
Deferred: none beyond preparation bounds recorded at preparation.
Blockers: none for Step 2 DO start (fixture `nextorm-628-sqld-20261224102539` health verified read-only at Step-2 entry: HTTP 200 `/health` + `/version` sqld 0.24.32; if it drops, Step 2 reports blocker, no silent reprovision).
Protected/foreign: all pre-existing wslc containers/services; main-repo product tree outside group-1 worktree task branch.
Decisions: bootstrap opened Step 1 as observation-only current-state baseline; task branch `collection/milestone-1.2.4/task-1-1` from group tip in group-1 worktree; dirty scope none. Step 1 DO kept run-owned sqld fixture running (cleanup deferred to campaign closure); no fixture teardown claimed.
Defect history: none.
Checkpoint: Step 1 ACT completed (628-K1 met, retrospective pinned); accepted basis = baseline knowledge; counters N=1 r=1 n=1/3; disposition open; next-step seed = planner boundary decision (driver dispatches planner next; Step-2 not opened here). Run-owned sqld fixture still running, cleanup deferred to campaign closure. Step 2 opened by planner boundary brief (`.pdca/issue-628/rv1/step2-planner-brief.md`): product DO start records n=2/3 with history (Step-1 closed at n=1/3; N=1 r=1 unchanged, evidence root rv1 unchanged); fixture health re-verified HTTP 200 at entry.
Pending approval ref / Approval record: not applicable: autonomous mode
Stop verdict:

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #628 — libSQL: model-migration generation (DSC-006-LIBSQL, PIN-004-LIBSQL) — https://github.com/AlexeyShirshov/nextorm/issues/628 (milestone 1.2.4 collection item; authoritative contract source is preparation_ref `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`).

## Preparation record

ready: `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1` — preparation_state=ready, plan_revision r=1, counters at pin N=1 r=1 n=0; reference only, no copy.

## Baseline record

accepted (Step-1 credit 628-K1, independent CHECK `met` — see Step 1 `#### CHECK record` for the pinned verdict; Step-1 ACT closure with retrospective lessons still pending). Accepted baseline knowledge under recorded conditions (authorized sqld 0.24.32 primary, no-auth, loopback fixture):

- Initial generation: main-qualified CREATE TABLE admitted, incl. table-level PRIMARY KEY and named FK CONSTRAINT (child-before-parent order admitted, FK list observed).
- Additive generation: ALTER TABLE ADD COLUMN (nullable) and CREATE TABLE for a new table admitted.
- Rename transitions (re-gather): RENAME COLUMN and RENAME TO admitted with observed schema effects.
- Column types: REAL and BLOB initial columns admitted (pragma types observed) alongside INTEGER/TEXT.
- Unchanged replay: no migration (null) after initial and after additive snapshots.
- Observed rejections (supplementary, not generated by current SQLite paths): TEMP TABLE, TEMP VIEW, ATTACH, main-qualified CREATE INDEX target; plain VIEW and unqualified CREATE INDEX admitted.

Limits receiving no credit (checker-pinned): rename interactions with an existing FK, exact generated removal and `Down` forms, Goose application, and other target configurations remain unverified. Basis at Step 1 entry was `no baseline yet`; task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1` remains the compatibility baseline identity. Evidence: `.pdca/issue-628/rv1/do-step1-baseline.md`, `sqld-probes.json`, `regather-sqld-probes.json`, `check-step1-packet-v2.md`.

## Checkpoint

Step 1 CHECK accepted — 628-K1 credited (knowledge only; no product change, no whole-item verdict). Accepted basis for the next step: the baseline knowledge recorded in `## Baseline record` above. Current step 1, Cycle N=1, Plan revision r=1, Attempt n=1/3 with history (entered n=0; DO start n=1/3; packet transport repair and evidence re-gather spent no additional attempt). Disposition: open. Step-1 ACT completed 2026-12-24T10:38:14Z (retrospective pinned in `#### Lessons learned`, source `.pdca/issue-628/rv1/retrospective-step1-report.md`); resume point = planner boundary decision (driver dispatches planner next; Step-2 not opened here). Run-owned sqld fixture `nextorm-628-sqld-20261224102539` still running; cleanup obligation deferred to campaign closure.

Boundary planner STOP (verbatim): "## issue-628 — STOP `done` (`met`) — independent whole-goal CHECK accepted corrected candidate on task-1-1 at d688d878 plus frozen uncommitted changes (sha256 60de6639…, packet v3). All eight mandatory criteria met. Red/green confirms 628-D2-up-only-success does not recur. No further step. No mandatory #628 remainder. Live evidence covers authorized direct no-auth loopback fixture; TLS/auth/replica/other-target not established. Parent collection integration + combined CHECK separate. Accepted ACT handoff: commit only accepted changes locally on collection/milestone-1.2.4/task-1-1, then fast-forward collection/milestone-1.2.4/group-1 locally; remove only run-owned sqld fixture nextorm-628-sqld-20261224102539, leave existing wslc services untouched, record cleanup only after verification; no push/main merge/remote close; Notice: not attempted. Counters N=1,r=1,n=3/3."

Final ACT closure (2026-12-24T11:17:31Z): retrospective pinned in `## Lessons learned` (source `.pdca/issue-628/rv1/retrospective-campaign-report.md`); Step-2 ACT record completed with outcome met/done in the same write; accepted changes committed `abf59a7a3f57cf727d7080333c17b67c5f4f2bf6` and group branch fast-forwarded; run-owned sqld fixture removed and verified absent. Campaign finalized `met`; no further step.

## Step records

### Step 1

#### Current state

- task: `issue-628` · form: `campaign` (incremental) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3`
- scope: Step 1 observation-only current-state baseline for #628 (DSC-006-LIBSQL, PIN-004-LIBSQL) · status path: `/home/alex/sources/nextorm/.pdca/status/issue-628-campaign.md`
- goal: establish which existing SQLite-family initial/additive shapes material to libSQL generation are admitted by the authorized sqld target vs need provider-specific handling; unchanged replay = no-new-migration reference — the §PLAN record (`#### PLAN record`) and campaign `## Original task` are authoritative
- phase: `ACT` · record: `completed` · outcome: `628-K1 met (Step-1 credit only)`
- source: `collection-milestone-1.2.4 item #628 (driver dispatch, STEP-1)` · context refs: `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`, `.pdca/status/collection-milestone-1.2.4.md`
- criteria: `628-A1, 628-A2, 628-A3, 628-D1, 628-D2, 628-D3, 628-R1, 628-R2` (whole-item) — exact text in preparation_ref `#### PLAN record` source, not retyped here; Step 1 credit rule is the knowledge rule in campaign Recipe
- basis: `no baseline yet` at entry → accepted basis now the Step-1 baseline knowledge (`## Baseline record`) · credited: 628-K1 knowledge, independent CHECK `met` · verdict: CHECK→ACT accepted (Step-1 credit only, no whole-item verdict)
- dirty scope: none (no product edits authorized or made in Step 1)
- counters at entry: `N=1 r=1 n=0`; DO start sets `n=1/3` per base (first `PLAN(r) → DO` iteration); no credit invented at DO

#### Original task

See campaign `## Original task` (sole verbatim original task for this campaign).

#### PLAN record

##### r1

Immutable reference to the complete original preparation: `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1` (absolute: `/home/alex/sources/nextorm/.pdca/milestone-1.2.4/items/issue-628/preparation.md`). Step 1 brief (planner, verbatim substance, recorded at bootstrap): establish which existing SQLite-family initial/additive shapes material to libSQL generation are admitted by authorized sqld target vs need provider-specific handling; unchanged replay = no-new-migration reference; distinguish admitted / observed incompatibility / unknown with shape+target conditions; sufficient to decide reuse; fixture readiness/failure ≠ baseline.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Complete original DO report: `/home/alex/sources/nextorm/.pdca/issue-628/rv1/do-step1-baseline.md` (read back after write). Candidate: worktree `collection/milestone-1.2.4/task-1-1` @ `d688d878e544b3394175dc6978c8818691c31ee1`, clean, no commits, dirty scope none. Implementation status: knowledge produced YES for brief shapes A/B/C/D under recorded conditions, PARTIAL overall (unknowns listed in DO report). No verdict.

Fixture record (no secrets): run-owned container `nextorm-628-sqld-20261224102539` (id prefix `01d27aee18c0`), image `ghcr.io/tursodatabase/libsql-server:v0.24.32` digest `sha256:dedf5273da945d90f3b85fe367ed8f821349117ac2c488bf43c4a6bf9f2123e0`, published `127.0.0.1:18086->8080`, `SQLD_NODE=primary`, no auth configured/persisted. Target identity: sqld 0.24.32 (commit `40c272de...`, build 2025-02-14); live `sqlite_version()=3.45.1`. Fixture KEPT running for subsequent steps; cleanup deferred to campaign closure (not performed/claimed).

Per-shape outcomes (application via Hrana HTTP pipeline, Goose annotations stripped; conditions sqld v0.24.32 primary no-auth):

| Shape | Outcome |
|---|---|
| A initial single-table CREATE `main`-qualified | admitted; schema observed (inventory.quantity INTEGER NOT NULL) |
| C additive ALTER ADD COLUMN + CREATE new table | admitted; remark column + audit_log observed |
| B initial multi-table + PK + FK CONSTRAINT (child before parent) | admitted; tables + `pragma_foreign_key_list(child)=parent.OwnerId->Id` observed |
| D unchanged replay | generation null twice (after initial, after additive); no sqld apply |
| Required-addition | generation refusal NotSupportedException, no SQL |
| Suppl. TEMP TABLE / TEMP VIEW / ATTACH | rejected SQL_PARSE_ERROR unsupported statement |
| Suppl. plain VIEW | admitted |
| Suppl. CREATE INDEX main-qualified target | rejected SQL_PARSE_ERROR near DOT |
| Suppl. CREATE INDEX unqualified | admitted |

Unknowns: rename-generated shapes, removal-generated DROP exact forms, bucket/envsub shapes, REAL/BLOB types, goose-binary application, namespaces/auth/replica conditions, other sqld versions. SQLite generation paths emit no CREATE INDEX/TEMP/ATTACH/VIEW at HEAD (code-search log). Evidence: generation-build/run exit 0; sqld probes clean run exit 0 (`sqld-probes.json`); existing SQLite migration tests 7/7 exit 0; attempt n1 preserved under `attempts/n1/`. Blockers: none for HANDOFF; proof gaps = unknowns above + CHECK not run. Exact next allowed: independent CHECK of Step 1 baseline.

#### CHECK record

Independent report as returned (pinned verbatim below). Independence basis: checker model `gpt-6.2-sol` / effort UNKNOWN vs producer (executor) `muse-ember-1.1` / effort UNKNOWN — different models. Packet v2: `.pdca/issue-628/rv1/check-step1-packet-v2.md`.

## Step 1 CHECK — accepted; 628-K1 `met`

| Criterion | Status | Basis |
|---|---|---|
| **628-K1 — baseline completeness and comparability** | **`met`** | On unchanged candidate `d688d878`, the preserved baseline verifies initial table creation, PK/FK declarations, nullable column addition, and new-table creation on the authorized sqld `0.24.32` primary. Both unchanged replays returned no migration (`sqld-probes-run.log:15–59`; `scratch/probe628/generated/summary.txt:6–8`). The re-gather matched the generated `Up` SQL to statements run on the same fixture: table rename, column rename, and initial `REAL`/`BLOB` columns all succeeded with the expected schema effects. The build, generation, and application runs each recorded exit 0 (`regather-generation-run.log:2–5`; `regather-sqld-probes-run.log:27–61`; packet v2:823–826). |

**Findings:** Both re-gather actions are closed. The scope disposition distinguishes the ordinary initial/additive paths from default-off removals, separate bucket dispatch, and snapshot-only paths that emit no SQL (packet v2:769–786). The previous nonblocking overstatement at `do-step1-baseline.md:70` is corrected: the observed rejections apply to the exact supplementary statements tested, not to untested generator paths (packet v2:808–816).

**Limits and routing:** The criterion is judgeable as scoped, with no remaining required evidence gap. Rename interactions with an existing FK, exact generated removal and `Down` forms, Goose application, and other target configurations remain unverified and receive no credit here. No second re-gather is needed. **CHECK → ACT** to record Step 1 credit only; no whole-item verdict.

#### ACT record

`completed (2026-12-24T10:38:14Z) — outcome: 628-K1 met, Step-1 credit only (no whole-item verdict)` — CHECK accepted on unchanged candidate `d688d878` (see `#### CHECK record` for pinned verdict + independence basis: checker `gpt-6.2-sol`/UNKNOWN vs producer `muse-ember-1.1`/UNKNOWN). Retrospective report pinned verbatim in `#### Lessons learned` (source `.pdca/issue-628/rv1/retrospective-step1-report.md`; handoff `.pdca/issue-628/rv1/retrospective-step1-handoff.md`) in this same closure write. Completed work: accepted baseline knowledge in `## Baseline record` (initial/PK-FK, nullable-add, new-table, rename column/table, REAL/BLOB admitted on sqld 0.24.32; both replays null). Remaining/unverified (no credit): rename+FK interactions, exact removal/Down forms, Goose application, other target configurations. Next: planner boundary decision (driver dispatches planner; Step-1 executor does not open a next step). Fixture run-owned sqld still running, cleanup deferred to campaign closure.

#### Lessons learned

#### Lessons learned — issue #628, Step 1

1. **Evidence scope — map generator branches before the first probe.** The initial run established a useful baseline, but left two default additive branches—table and column rename—unresolved. The first CHECK therefore needed a targeted evidence re-gather. Next time, classify reachable branches before running the probe: material to the reuse decision, outside the required surface, or not a distinct SQL shape. Tie each compatibility claim to the exact statements and target conditions tested; the original report’s “only” wording went beyond that evidence.  
   **Evidence:** `do-step1-baseline.md:70`, `shape-scope-disposition.md`, `do-step1-addendum.md`, and the campaign CHECK record.

2. **Evidence reuse — preserve valid runs and gather only what is missing.** The re-gather retained the original initial/additive/replay evidence and used the same frozen candidate and authorized fixture to test the missing rename and `REAL`/`BLOB` cases. This closed the evidence gap without a product change, fixture reprovisioning, or another attempt. For future admission probes, retain the generated SQL, per-statement results, and observed schema effects together so evidence can be reused case by case.  
   **Evidence:** `sqld-probes.json`, `regather-sqld-probes.json`, `check-step1-packet-v2.md:762–798`; counters remained `N=1, r=1, n=1/3`.

3. **Handoff integrity — check the end marker before dispatch.** The first handoff lacked the required marker and had to be redispatched. Checking the final line before dispatch would have caught this transport defect without touching the candidate or spending an attempt.  
   **Evidence:** v1 packet transport repair and the campaign CHECK record.

**Limits:** These lessons concern the observation-only Step 1 baseline. The probes did not establish rename behavior with existing foreign keys, exact removal or `Down` behavior, Goose application, or behavior on other target configurations. Fixture cleanup was deferred, not completed.

**Completion signal:** Retrospective analysis complete; raw report ready for executor pinning.

Source: `.pdca/issue-628/rv1/retrospective-step1-report.md` (handoff `.pdca/issue-628/rv1/retrospective-step1-handoff.md`).

#### Revision history

`none`

#### Defect history

`none`

#### Changed files

Product files: `none` — Step 1 dirty scope none (worktree clean verified). Task-owned artefacts (not product):

- `.pdca/status/issue-628-campaign.md` → campaign runtime status created/updated this step
- `.pdca/status/collection-milestone-1.2.4.md` → item-628/group-1 projection in-progress + progress events
- `.pdca/issue-628/rv1/do-step1-baseline.md` → Step 1 DO report (complete original)
- `.pdca/issue-628/rv1/scratch/probe628/**`, `scratch/apply_shapes.py`, `scratch/run_sqlite_tests.py`, `scratch/host_skills.py` → throwaway probe scripts (evidence scratch only, never product tree)
- `.pdca/issue-628/rv1/*.log`, `sqld-probes.json` → run evidence

#### Git state

`status path: /home/alex/sources/nextorm/.pdca/status/issue-628-campaign.md — created this cycle · untracked (durable on disk, not committed)` — task branch `collection/milestone-1.2.4/task-1-1` created from group tip `d688d878e544b3394175dc6978c8818691c31ee1` in worktree `/home/alex/sources/nextorm-worktrees/milestone-1.2.4/group-1`; verified clean (`git status --porcelain` empty, diff empty, no commits on task branch), no add/stage/commit/push/merge in Step 1. Main-repo foreign docs modifications observed untouched and excluded from credit (protected/foreign).

#### Progress log

Shared log: campaign `## Progress log` below (cycle/step IDs in each row); this demoted section does not duplicate events.

### Step 2

#### Current state

- task: `issue-628` · form: `campaign` (incremental) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=3/3`
- scope: Step 2 product increment — libSQL distinct kind + `LibSqlMigrationHistory`, ordinary CLI dispatch + snapshot-only, D2 prohibited-form/removal/rename-with-FK rules, offline generation + live external application on run-owned sqld, EN/RU docs + support matrix · status path: `/home/alex/sources/nextorm/.pdca/status/issue-628-campaign.md`
- goal: complete remaining whole-item criteria 628-A1/A2/A3/D1/D2/D3/R1/R2 if evidence proves (exact text in preparation_ref) — the §PLAN record and campaign `## Original task` are authoritative
- phase: `DO` · record: `open` · outcome: `corrective candidate complete (CHECK v1 not accepted -> DO; reports pinned); re-CHECK: not run`
- source: `collection-milestone-1.2.4 item #628 (driver dispatch, STEP-2; planner boundary brief)` · context refs: `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`, `.pdca/issue-628/rv1/step2-planner-brief.md`, `.pdca/status/collection-milestone-1.2.4.md`
- criteria: `628-A1, 628-A2, 628-A3, 628-D1, 628-D2, 628-D3, 628-R1, 628-R2` — exact text in preparation_ref `#### PLAN record` source, not retyped here
- basis: accepted Step-1 baseline knowledge (`## Baseline record`) → credited: pending → verdict: `CHECK: not run`
- dirty scope: step surfaces only (design kind, libsql history + tests, tool dispatch + tests, docs/matrix/toc); no commits this DO turn
- counters at entry: `N=1 r=1 n=1/3` (Step-1 closed); planner boundary + product DO start records `n=2/3` per brief instruction with history preserved; N/r unchanged (criteria unchanged, evidence root rv1)

#### Original task

See campaign `## Original task` (sole verbatim original task for this campaign).

#### PLAN record

##### r1

Immutable brief recorded at: `.pdca/issue-628/rv1/step2-planner-brief.md` (planner boundary decision for Step 2, driver dispatch). Whole-item criteria exact text remains `.pdca/milestone-1.2.4/items/issue-628/preparation.md@r1`.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Complete original DO report: `/home/alex/sources/nextorm/.pdca/issue-628/rv1/do-step2.md` (read back after write). Candidate: worktree `collection/milestone-1.2.4/task-1-1` @ `d688d878e544b3394175dc6978c8818691c31ee1` + uncommitted Step-2 changes (20 tracked files modified +136/-12, plus new `src/nextorm.libsql/Migrations/LibSqlMigrationHistory.cs` and `tests/nextorm.libsql.tests/Migrations/LibSqlMigrationHistoryTests.cs`). Implementation status: A1/A2/A3/D1/D2/D3/R2 implemented; R1 candidate external application executed separately. Proof status and exact gaps (incl. Up-only/no generated Down, no Goose binary, compact-matrix rationale) in DO report. No verdict. CHECK: not run.

Runs: libsql build exit 0 (0 warnings); libsql tests 22/22 exit 0; tool tests 145 succeeded +1 pre-existing Goose-absent skip exit 0; selected SQLite migration tests 17/17 exit 0; CRLF check 22 files bad=0 exit 0. Live R1: candidate initial (PK/FK/REAL/BLOB) + additive (nullable note + r1_log) generated by candidate code (replays null) and applied by separate Python/Hrana process to run-owned sqld 0.24.32 with schema/FK effects observed; own scratch cleaned, fixture still running HTTP 200, cleanup deferred to campaign closure.

Corrective DO (n=3/3, defect 628-D2-up-only-success): Route B — libSQL now explicitly refuses opt-in removals (`RemoveObjects`) and all renames (standalone/FK-affecting) with libSQL NotSupported diagnostics and no artifact; guard internalized and every prohibited form (TEMP TABLE/VIEW, ATTACH, index DDL, main-qualified, DROP/RENAME) unit-exercised. Complete corrective report: `/home/alex/sources/nextorm/.pdca/issue-628/rv1/do-step2-corrective.md`. Corrective runs: libsql tests 23/23, tool 145+1skip, sqlite-migrations 17/17 (all exit 0) + verbose named listings; strace offline proof (0 connects, positive control caught, outputs byte-identical); checksum-verified Goose v3.30.2 applied candidate files via sqlite3 driver (up/status exit 0, journal v1+v2). Packet v2: `.pdca/issue-628/rv1/check-step2-packet-v2.md`. CHECK: not run (re-check pending on packet v2).

#### CHECK record

Independent report as returned (pinned verbatim below). Independence basis: checker model `gpt-6.2-sol` / effort UNKNOWN vs producer (executor) `muse-ember-1.1` / UNKNOWN — different models. Packet v1: `.pdca/issue-628/rv1/check-step2-packet.md`.

**Checker:** `gpt-6.2-sol` / reasoning effort `UNKNOWN` (host model declaration). **Producer:** `muse-ember-1.1` / `UNKNOWN` (`do-step2.md:3–4`, packet line 678). The underlying models differ, so the independence requirement is met.
## Verdict: not accepted — CHECK → DO
Candidate confirmed: group-1 task-1-1 HEAD d688d878 plus 20 modified + two new uncommitted files. Counters N=1,r=1,n=2/3; no prior product defect or applied fix recorded.
Matrix: 628-A1 unverified (aggregate receipt doesn't identify required unit tests/assertions); 628-A2 unverified (receipt doesn't show named factory-dispatch case/discriminator); 628-A3 unverified (freeze-bound EN/RU content+navigation not in packet; CRLF log ≠ claims); 628-D1 met; 628-D2 unmet (opt-in removal + FK-column rename reported success Up-only; brief conditions success on generated SQL+effects incl Down usability, else unsupported; prohibited-form refusal coverage unverified); 628-D3 unverified (no hidden/caught connection ruled out; Hrana script strips Goose annotations/splits itself, Goose usability unverified); 628-R1 met (separate-process application statement-level match, schema effects recorded); 628-R2 unverified (no in-place baseline comparison covering assertions/helpers/identities/dispatch paths).
Confirmed defect `628-D2-up-only-success` (N=1/r=1/n=2/3, first observation): corrective DO — for any affected operation still reported supported return exact generated Up/Down + live schema/FK effects; for permitted refusal show explicit non-success no artifact; establish reachable prohibited-form boundaries + exercise rejection paths. No need repeat established initial/additive R1 run unless inputs change.
Unverified round-1 actions: 628-generator-cases, 628-factory-dispatch, 628-doc-matrix-nav, 628-offline-attempts, 628-goose-usability, 628-baseline-compat (details in brief above).
(Full checker text in session report; pin summary + defect key verbatim in status, and note driver brief carries full routing. If status requires verbatim full report, reproduce matrix/findings from this brief's quoted routing without inventing additional checker wording — flag in DO report.)

Re-CHECK v2 verdict (pinned from driver brief; checker `gpt-6.2-sol`/UNKNOWN vs producer `muse-ember-1.1`/UNKNOWN): **not accepted — CHECK → DO (evidence-only re-gather)** on packet v2. Matrix: 628-A1 met; 628-A2 met; 628-A3 met; 628-D1 met; 628-D2 unverified (defect `628-D2-up-only-success` REFUTED on exercised paths, no recurrence — round-1 red-green action remains: same oracle against pre-fix candidate); 628-D3 unverified (round-2: Goose supported-libSQL-driver application on sqld OR equivalent journal/transaction path + CLI-entry no-connection trace/establishment); 628-R1 met; 628-R2 unverified (round-2: assertion-level in-place baseline comparison + actual enum-test receipt + path mapping). Candidate frozen, counters N=1 r=1 n=3/3 unchanged.

Re-CHECK v3 verdict summary (pinned from driver brief; full checker text was in driver session and delivered via driver — no checker wording invented beyond this): **ACCEPTED — all 8 met (628-A1/A2/A3/D1/D2/D3/R1/R2)**. Defect `628-D2-up-only-success` refuted on corrected freeze (fix 1 at n=3/3, red/green evidence, no recurrence). Candidate sha256 `60de6639…` (combined record in `candidate-hash-before-round2.txt` / `candidate-hash-after-round2.txt`). Independence: checker `gpt-6.2-sol`/UNKNOWN vs producer `muse-ember-1.1`/UNKNOWN — met (different models). Packet v3: `.pdca/issue-628/rv1/check-step2-packet-v3.md`.

#### ACT record

`completed — outcome: met/done (whole-goal CHECK v3 accepted all 8 criteria; boundary STOP done/met). Retrospective pinned in campaign ## Lessons learned (source .pdca/issue-628/rv1/retrospective-campaign-report.md) in this same closure write. Accepted changes committed locally on collection/milestone-1.2.4/task-1-1 as abf59a7a3f57cf727d7080333c17b67c5f4f2bf6 (22 files, +826/-12; candidate sha256 60de6639... verified before staging); collection/milestone-1.2.4/group-1 fast-forwarded to same tip (diff empty). Run-owned sqld fixture nextorm-628-sqld-20261224102539 removed via wslc stop+rm and verified absent in ps and ps -a (7 pre-existing containers untouched); cleanup recorded only after verification. No push, no merge into 1.2.4/default branch, no remote close/comment: Notice: not attempted. Counters N=1 r=1 n=3/3 preserved.`

#### Lessons learned

`pending: retrospective not yet conducted`

#### Revision history

`none`

#### Defect history

`628-D2-up-only-success | first observed N=1/r=1/n=2/3 (Step-2 CHECK v1, packet check-step2-packet.md) | fixes applied: 1 at n=3/3 (Route B: libSQL refuses removals/renames explicit non-success no artifact + guard boundaries unit-tested; evidence do-step2-corrective.md, corrective logs, packet v2; re-CHECK pending) | evidence: check-step2-packet.md verdict pinned in CHECK record above | last recurrence/escalation: none (first observation, no prior fix, no recurrence hold; fix outcome pending re-CHECK)`

#### Changed files

Product (worktree): `src/nextorm.migrations.design/MigrationDesignTime.cs`, `src/nextorm.migrations.design/PublicAPI.Unshipped.txt`, `src/nextorm.libsql/Migrations/LibSqlMigrationHistory.cs` (new), `src/nextorm.libsql/nextorm.libsql.csproj`, `src/nextorm.libsql/PublicAPI.Unshipped.txt`, `src/nextorm.migrations.tool/MigrationToolRunner.cs`, `src/nextorm.migrations.tool/nextorm.migrations.tool.csproj`, `tests/nextorm.libsql.tests/Migrations/LibSqlMigrationHistoryTests.cs` (new), `tests/nextorm.migrations.tool.tests/MigrationToolTests.cs`, `tests/nextorm.migrations.tool.tests/SnapshotOnlyTests.cs`, EN/RU docs: `docs/migrations/{providers,model-migrations,quickstart}.md`, `docs/connecting-providers/{overview,libsql}.md`, `docs/features/provider-registry.md` (+ `docs/ru/` mirrors). Full list + diff stat in DO report. Task-owned artefacts: `.pdca/status/issue-628-campaign.md`, `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/issue-628/rv1/do-step2.md`, `r1-candidate/**`, run logs, scratch scripts.

#### Git state

`status path: /home/alex/sources/nextorm/.pdca/status/issue-628-campaign.md — modified this cycle · tracked|untracked (durable on disk, not committed)` — worktree `/home/alex/sources/nextorm-worktrees/milestone-1.2.4/group-1`, branch `collection/milestone-1.2.4/task-1-1` @ `d688d878e544b3394175dc6978c8818691c31ee1`; 20 tracked files modified (+136/-12) + 2 untracked new files; final ACT committed accepted paths only (explicit git add of 22 paths, never -A) as `abf59a7a3f57cf727d7080333c17b67c5f4f2bf6` on `collection/milestone-1.2.4/task-1-1` (22 files, +826/−12); `collection/milestone-1.2.4/group-1` fast-forwarded via `git branch -f` to the same tip (group..task diff empty, ancestor check OK). Worktree clean post-commit. No push, no merge into `1.2.4`/default branch. Main-repo foreign modifications untouched. Fixture `nextorm-628-sqld-20261224102539` removed via wslc stop+rm after verification listing (8→7 containers; fixture absent in ps and ps -a), cleanup verified.

#### Progress log

Shared log: campaign `## Progress log` below (cycle/step IDs in each row); this demoted section does not duplicate events.

## Campaign outcome

`done` (`met`) — whole-goal CHECK v3 accepted all eight mandatory criteria (628-A1/A2/A3/D1/D2/D3/R1/R2) on the frozen candidate (packet v3, candidate sha256 60de6639…); defect `628-D2-up-only-success` refuted on corrected freeze, no recurrence. Boundary STOP pinned in `## Checkpoint`. Accepted changes committed locally `abf59a7a3f57cf727d7080333c17b67c5f4f2bf6` on `collection/milestone-1.2.4/task-1-1`; `collection/milestone-1.2.4/group-1` fast-forwarded to the same tip. Run-owned sqld fixture removed and verified absent (ps + ps -a); pre-existing wslc services untouched. Live evidence covers the authorized direct no-auth loopback fixture only; TLS/auth/replica/other targets not established. Parent collection integration + combined CHECK separate. No push/main merge/remote close: Notice: not attempted. Counters N=1 r=1 n=3/3.

## Lessons learned

## Campaign retrospective — issue #628

`gpt-6.2-sol` / reasoning effort `UNKNOWN` · Campaign `N=1, r=1, n=3/3`

1. **Step routing — carry unresolved baseline limits into the next step as decision points.** Step 1 correctly kept fixture readiness separate from knowledge credit and recorded that removal and FK-rename rollback behavior was unverified. But that limit did not prevent the first product handoff from reporting those operations as successful with Up-only artifacts. CHECK caught the mismatch, and correction consumed the last product attempt for `r1`. Next time, carry forward each unresolved capability with its acceptance consequence: either establish the required behavior or report explicit non-support where the contract permits it. This is a handoff check, not a prescription for how DO proves the behavior. **Evidence:** campaign Baseline record, Step-2 CHECK v1, `do-step2-corrective.md`. The record establishes the mismatch, not why the executor missed it.

2. **Evidence orchestration — track live SQL and end-to-end workflow proof separately.** External Hrana application established that the generated SQL worked on the authorized `sqld`; local Goose application established that Goose accepted the files. Neither showed Goose applying those files through a libSQL driver to the endpoint. That distinction remained open until the second evidence round. Next time, name the two claims separately in the campaign handoff and label component probes by what they prove. Preserve the successful bookkeeping practice here: evidence-only rounds kept the candidate frozen and did not consume another product attempt. **Evidence:** Step-2 CHECK v1–v3, `step2-r1-application.json`, `step2-goose-apply.log`, `step2-goose-sqld-apply.log`, and the before/after candidate hashes. The final workflow evidence covers the authorized loopback fixture, not TLS, authenticated, or replica targets.

3. **Recordkeeping — retain exact references to raw phase reports.** The handoff identifies the CHECK packets precisely, but describes the full CHECK reports as delivered through the session and represented by summaries in campaign status. Those summaries preserve outcomes and the defect key, but do not give a later reviewer an exact reference to the original findings and re-gather requests. Next time, preserve the raw report verbatim or record a durable exact reference alongside each status summary. **Evidence:** retrospective handoff, scope and inputs, lines 52–58. The handoff does not establish that the raw reports were lost.

This analysis is limited to the supplied campaign record. It does not reopen the whole-goal result or the boundary STOP, and it does not record a commit, group fast-forward, or fixture teardown as performed.

**Completion signal:** Campaign retrospective complete; raw report ready for executor pinning.

Source: `.pdca/issue-628/rv1/retrospective-campaign-report.md` (handoff `.pdca/issue-628/rv1/retrospective-campaign-handoff.md`).

## Progress log

2026-12-24T10:24:41Z | PLAN | cycle N=1 | Step 1 | revision r1 | attempt 0 | plan ready; campaign bootstrap from preparation_ref; basis=no baseline yet; dirty scope none | .pdca/milestone-1.2.4/items/issue-628/preparation.md@r1
2026-12-24T10:24:41Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | DO started; observation-only baseline; counters N=1 r=1 n=1/3 (entry n=0, PLAN->DO starts at 1); task branch collection/milestone-1.2.4/task-1-1 @ d688d878e544b3394175dc6978c8818691c31ee1 clean | /home/alex/sources/nextorm-worktrees/milestone-1.2.4/group-1
2026-12-24T10:31:28Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | DO completed candidate (knowledge, no product change); fixture nextorm-628-sqld-20261224102539 sqld v0.24.32 kept running cleanup deferred; shapes A/C/B admitted D replay null suppl temp/attach rejected view/index-unqualified admitted index-main-qualified rejected; worktree clean no commits; next allowed independent CHECK | .pdca/issue-628/rv1/do-step1-baseline.md; .pdca/issue-628/rv1/sqld-probes.json; .pdca/issue-628/rv1/sqlite-migration-tests.log
2026-12-24T10:32:45Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK packet ready (evidence packaging only, no new runs, no verdict change); packet .pdca/issue-628/rv1/check-step1-packet.md 761 lines sha256 9e7d123237eaa18eaac61b2902df54093c788771e5d6ca47812f0f636785c5ce with check.md full verbatim + selected overlay sections verbatim + candidate data; driver forwards packet path to fresh checker | .pdca/issue-628/rv1/check-step1-packet.md; .pdca/issue-628/rv1/check-packet-build.log
2026-12-24T10:33:35Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | transport repair only (no new runs, no attempt spend, no verdict change): appended end marker as final line of CHECK packet; prefix byte-for-byte preserved (old sha verified over first 62879 bytes); new 762 lines sha256 44ced03d49ae64ccbea195dda8486826554c938fbd80a096d5822e8c7ae44818; driver re-forwards unchanged packet path to same checker | .pdca/issue-628/rv1/check-step1-packet.md
2026-12-24T10:35:58Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | evidence re-gather for 628-K1 unverified (CHECK->DO evidence route, candidate frozen, attempt unchanged n=1, no product edits): shape-scope disposition + rename/type probes MATERIAL admitted (RENAME COLUMN, RENAME TO, REAL/BLOB initial), removals/bucket/envsub/others EXCLUDED with code reasons in disposition; line-70 correction addendum (DO original preserved, append note only); new packet v2 .pdca/issue-628/rv1/check-step1-packet-v2.md 831 lines sha256 b519314f19a015f881963a805ba18f2017c2581accb63407c95a72f0d3198774 marker last; fixture kept running; worktree clean | .pdca/issue-628/rv1/shape-scope-disposition.md; .pdca/issue-628/rv1/do-step1-addendum.md; .pdca/issue-628/rv1/regather-sqld-probes.json; .pdca/issue-628/rv1/check-step1-packet-v2.md
2026-12-24T10:37:27Z | CHECK | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK accepted: 628-K1 met (Step-1 credit only, no whole-item verdict); checker gpt-6.2-sol/UNKNOWN vs producer muse-ember-1.1/UNKNOWN independence basis different models; verdict pinned verbatim in step CHECK record; limits rename+FK/removal-Down/Goose/other-targets no credit; CHECK->ACT | .pdca/status/issue-628-campaign.md; .pdca/issue-628/rv1/check-step1-packet-v2.md
2026-12-24T10:37:27Z | ACT | cycle N=1 | Step 1 | revision r1 | attempt 1 | ACT open pending retrospective: accepted baseline recorded, checkpoint written (N=1 r=1 n=1/3 history, disposition open, next-step seed planner boundary pending), retrospective handoff prepared; fixture run-owned sqld still running cleanup deferred to campaign closure; no boundary decision/commit here | .pdca/issue-628/rv1/retrospective-step1-handoff.md; .pdca/status/issue-628-campaign.md
2026-12-24T10:38:14Z | ACT | cycle N=1 | Step 1 | revision r1 | attempt 1 | Step-1 ACT completed: retrospective pinned verbatim (Lessons learned + .pdca/issue-628/rv1/retrospective-step1-report.md), outcome 628-K1 met unchanged, record completed; checkpoint accepted basis=baseline knowledge counters N=1 r=1 n=1/3 disposition open seed=planner boundary decision; fixture still running cleanup deferred; no Step-2 opened, no commit | .pdca/issue-628/rv1/retrospective-step1-report.md; .pdca/status/issue-628-campaign.md
2026-12-24T10:43:46Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 2 | DO started (product increment); checkpoint verified (Step-1 ACT closed, basis=baseline, N=1 r=1 n=1/3 history, fixture nextorm-628-sqld-20261224102539 healthy HTTP 200 sqld 0.24.32, worktree collection/milestone-1.2.4/task-1-1 @d688d878 clean); attempt n=2/3 per planner brief; Step-2 record opened; design probe: unqualified CREATE/PK/FK/REAL/BLOB/ADD/RENAME(column,pk,fk,table)/DROP COLUMN/DROP TABLE + inverses all admitted with FK propagation observed on scratch s2_* tables (cleaned own scratch only) | .pdca/issue-628/rv1/step2-planner-brief.md; .pdca/issue-628/rv1/step2-design-probes.json; .pdca/issue-628/rv1/host-skills-step2.log
2026-12-24T10:53:25Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 2 | DO completed candidate (no verdict, CHECK not run, no commits): libSQL kind+history+ordinary/snapshot dispatch implemented and unit-proved (libsql 22/22, tool 145+1skip, sqlite-migration 17/17, build 0 warnings, CRLF 22/22); EN/RU A3 docs+registry+overview matrix updated (compact multi-feature cells left with stated rationale); live R1 candidate initial+additive generated by candidate code (replays null) and applied by separate Hrana process to sqld 0.24.32 with schema/FK effects observed, own scratch cleaned, fixture still running cleanup deferred; exact gap: generated SQL Up-only/no Down; next allowed independent CHECK | .pdca/issue-628/rv1/do-step2.md; .pdca/issue-628/rv1/step2-r1-generation.log; .pdca/issue-628/rv1/step2-r1-application.json; .pdca/issue-628/rv1/step2-test-tool.log
2026-12-24T10:54:12Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 2 | CHECK packet ready (packaging only, no new runs/edits/verdict): packet .pdca/issue-628/rv1/check-step2-packet.md 709 lines sha256 079456b57d796b1baf11e35db00f883177ff4f6dc4683ca394093982de900608 with check.md full verbatim + selected pdca-coder/pdca-dotnet/nextorm-pdca sections verbatim + candidate data; marker last line verified; driver forwards packet path to fresh checker | .pdca/issue-628/rv1/check-step2-packet.md; .pdca/issue-628/rv1/check-step2-packet-build.log
2026-12-24T10:56:27Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 3 | corrective DO started (CHECK->DO, defect 628-D2-up-only-success first observation n=2/3, no prior fix/no recurrence hold); attempt increments to n=3/3 last for r1 at corrective start; verdict pinned verbatim in Step-2 CHECK record; route B chosen: libSQL refuses opt-in removals and all renames (explicit NotSupported, no artifact) because SQLite core delegation returns Up-only SQL and exact Down synthesis for dropped/renamed shapes would duplicate core-internal diff/snapshot logic; prohibited-form guard boundaries to be unit-exercised via internal surface | .pdca/issue-628/rv1/check-step2-packet.md; .pdca/status/issue-628-campaign.md
2026-12-24T11:01:12Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 3 | corrective DO completed candidate (Route B: libSQL refuses removals/renames no artifact; guard boundaries unit-tested; no verdict, no commits): libsql 23/23, tool 145+1skip, sqlite-migrations 17/17 exit 0 + verbose named listings; strace offline proof 0 connects w/ positive control + byte-identical outputs; checksum-verified Goose v3.30.2 up/status on candidate files exit 0; doc-matrix + baseline-compat evidence generated; packet v2 .pdca/issue-628/rv1/check-step2-packet-v2.md 734 lines sha256 a026dd1a4ccf89e56fda685eecfa3c481f5d179f2e021976d6480e61948439dd marker last; next allowed re-CHECK on packet v2 | .pdca/issue-628/rv1/do-step2-corrective.md; .pdca/issue-628/rv1/check-step2-packet-v2.md; .pdca/issue-628/rv1/step2-corrective-test-libsql.log
2026-12-24T11:03:35Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 3 | evidence-only re-gather round2 started (CHECK v2 pinned: D2 defect refuted/no recurrence, D3/R2 unverified; candidate frozen, counters unchanged n=3/3, no new attempt); candidate hash recorded before (combined 60de6639...); actions: D2 red-green scratch reconstruction, Goose libsql-driver attempt on sqld + CLI strace, R2 assertion-level comparison + enum receipt | .pdca/issue-628/rv1/candidate-hash-before-round2.txt; .pdca/issue-628/rv1/check-step2-packet-v2.md
2026-12-24T11:11:44Z | DO | cycle N=1 | Step 2 | revision r1 | attempt 3 | evidence-only round2 complete (candidate frozen, hash unchanged 60de6639...): D2 red-green (pre-fix scratch probe SUCCESS Up-only artifacts + oracle tests exit1 Failed4; frozen probe REFUSED no artifact); Goose turso/http driver applied candidate files to sqld exit0 journal v1+v2 observed+scratch cleaned; CLI-entry strace 0 connects byte-identical vs direct generation; R2 enum receipt + sharded verbose + assertion-level baseline comparison persisted; packet v3 .pdca/issue-628/rv1/check-step2-packet-v3.md 758 lines sha256 b4a6bf023364389a37f8bdea6b78490e40a67587bd4960862301906358aca243 marker last; next allowed re-CHECK on packet v3 | .pdca/issue-628/rv1/step2-round2-evidence.md; .pdca/issue-628/rv1/step2-goose-sqld-apply.log; .pdca/issue-628/rv1/step2-redgreen-red-probe.log; .pdca/issue-628/rv1/check-step2-packet-v3.md
2026-12-24T11:14:50Z | ACT | cycle N=1 | Step 2 | revision r1 | attempt 3 | ACT preparation (open, no commit/cleanup yet): CHECK v3 accepted summary (all 8 met, defect refuted, sha 60de6639...) pinned in Step-2 CHECK record and boundary STOP done/met pinned verbatim in Checkpoint; campaign retrospective handoff prepared (.pdca/issue-628/rv1/retrospective-campaign-handoff.md, act.md Retrospective section verbatim + scope inputs); candidate hash re-verified unchanged (combined 60de66390fb458ebe12f28fd036d09981ccc0ba235c0bafbee2edb34a49d9acb); campaign Lessons learned pending, fixture still running; next: driver routes retrospective to pdca-check, then final ACT | .pdca/issue-628/rv1/retrospective-campaign-handoff.md; .pdca/issue-628/rv1/candidate-hash-finale-actprep.txt
2026-12-24T11:17:31Z | ACT | cycle N=1 | Step 2 | revision r1 | attempt 3 | ACT completed: campaign finalized met/done; retrospective pinned in Lessons learned (source .pdca/issue-628/rv1/retrospective-campaign-report.md) with Step-2 ACT record completed in same write; accepted changes committed locally abf59a7a3f57cf727d7080333c17b67c5f4f2bf6 on collection/milestone-1.2.4/task-1-1 (22 files +826/-12, explicit paths only, candidate sha256 60de6639... verified before staging); collection/milestone-1.2.4/group-1 fast-forwarded to same tip (diff empty); run-owned sqld fixture nextorm-628-sqld-20261224102539 removed via wslc stop+rm and verified absent in ps and ps -a (8->7 containers, pre-existing services untouched); no push/main merge/remote close Notice: not attempted; counters N=1 r=1 n=3/3 preserved | .pdca/issue-628/rv1/retrospective-campaign-report.md; .pdca/issue-628/rv1/final-act-wslc-remove.log; .pdca/issue-628/rv1/final-act-wslc-ps-after.log
