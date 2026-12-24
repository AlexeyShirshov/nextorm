# issue-629 campaign

## Campaign state

Status: running
Form: incremental   Overlay: pdca-dotnet
Goal: enable `DRT-001-LIBSQL` (`UseDataRouting`), `DRT-002-LIBSQL` (`WithShardKey`), and `DRT-003-LIBSQL` (`AcrossBuckets`) for libSQL, preserve pre-SQL routing failures, and document support — specification in preparation_ref below.
Global acceptance: 629-A1, 629-A2, 629-A3, 629-D1 — exact text in `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1`, not retyped here.
Recipe: PLAN predicate evidence per preparation — for Step 1 knowledge: on a functioning, authorized direct `sqld` fixture, for each of topology routing (629-S1-TOP), shard-key point reads/writes (629-S1-KEY), and cross-bucket fan-out (629-S1-FAN), identify what already works and what observable gap remains; guards (629-S1-GUARDS: unrouted access disallowed, unresolvable bucket) must be distinguishable from post-SQL dispatch failures. A product failure on a functioning fixture is valid baseline knowledge; fixture availability alone, or an outcome confounded by a fixture failure, is not a baseline.
Allowed surface: reservation per preparation (`src/nextorm.libsql`, `tests/nextorm.libsql.integration.tests` and its fixture if affected, EN/RU routing and sharding docs, applicable TOCs, support matrix) — Step 1 dirty scope: none (observation only, no product edits; probe scripts are evidence/scratch only).
Increment unit: independently accepted decision-relevant knowledge for the current-state baseline (Step 1); thereafter one credited step result per step PLAN.
Floor: —   Target: whole-goal acceptance per preparation criteria 629-A1/A2/A3/D1 (mandatory unverified/unmet blocks PASS).
Preparation ref: `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1`
Commit policy: per preparation — original `автокомит` grant and M124-ACT authorize local commits of accepted changes at ACT on authorized `collection/**` branches only; no push or merge into `main`/the default branch; no remote close or comment. Step 1 (observation-only baseline): no product change, no commit this step.
Constraints: autonomous mode; .NET 11 via `python3 tools/dotnet-capped.py` on Linux/WSL for every build-capable dotnet command, one build at a time, workdir = group-2 worktree; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions; no DocFX; no public links to `docs/specs/**`; explicit #629-only Podman/Testcontainers authorization (planner limits binding): manual `podman run` of own new disposable sqld containers is the authorized route; pre-existing containers/services untouched including reused-container teardown; if manual podman run is unavailable, STOP probes and report exact gap, no wslc switch; replica mode out of scope this step (629-A2 later).
Effort accounting: no estimate recorded as cutoff; elapsed values are accounting only.
Baseline evidence: accepted Step-1 baseline knowledge (CHECK r2 accepted — see `## Baseline record`); evidence under rv1/rv2 evidence roots. Formal Step-1 ACT closure (retrospective lessons) pending.
Evidence root: `/home/alex/sources/nextorm/.pdca/issue-629/rv2/` (revised brief + packet v3; rv1 evidence preserved untouched under `/home/alex/sources/nextorm/.pdca/issue-629/rv1/`)
Steps: Step 1 → basis `no baseline yet` → credited: Step-1 baseline reachability knowledge (one observation-only credit, CHECK r2 accepted all met) → verdict: CHECK r2 accepted → evidence: `.pdca/issue-629/rv2/step1-brief-r2.md`, `.pdca/issue-629/rv1/do-step1-baseline.md`, `probe629-run.log`, `check-step1-packet-v3.md`; Step 2 → basis baseline reachability knowledge → credited: pending CHECK → verdict: pending → evidence: `.pdca/issue-629/rv2/` (Step-2 DO report `do-step2.md` at close-out)
Current step: 2   Phase: DO   Cycle: 1   Plan revision: r2   Attempt: 2/3
Next-step seed: none — Step 2 is the integrated product increment (whole-item criteria 629-A1/A2/A3/D1); after its CHECK, planner boundary decides closure/step.
Accepted knowledge: none yet.
Assumptions and unknowns: exact live behavior of routed/sharded libSQL construction and execution at task-start HEAD is unknown until Step-1 probes run; fixture endpoint IPs/ports recorded in Step-1 DO result.
Rejected approaches: none recorded.
Deferred: none open — replica branch (629-A2 refusal route, DO-chosen at Step-2 start: support would need sync-endpoint provisioning outside the direct-fixture authorization) and documentation (629-A3) are inside Step 2.
Blockers: none at bootstrap (Podman route verified: machine running, socket `/_ping` OK; two run-owned sqld containers created — see Step-1 DO result fixture record).
Protected/foreign: all pre-existing Podman containers (before-state: `mssql-fts-2022` running; mattermost/mattermost-postgres/t326-d3-2025/t326-d3-2022/t347-pg17 stopped); all wslc services; main-repo product tree outside group-2 worktree task branch.
Decisions: bootstrap opened Step 1 as observation-only current-state baseline; task branch `collection/milestone-1.2.4/task-2-1` created from group tip `d688d878e544b3394175dc6978c8818691c31ee1` in group-2 worktree; dirty scope none; run-owned sqld fixtures kept running for later steps (cleanup deferred to campaign closure).
Defect history: none.
Checkpoint: —
Pending approval ref / Approval record: not applicable: autonomous mode
Stop verdict:

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #629 — libSQL: data routing and sharding (DRT-001-LIBSQL, DRT-002-LIBSQL, DRT-003-LIBSQL) — https://github.com/AlexeyShirshov/nextorm/issues/629 (milestone 1.2.4 collection item; authoritative contract source is preparation_ref `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1`).

