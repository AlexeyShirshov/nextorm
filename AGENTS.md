# AGENTS

## Build & toolchain
- .NET 11 SDK (pinned in `global.json`, `rollForward: latestFeature`); production and test projects target `net11.0` (the source generator targets `netstandard2.0`). Published packages multi-target `net10.0;net11.0` — `NextormSupportedTargetFrameworks` in the root `Directory.Build.props` — while `tests/`, `benchmarks/` and `examples/` use the single host TFM `NextormHostTargetFramework`.
- **Local build memory gate (Linux/WSL):** Immediately before each command that can build (including `dotnet test` or `dotnet run` without `--no-build`), read `MemAvailable` from `/proc/meminfo` and run the command capped: prefix build-capable `dotnet` invocations with `DOTNET_GCHeapHardLimit=0x60000000 DOTNET_gcServer=0` (1.5 GiB GC-heap cap per process) and pass `--disable-build-servers -m:2` to `dotnet build`. Persistent build servers (`VBCSCompiler`, reused MSBuild nodes) otherwise hold 2–3+ GiB RSS indefinitely and starve parallel sessions; the capped settings are verified against a full-solution build (`nextorm.slnx -c Debug --disable-build-servers -m:2`, 0 warnings/0 errors). Start only if `MemAvailable` is at least 2.5 GiB (`2621440 kB`). Below that threshold, report the measured amount and suggest closing unused IDE/browser sessions, waiting for other builds to finish, or stopping unused containers. Recheck before retrying. Do not run `dotnet build-server shutdown` while another session is building.
- Central Package Management: reference packages as `<PackageReference Include="X" />` (no `Version`); add/update the version in `Directory.Packages.props`.
- `TreatWarningsAsErrors=true` for every project and configuration — nullable and analyzer warnings fail the build. Fix them or suppress explicitly via `NoWarn`.
- `Directory.Build.props` redirects build output into per-host-OS dirs: `bin/<linux|windows>/`, `obj/<linux|windows>/`, so WSL and Windows builds coexist. Look there for artifacts; there is no shared `obj/`.
- Benchmarks: `benchmarks/nextorm.benchmark` is a BenchmarkDotNet console app using `BenchmarkSwitcher` — `dotnet run --project benchmarks/nextorm.benchmark -c Release -- --filter *SqliteBenchmarkWhere*`.

## C# navigation (codegraph first, semantics verified)
- **Codegraph-first.** Definitions, references, call sites, members and impact start with the `codegraph` MCP tools; text search reads only non-symbol material (string literals, comments, docs, configs). The global rule in `~/.config/opencode/AGENTS.md` is the authority.
- V2: MCP tools are called inside `execute`: `const r = await tools.codegraph.find_references({ symbol: "NextORM.Core.SqlBuilder.MakeSelect" }); return r`. Batch calls in ONE `execute` (`Promise.all([...])`); if a tool is missing from the partial catalog, run `search({ query: "codegraph" })` first.
- The graph is name-based and approximate: it does not resolve overloads, generics, type inference or interface implementations, and drops ambiguous call edges. Anything that depends on exact semantics must be verified with `dotnet build`/tests or by reading the code; never present a graph edge as a resolved symbol.
- Tools: `project_map`, `find_references`, `get_call_graph`, `get_ast_node`, `module_overview`, `ast_search`, `semantic_code_search`; pass symbols by full name (`NextORM.Core.SqlBuilder.MakeSelect`). The index lives in `.code-graph/` and refreshes on the next query after edits (`code-graph-mcp incremental-index` from the repo root refreshes it manually).
- Renames are manual edits informed by `find_references` — never blind `sed` over the tree. Verify with `dotnet build`.

### Searching text (ignore-aware only)
- Plain text is searched with ignore-aware tools only: the built-in `grep` (ripgrep), `rg`, or — cheapest — `git grep` (tracked files only), scoped to sources: `rg -n --glob '*.cs' '<literal>' src tests` or `git grep -n '<literal>' -- 'src/**' 'tests/**'`.
- Shell `grep -r` / `grep -rn` / `grep -R` / `find` over the tree is the one thing to avoid: they ignore `.gitignore` and walk `bin/`, `obj/` and `TestResults/` — ~1 GB of artifacts under `src`/`tests` on a built worktree — so one call reads ~1 GB to find a few MB. Search hygiene, not style.

