# Cycle status: issue-500 / cycle 1

## Current state

- task: `issue-500` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: autonomous
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3`
- cycle_id: `issue-500-1` · contract: `cycle` · overlay: `pdca-dotnet` (+`pdca-coder`)
- scope: item issue-500 of collection milestone-1.1.6; DO candidate complete (attempt n=1/3); CHECK rounds 1–3 did not accept — final CHECK verdict `not accepted` (round 3, r=1, N=1, n=1/3) with D500-01 (API-form/key-position coverage) and P02 (live ordinal-ordering evidence on providers opting into the new behavior) `unverified`; both spent the r1 evidence re-gather allowance, no second gather permitted; mandatory pdca-escalate expert review disposition (b) incomplete finalization — reason: **mandatory proof unverified; no authorized continuation under r1** (not attempt exhaustion or product infeasibility); ACT finalized **terminal `incomplete`** (record completed; candidate preserved as patch `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`, product/test/docs paths rolled back, `git apply --check` exit 0 on the clean tree); HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged, no commit, no issue closure, no collection credit, #500 stays open · status path: `.pdca/status/issue-500-1.md`
- goal: issue #500 выполнен полностью по его полному контракту (per-query ordinal string comparison for ORDER BY via OrderBy/ThenBy) — авторитетны §PLAN record и §Original task
- phase: `ACT` · record: `completed` · outcome: `incomplete` (ACT finalized terminal incomplete after mandatory expert review disposition (b); no PASS, no `done`)
- plan_state: `ready` · boundary: ACT finalized terminal `incomplete` after mandatory expert review disposition (b) — final CHECK `not accepted` (round 3, r=1, N=1, n=1/3); counters unchanged; item terminal `incomplete`, candidate preserved as patch, product paths rolled back; no continuation authorized under r1 · next allowed step: none for this cycle under r1 (collection continuation suspended pending an explicit collection schedule decision by pdca-planner per pdca-collection §Stale plan and schedule revision; #500 stays open, no commit/issue closure)
- evidence_root: `.pdca/issue-500/rv1/`
- source: `.pdca/status/collection-milestone-1.1.6.md` → input item `issue-500` · context refs: `.pdca/collection-milestone-1.1.6/rv1/entry-plan.md@sha256:284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728` (U01–U03, P01–P03)
- criteria: current cycle criteria identity — exact text in §PLAN record `r1` (source: plan_ref below), not retyped here
- constraints: autonomous; local autocommit only for this item's authorized files, never push, never stage unrelated changes; issue closes only after whole item contract + independent CHECK PASS + ACT commit; #459 untouched; splits stay in milestone 1.1.6; project build discipline as in the plan
- Notice: PLAN pinned via `report_ref.py` from the exact pdca-planner report (session `ses_d9ea40be9ffeF71nxC6oTGSGfD`); the persist dispatch contained no marked PLAN bodies, so no plan text was reconstructed or retyped.

## Original task

pdca автономно автокомит по всем открытым задачам в майлстоне 1.1.6 кроме 459

Точное доступное reference неизменного брифа элемента: `.pdca/status/collection-milestone-1.1.6.md` → input item `issue-500` (verbatim body fenced there under `### issue-500`).

Collection entry PLAN (U01–U03, P01–P03): `.pdca/collection-milestone-1.1.6/rv1/entry-plan.md@sha256:284e5dfad65670aaaf55b4179066181618c36981b6c351ed999552076055e728`

## PLAN record

### r1

plan_ref: .pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md@sha256:1de10c6312c2a8f92998a723ab35e47d5f00fd914a542fff3fe5e8afdca6d9fe

{"path": ".pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md", "sha256": "1de10c6312c2a8f92998a723ab35e47d5f00fd914a542fff3fe5e8afdca6d9fe"}

Полный возвращённый planner report закреплён по ссылке выше (pinned bytes, CRLF-normalized per repository convention); текст плана здесь не перепечатывается.

## Approval record