## Preparation record

ready: `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1` — preparation_state=ready, plan_revision r=1, counters at pin N=1 r=1 n=0; reference only, no copy.

## Baseline record

accepted (Step-1 credit, independent CHECK r2 accepted all met — see Step 1 `#### CHECK record`). Accepted baseline knowledge on unchanged `d688d878` with functioning direct sqld fixtures (v0.24.32 primary no-auth, distinguishable destinations):

- TOP/KEY/FAN (`met`, preserved from r1): routed/sharded libSQL contexts cannot be constructed through any supported public configuration at HEAD — common builder-alone construction gate (`InvalidOperationException`, 0–6 ms, zero SQL arrival, per-endpoint query-backs unchanged) on functioning fixtures (direct controls ok on both endpoints). Operation-level routing/shard/fan-out semantics themselves remain unverified (unreachable pre-fix); credited knowledge is the gate/reachability fact set in `do-step1-baseline.md`.
- GUARDS-reachability (`met` at r2): **both named guards unreachable in the required sharded configuration pre-fix** — common construction gate prevents entry (CFG-1..4, order-independent); fixture/observation failure distinguished (controls + positive controls detected dispatch per endpoint). Plain-direct router-required refusals recorded as **partial knowledge only** — reachability credit is not proof either guard rejects before SQL.
- Finding `629-LIBSQL-ROUTED-CONSTRUCTION` confirmed, zero fixes (Step 1 observation-only). Whole-item `629-D1` remains **unverified**, deferred to the conditional next product step (mandatory live proof of both guards there).

Basis at Step 1 entry was `no baseline yet`; task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1` remains the compatibility baseline identity. Evidence: `.pdca/issue-629/rv1/do-step1-baseline.md`, `probe629-run.log`, `do-step1-guards-addendum.md`, `guards-run.log`, `.pdca/issue-629/rv2/step1-brief-r2.md`, `check-step1-packet-v3.md`.

## Checkpoint

Step 1 CHECK r2 accepted — one observation-only baseline credit recorded (TOP/KEY/FAN preserved + GUARDS-reachability met; no product change, no commit). Accepted basis for the next step: baseline reachability knowledge in `## Baseline record`. Current step 1, Cycle N=1, Plan revision r2 (book revision from r1 at CHECK→PLAN decision (a); outgoing r1 attempt identity preserved), Attempt n=1/3 with history (entry n=0; DO start n=1/3; evidence re-gather and packet packaging spent no attempt). Disposition: open. Step-1 ACT open pending retrospective (handoff `.pdca/issue-629/rv2/retrospective-step1-handoff.md`); resume point = planner boundary decision after lessons (driver dispatches planner; Step-1 executor does not open a next step). Next-step seed (conditional, not opened): product increment enabling supported builder-only direct libSQL routed/sharded construction without default connection string (SQLite/PostgreSQL parity; preserve `UseLibSql(string)`), with live proof of BOTH `629-D1` guards as mandatory acceptance condition. Run-owned sqld fixtures `nextorm-629-sqld-a/b` still running; cleanup deferred to campaign closure.

## Step records

### Step 1

#### Current state

- task: `issue-629` · form: `campaign` (incremental) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=2` · attempt: `n=1/3`
- scope: Step 1 observation-only current-state baseline for #629 (DRT-001/002/003-LIBSQL, direct mode); r2 replaces only 629-S1-GUARDS with baseline-reachability criterion · status path: `/home/alex/sources/nextorm/.pdca/status/issue-629-campaign.md`
- goal: establish independently checked current-state knowledge on a functioning, authorized direct `sqld` fixture for topology routing, `WithShardKey` point reads/writes, `AcrossBuckets` fan-out, and pre-SQL guard distinguishability — the §PLAN record (`#### PLAN record`) and campaign `## Original task` are authoritative
- phase: `ACT` · record: `completed` · outcome: `Step-1 baseline credit accepted (CHECK r2 all met; Step-1 credit only, D1 unverified)`
- source: `collection-milestone-1.2.4 item #629 (driver dispatch, STEP-1)` · context refs: `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1`, `.pdca/status/collection-milestone-1.2.4.md`
- criteria: `629-A1, 629-A2, 629-A3, 629-D1` (whole-item) — exact text in preparation_ref `#### PLAN record` source, not retyped here; Step 1 credit rule is the knowledge rule in campaign Recipe; per-probe IDs 629-S1-TOP / 629-S1-KEY / 629-S1-FAN / 629-S1-GUARDS
- basis: `no baseline yet` at entry → accepted basis now baseline reachability knowledge (`## Baseline record`) · credited: one Step-1 baseline credit (TOP/KEY/FAN preserved + GUARDS-reachability met) · verdict: CHECK r2 accepted (all met)
- dirty scope: none (no product edits authorized or made in Step 1; probe scripts evidence/scratch only)
- counters at entry: `N=1 r=1 n=0`; DO start records `n=1/3` per base (first `PLAN(r) → DO` iteration, with history: entry n=0 → DO start n=1); book revision r1→r2 at CHECK→PLAN decision (a) preserves `N=1 n=1/3`, no attempt started; no credit invented at DO

#### Original task

See campaign `## Original task` (sole verbatim original task for this campaign).

#### PLAN record

##### r1

Immutable reference to the complete original preparation: `.pdca/milestone-1.2.4/items/issue-629/preparation.md@r1` (absolute: `/home/alex/sources/nextorm/.pdca/milestone-1.2.4/items/issue-629/preparation.md`). Step 1 brief (driver dispatch): direct-mode baseline only; disposable run-owned sqld fixtures via manual Podman route with distinguishable destinations; probes 629-S1-TOP/KEY/FAN/GUARDS with per-endpoint query-back evidence; replica mode out of scope; no product/test/docs edits; no commits; no verdict.

