# Cycle status: issue-510 / cycle 1

## Current state

- task: `issue-510` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=3`
- scope: `issue-510 (#510) as a cycle item of collection milestone-1.1.7` · status path: `.pdca/status/issue-510-1.md`
- goal: `Engine keyed set operations UnionBy/IntersectBy/ExceptBy as engine operations with NextormQueryProvider mapping, under the issue #510 conditions` — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `done`
- source: `collection milestone-1.1.7 item issue-510 dispatched through the primary session` · context refs: `.pdca/status/collection-milestone-1.1.7.md §Original task (issue-510 goal/brief); .pdca/milestone-1.1.7/rv1/entry-plan.md`
- compatibility: `backward-compatible` · baseline: `tests at 1.1.7@72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1` · authorization: `none`
- criteria: `C-1…C-6 and IC-510-1…IC-510-5` — exact text in §PLAN record `r1` (source: `.pdca/issue-510/rv1/item-plan.md`), not retyped here
- disposition: `done` — recheck6 accepted for #510 only; mandatory retrospective recorded; product/spec commits and issue closure evidenced in §ACT record
- next step: `none for item issue-510; G2 slot released; integration merge-at-barrier remains pending and was not performed`

## Original task

pdca по открытым тикетам 1.1.7 автономно автокомит в отдельном ворктри

Collection original task verbatim above, stored in `.pdca/status/collection-milestone-1.1.7.md` §Original task. Item goal/brief verbatim by exact reference to the same file, §Original task → #### issue-510 goal/brief: https://github.com/AlexeyShirshov/nextorm/issues/510 — the verbatim body stays once there (reference, not repetition).

## PLAN record

### r1

Complete item PLAN r1, verbatim and unchanged. Immutable source file: `.pdca/issue-510/rv1/item-plan.md`.

## Approval record

`not applicable: autonomous mode`

## DO result

`candidate implemented, uncommitted` — attempt n=1 (N=1, r=1), group-2 worktree
`/home/alex/sources/nextorm-worktrees/milestone-1.1.7/group-2`, branch
`collection/milestone-1.1.7/task-2-1`, base HEAD `72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1`.

**Recovery note (recovered-after-transport-failure):** fresh pdca-executor session for the same
assignment identity; previous session failed twice before any report with a session-specific
`tool_choice` transport error (no attempt consumed, counters unchanged). Premise re-verified:
item status above (N=1 r=1 n=1, phase DO); group-2 HEAD/branch exactly as above. Partial edits
from the failed dispatches WERE present (16 tracked files modified + 8 untracked test files,
1037 insertions) and were inventoried and continued coherently, not discarded — see Changed
files. This session added the EN/RU docs section, fixed two live-found defects (see Verification),
and re-verified everything below.

**Implemented (IC-510-1…5):** engine keyed set operations on `QueryCommand<TResult>`
(`UnionBy`/`IntersectBy`/`ExceptBy` with key selectors stored on the set-operation node,
prepared key columns, plan-hash/equality participation), `EntityBuilder<T>` overloads, SQL
ranked-envelope rendering in `SqlBuilder` for all dialects (row_number partition-by-key for
`UnionBy` with left-side-wins payload retention; NULL-safe EXISTS/NOT EXISTS envelopes for
`IntersectBy`/`ExceptBy`), in-memory evaluation with the same pinned rules, and
`NextormQueryProvider` mapping of `Queryable.UnionBy/IntersectBy/ExceptBy` onto the engine
operations. Pinned rules (code + XML docs + tests): duplicate keys collapse to the first
occurrence (left side first for `UnionBy`); two NULL keys form/match one key; presentation
order is unspecified unless `OrderBy`/paging is applied after the keyed operation; a keyed
operation must be the last set operation in its chain (wrap via `From(...)` before chaining
further) and operands must project named columns — unrenderable shapes throw typed
`NotSupportedException` with a reason, never whole-element fallback. Comparer overloads throw
`NotSupportedException` with a reason in the LINQ provider. Composition with `Where`/`OrderBy`/
`Select` and with whole-element operations (keyed after whole-element; further set operation
after keyed refused with reason) is covered by tests.

**Verification (developer, all via `python3 tools/dotnet-capped.py`, logs under
`.pdca/issue-510/rv1/attempts/1/`):**
- build core (final): exit 0, 0 warnings/0 errors — `build-core-final.log`
- core tests keyed + AssertionStyle + IntegrationSuiteScoping: exit 0, 19/19 — `test-core-keyed2.log`
- core whole-element set-operation regression: exit 0, 21/21 — `test-core-setoperation-regression2.log`
- SQLite SQL generation keyed: exit 0, 10/10 — `test-sqlite-keyed-afterfix.log`;
  SQLite set-operation regression: exit 0, 21/21 — `test-sqlite-setoperation-regression2.log`
- per-dialect SQL generation keyed (postgres/sqlserver/mysql/mariadb/clickhouse): exit 0, 3/3 each — `test-<p>-keyed2.log`
- live SQLite integration (in-process; NativeQueryable keyed + SqliteIntegrationTests Common keyed):
  exit 0, 11/11 — `test-integration-sqlite-keyed2.log` (first live run found 2 defects, fixed:
  scalar identity ORDER BY in `BuildKeyedOrderBy`, and envelope alias registration desync in
  `RegisterKeyedAlias`; kept in `test-integration-sqlite-keyed.log` as failed-run evidence)
- integration build: exit 0, 0/0 — `build-integration2.log`

**Live gaps (unverified, not green):** server-provider live execution (PostgreSQL, SQL Server,
MySQL, MariaDB, ClickHouse) was NOT run: `wslc.exe ps` shows no running containers (all exited;
see `wslc-ps.log`) and the integration skill forbids restarting/reconfiguring them, so CommonTestSuite
keyed cases remain unexecuted on server dialects. Per-dialect SQL-generation tests cover rendering
on those dialects; execution semantics are live-proved only on SQLite (+ in-memory provider).

**Lock deviation recorded:** the integration run lock `/tmp/opencode/integration/run.lock` was held
by orphaned MSBuild/VBCSCompiler processes inheriting fd 9 (verified via `lsof`); a `flock -w 600`
wait timed out (exit 2). The SQLite live run was then executed serially with no other integration
test host running (verified via `ps`); SQLite tests are in-process with per-test temp databases.

**Candidate diff identity:** tracked `git diff --stat` 18 files, 1114 insertions, 3 deletions
(`diff-stat.txt`), plus 8 untracked test files (`git-status.txt`); combined patch saved as
`candidate-tracked.diff`, sha256
`33a886b47250591ac88bd8648673ce8b378bbea4dd159bc32d9a6040b94ee55c` (2245 lines). CRLF clean on all
touched files. Left UNCOMMITTED in group-2 (no commit/push/merge by DO).

**CHECK→DO re-gather (evidence-only; candidate frozen; counters unchanged N=1 r=1 n=1; no
attempt consumed):** executed the first-CHECK consolidated request A1–A8 in
`.pdca/issue-510/rv1/attempts/1/regather/`. Candidate identity verified before and after all runs
by reconstructing the DO combined patch (tracked `git diff` + 8 untracked test files):
reconstructed sha256 `33a886b47250591ac88bd8648673ce8b378bbea4dd159bc32d9a6040b94ee55c` at start
and at end, identical to the stored `candidate-tracked.diff`; no product edit was made
(`00-candidate-identity.txt`). Per-action results (evidence pointers only; no verdict here):

- **A1 PostgreSQL — BLOCKED (external):** 0 executed. wslc container `nextorm-pg18-loopback`
  exited (255), no `NEXTORM_POSTGRES_CONNECTION`, skill forbids restart/auto-Testcontainers
  switch — `A1-postgresql-blocked.md` + preflight logs (IC-510-2 pointer).
- **A2 SQL Server — BLOCKED (external):** 0 executed. `nextorm-local-sqlserver-2025-loopback`
  exited (255), same skill clauses — `A2-sqlserver-blocked.md` (IC-510-2 pointer).
- **A3 MySQL — BLOCKED (external):** 0 executed. Only MySQL container `ctxmysql-1795349518`
  exited (255), same skill clauses — `A3-mysql-blocked.md` (IC-510-2 pointer).
- **A4 MariaDB — BLOCKED (external + structural):** 0 executed. Containers exited (255) **and**
  MariaDB has no CommonTestSuite subclass, so no keyed test identity exists to run —
  `A4-mariadb-blocked.md` (IC-510-2 pointer).
- **A5 ClickHouse — BLOCKED (external + structural):** 0 executed. Container exited (255) **and**
  ClickHouse has no CommonTestSuite subclass, so no keyed test identity exists to run —
  `A5-clickhouse-blocked.md` (IC-510-2 pointer).
- **A6 refusal sweep — extraction completed:** all 29 candidate-added `NotSupportedException`
  throws enumerated and mapped; 3 guards have reason-bound passing tests (4 assertions:
  last-set-operation, UnionBy comparer ×2, native-second-operand), 26 guards marked MISSING —
  `A6-refusal-sweep.md` (IC-510-3/IC-510-4 pointers).
- **A7 detailed identity reruns — completed:** core 19/19 with TRX identities
  (`A7-core-keyed19.log`/`.trx`; selector `FullyQualifiedName~KeyedSetOperation|~AssertionStyle|~IntegrationSuiteScoping`
  reproduces the DO total, the 19th identity being
  `TableGuardSweepTests.Ac5_AssertionStyle_And_Scoping_Present`); SQLite SQL-gen keyed 10/10
  (`A7-sqlite-keyed.log`/`.trx`); live SQLite integration 11/11 under flock, identities = 5
  NativeQueryable keyed + 6 CommonTestSuite keyed on `SqliteIntegrationTests`
  (`A7-integration-sqlite-keyed.log`/`.trx`, build `A7-integration-build.log`,
  flock note `A7-integration-flock-note.txt`) (F-510-3 pointer).
- **A8 baseline + docs — completed:** vs `72ec5e06`, the sole modified existing test file is
  `CommonTestSuite.SetOperations.cs` +80/−0 (additions only); PublicAPI additions only
  (enum appends 7/8/9, no renumbering); EN/RU `08-set-operations.md` pair consistent, no
  `docs/specs` links — `A8-baseline-docs.md` (C-2/C-4 pointers).

**CHECK→DO targeted re-gather round 2 (evidence/probes only; candidate FROZEN; counters
unchanged N=1 r=1 n=1; no attempt consumed; no product/test edit kept):** executed in
`.pdca/issue-510/rv1/attempts/1/regather2/`. Candidate identity verified at start and end by
the `00-candidate-identity.txt` reconstruction: sha256
`33a886b47250591ac88bd8648673ce8b378bbea4dd159bc32d9a6040b94ee55c` before and after (scratch
probe files created in group-2 tests, saved as `probe-*.cs` in regather2, then REMOVED before
the end check — `00-candidate-identity-regather2.txt`). Per-action results (evidence pointers
only; no verdict here):

- **Server A1–A5/A9/A10 — carried-blocked (round 1 spent; NOT run, preflight NOT repeated):**
  no server run, container start/reconfigure, or runtime switch in this round. Read-only
  readiness identification saved in `server-readiness.md`: A1–A3 selectors on
  `PostgresIntegrationTests`/`SqlServerIntegrationTests`/`MySqlIntegrationTests` (their
  `CommonTestSuite` files :8; the six keyed facts at `CommonTestSuite.SetOperations.cs:181,199,210,226,238,250`);
  A9-MariaDB adaptation point = standalone `MariaDbContainer`-owning class pattern
  (`MariaDbEagerPagingTests.cs:16,24,26`); A10-ClickHouse adaptation point = `ProviderTestSuite`
  + `ClickHouseTestProvider.Instance` pattern (`ClickHouseIntegrationTests.cs:19,21`,
  `ClickHouseTestProvider.cs:12,14`).
- **A6-probe — completed with two wrong-behavior demonstrations flagged:** core probes
  (`A-core-probe-run2.log`, 18 facts: 17 passed, 1 failed diagnostic) cover rows 1–3,
  26-IntersectBy/ExceptBy comparer, 28, 29; SQLite probes (`A-sqlite-probe-final.log`, 34 facts:
  33 passed, 1 failed; iteration logs preserved) cover rows 4, 6–25 and the adjacent
  `BuildSqlCommandException`. Per-row table with construction (public/command-state/
  prepared-state/internal-route) and shadowed arms (9-left per-parent intercept, 21-public
  preparer refusal, 1/17 unprepared shadowing): `A6-probe-results.md`. **F-probe-1
  (wrong behavior): row 10 left-node components bypass the refusal** — envelope renders with no
  exception (SqlBuilder.cs:43–67 rebuild intercept nulls Components before :974); row-10 right
  arm refuses correctly. Missing permanent reason-bound tests identified for every probed row
  except the pre-proven 5/26-UnionBy/27 (identification only; no fix this round).
- **A11-SQL-identities — extraction complete, no rerun needed:** each of the five server
  SQL-generation files holds exactly 3 facts (one per operator, same assertion scope);
  fully-qualified selectors and recorded 3/3 exit-0 logs in `A11-sql-identities.md`.
- **A12-compose — completed; one wrong-behavior demonstration flagged:** core execution
  (`A-core-probe-run2.log`) — Union/LINQ-Concat/UnionAll/Intersect before keyed and
  From-wrapped Union/Intersect/UnionAll after keyed all PASS with key semantics retained
  ([1,2], [1,2,6], [2], [1,2,2]); SQLite SQL-gen counterparts PASS. **F-probe-2 (wrong
  behavior): direct QueryCommand-level keyed-then-Union chain silently mis-groups in-memory**
  — actual [1, 2] vs left-associative [1, 2, 6] (SQL path refuses the same shape, A6 row 5);
  builder-level chaining wraps via From and is correct. Table: `A12-A13-results.md`.
- **A13-unkeyed-baseline — completed:** extraction found no already-run regression for an
  unkeyed whole-element operation over a derived in-memory source (`InMemoryTests.cs:945,956,964,972`
  exercise other shapes; `TypedCteTests.cs:1400` is clone/SQL only). Same fixture at anchor
  `72ec5e06` (scratch worktree, removed) and candidate: anchor retains left operand only
  (Union [1,2,3], Intersect [1,2,3] — `A13-anchor-run.log`); candidate retains both operands
  (Union [1,2,3,5,6], Intersect [2,3] PASS). Behavior change beyond keyed scope, toward correct
  semantics; no candidate breakage observed.
- **A8-docs-round2 — completed:** complete public-doc link-target check (`A8-docs-round2.log`):
  220 public files examined (219 docs/**/*.md excluding docs/specs/**, docs/superpowers/** and
  generated docs/api+docs/_site — both absent in group-2 — plus root readme.md); all five
  spec-link patterns exit 1 (0 hits) on the public layer. docs/superpowers/** (44 files,
  internal) examined separately: 33 bare `docs/specs/` mentions in internal prose/tables and
  2 relative links resolving to docs/superpowers/specs (not docs/specs) — classified internal,
  not public-doc links.

**Corrective DO attempt 2 (n=2/3; N=1 r=1 unchanged; candidate left UNCOMMITTED in group-2):**
recheck2 persisted verbatim first (`attempts/2/check-recheck2.md`); starting candidate identity
verified before any edit (reconstructed sha256 `33a886b4…55c`, byte-identical to attempt 1).
**Chosen F-probe-2 route: refuse** — under the documented last-set-operation rule the direct
chain refuses in memory with the SQL guard's reason; the `From(...)`-wrapped route stays
supported. The guides already document exactly this rule in EN and RU, so no doc change was
needed and no docs recheck was triggered. **Red first** (permanent facts added only to the
attempt-1-created core/SQLite keyed test files; baseline anchor tests untouched; all runs via
`python3 tools/dotnet-capped.py`, `timeout 600`, logs in `attempts/2/`):
core keyed (`red-core-keyed.log`, exit 2, **17/20** — red: `UnionBy_ThenDirectUnion` no
exception, both A13 facts actual `[1,2,3,5,6]`/`[2,3]` vs anchor `[1,2,3]`; green pins:
wrapped Union/Intersect/UnionAll), SQLite keyed (`red-sqlite-keyed.log`, exit 2, **13/14** —
red: `UnionBy_ComponentsOnLeft` no exception; green pins: right arm, direct-Union SQL refusal,
wrapped SQL). Shadow reconciliation (`red-shadow-diag.log`, scratch source removed after):
**9L** otherwise-valid (partition key set) refused only as `BuildSqlCommandException`
"requires a window ordering" from the per-parent lowering — never the keyed guard;
**21-public** (QueryCommand-level `OrderBy` of a non-projected member) refused exactly as
`QueryPreparationException` "*is not part of the projection*" — the preparer's reason, not
counted as a SqlBuilder-guard pass; injected prepared-state evidence is likewise not counted
as public-path proof. **Fixes (group-2 only):**
(a) F-probe-1 — `SqlBuilder.cs:55` (inside the component-rebuild intercept at :43–67): a keyed
left node with components now throws `NotSupportedException` "*Query components cannot be
combined with a keyed set operation.*" before the rebuild nulls `Components`; the right arm
guard (`SqlBuilder.cs:991`) is unchanged and pinned. 9L shadow — `SqlBuilder.cs:100`: keyed +
per-parent-paging now throws the envelope guard's "*Per-parent paging cannot be combined…*"
before the per-parent lowering, so the keyed limitation is no longer shadowed.
(b) F-probe-2 — `InMemorySetOperations.cs:33–36`: a keyed node whose right operand itself
carries a further set operation throws `NotSupportedException` "*must be the last set
operation in its chain; wrap…*" (the SQL guard's text, `SqlBuilder.cs:980`) before any
materialisation, removing the silent `a UnionBy (b Union c)` regrouping.
(c) A13/C-2 isolation — `InMemoryQueryBuilder.cs:159` + helpers at :227–241: the generic
set-operation factory over a derived source is now taken only when a keyed node appears in
the command's own union chain or the derived source's chain (`InvolvesKeyedSetOperation` /
`ContainsKeyedSetOperation`); purely unkeyed operations over a derived source keep the anchor
derived-source behaviour. No unauthorized change had to be retained, so no compatibility
STOP arises; baseline tests unchanged. **Green + regressions** (dependency-order rebuild:
`build-core.log` exit 0, 0 warnings/0 errors; test runs build their projects under
TreatWarningsAsErrors): core keyed **20/20** exit 0 (`green-core-keyed.log`; includes
direct refusal, wrapped Union/Intersect/UnionAll, both A13 anchor facts, keyed-after-`Except`); SQLite keyed **16/16** exit 0
(`green-sqlite-keyed.log`; includes Components L/R, direct-Union and pre-existing A6-row-5
`SetOperationAfterKeyed`, wrapped, 9L, 21-public preparer pin); core set-operations +
conventions **31/31** (`green-core-setoperation-conventions.log`); core `InMemoryTests`
neighbourhood **290/290** (`green-core-inmemorytests.log`); SQLite set-operations **27/27**
(`green-sqlite-setoperation.log`); SQLite per-parent-paging eager classes **71/71**
(`green-sqlite-perparentpaging.log`); SQLite QueryComponents **23/23**
(`green-sqlite-querycomponents.log`). Live SQLite integration and per-dialect SQL-gen suites
were not rerun: their shapes carry no components/per-parent/keyed-chain features, so the
guard-only fixes do not invalidate them (attempt-1 evidence stands; metadata extracted from
attempt-1 receipts, no wholesale repetition). **Server: none** — no run, no preflight repeat,
no container/runtime change; A1–A5 remain carried-blocked round 1, A9/A10 not started.
**End identity:** tracked `git diff --stat` 18 files, 1166 insertions, 3 deletions; same 8
untracked test files; combined reconstruction sha256
`2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6`
(`attempts/2/candidate-attempt2.diff`, `00-candidate-identity-attempt2.txt`); CRLF clean
(0 bare LF) on all five attempt-2 touched files; left UNCOMMITTED (no commit/push/merge).
Transport note: the first attempt-2 dispatch failed before any report
(`invalid_request_error` on tool_choice); this record was completed by the unchanged retry
dispatch, which inventoried the intact state above (recheck2 persisted once, counters n=2
recorded once, identity re-verified matching) and finished the status record without
duplication, re-runs, or discarded edits.

**Server evidence round (user-authorized start of the existing wslc containers — user verbatim
«ну может поднять контейнеры и проверить»; evidence only; candidate FROZEN; counters unchanged
N=1 r=1 n=2; no attempt consumed; no product edit kept; no verdict here):** executed in
`.pdca/issue-510/rv1/attempts/2/server-regather/`. Candidate identity verified before and after
all runs by the attempts/2 reconstruction: sha256
`2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6` at start and at end
(`00-candidate-identity-start.txt` / `00-candidate-identity-end.txt`). Containers started one at
a time by exact name, each `wslc.exe start` exit 0, then authenticated in-container probes (all 5
healthy; `01-start-*.log`, `02-container-health-summary.txt`): PostgreSQL `nextorm-pg18-loopback`
18.7, SQL Server `nextorm-local-sqlserver-2025-loopback` major 17, MySQL `ctxmysql-1795349518`
8.4.11, MariaDB `nextorm-mariadb122-loopback` 12.2.2, ClickHouse
`nextorm-local-clickhouse-25-8-loopback` 25.8.33.6 (HTTP ping 200); all left running, externally
owned; no container created/replaced, no Testcontainers/Podman switch. Builds via capped wrapper:
pristine integration exit 0 0/0 (`03-build-integration-pristine.log`, assembly sha256 `f01cd937…`) for
A1–A3 (`--no-build`, six `-method` selectors); probe build exit 0 0/0 (`07-build-integration-probe.log`,
assembly `79018e01…`; temporary probe source saved as `probe-510-server-evidence.cs`, removed from
group-2 after runs, probe tables dropped). Every run held the integration flock first try
(`wait_seconds=0.0`, `competing_integration_hosts=none` in each log header — no lock wait/timeout
this round). Per-action results (full table: `13-server-evidence-results.md`; failed assertions are
product results recorded verbatim, not fixed):

- **A2 SQL Server six — exit 1, 3/6 passed** (`04-A2-sqlserver-six.log`): IntersectBy×2 + ExceptBy
  passed; all three UnionBy facts failed `SqlException: Incorrect syntax near ')'`.
- **A3 MySQL six — exit 1, 3/6 passed** (`05-A3-mysql-six.log`): same split; UnionBy facts failed
  `MySqlException: Every derived table must have its own alias`.
- **A1 PostgreSQL six — BLOCKED at seed, 0 keyed assertions reached** (`06-A1-postgresql-six.log`,
  `02-probe-postgres.log`): all six fail in `EnsureSeeded` with `extension "vector" is not available`
  (plain `postgres:18` fixture prerequisite; harness mismatch, not a keyed-SQL result).
- **Supplements SQL Server (probe, 8 facts) — exit 1, 2/8** (`08-sup-sqlserver.log`): native
  IntersectBy/ExceptBy passed; native UnionBy, native Concat-before-keyed, whole-Union/Intersect
  before keyed, OrderBy-after and wrapped-Where-after keyed all failed with the same `')'` syntax error.
- **Supplements MySQL (probe, 8 facts) — exit 1, 2/8** (`09-sup-mysql.log`): native IntersectBy/ExceptBy
  passed; the same six UnionBy-involving supplements failed with the derived-table-alias error.
- **A9 MariaDB live (probe, own-schema, 12 facts) — exit 1, 5/12** (`10-A9-mariadb-live.log`): six-case
  IntersectBy×2/ExceptBy + native IntersectBy/ExceptBy passed; all UnionBy-involving facts failed with
  MariaDB syntax error near `') as \`t1\``/`t2`.
- **A10 ClickHouse live (probe, ProviderTestSuite, 12 facts) — exit 1, 2/12**
  (`11-A10-clickhouse-live.log`): native UnionBy/ExceptBy passed; builder-form six + wrapped/concat
  supplements failed `Code: 47 UNKNOWN_IDENTIFIER \`id\`` (envelope outer-name mismatch; rendered SQL
  in log), whole-Union-before failed `Code: 558 EXPECTED_ALL_OR_DISTINCT`, native IntersectBy executed
  but returned 0 rows (assertion failure).
- **PostgreSQL own-schema probe (12 facts, labelled separately from A1) — exit 1, 3/12**
  (`12-pg-ownschema-probe.log`): native UnionBy/IntersectBy/ExceptBy passed; all nine builder-form
  facts failed `42703: column "id" does not exist`.

**Corrective DO attempt 3 (n=3/3 LAST; N=1 r=1 unchanged; candidate left UNCOMMITTED in group-2):
recovery-session completion.** Recheck4 persistence and the n=3 start were already recorded once
by the first attempt-3 dispatch (sha256 `2de596c5…8f0`, progress log 2026-12-13T13:21:34Z) and
were verified, not duplicated. **Inventory of the two transport-failed dispatches (session-specific
`tool_choice` failures, no attempt consumed beyond the recorded n=3 start):** the prior session had
already persisted recheck4, verified the starting identity
`2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6`
(`attempts/3/00-candidate-identity-start.txt`), captured the PG SQL diagnosis
(`pg-sql-capture-before-fix.txt`), added discriminating probe facts, taken red live/sqlgen logs, and
applied most fixes — dialect `UnionBy` derived-table aliasing, ClickHouse joined spaceship envelope,
explicit `UNION DISTINCT` inside keyed branches, envelope output-name aliasing, strengthened
Common/sqlgen facts — with partial greens (SQL Server/MySQL supplements 16/16, sqlgen sets green).
**Not done when it died:** PG before-keyed cases (8 fails), ClickHouse before-keyed cases (Code 47),
a `MemberTranslator.cs` derived-scalar edit made after the last green build and never re-run live
(its integration build log `green-build-integration-probe3.log` is truncated mid-build), the final
identity, and this record. This session inventoried that state precisely, kept the verified work,
**reverted the unproven `MemberTranslator.cs` change** (file now identical to anchor; superseded by
the fix below), and finished the attempt. **Red (frozen/reused where cases unchanged; new
strengthened assertions captured on the attempt-2 candidate):** prior-session reds
`red-live-*.log`/`red-common-*.log`/`red-sqlgen-*.log` (live: SQL/My supplements 4/16, MariaDB 6/20,
ClickHouse 2/20, PG 3/20); recovery-session reds on the attempt-2-plus-prior-session candidate —
PG probe 12/20 (`green2-live-postgres.log` first run, 8 before-keyed fails), PG SQL capture
(`red2-pg-sql-capture.txt`: branch read `"id"`/`id` from a derived body exposing `"Id"`),
anchor-vs-candidate CH standalone control (`red-anchor-clickhouse-standalone-union.log`, anchor
Code 558 identical). **PG root cause (two bindings):** (1) `ForceProjectionAliases` set for keyed
branches leaked into nested derived-body renders, renaming the derived output `id`→`"Id"` while the
enclosing branch still referenced physical `id`; (2) the envelope exposed the bare property name
`"Id"` for scalar payloads while a `From(...)` consumer references the physical output `id`
(`red2-pg-sql-capture-wrapped.txt`, wrapper `select "id"` at position 8). **Fixes (group-2 only):**
(a) F-510-UnionBy-server — `SqlBuilder.cs:1108,1113` inner union-all derived table now carries its
registered alias (SQL Server/MySQL/MariaDB); permanent alias facts in each dialect's
`KeyedSetOperationSqlTests.cs`. (b) F-510-PG-builder and the before-keyed CH Code 47 —
`SqlSourceRenderer.cs:956` clears `ForceProjectionAliases` for nested derived subquery bodies
(mirroring the existing `ExactProjectionAliases` clearing at the same site), and
`SqlBuilder.cs:1367` `GetKeyedOutputName` now also honors pass-through `OutputName`, lambda bodies,
any-member and `PropertyInfo` sources so the envelope aliases `"Id" as "id"` exactly where a
derived consumer references the physical name; permanent PG facts
`UnionBy_AfterWholeExcept_ShouldReferenceDerivedPhysicalOutput`,
`UnionBy_AfterWholeUnionEntity_ShouldReferenceDerivedPhysicalOutput`,
`UnionBy_WrappedScalar_ShouldExposePhysicalOutputName` (`green2-sqlgen-postgres.log` 7/7→8/8 with
the wrapped fact). (c) F-510-CH-envelope/Union-mode — projection binding fixed by (b); explicit
`UNION DISTINCT` inside keyed branches only (`SqlBuildContext.cs:90`, `SqlBuilder.cs:514,1299`),
standalone rendering unchanged. (d) F-510-CH-IntersectBy-null — ClickHouse keyed intersect/except
render as `GLOBAL ANY LEFT JOIN` on the spaceship operator with a right-side marker
(`SqlBuilder.cs:1124,1127,1248`). **Green on the new freeze** (matching `green2` integration build
exit 0 0/0, capped wrapper, integration flock, timeout 600 for tests; the integration *build* used
a pre-recorded justified 1200s cap — `attempts/3/timeout-justification.txt` — after uncontended
525s and contended >600s builds; all five containers verified up by TCP probe, none started;
A1/vector untouched, PG proof via the own-schema probe only): PG own-schema probe class **20/20**
exit 0 (`green2-live-postgres.log`); MariaDB probe class **20/20** (`green2-live-mariadb.log`);
ClickHouse probe class **19/20** (`green2-live-clickhouse.log` — only `StandaloneWholeUnion` fails
Code 558, byte-identical on anchor per `red-anchor-clickhouse-standalone-union.log`, i.e.
pre-existing standalone behavior, not a keyed regression; composed whole-`Union`-before-keyed now
passes via explicit `UNION DISTINCT`); `SupNativeIntersectBy` passed on isolated retry 1/1 exit 0
after one transient HTTP premature-end in the class run (`green2-live-clickhouse-nativeintersect-retry.log`);
SQL Server supplements **16/16** + Common A2 fourteen methods **14/14**
(`green2-live-sqlserver-supplements.log`, `green2-common-sqlserver.log`); MySQL supplements **16/16**
+ Common A3 fourteen methods **14/14** (`green2-live-mysql-supplements.log`,
`green2-common-mysql.log`); SQLite live Common fourteen methods **14/14** + native queryable class
**5/5** (`green2-live-sqlite-common.log`, `green2-live-sqlite-native.log` — an initial combined
`-method`+`-class` invocation selected 0 and was discarded as vacuous, then rerun separately);
per-dialect SQL-generation keyed sets green (sqlite 17, sqlserver/mysql/mariadb 4 each, clickhouse
5, postgres 8 — `green2-sqlgen-*.log`); core keyed+conventions **25/25** (`green2-core-keyed.log`).
Discriminating oracles in the permanent Common facts (payload winner on equal keys, exact ordered
results, whole-Intersect/UnionAll/Union/Except-before-keyed, `ExceptBy`-after-`Intersect`,
`From(...)`-wrapped Where/OrderBy+Select) all pass live above. **Docs:** no EN/RU change — the
fixes restore the already-documented keyed behavior/applicability (valid rendering where dialects
previously rejected the SQL); no documented surface changed. **End identity:** tracked `git diff
--stat` 20 files, 1432 insertions, 4 deletions; same 8 untracked test files; combined reconstruction
sha256 `dec64f6126cf8ddeffc4612104869dc534e961c1713da528a6e78919e757ac2d`
(`attempts/3/candidate-attempt3.diff`, `00-candidate-identity-attempt3.txt`); temporary probe file
removed from group-2 after the green runs (saved copy `probe-510-attempt3.cs` byte-identical);
CRLF clean (0 bare LF) on all candidate files; left UNCOMMITTED (no commit/push/merge, no
collection-status writes, no verdict). Transport note: this recovery dispatch is the fresh session
for the same assignment identity after two identical session-specific `tool_choice` failures; a
mid-session server restart interrupted one build (resumed; the 1200s build cap above covers the
rerun, completed 00:10:11 exit 0).

**CHECK→DO re-gather round 3 (recheck5; evidence only; candidate FROZEN; counters unchanged
N=1 r=1 n=3/3; no attempt consumed; no product/test edit retained; no verdict here):** recheck5
persisted verbatim first (`attempts/3/check-recheck5.md`, sha256
`697f21691e43840d1d445dda37633173eba6d7b48462c0186a54c711e9684406`, 39 lines); starting candidate
identity verified before any probe edit (group-2 HEAD `72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1`,
branch `collection/milestone-1.1.7/task-2-1`, reconstructed sha256
`dec64f6126cf8ddeffc4612104869dc534e961c1713da528a6e78919e757ac2d`, byte-identical to stored
`candidate-attempt3.diff` — `attempts/3/regather3/00-candidate-identity-start.txt`); all five
existing wslc containers already Up at start (none started/created; `00-wslc-ps-start.txt`); A1
not rerun. **A12-UnionBy-ordered-same-side — completed, no refusal:** temporary facts named
`UnionBy_OrderedOperandKeepsFirstPayload` (PostgreSQL own-schema probe class + in-process SQLite
`ProviderTestSuite` counterpart; full source saved `attempts/3/regather3/probe-510-regather3.cs`,
sha256 `fac0ae6552205b64daeaccded34332b56ed7b01fcba392720345025c8f1badb3`, removed from group-2
after the runs) seed two same-key (`Int=1`) rows Id 2 payload "xxx" / Id 3 payload null in the
winning operand, as a bounded derived operand (`From(...OrderBy/OrderByDescending(Id).Limit(2))`)
retaining both rows, with no final result ordering applied; asserted exact winners flip
asc→Id 2/"xxx", desc→Id 3/null for left-winning AND right-only arrangements. Build of the
integration project via capped wrapper under timeout 600: exit 0, 0 warnings/0 errors
(`a12-build-integration-probe.log`). Runs via `attempts/3/run-test.py` under the integration
flock, timeout 600, one provider at a time, `--no-build -- -method <FQN>`, 1 selected per
provider: SQLite 1/1 exit 0 (`a12-live-sqlite-retry1.log`; the first attempt
`a12-live-sqlite.log` was refused at start by the capped wrapper on memory —
MemAvailable 2620244 kB < 2621440 kB minimum, 0 selected, exit 1, lock wait 261.6s — preserved
as a refused start, not a test result, then retried under a unique log), PostgreSQL own-schema
1/1 exit 0 (`a12-live-postgres.log`). No refusal outcome occurred on either provider.
**A11-SQL-identities — extraction unauthenticatable; class reruns completed:** the six
`green2-sqlgen-*.log` bodies hold only the dll path and MTP totals (17/8/4/4/4/5) — no argv,
selected native IDs or process exits — and no other attempt-3 receipt records them, so selection
cannot be authenticated from existing receipts; reran ONLY each dialect's
`KeyedSetOperationSqlTests` class on artifacts built from the frozen candidate, capped runner,
timeout 600, unique logs with argv+exit recorded and TRX native IDs
(`a11-sqlgen-<p>.log`/`.trx`): SQLite 17, PostgreSQL 8, SQL Server/MySQL/MariaDB 4 each,
ClickHouse 5 — all exit 0, reported native IDs match the candidate class facts and the green2
totals exactly; no live suite rerun (completed live results reused). End identity re-verified
sha256 `dec64f6126cf8ddeffc4612104869dc534e961c1713da528a6e78919e757ac2d`
(`00-candidate-identity-end.txt`); the attempt-3 build-log-overwrite loss
(`attempts/3/timeout-justification.txt:1–8`) stays preserved in the record and was not recreated —
unique log paths used throughout this round. Per-case table:
`attempts/3/regather3/regather3-results.md`.

## CHECK record

Verdict: **`not accepted`** → **CHECK→DO re-gather** (evidence only; no counter change;
N=1 r=1 n=1 unchanged). Complete CHECK report as returned, verbatim and unchanged:
`.pdca/issue-510/rv1/attempts/1/check-r1.md` (sha256
`b2415b19b55677c899e231f55ea25c234f91db32e83f5118f673725c32985338`). Criteria matrix, findings
F-510-1…F-510-5 and the consolidated re-gather request A1–A8 are recorded there by reference,
not transcribed. The re-gather execution under §DO result (“CHECK→DO re-gather”) consumes no
attempt or revision.

**Recheck (round 2 CHECK):** verdict **`not accepted`** → **CHECK→DO targeted evidence
re-gather** (evidence/probes only; counters unchanged N=1 r=1 n=1). Complete recheck report
as returned, verbatim and unchanged: `.pdca/issue-510/rv1/attempts/1/regather2/check-recheck-r1.md`
(sha256 `46fad91fa204552c82f5c7a94658a30e13f026a6c520d41cae04aa267b754c54`). Criteria matrix
(IC-510-1 met; IC-510-2…5, C-1, C-2, C-4 unverified; C-3/C-5/C-6 met), findings F-510-1…F-510-5,
and the consolidated actions A6-probe/A11/A12/A13/A8-docs-round2 (server actions carried-blocked)
are recorded there by reference, not transcribed. The regather2 execution under §DO result
consumes no attempt or revision; probes F-probe-1/F-probe-2 are flagged there for CHECK.

**Recheck 2 (round 3 CHECK):** verdict **`not accepted`** → **CHECK→DO, one substantive
corrective attempt** (attempt n=2/3 recorded by the executor when corrective DO starts; N=1
r=1 unchanged). Complete recheck2 report as returned, verbatim and unchanged:
`.pdca/issue-510/rv1/attempts/2/check-recheck2.md` (sha256
`914e5a657dc5c2ea9fc529ec83f03196d4cf32d750fc82e9ef26f7e4ced5fe23`, 44 lines, read back after
persisting). Criteria matrix (IC-510-1 met; IC-510-2/IC-510-4 unverified; IC-510-3/IC-510-5,
C-1, C-2 unmet; C-3…C-6 met), findings F-probe-1/F-probe-2/F-510-4/F-510-2/F-510-1 and the
corrective routing are recorded there by reference, not transcribed. Candidate identity
re-verified at corrective-DO start (group-2 HEAD `72ec5e06`, branch
`collection/milestone-1.1.7/task-2-1`, reconstructed combined patch sha256
`33a886b47250591ac88bd8648673ce8b378bbea4dd159bc32d9a6040b94ee55c`, byte-identical to the
attempt-1 identity). Server actions A1–A5/A9/A10 remain carried-blocked (round 1 spent; A9/A10
not started); no server run or preflight repeat is authorized in this attempt.

**Recheck 3:** verdict **`not accepted`** → **CHECK→DO evidence-only re-gather, gated on
authorized restoration of server access** (counters unchanged N=1 r=1 n=2). Complete recheck3
report as returned, verbatim and unchanged: `.pdca/issue-510/rv1/attempts/2/check-recheck3.md`
(sha256 `cb3fbdcc022d6d645ecc57e200e639b17b89dcfd77c3ee3da1019cec7ed29a18`, 36 lines, read back
after persisting). Criteria matrix is recorded there by reference, not transcribed here, and no
criterion is downgraded or upgraded by this booking: IC-510-1 met; IC-510-2, IC-510-3, IC-510-4,
IC-510-5 and C-1 (#510 slice) unverified; C-2, C-3, C-4, C-5 and C-6 met. Findings F-probe-1 and
F-probe-2 (including A13/C-2) recurrence refuted locally; F-510-1 blocking server evidence gap
confirmed. Server actions are carried-blocked now: do not execute them or repeat preflight under
unchanged conditions. **Pause recording:** disposition is `paused` while item status remains
`in-progress` (lane pause derived from disposition; G2 retains slot and worktree). Next step is
authorized restored server access evidence, then A1–A3/A9/A10 runs on THIS frozen candidate
(`2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6`) plus a recheck. Explicitly
NO autocommit (C-3: only after an accepted CHECK), NO issue closure, and NO ACT.

**Recheck 4:** verdict **`not accepted`** → **CHECK→DO, one substantive corrective attempt**
(attempt n=3/3 recorded by the executor when corrective DO starts; N=1 r=1 unchanged; LAST
attempt, no fourth). Complete recheck4 report as returned, verbatim and unchanged:
`.pdca/issue-510/rv1/attempts/3/check-recheck4.md` (sha256
`2de596c597d27a331a6941f7607744d71a3f3d2b5a4e68721cddf998df68e8f0`, 48 lines, read back after
persisting). Criteria matrix is recorded there by reference, not transcribed here:
IC-510-1 met; IC-510-2…IC-510-5 and C-1 (#510 slice) unmet; C-2…C-6 met. Findings
F-510-UnionBy-server, F-510-PG-builder, F-510-CH-envelope / F-510-CH-Union-mode /
F-510-CH-IntersectBy-null (all blocking, confirmed on live server runs) and F-510-1/A1
(evidence blocker; do not rerun A1, own-schema PG proof only), plus the consolidated proving
request (red↔green on unchanged frozen logs, strengthened discriminating oracles,
candidate-bound receipts at timeout 600), are recorded there. Starting candidate identity
re-verified at corrective-DO start (group-2 HEAD `72ec5e06`, branch
`collection/milestone-1.1.7/task-2-1`, reconstructed combined patch sha256
`2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6`, byte-identical to stored
attempts/2 diff — `attempts/3/00-candidate-identity-start.txt`).

**Recheck 5:** verdict **`not accepted`** → **CHECK→DO for evidence only** (counters unchanged
N=1 r=1 n=3/3; no fourth attempt; no ACT/STOP decision). Complete recheck5 report as returned,
verbatim and unchanged: `.pdca/issue-510/rv1/attempts/3/check-recheck5.md` (sha256
`697f21691e43840d1d445dda37633173eba6d7b48462c0186a54c711e9684406`, 39 lines, read back after
persisting). Criteria matrix recorded there by reference, not transcribed here: IC-510-1,
IC-510-4, IC-510-5, C-2…C-6 met; IC-510-2, IC-510-3 and C-1 (#510 slice) unverified. The
consolidated evidence request (A12-UnionBy-ordered-same-side, A11-SQL-identities), the
previously-blocking-server-defects recurrence refutation, the pre-existing ClickHouse standalone
Code 558 attribution, the spent A1 allowance, and the build-log-overwrite evidence-retention
defect (preserved in the record; unique log paths going forward) are recorded there. The regather3
execution under §DO result consumes no attempt; if the targeted run establishes a substantive
failure the driver must obtain mandatory `pdca-escalate` review before any terminal disposition
(CHECK retains the verdict) — no such outcome is recorded by DO here.

**Recheck 6:** verdict **`accepted` (PASS for #510 only)** → **CHECK → ACT** (counters unchanged N=1 r=1 n=3/3; no fourth attempt). Complete recheck6 report as returned, verbatim and unchanged: `.pdca/issue-510/rv1/attempts/3/check-recheck6.md` (sha256 `5eb521e3fcca641a5aae02b11d2481043e7b151def184aa1afdd19a738653ffc`, 36 lines, read back after persisting). Criteria matrix recorded there by reference, not transcribed here: IC-510-1…IC-510-5, C-1 (#510 slice) and C-2…C-6 all `met`; no mandatory criterion remains unmet or unverified and no further run is requested. A12 closes the first-occurrence proof gap and A11 authenticates the final SQL-generation selection for all six dialects, per that report. This PASS goes directly to ACT; authorized auto-commit and any issue closure belong to ACT under its rules and were NOT performed in this ACT-prep booking.

## ACT record

`completed; outcome: done` — recheck6 `accepted` (PASS for #510 only), all criteria met (see §CHECK record); mandatory retrospective recorded verbatim and complete in `## Lessons learned`; product committed as `0ea68d93f4f062d94f8d47ed6ff863ff7a78e4a0` on `collection/milestone-1.1.7/task-2-1` (28 files, 2508 insertions, 4 deletions); process-defect spec committed as `308752991cbe53cffdbed1aabf4ea8a6b3890221` on `collection/milestone-1.1.7-integration`; GitHub #510 closure read back `CLOSED`, `COMPLETED`, `2026-12-13T19:02:40Z`; no unmet/unverified criteria, no fourth attempt, no push or merge; G2 worktree slot released, collection merge-at-barrier remains pending and was not performed.

## Lessons learned

## ACT retrospective — issue #510

The settled PASS applies to **#510 only**. Collection r2 resolved the conflicting instruction snapshots without rewriting the item criteria: the anchored worktree’s rules governed, and the item needed scoped live evidence, not a canonical full-suite run. Waiting for authorized server access paid off: live runs exposed failures that green SQL-generation totals had not detected. The final A12 probe reversed operand order and checked the exact retained payload; A11 reran only the six SQL-generation classes whose original receipts could not establish test selection. Neither action changed the frozen candidate or consumed another attempt. (`.pdca/milestone-1.1.7/rv2/scheduling-decision.md:44–48`; `attempts/2/server-regather/13-server-evidence-results.md:29–86`; `attempts/3/regather3/regather3-results.md:3–7,15–59`, paths relative to `.pdca/issue-510/rv1/` unless rooted.)

### Lessons and process follow-ups

| Category | Finding and prevention |
|---|---|
| Evidence retention and reporting | **`P510-LOG-OVERWRITE` — confirmed, nonblocking:** reusing a path erased the timed-out build’s raw log; the surviving note is not a replacement. **`P510-SQLGEN-RECEIPTS` — confirmed, blocked proof until recovered:** six runs lacked argv, native test IDs and exits, forcing targeted reruns. **`P510-SUMMARY-DRIFT` — confirmed, nonblocking:** status still says ClickHouse 19/20, while the raw class run was 18/20, exit 1, followed by a separate 1/1 retry. Use unique paths and capture argv, candidate/build identity, selected IDs and exit at execution time. Keep retries separate and point summaries to the raw receipts. Do not recreate the lost log. (`attempts/3/timeout-justification.txt:1–8`; `attempts/3/regather3/regather3-results.md:49–68`; `.pdca/status/issue-510-1.md:342–348`; `attempts/3/green2-live-clickhouse.log:61–64`; `attempts/3/check-recheck6.md:29–32`.) |
| Dispatch recovery | **`P510-TRANSPORT` — recurring interruption, recovered, nonblocking:** `tool_choice` failures interrupted all three attempts, but a failed dispatch did not imply a clean tree or a new attempt. Same-assignment recovery inventoried tracked and untracked work, retained usable evidence, and reverted the unproven attempt-3 edit. Make that inventory and the last completed checkpoint the first step on resume. The status records the failures and recovery; it does not establish the underlying transport cause. (`.pdca/status/issue-510-1.md:39–46,243–247,294–311`.) |
| Integration serialization | **`P510-FLOCK-FD` — diagnostic, nonblocking:** orphaned build processes inherited fd 9, one wait timed out after 600 seconds, and the initial SQLite run proceeded serially outside the lock. A7 later observed the same inheritance pattern and completed 11/11 under the lock. For future runs, prevent lock-descriptor inheritance into persistent build workers and treat a timeout as a resource blocker, not permission to bypass serialization. The records do not show a permanent runner fix. (`.pdca/status/issue-510-1.md:85–88`; `attempts/1/regather/A7-integration-flock-note.txt:3–14`.) |

Record these process defects in **one #510 internal spec** under `docs/specs/design/`, with stable keys and a link in the campaign’s defect history. Transport and runner prevention belong with their respective tooling maintainers, outside this accepted cycle; no in-cycle skill or config edits. The missing PostgreSQL `vector` fixture remains unverified by A1: the own-schema probe is scoped live evidence, not an A1 pass or full-suite certification. No new proving work is needed for ACT.

**Retrospective complete; ACT still open pending recording and finalization.** The executor should persist this report and completion signal in `## Lessons learned`. Then the driver can dispatch the separate final ACT assignment: record the authorized G2 autocommit and the #510 issue disposition under C-3/C-5, and mark the item done only once those actions are evidenced. This is completion of the already accepted #510 item, **not** `incomplete`/`STOP` or collection-wide completion. No push, merge to `main`, product edits, or fourth attempt. (`.pdca/status/issue-510-1.md:10–15,491–499`.)

**Completion signal:** retrospective report persisted verbatim; retrospective complete. ACT remains open pending separate final ACT (authorized G2 autocommit and #510 issue disposition/closure under C-3/C-5); not done yet.

## Revision history

`none` — r1 is the initial item PLAN revision; no replan has occurred.

## Defect history

- `F-probe-1 (row10-left components)` | r1 n=1 (regather2 probe) | fix 1 applied n=2: `SqlBuilder.cs:55` refusal before component-rebuild discard + permanent L/R facts | evidence `.pdca/issue-510/rv1/attempts/2/red-sqlite-keyed.log`, `green-sqlite-keyed.log` | last recurrence: none at n=2 green; server execution still unverified (F-510-1)
- `F-probe-2 (direct keyed-then-Union regrouping)` | r1 n=1 (regather2 probe) | fix 1 applied n=2: `InMemorySetOperations.cs:33–36` last-set refusal (refuse route chosen; wrapped route pinned) | evidence `attempts/2/red-core-keyed.log`, `green-core-keyed.log`, `green-sqlite-keyed.log` (A6 row 5) | last recurrence: none at n=2 green; server composition still unverified (F-510-1)
- `A13/C-2 (unkeyed derived-source routing change)` | r1 n=1 (regather2 anchor comparison) | fix 1 applied n=2: `InMemoryQueryBuilder.cs:159,227–241` isolated to keyed-involved commands; unkeyed anchor behaviour restored | evidence `attempts/2/red-core-keyed.log` (anchor rows), `green-core-keyed.log` (both A13 facts + keyed derived cases) | last recurrence: none at n=2 green
- `F-510-UnionBy-server (SQL Server/MySQL/MariaDB reject UnionBy envelope)` | r1 n=2 (server-regather A2/A3/A9) | fix 1 applied n=3: `SqlBuilder.cs:1108,1113` registered alias on the inner union-all derived table + permanent per-dialect alias facts | evidence `attempts/3/red-live-*.log`, `green2-common-sqlserver.log` 14/14, `green2-common-mysql.log` 14/14, `green2-live-mariadb.log` 20/20 | last recurrence: none at n=3 green
- `F-510-PG-builder (PostgreSQL 42703 column "id")` | r1 n=2 (server-regather own-schema probe) | fix 1 applied n=3: `SqlSourceRenderer.cs:956` (ForceProjectionAliases cleared for nested derived bodies) + `SqlBuilder.cs:1367` (`GetKeyedOutputName` honors pass-through/lambda/PropertyInfo physical names) | evidence `attempts/3/pg-sql-capture-before-fix.txt`, `red2-pg-sql-capture*.txt`, `green2-sqlgen-postgres.log` 8/8, `green2-live-postgres.log` 20/20 | last recurrence: none at n=3 green
- `F-510-CH-envelope / F-510-CH-Union-mode / F-510-CH-IntersectBy-null (ClickHouse Code 47 / 558 / NULL-key miss)` | r1 n=2 (server-regather A10) | fix 1 applied n=3: projection binding via the PG-builder fixes; explicit `UNION DISTINCT` in keyed branches (`SqlBuildContext.cs:90`, `SqlBuilder.cs:514,1299`; standalone rendering unchanged — anchor Code 558 control identical); `GLOBAL ANY LEFT JOIN` spaceship envelope (`SqlBuilder.cs:1124,1127,1248`) | evidence `attempts/3/red-anchor-clickhouse-standalone-union.log`, `green2-live-clickhouse.log` 19/20 (standalone control only), `green2-live-clickhouse-nativeintersect-retry.log` 1/1 | last recurrence: none at n=3 green for keyed paths; standalone Code 558 pre-existing on anchor and candidate

## Changed files

- `.pdca/status/issue-510-1.md` → created (item cycle status skeleton; PLAN r1 recorded by exact reference), modified by DO attempt 1 (this record)
- `.pdca/issue-510/rv1/item-plan.md` → created (complete item PLAN r1 verbatim, unchanged)
- group-2 worktree (product, uncommitted, base `72ec5e06`): modified `docs/guide/08-set-operations.md`, `docs/ru/guide/08-set-operations.md`, `src/nextorm.core/Builders/Entity/EntityBuilderExtensions.cs`, `src/nextorm.core/DataContext/InMemory/InMemoryQueryBuilder.cs`, `src/nextorm.core/DataContext/InMemory/InMemorySetOperations.cs`, `src/nextorm.core/DataContext/Sql/SqlBuilder.cs`, `src/nextorm.core/Expressions/UnionType.cs`, `src/nextorm.core/PublicAPI.Unshipped.txt`, `src/nextorm.core/Query/Commands/Preparation/QueryCommand.RawWhereRecipe.cs`, `src/nextorm.core/Query/Commands/QueryCommand.Clone.cs`, `src/nextorm.core/Query/Commands/QueryCommand.PreparedState.cs`, `src/nextorm.core/Query/Commands/QueryCommand.QueryPreparer.cs`, `src/nextorm.core/Query/Commands/QueryCommand.TResult.cs`, `src/nextorm.core/Query/Commands/QueryCommand.cs`, `src/nextorm.core/Query/Linq/NextormQueryProvider.SetOperations.cs`, `src/nextorm.core/Query/Linq/NextormQueryProvider.cs`, `src/nextorm.core/Query/Planning/QueryPlanEqualityComparer.cs`, `tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.SetOperations.cs`; new `tests/nextorm.core.tests/InMemory/Queries/KeyedSetOperationInMemoryTests.cs`, `tests/nextorm.integration.tests/Core/NativeQueryable/KeyedSetOperationQueryableTests.cs`, `tests/nextorm.sqlite.tests/SqlGeneration/Clauses/KeyedSetOperationSqlTests.cs`, `tests/nextorm.postgres.tests/SqlGeneration/KeyedSetOperationSqlTests.cs`, `tests/nextorm.sqlserver.tests/SqlGeneration/Clauses/KeyedSetOperationSqlTests.cs`, `tests/nextorm.mysql.tests/SqlGeneration/Clauses/KeyedSetOperationSqlTests.cs`, `tests/nextorm.mariadb.tests/SqlGeneration/KeyedSetOperationSqlTests.cs`, `tests/nextorm.clickhouse.tests/SqlGeneration/Clauses/KeyedSetOperationSqlTests.cs` (full list + patch: `.pdca/issue-510/rv1/attempts/1/git-status.txt`, `candidate-tracked.diff`)
- `.pdca/issue-510/rv1/attempts/1/check-r1.md` → created (first CHECK report, verbatim, sha256 in §CHECK record)
- `.pdca/issue-510/rv1/attempts/1/regather/` → created (CHECK→DO evidence-only re-gather addendum: preflight, A1–A5 blocker reports, A6 sweep, A7 detailed rerun logs/TRX, A8 baseline/docs report, candidate identity proof); product candidate in group-2 was NOT modified by the re-gather (identity sha unchanged before/after)

- `.pdca/issue-510/rv1/attempts/1/regather2/` → created (CHECK recheck report verbatim `check-recheck-r1.md`; A6-probe/A12/A13 scratch-probe sources `probe-*.cs` and run logs incl. iteration/final logs; `A6-probe-results.md`, `A12-A13-results.md`, `A11-sql-identities.md`, `A8-docs-round2.log`, `server-readiness.md`, `A13-anchor-run.log`, `00-candidate-identity-regather2.txt`); probe files were REMOVED from group-2 tests after saving, and the candidate identity sha256 is unchanged before/after (33a886b4…)
- `.pdca/issue-510/rv1/attempts/2/` → created (corrective attempt 2: recheck2 report verbatim `check-recheck2.md`; red/green/regression logs; scratch shadow-diagnostic log `red-shadow-diag.log` with its source removed from group-2; end identity `00-candidate-identity-attempt2.txt` + `candidate-attempt2.diff`); attempt-2 product delta inside the same uncommitted group-2 candidate: `src/nextorm.core/DataContext/Sql/SqlBuilder.cs` (components-left refusal :55, per-parent shadow guard :100), `src/nextorm.core/DataContext/InMemory/InMemorySetOperations.cs` (direct-chain refusal :33–36), `src/nextorm.core/DataContext/InMemory/InMemoryQueryBuilder.cs` (keyed-isolated derived routing :159,227–241); permanent regression facts added only to attempt-1-created `tests/nextorm.core.tests/InMemory/Queries/KeyedSetOperationInMemoryTests.cs` and `tests/nextorm.sqlite.tests/SqlGeneration/Clauses/KeyedSetOperationSqlTests.cs`; docs unchanged (refuse route already documented EN+RU)
- `.pdca/issue-510/rv1/attempts/2/check-recheck3.md` → created (complete recheck3 report verbatim, unchanged; sha256 in §CHECK record); `.pdca/status/issue-510-1.md` → modified (recheck3 recorded by reference; disposition `paused` with status still `in-progress`, next step gated on authorized restored server access; no runs, no preflight, no product edit, no commit)
- `.pdca/issue-510/rv1/attempts/2/server-regather/` → created (user-authorized server evidence round: candidate identity start/end, container start/health logs, pristine + probe build logs, A1/A2/A3 logs, supplement/A9/A10/PG-probe logs, probe source copy `probe-510-server-evidence.cs`, results table `13-server-evidence-results.md`, run/start helper scripts); temporary probe file was removed from group-2 after the runs and probe tables dropped, so the candidate identity sha256 is unchanged before/after (`2500a432…`); `.pdca/status/issue-510-1.md` → modified (server evidence addendum in §DO result by pointer; disposition stays `paused`; no verdict change, no commit)
- `.pdca/issue-510/rv1/attempts/3/` → created (corrective attempt 3: recheck4 verbatim `check-recheck4.md`; start/end candidate identities + `candidate-attempt3.diff`; red/green/recovery logs `red-*.log`/`green-*.log`/`green2-*.log`; PG SQL captures `pg-sql-capture-before-fix.txt`, `red2-pg-sql-capture.txt`, `red2-pg-sql-capture-wrapped.txt`; anchor control `red-anchor-clickhouse-standalone-union.log` + `probe-510-anchor-union-control.cs`; temporary probe source `probe-510-attempt3.cs` (removed from group-2 after green runs); `run-test.py`/`memwait.py`/`ch-probe510*.py` helpers + raw CH probe logs; `timeout-justification.txt`); attempt-3 product delta inside the same uncommitted group-2 candidate: `src/nextorm.core/DataContext/Sql/SqlBuilder.cs` (union derived-table alias, envelope output-name aliasing incl. pass-through/lambda sources, ClickHouse GLOBAL ANY LEFT JOIN spaceship envelope, explicit UNION DISTINCT in keyed branches), `src/nextorm.core/DataContext/Sql/SqlBuildContext.cs` (`RenderExplicitUnionDistinct`), `src/nextorm.core/DataContext/Sql/SqlSourceRenderer.cs` (`ForceProjectionAliases` cleared for nested derived bodies); permanent facts strengthened only in candidate-added files (CommonTestSuite additions-only vs anchor + per-dialect `KeyedSetOperationSqlTests.cs`); the prior session's `MemberTranslator.cs` edit was reverted (identical to anchor in the final candidate); docs unchanged (documented behavior/applicability unchanged)
- `.pdca/issue-510/rv1/attempts/3/check-recheck5.md` → created (complete recheck5 report verbatim, unchanged; sha256 in §CHECK record); `.pdca/issue-510/rv1/attempts/3/regather3/` → created (recheck5 evidence-only re-gather: start/end candidate identities `00-candidate-identity-start.txt`/`-end.txt` + reconstruction helper `candidate-identity.py`, wslc ps start/end, temporary A12 probe source `probe-510-regather3.cs` (removed from group-2 after runs; sha256 `fac0ae65…adb3`), A12 build/run logs `a12-build-integration-probe.log`, `a12-live-sqlite.log` (refused start, preserved), `a12-live-sqlite-retry1.log`, `a12-live-postgres.log`, A11 rerun logs/TRX `a11-sqlgen-<p>.log`/`.trx` + runner `run-sqlgen.py`, results table `regather3-results.md`); product candidate in group-2 was NOT modified (identity sha256 `dec64f61…ac2d` before/after); `.pdca/status/issue-510-1.md` → modified (recheck5 recorded by reference + regather3 addendum in §DO result; counters unchanged n=3/3; no verdict, no commit)
- `.pdca/issue-510/rv1/attempts/3/check-recheck6.md` → created (complete recheck6 report verbatim, unchanged; sha256 in §CHECK record Recheck 6); `.pdca/status/issue-510-1.md` → modified (recheck6 `accepted` PASS #510 only recorded by reference, phase → ACT in-progress retrospective pending, outcome pending NOT done; no commit/closure/verdict change)
- `.pdca/issue-510/rv1/check-handoff-r1-n3-retrospective.md` → created (ACT retrospective handoff: complete `check.md` + complete `act.md` §Retrospective verbatim inline, overlay proving/run sections omitted, `## Cycle brief` with `mode: retrospective` by exact reference; no retrospective analysis/verdict produced in this prep)

## Git state

- status path: `.pdca/status/issue-510-1.md` — created this cycle · untracked (durable on disk, not committed)
- task-owned status file is untracked (durable, not committed); item PLAN and cycle evidence under `.pdca/issue-510/rv1/` remain local and are not pending commits; product candidate was committed as `0ea68d93f4f062d94f8d47ed6ff863ff7a78e4a0` on `collection/milestone-1.1.7/task-2-1`; no push/merge. Spec committed on collection integration branch as `308752991cbe53cffdbed1aabf4ea8a6b3890221`.
- re-gather evidence (`.pdca/issue-510/rv1/attempts/1/check-r1.md`, `.pdca/issue-510/rv1/attempts/1/regather/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; no commit/push/merge was made by the re-gather
- re-gather round-2 evidence (`.pdca/issue-510/rv1/attempts/1/regather2/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; scratch anchor worktree was removed; no commit/push/merge was made by this round
- corrective attempt-2 evidence (`.pdca/issue-510/rv1/attempts/2/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains modified+untracked and UNCOMMITTED at the same base/branch (18 tracked files, 8 untracked test files; end identity sha256 `2500a432…` in §DO result); no commit/push/merge was made by attempt 2; scratch shadow-diagnostic source was removed from group-2 tests before the end identity reconstruction
- recheck3 evidence (`.pdca/issue-510/rv1/attempts/2/check-recheck3.md`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains UNCOMMITTED at sha256 `2500a432…`; no autocommit (C-3: only after an accepted CHECK), no commit/push/merge, and no issue closure were made by this booking
- server-evidence round (`.pdca/issue-510/rv1/attempts/2/server-regather/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains UNCOMMITTED at sha256 `2500a432…` (verified before/after); the five existing wslc containers were started under the recorded user authorization and left running as externally owned instances; no container created/replaced, no runtime switch, no commit/push/merge, no issue closure
- corrective attempt-3 evidence (`.pdca/issue-510/rv1/attempts/3/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains modified+untracked and UNCOMMITTED at the same base/branch (20 tracked files, 8 untracked test files; end identity sha256 `dec64f61…ac2d` in §DO result); temporary probe file removed from group-2 after the green runs; the five existing wslc containers were verified up (TCP) and left running as externally owned instances — none started/created/replaced in attempt 3, no vector extension installed, A1 not rerun; no commit/push/merge, no issue closure, no collection-status writes by this executor
- regather3 evidence (`.pdca/issue-510/rv1/attempts/3/check-recheck5.md`, `.pdca/issue-510/rv1/attempts/3/regather3/`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains modified+untracked and UNCOMMITTED at the same base/branch (20 tracked files, 8 untracked test files; identity sha256 `dec64f61…ac2d` verified before/after); temporary A12 probe file removed from group-2 after the runs; the five existing wslc containers were verified Up and left running (none started/created, A1 not rerun); no commit/push/merge, no issue closure, no collection-status writes by this executor
- recheck6/ACT-prep evidence (`.pdca/issue-510/rv1/attempts/3/check-recheck6.md`, `.pdca/issue-510/rv1/check-handoff-r1-n3-retrospective.md`) is local evidence under `.pdca/issue-510/rv1/` and is not a pending commit; product candidate in group-2 remains modified+untracked and UNCOMMITTED at the same base/branch (20 tracked files, 8 untracked test files; identity sha256 `dec64f61…ac2d`); no commit/push/merge, no issue closure, no autocommit performed in this ACT-prep (autocommit ff + closure pending separate final ACT assignment)

- `.pdca/status/issue-510-1.md` → modified in final ACT: accepted outcome finalized `done`; authorized product/spec commit SHAs, GitHub closure read-back, and preserved retrospective referenced; N=1 r=1 n=3/3 unchanged.

## Progress log

2026-12-13T08:53:03Z | PLAN | r=1 | n=0 | PLAN persisted; awaiting collection ALL-barrier (no DO) | .pdca/issue-510/rv1/item-plan.md
2026-12-13T09:45:38Z | DO | r=1 | n=1 | DO started attempt 1 in group-2 worktree @72ec5e06e0fa43fbdd70158fe7d1b1ce8f6dd6e1 (branch collection/milestone-1.1.7/task-2-1, clean tree verified) | .pdca/issue-510/rv1/attempts/1/
2026-12-13T11:21:22Z | DO | r=1 | n=1 | DO recovered-after-transport-failure (fresh session, counters unchanged); partial edits from failed dispatches inventoried and continued; candidate implemented and developer-verified, left uncommitted | .pdca/issue-510/rv1/attempts/1/candidate-tracked.diff
2026-12-13T11:38:09Z | CHECK | r=1 | n=1 | first CHECK verdict `not accepted` → CHECK→DO re-gather (evidence only, counters unchanged); complete report persisted verbatim | .pdca/issue-510/rv1/attempts/1/check-r1.md
2026-12-13T11:38:09Z | DO | r=1 | n=1 | re-gather preflight + A1–A5 server-provider blockers recorded (wslc containers exited; skill forbids restart/auto-Testcontainers; MariaDB/ClickHouse also lack a CommonTestSuite identity); 0 executed, never green | .pdca/issue-510/rv1/attempts/1/regather/A1-postgresql-blocked.md
2026-12-13T11:38:09Z | DO | r=1 | n=1 | re-gather A6 refusal sweep completed (29 candidate-added throws; 3 guards reason-bound passing, 26 missing) | .pdca/issue-510/rv1/attempts/1/regather/A6-refusal-sweep.md
2026-12-13T11:38:09Z | DO | r=1 | n=1 | re-gather A7 detailed identity reruns passed exit 0 (core 19/19, SQLite SQL-gen 10/10, live SQLite integration 11/11 under flock, with TRX) | .pdca/issue-510/rv1/attempts/1/regather/A7-integration-sqlite-keyed.log
2026-12-13T11:38:09Z | DO | r=1 | n=1 | re-gather A8 baseline/docs comparison completed; candidate diff identity unchanged before/after (sha256 33a886b4…), no product edit, no attempt consumed | .pdca/issue-510/rv1/attempts/1/regather/A8-baseline-docs.md
2026-12-13T12:07:00Z | CHECK | r=1 | n=1 | recheck verdict `not accepted` → CHECK→DO targeted re-gather round 2 (evidence/probes only, counters unchanged); complete recheck report persisted verbatim | .pdca/issue-510/rv1/attempts/1/regather2/check-recheck-r1.md
2026-12-13T12:07:00Z | DO | r=1 | n=1 | regather2 server actions A1-A5 carried-blocked round 1 (not run, preflight not repeated); read-only A1-A3 selector + A9/A10 harness readiness identification recorded | .pdca/issue-510/rv1/attempts/1/regather2/server-readiness.md
2026-12-13T12:07:00Z | DO | r=1 | n=1 | regather2 A6-probe completed (core 17/18, SQLite 33/34; rows 1-4,6-25,26,28,29 + adjacent exercised with exact type/marker; row-10-left bypass F-probe-1 flagged; no fix this round) | .pdca/issue-510/rv1/attempts/1/regather2/A6-probe-results.md
2026-12-13T12:07:00Z | DO | r=1 | n=1 | regather2 A11 extraction completed (5 providers x 3 operator facts identified, no rerun needed) and A8-docs-round2 completed (220 public files, 0 spec-link hits on public layer) | .pdca/issue-510/rv1/attempts/1/regather2/A11-sql-identities.md
2026-12-13T12:07:00Z | DO | r=1 | n=1 | regather2 A12 compose probes completed (wrapped/before-keyed cases pass core+SQL; direct QueryCommand chain mis-groups F-probe-2 flagged) and A13 anchor-vs-candidate completed (anchor left-only [1,2,3], candidate both operands); candidate identity sha256 33a886b4 unchanged before/after, probes removed, no attempt consumed | .pdca/issue-510/rv1/attempts/1/regather2/A12-A13-results.md
2026-12-13T12:14:47Z | CHECK | r=1 | n=1 | recheck2 verdict `not accepted` → CHECK→DO substantive corrective attempt (N=1 r=1 unchanged at verdict); complete report persisted verbatim | .pdca/issue-510/rv1/attempts/2/check-recheck2.md
2026-12-13T12:14:47Z | DO | r=1 | n=2 | DO started corrective attempt 2 in group-2 worktree @72ec5e06 (branch collection/milestone-1.1.7/task-2-1); starting candidate identity sha256 33a886b47250591ac88bd8648673ce8b378bbea4dd159bc32d9a6040b94ee55c verified before any edit | .pdca/issue-510/rv1/attempts/2/check-recheck2.md
2026-12-13T12:24:27Z | DO | r=1 | n=2 | attempt-2 red captured on pre-fix candidate (core 17/20 exit 2: direct-chain no-exception + both A13 anchor facts; SQLite 13/14 exit 2: ComponentsOnLeft no exception; wrapped/right/direct-SQL pins green); shadow diag verified 9L per-parent-lowering reason and 21-public QueryPreparationException, scratch source removed | .pdca/issue-510/rv1/attempts/2/red-core-keyed.log
2026-12-13T12:24:27Z | DO | r=1 | n=2 | attempt-2 fixes applied (F-probe-1 SqlBuilder.cs:55 + 9L guard :100; F-probe-2 refuse route InMemorySetOperations.cs:33-36; A13 isolation InMemoryQueryBuilder.cs:159,227-241); build core exit 0 0/0; green core keyed 20/20, SQLite keyed 16/16, regressions 31/31 + 290/290 + 27/27 + 71/71 + 23/23 all exit 0; server none (carried-blocked) | .pdca/issue-510/rv1/attempts/2/green-core-keyed.log
2026-12-13T12:24:27Z | DO | r=1 | n=2 | corrective attempt 2 candidate frozen UNCOMMITTED (end identity sha256 2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6; CRLF clean); retry dispatch inventoried intact state (recheck2 persisted once, n=2 recorded once) and completed this status record without duplication or re-runs | .pdca/issue-510/rv1/attempts/2/00-candidate-identity-attempt2.txt
2026-12-13T12:30:34Z | CHECK | r=1 | n=2 | recheck3 verdict `not accepted` → CHECK→DO evidence-only re-gather gated on authorized restoration of server access (counters unchanged N=1 r=1 n=2); complete recheck3 report persisted verbatim (sha256 cb3fbdcc022d6d645ecc57e200e639b17b89dcfd77c3ee3da1019cec7ed29a18); matrix by reference (IC-510-1, C-2…C-6 met; IC-510-2…5, C-1 unverified); F-probe-1/F-probe-2/A13 recurrence refuted locally, F-510-1 server gap confirmed; server actions carried-blocked, no execution or preflight repeat | .pdca/issue-510/rv1/attempts/2/check-recheck3.md
2026-12-13T12:30:34Z | DO | r=1 | n=2 | pause recorded (bookkeeping only, no run): disposition `paused`, item status remains `in-progress` (G2 retains slot/worktree); next step authorized restored server access evidence, then A1–A3/A9/A10 runs on frozen candidate sha256 2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6 + recheck; NO autocommit (C-3 only after accepted CHECK), NO issue closure, NO ACT; no runs/preflight/containers touched, no product edit, no verdict change | .pdca/issue-510/rv1/attempts/2/check-recheck3.md; .pdca/status/issue-510-1.md
2026-12-13T13:14:07Z | DO | r=1 | n=2 | server evidence round under user-authorized start of existing wslc containers (evidence only, candidate frozen sha256 2500a432…ac6 verified before/after, counters unchanged, disposition stays paused): all 5 containers start exit 0 + authenticated probes healthy and left running; A2 SQLServer six 3/6 (UnionBy syntax error), A3 MySQL six 3/6 (derived-table alias), A1 PostgreSQL six seed-blocked (vector extension missing, 0 assertions), supplements SQL/MySQL 2/8 each, A9 MariaDB probe 5/12, A10 ClickHouse probe 2/12, PG own-schema probe 3/12; lock acquired first try every run (wait 0.0s, no competing hosts); probe source saved + removed, probe tables dropped; no product fix, no commit, no verdict | .pdca/issue-510/rv1/attempts/2/server-regather/13-server-evidence-results.md
2026-12-13T13:21:34Z | CHECK | r=1 | n=2 | recheck4 verdict `not accepted` -> CHECK->DO substantive corrective attempt (N=1 r=1 unchanged at verdict, n=2/3 at CHECK); complete report persisted verbatim sha256 2de596c597d27a331a6941f7607744d71a3f3d2b5a4e68721cddf998df68e8f0; matrix by reference (IC-510-1, C-2..C-6 met; IC-510-2..5, C-1 unmet); findings F-510-UnionBy-server/F-510-PG-builder/F-510-CH-envelope/F-510-CH-Union-mode/F-510-CH-IntersectBy-null blocking confirmed, F-510-1/A1 evidence blocker (no A1 rerun) | .pdca/issue-510/rv1/attempts/3/check-recheck4.md
2026-12-13T13:21:34Z | DO | r=1 | n=3 | DO started corrective attempt 3/3 in group-2 worktree @72ec5e06 (branch collection/milestone-1.1.7/task-2-1); starting candidate identity sha256 2500a4328b008893910e1d117e5de104f438c7baf494a63b2e8f0c301d386ac6 verified before any edit, byte-identical to stored attempt-2 diff | .pdca/issue-510/rv1/attempts/3/00-candidate-identity-start.txt
2026-12-13T17:40:29Z | DO | r=1 | n=3 | corrective attempt 3 completed by recovery dispatch (fresh session after two session-specific tool_choice transport failures; prior-session partial work inventoried and kept, unproven MemberTranslator edit reverted): fixes SqlBuilder.cs union-alias/output-names/CH-join/UNION DISTINCT + SqlBuildContext.cs:90 + SqlSourceRenderer.cs:956; green PG 20/20, MariaDB 20/20, CH 19/20 (standalone Code 558 anchor-identical) + native-intersect retry 1/1, SQL/My supplements 16/16 + Common 14/14 each, SQLite 14/14+5/5, sqlgen sets + core 25/25 all exit 0; candidate frozen UNCOMMITTED sha256 dec64f6126cf8ddeffc4612104869dc534e961c1713da528a6e78919e757ac2d, CRLF clean, probe removed; awaiting CHECK recheck, no verdict/commit by DO | .pdca/issue-510/rv1/attempts/3/00-candidate-identity-attempt3.txt
2026-12-13T18:09:17Z | CHECK | r=1 | n=3 | recheck5 verdict `not accepted` -> CHECK->DO evidence only (counters unchanged N=1 r=1 n=3/3, no fourth attempt); complete report persisted verbatim sha256 697f21691e43840d1d445dda37633173eba6d7b48462c0186a54c711e9684406; matrix by reference (IC-510-1/4/5, C-2..C-6 met; IC-510-2/3, C-1 unverified); A12 + A11 evidence request recorded, build-log-overwrite loss preserved | .pdca/issue-510/rv1/attempts/3/check-recheck5.md
2026-12-13T18:09:17Z | DO | r=1 | n=3 | regather3 evidence only (candidate frozen sha256 dec64f61...ac2d verified start; all 5 containers already Up, none started; no A1 rerun): A12 UnionBy_OrderedOperandKeepsFirstPayload SQLite 1/1 exit 0 (a12-live-sqlite-retry1.log; first a12-live-sqlite.log refused by capped wrapper on memory, 0 selected, preserved) + PostgreSQL own-schema 1/1 exit 0 (a12-live-postgres.log), winners flip asc Id2/xxx desc Id3/null left and right-only, no refusal; A11 extraction unauthenticatable (green2 logs lack argv/IDs/exits) -> KeyedSetOperationSqlTests class reruns 17/8/4/4/4/5 all exit 0 with TRX native IDs (a11-sqlgen-<p>.log/.trx); probe source saved + removed, end identity sha256 dec64f61...ac2d verified; no attempt consumed, no verdict/commit | .pdca/issue-510/rv1/attempts/3/regather3/regather3-results.md
2026-12-13T18:23:27Z | CHECK | r=1 | n=3 | recheck6 verdict `accepted` (PASS for #510 only) -> CHECK->ACT (counters unchanged N=1 r=1 n=3/3, no fourth attempt); complete report persisted verbatim sha256 5eb521e3fcca641a5aae02b11d2481043e7b151def184aa1afdd19a738653ffc; matrix by reference (IC-510-1...IC-510-5, C-1 #510 slice, C-2...C-6 all met; no mandatory unmet/unverified, no further run requested); A12 closes first-occurrence gap, A11 authenticates final sqlgen selection for all six dialects | .pdca/issue-510/rv1/attempts/3/check-recheck6.md
2026-12-13T18:23:27Z | ACT | r=1 | n=3 | ACT-prep in-progress (retrospective pending, outcome still pending NOT done): phase DO->ACT recorded, recheck6 accepted booked by reference; retrospective handoff packaged for pdca-check retrospective mode (complete check.md + complete act.md retrospective contract verbatim inline, overlay proving/run sections omitted, mode: retrospective, pointers only, no analysis/verdict); autocommit ff group-2 + issue closure pending separate final ACT assignment by driver; no commit/closure/product edit in this prep | .pdca/issue-510/rv1/check-handoff-r1-n3-retrospective.md; .pdca/status/issue-510-1.md
2026-12-13T19:03:15Z | ACT | r=1 | n=3 | final ACT completed: accepted #510 item finalized done; product commit 0ea68d93f4f062d94f8d47ed6ff863ff7a78e4a0; spec commit 308752991cbe53cffdbed1aabf4ea8a6b3890221; gh closure read-back CLOSED/COMPLETED/2026-12-13T19:02:40Z; counters remain N=1 r=1 n=3/3; no push/merge/fourth attempt | group-2 commit; collection spec commit; gh issue view #510
