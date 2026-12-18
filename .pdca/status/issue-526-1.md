# Cycle status: issue-526 / cycle 1

## Current state

- task: `issue-526` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `collection milestone-1.1.7-r2 item issue-526: optional --factory with automatic design-time factory discovery in nextorm-migrate` · status path: `.pdca/status/issue-526-1.md`
- goal: make `--factory` optional for `nextorm-migrate` generation and check modes by selecting the single eligible design-time factory from the specified assembly, keeping `--assembly` required and explicit selection intact — the §PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `collection milestone-1.1.7-r2 item issue-526` · context refs: `.pdca/issue-526/rv1/item-plan.md`, `.pdca/issue-526/rv1/`, worktree branch `collection/milestone-1.1.7-r2/task-526`, anchor `0598d42cdd71118052ece984eb80a5407c21f10c`
- criteria: `A526, I526-AC1..AC5, I526-D1..D5` — exact text in §PLAN record `r1` (source: `.pdca/issue-526/rv1/item-plan.md`), not retyped here

## Original task

pdca по всем ОТКРЫТЫМ задачам в майлстоне 1.1.7 (без 459) автономно автокомит в отдельном воктри

Item criterion A526:
«`--assembly` остаётся обязательным. Действительный явный `--factory` по-прежнему работает. Без него CLI выбирает единственную подходящую design-time factory только из указанной сборки. При отсутствии кандидата или неоднозначности выбор завершается ошибкой без записи файлов; диагностика неоднозначности детерминирована.»

Compatibility: `backward-compatible`; baseline `tests/**` at anchor `0598d42cdd71118052ece984eb80a5407c21f10c`; no explicit consent to change existing tests; coverage is added without weakening existing assertions.

## PLAN record

### r1

Complete frozen plan: `.pdca/issue-526/rv1/item-plan.md` (sha256 `6ea59d6b81a9646b97e5832d03638731e268b9a12eb80603692a3ccfcb153425`).

## Approval record

`not applicable: autonomous mode`

## DO result

- DO report: `.pdca/issue-526/rv1/do-report-r1-n1.md` (candidate ready for CHECK; no verdict issued).
- Candidate: `.pdca/issue-526/rv1/attempts/1/candidate.diff` (sha256 `9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6`); untracked new files and per-file sha256: `.pdca/issue-526/rv1/attempts/1/untracked-files.txt`, `.pdca/issue-526/rv1/attempts/1/untracked-sha256.txt`; candidate remains uncommitted on branch `collection/milestone-1.1.7-r2/task-526` at anchor `0598d42cdd71118052ece984eb80a5407c21f10c`.
- Unit state: single item unit U1 (optional `--factory` auto-discovery, help/readme, EN/RU docs, isolated fixture tests) — implemented, candidate ready for CHECK. Criteria implementation status: `A526`, `I526-AC1..AC5`, `I526-D1..D5` implemented with proof pointers in the DO report; proof and verdict belong to independent CHECK. Blockers: none. Unfinished within item scope: none; CHECK dispatch/pending verdict remains.
- Evidence (all logs under `.pdca/issue-526/rv1/attempts/1/`):
  - red build `red-build-01.log`: argv `python3 tools/dotnet-capped.py build tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj -c Debug`; exit 0; 0 warnings, 0 errors.
  - red tests `red-tests-01.log`: argv `python3 tools/dotnet-capped.py test tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj -c Debug --no-build --filter FullyQualifiedName~FactoryDiscoveryTests`; exit 2; total 8, failed 6, succeeded 2, skipped 0.
  - build iterations: `green-build-01.log` exit 1 (CS0133 fixed), `green-build-02.log` exit 1 (xUnit1051 fixed); final `green-build-03.log` argv `python3 tools/dotnet-capped.py build tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj -c Debug`; exit 0; 0 warnings, 0 errors.
  - tests: `green-tests-01.log` exit 1 wrapper memory refusal (`MemAvailable: 1895128 kB`, no tests executed); final `green-tests-02.log` argv `python3 tools/dotnet-capped.py test tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj -c Debug --no-build`; exit 0; total 22, failed 0, succeeded 22, skipped 0 (13 baseline + 9 new).
  - `crlf-check.log`: all touched candidate files CRLF (`lf_only=0`), baseline `MigrationToolTests.cs` diff empty, anchor HEAD recorded.
  - docs verified by reading/search only (EN/RU migration guides, package README, help test); no DocFX run.