not applicable: autonomous mode

## DO result

DO completed (attempt n=1/3; resumed after two host transport failures — counters unchanged, prior tree/logs reused, no reset). Candidate handed to CHECK; no verdict.

**Candidate identity:** HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted changes (21 tracked modifications, 816 insertions/46 deletions, + 3 new files: `SortComparison.cs`, core `Issue500SortComparisonTests.cs`, sqlite `Issue500OrdinalOrderingTests.cs`). Nothing staged/committed/pushed. CRLF normalized before the final build (freeze order honored). Full file list under §Changed files.

**Implementation:** new `SortComparison { Default, Ordinal, OrdinalIgnoreCase }` (`Expressions/Ordering/SortComparison.cs`); `Sorting.Comparison` with validated constructors/setter and copy-ctor preservation; additive overloads on `EntityBuilder` (expression + column-index, direction/nulls/comparison combos), `QueryCommand<TResult>`, repository starters + full-combo extension, `DeleteBuilder.OrderBy[Descending](key, comparison)`, named-window `Asc`/`Desc(key, comparison)`; SQL rendering via `Dialect.MakeOrdinal` on main/window/outer-derived paths with fail-closed `NotSupportedException` on dialects without ordinal support and explicit positional-key resolution; plan-cache separation (sorting/window equality + hashes); in-memory ordinal comparer with non-string-key refusal; every `Sorting`/`NamedWindowOrderKey` reconstruction site audited — resume fixed one missed site (`BindJoinSort` threaded Comparison) and the CS0419 ambiguous cref left by build-core-2. Docs EN+RU: new SortComparison section in `docs/guide/06-sorting-and-paging.md` + `docs/ru/guide/06-sorting-and-paging.md`. PublicAPI: `PublicAPI.Unshipped.txt` +49 additive lines only; `PublicAPI.Shipped.txt` untouched.

**Existing-test compatibility:** backward-compatible mode (default). Only existing-test delta vs HEAD: `PlanKeyUniquenessTests.cs` +7 lines (added rows only; nothing baseline changed/skipped/weakened). All other tests new files.

