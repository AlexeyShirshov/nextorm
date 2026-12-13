# issue-454-aot-warnings
Status: running
Form: incremental   Overlay: pdca-dotnet (coder+.NET; project nextorm-pdca)
Goal: reproducible unique-site baseline for Nextorm-owned IL2xxx/IL3xxx warnings (SQLite and combined-server AOT consumer profiles, win-x64, base ba563854), third-party tracked separately; then reachable fixes, explicit accounting of remainder, public API/JIT behavior preserved, native binaries + JIT controls re-run on affected shapes (G01–G07+S01 below).
Global acceptance: G01–G04 verbatim from issue #454 and G05–G07 + S01 exactly as returned in the preserved PLAN (.pdca/issue-454-aot-warnings/rv1/plan-r1.md):
> - Capture a reproducible unique-site baseline for Nextorm-owned IL2xxx/IL3xxx warnings from the SQLite and server AOT consumer probes. Track third-party diagnostics separately.
> - Fix reachable reflection, generic construction and materialization paths, preserving public API and JIT behavior. Account for remaining sites explicitly with evidence; do not hide warnings via blanket suppression or assembly roots.
> - Re-run actual published native binaries and JIT controls on the affected shapes. Keep warning triage separate from the consumer CI work.
> - EF Core bridge is out of scope.
Recipe: unit = one unique site keyed by (IL2xxx/IL3xxx code, owning assembly, normalized location); owner = location emitting the warning, not the assembly of an API it mentions; Nextorm / third-party / unknown separated explicitly; denominator = size of the fresh baseline set of the same profile; location = fully qualified member with signature plus stable distinguishing feature of the place where available, otherwise member/assembly attribution is the detail limit; repetitions, absolute paths, format and line shift alone do not create sites; comparability requires same RID win-x64, same SDK/native toolchain, same profiles, consumer coverage composition, publish configuration and diagnostic issuance, same package-restore/external-dependency conditions (allowed difference: measurable Nextorm changes); historical linux-x64 numbers/raw line counts are NOT comparable; step-1 threshold = a valid baseline of BOTH profiles, not warning reduction; whole-task G02 allows zero unexplained residual sites; no percentage target; smallest detectable change = one unique site (provisional until calibrated on Windows). Full text: .pdca/issue-454-aot-warnings/rv1/plan-r1.md
Allowed surface: Nextorm packages in #454 scope (src/**, tests/ for added tests, docs EN+RU for public docs, measurement tooling under evidence root); EF Core bridge and consumer CI work out of scope.
Increment unit: one credited measurement/knowledge increment per step (step 1 = accepted baseline knowledge; later steps = attributed unique-site delta or decision-relevant knowledge).
Floor: one unique site (minimum detectable change, provisional until calibrated on Windows)   Target: baseline + floor / next decision.
Preparation ref: .pdca/issue-454-aot-warnings/rv1/preparation.md@r1
Commit policy: auto — granted by explicit user instruction "автокомит в отдельной ветке и ворктри" + primary dispatch; only branch issue-454-aot-warnings in F:\sources\nextorm-454; one coherent axis per commit; "#454" in messages; after acceptance commit only the step's paths (`git add <paths>`, never `-A`); push/merge NEVER. The primary dispatch explicitly authorizes including the status file in candidate/ACT commits.
Constraints: TreatWarningsAsErrors 0 warnings on normal product build; CRLF; CPM; FluentAssertions-only tests; ignore-aware search, codegraph-first for C#; no DocFX; live-DB only via running-integration-tests/wslc, SQLite in-process; docs EN+RU sync; no blanket suppression/assembly roots/NoWarn hiding/TrimmerSingleWarn tricks in product; public API signatures and JIT behavior preserved; no baseline-test changes without explicit consent (backward-compatible mode, G05); EF Core bridge out of scope; cached-path perf criterion only if hot planning/cache/execution/materialization paths change (S01 does not activate it).
Effort accounting: accounting only, no cutoff.
Baseline evidence: pending S01.
Evidence root: .pdca/issue-454-aot-warnings/rv1/
Steps: Step S01 → basis: none (current state) → credited: accepted baseline knowledge (denominators SQLite 214 / server 234) → verdict: accepted → evidence: .pdca/issue-454-aot-warnings/rv1/s01-round2-summary.md; Step S02 → basis: accepted baseline v3 (SQLite 214 / server 234) → credited: pending → verdict: pending → evidence: pending
Current step: S02   Phase: DO   Cycle: 2   Plan revision: r1   Attempt: 1/3
Next-step seed: Step S02 authorized at boundary — aggregate-terminal rewriting slice (plan: `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md`; boundary fact-derivation: `s01-family-grouping-summary.md`)
Accepted knowledge: (1) baseline v3 — SQLite 231 sites (Nextorm 214: Core 201 + Extensions 13; third-party 0; consumer 17; unknown 0), server 319 sites (Nextorm 234: Core 196 + Postgres 27 + ClickHouse 8 + SqlServer 2 + MySql 1; third-party 68; consumer 17; unknown 0), full IL breakdowns in `## Baseline record`; (2) instrument/comparability limits — semantic labels assigned via frozen-base coordinates must be re-bound to a future candidate's operations before any delta is credited (line shifts/formatting never count as disappearance), fingerprint is coordinate-line text, 4 third-party ILC pairs remain member-level resolution limits; (3) owner verification 58/58 against actually-used assembly metadata (SqlVector owned by Microsoft.Data.SqlClient); (4) defect `s01-site-key-merge` fix verified by CHECK accepted (v2→v3 +3 Nextorm sites per profile is measurement correction, not product delta)
Assumptions and unknowns: Windows site inventory/reachability unknown; MSVC Desktop C++ availability unconfirmed; server live parity not yet applicable
Rejected approaches: empty
Deferred: empty
Blockers: empty
Protected/foreign: none
Decisions: (1) pack-only dotnet skills fact: task-signalled skills are not registered in scanned skill dirs and were read from the pack (~/.config/opencode/skills-deepseek/); (2) native issue status mechanism via GraphQL `setIssueStatus` verified by primary: #454 status "In progress" / category.key="started" / category.name="Started" (statusId IS_kgAE, read-back + search `category:started milestone:1.1.8`), labels empty ([]); any slice/follow-up issue created for #454 in milestone 1.1.8 must get the same native status setIssueStatus IS_kgAE at creation by pdca-executor — not labels, not project fields.
Defect history: s01-site-key-merge → observed CHECK r1 (v1 merges + guessed owners) → fixes rounds 1-2 (v2 fingerprint/message reconciliation + owner metadata verification; v3 semantic-context splits) → escalation outcome expert decision `escalate-s01-site-key-merge-r1.md` applied → fixed/verified at re-CHECK accepted
Checkpoint: accepted basis = baseline v3 (SQLite 214 / server 234 Nextorm denominators); S01 closed (ACT commit `84464978`, status-only); authorized next step S02 (plan `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md`, step record to be opened by incoming executor); current step: S02; disposition: open; resume point: fresh executor opens Step S02 and starts DO
Pending approval ref / Approval record: not applicable — autonomous mode
Stop verdict: empty