##### r2

Corrected same-step brief pinned at `.pdca/issue-629/rv2/step1-brief-r2.md` (CHECK → PLAN decision (a) verbatim + corrected 629-S1-GUARDS baseline-reachability criterion + retained TOP/KEY/FAN + conditional next-step seed). Replaces only 629-S1-GUARDS; r1 brief/verdicts/credits preserved in rv1. Book revision only: `N=1 n=1/3` preserved, no attempt started, no partial step acceptance. Route: independent re-CHECK against existing evidence (packet v3 in rv2); accept Step-1 only if CHECK accepts revised knowledge result.

#### Approval record

`not applicable: autonomous mode`

#### DO result

Complete original DO report: `/home/alex/sources/nextorm/.pdca/issue-629/rv1/do-step1-baseline.md` (read back after write). Candidate: worktree `collection/milestone-1.2.4/task-2-1` @ `d688d878e544b3394175dc6978c8818691c31ee1`, clean, no commits, dirty scope none. Implementation status: baseline knowledge produced YES for construction-gate question under recorded conditions; operation-level routing/shard/fan-out/guard behavior unreachable at HEAD (proof gaps listed in report). No verdict. CHECK: not run.

Fixture record (no secrets): run-owned containers `nextorm-629-sqld-a` (id `5b48aa051324…`, `127.0.0.1:18096->8080`, bridge IP `10.88.0.9:8080`) and `nextorm-629-sqld-b` (id `520ad063b103…`, `127.0.0.1:18097->8080`, bridge IP `10.88.0.10:8080`), image `ghcr.io/tursodatabase/libsql-server:v0.24.32`, `SQLD_NODE=primary`, no auth. Health HTTP 200 `/health`+`/version` (sqld 0.24.32) both endpoints at close-out; pre-existing Podman containers untouched. Fixtures KEPT running for later steps; cleanup deferred to campaign closure (not performed/claimed). Network note: loopback-published ports unreachable from executor WSL distro (reachable from Windows); probes used container bridge IPs with proxy env scrubbed — target condition recorded in report.

Per-probe outcomes (conditions: sqld v0.24.32 primary no-auth; probe build exit 0, run exit 0 — `probe629-run.log`):

| Probe | Outcome |
|---|---|
| CONTROL-A/B direct insert+read | ok both endpoints (markers `control-a`/`control-b` read back; fixtures functioning) |
| G0 post-SQL failure contrast | `TursoRemoteSqlException` no-such-table after dispatch (26 ms) — distinct signature |
| 629-S1-TOP | failed at construction (4 ms) `InvalidOperationException` builder-alone gate; round-robin/pin/default never reached; no fallback/collapse; query-backs unchanged |
| 629-S1-KEY | failed at construction (6 ms), same exception verbatim; point write/read never reached; bucket query-backs unchanged (all 0) |
| 629-S1-FAN | failed at construction (0 ms), same exception; fan-out never reached; query-backs unchanged |
| 629-S1-GUARDS | failed at construction (0 ms), same exception; operation guards unverified (unreachable); construction failure proven pre-SQL (timing + unchanged query-backs vs G0) |

Proof gaps (no credit claimed): actual host-selection behavior, `WithShardKey` confinement, `AcrossBuckets` semantics, operation-level guards, replica mode (out of scope this step). Code anchors in DO report (`LibSqlDataContext.cs:13`, `LibSqlDataContextOptionsBuilderExtensions.cs:9-15`, `DataContext.cs:147-155`). Exact next allowed: independent CHECK of Step 1 baseline.

Evidence re-gather round 1 (`629-S1-GUARDS-live-dispatch`, candidate frozen, `n=1/3` unchanged): addendum `.pdca/issue-629/rv1/do-step1-guards-addendum.md`, logs `guards-run.log` (exit 0), `guards-observer.log` (container-log diff added_lines=0 both). Supported routed/sharded construction unreachable (CFG-1..4 same builder-alone gate); GUARD-A family local pre-SQL throws on plain direct context; bucket-99 in sharded config unreachable; GUARD-B3/B4 dispatched on plain config. Packet v2: `.pdca/issue-629/rv1/check-step1-packet-v2.md`.

#### CHECK record

Independent CHECK verdict pinned (summary from driver routing; packet `.pdca/issue-629/rv1/check-step1-packet.md`): **629-S1-TOP `met`; 629-S1-KEY `met`; 629-S1-FAN `met`; 629-S1-GUARDS `unverified`**. Confirmed finding **`629-LIBSQL-ROUTED-CONSTRUCTION`** (builder-alone gate). Routing: evidence-only re-gather `629-S1-GUARDS-live-dispatch` round 1 (CHECK → DO evidence route; candidate frozen, counters unchanged `n=1/3`); GUARDS credit pending re-gather. Independence basis: producer `muse-ember-1.1` / effort `UNKNOWN`; checker identity/effort recorded by driver with verdict routing.

Re-CHECK v2 verdict pinned (summary from driver routing; packet `.pdca/issue-629/rv1/check-step1-packet-v2.md`): **NOT accepted (Step-1 only). 629-S1-TOP/KEY/FAN `met` (preserved); 629-S1-GUARDS `unverified`** — CFG-1..4 construction-blocked; plain-direct B1 stopped at missing-router, not bucket validation; B3/B4 dispatched remote missing-table (plain mode, not sharded guard); neither named guard reached in required configuration. Finding **`629-LIBSQL-ROUTED-CONSTRUCTION` confirmed again** (`N=1 r=1 n=1/3`, zero fixes). Observer limits recorded (container logs insensitive, query-backs unchanged even when dispatched, timing overlaps). Routing: **CHECK → PLAN** review achievability of `629-S1-GUARDS` under frozen observation-only scope; credits/counters preserved. Missing proof = separate executions of both guards on a supported sharded libSQL context with exceptions/timing/arrival on both endpoints.