**Runs** (all under `.pdca/issue-500/rv1/logs/`; every build-capable run gated on `MemAvailable >= 2621440 kB` — measured 4.75–6.95M kB — with `DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0 timeout 600`, builds `--disable-build-servers -m:2`, streamed via tee):
- Reused (first session): `build-core-1.log` fail (pre-PublicAPI RS0016/CS8619, historical); `build-core-2.log` fail (4× CS0419 at `EntityBuilder.cs:3305`, fixed in resume); `red-build-sqlite-tests-01.log` fail (22× CS0103/CS0246 `SortComparison` missing — RED stage).
- `build-core-3.log`: `dotnet build src/nextorm.core/nextorm.core.csproj -c Debug --disable-build-servers -m:2` → EXIT=0, 0 warnings/0 errors.
- `test-sqlite-issue500-01.log` → EXIT=2, 13 selected, 11 passed/2 failed (new test's expected constant `name as 'Name'` vs actual `name`; fixed). `test-sqlite-issue500-02.log` → EXIT=0, 13/13.
- `test-core-issue500-01.log` → EXIT=1 (CS1503 FluentAssertions overload in new test; fixed). `test-core-issue500-02.log` → EXIT=0, 8/8.
- `test-sqlite-plankey-01.log` → EXIT=0, 18/18. `test-core-affected-01.log` → EXIT=0, 68/68 (CompositeOrderBy + core T287 + AssertionStyle + IntegrationSuiteScoping). `test-sqlite-affected-01.log` → EXIT=0, 12/12 (sqlite T287 ×2). `test-core-window-01.log` → EXIT=0, 24/24. `test-core-inmemory-01.log` → EXIT=0, 14/14.
- Final frozen set: `build-core-4.log` EXIT=0 0/0; `test-sqlite-final-01.log` EXIT=0 31/31 (Issue500 13 + PlanKey 18); `test-core-final-01.log` EXIT=0 8/8.

**Per-criterion DO status (completeness declaration only; verdict is CHECK's):**
- I500-01 — evidence present (sqlite SQL-gen facts incl. byte-identical default SQL; live NOCASE fact).
- I500-02 — evidence present (live in-process SQLite `collate nocase` fact: default a,B,C vs ordinal B,C,a; bounded-delete ordinal-first fact).
- I500-03 — evidence present (Desc+NullsPosition, mixed keys, composite expansion, index resolution, `Last()` live fact, plan-cache separation fact + PlanKey 18/18).
- I500-04 — evidence present (ordinalless-dialect refusal bound by message incl. dialect name; invalid-enum bound by parameter `comparison` + value 42; in-memory non-string refusal bound by message).
- I500-05 — evidence present (EN+RU docs sections; no DocFX per project rule).
- D500-01 — evidence present (entity/repository/QueryCommand/DeleteBuilder/in-memory forms exercised; default SQL byte-identical).
- D500-02 — main + window evidence present; outer-derived ordering implemented (`SqlBuilder` outer path) but **no dedicated DO fact** — exact gap left for CHECK. Positional keys resolved, not rejected.
- P02 — live SQLite present (mandatory env); no other live provider claimed (all shipped dialects already expose ordinal rendering; all-provider compile bound by green sqlite-test builds).
- P03 — downstream by design.
- Perf applicability: no quantitative criterion in PLAN; added work is per-sort-key, not per-row; in-memory comparer allocates only under explicit comparison. No benchmark drawn.
- Design review (scoped): all reconstruction sites audited (one missed `BindJoinSort` fixed); no suppressions/empty catches/async anti-patterns in diff.
- CHECK handoff (packaged via `check_handoff.py candidate` with coder+dotnet sections): {"path": ".pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md", "sha256": "1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0"} (brief: `.pdca/issue-500/rv1/check-brief-01.md`).

**CHECK-directed evidence re-gather (same candidate, n=1/3 unchanged; no product change):** first CHECK found no implementation defect and directed re-gather of named evidence (findings I500-01..05, D500-01, D500-02, P02, anonymous-log finding). Index: `.pdca/issue-500/rv1/regather/regather-01.md`. Newly run (all EXIT=0 unless noted; memory gate + caps as DO; MTP Detailed output with native IDs): `rg-build-sqlite-tests-01.log` (0 warnings/0 errors), `rg-build-core-tests-01.log` (0/0), `rg-test-sqlite-issue500-01.log` 13/13, `rg-test-core-issue500-01.log` 8/8, `rg-test-sqlite-plankey-01.log` 18/18 — every executed native ID named in the index. Outer-derived gap closed by temporary probe (`rg-test-sqlite-outerprobe-01.log` EXIT=1 probe-own CS1061, `-02.log` EXIT=0 1/1; probe file deleted, candidate scope re-verified 21 modified/816/46 + 3 new; post-removal rebuild `rg-build-sqlite-tests-02.log` EXIT=0): per-parent outer ORDER BY distinguishes default (`order by t1.name`) / ordinal (`name collate binary`) / ignore-case (`lower(t1.name) collate binary`) in both inner rank window and outer trailing clause — SQL in `.pdca/issue-500/rv1/regather/probe-outer-sql.txt`. Default baseline: HEAD SqlBuilder renders order-by with no collate (HEAD:523,1359); candidate Default passthrough SqlBuilder.cs:1301-1305 + pinned-bytes fact. Compatibility: PublicAPI.Unshipped +49/−0, Shipped untouched; PlanKeyUniquenessTests +7/−0 only. Docs observed in place EN docs/guide/06-sorting-and-paging.md:311-340, RU docs/ru/guide/06-sorting-and-paging.md:315-344 (no DocFX). Provider scope: shared path SqlBuilder.cs:1276-1312,2151,2201; opted-in dialects file:line in regather index; libsql inherits refusal (LibSqlDialect.cs:7, SqlDialectBase.cs:769). Per-criterion closure (DO completeness only; verdict CHECK's): I500-01/02/03/04 named-ID evidence present; I500-05 docs observed; D500-01 named forms + additive-only baseline comparison; D500-02 main/window/outer-derived + positional resolution evidence present; P02 provider-scope statement with file:line, live SQLite only claimed. New CHECK handoff: brief `.pdca/issue-500/rv1/check-brief-02.md` (packaged path/sha256 recorded in Progress log).

## CHECK record

Third CHECK verdict: `not accepted` (CHECK round 3, r=1, N=1, n=1/3; counters unchanged). D500-01 (API-form/key-position coverage) and P02 (live ordinal-ordering evidence on the providers that opt into the new behavior) remain `unverified`. The CHECK states both affected criteria have spent the r1 evidence re-gather allowance, with no second gather permitted. No implementation defect, no criteria/contract defect and no diagnosed resource failure were established. No PASS, no commit, no issue closure. Candidate unchanged: HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted #500 changes.

Final CHECK report pinned (complete original, via `report_ref.py` from pdca-check session `ses_d9dd952a7ffehXvnihA0nLDTpc`, canonical pin byte-identical at the named path, verify exit 0): `{"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}`.

Mandatory expert review completed: disposition (b) incomplete finalization — CHECK's `not accepted` stands; the driver routes incomplete finalization to ACT. Reason recorded: **mandatory proof unverified; no authorized continuation under r1** (not attempt exhaustion, not product infeasibility). Keep N=1, r=1, n=1/3; preserve the uncommitted candidate; leave #500 open; no collection credit. Escalation report pinned (complete original, via `report_ref.py` from pdca-escalate session `ses_d9dd6e9b2ffeAwu3pEpBDIpFW8`, canonical pin byte-identical at the named path, verify exit 0): `{"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"}`.

ACT finalized terminal `incomplete` in the following ACT step (retrospective pinned; candidate preserved as patch and product paths rolled back). No fourth CHECK/attempt under r1. No defect keys opened (the non-acceptances are evidence insufficiency, not product defects). No PASS, no `done`, no commit, no issue closure.

Evidence pointers: final CHECK pin and escalation pin above; CHECK handoffs `.pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md` and `.pdca/issue-500/rv1/check-611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96.md`, the CHECK rounds recorded in this status (§DO result re-gather note; §Progress log); re-gather index `.pdca/issue-500/rv1/regather/regather-01.md`; probe SQL `.pdca/issue-500/rv1/regather/probe-outer-sql.txt`.

## ACT record

ACT finalized **terminal `incomplete`** (CHECK → ACT, terminal/incomplete) after the mandatory expert review. Record completed; outcome `incomplete`. No PASS, no `done`.

- Originating outcome: final CHECK verdict `not accepted` (round 3, r=1, N=1, n=1/3 unchanged), pinned `{"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}`; D500-01 and P02 remain `unverified`, r1 evidence re-gather allowance spent; remaining requirements `unverified`: D500-01 API-form/key-position coverage and P02 live ordinal-ordering evidence on providers opting into the new behavior.
- Expert disposition: (b) incomplete finalization, pinned `{"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"}`. Reason: **mandatory proof unverified; no authorized continuation under r1** — not attempt exhaustion, not product infeasibility.
- Counters unchanged: N=1, r=1, n=1/3. No defect keys opened (non-acceptances are evidence insufficiency, not product defects).
- Candidate preserved as patch and rolled back: complete candidate diff (21 tracked modifications + 3 new files, 24 files) at `.pdca/issue-500/rv1/issue-500-candidate.patch` sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` (created via `git add -N` for the new files then `git diff`, intent-to-add entries removed, nothing staged); only the #500 product/test/docs paths rolled back (`git checkout --` the 21 tracked paths, 3 new files/dir removed); `git status --porcelain` shows no #500 product/test/docs change; `git apply --check .pdca/issue-500/rv1/issue-500-candidate.patch` exit 0 on the clean tree. HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged; no commit, no staging, no push, no issue closure; #500 stays open; no collection credit.
- Retrospective: report pinned via `report_ref.py` from pdca-check session `ses_d9dc956cdffeh3yaHC9KPWE6u4` (canonical pin `report-c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8.md` materialized byte-identically at `.pdca/issue-500/rv1/retrospective-report.md`; verify exit 0) — `{"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"}`; recorded by exact reference in §Lessons learned. Retrospective handoff had been packaged `{"path": ".pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md", "sha256": "54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153"}`.
- Handoff / next authorized action: none for this cycle under r1. Collection continuation suspended pending an explicit collection schedule decision (pdca-planner) per pdca-collection §Stale plan and schedule revision (issue-500 incomplete; remaining 9 items not executed).

## Lessons learned

Retrospective completed and recorded by exact reference (complete original pinned via `report_ref.py` from pdca-check session `ses_d9dc956cdffeh3yaHC9KPWE6u4`; canonical pin `report-c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8.md` materialized byte-identically at the named path; verify exit 0): `{"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"}`.

What worked: DO resumed after two recorded transport failures reusing existing work/logs without incrementing the attempt; the bounded re-gather produced named test results and a targeted outer-derived SQL probe closing specific gaps without changing the frozen candidate. Process lessons recorded in the report: D500-PROC-01 verification coverage (map executable results to API form × mode × key position; record live results or exact preflight diagnostics per required provider — test counts and dialect inventories are not behavioral coverage), D500-PROC-02 report retention (pin each raw CHECK report when it returns), D500-PROC-03 terminal handling (document the spent-allowance case with no diagnosed blocker/defect; keep CHECK rounds distinct from substantive attempts). Limits stated in the report: CHECK rounds 1–2 absent as complete reports and not reconstructed; no new verification or research performed. The retrospective creates no verdict, criteria result, counter, attempt or verification and does not change the terminal `incomplete` outcome. Completion signal: retrospective complete (persistence and ACT finalization are the executor's, done here).

## Revision history

none

## Defect history

none — no defect keys opened: the CHECK non-acceptances are evidence insufficiency (`unverified` D500-01, P02), not product defects.

## Changed files

- `.pdca/status/issue-500-1.md` → created this cycle (this record)
- `.pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md` → pinned item PLAN r1 (plan_state=ready)
- `src/nextorm.core/Expressions/Ordering/SortComparison.cs` → new (untracked) `SortComparison` enum
- `src/nextorm.core/Expressions/Ordering/Sorting.cs` → `Comparison` field/validation/copy-ctor
- `src/nextorm.core/DataContext/Sql/SqlBuilder.cs` → ordinal rendering (main/window/outer-derived), fail-closed refusal, positional resolution
- `src/nextorm.core/Builders/Entity/EntityBuilder.cs` → comparison overloads (expression/index/direction/nulls), window `Asc`/`Desc` overloads, cref de-link fix
- `src/nextorm.core/Builders/Repository/RepositoryExtensions.cs` → repository starters with comparison
- `src/nextorm.core/Builders/Repository/RepositoryExtensions.Query.cs` → full-combo starter with comparison
- `src/nextorm.core/Builders/Dml/Delete/DeleteBuilder.cs` → bounded-delete `OrderBy[Descending](key, comparison)`
- `src/nextorm.core/Query/Commands/QueryCommand.TResult.cs` → result-command comparison overloads; `ForLast()` preserves comparison
- `src/nextorm.core/Query/Commands/QueryCommand.Clone.cs`, `QueryCommand.QueryPreparer.cs` → window/sorting clone + plan-hash/equality threading
- `src/nextorm.core/Query/Planning/QueryPlanEqualityComparer.cs`, `src/nextorm.core/Expressions/Comparers/SortingExpressionPlanEqualityComparer.cs` → plan-cache separation
- `src/nextorm.core/Query/Windows/WindowDefinition.cs` → `NamedWindowOrderKey.Comparison`
- `src/nextorm.core/DataContext/InMemory/Ordering/InMemoryOrdering.cs` → in-memory ordinal comparer + refusals
- `src/nextorm.core/Visitors/Navigation/NavigationExpansion.cs` → copy-ctor rewrite preserving comparison
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Collections.cs` → rebind paths preserve comparison (incl. resume `BindJoinSort` fix)
- `src/nextorm.core/Query/Linq/NextormQueryProvider.Reprojection.cs`, `NextormQueryProvider.RowTerminals.cs` → rebind/reversal preserve comparison
- `src/nextorm.core/PublicAPI.Unshipped.txt` → +49 additive lines
- `tests/nextorm.core.tests/Ordering/Issue500SortComparisonTests.cs` → new (untracked), 8 facts
- `tests/nextorm.sqlite.tests/SqlGeneration/Ordering/Issue500OrdinalOrderingTests.cs` → new (untracked), 13 facts incl. live NOCASE
- `tests/nextorm.sqlite.tests/PlanCache/PlanKeyUniquenessTests.cs` → +7 rows only (existing-test additions)
- `docs/guide/06-sorting-and-paging.md`, `docs/ru/guide/06-sorting-and-paging.md` → SortComparison sections EN+RU
- `.pdca/issue-500/rv1/logs/*`, `.pdca/issue-500/rv1/check-brief-01.md` → DO evidence + CHECK brief (local, uncommitted)
- `.pdca/issue-500/rv1/regather/regather-01.md`, `.pdca/issue-500/rv1/regather/probe-outer-sql.txt`, `.pdca/issue-500/rv1/check-brief-02.md` → CHECK-directed re-gather evidence index, probe SQL capture, new CHECK brief (local, uncommitted; temporary probe test file created and deleted, candidate unchanged)
- `.pdca/status/issue-500-1.md`, `.pdca/status/collection-milestone-1.1.6.md` → modified in this dispatch only to record the third CHECK `not accepted` verdict, the `unverified` D500-01/P02 gaps and the pending mandatory expert review; no product files changed, nothing staged/committed
- `.pdca/issue-500/rv1/check-final-report.md` → final CHECK report pinned via `report_ref.py` from pdca-check session `ses_d9dd952a7ffehXvnihA0nLDTpc` (canonical pin `report-cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498.md` materialized byte-identically at this path; untracked, not staged)
- `.pdca/issue-500/rv1/escalation-report.md` → mandatory expert review report pinned via `report_ref.py` from pdca-escalate session `ses_d9dd6e9b2ffeAwu3pEpBDIpFW8` (canonical pin `report-6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9.md` materialized byte-identically at this path; untracked, not staged)
- `.pdca/issue-500/rv1/retrospective-brief-01.md`, `.pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md` → ACT-retrospective brief and handoff for issue-500 packaged via `check_handoff.py retrospective` (untracked, not staged)
- `.pdca/status/issue-500-1.md`, `.pdca/status/collection-milestone-1.1.6.md` → modified in this ACT-preparation dispatch (ACT started for terminal incomplete closure, retrospective pending; counters unchanged; no product files changed, nothing staged/committed, no issue closure, no patch/rollback)
- `.pdca/issue-500/rv1/retrospective-report.md` → ACT retrospective report for issue-500 pinned via `report_ref.py` from pdca-check session `ses_d9dc956cdffeh3yaHC9KPWE6u4` (canonical pin `report-c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8.md` materialized byte-identically at this path; sha256 `c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8`, verified exit 0; untracked, not staged)
- `.pdca/issue-500/rv1/issue-500-candidate.patch` → preserved complete #500 candidate diff (21 tracked modifications + 3 new files, 24 files; sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92`; untracked, not staged); the 21 tracked product/test/docs paths rolled back and the 3 new files removed per the collection one-group incomplete rule (`git apply --check` exit 0 on the clean tree)

## Git state

- status path: `.pdca/status/issue-500-1.md` — created this cycle · untracked (durable on disk, not committed), not staged, pending commit
- baseline: branch `1.1.6` at `148b0430db1742c8281915aff608e0f1f5536f1b` (creation); candidate HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` (#499 accepted); this item's 24 product/test/docs artefacts uncommitted and unstaged (21 modified + 3 new, listed under §Changed files) — no staging, commit or push in DO; commit only in ACT after CHECK PASS
- в этом диспетче (запись третьего CHECK): без staging, без commit, без push; продуктовые файлы не изменялись; candidate unchanged at HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted #500 changes; no PASS, no issue closure
- в этом ACT-preparation диспетче: final CHECK pin, escalation pin, retrospective brief/handoff and item ACT-start record created above, untracked, not staged, pending commit; без staging, без commit, без push, без закрытия issue, без patch/rollback; продуктовые файлы не изменялись (candidate preserved unchanged at HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` + uncommitted #500 changes); ACT not finalized (incomplete pending retrospective), item stays in-progress, #500 open, no collection credit
- в диспетче ACT finalization issue-500: retrospective pin and candidate patch created above, untracked, not staged, pending commit; patch sha256 `7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92` (intent-to-add entries removed, `git diff --cached` empty); only #500 product/test/docs paths rolled back (21 tracked paths checked out, 3 new files removed); `git status --porcelain` shows no #500 product/test/docs change and `git apply --check` exit 0; без staging, без commit, без push, без закрытия issue; HEAD `249b4eeb5d3d1428cba94720fe9d94b01befbc4a` unchanged; ACT finalized terminal `incomplete`, #500 open, no collection credit; `.pdca/**` not touched by the rollback

## Progress log

2026-12-10T19:16:05Z | PLAN | revision r1 | attempt n=0/3 | PLAN persisted; plan_state=ready; PLAN→DO boundary reached (DO not started) | plan_ref: .pdca/collection-milestone-1.1.6/rv1/items/issue-500/plan.md@sha256:1de10c6312c2a8f92998a723ab35e47d5f00fd914a542fff3fe5e8afdca6d9fe
2026-12-10T22:16:26Z | DO | revision r1 | attempt n=1/3 | DO started | evidence_root: .pdca/issue-500/rv1/
2026-12-10T22:41:40Z | DO | revision r1 | attempt n=1/3 | DO resumed after two host transport failures (same assignment, counters unchanged); existing candidate/logs reconciled and reused, cref + BindJoinSort fixes, docs EN+RU added, CRLF freeze | logs: build-core-3.log, test-sqlite-issue500-02.log, test-core-issue500-02.log
2026-12-10T22:41:40Z | DO | revision r1 | attempt n=1/3 | DO candidate complete; handed to CHECK (no verdict) | final: build-core-4.log EXIT=0 0/0; test-sqlite-final-01.log 31/31; test-core-final-01.log 8/8; brief: .pdca/issue-500/rv1/check-brief-01.md
2026-12-10T22:42:17Z | DO | revision r1 | attempt n=1/3 | CHECK handoff packaged (candidate mode, coder+dotnet overlay sections) | {"path": ".pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md", "sha256": "1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0"}
2026-12-10T22:45:18Z | DO | revision r1 | attempt n=1/3 | CHECK-directed evidence re-gather started (same frozen candidate; counters unchanged; no product change) | evidence: .pdca/issue-500/rv1/regather/regather-01.md
2026-12-10T22:49:31Z | DO | revision r1 | attempt n=1/3 | Re-gather complete: named-ID Detailed runs 13/13 + 8/8 + PlanKey 18/18 EXIT=0; outer-derived probe 1/1 EXIT=0 (probe deleted, candidate re-verified 21 modified/816/46 + 3 new); docs observed EN+RU in place; compatibility additive-only | logs: rg-test-sqlite-issue500-01.log, rg-test-core-issue500-01.log, rg-test-sqlite-plankey-01.log, rg-test-sqlite-outerprobe-02.log; sql: regather/probe-outer-sql.txt
2026-12-10T22:49:31Z | DO | revision r1 | attempt n=1/3 | New CHECK handoff packaged (re-gather round; candidate mode, coder+dotnet overlay sections) | {"path": ".pdca/issue-500/rv1/check-611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96.md", "sha256": "611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96"}
2026-12-10T22:53:55Z | CHECK | revision r1 | attempt n=1/3 | Third CHECK verdict recorded: not accepted (round 3, r=1, N=1, n=1/3 unchanged); D500-01 and P02 unverified; r1 evidence re-gather allowance spent, no second gather permitted; no implementation defect, no criteria/contract defect, no diagnosed resource failure; no PASS, no commit, no issue closure; item stays in-progress | .pdca/issue-500/rv1/check-1c2b94a835e7533cd9099454599d7b9be2fd9a9a33e7695dc4687a99c4aa6ff0.md .pdca/issue-500/rv1/check-611a8c1617d40e1f940d309cdc609c8f1396880f4bd9c04027e4077318e7ed96.md .pdca/issue-500/rv1/regather/regather-01.md .pdca/issue-500/rv1/regather/probe-outer-sql.txt
2026-12-10T22:53:55Z | CHECK | revision r1 | attempt n=1/3 | Escalation pending: mandatory pdca-escalate expert review before any fourth CHECK/attempt (driver has dispatched it); no defect keys opened | .pdca/status/issue-500-1.md
2026-12-10T23:07:04Z | ACT | revision r1 | attempt n=1/3 | ACT started for a terminal incomplete closure after mandatory expert review: final CHECK not accepted (round 3, r=1, N=1, n=1/3 unchanged) pinned {"path": ".pdca/issue-500/rv1/check-final-report.md", "sha256": "cf2d3b3609d031f5e1b8656ce5b30fe605643ea76f68aa5e7f19937862dec498"}; expert disposition (b) incomplete finalization pinned {"path": ".pdca/issue-500/rv1/escalation-report.md", "sha256": "6aa1a92b0987fd207a60757f1272a5e6baabae4648a7c776425826e611392bb9"} — reason: mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility); counters unchanged; ACT incomplete pending retrospective, retrospective handoff packaged {"path": ".pdca/issue-500/rv1/check-54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153.md", "sha256": "54b864902ee67360d01372e326e697c8f7428ac8881e5d328c015e8a4f4f8153"}; candidate preserved uncommitted, #500 open, no collection credit, no patch/rollback, no staging/commit/push/issue closure; item stays in-progress until ACT finalization | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/retrospective-brief-01.md
2026-12-10T23:10:13Z | ACT | revision r1 | attempt n=1/3 | ACT finalized terminal incomplete (record completed, outcome incomplete; counters N=1 r=1 n=1/3 unchanged): reason mandatory proof unverified; no authorized continuation under r1 (not attempt exhaustion or product infeasibility); retrospective pinned {"path": ".pdca/issue-500/rv1/retrospective-report.md", "sha256": "c67dac62e4d42b6907402cfaa02eae0fe791149afb780c1254ac05f82984b9f8"} (verify exit 0); candidate preserved as patch {"path": ".pdca/issue-500/rv1/issue-500-candidate.patch", "sha256": "7017d9db2c3fb03851a5000cce365e3f30f2bfabea3a893c82a413bd8b8e3e92"} (24 files, intent-to-add removed), #500 product/test/docs paths rolled back, git status clean of #500 product changes, git apply --check exit 0; no staging/commit/push/issue closure, #500 open, no collection credit, no PASS, no done; collection continuation suspended pending explicit pdca-planner schedule decision | .pdca/status/issue-500-1.md .pdca/issue-500/rv1/retrospective-report.md .pdca/issue-500/rv1/issue-500-candidate.patch