## Original task

«pdca задача 454 автономно автокомит в отдельной ветке и ворктри»

Goal object: GitHub issue #454 https://github.com/AlexeyShirshov/nextorm/issues/454, milestone 1.1.8.

## Preparation record

- preparation_state: ready
- preparation_ref: .pdca/issue-454-aot-warnings/rv1/preparation.md@r1

## Baseline record

Accepted at Step S01 ACT (CHECK verdict `accepted`, `.pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md`). Frozen identity: HEAD `ba563854e0bedc9576ff129557fb642d2a3ed843`, SDK `11.0.101`, RID `win-x64`. Capture: single package-consumer run `python .pdca\issue-454-aot-warnings\rv1\publish-aot-package-probes-win.py C:\Users\User\AppData\Local\Temp\opencode\nextorm-aot-s01-artifacts net11.0 1.1.7` (adapted copy of `tools/integration/publish-aot-package-probes.py`: win-x64 RID + repo-root index only; see `s01-instrument-note.md`), exit **0**, window 2026-12-12T18:44:11Z → 18:49:17Z per `s01-package-probes.log`. Raw logs preserved unmodified under `.pdca/issue-454-aot-warnings/rv1/`; reconciliation rounds 1-2 ran on those logs only (no re-publish).

- **SQLite profile: 231 sites** = Nextorm **214** (NextORM.Core 201 + NextORM.Extensions 13), third-party **0**, consumer **17** (nextorm.aot.runner 14, nextorm.aot.scenarios 3), unknown **0**. IL codes: IL3050 112, IL2026 35, IL2070 31, IL2060 23, IL2075 18, IL2072 4, IL2067 3, IL2090 3, IL2055 1, IL2111 1. (243 IL lines accounted, 0 unparsed.)
- **Combined-server profile: 319 sites** = Nextorm **234** (NextORM.Core 196 + NextORM.Postgres 27 + NextORM.ClickHouse 8 + NextORM.SqlServer 2 + NextORM.MySql 1), third-party **68** (Microsoft.Data.SqlClient 38, ClickHouse.Driver 25, System.Configuration.ConfigurationManager 5), consumer **17** (nextorm.aot.sqlprobe), unknown **0**. IL codes: IL3050 131, IL2026 62, IL2070 40, IL2060 30, IL2075 20, IL2072 12, IL2057 7, IL2067 4, IL2111 4, IL2090 3, IL2071 2, IL2093 2, IL2055 1, IL2077 1. (333 IL lines accounted, 0 unparsed.)

Evidence: `s01-v3-sqlite-unique-sites.json`, `s01-v3-server-unique-sites.json`, `s01-v3-sqlite-summary.md`, `s01-v3-server-summary.md`, `s01-round2-mapping.json/.md`, `s01-round2-run.log`, `s01-round2-summary.md`, `s01-owner-verification.json` (58/58 third-party members verified; SqlVector → Microsoft.Data.SqlClient), raw logs `s01-package-native-sqlite-publish.log` / `s01-package-native-server-publish.log`, instrument note `s01-instrument-note.md`. preparation_ref: `.pdca/issue-454-aot-warnings/rv1/preparation.md@r1`.

Comparability conditions (PLAN recipe): same RID win-x64, SDK/native toolchain, profiles, consumer coverage, publish configuration and diagnostic issuance, package-restore/external-dependency conditions; denominator of any future relative comparison is the fresh baseline set of the same profile; v1/v2 sets archived superseded. **Confirmed limit:** semantic-context labels in v3 are assigned using coordinates of the frozen base — before crediting any future delta they must be re-bound to the candidate's corresponding operations and profile/instrument comparability re-confirmed; line shifts or reformatting never count as a site's disappearance. Four third-party ILC pairs (MapType.BuildPairAccessors IL2026, MapType.UnderlyingTypes.set IL3050, SqlAuthenticationProviderManager..ctor IL2057, SqlDataReader.BuildSchemaTable IL2111) remain member-level resolution limits (2 occurrences each, no coordinate/message distinction), not proof of single invocations.

## Checkpoint

- Accepted basis: baseline v3 (SQLite 214 / server 234 Nextorm denominators, see `## Baseline record`)
- Closed step: S01 closed at ACT (commit `84464978`, status-only; product/tests untouched)
- Authorized next step: S02 — plan `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md` (verbatim boundary PLAN, r1); step record to be opened by the incoming fresh executor on its first write
- Next-step seed: S02 authorized at boundary (aggregate-terminal rewriting slice per `s02-plan-r1.md`; derivation facts in `s01-family-grouping-summary.md`)
- Counters: S01 closed at N=1/r=1/n=1/3; S02 opens next authorized cycle N=2, r=1, n=1/3 (per act.md/pdca-incremental counters) — history preserved
- Disposition: open
- Resume point: fresh executor opens Step S02 and starts DO

## Step records

### Step S01 — reproducible win-x64 baseline, both AOT consumer profiles

#### Current state

- task: `issue-454-aot-warnings` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `S01 only — reproducible win-x64 baseline, both AOT consumer profiles, base ba563854; no product/test changes` · status path: `.pdca/status/issue-454-aot-warnings-1.md`
- goal: `reproducible unique-site baseline for both profiles (see PLAN record)` — the PLAN record and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted (measurement increment)`
- source: `primary dispatch (autonomous campaign)` · context refs: `.pdca/issue-454-aot-warnings/rv1/preparation.md@r1`, `.pdca/issue-454-aot-warnings/rv1/plan-r1.md`
- criteria: `G01–G07 + S01 (r1)` — exact text in §PLAN record `r1` (source: `.pdca/issue-454-aot-warnings/rv1/plan-r1.md`), not retyped here
- original task: see `## Original task` (sole verbatim copy in the campaign container)