### DO evidence-only re-gather round 1 — no attempt increment, n=1/3 unchanged, candidate frozen

- Evidence-only re-gather after CHECK → DO for missing evidence only; no product/test edits, no attempt increment, no commit, no issue mutation, candidate frozen.
- Candidate identity unchanged before/after: `.pdca/issue-526/rv1/attempts/1/regather1/00-candidate-identity.md` (`00-identity-before.log`, `00-identity-after.log`); `candidate.diff` sha256 `9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6`; tracked diff matches candidate.diff; untracked candidate file hashes match `untracked-sha256.txt`; git status/untracked list unchanged.
- Action `526-cli-case-oracles` (A526, I526-AC2..AC4, I526-D1..D5): `.pdca/issue-526/rv1/attempts/1/regather1/01-cli-case-oracles.md` (assertion-condition map + matrix-gap pointers). Per-case run on final test DLL: argv `python3 tools/dotnet-capped.py tests/nextorm.migrations.tool.tests/bin/linux/Debug/net11.0/nextorm.migrations.tool.tests.dll -noColor -reporter verbose -result-trx .pdca/issue-526/rv1/attempts/1/regather1/trx/regather1-tests.trx`; exit 0; Total 22, Errors 0, Failed 0, Skipped 0, Not Run 0; log `01-green-tests-verbose-03.log`; TRX `trx/regather1-tests.trx` sha256 `1813fd6b2a70d316aecd50af881ddef4a9c0e3c616c80ffb8025296ea87529d8`; executed-case list `02-trx-executed-cases.tsv` (13 baseline + 9 new, all Passed). Direct CLI probes `01-cli-probes-02.log`: missing-assembly exit 1; zero-1/zero-2 exit 1 byte-identical stderr; multiple-1/multiple-2 exit 1 sorted full names + `--factory` hint byte-identical stderr; throwing-generate/throwing-check exit 1; invalid-image exit 1. Preserved failed runs: `01-green-tests-trx-01.log` exit 5 total 0; `01-green-tests-verbose-02.log` exit 5 total 0; `01-cli-probes.log` and `03-cli-help.log` wrapper memory refusal exit 1, retried in `01-cli-probes-02.log` / `03-cli-help-02.log`.
- Action `526-baseline-compat` (I526-AC4, I526-D5): `.pdca/issue-526/rv1/attempts/1/regather1/02-baseline-compat.md` + `02-baseline-git-diff.log`. tests/** vs anchor `0598d42c`: only `tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj` tracked modified (+5 lines: CPM `Microsoft.CodeAnalysis.CSharp` PackageReference + 4 fixture ProjectReferences); no deletions; 11 untracked additive test/fixture files; no Directory.Build.props/Directory.Packages.props/tests/Directory.Build.props/global.json diff (CPM version 5.9.0 existing at anchor); `MigrationToolTests.cs` diff empty and CRLF-normalized content identical; baseline 13 cases all Passed, added 9 cases all Passed in TRX.
- Action `526-doc-observation` (I526-AC5): `.pdca/issue-526/rv1/attempts/1/regather1/03-doc-observation.md` + `03-cli-help-02.log` (built tool `--help` exit 0 exact output) + `03-doc-wording-search.log` (README/EN/RU quotes with line numbers; anchor pages only, no #525 pages/claims; no premature “implemented before merged” wording in added lines; no DocFX run).
- Recheck handoff published: `.pdca/issue-526/rv1/check-handoff-r1-n1-recheck1.md` (sha256 `de3dd9e2f73fa4b00d1b1ee0997de779c83e1c9d3023875b741e03660b4c2007`); no verdict issued by DO.

### DO evidence-only re-gather round 2 — no attempt increment, n=1/3 unchanged, candidate frozen

- Evidence-only re-gather after CHECK recheck 1 → DO for missing evidence only (gaps only, no confirmed product defect); no product/test edits, no attempt increment, no commit, no issue mutation, candidate frozen.
- Candidate identity unchanged before/after: `.pdca/issue-526/rv1/attempts/1/regather2/00-candidate-identity.md` (`00-identity-before.log`, `00-identity-after.log`, `00-identity-compare.log`); `candidate.diff` sha256 `9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6`; untracked sha256 11/11 OK; git status 17 lines identical; tracked diff matches candidate.diff; built artifact hashes identical.
- Action `526-cli-case-oracles` (A526, I526-AC2, I526-D3, I526-D4): `.pdca/issue-526/rv1/attempts/1/regather2/01-cli-case-oracles-round2.md`; probe sources/compiles/manifest under `regather2/probes/`; scratch root `/tmp/nextorm-526-regather2/r2-20261214T185111Z` outside repo product tree; tool DLL sha256 `ea749efa044a6f910c14d8a19511ddcd881d8c50de5dc261acc2094d57fdce63`; all CLI probes via `python3 tools/dotnet-capped.py`.
  - Obs 1 filesystem before/after at refusal: `regather2/01-fs-refusal-zero-fixture-none.log`, `01-fs-refusal-zero-probe.log`, `01-fs-refusal-assembly-load.log`, `01-fs-refusal-type-load-broken.log` — all exit 1, stdout empty, case snapshot `entry_count=0` before/after, migration/snapshot dirs absent; diagnostics zero requirements / `Bad IL format` / `Failed to load types from assembly ... MissingDependency`.
  - Obs 2 in-sync `--check` no-write: `regather2/02-check-in-sync-no-write.log` (preserved `-01.log`: harness label/unset-var bug, measured output identical) — generation exit 0; `--check` exit 0 stdout `No schema changes: the model matches the latest snapshot.`; before/after manifest identical; SQL sha256 `61ce81f0a14d8a585f493aa986939edb679f247e64984544b63a57c9cb8b9e94` size 90 and snapshot sha256 `9c1a5c9cf2a07cc6405d3bca3edb99bc26fc194aae79a957bcec00ee2df77eff` size 137, bytes and `mtime_full` identical; `content_hashes_identical=yes`.
  - Obs 3 direct lookup vs discovery, invalid explicit name: `regather2/03-explicit-invalid-direct-lookup.log` — probe_partial assembly, exit 1, stderr `Factory type 'Does.Not.Exist.ProbeFactory' was not found in '.../probe_partial.dll'.`, no type-load/selection text; control `regather2/04-partial-type-load-refusal.log` gives `Failed to load types from assembly ...` on same assembly; observer `regather2/04-observer-gettypes-03.log` shows GetTypes throws `ReflectionTypeLoadException` while `ex.Types` contains eligible `PartialGoodFactory`.
  - Obs 4 partial type-load refusal with available eligible candidate: `regather2/04-partial-type-load-refusal.log` — exit 1, stdout empty, stderr load error, case snapshot empty before/after, dirs absent; ancillary `regather2/04-partial-explicit-valid-candidate.log` — same candidate explicit `--factory Regather2.PartialProbe.PartialGoodFactory` exit 0 generates pair in separate scratch case; no silent selection.
- Action `526-doc-observation` (I526-AC5) round 2: `.pdca/issue-526/rv1/attempts/1/regather2/02-doc-coordination-525.md` + `02-doc-coordination-525-raw.log` + `02-doc-coordination-525-index-diff.log`: #525 OPEN, mergedAt null, baseRefName `1.1.7`, headRefName `docs/migrations-user-guide`, URL `https://github.com/AlexeyShirshov/nextorm/pull/525`, scope body verbatim recorded; README absent from #525 file list (no overlap); `docs/migrations/index.md` and `docs/ru/migrations/index.md` modified by both (#525 full-file rewrite `+20/-353`, `+20/-360` vs #526 anchor-page CLI hunks); ownership facts recorded (candidate anchor-page factual wording vs #525 restructure); unmerged #525 pages absent from worktree; no pre-merge claims; gh read-only.
- Recheck handoff published: `.pdca/issue-526/rv1/check-handoff-r1-n1-recheck2.md` (sha256 `c74f9fc96a38724311a14363435210bd85255ecb7284f63e9c417562857b15aa`); no verdict issued by DO.
## CHECK record

- Previous CHECK report (round 1): verdict `not accepted`; route `CHECK → DO` for missing evidence only; candidate has NO confirmed defect. Criteria matrix: `I526-AC1` met; `unverified`: A526, I526-AC2, I526-AC3, I526-AC4, I526-AC5, I526-D1..I526-D5. Verification limits/findings: evidence gaps only; no candidate defect confirmed. Re-gather actions (round 1, stable IDs): `526-cli-case-oracles` (A526, I526-AC2..AC4, I526-D1..D5), `526-baseline-compat` (I526-AC4, I526-D5), `526-doc-observation` (I526-AC5).
- Complete previous CHECK report preserved as supplied: `.pdca/issue-526/rv1/check-report-r1-n1-round1.md` (sha256 `721098cdd8eb091153ad33a9f2ea2acb2fdd530c1c4808795fa4997570dfc726`).
- Host basis for distinct producer and judge models: driver-supplied independent roles (`pdca-executor` producer on cheap-tier host binding; separate `pdca-check` judge dispatched by driver).
- Evidence-only re-gather — no attempt increment, n=1/3 unchanged, candidate frozen.

- Previous CHECK report (recheck 1): verdict `not accepted`; route `CHECK → DO`; gaps only, no confirmed product defect (source: driver brief for evidence-only re-gather round 2; no separate full recheck1 report file supplied). Remaining round-2 observations required: action `526-cli-case-oracles`: (1) filesystem before/after at refusal for ZERO/ASSEMBLY-LOAD/TYPE-LOAD, (2) no-write for in-sync `--check` content hashes+mtimes, (3) direct lookup vs discovery for invalid explicit name, (4) partial type-load refusal with available eligible candidate; action `526-doc-observation`: (5) #525 coordination scope via read-only gh pr view compared with README + EN/RU migration index pages. Round-2 result: `.pdca/issue-526/rv1/attempts/1/regather2/`; counters unchanged n=1/3; candidate frozen. Previous round-1 report remains preserved at `.pdca/issue-526/rv1/check-report-r1-n1-round1.md`.
- Final CHECK report (round 2 / recheck 2): verdict `accepted`; route `CHECK → ACT`; counters `N=1, r=1, n=1/3`; all 11 criteria `met` (`A526`, `I526-AC1..AC5`, `I526-D1..D5`); both round-2 actions closed; no re-gather needed. Criteria assessed against `.pdca/issue-526/rv1/item-plan.md:7–22` and original task in status: covered, no contradiction, judgeable. Findings: (1) confirmed — target regression fixed (anchor red filtered run exit 2 `red-tests-01.log:17–29`; final DLL unfiltered run exit 0, 22/22 passed, skipped 0 `regather1/01-green-tests-verbose-03.log`; round 2 added targeted CLI runs, not a suite repeat); (2) confirmed — integration overlap with #525 (open PR #525 new scenario pages still mark `--factory` `Required`; before #525 integration its verified #526 description must be carried there; verdict does not accept combined docs nor confirm conflict resolution permissions), not a #526 defect; (3) Limit — only frozen #526 candidate accepted; live DB/performance/coverage/mutation/DocFX not required for this factory-selection change; no open criterion gaps; result formalization belongs to ACT. Independence basis confirmed by driver (`pdca-executor` producer vs separate `pdca-check` judge). Checked-candidate identity confirmed unchanged at ACT entry (`.pdca/issue-526/rv1/act-identity-r1-n1.log`: HEAD `0598d42cdd71118052ece984eb80a5407c21f10c`, branch `collection/milestone-1.1.7-r2/task-526`, candidate.diff sha256 `9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6`, untracked 11/11 OK, `git status --porcelain -uall` 17 lines, `candidate_identity_unchanged=yes`).
- Complete final CHECK report preserved verbatim: `.pdca/issue-526/rv1/check-report-r1-n1-round2.md` (sha256 `94e82bbec1c5a5cdf46910da5fb48a50e2bd4aa542074f11a371bd70f4f759df`).
## ACT record

- Outcome: `accepted` (determined by CHECK round 2; `CHECK → ACT`), `issue-526`, `N=1, r=1, n=1/3`.
- Accepted result: `--factory` optional for `nextorm-migrate` generation and `--check` with automatic selection of the single eligible design-time factory from the explicitly supplied `--assembly`; explicit `--factory` behavior preserved; deterministic zero/multiple diagnostics without file writes; tests, help, README and EN/RU migration guides updated. Per-criterion matrix: all 11 `met` — exact matrix in `.pdca/issue-526/rv1/check-report-r1-n1-round2.md` (not retranscribed).
- Completed work: accepted frozen candidate identity confirmed unchanged before ACT (`act-identity-r1-n1.log`: HEAD anchor `0598d42cdd71118052ece984eb80a5407c21f10c`, branch `collection/milestone-1.1.7-r2/task-526`, `candidate.diff` sha256 `9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6`, 11 untracked files sha256 manifest unchanged) and auto-committed as `df0784aff39548ededd60ab359b5c033fdfbe701` on `collection/milestone-1.1.7-r2/task-526` (17 files changed, 721 insertions(+), 37 deletions(-); accepted candidate files + `docs/specs/design/D526-pdca-process-defects.md`); `collection/milestone-1.1.7-r2/group-1` fast-forwarded `0598d42c` → `df0784af`. Issue #526 closed (`CLOSED`, `COMPLETED`, `closedAt` 2026-12-14T19:15:35Z; read back via `gh issue view`). Retrospective recorded verbatim and complete. No push.
- Evidence pointers: `.pdca/issue-526/rv1/item-plan.md`; `.pdca/issue-526/rv1/do-report-r1-n1.md`; §CHECK record above; `.pdca/issue-526/rv1/attempts/1/` (including `regather1/`, `regather2/`); `.pdca/issue-526/rv1/check-report-r1-n1-round2.md`; `.pdca/issue-526/rv1/retrospective-report.md`; `docs/specs/design/D526-pdca-process-defects.md`.
- Findings/limits: target regression confirmed fixed; #525 documentation integration overlap confirmed not a #526 defect (before #525 integration its verified #526 description must be carried there); only frozen #526 candidate accepted; live DB/performance/coverage/mutation/DocFX not required; no open criterion gaps.
- Remaining work: none (`unmet`: none; `unverified`: none). Closure done: commit, group ref fast-forward, issue closure, retrospective recorded.
- Limitations: retrospective findings and limits apply as recorded (`I526-PD-EVIDENCE`, `I526-PD-RAW-REPORT`, `I526-PD-WORKTREE-DISPATCH`); process-defect spec records them; no new verification or product edit in ACT.
- Handoff: item closed; next authorized action is the G1 lane queue head `issue-527` (not started here).

## Lessons learned

Complete raw retrospective report, persisted verbatim (CRLF): `.pdca/issue-526/rv1/retrospective-report.md` (sha256 `7cc0ea990d86deb6493047d54cf8f3d0462f1db833437e389f3a24b24f412bd4`); `mode: retrospective`; completion signal `retrospective complete`. Contents: what worked; findings `I526-PD-EVIDENCE`, `I526-PD-RAW-REPORT`, `I526-PD-WORKTREE-DISPATCH`; lessons 1–3; limits. No new closure blockers; accepted outcome unchanged; no new verdict, counter or attempt.

## Revision history

`none`

## Defect history

- `I526-PD-EVIDENCE` | r1/n1 | fixes 0 | incomplete evidence handoff; two evidence-only re-gathers on frozen candidate without attempt; `.pdca/status/issue-526-1.md:46–75`; `.pdca/issue-526/rv1/do-report-r1-n1.md:53–73` | no recurrence/escalation recorded; closed in ACT; [D526](../../docs/specs/design/D526-pdca-process-defects.md)
- `I526-PD-RAW-REPORT` | r1/n1 | fixes 0 | interim recheck1 report absent, driver summary only; `.pdca/status/issue-526-1.md:66–75,131–139` | loss point unknown; no recurrence/escalation recorded; [D526](../../docs/specs/design/D526-pdca-process-defects.md)
- `I526-PD-WORKTREE-DISPATCH` | r1/n1 | fixes 0 | `external_directory` refusal on handoff read; session context outside worktree; `.pdca/issue-526/rv1/retrospective-handoff.md:104` | reading blocker resolved; no recurrence/escalation recorded; [D526](../../docs/specs/design/D526-pdca-process-defects.md)

## Changed files

Task-owned candidate artefacts:
- `src/nextorm.migrations.tool/MigrationToolRunner.cs` → optional `--factory`, isolated-assembly discovery/selection with deterministic diagnostics, load/error handling before directory creation, expanded help; explicit path preserved.
- `src/nextorm.migrations.tool/readme.md` → automatic discovery, explicit selection, multiple migration sets, `--check` guidance.
- `docs/migrations/index.md` → EN migration guide CLI sections (options, workflow, exit codes, CI, multiple migration sets).
- `docs/ru/migrations/index.md` → RU mirror of the CLI guidance.
- `tests/nextorm.migrations.tool.tests/nextorm.migrations.tool.tests.csproj` → fixture project references and CPM-pinned `Microsoft.CodeAnalysis.CSharp` reference for the runtime-compiled type-load fixture.
- `tests/nextorm.migrations.tool.tests/FactoryDiscoveryTests.cs` → new isolated-boundary discovery/selection/error/help tests.
- `tests/nextorm.migrations.tool.fixtures/{Single,Multiple,None,Throwing}/...` → isolated fixture assemblies (eligible, ineligible, ambiguous/throwing, dependency case).

Evidence-only re-gather round 1 (bookkeeping only, not product candidate): `.pdca/issue-526/rv1/attempts/1/regather1/**`, `.pdca/issue-526/rv1/check-report-r1-n1-round1.md`, `.pdca/issue-526/rv1/check-handoff-r1-n1-recheck1.md`, and this status file; no product/test files edited, no attempt increment.

Evidence-only re-gather round 2 (bookkeeping only, not product candidate): `.pdca/issue-526/rv1/attempts/1/regather2/**`, `.pdca/issue-526/rv1/check-handoff-r1-n1-recheck2.md`, and this status file; no product/test files edited, no attempt increment.

ACT preparation bookkeeping (not product candidate): `.pdca/issue-526/rv1/check-report-r1-n1-round2.md`, `.pdca/issue-526/rv1/retrospective-handoff.md`, `.pdca/issue-526/rv1/act-identity-r1-n1.log`, and this status file; no product/test edits, no commit.
- `docs/specs/design/D526-pdca-process-defects.md` → internal process-defect spec for `I526-PD-EVIDENCE`, `I526-PD-RAW-REPORT`, `I526-PD-WORKTREE-DISPATCH` (committed with the accepted candidate).
- `.pdca/issue-526/rv1/retrospective-report.md` → complete raw retrospective report persisted verbatim (CRLF; sha256 `7cc0ea990d86deb6493047d54cf8f3d0462f1db833437e389f3a24b24f412bd4`; gitignored evidence).
- `.pdca/status/issue-526-1.md` → ACT closure bookkeeping (final ACT record, Lessons learned reference, Defect history, Changed files, Git state, progress log; untracked, not committed).
## Git state

`status path: .pdca/status/issue-526-1.md — created this cycle · untracked on disk (not staged)` — branch `collection/milestone-1.1.7-r2/task-526` at anchor `0598d42cdd71118052ece984eb80a5407c21f10c`. Task-owned changes remain uncommitted (not staged); no commit or push in DO. `.pdca/issue-526/**` evidence is gitignored; `.gitignore:78`. Affirmative autocommit authorization: original task `автономно автокомит` and collection `milestone-1.1.7-r2` autonomous Git mode; scope: accepted task candidate after independent CHECK (commit due in ACT, not in DO; push never). Touched-file ledger is the candidate list above plus untracked fixture/test files; baseline `MigrationToolTests.cs` unchanged; no other product/test files changed. Evidence-only re-gather round 1: no git add/stage/commit/push or branch change; candidate tracked/untracked state and hashes unchanged (`regather1/00-candidate-identity.md`); status file modified as sole-writer bookkeeping.
 Evidence-only re-gather round 2: no git add/stage/commit/push or branch change; candidate tracked/untracked state and hashes unchanged (`regather2/00-candidate-identity.md`); probes in scratch `/tmp/nextorm-526-regather2/`; status modified as sole-writer bookkeeping; gh #525 commands read-only.
 ACT preparation (accepted outcome recorded; retrospective pending): no git add/stage/commit/push or branch change; checked-candidate identity unchanged (`act-identity-r1-n1.log`: HEAD anchor, candidate.diff sha same, untracked 11/11 OK, status 17 lines); no issue mutation; status/evidence bookkeeping only; authorized ACT commit remains due after retrospective closure.
 ACT closure: accepted candidate committed once as `df0784aff39548ededd60ab359b5c033fdfbe701` — `#526 nextorm-migrate: optional --factory with design-time factory discovery`; `git show --stat`: 17 files changed, 721 insertions(+), 37 deletions(-), including `docs/specs/design/D526-pdca-process-defects.md`; explicit paths only (16 accepted candidate product/test/docs files + process spec); `.pdca/**` not staged; no push.
 ACT closure refs: `collection/milestone-1.1.7-r2/task-526` = `df0784aff39548ededd60ab359b5c033fdfbe701`; `collection/milestone-1.1.7-r2/group-1` fast-forwarded `0598d42cdd71118052ece984eb80a5407c21f10c` → `df0784aff39548ededd60ab359b5c033fdfbe701` (ff-only, no force); group-1 worktree checked out on `collection/milestone-1.1.7-r2/group-1`.
 ACT closure issue: #526 `state=CLOSED`, `stateReason=COMPLETED`, `closedAt=2026-12-14T19:15:35Z` (read back via `gh issue view 526 --json state,stateReason,closedAt`); closure comment posted.
 `.pdca` status tracking: `.pdca/status/issue-526-1.md` untracked (not ignored; `.gitignore` unignores `/.pdca/status/`); `.pdca/issue-526/rv1/**` gitignored (`.gitignore:78`); nothing else staged or left modified.
## Progress log

2026-12-14T17:12:00Z | PLAN | revision r1 | attempt n1 | plan ready | .pdca/issue-526/rv1/item-plan.md
2026-12-14T17:12:58Z | DO | revision r1 | attempt n1 | DO started | worktree branch collection/milestone-1.1.7-r2/task-526 at 0598d42c
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | Notice: transport retry resumed same attempt n1; prior dispatch failed with rate_limit_error before DO start | no new attempt; status created fresh
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | red receipt: new FactoryDiscoveryTests fail against anchor implementation | .pdca/issue-526/rv1/attempts/1/red-tests-01.log (exit 2; total 8, failed 6, succeeded 2, skipped 0; red-build-01.log exit 0)
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | build failed CS0133 then xUnit1051; fixes applied | green-build-01.log exit 1; green-build-02.log exit 1
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | final build passed | .pdca/issue-526/rv1/attempts/1/green-build-03.log (exit 0; 0 warnings, 0 errors)
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | test run refused before start (memory) | .pdca/issue-526/rv1/attempts/1/green-tests-01.log (exit 1; no tests executed)
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | tests passed on final candidate | .pdca/issue-526/rv1/attempts/1/green-tests-02.log (exit 0; total 22, failed 0, succeeded 22, skipped 0)
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | candidate frozen; CRLF/baseline ledger verified; DO report published | candidate.diff sha256 9b190d2077149863f9ad0aa052baf080b396b2ec5d924a9c2bc59344d9bfc5b6; crlf-check.log; .pdca/issue-526/rv1/do-report-r1-n1.md
2026-12-14T17:23:41Z | DO | revision r1 | attempt n1 | candidate ready for CHECK; handoff published; no verdict | .pdca/issue-526/rv1/check-handoff-r1-n1.md (sha256 a4705f4cf2fa00b0467a667e838bf12efd09d93e0dc4dee8979cfa8628742202)
2026-12-14T18:27:54Z | CHECK | revision r1 | attempt n1 | previous CHECK report recorded: not accepted; evidence gaps only; candidate has no confirmed defect; I526-AC1 met, A526/I526-AC2..AC5/I526-D1..D5 unverified; route CHECK→DO evidence-only re-gather round 1 | .pdca/issue-526/rv1/check-report-r1-n1-round1.md (sha256 721098cdd8eb091153ad33a9f2ea2acb2fdd530c1c4808795fa4997570dfc726)
2026-12-14T18:27:54Z | DO | revision r1 | attempt n1 | evidence-only re-gather round 1 started; no attempt increment, n=1/3 unchanged, candidate frozen | actions 526-cli-case-oracles, 526-baseline-compat, 526-doc-observation
2026-12-14T18:27:54Z | DO | revision r1 | attempt n1 | evidence-only re-gather round 1 completed; candidate identity unchanged; no product/test edits, no commit, no issue mutation | .pdca/issue-526/rv1/attempts/1/regather1/01-cli-case-oracles.md + 02-baseline-compat.md + 03-doc-observation.md; TRX 22/22 Passed (exit 0); probes exit 1 expected; baseline 13/13 + new 9/9 Passed
2026-12-14T18:27:54Z | DO | revision r1 | attempt n1 | recheck handoff published; no verdict | .pdca/issue-526/rv1/check-handoff-r1-n1-recheck1.md (sha256 de3dd9e2f73fa4b00d1b1ee0997de779c83e1c9d3023875b741e03660b4c2007)
2026-12-14T19:03:16Z | CHECK | revision r1 | attempt n1 | previous CHECK recheck1 report recorded: not accepted; route CHECK→DO; gaps only; no confirmed product defect; counters n=1/3 unchanged | source: driver brief for evidence-only re-gather round 2 (no separate full report file supplied); actions 526-cli-case-oracles (obs 1-4), 526-doc-observation (obs 5)
2026-12-14T19:03:16Z | DO | revision r1 | attempt n1 | evidence-only re-gather round 2 started; no attempt increment, n=1/3 unchanged, candidate frozen | scratch /tmp/nextorm-526-regather2/r2-20261214T185111Z; probes under regather2/probes
2026-12-14T19:03:16Z | DO | revision r1 | attempt n1 | evidence-only re-gather round 2 completed; candidate identity unchanged; no product/test edits, no commit, no issue mutation | regather2/01-cli-case-oracles-round2.md + 02-doc-coordination-525.md; refusal probes exit 1 with empty dirs; in-sync check exit 0 hashes+mtimes identical; partial-load refusal exit 1; #525 OPEN unmerged index pages overlap
2026-12-14T19:03:16Z | DO | revision r1 | attempt n1 | recheck handoff published; no verdict | .pdca/issue-526/rv1/check-handoff-r1-n1-recheck2.md (sha256 c74f9fc96a38724311a14363435210bd85255ecb7284f63e9c417562857b15aa)
2026-12-14T19:12:08Z | CHECK | revision r1 | attempt n1 | final CHECK report recorded: accepted; route CHECK→ACT; all 11 criteria met; both round-2 actions closed; no re-gather needed | .pdca/issue-526/rv1/check-report-r1-n1-round2.md (sha256 94e82bbec1c5a5cdf46910da5fb48a50e2bd4aa542074f11a371bd70f4f759df)
2026-12-14T19:12:08Z | CHECK | revision r1 | attempt n1 | checked-candidate identity confirmed unchanged at ACT entry (HEAD anchor, branch task-526, candidate.diff sha same, untracked 11/11 OK, status 17 lines) | .pdca/issue-526/rv1/act-identity-r1-n1.log (sha256 2962b0275f3bdc70a119a2734a5d563ffc09c2ac08ab2c090b71daa4cf2dbad4)
2026-12-14T19:12:08Z | ACT | revision r1 | attempt n1 | ACT preparation started: accepted outcome recorded; record open; retrospective pending; retrospective handoff published for independent pdca-check; no commit/issue mutation | .pdca/issue-526/rv1/retrospective-handoff.md (sha256 4766762c9a3f443f2049014e6caaaaf7201c282818ad8a27586194f06f3f1abe)
2026-12-14T19:15:49Z | ACT | revision r1 | attempt n1 | retrospective report received and persisted verbatim; Lessons learned recorded by exact reference; ACT closure blockers none | .pdca/issue-526/rv1/retrospective-report.md (sha256 7cc0ea990d86deb6493047d54cf8f3d0462f1db833437e389f3a24b24f412bd4; completion signal retrospective complete)
2026-12-14T19:15:49Z | ACT | revision r1 | attempt n1 | ACT closed: outcome accepted; record completed; candidate committed df0784aff39548ededd60ab359b5c033fdfbe701; group-1 fast-forwarded 0598d42c→df0784af; issue #526 CLOSED (COMPLETED; closedAt 2026-12-14T19:15:35Z); retrospective complete; no remaining criteria | commit df0784aff39548ededd60ab359b5c033fdfbe701; .pdca/status/issue-526-1.md