CHECK r2 adjudication pinned (summary from driver routing; packet `.pdca/issue-629/rv2/check-step1-packet-v3.md`): **ACCEPTED — all met (629-S1-TOP/KEY/FAN preserved + 629-S1-GUARDS-reachability met)** under corrected r2 criterion (planner decision (a)). Finding `629-LIBSQL-ROUTED-CONSTRUCTION` confirmed, zero fixes. Whole-item `629-D1` remains unverified, deferred to conditional next product step (mandatory live proof of both guards there; not a prerequisite to starting the fix). Counters `N=1 r=2 n=1/3`. Independence basis: checker `gpt-6.2-sol` / effort `UNKNOWN` vs producer `muse-ember-1.1` / effort `UNKNOWN` — different models, independence met. **CHECK → ACT**: one observation-only baseline credit recorded (see `## Baseline record`); no product change, no commit.

#### ACT record

`completed (2026-12-24T11:43:56Z) — outcome: Step-1 baseline credit accepted (CHECK r2 all met; TOP/KEY/FAN preserved + GUARDS-reachability met under corrected r2 criterion)` — accepted baseline knowledge recorded in `## Baseline record` (construction gate both guards unreachable pre-fix; plain-direct partial only). Retrospective report pinned verbatim in `#### Lessons learned` (source `.pdca/issue-629/rv2/retrospective-step1-report.md`; handoff `.pdca/issue-629/rv2/retrospective-step1-handoff.md`) in this same closure write. Checkpoint preserved: accepted basis above, counters `N=1 r=2 n=1/3`, disposition open, conditional next-step seed (product step enabling builder-only routed/sharded construction with both-guards live proof mandatory; D1 whole-item unverified until observed). Fixtures `nextorm-629-sqld-a/b` still running, cleanup deferred to campaign closure. No boundary decision here (driver dispatches planner after lessons; Step-2 not opened); no commit. Outcome unchanged: step credit only.

#### Lessons learned

### ACT retrospective — issue #629, campaign Step 1

Checker: `gpt-6.2-sol` / effort `UNKNOWN`. Producer: `muse-ember-1.1` / effort `UNKNOWN`. Scope: observation-only direct-libSQL baseline at clean `d688d878`; `N=1 r=2 n=1/3`. No product change.

1. **Planning — separate baseline reachability from product behavior.** The r1 guard criterion required operation-level evidence, but supported routed/sharded construction stopped before either named guard could run. The evidence re-gather confirmed the construction gate and did not close that gap. The r2 revision separated what the frozen baseline could establish from what the product step must prove, without spending another attempt or changing `629-D1`. For future frozen baselines, name the prerequisites for reaching each operation and state what an observed blocker establishes. Evidence: `629-LIBSQL-ROUTED-CONSTRUCTION`, `P629-BASELINE-GUARD-REACHABILITY`, `.pdca/issue-629/rv2/step1-brief-r2.md`, and `docs/specs/design/D629-pdca-baseline-guard-reachability.md` (linked process record, outside the candidate).

2. **Verification — use separate positive controls for the fixture and the observer.** Distinct direct write/read markers on both endpoints showed that the fixtures worked over the bridge route despite the WSL loopback failure. Known dispatched reads and remote errors also exposed the limits of the SQL-arrival evidence: default container logs stayed silent, table counts stayed unchanged, and local and remote timings overlapped. Those signals cannot prove absence of SQL. In future guard probes, validate the arrival observer against attributable successful and failed dispatches on each destination before relying on silence. Evidence: `.pdca/issue-629/rv1/probe629-run.log`, `guards-run.log`, and `guards-observer.log`.

3. **Provenance — preserve raw phase reports before routing.** The re-gather and revision reused the original run receipts without modifying the frozen result or consuming another attempt. But the full CHECK reports were not separately persisted; status summaries and input packets preserve the decisions, not the original wording. Persist each raw report or an exact reference to it at handoff. Evidence: `.pdca/status/issue-629-campaign.md` (`CHECK record`, `Revision history`) and packets v1–v3.

**Limits:** This baseline did not establish downstream routing or sharding behavior, either operation-level `629-D1` guard, replica behavior, or documentation. Fixture cleanup was deferred and is not claimed. This report uses only the supplied record and does not reconstruct missing CHECK text.

**Completion signal:** Retrospective analysis complete; raw report ready for executor pinning.

Source: `.pdca/issue-629/rv2/retrospective-step1-report.md` (handoff `.pdca/issue-629/rv2/retrospective-step1-handoff.md`).

#### Revision history

2026-12-24T11:41:08Z | r1 → r2 | CHECK→PLAN decision (a): corrected 629-S1-GUARDS to baseline-reachability criterion (only GUARDS replaced; TOP/KEY/FAN retained); outgoing r1 attempt identity preserved (`N=1 n=1/3`, TOP/KEY/FAN met, GUARDS unverified, Step-1 not accepted); no attempt started at r2; evidence root for revised brief `rv2`, rv1 untouched | `.pdca/issue-629/rv2/step1-brief-r2.md`

#### Defect history