#### PLAN record

##### r1

Complete original preserved verbatim at `.pdca/issue-454-aot-warnings/rv1/plan-r1.md` (accessible reference; recorded unchanged, not reformatted or translated).

#### Approval record

`not applicable: autonomous mode`

#### DO result

Implementation status: **measurement complete** (candidate for independent CHECK; no verdict here). No product/test changes; no commit.

Frozen candidate: HEAD `ba563854e0bedc9576ff129557fb642d2a3ed843` (branch `issue-454-aot-warnings`), SDK `11.0.101` (`dotnet --version`), VS2022 Community VC x64 tools present.

Attempt 1 (archived instrumentation failure, not a baseline): `dotnet publish tests/nextorm.aot.runner -c Release -r win-x64 -p:TrimmerSingleWarn=false --verbosity normal`, 2026-12-12T18:41:34Z → 18:43:31Z, **exit 1** — pinned ILCompiler 11.0.0 vs SDK-bundled runtime 11.0.1 (`Overriding System.Private.CoreLib.dll with a newer version is not supported`). Log: `.pdca/issue-454-aot-warnings/rv1/s01-sqlite-source-publish-failed.log`. No file changed to work around it.

Final capture (single sequential run, exit **0**, 2026-12-12T18:44:11Z → 18:49:17Z): adapted package-consumer instrument `.pdca/issue-454-aot-warnings/rv1/publish-aot-package-probes-win.py` (diff vs `tools/integration/publish-aot-package-probes.py` = win-x64 RID + repo-root index only; `py_compile` exit 0):

```
python .pdca\issue-454-aot-warnings\rv1\publish-aot-package-probes-win.py C:\Users\User\AppData\Local\Temp\opencode\nextorm-aot-s01-artifacts net11.0 1.1.7
```

Packs 8 Nextorm projects at Version=1.1.7 from base; staged package consumers with a fresh `NUGET_PACKAGES`; SQLite publish `-r win-x64 -p:PublishAot=true -p:InvariantGlobalization=true`, server publish `-r win-x64 -p:PublishAot=true`; staged `TrimmerSingleWarn=false` (consumer-side measurement config, disclosed in `s01-instrument-note.md`). Exit 0 of the driver script proves pack + JIT-server + native-server + native-sqlite all succeeded. Logs: `s01-package-probes.log` (combined), `s01-package-pack.log`, `s01-package-native-sqlite-publish.log`, `s01-package-native-server-publish.log` (copied byte-identical into the evidence root, unmodified).

Normalization (`s01-normalize-sites.py`, exit 0 per profile, 0 unparsed IL lines): key = (IL code, owning assembly, normalized location = relative file :: member :: stable message feature).

- SQLite profile: 243 IL lines → **193 unique sites** (Nextorm 176, third-party 0, consumer 17, unknown 0). By code: IL3050 92, IL2026 34, IL2070 25, IL2060 18, IL2075 12, IL2072 4, IL2067 3, IL2090 3, IL2055 1, IL2111 1. By assembly: NextORM.Core 169, NextORM.Extensions 7; consumer nextorm.aot.runner 14, nextorm.aot.scenarios 3.
- Combined-server profile: 333 IL lines → **280 unique sites** (Nextorm 196, third-party 68, consumer 16, unknown 0). By code: IL3050 114, IL2026 60, IL2070 34, IL2060 22, IL2075 14, IL2072 12, IL2057 7, IL2067 4, IL2090 3, IL2111 4, IL2071 2, IL2093 2, IL2055 1, IL2077 1. By assembly: NextORM.Core 164, NextORM.Postgres 21, NextORM.ClickHouse 8, NextORM.SqlServer 2, NextORM.MySql 1; third-party Microsoft.Data.SqlClient 36, ClickHouse.Driver 25, System.Configuration.ConfigurationManager 5, Microsoft.Data.SqlTypes 2; consumer nextorm.aot.sqlprobe 16.

Evidence: `.pdca/issue-454-aot-warnings/rv1/s01-baseline-summary.md`, `s01-sqlite-unique-sites.json`, `s01-server-unique-sites.json`, `s01-sqlite-summary.md`, `s01-server-summary.md`, `s01-instrument-note.md`. Cross-check: the archived source-probe log normalizes to the identical 193-site SQLite set as the package profile.

Per-criterion DO state (not a verdict): S01 — evidence complete for CHECK (both profiles, exit 0, owner-separated sets); G01 — baseline portion produced, acceptance pending CHECK; G02 — unverified (no fixes in S01 by design); G03 — unverified (no native/JIT behavior runs in S01; publishes only); G04 — EF Core bridge untouched; G05 — no baseline test changes (no test changes at all); G06 — unverified (no behavior comparison run); G07 — unverified (no product change to build; no normal build run in S01).

Re-gather (CHECK → DO, action `s01-reconcile-warning-sites` round 1; preserved primary logs only, **no re-publish**, counters unchanged N=1/S01/r=1/n=1/3): owner verification `s01-verify-owners.ps1` exit 0 over 245 actually-used dlls — 58/58 third-party members verified to exactly one assembly identity, 0 unverified; metadata correction: `Microsoft.Data.SqlTypes.SqlVector\`1` (2 sites) is owned by `Microsoft.Data.SqlClient`, not a SqlTypes assembly. Reconciler `s01-reconcile-sites.py` (exit 0 per profile, py_compile exit 0) splits v1 merge groups by message signature + stable source-statement fingerprint: coverage SQLite 243/243 and server 333/333 IL lines accounted, 0 unparsed. SQLite v2: 193 base groups → **228 sites** (Nextorm **211**, third-party 0, consumer 17, unknown 0); confirmed duplicates 9 sites/12 extra merged; split groups 20→55; unresolved merged 3 sites/6 occurrences. Server v2: 280 base groups → **316 sites** (Nextorm **231**, third-party 68, consumer 17, unknown 0); confirmed duplicates 7/10; split groups 25→61; unresolved 7/14 (3 Nextorm identical-statement pairs + 4 third-party no-coordinate ILC pairs, listed explicitly). Evidence: `s01-reconciliation-summary.md`, `s01-baseline-summary-v2.md`, `s01-v2-sqlite-unique-sites.json`, `s01-v2-server-unique-sites.json`, `s01-v2-*-summary.md`, `s01-owner-verification.json`, `s01-reconcile-run.log`, `s01-verify-owners.log`. V1 outputs archived unchanged and superseded by v2; no denominator credited pending re-CHECK.

