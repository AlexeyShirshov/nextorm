# Cycle status: issue-511 / cycle 1

## Current state

- task: `issue-511` · form: `cycle` · specialized skill: `coder+.NET` (`pdca-dotnet`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `issue-511 (#511) as a cycle item of collection milestone-1.1.7` · status path: `.pdca/status/issue-511-1.md`
- goal: `Positional 1-based ROW_NUMBER() numbering as a first-class engine capability on QueryCommand/builders over the ordered source, with dialect rendering/refusal and NextormQueryProvider mapping for indexed Select/Where and Index(), under the issue #511 conditions` — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `done`
- source: `collection milestone-1.1.7 item issue-511 dispatched through the primary session` · context refs: `.pdca/status/collection-milestone-1.1.7.md §Original task (issue-511 goal/brief); .pdca/milestone-1.1.7/rv1/entry-plan.md`
- compatibility: `backward-compatible` · baseline: `tests at 1.1.7@72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1` · authorization: `none identified`
- criteria: `C-1…C-6 and I511-1…I511-8` — exact text in §PLAN record `r1` (source: `.pdca/issue-511/rv1/item-plan.md`), not retyped here

## Original task

pdca по открытым тикетам 1.1.7 автономно автокомит в отдельном ворктри

Collection original task verbatim above, stored in `.pdca/status/collection-milestone-1.1.7.md` §Original task. Item goal/brief verbatim by exact reference to the same file, §Original task → #### issue-511 goal/brief: https://github.com/AlexeyShirshov/nextorm/issues/511 — the verbatim body stays once there (reference, not repetition).

## PLAN record

### r1

Complete item PLAN r1, verbatim and unchanged. Immutable source file: `.pdca/issue-511/rv1/item-plan.md`.

## Approval record

`not applicable: autonomous mode` — for routine gates.

Scoped compatibility authorization (user, 2026-12-14), recorded verbatim:

> "explicit consent was given (2026-12-14) to change exactly the two baseline expectations in `NativeQueryableSelectTests.cs` and `NativeQueryableCountTests.cs` — construction-refusal `non-indexed` → typed execution/preparation refusal `ordered source` for unordered indexed `Queryable.Select`/`Where` — with all unrelated checks preserved."

Scope: exactly those two files and their indexed-shape construction-refusal expectations; all unrelated checks preserved. The files already carried the consented edits at dispatch; no further edits were made under this authorization.

## DO result

`implementation complete, awaiting CHECK` — candidate uncommitted in `/home/alex/sources/nextorm-worktrees/milestone-1.1.7/group-3` on `collection/milestone-1.1.7/task-3-1` at base `72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1`. Candidate identity: combined diff sha256 `2a75a6d012b0b2590a318a1feb8208611836939d6bc4239489282937e9a96202` (`.pdca/issue-511/rv1/attempts/1/candidate-attempt1.diff`; tracked diff sha256 `0a86579fe7e595929166f27db923f818780631f3ff78ee09825f9b8594d35327`, untracked reconstruction sha256 `5d9dbf71cd6a4339992c8000764e17880ba315a97d9e19a01840a53279cc2008`; identity file `00-candidate-identity-attempt1.txt`). 5 tracked files changed (+119/−4) and 10 new files; no scratch probes remain.
Delivered: 1-based positional numbering as an engine capability — `IndexedRow<T>`, `EntityBuilder<TEntity>.Index()/SelectIndexed()/WhereIndexed()`, `QueryCommand<TResult>.Index()/SelectIndexed()/WhereIndexed()`; `ExclusiveRowSource` numbering component rendering `row_number() over (order by ...)` at the operator's place in the logical sequence (paging applied before numbering numbers the page; paging after keeps positions; empty source → no rows; first row = 1; unordered source → typed `NotSupportedException` with reason); typed refusals for unsupported shapes and the in-memory provider; native LINQ mapping of indexed `Queryable.Select`/`Queryable.Where`/`Queryable.Index()` with deliberate 0-based CLR indexes (`enginePosition - 1`). EN/RU guide docs updated (`docs/guide/11-window-functions.md`, `docs/ru/guide/11-window-functions.md`); no spec links.
Receipts (all under `.pdca/issue-511/rv1/attempts/1/`): core+provider build green (`02-build-core-impl.log`, `06-build-core-provider.log`, 0 warnings/0 errors); SQL generation `RowNumberingSqlGenerationTests` 6/6 exit 0 (`15-sqlgen-permanent-green.log`, re-run post-normalization `21-sqlgen-final-post-normalization.log` 6/6 exit 0); live SQLite `RowNumberingLiveTests` 13/13 exit 0 (`16-live-sqlite-permanent-green.log`, post-normalization `24-live-sqlite-final-post-normalization.log` 13/13 exit 0); existing SQLite SQL-generation smoke `SqlGenerationTests` 269/269 exit 0 (`22-sqlite-sqlgen-smoke.log`); core conventions `AssertionStyleTests` 2/2 exit 0 (`19a-core-assertion-style.log`) and `IntegrationSuiteScopingTests` 2/2 exit 0 (`19b-core-integration-scoping.log`); PostgreSQL live attempted against existing `wslc` `postgres:18` `127.0.0.1:5440` — 13/13 blocked before any numbering SQL by fixture seed `Npgsql.PostgresException 0A000: extension "vector" is not available` (`18-live-postgres-permanent.log`), no container created/restarted; PostgreSQL live numbering remains unverified. Development red iterations preserved separately (`01`, `03`, `04`, `07`, `10`, `14` logs; scratch probes removed). Counters remain `N=1 r=1 n=1`; outcome `pending`, not `done`.
DO handoff: `.pdca/issue-511/rv1/do-handoff-r1-n1.md` (complete base `check.md`, selected `pdca-dotnet`/`nextorm-pdca` overlay sections verbatim, candidate brief with per-criterion evidence pointers; read back head/tail and end marker verified).

### Re-gather 1 addendum (CHECK → DO, evidence-only; counters unchanged N=1 r=1 n=1)

Candidate updated from `2a75a6d012b0b2590a318a1feb8208611836939d6bc4239489282937e9a96202` to **`b881150686014fbcc16bc2c4fc990d5524471d2eb8f0db8f82bc60ade8ad5211`** (probe-free tree; `.pdca/issue-511/rv1/attempts/1/candidate-attempt1-regather1.diff`; identity `00-candidate-identity-attempt1-regather1.txt`; tracked diff sha256 `982fd8204182784d73d0448548ee6f896b16bead7d5bdba41b602b4fab1d06a9`; untracked reconstruction `4680bb0d70d7d44755ec25061ea37b1fb413bdc94e9e56e7c0e0251189985498`).
- **A511-pg-own-schema:** temporary `RowNumberingPostgresOwnSchemaProbe` over a unique own schema/table in the existing `wslc` `postgres:18` instance (direct Npgsql seed, `SearchPath`, no EnsureSeeded/vector); **8/8 passed, exit 0** (`33-pg-own-schema-final.log`): OrderBy→Index 1..10; page before numbering 1,2,3; page after numbering 3,4,5; ordered union 1..4 incl. ids 1,2,9,10; indexed Where/Select; empty; single row. Representative server SQL saved (`pg-probe-*.txt`). No container created/restarted.
- **A511-local-oracles:** temporary SQLite probes (`26-sqlite-oracle-probe-green.log`, `29`/`30-render-or-refuse-probe-green.log`). Two genuine product defects found and fixed in this attempt: (1) paging after numbering renumbered the page `{1,2,3}` instead of retaining `{3,4,5}` — component now captures pre-numbering paging and leaves command paging outside (`25` red → `26` green); (2) the provider wrapped the engine's typed refusal in `TargetInvocationException` — `InvokeTranslation` now unwraps it (`28` red → `30` green). Item-only projections carry no rank; unordered refusal message contains `ordered source`; unsupported shapes (DISTINCT, GROUP BY, unmapped projected source) refuse typed before SQL, and no SQL is emitted.
- **A511-preservation:** existing controls green on the candidate: `NativeQueryableSelectTests` 5/5 (`35`), `NativeQueryableCompositionTests` 3/3 (`36`), `NativeQueryableCountTests.UnsupportedShapes…` 1/1 (`37`), `SqliteIntegrationTests.QueryComponents_Paging_ShouldBeRejected` 1/1 (`38`), `ExternalSelectWhereSqlGenerationTests` 5/5 (`39`), `ExtremeRowExSqlGenerationTests` 6/6 (`40`). Anchor-relative scoped observation `41-preservation-observation.txt`: only the two indexed-refusal assertions in `NativeQueryableCountTests.cs`/`NativeQueryableSelectTests.cs` changed (obsolete `non-indexed` refusal replaced by the issue-required `ordered source` refusal for unordered indexed shapes); no removed public declarations; public API diff is the 10 new entries only.
- **Final frozen re-runs (probe-free candidate):** builds core `43` / sqlite tests `44` / integration tests `45` green, 0 warnings/0 errors; `RowNumberingSqlGenerationTests` 10/10 exit 0 (`46`); `RowNumberingLiveTests` 16/16 exit 0 (`47`); existing SQLite `SqlGenerationTests` 269/269 exit 0 (`48`); core conventions 2/2+2/2 exit 0 (`49a`/`49b`). Probe sources saved under `.pdca/issue-511/rv1/attempts/1/probe-*.cs` and removed from the candidate tree.
- Open: `A511-doc-parity` is gathered separately by the driver; no recheck handoff packaged yet. Counters remain `N=1 r=1 n=1/3`; outcome `pending`, not `done`; no commit. The earlier DO handoff remains at `do-handoff-r1-n1.md` and is superseded by this addendum for the re-gather candidate.

### Re-gather 2 docs close-out (same attempt; counters unchanged N=1 r=1 n=1)

- EN `docs/guide/11-window-functions.md` and RU `docs/ru/guide/11-window-functions.md` updated in parity: the paging example now states concrete expected positions for both sides of numbering (`Page(3, 2).SelectIndexed(...)` → ids 3,4,5 positions 1,2,3; `Index().Page(3, 2)` → ids 3,4,5 positions 3,4,5), and the set-operation boundary is stated precisely: an ordered whole-element set-operation result before numbering is numbered as a whole (tested `left.Union(right).OrderBy(...).Index()`), while a command shape still carrying a set operation at the numbering boundary and other unsupported compositions refuse typed `NotSupportedException` with a reason; no arbitrary set-operation support is claimed.
- Consistency test added: `BuilderSelectIndexed_PagingOnEitherSideOfNumbering` in `RowNumberingLiveSuiteBase`; live SQLite suite now 17/17 exit 0 (`50-live-sqlite-final-docs.log`).
- Public-doc spec-link check: `git grep -n 'docs/specs' -- 'docs/guide/**' 'docs/ru/**' 'readme.md' 'README.md'` → **0 hits** (git grep exit 1); `docs/superpowers/**` and `docs/specs/**` excluded from this scoped check.
- Candidate updated docs-only from `b881150686014fbcc16bc2c4fc990d5524471d2eb8f0db8f82bc60ade8ad5211` to **`dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0`** (product code unchanged; docs + one permanent test); diff `.pdca/issue-511/rv1/attempts/1/candidate-attempt1-regather2.diff`; identity `00-candidate-identity-attempt1-regather2.txt`; tracked sha256 `578e751b…ab89d30`, untracked reconstruction `c9b92eb3…eff61a2`.
- Recheck handoff packaged at `.pdca/issue-511/rv1/check-handoff-r1-n1-recheck1.md`. Counters remain `N=1 r=1 n=1/3`; outcome pending, not done; no commit.

### Re-gather 3 evidence close-out (same attempt; counters unchanged N=1 r=1 n=1)

- **Set-operation-at-numbering-boundary refusal (I511-3/I511-7).** Extraction: `46-sqlgen-final.log` is the aggregate 10/10 receipt and `RowNumberingSqlGenerationTests` has no set-operation-at-boundary case, so a temporary probe was added and run. `NextORM.Sqlite.Tests.RowNumberingRenderOrRefuseProbe.SetOperationAtNumberingBoundary_RefusesBeforeSql` used an ordered command that still carries the set operation at the numbering boundary (`left.Union(right)` command with sorting, internal `RowNumberComponent` attached), and asserted typed `NotSupportedException`, the set-operation-specific reason, and no rendered SQL. Result: **1/1 passed, exit 0** (`51-setop-boundary-probe.log`, `52-setop-boundary-probe-reason.log`); exact reason `Positional numbering cannot be combined with a set operation on the numbering command itself.`; `sql_rendered=False`. Probe source saved as `probe-setop-boundary.cs` sha256 `5ae4623fcd90ada0b3def8873c6d710fd12119d58f8ca8912c70ab763442ecb0`, removed from the tree; candidate identity re-verified unchanged.
- **C-4 public-link coverage.** `docs/docfx.json` publishes the hand-written content under `docs/` via `**/*.md`, `**/*.yml` (lines 37–40), excluding `obj/**`, `bin/**`, `_site/**`, `_template.md`, `README.md`, `specs/**`, `superpowers/**`, `docfx.json` (lines 41–50); generated API is metadata `dest: api` (line 25) and build `dest: _site` (line 67). Published roots scanned: `docs/advanced/`, `docs/comparisons/`, `docs/connecting-providers/`, `docs/engine/`, `docs/getting-started/`, `docs/guide/`, `docs/index.md`, `docs/infrastructure/`, `docs/relationships/`, `docs/ru/`, `docs/scalar-functions/`, `docs/string-format-invariant-provider.md`, `docs/toc.yml`, plus root `readme.md` (18,218 bytes). **231 files scanned; 0 hits.** Link forms checked: markdown inline links, reference definitions, HTML `href`/`src`, literal `docs/specs`, relative targets resolved per file directory (`specs/...`, `../specs/...`, `/docs/specs/...`, `../../docs/specs/...`), and GitHub blob URLs containing `/docs/specs/`. Report: `53-docs-public-link-coverage.md`. Existing zero-literal receipt retained: `git grep -n 'docs/specs' -- 'docs/guide/**' 'docs/ru/**' 'readme.md' 'README.md'` → 0 hits (exit 1).
- Candidate identity unchanged by the temporary probe: **`dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0`** (diff `.pdca/issue-511/rv1/attempts/1/candidate-attempt1-regather2.diff`); tree probe-free. Counters remain `N=1 r=1 n=1/3`; outcome pending, awaiting recheck2; no commit.
- **Scoped consent resolved:** the user authorized the two baseline expectation changes exactly as recorded verbatim in §Approval record (2026-12-14); the two files already carry precisely those consented edits and no unrelated checks were changed.

## CHECK record

CHECK recheck2 report persisted verbatim at `.pdca/issue-511/rv1/attempts/1/check-recheck2.md` (sha256 `6621b576addd0307c73a25fd5c2295d0811cd2299dca391ea68ff40c2fd1f4b4`). Verdict: **accepted — PASS for #511 only** → CHECK → ACT. All mandatory item criteria are `met` (I511-1…I511-8, C-1 #511 slice, C-2…C-6); no mandatory proof gap remains; no further run or corrective DO requested. Implementation complete on the uncommitted probe-free candidate `dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0`. This verdict does not record a commit, close #511, or accept the collection. Counters remain `N=1 r=1 n=1/3`.
Prior CHECK r1 report (superseded): `.pdca/issue-511/rv1/attempts/1/check-r1-n1.md`, sha256 `10d566266670b5273017e741b18e8fb36f53642043fd16141eb116ef7de3262b` (`not accepted`; evidence-only re-gather, completed).

## ACT record

`completed; outcome: done` — CHECK accepted PASS #511 only (recheck2 report `.pdca/issue-511/rv1/attempts/1/check-recheck2.md`, sha256 `6621b576addd0307c73a25fd5c2295d0811cd2299dca391ea68ff40c2fd1f4b4`); mandatory retrospective persisted verbatim in §Lessons learned with completion signal; authorized product auto-commit on `collection/milestone-1.1.7/task-3-1`: `0b77f0a87344e94622f617305f3bbc599a51ea7b` (17 files, +1381/−10) containing the frozen candidate `dcb7fd23…`; process-defect spec commit on `collection/milestone-1.1.7-integration`: `035690986d8853208fc3659916fa24322c002957` (`docs/specs/design/D511-pdca-process-defects.md`); GitHub #511 closure read back `CLOSED` / `COMPLETED` / `2026-12-14T02:23:56Z`. No push, no merge to main, no product edit beyond the frozen candidate, no new attempt; counters `N=1 r=1 n=1/3`. G3 slot released; collection merge-at-barrier remains pending and was not performed.

## Lessons learned

## ACT retrospective — #511 / G3

The existing PASS for `dcb7fd23…` stands for **#511 only**. The retrospective is complete; **ACT is still open**. The item record shows no commit or issue closure yet, and the collection remains pending.

### Lessons

1. **Verification — test both sides of a semantic boundary early.** The initial green suites missed two product defects: paging after numbering returned `1,2,3` instead of `3,4,5` (`25` → `26`), and reflection hid the typed provider refusal (`28` → `30`). Ordered union *before* numbering also did not prove refusal when the numbering command *itself* carried a set operation (`51`/`52`). Next time, DO/CHECK should pair the supported and refused cases, assert the refusal reason and absence of SQL, and use those same cases to review both language guides. For public-link proof, derive the scan from the published roots rather than a guide-only literal search (`53`: 231 files, zero hits).
2. **Infrastructure — distinguish fixture readiness from live behavior.** PostgreSQL log `18` stopped at `EnsureSeeded` (`0A000`, missing `vector`) before any numbering SQL. The locked own-schema probe on the existing server supplied qualifying live evidence (`33`, 8/8; case table and SQL in `42:13–28`) without a restart or waiver. For scalar-only cases, check fixture prerequisites early and use an isolated live path when the shared seed is unrelated. The vector-backed suite remains blocked; other servers were not live-verified for #511.
3. **Recovery and authorization — persist the handoff, the decision, and the exact next step.** The brief records two step-limit interruptions; bookkeeping was in place before the second stopped. The two baseline assertion changes were ultimately covered by explicit, narrow user consent, with preservation evidence in `35`–`41` and the item Approval record. Next time, checkpoint before extended reconnaissance and surface baseline-test authorization as soon as the need is known. An uncommitted edit is not proof of consent; autonomous mode is not blanket permission.

### Process findings and follow-up

| Key | Severity | Finding |
|---|---|---|
| `P511-CHECK-RAW` | Moderate | The raw recheck1 report is absent from the durable evidence; the later handoff summarizes its outcome but cannot substitute for the matrix and findings (`check-handoff-r1-n1-recheck2.md:595–598`). Persist each raw CHECK return before dispatching follow-up. Preserve the original if available; do not reconstruct it. |
| `P511-EVIDENCE-SCOPE` | Moderate | The first handoff did not distinguish several missing semantic assertions from covered cases; later, a guide-only literal scan did not cover all published docs. This caused additional gathers, not a defect in PLAN criteria. Use case-specific receipts and state the actual scan scope (`check-r1-n1.md:14–24`, `51`–`53`). |
| `P511-DIFF-PACKAGING` | Low | The status and handoffs record staged candidate diffs under `.pdca/**` despite the inline prohibition on copying product diffs there (`issue-511-1.md:39,46,58`; retrospective handoff `:51–57,339–341`). Future handoffs should use an in-place identity receipt with logs and targeted observations. No cleanup is requested here. |

Record these process defects in one internal design spec and link the keys from Defect history; do not change skills mid-cycle. Separately, the collection owner should reconcile the already-flagged entry-snapshot/worktree policy discrepancies at a collection planning boundary (`item-plan.md:56–63`). The WIP reports and raw recheck1 were not available in the durable inputs, so interruption mechanics and the exact intermediate CHECK rationale remain uncertain. The record labels the first re-gather evidence-only but also records two corrective product changes; future records should distinguish those activities. This does not establish counter drift or justify changing `N=1, r=1, n=1/3`.

**Completion signal: retrospective complete.** Recommend normal **successful item finalization**, not `incomplete`/STOP. The executor must first persist this report verbatim under `## Lessons learned`. The separate final ACT assignment can then record the authorized auto-commit of the accepted slice on the dedicated task branch and complete and record the governed #511 closure before marking the item `done` and releasing G3. No new CHECK, DO, push, merge, or collection acceptance is implied.

**Completion signal (executor):** retrospective report persisted verbatim; retrospective complete. ACT remains open pending separate final ACT (authorized #511 autocommit and governed issue closure); item not done yet.

## Revision history

`none` — r1 is the initial item PLAN revision; no replan has occurred.

## Defect history

- `P511-CHECK-RAW` | r1/n1 | fixes 0 | confirmed, moderate; raw recheck1 CHECK report absent from durable evidence, later handoff only summarizes it; `check-handoff-r1-n1-recheck2.md:595–598` | no recurrence/escalation recorded; [D511](../../docs/specs/design/D511-pdca-process-defects.md)
- `P511-EVIDENCE-SCOPE` | r1/n1 | fixes 0 | confirmed, moderate; coverage summarized instead of case-specific receipts and a guide-only spec-link scan missed published roots; caused additional gathers, not a criteria defect; `check-r1-n1.md:14–24`, `51`–`53`; `53-docs-public-link-coverage.md` | no recurrence/escalation recorded; [D511](../../docs/specs/design/D511-pdca-process-defects.md)
- `P511-DIFF-PACKAGING` | r1/n1 | fixes 0 | confirmed, low; staged candidate diffs stored under `.pdca/**` despite the inline prohibition; `issue-511-1.md:39,46,58`; retrospective handoff `:51–57,339–341` | no cleanup requested; [D511](../../docs/specs/design/D511-pdca-process-defects.md)

## Changed files

- `.pdca/status/issue-511-1.md` → created (item cycle status skeleton; PLAN r1 recorded by exact reference)
- `.pdca/issue-511/rv1/item-plan.md` → created (complete item PLAN r1 verbatim, unchanged)
- `.pdca/status/issue-511-1.md` → modified (DO started attempt n=1; evidence root `.pdca/issue-511/rv1/attempts/1/`)
- `src/nextorm.core/Query/Indexing/IndexedRow.cs` → added (public `IndexedRow<T>` carrier)
- `src/nextorm.core/Query/Indexing/RowNumberComponent.cs` → added (`ExclusiveRowSource` numbering component, window rendering, paging placement, typed refusals)
- `src/nextorm.core/Query/Indexing/IExclusiveRowSourceSupportsPaging.cs` → added (paging-preserving marker)
- `src/nextorm.core/Query/ExclusiveRowSourceCompatibility.cs` → modified (paging allowed only for a paging-preserving reshape component)
- `src/nextorm.core/Builders/Entity/EntityBuilder.Indexing.cs` → added (`Index`, `SelectIndexed`, `WhereIndexed`)
- `src/nextorm.core/Query/Commands/QueryCommand.Indexing.cs` → added (command-level `Index`, `SelectIndexed`, `WhereIndexed`)
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Indexing.cs` → added (indexed `Select`/`Where`/`Index()` mapping, 0-based CLR mapping, tuple binding, `IndexQuery<T>`)
- `src/nextorm.core/Query/Linq/NextormQueryProvider.cs` → modified (indexed operator definitions/dispatch and Index creation paths)
- `src/nextorm.core/PublicAPI.Unshipped.txt` → modified (10 public API entries)
- `tests/nextorm.sqlite.tests/SqlGeneration/Indexing/RowNumberingSqlGenerationTests.cs` → added (6 SQL-generation facts)
- `tests/nextorm.integration.tests/Support/Indexing/RowNumberingLiveSuiteBase.cs` → added (13 live facts, SQLite/PostgreSQL shared base)
- `tests/nextorm.integration.tests/Sqlite/RowNumberingLiveTests.cs` and `tests/nextorm.integration.tests/Postgres/RowNumberingPostgresLiveTests.cs` → added (provider harnesses)
- `docs/guide/11-window-functions.md` and `docs/ru/guide/11-window-functions.md` → modified (EN/RU positional-numbering docs)
- `.pdca/issue-511/rv1/attempts/1/` → evidence (identity, diff, run logs; see DO result)
- `.pdca/issue-511/rv1/do-handoff-r1-n1.md` → created (complete CHECK contract + selected overlay sections + candidate brief; read back)
- `.pdca/issue-511/rv1/check-handoff-r1-n1-recheck1.md` → created (recheck1 handoff; superseded by recheck2)
- `.pdca/issue-511/rv1/check-handoff-r1-n1-recheck2.md` → created (complete `check.md` + selected coder/dotnet overlay sections + candidate brief; scoped consent, re-gather 1/2/3 evidence, candidate history; read back)
- `.pdca/issue-511/rv1/attempts/1/check-recheck2.md` → created (recheck2 PASS report verbatim, sha256 `6621b576addd0307c73a25fd5c2295d0811cd2299dca391ea68ff40c2fd1f4b4`)
- `.pdca/issue-511/rv1/check-handoff-r1-n1-retrospective.md` → created (ACT retrospective handoff: complete `check.md` + complete `act.md` §Retrospective contract + cycle brief; read back)
- `docs/specs/design/D511-pdca-process-defects.md` → created (internal process-defect spec: P511-CHECK-RAW, P511-EVIDENCE-SCOPE, P511-DIFF-PACKAGING; collection worktree)

## Git state

- status path: `.pdca/status/issue-511-1.md` — created and modified this cycle · untracked (durable on disk, not committed)
- worktree `/home/alex/sources/nextorm-worktrees/milestone-1.1.7/group-3` on task branch `collection/milestone-1.1.7/task-3-1` at base `72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1`; group ref `collection/milestone-1.1.7/group-3` also at base
- product commit `0b77f0a87344e94622f617305f3bbc599a51ea7b` (17 files, +1381/−10) on the task branch; group-3 worktree clean after commit; no push, no merge
- process-defect spec commit `035690986d8853208fc3659916fa24322c002957` on `collection/milestone-1.1.7-integration`; collection worktree has only untracked `.pdca/**` status/evidence plus pre-existing untracked files
- status file `.pdca/status/issue-511-1.md` remains untracked/local; item evidence under `.pdca/issue-511/rv1/` is local and not committed; no push and no merge to main

## Progress log

2026-12-13T09:21:15Z | PLAN | r=1 | n=0 | PLAN persisted; awaiting collection ALL-barrier (no DO) | .pdca/issue-511/rv1/item-plan.md
2026-12-13T19:38:03Z | DO | r=1 | n=1 | DO started (implementation in progress); G3 allocated from base 72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1; evidence root `.pdca/issue-511/rv1/attempts/1/`; outcome pending, no commit | .pdca/issue-511/rv1/attempts/1/
2026-12-13T20:38:57Z | DO | r=1 | n=1 | DO candidate completed and frozen uncommitted; implementation complete awaiting CHECK; candidate diff sha256 2a75a6d012b0b2590a318a1feb8208611836939d6bc4239489282937e9a96202; sqlgen 6/6, live SQLite 13/13, existing SQLite sqlgen smoke 269/269, core conventions 2/2+2/2 all exit 0; PostgreSQL live blocked at fixture seed (extension "vector" unavailable), unverified; outcome pending | .pdca/issue-511/rv1/attempts/1/candidate-attempt1.diff; .pdca/issue-511/rv1/attempts/1/00-candidate-identity-attempt1.txt
2026-12-13T21:37:41Z | CHECK | r=1 | n=1 | CHECK report persisted verbatim sha256 10d566266670b5273017e741b18e8fb36f53642043fd16141eb116ef7de3262b; verdict `not accepted` -> CHECK→DO evidence-only re-gather (A511-pg-own-schema, A511-local-oracles, A511-preservation); implementation delivered, no product defect confirmed; counters unchanged N=1 r=1 n=1/3 | .pdca/issue-511/rv1/attempts/1/check-r1-n1.md
2026-12-13T21:37:41Z | DO | r=1 | n=1 | evidence re-gather complete, counters unchanged N=1 r=1 n=1: PG own-schema 8/8 exit 0; SQLite oracles green after two in-attempt corrective fixes (page-after-numbering retention; typed-refusal unwrap); preservation controls green; candidate updated 2a75a6d0… -> b881150686014fbcc16bc2c4fc990d5524471d2eb8f0db8f82bc60ade8ad5211 (probe-free); no commit | .pdca/issue-511/rv1/attempts/1/00-candidate-identity-attempt1-regather1.txt; .pdca/issue-511/rv1/attempts/1/42-probe-results-summary.md
2026-12-13T21:44:15Z | DO | r=1 | n=1 | docs close-out complete (same attempt): EN/RU paging examples now state concrete positions on both sides of numbering; set-operation boundary stated as tested ordered-union-before-numbering with typed refusal outside it; public-doc spec-link scan 0 hits; live SQLite 17/17 exit 0; candidate docs-only updated b8811506… -> dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0; counters unchanged N=1 r=1 n=1, awaiting recheck2 | .pdca/issue-511/rv1/attempts/1/00-candidate-identity-attempt1-regather2.txt
2026-12-13T21:44:15Z | DO | r=1 | n=1 | final evidence close-out: set-operation-at-numbering-boundary probe 1/1 exit 0 with typed NotSupportedException and no SQL (`51`/`52`); public-doc link coverage from docs/docfx.json 231 files scanned, 0 hits (`53`); candidate unchanged dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0; counters unchanged N=1 r=1 n=1, awaiting recheck2 | .pdca/issue-511/rv1/attempts/1/53-docs-public-link-coverage.md; .pdca/issue-511/rv1/attempts/1/52-setop-boundary-probe-reason.log
2026-12-14T02:17:03Z | DO | r=1 | n=1 | scoped user consent recorded verbatim in §Approval record for the two baseline expectations (NativeQueryableSelectTests/NativeQueryableCountTests: non-indexed construction refusal -> ordered-source execution/preparation refusal; all unrelated checks preserved); recheck2 handoff packaged sha256 5db5278397e1eef7edf101d5a84aad298bebb4e7f7d97dd78a734ce5ab1217bb; candidate unchanged dcb7fd23c1d9b49a3e0bc23654ee81d69ab5676a4006f464b77b046e838395c0; counters unchanged N=1 r=1 n=1/3, awaiting recheck2 | .pdca/issue-511/rv1/check-handoff-r1-n1-recheck2.md
2026-12-14T02:19:37Z | CHECK → ACT | r=1 | n=1 | recheck2 accepted PASS #511 only; report persisted sha256 6621b576addd0307c73a25fd5c2295d0811cd2299dca391ea68ff40c2fd1f4b4; phase ACT in-progress (retrospective pending, commit/closure pending separate final ACT); retrospective handoff packaged sha256 7eb793e45a96299c5ea99949aa05075b1c43d87a94561a7a9099ad409d4d6281; counters unchanged N=1 r=1 n=1/3; no commit/closure | .pdca/issue-511/rv1/attempts/1/check-recheck2.md; .pdca/issue-511/rv1/check-handoff-r1-n1-retrospective.md
2026-12-14T02:24:11Z | ACT | r=1 | n=1 | authorized product auto-commit on collection/milestone-1.1.7/task-3-1: 0b77f0a87344e94622f617305f3bbc599a51ea7b (17 files, +1381/−10), group-3 clean; no push/merge | git show --stat 0b77f0a8
2026-12-14T02:24:11Z | ACT | r=1 | n=1 | process-defect spec commit on collection/milestone-1.1.7-integration: 035690986d8853208fc3659916fa24322c002957 (docs/specs/design/D511-pdca-process-defects.md) | git show --stat 03569098
2026-12-14T02:24:11Z | ACT | r=1 | n=1 | GitHub #511 closed; read-back CLOSED/COMPLETED/2026-12-14T02:23:56Z; retrospective complete; item done; counters N=1 r=1 n=1/3; no push/merge/collection acceptance | gh issue view 511 --json state,stateReason,closedAt