`629-LIBSQL-ROUTED-CONSTRUCTION | first observed N=1/r=1/n=1/3 Step-1 baseline (TOP/KEY/FAN/GUARDS construction failures, probe629-run.log) | fixes applied: 0 (Step 1 observation-only; candidate frozen) | evidence: .pdca/issue-629/rv1/do-step1-baseline.md; .pdca/issue-629/rv1/probe629-run.log; CHECK packet v1 matrix TOP/KEY/FAN met GUARDS unverified; re-gather guards-run.log CFG-1..4 | last recurrence/escalation: confirmed again by CHECK v2 at N=1/r=1/n=1/3 zero fixes (same builder-alone gate after evidence re-gather round 1; no corrective fix attempted, candidate frozen); routed CHECK→PLAN review achievability of 629-S1-GUARDS under frozen observation-only scope`

`P629-BASELINE-GUARD-REACHABILITY | first observed N=1/r=1/n=1/3 Step-1 (baseline contract tied step credit to operation-level guard proof the unchanged product could not reach; resolved by CHECK→PLAN decision (a) r2 criterion correction) | fixes applied: 0 product (process spec only) | evidence: .pdca/issue-629/rv2/step1-brief-r2.md; .pdca/issue-629/rv1/check-step1-packet-v2.md; .pdca/issue-629/rv1/do-step1-guards-addendum.md | spec: docs/specs/design/D629-pdca-baseline-guard-reachability.md (main repo, uncommitted, outside lane candidate) | last recurrence/escalation: none (single occurrence; planner decision (a) applied)`

#### Changed files

Product files: `none` — Step 1 dirty scope none (worktree clean verified). Task-owned artefacts (not product):

- `.pdca/status/issue-629-campaign.md` → campaign runtime status created/updated this step
- `.pdca/status/collection-milestone-1.2.4.md` → item-629/group-2 projection in-progress + progress events
- `.pdca/issue-629/rv1/do-step1-baseline.md` → Step 1 DO report (complete original)
- `.pdca/issue-629/rv1/scratch/probe629/**`, `scratch/run_probe629.py`, `scratch/fixture_*.py`, `scratch/net_probe*.py`, `scratch/podman_discover.py` → throwaway probe scripts (evidence scratch only, never product tree)
- `.pdca/issue-629/rv1/*.log` → run evidence (discover/create/health/net/probe/final)

#### Git state

`status path: /home/alex/sources/nextorm/.pdca/status/issue-629-campaign.md — created this cycle · untracked (durable on disk, not committed)` — task branch `collection/milestone-1.2.4/task-2-1` created from group tip `d688d878e544b3394175dc6978c8818691c31ee1` in worktree `/home/alex/sources/nextorm-worktrees/milestone-1.2.4/group-2`; clean at bootstrap; no add/stage/commit/push/merge in Step 1.

#### Progress log

Shared log: campaign `## Progress log` below (cycle/step IDs in each row); this demoted section does not duplicate events.

### Step 2

#### Current state

- task: `issue-629` · form: `campaign` (incremental) · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=2` · attempt: `n=2/3` (DO start booked 2026-12-24T11:48:03Z; history: Step-1 entry n=0 → n=1/3; r1→r2 book preserved n=1/3; Step-2 DO start n=2/3, one corrective attempt left in r2)
- scope: Step 2 integrated product increment per planner boundary brief — 629-S2-ENTRY (supported public builder-only libSQL routed/sharded construction, `UseLibSql(string)` preserved), 629-A1 live direct sqld routing/shard/fan-out, 629-A2 replica refusal branch (DO-chosen: named refusal in routed/sharded contexts; unrouted replica preserved — support route needs sync-endpoint provisioning outside direct-fixture authorization), 629-A3 EN/RU docs + support matrix, 629-D1 mandatory live guard proof with strengthened observer · status path: `/home/alex/sources/nextorm/.pdca/status/issue-629-campaign.md`
- goal: whole-item criteria 629-A1/A2/A3/D1 (exact text in preparation_ref) on the Step-2 candidate
- phase: `DO` · record: `candidate complete, pending CHECK` · outcome: `pending CHECK`
- basis: accepted Step-1 baseline reachability knowledge (`## Baseline record`) → credited: pending · verdict: pending
- dirty scope: `src/nextorm.libsql` (+ PublicAPI.Unshipped), `tests/nextorm.libsql.integration.tests` (+ readme), EN/RU routing/sharding docs + libsql provider pages + applicable TOCs + support matrix (provider-registry/feature-matrix); shared core only for a demonstrated #629 gap (none planned)
- checkpoint verified at DO start: worktree `collection/milestone-1.2.4/task-2-1` @ `d688d878e544b3394175dc6978c8818691c31ee1` clean; fixtures `nextorm-629-sqld-a/b` v0.24.32 running, `/health`+`/version` HTTP 200 at 10.88.0.9/10.88.0.10:8080 (`.pdca/issue-629/rv2/step2-checkpoint.log`); host skills exact-ID failed 5/5, pack reads OK 5/5 (`.pdca/issue-629/rv2/step2-host-skills.log`); evidence root `.pdca/issue-629/rv2/`

#### Original task

See campaign `## Original task` (sole verbatim original task for this campaign).

#### PLAN record

##### Step-2 brief (planner boundary, binding — driver dispatch verbatim summary in DO report)