Re-gather round 2 (expert consultation, defect `s01-site-key-merge`; decision persisted at `.pdca/issue-454-aot-warnings/rv1/escalate-s01-site-key-merge-r1.md`): `s01-reconcile-round2.py` on the SAME preserved logs (no re-publish, exit 0; py_compile exit 0) applies the three verified semantic-context discriminators — AggregateTerminalRewriter `branch:avg` vs `branch:fallback-after-nullable-test`, CorrelatedQueryExpressionVisitor `call:wrapped-referenced-query` vs `call:membership-operation` (actual frozen path `src/nextorm.core/Visitors/Core/CorrelatedQueryExpressionVisitor.cs`), QueryPreparer.InjectJoinFilters `path:source-binding` vs `path:non-binding` — coordinates kept as provenance only. Coverage 243/243 SQLite and 333/333 server, 0 unparsed, every occurrence mapped exactly once. Revised totals: SQLite **231** (Nextorm **214**, third-party 0, consumer 17, unknown 0; IL3050 112), server **319** (Nextorm **234**, third-party 68, consumer 17, unknown 0; IL3050 131) — exactly the expert arithmetic expectations (SQLite 214/231, server 234/319; expectations, not accepted denominators). The 4 third-party ILC pairs remain retained documented member-level limits; confirmed duplicates remain merged. Evidence: `s01-round2-summary.md`, `s01-round2-mapping.json/.md` (every v2 site mapped), `s01-v3-sqlite-unique-sites.json`, `s01-v3-server-unique-sites.json`, `s01-v3-*-summary.md`, `s01-round2-run.log`. V2 outputs archived unchanged; S01 still uncredited pending re-CHECK.

#### CHECK record

Packaging re-gather round-trip (no verdict, no counter change): the first CHECK dispatch could not verify packet completeness — `check-handoff-s01-r1.md` lacked the terminating `<!-- end CHECK handoff -->` marker, and audit found the `## .NET toolchain and commands` slice truncated at its first `###` subheading (Semantic tooling + Specialists subsections missing; check.md itself and all other inlined sections were complete). Packet rebuilt in handoff order (complete check.md → verbatim overlay sections through subheadings → `## Cycle brief` with `mode: candidate`, defect history none, frozen candidate and evidence pointers → end marker); re-verified byte-for-byte against sources (855 lines, marker is the last line). No re-measurement, no candidate/evidence change. CHECK: not run to verdict yet — pending re-dispatch of the repaired packet. Counters unchanged: N=1, Step S01, r=1, n=1/3.

Verdict (batched re-CHECK on the repaired packet): **`not accepted`**, S01/G01 `unverified` (v1 denominators 176/196 not yet accepted: unreconciled merge groups + prefix-guessed owners), G04/G05 `met` for S01, G02/G03/G06/G07 `unverified` (campaign obligations, unchanged). Source report persisted verbatim: `.pdca/issue-454-aot-warnings/rv1/check-s01-r1-report.md`. Route: **CHECK → DO**, one consolidated re-gather action `s01-reconcile-warning-sites` round 1 (machine reconciliation of both profiles on preserved logs; confirm disputed owners by actually-used assembly metadata or mark `unknown`; no re-publish if data suffices; counters unchanged). Outcome recorded in `#### DO result` (v2: SQLite 228/Nextorm 211, server 316/Nextorm 231, 0 unparsed, owner verification 58/58, unresolved groups listed) — pending re-CHECK; baseline **not** credited, no change-producing step opened.