## .NET skills routing

The host ships a large on-demand .NET skills pack. Never load the whole pack: match the task signal below and load only the named skills for the step. A registered skill loads with the `skill` tool; otherwise read it directly from the pack: `~/.config/opencode/skills-deepseek/<name>/SKILL.md`. When the signal is unclear, load `dotnet-advisor` (the pack's router) and let it route. The PDCA overlay `nextorm-pdca` carries the same table for cycles.

| Task signal | Skills |
|---|---|
| C# correctness and style: nullability, modern patterns, code smells, formatting | `modern-csharp-coding-standards`, `dotnet-csharp-modern-patterns`, `dotnet-csharp-code-smells`, `dotnet-editorconfig`, `dotnet-csharp-nullable-reference-types` |
| async/await, streaming, channels, pipes | `dotnet-csharp-async-patterns`, `dotnet-channels`, `dotnet-io-pipelines` |
| SQL translation, LINQ → SQL, joins/CTE/projections/DML, provider dialects, JSON | `dotnet-linq-optimization`, `database-performance`, `dotnet-data-access-strategy`, `serialization` |
| EF Core bridge only | `efcore-patterns`, `dotnet-efcore-architecture`, `optimizing-ef-core-queries` |
| Perf, allocations, benchmarks, GC, profiling | `analyzing-dotnet-performance`, `microbenchmarking`, `dotnet-benchmarkdotnet`, `dotnet-gc-memory`, `dotnet-performance-patterns`, `dotnet-profiling` |
| Native AOT, `PublishAot`, IL2xxx/IL3xxx, trimming, dynamic code/reflection | `dotnet-trimming`, `dotnet-aot-compat`, `dotnet-native-aot`, `dotnet-aot-architecture`, `dotnet-add-analyzers` |
| Source generators, Roslyn analyzers | `dotnet-csharp-source-generators`, `dotnet-roslyn-analyzers` |
| Public API surface, compatibility, versioning | `dotnet-api-surface-validation`, `dotnet-library-api-compat`, `dotnet-api-versioning` |
| Tests: unit, integration, coverage | `dotnet-xunit`, `dotnet-testing-strategy`, `dotnet-test-quality`, `dotnet-integration-testing`, `testcontainers`, `snapshot-testing` |
| CI/CD, releases | `dotnet-gha-patterns`, `dotnet-add-ci`, `dotnet-release-management` |
| Docs, diagrams | `dotnet-xml-docs`, `dotnet-mermaid-diagrams`, `dotnet-documentation-strategy` |
| Security, crypto, secrets | `dotnet-security-owasp`, `dotnet-cryptography`, `dotnet-secrets-management` |

## Layout
- `src/nextorm.core` is the engine: query builder/plan cache, expression visitors (`Visitors/`), dialects, in-memory context. Providers reference it: `nextorm.sqlite`, `nextorm.sqlserver`, `nextorm.postgres`, `nextorm.mysql`, `nextorm.clickhouse`; `nextorm.mariadb` builds on `nextorm.mysql`.
- Core file map (common mis-guesses, `file:line` for a start): SQL/AST expressions are in `Expressions/` (`Expressions/SelectExpression.cs`), not `Query/`; the SQL builder, planner and row mapping live under `DataContext/` (`DataContext/Sql/SqlBuilder.cs`, `DataContext/QueryPlanner.cs`, `DataContext/Mapping/RowMapperFactory.cs`, `DataContext/Mapping/RowMaterializerBuilder.cs`; note `DataContext/DataContext.cs` is a folder member, not a root `DataContext.cs`); CTE hoisting is `Builders/Cte/CteHoister.cs`; JSON shape/streaming is `Query/Json/` (`Query/Json/JsonShapePlan.cs`); CSV options are `Query/CsvStreamOptions.cs`; fluent builders are `Builders/`.
- `src/nextorm.core.sourcegenerator` is an empty `IIncrementalGenerator` stub — in the solution but referenced by no project, so it generates nothing today.
- `tests/nextorm.<provider>.tests` are dialect/SQL-generation tests using placeholder connection strings; they need no database. Only `tests/nextorm.integration.tests` and `tests/nextorm.extensions.integration.tests` talk to real databases, through `ProviderTestSuite` + `CommonTestSuite.*.cs` (a test added there runs against every provider; provider-only behavior belongs in `*SpecificTests.cs`). Live coverage of the `nextorm.extensions` package lives in **its own** project, never mixed into the built-in operators' integration suite.
- `.pdca/` — fixed PDCA workspace root in this repo (`§Skill workspace` of the canonical `pdca` skill): `.pdca/scripts/` holds the executable helper copies, `.pdca/status/` the status files of new cycles, `.pdca/<task>/rv<k>/` their evidence. Only `.pdca/status/**` is versioned: the scripts are local copies of the canonical skill sources and the evidence is local, so CI and product tooling must never read from `.pdca/**` (product tooling lives under `tools/`). Legacy records `docs/specs/status/**` and `artifacts/pdca/**` stay read-only evidence of past cycles — never rewrite or move them.

## Shared query commands & plan cache
- `.Any()`/`.Count()`/`.All()` and similar reuse **one** `QueryCommand` per `DataContext` (`EntityBuilderExtensions.GetAnyCommand` → `QueryCache.AnyCommand`; `ReplaceCommand` only swaps the referenced subquery, it does not reset command state).
- **Sticky** is the trap: `queryCommand.Cache = false` is backed by the sticky `_dontCache` field, so never mutate the shared command on behalf of a single call. The flag persists across calls, leaks to every later query on the context and silently disables the plan cache for the whole context — green tests, production regression.
- To prepare without caching, pass `storeInCache: false` to `_planner.GetPreparedQueryCommand(...)` — local to the call, the command untouched. The lazy temp-table path (`DataContext.GetPreparedTemporaryTableCommand`, `DataContext.cs`) is the reference example.

## TVP metadata & decimal precision
- The TVP auto-resolution path keeps **its own** metadata cache inside `DataContextCache` (`TvpMetadataCacheTests`): it must never seed the process-wide configured-metadata cache, always defers to a configured `From<T>(cfg)` mapping, and is cleared by `DataContextCache.Clear()`. Seeding the configured cache silently ignores a later fluent registration.
- `[DecimalPrecision(p, s)]` / fluent `DecimalPrecision(p, s)` are validated against the **bound provider type** (`converter?.ProviderType ?? propertyType`) in `DecimalPrecisionRules.Validate`; a non-decimal bound type or a pair declaring only one of precision/scale throws. Provider defaults stay (SQL Server `decimal(38,18)`, ClickHouse `Decimal(38,10)`).

## Tests
- **Assertions: FluentAssertions only.** Every value/exception assertion in `tests/**` goes through FluentAssertions — `actual.Should().Be(...)`, `actual.Should().BeSameAs(...)` for reference identity (`PropertyInfoAssertions` has no `Be` in 7.x), `FluentActions.Invoking(...).Should().Throw<T>()`, `await act.Should().ThrowAsync<T>()`. `Xunit.Assert` is reserved for the skip primitives `Assert.Skip` / `Assert.SkipUnless` / `Assert.SkipWhen`, which have no FluentAssertions equivalent. `tests/nextorm.core.tests/Conventions/AssertionStyleTests.cs` parses every test source and fails on any other `Assert.*` and on a test project missing the FluentAssertions reference (version pinned centrally).
- **Integration tests use a real DBMS.** A test in `tests/nextorm.integration.tests` or `tests/nextorm.extensions.integration.tests` must exercise a live database: a container-backed provider through `ProviderTestSuite` / `ITestProvider`, a raw ADO.NET connection to a container, a file-based SQLite connection, or — for **core-level** tests only — a single provider (SQLite is the natural choice: in-process, no container). A test that needs no database is a unit test and belongs to the matching unit project: `tests/nextorm.core.tests` for core/DI/type contracts and the in-memory provider, `tests/nextorm.<provider>.tests` for SQL-generation and dialect assertions over a placeholder connection. The in-memory provider is never used in the integration project (`InMemoryDataContext` is unit-only); `tests/nextorm.core.tests/Conventions/IntegrationSuiteScopingTests.cs` enforces both halves by parsing every source of both integration projects.
- Run unit tests with `dotnet test tests/<project> -c Debug` (Microsoft.Testing.Platform); focus one test with `--filter "FullyQualifiedName~InMemoryTests"`. xUnit v3 native filters also work: `dotnet run --project tests/<project> -c Debug -- -class nextorm.core.tests.InMemoryTests` (`-method`, `-namespace`, `-trait`).
- **Live integration evidence is required for changes that affect SQL generation, providers, or the query engine.** For local runs, use the server databases already running in `wslc` containers; SQLite runs in-process. Follow [the integration test workflow](.opencode/skills/running-integration-tests/SKILL.md) for test selection, serialization, timeout, and ownership.
- **Local server preflight (WSL):** `wslc.exe` requires no login or credentials to work with existing local containers. Database authentication, when required by the test endpoint, is separate.
  1. Start with `wslc.exe ps` from WSL. If a required instance or version isn't listed, use `wslc.exe ps -a --no-trunc` to distinguish a stopped container from a missing one and to see complete image tags. Check the Windows executable `wslc.exe` by name, including `.exe`: an absent `wslc`, `docker`, or Linux `psql` command doesn't establish a blocker for this route.
  2. Match the container to the test's required engine version and fixture. Try the published endpoint from `PORTS` first. If `PORTS` is blank or the published endpoint is unreachable, inspect only the container's network fields with `wslc.exe inspect -f json CONTAINER_ID` and check the bridge address and service port from the test process's network namespace. Don't print the full inspection output; it can contain credentials.
  3. Before running the selected tests, connect through that endpoint with the test credentials and run an authenticated readiness and version query. Check fixture prerequisites, such as required PostgreSQL extensions. `wslc.exe exec` can query the server from inside its container to diagnose a failure, but doesn't prove the test process can connect. Pass the verified connection through the fixture's `NEXTORM_*_CONNECTION` variable and keep connection values out of logs.
  4. Use the existing instances without restarting or reconfiguring them. Use Podman only on explicit request. If a required version is still unavailable, report which instance, route, or prerequisite failed and run the other affected provider groups independently. A running container, an open port, or a skipped test isn't evidence that the required live test passed.
- **Local acceptance uses native xUnit IDs.** Reconcile the affected scope against one frozen build and discovery configuration. Compare exact skip reasons with the pinned budget only when the pre-existing acceptance scope requires canonical full-suite evidence. An unavailable required provider fails closed; an opt-out is not evidence for that provider.
- CI uses `--max-parallel-test-modules 1` for solution-wide `dotnet test`: the two integration assemblies resolve the same reused containers and seed the same tables, so overlapping modules collide and stop the containers under each other. This flag does not replace the local one-provider rule.

## Coverage
- Whole-solution gate: `coverage.settings.xml` covers only `nextorm.{core,sqlite,postgres,sqlserver}`; `MIN_LINE_COVERAGE=85` and `MIN_BRANCH_COVERAGE=75`, hard-failing on `main` only. The thresholds and the `dotnet-coverage` → `reportgenerator` steps live in `.github/workflows/build_test.yml`. A narrow local fix does not run this full gate unless its already-declared acceptance scope requires it.
- The integration coverage gate unions the two live database suites (`tests/nextorm.integration.tests` and `tests/nextorm.extensions.integration.tests`) with the FileContext and WebContext integration tests in `tests/nextorm.core.tests`. `coverage.integration.settings.xml` lists the measured assemblies. Thresholds `MIN_INTEGRATION_LINE_COVERAGE=65` / `MIN_INTEGRATION_BRANCH_COVERAGE=75`, same main-only hard-fail. `NextORM.Core.InMemory*` is excluded from this gate's denominator (`reportgenerator -classfilters:"-NextORM.Core.InMemory*"`): the in-memory provider is unit-only by policy, so the integration tests can never execute those paths. In-memory-only members that live inside shared classes (`MergeBuilder.MergeInMemory`, `EntityBuilder.BuildInMemoryJoinIntos` and its two many-to-many builders, `EntityBuilder.RewriteInMemoryJoinIntoJoin`, `JunctionLinkSourceFactory.GetInMemorySource`) carry `[ExcludeFromCodeCoverage]`, which `dotnet-coverage` already honours (`coverage.integration.settings.xml`): they have no SQL entry point at all. A guard that merely returns early on the SQL path is **not** such a member — its remaining code is reachable, so it stays in the denominator. The numbers are not comparable to 85/75 — unit-only paths are 0 % there by design. Reproduce:
  ```bash
  DOCKER_HOST=unix:///mnt/wsl/podman-sockets/podman-machine-default/podman-user.sock \
    dotnet tool run dotnet-coverage collect -s coverage.integration.settings.xml -f cobertura \
      -o tests/coverage/integration-builtin.cobertura.xml \
      "dotnet test tests/nextorm.integration.tests --no-build --verbosity normal"
  DOCKER_HOST=unix:///mnt/wsl/podman-sockets/podman-machine-default/podman-user.sock \
    dotnet tool run dotnet-coverage collect -s coverage.integration.settings.xml -f cobertura \
      -o tests/coverage/integration-extensions.cobertura.xml \
      "dotnet test tests/nextorm.extensions.integration.tests --no-build --verbosity normal"
  dotnet tool run dotnet-coverage collect -s coverage.integration.settings.xml -f cobertura \
    -o tests/coverage/integration-file-web.cobertura.xml \
    "dotnet test --project tests/nextorm.core.tests --no-build -- --filter-class NextORM.Core.Tests.FileContextTests --filter-class NextORM.Core.Tests.WebProvider.WebContextTests --filter-not-trait Category=Diagnostic"
  # ReportGenerator unions the three reports; do not merge them with dotnet-coverage
  # (its cobertura output drops branch data).
  dotnet tool run reportgenerator \
    -reports:"tests/coverage/integration-builtin.cobertura.xml;tests/coverage/integration-extensions.cobertura.xml;tests/coverage/integration-file-web.cobertura.xml" \
    -targetdir:tests/coverage/integration-report -reporttypes:"Html;TextSummary" \
    -classfilters:"-NextORM.Core.InMemory*" \
    -riskhotspotassemblyfilters:"+nextorm.*"
  ```
- Coverage and mutation measurements are gates only when an applicable PLAN or existing CI/release contract explicitly requires them. For required comparisons, record the exact candidate, baseline, denominator, configuration and test selection; establish that they are comparable before interpreting a delta. Don't add blanket branch-delta or mutation gates to a narrow fix. New-cycle status and evidence live under `.pdca/status/**` and `.pdca/<task>/rv<k>/**`; historical `docs/specs/status/**` remains read-only.

## Docs
- DocFX is a local tool for the **user or CI only**. `docs/api/` and `docs/_site/` are generated and gitignored; article pages are hand-written.
- **Never run DocFX on your own initiative.** Do not execute `dotnet docfx docs/docfx.json`, `dotnet docfx metadata` or `dotnet tool run docfx` — not after editing `docs/**`, not as a PDCA DO/CHECK gate, not "just to be sure". Regenerating the API reference and the site is slow and expensive, and it is never a commit step: `docs/api/` + `docs/_site/` are gitignored, and CI rebuilds and publishes them (`.github/workflows/docs.yml` on `push` to `main` touching `docs/**` or `src/**`). Agents verify documentation by reading and searching `docs/**`, and by checking links, anchors and `toc.yml` text; broken xrefs and file links surface in CI. An explicit instruction in the current request ("run docfx") is the only exception — the project permission config denies the command, so the user runs it in a plain terminal instead.
- Renaming a public type or method requires updating both `docs/**` and `docs/ru/**` (prose, samples, source paths, curated API reference) in the same change. Search both trees for the old name first (`rg -n "<old-name>" docs docs/ru`, or `git grep`).
- Moving a guide page into a separate section (or deleting one) leaves a gap in the numbered `docs/guide/NN-*.md` series: renumber the remaining pages consecutively, and update every link and `toc.yml` entry in both `docs/**` and `docs/ru/**` in the same change — never leave a hole (e.g. `30 → 32`).
- Public docs (`docs/**`, `docs/ru/**`, root `readme.md`) do not link to `docs/specs/**`: specs are internal, excluded from the DocFX build and never published. No hyperlinks, no relative `.md` links, no GitHub `blob` links to specs from article pages or the readme — keep the reasoning inline or point to a public page.

## Git
- Create Git worktrees only in persistent directories that survive restarts. Never use temporary storage such as `/tmp` (including `/tmp/opencode`) for a worktree.
- The user pushes; `git push` stays with them.
- No commits unless explicitly asked — including in separate git worktrees.
- No merges and no merge commits unless explicitly asked: `git merge` inherently requires commits, so patch is the default integration mechanism.
- Exception — a `pdca-collection` cycle started with explicit auto-commit permission may (a) commit on `collection/**` branches inside the cycle worktree and (b) `git merge --no-ff` a group branch into the current branch. Outside such a cycle both bans above stand.
- Worktrees integrate by **patch, not commits**: in each worktree produce a diff (`git diff <base> > /tmp/<name>.patch`, or `git diff` for uncommitted changes), apply it into the target tree (`git apply` / `patch`), and leave the result uncommitted for the user to review.

## Conventions
- Source folders: aim for 5–7 source files directly per folder, with a hard maximum of 10 — in `src/**` and `tests/**` alike. Split larger folders into cohesive subfolders by responsibility; folders with fewer than 5 files are fine. A move only changes the folder: namespaces stay `NextORM.Core`, and the public API is unchanged.
- Async naming: use the `Async` suffix only when a method has a synchronous twin. A lone async method keeps the plain name.
- Line endings: CRLF throughout (`core.autocrlf=true`). Preserve CRLF when writing/editing; never leave LF-only or mixed. Normalize after edits: `perl -pi -e 's/\r?\n/\r\n/g' <file>`.

## PDCA: process defects get their own spec
- When a PDCA cycle (project `.pdca/`, skill `nextorm-pdca`) reveals a **process** defect — an inflated or wrong criterion/floor, a plan that never reached the status file, counter drift (`N`/`r`/`n`), a guard oracle without a semantic marker, a frozen/built/measured package mismatch, a CHECK report reduced to a summary, a blind test batch — do not patch the skill mid-cycle and do not leave the finding only in the campaign status.
- Write it as a separate internal spec under `docs/specs/design/` (one file per task/cycle, e.g. `docs/specs/design/D364-pdca-process-defects.md`). Per defect record a stable key, the symptom, the root cause, the effect on attempts/cycles, evidence pointers (`file:line`, status or evidence path) and the prevention measure.
- The campaign status `#### Defect history` carries the key and a link to that spec; it does not duplicate the full analysis.
- Product defects are not process defects: they go to a GitHub issue in the current milestone (duplicate search first).
- Skills are not edited inside a running cycle (the source-of-truth rule above); a process rule reaches `nextorm-pdca` only through the normal skills workflow after the spec exists.
- **PDCA proof handoff:** keep implementation status separate from proof status. Send an identified implemented candidate to CHECK with every declared criterion and exact evidence gap; a mandatory `unverified`/`unmet` criterion blocks PASS. DO/CHECK select verification methods—don't ask PLAN to choose one. See `.opencode/skills/nextorm-pdca/SKILL.md` → PLAN/DO/CHECK.
- Specs are internal: no links to them from public docs.

## Brainstorming & GitHub tracking
- In this repo, load `.opencode/skills/nextorm-brainstorming/SKILL.md` together with the global `brainstorming` skill before starting the brainstorm.
- For any agreed feature/refactor/fix, create or update its GitHub issue and milestone, and record `#N` + verified URL in the spec/handoff, before asking for written-spec review or handing off to planning/implementation.
- The overlay only adds tracking; brainstorming's approval gates stay unchanged, and no git commit/push/merge is granted.
- PDCA work keeps its existing spine — use `nextorm-pdca`; the overlay does not turn PDCA into brainstorming.