One integrated increment: 629-S2-ENTRY supported PUBLIC builder-only configuration constructs direct libSQL routed+sharded contexts using configured destinations, WITHOUT default connection string, SQLite/PostgreSQL usability parity (DO chooses API shape); preserve `UseLibSql(string)` exactly; evidence distinguishes supported public construction from private entry/unrouted fallback. 629-A1 live direct sqld topology routing + `WithShardKey` point read/write confined to resolved bucket + `AcrossBuckets` fan-out existing semantics, destination attribution + transient effects captured while observable, per-endpoint query-backs. 629-A2 DO-chosen branch: support per-topology/per-bucket replica options distinct from single constructor replica, OR explicitly refuse libSQL replica routing by name in routed/sharded contexts (observed error naming libSQL replica routing unsupported; unrouted replica preserved); direct-fixture authorization does not extend to replica infra provisioning beyond existing fixtures/probe patterns. 629-A3 EN/RU routing/sharding docs + support matrix mark DRT-001/002/003-LIBSQL accurately incl replica branch; TOCs consistent. 629-D1 MANDATORY: separate live outcomes (i) disallowed unrouted access, (ii) unresolvable required bucket — each attributable to named guard, precedes SQL at EITHER destination; observer demonstrated to detect dispatch at EACH destination (positive controls: dispatched read markers + remote SQL errors per endpoint); multi-signal attribution (exception origin stack/type + observer positive controls + endpoint state). Controls: backward-compatible, baseline tests unweakened (FluentAssertions), dirty scope libsql construction/routing surfaces + relevant tests/fixtures + docs/matrix only. Fixtures: reuse a/b run-owned sqld 0.24.32 via bridge IPs privately; never record connection strings/secrets. CRLF; PublicAPI updates if new public API. No commits this step (ACT after CHECK).

#### Approval record

`not applicable: autonomous mode`

#### DO result

Complete original DO report: `/home/alex/sources/nextorm/.pdca/issue-629/rv2/do-step2.md` (86 lines, read back after write). Candidate: worktree `collection/milestone-1.2.4/task-2-1` @ `d688d878e544b3394175dc6978c8818691c31ee1` + uncommitted Step-2 diff (11 modified + 2 new test files), no commits, no shared-core changes. Implementation status: complete candidate for all Step-2 criteria (S2-ENTRY builder-only `UseLibSql()`, A1 live routed/sharded direct, A2 replica **refusal** branch by name in routed/sharded contexts with unrouted replica preserved, A3 EN/RU docs+matrix, D1 both guards live); proof status per criterion in DO report (no verdict). CHECK: not run.

Run records (full logs under `.pdca/issue-629/rv2/step2/`): build tests exit 0 0W/0E (`build-libsql-tests-2.log`, after fixing 5 test compile errors from first build); construction tests 11/11 exit 0; live routing/sharding tests 5/5 exit 0 (`live-tests.log`); core routing/sharding unit regression 162/162 exit 0; existing direct-mode combined run 5/6 (RenamedColumn seed-order first-run failure, pre-existing dependency — passes 1/1 on seeded rerun, `existing-direct-renamed-rerun2.log`); docs check exit 0 FAILURES []. Fixtures a/b same IDs as Step 1 (no recreate/restart), health 200 both at close-out (`step2-final-state.log`); cleanup still deferred to campaign closure.

#### CHECK record

CHECK verdict pinned (summary from driver routing; packet `.pdca/issue-629/rv2/check-step2-packet.md`): **NOT accepted — all criteria unverified (evidence gaps); conditional defect on ENTRY string-entry substitution**. Routing: evidence-only re-gather round 1 (candidate FROZEN, no product edits, counters unchanged `N=1 r=2 n=2/3`); requested receipts: `629-S2-native-case-receipt`, `629-S2-string-entry-baseline`, `629-A3-exact-doc-cells`, `629-D1-dispatch-attribution`. No attempt spent by re-gather.

#### ACT record

`pending`

#### Lessons learned

`pending`

#### Revision history

- Step 2 opened under existing r2 (book revision from Step-1 CHECK→PLAN); no new revision at Step-2 entry; attempt booked n=1/3 → n=2/3 at DO start.

#### Defect history

- `629-LIBSQL-ROUTED-CONSTRUCTION` carried from Step 1 (fixes applied: 0 in Step 1 observation-only); Step-2 fix candidate applied under n=2/3 (builder-only `UseLibSql()`; evidence `.pdca/issue-629/rv2/do-step2.md` + `step2/construction-tests.log` 11/11 + `step2/live-tests.log` 5/5; pending CHECK — see Step-1 `#### Defect history` for full record).

#### Changed files

Product: `src/nextorm.libsql/LibSqlDataContext.cs`, `src/nextorm.libsql/LibSqlDataContextOptionsBuilderExtensions.cs`, `src/nextorm.libsql/PublicAPI.Unshipped.txt`, `src/nextorm.libsql/readme.md`. Tests: `tests/nextorm.libsql.integration.tests/LibSqlRoutingConstructionTests.cs` (new), `tests/nextorm.libsql.integration.tests/LibSqlRoutingShardingLiveTests.cs` (new), `tests/nextorm.libsql.integration.tests/readme.md`. Docs: `docs/connecting-providers/libsql.md`, `docs/ru/connecting-providers/libsql.md`, `docs/features/provider-registry.md`, `docs/ru/features/provider-registry.md`, `docs/features/feature-matrix.md`, `docs/ru/features/feature-matrix.md`. Task-owned artefacts: `.pdca/issue-629/rv2/do-step2.md`, `.pdca/issue-629/rv2/step2/**` (scripts+logs), this status file. Tracked diff stat: 11 files +241/-16 (`step2/step2-final-state.log`); `git diff --check` exit 0.

#### Git state

Worktree `collection/milestone-1.2.4/group-2`, branch `collection/milestone-1.2.4/task-2-1` @ `d688d878e544b3394175dc6978c8818691c31ee1` + Step-2 uncommitted diff (11 modified, 2 untracked test files; `git diff --check` exit 0, CRLF verified per file in `step2/step2-final-state.log`); no add/stage/commit/push/merge in Step 2 DO (ACT after CHECK owns commits).