Expert consultation (defect key `s01-site-key-merge`, decision `escalate-s01-site-key-merge-r1.md` persisted verbatim): split all three Nextorm IL3050 pairs by verified semantic-context discriminators in both profiles; retain the four third-party ILC pairs as documented member-level resolution limits; no replan/republication/counter change. DO round 2 outcome recorded in `#### DO result` (v3: SQLite 231/Nextorm 214, server 319/Nextorm 234, matching the decision's arithmetic expectations without claiming them as accepted denominators; mapping in `s01-round2-mapping.json/.md`). CHECK verdict on round 2: **not yet run** — pending re-CHECK dispatch; no verdict recorded here.

Re-CHECK verdict: **`accepted`** for Step S01 (measurement increment only; #454 stays OPEN; campaign continues). Matrix: S01 `met`, G01 `met` (v3 denominators SQLite **214** Nextorm / server **234** Nextorm accepted as the measurement sets), G04/G05 `met` for S01, G02/G03/G06/G07 `unverified` (campaign obligations). Finding `s01-site-key-merge` confirmed fixed by round-2 semantic-context splits; 4 third-party ILC pairs remain a non-blocking member-level detail limit; future-delta label re-binding noted as a comparability condition. Route **CHECK → ACT** for S01: ACT to formalize one accepted measurement increment + v3 denominators; no baseline credit is recorded as accepted state yet in this write. Complete report persisted verbatim: `.pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md`. Counters unchanged: N=1, Step S01, r=1, n=1/3.

#### ACT record

Originating outcome: CHECK **accepted** (`.pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md`) — acceptance of the S01 measurement increment only. Step S01 is finalized as **one accepted measurement increment**: the v3 win-x64 baseline is credited as knowledge (denominators SQLite **214** / server **234** Nextorm sites, formalized in `## Baseline record`), with no product or test changes at any point in the step and no campaign `done` (#454 remains OPEN; G02/G03/G06/G07 remain unverified campaign obligations). Retained limits recorded at acceptance: four third-party ILC pairs at member grain; future deltas must re-bind semantic labels to the candidate's operations (line shifts/reformatting never count as disappearance). Handoff: step boundary — next action is the planner's boundary decision; no change-producing step is opened by ACT.

#### Lessons learned

Retrospective completed and persisted verbatim at `.pdca/issue-454-aot-warnings/rv1/retrospective-s01-r1.md`; recorded in full below by reference-identical copy:

## Ретроспектива ACT — S01

`N=1 · r=1 · n=1/3`. Разбор касается только измерительного шага S01. Зафиксированный baseline v3 не меняется: **214 сайтов Nextorm для SQLite и 234 для серверного профиля**.

1. **Измерение — полный разбор лога не гарантирует правильный подсчёт сайтов.** В v1 совпадение участника и текста предупреждения скрыло разные вызовы, а префикс namespace оказался ненадёжным признаком сборки. При следующем измерении стоит сразу проверять коллизии ключей по контексту вызова, спорных владельцев — по метаданным сборок, а неразличимые случаи явно оставлять на уровне участника. При сравнении с новым кандидатом семантические метки нужно заново привязать к коду, а не переносить номера строк. Доказательства: `s01-reconciliation-summary.md:16–41`, `s01-round2-mapping.md:6–42`, дефект `s01-site-key-merge`.
2. **Воспроизводимость — хранить первичные логи отдельно от нормализованных результатов.** Неизменные логи позволили провести две сверки без перепубликации. Переход v2 → v3 добавил по три сайта Nextorm на профиль при неизменном числе IL-строк; таблица соответствий показала, что изменился учёт, а не продукт. Для следующих замеров полезно сохранять исходные логи, предыдущие версии наборов ключей и отображение между ними. Доказательства: `s01-round2-summary.md:5–38`, `s01-round2-run.log:1–3`.
3. **Передача — проверять полноту пакета до отправки.** В первом пакете отсутствовал конечный маркер, а вложенный раздел .NET был обрезан на подзаголовке. Это потребовало повторной передачи без изменения кандидата или счётчиков. Перед следующей отправкой стоит сверять с источником границы вложенных разделов, включая подзаголовки, и проверять последнюю строку. Доказательство: `.pdca/status/issue-454-aot-warnings-1.md:112–114,179–183`.

**Пределы.** Использованы существующие отчёты; новых прогонов и проверок не было. Сопоставимость будущего кандидата и поведение Native AOT/JIT не установлены. Terminal/STOP-отчёта для S01 нет; запись ACT на момент передачи ещё не оформлена.

**Сигнал завершения:** ретроспектива S01 завершена; отчёт готов для записи в `#### Lessons learned`.

#### Revision history

none

#### Defect history

- `s01-site-key-merge` | observed: CHECK r1 n=1/3 (v1 merge groups + prefix-guessed owners left S01/G01 unverified) | fixes applied: round 1 v2 reconciliation (message/fingerprint splits; owner metadata verification 58/58 with SqlVector correction) + round 2 semantic-context splits of the 3 Nextorm IL3050 pairs (v2 outputs archived, v3 sets produced) | evidence: `check-s01-r1-report.md`, `s01-reconciliation-summary.md`, `s01-owner-verification.json`, `s01-round2-summary.md`, `s01-round2-mapping.json/.md`, `s01-v3-*-unique-sites.json` | last recurrence/escalation outcome: escalated to expert review; decision `escalate-s01-site-key-merge-r1.md` applied in round 2; fixed/verified — re-CHECK `accepted` (`check-s01-r1-accepted.md`), defect closed at S01 ACT

#### Changed files

Task-owned artefacts only, all under `.pdca/` (no product/test change):

- `.pdca/issue-454-aot-warnings/rv1/preparation.md` → preparation record r1
- `.pdca/issue-454-aot-warnings/rv1/plan-r1.md` → PLAN r1 preserved verbatim
- `.pdca/status/issue-454-aot-warnings-1.md` → this campaign status (created this cycle)
- `.pdca/issue-454-aot-warnings/rv1/publish-aot-package-probes-win.py` → measurement instrument (adapted copy, evidence root)
- `.pdca/issue-454-aot-warnings/rv1/s01-normalize-sites.py` → unique-site normalizer
- `.pdca/issue-454-aot-warnings/rv1/s01-*.log` → raw publish logs (source attempt + package run; unmodified)
- `.pdca/issue-454-aot-warnings/rv1/s01-*-unique-sites.json`, `s01-*-summary.md`, `s01-baseline-summary.md`, `s01-instrument-note.md` → baseline results
- `.pdca/issue-454-aot-warnings/rv1/check-handoff-s01-r1.md` (+ template/assembler) → CHECK handoff packet
- `.pdca/issue-454-aot-warnings/rv1/check-s01-r1-report.md` → CHECK report r1 persisted verbatim (not accepted)
- `.pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md` → accepted CHECK report persisted verbatim (S01 measurement accepted)
- `.pdca/issue-454-aot-warnings/rv1/retrospective-handoff-s01-r1.md` (+ template/assembler) → ACT retrospective handoff packet (mode: retrospective)
- `.pdca/issue-454-aot-warnings/rv1/s01-reconcile-sites.py`, `s01-verify-owners.ps1`, `s01-reconcile-round2.py` → re-gather instruments (evidence root)
- `.pdca/issue-454-aot-warnings/rv1/escalate-s01-site-key-merge-r1.md` → expert consultation decision persisted verbatim
- `.pdca/issue-454-aot-warnings/rv1/retrospective-s01-r1.md` → ACT retrospective report persisted verbatim (recorded in `#### Lessons learned`)
- `.pdca/issue-454-aot-warnings/rv1/s01-v3-*-unique-sites.json`, `s01-v3-*-summary.md`, `s01-round2-mapping.json/.md`, `s01-round2-summary.md`, `s01-round2-run.log` → round-2 results
- `.pdca/issue-454-aot-warnings/rv1/s01-v2-*-unique-sites.json`, `s01-v2-*-summary.md`, `s01-reconciliation-summary.md`, `s01-baseline-summary-v2.md`, `s01-owner-verification.json`, `s01-reconcile-run.log`, `s01-verify-owners.log` → re-gather results

#### Git state

status path: `.pdca/status/issue-454-aot-warnings-1.md` — created this cycle; this ACT finalization commits **only this file** (hash recorded in the post-commit pending update appended below — that record itself stays uncommitted, no amend). Frozen candidate base HEAD `ba563854e0bedc9576ff129557fb642d2a3ed843`, branch `issue-454-aot-warnings`. No product/test file was modified at any point in S01; nothing else is staged; push/merge never. Evidence under `.pdca/issue-454-aot-warnings/rv1/` stays local/gitignored (only `.pdca/status/**` is versioned). Post-commit record (pending, uncommitted by design — no amend, no extra commit): ACT status committed as `8446497837c022f63bd6d756b3364f1aa18d87e2` (`chore(pdca): #454 accept Step S01 win-x64 AOT baseline (N=1 r=1)`, sole file in commit); current HEAD is that commit, frozen candidate base remains `ba563854e0bedc9576ff129557fb642d2a3ed843`; not pushed. Boundary bookkeeping for S02 rotation (plan persistence + checkpoint/seed rotation in this write) is likewise uncommitted pending; HEAD remains `8446497837c022f63bd6d756b3364f1aa18d87e2`; no commit in this dispatch.

#### Progress log

See the shared `## Progress log` (last section of this file) — cycle N=1, Step S01.

### Step S02 — aggregate-terminal rewriting slice (first product-change increment)

#### Current state

- task: `issue-454-aot-warnings` · form: `incremental` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1`
- scope: `S02 only — aggregate-terminal rewriting in AggregateTerminalRewriter.cs:23–50,62–81 plus directly necessary support; preserve non-generic interface projection entry point :18–23,85–97 behavior; all other warning clusters out of scope` · status path: `.pdca/status/issue-454-aot-warnings-1.md`
- goal: `S02-A01..A03 (warning reduction ≥1 genuine net target-site removal either profile; behavior preserved incl. live-provider + native evidence; build TreatWarningsAsErrors zero warnings)` — the PLAN record and §Original task are authoritative
- phase: `DO` · record: `open` · outcome: `pending`
- source: `boundary PLAN (s02-plan-r1.md)` · context refs: `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md`, `.pdca/issue-454-aot-warnings/rv1/plan-r1.md`
- criteria: `S02-A01..A03 + G01–G07 (r1)` — exact text in §PLAN record `r1` (source: `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md`), not retyped here
- original task: see `## Original task` (sole verbatim copy in the campaign container)
- checkpoint verified before first write: HEAD `8446497837c022f63bd6d756b3364f1aa18d87e2`, branch `issue-454-aot-warnings`, only this status file modified; accepted basis v3 (SQLite 214 / server 234 Nextorm); S01 closed

#### PLAN record

##### r1

Complete original preserved verbatim at `.pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md` (accessible reference; recorded unchanged, not reformatted or translated).

#### Approval record

`not applicable: autonomous mode`

#### DO result

Implementation status: **candidate implemented, verification in progress** (no verdict here). Recovery note: a transport error interrupted the first DO attempt; on retry the persisted state was verified intact (HEAD `84464978`, Step S02 already opened, product/test changes present) and DO resumed from that checkpoint without duplicating work or counters (N=2/S02/r=1/n=1/3 unchanged).

Implementation (aggregate-terminal rewriting slice only):
- `AggregateTerminalRewriter.cs`: count branch emits `Expression.Constant(Array.Empty<object>())` instead of `Expression.NewArrayInit` (empty params array for `count(*)`/`count_big(*)`); generic aggregate closure (`sum/min/max/stdev/stdevp/var/varp`) now goes through `CloseAggregate` — enumerated scalar value types take a statically closed route (closed `MethodInfo` read from a typed delegate over the marker method, e.g. `((Func<T?,T?>)Functions.sum<T>).Method`; no runtime generic construction for those shapes), unenumerated shapes (e.g. enum selectors) fall back to the previous single `MakeGenericMethod` call site, preserving JIT behavior. Non-generic `IAggregateProjectionHost.SelectAggregateProjection` entry point unchanged.
- Directly necessary support: count-shape consumers accept the constant empty-array shape alongside the existing `NewArrayInit` shape — `NormSqlTranslator.cs` (count branch), `InMemoryGrouping.cs`, `InMemoryGroupBy.cs`, `SourceDataContext.IsCount`.
- Added test (additions only, no baseline test changed): `CorrelatedQueryTests.VariabilityTerminalInWhere_ShouldRenderCorrelatedScalarSubquery` (SQLite SQL-generation; Stdev/Stdevp/Var/Varp correlated shapes).

Retained slice sites (explicit): the four `Expression.Lambda(body, parameters)` IL3050 constructions stay — probe evidence (temporary console probe, not product): `Expression<TDelegate>.Update` has no `RequiresDynamicCode` but rejects a body whose type differs from the selector delegate return (AVG `int -> double?`, nullable variability), and the unannotated `Expression.Lambda(Type, …)` overload needs a runtime delegate `Type` built via `MakeGenericType` (itself IL3050); no semantics-preserving route eliminates those four without introducing an equivalent dynamic operation. Analyzer build (`-p:EnableAotAnalyzer=true -p:EnableTrimAnalyzer=true -p:TrimmerSingleWarn=false`, TreatWarningsAsErrors) on `nextorm.core` shows exactly those 4 Lambda IL3050 + 1 fallback `MakeGenericMethod` IL2060/IL3050 pair in the rewriter file (per TFM), and no warnings in the dispatch helpers.

Candidate evidence so far (exit codes; full logs under evidence root):
- Normal builds 0 warnings/0 errors, rc=0: `nextorm.core` (Debug), `nextorm.file`, `nextorm.web`.
- `dotnet test tests/nextorm.sqlite.tests -c Debug` rc=0: 2493 total, 2492 passed, 1 skipped (pre-existing env-gated LOB probe), 0 failed (`s02-sqlite-tests.log`); filtered `CorrelatedQueryTests` 33/33 rc=0.
- SQL-generation regressions rc=0: postgres T303/Correlated/T279 filter 291/291 (`s02-postgres-sqlgen-tests.log`); clickhouse 44/44 (`s02-clickhouse-sqlgen-tests.log`); sqlserver 287/287 (`s02-sqlserver-sqlgen-tests.log`).
- `dotnet test tests/nextorm.core.tests -c Debug --filter InMemory|Aggregate` rc=0: 553/553 (`s02-core-inmemory-tests.log`).
- Live SQLite (in-process): `CorrelatedAggregateBranchCoverage4Tests` 7/7 rc=0 (`s02-sqlite-live-tests.log`).
- Live Postgres via wslc: **unverified gap** — at retry, `wslc.exe ps` and `ps -a` list no containers (a `postgres:17.12` at 127.0.0.1:55432 existed earlier in this attempt and was gone on retry); no Postgres live pass is claimed. Serialized lane respected (single test host at a time; no Podman started).

Candidate warning measurement (frozen identity above; one measurement, driver exit 0, 2026-12-13T15:17:19Z→15:19:55Z; details `s02-warning-delta-summary.md`): raw IL lines SQLite 243→**240**, server 333→**330** (−3/−3, no collateral outside the slice). Comparable v1-method sets (baseline v1 reproduced exactly on preserved S01 logs): SQLite Nextorm 176→**175**, server 196→**195** (net **−1** per profile; third-party/consumer/unknown unchanged; removed 3 keys / new 2 keys per profile, all inside `AggregateTerminalRewriter`). Semantic slice accounting (v3 labels re-bound): 9→6 per profile — retained 4 Lambda IL3050, removed `NewArrayInit` IL3050 ×1 (operation eliminated) and `Rewrite` `MakeGenericMethod` IL2060/IL3050 ×4, new fallback `CloseAggregate` `MakeGenericMethod` IL2060/IL3050 ×2 charged to S02. Per-criterion DO state (not a verdict): S02-A01 — candidate evidence shows net removal in both profiles (≥1 genuine operation eliminated: `NewArrayInit`); S02-A02 — JIT/SQLite-live/SQL-gen evidence above, Postgres live + server native **unverified** (no wslc containers / Docker endpoint at run time); S02-A03 — normal builds 0 warnings rc=0.

Native/JIT controls (published consumers from the measurement): `AotNativeRunTests` (SQLite native runner vs JIT oracle) **Pass**, clean rerun rc=0 (`s02-native-sqlite-harness2.log`); native evidence `s02-native-sqlite-run.log`/`s02-native-sqlite-oracle.md` shows `correlated-count` and `correlated-sum` pass in the native binary with values equal to JIT (`correlated-sum … 1:12;2:null;…`). Combined harness run rc=1 only because `AotSqlProbeNativeServerTests` failed its live-provider availability assertion (no Docker/Testcontainers endpoint, no wslc servers) — preserved failure log `s02-native-harness.log`, server-profile native/live remains **unverified**, not a product pass/fail claim.

Cached-path perf acceptance (run anyway as candidate evidence; `s02-perf-note.md`): `dotnet run --project benchmarks/nextorm.benchmark -c Release -- --anyCategories=acceptance` rc=0, BDN global 99.37 s (≤4 min), 12 benchmarks. Cached/prepared ratio candidate **1.12** vs baseline **1.87** (`docs/specs/performance/acceptance-benchmarks.md`); allocated ratio 5.93 vs 7.42 — no comparable ratio growth (individual Means noise-dominated on this host, as the baseline doc itself warns). BDN artifacts restored after the run.

Pending at this write: candidate commit, CHECK packet.

#### CHECK record

`not run: DO in progress`

#### ACT record

`pending`

#### Lessons learned

`pending: retrospective not yet conducted`

#### Revision history

none

#### Defect history

- `s01-site-key-merge` | observed: CHECK r1 (S01) | fixes applied: rounds 1-2 | evidence: `.pdca/issue-454-aot-warnings/rv1/s01-round2-summary.md` | last recurrence/escalation outcome: fixed/verified at S01 ACT; none open for S02

#### Changed files

- `.pdca/status/issue-454-aot-warnings-1.md` → Step S02 opened; DO result/progress recorded
- `src/nextorm.core/Visitors/Aggregates/AggregateTerminalRewriter.cs` → S02 slice: constant empty count array; statically-closed aggregate dispatch with single fallback
- `src/nextorm.core/Visitors/Sql/NormSqlTranslator.cs` → count branch accepts constant empty-array shape
- `src/nextorm.core/DataContext/InMemory/Aggregates/InMemoryGrouping.cs`, `InMemoryGroupBy.cs` → aggregate selector extraction accepts constant empty-array shape
- `src/nextorm.core/DataContext/SourceDataContext.cs` → `IsCount` accepts constant empty-array shape
- `tests/nextorm.sqlite.tests/SqlGeneration/Plan/CorrelatedQueryTests.cs` → added variability correlated test (additive only)
- `.pdca/issue-454-aot-warnings/rv1/s02-*.log`, `s02-candidate*.diff` → candidate evidence logs and frozen-identity diffs (src-only diff sha256 `fb2b3110c99e32030b0be81753828f7eb0835d15d6059e534d79e5c4b84a3e9a` at freeze; status excluded as bookkeeping)
- `.pdca/issue-454-aot-warnings/rv1/s02-package-*-publish.log`, `s02-*-unique-sites.json`, `s02-*-summary.md`, `s02-baseline-*-v1-repro.*` → candidate measurement raw logs + normalized sets (both profiles + baseline v1 repro)
- `.pdca/issue-454-aot-warnings/rv1/s02-warning-delta-summary.md`, `s02-perf-note.md`, `s02-perf-baseline-extract.txt` → delta accounting + perf acceptance note
- `.pdca/issue-454-aot-warnings/rv1/s02-native-harness.log`, `s02-native-sqlite-harness*.log`, `s02-native-sqlite-run.log`, `s02-native-sqlite-oracle.md`, `s02-jit-sqlite-results.log` → native/JIT harness evidence (SQLite pass; server unavailable-provider failure preserved)

#### Git state

status path: `.pdca/status/issue-454-aot-warnings-1.md` — modified this cycle · tracked (durable on disk; candidate commit in this step per dispatch, hash recorded when committed) · HEAD at DO start `8446497837c022f63bd6d756b3364f1aa18d87e2`, branch `issue-454-aot-warnings`; nothing pushed/merged

#### Progress log

See the shared `## Progress log` (last section of this file) — cycle N=2, Step S02.

## Campaign outcome

(empty while running)

## Lessons learned

pending

## Progress log

2026-12-12T18:40:35Z | DO | N=1 Step=S01 | r=1 | n=1/3 | preparation written (.pdca/issue-454-aot-warnings/rv1/preparation.md@r1) | .pdca/issue-454-aot-warnings/rv1/preparation.md
2026-12-12T18:40:58Z | DO | N=1 Step=S01 | r=1 | n=1/3 | runtime campaign status created (Status: running); PLAN r1 preserved verbatim | .pdca/status/issue-454-aot-warnings-1.md; .pdca/issue-454-aot-warnings/rv1/plan-r1.md
2026-12-12T18:52:15Z | DO | N=1 Step=S01 | r=1 | n=1/3 | source-probe attempt exit 1 (ILCompiler 11.0.0 pin vs SDK 11.0.101 runtime; instrumentation invalidity, archived, no baseline taken) | .pdca/issue-454-aot-warnings/rv1/s01-sqlite-source-publish-failed.log
2026-12-12T18:52:15Z | DO | N=1 Step=S01 | r=1 | n=1/3 | package-consumer instrument adapted to win-x64 (RID + repo-root index only) and validated (py_compile exit 0) | .pdca/issue-454-aot-warnings/rv1/publish-aot-package-probes-win.py; .pdca/issue-454-aot-warnings/rv1/s01-instrument-note.md
2026-12-12T18:52:15Z | DO | N=1 Step=S01 | r=1 | n=1/3 | win-x64 package publishes exit 0 (SQLite + combined server, SDK 11.0.101, base ba563854) | .pdca/issue-454-aot-warnings/rv1/s01-package-native-sqlite-publish.log; .pdca/issue-454-aot-warnings/rv1/s01-package-native-server-publish.log
2026-12-12T18:52:15Z | DO | N=1 Step=S01 | r=1 | n=1/3 | normalization complete: SQLite 193 unique sites (Nextorm 176), server 280 unique sites (Nextorm 196, third-party 68), 0 unparsed | .pdca/issue-454-aot-warnings/rv1/s01-baseline-summary.md
2026-12-12T18:52:15Z | DO | N=1 Step=S01 | r=1 | n=1/3 | DO complete; CHECK handoff packet ready; verdict pending CHECK | .pdca/issue-454-aot-warnings/rv1/check-handoff-s01-r1.md
2026-12-13T14:13:49Z | CHECK | N=1 Step=S01 | r=1 | n=1/3 | packaging re-gather: packet lacked end marker and toolchain slice was truncated; rebuilt complete (855 lines, marker last), re-verified byte-for-byte; no verdict, counters unchanged, no re-measurement | .pdca/issue-454-aot-warnings/rv1/check-handoff-s01-r1.md
2026-12-13T14:20:47Z | CHECK | N=1 Step=S01 | r=1 | n=1/3 | CHECK verdict not accepted (S01/G01 unverified; G04/G05 met for S01; G02/G03/G06/G07 unverified); route CHECK -> DO action s01-reconcile-warning-sites round 1; report persisted verbatim | .pdca/issue-454-aot-warnings/rv1/check-s01-r1-report.md
2026-12-13T14:20:47Z | DO | N=1 Step=S01 | r=1 | n=1/3 | re-gather round 1 on preserved logs (no re-publish): owners 58/58 verified (SqlVector corrected to Microsoft.Data.SqlClient); v2 SQLite 228 (Nextorm 211), server 316 (Nextorm 231), 0 unparsed; unresolved groups listed; counters unchanged, baseline not credited | .pdca/issue-454-aot-warnings/rv1/s01-reconciliation-summary.md
2026-12-13T14:40:11Z | DO | N=1 Step=S01 | r=1 | n=1/3 | expert consultation under defect s01-site-key-merge persisted; round 2 semantic-context splits applied on preserved logs (exit 0): v3 SQLite 231 (Nextorm 214), server 319 (Nextorm 234), 0 unparsed, expectations matched; counters unchanged, baseline not credited, re-CHECK pending | .pdca/issue-454-aot-warnings/rv1/escalate-s01-site-key-merge-r1.md; .pdca/issue-454-aot-warnings/rv1/s01-round2-summary.md
2026-12-13T14:46:58Z | CHECK | N=1 Step=S01 | r=1 | n=1/3 | CHECK verdict accepted for S01 measurement increment (v3 denominators SQLite 214 / server 234; others campaign obligations unverified); route CHECK -> ACT; report persisted verbatim; no baseline credit formalized yet, ACT retrospective pending | .pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md
2026-12-13T14:49:30Z | ACT | N=1 Step=S01 | r=1 | n=1/3 | ACT S01 finalized: accepted measurement increment credited as baseline knowledge (v3), retrospective recorded in Lessons learned, defect s01-site-key-merge closed fixed/verified; campaign still running, resume = boundary planner call; #454 OPEN | .pdca/issue-454-aot-warnings/rv1/retrospective-s01-r1.md; .pdca/issue-454-aot-warnings/rv1/check-s01-r1-accepted.md
2026-12-13T14:50:08Z | ACT | N=1 Step=S01 | r=1 | n=1/3 | ACT status update committed (sole file): 8446497837c022f63bd6d756b3364f1aa18d87e2; this hash record is pending uncommitted by design; not pushed | .pdca/status/issue-454-aot-warnings-1.md
2026-12-13T15:01:30Z | PLAN | N=2 Step=S02 | r=1 | n=1/3 | boundary decision: S02 authorized (aggregate-terminal rewriting slice), plan persisted verbatim; S01 closed at N=1, counters/history preserved; step record to be opened by incoming executor | .pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md
2026-12-13T15:08:47Z | DO | N=2 Step=S02 | r=1 | n=1/3 | DO started: checkpoint verified (HEAD 84464978, only status modified, basis v3, S01 closed); Step S02 opened by fresh executor as sole writer/committer | .pdca/status/issue-454-aot-warnings-1.md; .pdca/issue-454-aot-warnings/rv1/s02-plan-r1.md
2026-12-13T15:17:09Z | DO | N=2 Step=S02 | r=1 | n=1/3 | recovered after transport error: persisted S02 state verified intact (HEAD 84464978, S02 opened, implementation present), resumed without counter change; builds/tests/live-SQLite evidence recorded; Postgres live unverified (wslc lists no containers); candidate frozen (src diff sha256 fb2b3110), measurement pending | .pdca/issue-454-aot-warnings/rv1/s02-sqlite-tests.log; .pdca/issue-454-aot-warnings/rv1/s02-sqlite-live-tests.log; .pdca/issue-454-aot-warnings/rv1/s02-candidate-src.diff
2026-12-13T15:23:48Z | DO | N=2 Step=S02 | r=1 | n=1/3 | candidate measurement exit 0 (both profiles): IL lines 240/330 vs baseline 243/333; v1-method Nextorm 175/195 vs 176/196 (net -1/profile); native SQLite harness Pass (correlated-count/sum equal JIT), server harness unavailable-provider failure preserved; perf acceptance rc=0 ratio 1.12 vs baseline 1.87; commit + CHECK packet pending | .pdca/issue-454-aot-warnings/rv1/s02-warning-delta-summary.md; .pdca/issue-454-aot-warnings/rv1/s02-native-sqlite-oracle.md; .pdca/issue-454-aot-warnings/rv1/s02-perf-note.md
