# Cycle status: issue-649 / cycle 1

## Current state

- task: `issue-649` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=0`
- scope: `milestone-1.2.4 item #649 — Batch Raw: параметры для BatchBuilder.Raw и VariantTemporaryBatch.Raw` · status path: `.pdca/status/issue-649-1.md`
- goal: both `BatchBuilder.Raw` and `VariantTemporaryBatch.Raw` gain parameterized overloads (variant (a)) with verbatim SQL and named binding, existing overloads unchanged, tests and EN/RU docs updated — the §PLAN record and §Original task are authoritative
- phase: `PLAN` · record: `open` · outcome: `pending`
- source: `collection-milestone-1.2.4 item #649 (driver dispatch)` · context refs: `.pdca/status/collection-milestone-1.2.4.md`, `.pdca/issue-649/rv1/item-plan.md`, `.pdca/issue-649/rv1/do-pin-item649.md`
- criteria: `649-A1, 649-A2, 649-A3, 649-A4, 649-API, 649-BIND, 649-NAMES, 649-DIR, 649-SQLSERVER, 649-VARIANTS, 649-CACHE, 649-TESTS, 649-DOCS` — exact text in §PLAN record `r1` (source: `.pdca/issue-649/rv1/item-plan.md`), not retyped here
- overlay: `nextorm-pdca` + `pdca-dotnet` (inherits `pdca-coder`)
- host skills (selected per pinned PLAN; **not loaded at pin** — load before DO, honest record): `dotnet-data-access-strategy` (not loaded at pin), `database-performance` (not loaded at pin), `dotnet-xunit` (not loaded at pin), `dotnet-testing-strategy` (not loaded at pin), `dotnet-test-quality` (not loaded at pin), `dotnet-integration-testing` (not loaded at pin), `testcontainers` (not loaded at pin), `dotnet-api-surface-validation` (not loaded at pin), `dotnet-library-api-compat` (not loaded at pin), `dotnet-api-versioning` (not loaded at pin), `dotnet-xml-docs` (not loaded at pin), `dotnet-documentation-strategy` (not loaded at pin). The pinned PLAN additionally names `dotnet-mermaid-diagrams` for documentation (also not loaded at pin). Project `running-integration-tests` applies for the live environment.
- evidence_root: `.pdca/issue-649/rv1/`
- baseline: branch `1.2.4` · task-start HEAD `d688d878e544b3394175dc6978c8818691c31ee1` · origin `AlexeyShirshov/nextorm` (`git@github.com:AlexeyShirshov/nextorm.git`, verified at pin)
- iteration: `n=0` (not started until DO starts; ALL-barrier still open due items 628/629 pending)
- footprint reservation (expected overlap area per pinned PLAN, not prescribed edits): `Builders/Bulk/BatchBuilder.cs`, `Sharding/FanOut/VariantTemporaryBatch.cs`, `DataContext/Roles/IBatchExecutor.cs`, batch section of `DataContext/DataContext.cs` in `src/nextorm.core`, core shipped API records (`PublicAPI.Shipped.txt`), batch unit- and live-tests, EN/RU `25-sql-batch.md` pages and their TOCs if needed; provider-specific edits not established; no inter-item dependencies established (#119 already in base; shared files/live resources need coordination, not item ordering) (`dependencies: []`)

## Original task

`pdca по задачам майлстона 1.2.4 автономно автокомит`

Item binding: #649 — Batch Raw: параметры для BatchBuilder.Raw и VariantTemporaryBatch.Raw — https://github.com/AlexeyShirshov/nextorm/issues/649 (milestone 1.2.4 collection item; contract source is the complete issue body supplied at intake, recorded in the pinned PLAN). The mandatory part of #649 is not deferred beyond 1.2.4.

## PLAN record

### r1

Immutable reference to the complete original PLAN: `.pdca/issue-649/rv1/item-plan.md` (absolute: `/home/alex/sources/nextorm/.pdca/issue-649/rv1/item-plan.md`). Recorded verbatim as returned by pdca-planner; PLAN status `ready`, form `cycle`, mode `autonomous`, compatibility `backward-compatible`, overlays `nextorm-pdca` + `pdca-dotnet`, `N=1`, `r=1`, attempt `n=0` not started. DO pin report: `.pdca/issue-649/rv1/do-pin-item649.md`.

Criteria (one line each; authoritative text in the pinned PLAN):

- `649-A1` — Both `BatchBuilder.Raw` and `VariantTemporaryBatch.Raw` have parameterized overloads; the parameterless form works as before.
- `649-A2` — A parameterized raw step executes in the same session between typed steps; the SQL text is not rewritten.
- `649-A3` — Live tests per the providers named in the issue are green; name collisions are handled per the chosen rule.
- `649-A4` — EN+RU docs and tests are updated.
- `649-API` — New signatures `Raw(string sql, params IReadOnlyList<ProcedureParameter> parameters)` on both types, both added to `PublicAPI.Shipped.txt`; existing `Raw(string)` overloads stay: they bind no parameters and do not validate placeholder-like tokens in the text.
- `649-BIND` — Variant (a): caller writes named placeholders and passes values separately; binding by name and `DbType`/`Size`/`TypeName` handling match `ExecuteRaw` for the provider and parameter kind (`TypeName` universality not promised); SQL fragment stays verbatim (no substitution, parsing, or `b{i}_…` rewrite); SQL Server scenario fixed with `@p`; SQLite/PostgreSQL named form per provider driver (exact spelling not fixed by PLAN); positional `$1`/`?` outside the new binding contract; no `SqlFunctions.Parameter` for Raw.
- `649-NAMES` — If two separate bindings occupy one effective name per target-command rules and at least one is from parameterized Raw, that physical batch is rejected before SQL is sent with a diagnostic naming the conflict (duplicates within one list, across steps, against generated `b{i}_…` typed names, and across variants in one connection group); name aliases follow provider binding rules, not SQL parsing; reusing one placeholder with one binding is not a collision; identical names in different physical batches are allowed.
- `649-DIR` — The new overload accepts only `Input` (including the usual default input direction); `Output`, `InputOutput` and `ReturnValue` are rejected with a direction diagnostic before the batch is sent; the separate `ExecuteRaw` contract is unchanged.
- `649-SQLSERVER` — Live: `INSERT … EXEC` uses the bound `@p`; a typed read gets the expected row from the temp table in the same session within the same batch.
- `649-VARIANTS` — Live on SQLite and PostgreSQL: parameterized DML in `ExecuteVariantBatch` runs between `Create` and `Read`; each `configure` call sets its variant's values; reads return the expected distinct results without leakage, including several variants in one connection group with disjoint parameter names; step order and ordered effects are preserved; separate groups gain no new global-order guarantee.
- `649-CACHE` — Raw presence, with or without parameters, still excludes cached-executable use and storage for that batch in both APIs; Raw parameter values do not participate in the executable-cache key; caching rules for batches without Raw are unchanged.
- `649-TESTS` — Unit coverage includes verbatim render of parameterized Raw via `ToSql()` with original placeholder names, a collision case, and `Output` refusal; existing Raw regressions including `Batch_RawPlaceholderText_ShouldRenderVerbatim` for `Raw(string)` stay in force and green; live coverage includes all three providers from `649-SQLSERVER` and `649-VARIANTS`.
- `649-DOCS` — In `docs/guide/25-sql-batch.md` and its RU mirror, the Raw section describes both overloads, SQL verbatimness, named binding, the name-uniqueness scope and input directions; the blanket "`Raw` does not bind parameters" statement is replaced (it applies only to the old form); EN/RU navigation stays consistent, and if it changes both TOC entries are updated in the same change.

Constraints (from pinned PLAN):

- backward-compatible; autonomous mode; auto-commit only locally in accepted ACT on authorized `collection/**` branches in the current repo's persistent cycle worktree, after item PASS (original `автокомит` grant / `M124-ACT` / `pdca-collection` exception); no push to any branch; no merge into `main`/the default branch; no remote issue closure/comment/publication — ACT record `Notice: not attempted`; never claim #649 closed remotely. Group integration remains a separate action under the parent contract.
- .NET 11; `python3 tools/dotnet-capped.py` for every build-capable `dotnet` command on Linux/WSL; TreatWarningsAsErrors; CPM; CRLF; FluentAssertions only; codegraph-first C# navigation with semantic verification; ignore-aware search; live via existing `wslc` server databases and SQLite in-process with project preflight and per-provider serialization; no Podman without explicit request; no DocFX; no public links to `docs/specs/**`; no new coverage or performance gates; versioned status under `.pdca/status/**`, evidence under `.pdca/<task>/rv<k>/**`.
- Completion condition: independent item CHECK reports an observed outcome for every mandatory ID; an identified implemented candidate goes to CHECK with the exact list of evidence gaps; any mandatory `unmet` or `unverified` (including an unavailable live provider) blocks PASS and the commit of the accepted result; slice/batch CHECK does not replace item CHECK; preservation after merge is verified separately by collection CHECK under `M124-INTEGRATION`.

## Approval record

`not applicable: autonomous mode`

## DO result

`not reached: no DO yet` — PLAN pin only (status writes); ALL-barrier still open due items 628/629 pending; no DO start, no product candidate. Pin report: `.pdca/issue-649/rv1/do-pin-item649.md`.

## CHECK record

`not run: no candidate exists (PLAN pin only; ALL-barrier open)`

## ACT record

`pending`

## Lessons learned

`pending: retrospective not yet conducted`

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/issue-649/rv1/item-plan.md` → planner PLAN pinned verbatim (evidence root rv1)
- `.pdca/issue-649/rv1/do-pin-item649.md` → DO pin report for this PLAN-preservation action
- `.pdca/status/issue-649-1.md` → this item cycle status file created (untracked, not committed)
- `.pdca/status/collection-milestone-1.2.4.md` → item-649 row updated to ready/cycle and Progress log appended (same pin action)

## Git state

`status path: .pdca/status/issue-649-1.md — created this cycle · untracked (durable on disk, not committed)` — no product files changed, no add/stage/commit/push/merge in this pin; auto-commit authorized only for the accepted result in ACT, locally on authorized `collection/**` branches after item PASS. Baseline: branch `1.2.4`, HEAD `d688d878e544b3394175dc6978c8818691c31ee1`, origin `AlexeyShirshov/nextorm`.

## Progress log

2026-12-24T09:31:31Z | PLAN | revision r1 | attempt 0 | plan ready; PIN: item-649 PLAN pinned verbatim, item status created, collection row plan_state=ready form=cycle cycle_id=1 plan_revision=1 attempts=0; DO not started (ALL-barrier open, items 628/629 pending) | .pdca/issue-649/rv1/item-plan.md