#### Progress log

Shared log: campaign `## Progress log` below (cycle/step IDs in each row); this demoted section does not duplicate events.

## Campaign outcome

`pending` (running)

## Lessons learned

`pending: retrospective not yet conducted`

## Progress log

2026-12-24T11:27:30Z | PLAN | cycle N=1 | Step 1 | revision r1 | attempt 0 | plan ready; campaign bootstrap from preparation_ref; basis=no baseline yet; dirty scope none | .pdca/milestone-1.2.4/items/issue-629/preparation.md@r1
2026-12-24T11:27:30Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | DO started; observation-only baseline; counters N=1 r=1 n=0 entry -> n=1/3 at DO start (history preserved); task branch collection/milestone-1.2.4/task-2-1 @ d688d878e544b3394175dc6978c8818691c31ee1 clean; host skills exact-ID failed 5/5, pack reads OK 5/5 | /home/alex/sources/nextorm-worktrees/milestone-1.2.4/group-2; .pdca/issue-629/rv1/host-skills.log
2026-12-24T11:30:09Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | DO completed candidate (knowledge only, no product change, no verdict): run-owned sqld v0.24.32 fixtures nextorm-629-sqld-a/b kept running cleanup deferred; CONTROL direct ok both endpoints, G0 post-SQL TursoRemoteSqlException distinct; TOP/KEY/FAN/GUARDS all failed at construction InvalidOperationException builder-alone gate 0-6ms zero SQL arrival query-backs unchanged, operation semantics unverified unreachable; worktree clean no commits; next allowed independent CHECK of Step 1 baseline | .pdca/issue-629/rv1/do-step1-baseline.md; .pdca/issue-629/rv1/probe629-run.log; .pdca/issue-629/rv1/fixture-final.log
2026-12-24T11:31:44Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK packet ready (packaging only, no new runs, no verdict change); packet .pdca/issue-629/rv1/check-step1-packet.md 793 lines sha256 86502aa0d51116faf2a65627f32dcc758ba4545f045161375aeb24e6a21cd776 with check.md full verbatim + selected pdca-coder/pdca-dotnet/nextorm-pdca sections verbatim + candidate data; marker last line verified; driver forwards packet path to fresh checker | .pdca/issue-629/rv1/check-step1-packet.md
2026-12-24T11:33:05Z | CHECK | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK verdict pinned: 629-S1-TOP met; 629-S1-KEY met; 629-S1-FAN met; 629-S1-GUARDS unverified; confirmed finding 629-LIBSQL-ROUTED-CONSTRUCTION (builder-alone gate); evidence-only re-gather 629-S1-GUARDS-live-dispatch round 1 (candidate frozen, counters unchanged n=1/3, fixtures kept running) | .pdca/issue-629/rv1/check-step1-packet.md; .pdca/issue-629/rv1/do-step1-baseline.md
2026-12-24T11:37:14Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | evidence re-gather round1 complete (candidate frozen, n unchanged, no product edits): no supported routed/sharded construction (CFG-1..4 builder-alone gate); GUARD-A1/A2/A3/B1/B2 local InvalidOperationException pre-SQL on plain direct (1-16ms, query-backs unchanged both endpoints); GUARD-B3/B4 dispatched TursoRemoteSqlException on plain config; positive controls dispatched-read+G0 detected per endpoint, container-log observer insensitive added_lines=0; worktree clean HEAD unchanged; next allowed re-CHECK on packet v2 | .pdca/issue-629/rv1/do-step1-guards-addendum.md; .pdca/issue-629/rv1/guards-run.log; .pdca/issue-629/rv1/guards-observer.log
2026-12-24T11:37:14Z | DO | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK packet v2 ready (packaging only, no new runs, no verdict change): packet .pdca/issue-629/rv1/check-step1-packet-v2.md 871 lines sha256 a91df14380887b5e57798a3e12b32a9d7d4b91cb44cd625888840e9ee67ddf72 (v1 minus marker + guards addendum + pointers + marker last verified); driver forwards packet path to same checker | .pdca/issue-629/rv1/check-step1-packet-v2.md
2026-12-24T11:38:24Z | CHECK | cycle N=1 | Step 1 | revision r1 | attempt 1 | CHECK v2 verdict pinned: NOT accepted (Step-1 only); TOP/KEY/FAN met preserved; GUARDS unverified (CFG1-4 construction-blocked, B1 missing-router not bucket validation, B3/B4 dispatched plain-mode not sharded guard, neither named guard reached in required configuration); finding 629-LIBSQL-ROUTED-CONSTRUCTION confirmed again N=1 r=1 n=1/3 zero fixes; observer limits recorded; routing CHECK->PLAN review achievability of 629-S1-GUARDS under frozen observation-only scope; missing proof = both guards executed on supported sharded libSQL context with exceptions/timing/arrival both endpoints; credits/counters preserved | .pdca/issue-629/rv1/check-step1-packet-v2.md; .pdca/issue-629/rv1/do-step1-guards-addendum.md
2026-12-24T11:41:36Z | PLAN | cycle N=1 | Step 1 | revision r2 | attempt 1 | CHECK->PLAN decision (a) pinned: book revision r1->r2 (N=1 n=1/3 preserved, no attempt started, no partial acceptance); corrected 629-S1-GUARDS baseline-reachability brief at rv2/step1-brief-r2.md referencing rv1 evidence untouched (v1/v2 shas verified unchanged 86502aa0/a91df143); process defect P629-BASELINE-GUARD-REACHABILITY spec docs/specs/design/D629-pdca-baseline-guard-reachability.md in main tree (uncommitted, only new file there, foreign mods untouched); packet v3 .pdca/issue-629/rv2/check-step1-packet-v3.md 850 lines sha256 2678dcfa88ada34b15f0384de569a644a61b287f510db9cc3d5a960ae204da03 marker last verified; group-2 worktree still clean @d688d878; step-1 revised-pending-reCHECK, driver forwards packet v3 to same checker | .pdca/issue-629/rv2/step1-brief-r2.md; .pdca/issue-629/rv2/check-step1-packet-v3.md; docs/specs/design/D629-pdca-baseline-guard-reachability.md
2026-12-24T11:43:07Z | CHECK | cycle N=1 | Step 1 | revision r2 | attempt 1 | CHECK r2 accepted all met: TOP/KEY/FAN preserved + 629-S1-GUARDS-reachability met (corrected r2 criterion); finding 629-LIBSQL-ROUTED-CONSTRUCTION confirmed zero fixes; D1 whole-item unverified deferred to conditional product step; counters N=1 r=2 n=1/3; independence checker gpt-6.2-sol/UNKNOWN vs producer muse-ember-1.1/UNKNOWN met (different models); CHECK->ACT one observation-only baseline credit, baseline+checkpoint recorded, no product change/commit | .pdca/issue-629/rv2/check-step1-packet-v3.md; .pdca/status/issue-629-campaign.md
2026-12-24T11:43:07Z | ACT | cycle N=1 | Step 1 | revision r2 | attempt 1 | ACT open pending retrospective: accepted baseline recorded (construction gate both guards unreachable pre-fix; plain-direct partial only), checkpoint written (N=1 r=2 n=1/3, disposition open, conditional next-step seed per planner r2), retrospective handoff prepared; fixtures nextorm-629-sqld-a/b still running cleanup deferred to campaign closure; no boundary decision/commit here | .pdca/issue-629/rv2/retrospective-step1-handoff.md; .pdca/issue-629/rv2/step1-brief-r2.md
2026-12-24T11:43:56Z | ACT | cycle N=1 | Step 1 | revision r2 | attempt 1 | Step-1 ACT completed: retrospective pinned verbatim (Lessons learned + .pdca/issue-629/rv2/retrospective-step1-report.md), outcome Step-1 baseline credit unchanged (TOP/KEY/FAN preserved + GUARDS-reachability met; D1 unverified), record completed; checkpoint accepted basis=baseline reachability knowledge counters N=1 r=2 n=1/3 disposition open seed=conditional product step; fixtures still running cleanup deferred; no Step-2 opened, no commit | .pdca/issue-629/rv2/retrospective-step1-report.md; .pdca/status/issue-629-campaign.md
2026-12-24T11:48:03Z | PLAN | cycle N=1 | Step 2 | revision r2 | attempt 1 | Step-2 brief opened (planner boundary, integrated increment 629-S2-ENTRY/A1/A2-refusal/A3/D1); basis=Step-1 accepted baseline reachability knowledge; checkpoint verified (worktree clean @d688d878, fixtures a/b running health 200 both endpoints); attempt not yet booked | .pdca/issue-629/rv2/step2-checkpoint.log; .pdca/status/issue-629-campaign.md
2026-12-24T11:48:03Z | DO | cycle N=1 | Step 2 | revision r2 | attempt 2 | DO started; attempt booked n=1/3 -> n=2/3 at DO start (one corrective left in r2); host skills exact-ID failed 5/5, pack reads OK 5/5; A2 refusal branch chosen (support needs sync-endpoint provisioning outside direct-fixture authorization); evidence root .pdca/issue-629/rv2/ | .pdca/issue-629/rv2/step2-host-skills.log; .pdca/issue-629/rv2/step2-checkpoint.log
2026-12-24T12:16:08Z | DO | cycle N=1 | Step 2 | revision r2 | attempt 2 | DO completed candidate (no verdict, no commits): builder-only UseLibSql() + replica-routing named refusal + EN/RU docs/matrix; build exit0 0W/0E, construction 11/11, live routing/sharding 5/5, core routing/sharding 162/162, existing direct 5/6 combined (RenamedColumn seed-order, rerun 1/1 pass), docs check FAILURES []; fixtures a/b same IDs health 200 cleanup deferred; next allowed independent CHECK of Step 2 | .pdca/issue-629/rv2/do-step2.md; .pdca/issue-629/rv2/step2/live-tests.log; .pdca/issue-629/rv2/step2/step2-final-state.log
2026-12-24T12:23:30Z | DO | cycle N=1 | Step 2 | revision r2 | attempt 2 | CHECK packet ready (packaging only, no new runs, no verdict change): packet .pdca/issue-629/rv2/check-step2-packet.md 881 lines sha256 c92f64ea86215fa9409754caf494d14640691e5380c9f6456860b48f980a86ad with check.md full verbatim + selected pdca-coder/pdca-dotnet/nextorm-pdca sections verbatim + candidate data; marker last line verified; driver forwards packet path to fresh checker | .pdca/issue-629/rv2/check-step2-packet.md
2026-12-24T12:25:29Z | CHECK | cycle N=1 | Step 2 | revision r2 | attempt 2 | CHECK verdict pinned: NOT accepted, all criteria unverified (evidence gaps; ENTRY string-entry substitution conditional defect); routing evidence-only re-gather round1 (candidate frozen, counters unchanged N=1 r=2 n=2/3); requested 629-S2-native-case-receipt + 629-S2-string-entry-baseline + 629-A3-exact-doc-cells + 629-D1-dispatch-attribution | .pdca/issue-629/rv2/check-step2-packet.md; .pdca/status/issue-629-campaign.md
