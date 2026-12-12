# Cycle status: issue-423-product-remainder / cycle 2

## Current state

- task: `issue-423-product-remainder` · form: `cycle` · specialized skill: `coder+.NET` (`pdca` + `pdca-coder` + `pdca-dotnet`; project overlay `nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1/3`
- scope: весь остаток #423 — 11 открытых строк (3 P-02 на опубликованных пакетах 1.0.2, 7 подстрок R-BUCKET, 1 R-CH-I04B) плюс построчная привязка 157 ранее принятых строк (125 + 32 met) закрытой матрицы из 168 и обязательных критериев GH-01–GH-08, R-REG, R-DOC-API, R-P02-PUBLISHED; цикл N=1 закрыт incomplete/STOP и не возобновляется · status path: `.pdca/status/issue-423-product-remainder-2.md`
- goal: завершённая реализация всего продуктового остатка #423 в ветке `issue-423-softfactory` — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `closed` · outcome: `incomplete/STOP`
- blockers: none at plan pin; proof gaps to be gathered in DO (см. §PLAN record)
- source: driver dispatch (autonomous, no approval gate); context refs: §PLAN record `r1` pinned at `.pdca/issue-423-product-remainder-2/rv1/plan.md`; закрытые записи N=1 read-only: `.pdca/status/issue-423-product-remainder-1.md`, `.pdca/issue-423-product-remainder/**`
- criteria: `GH-01`–`GH-08`, `R-BUCKET`, `R-SQLITE-P02`, `R-MARIA-P02`, `R-CH-P02`, `R-CH-I04B`, `R-REG`, `R-DOC-API`, `R-P02-PUBLISHED` — exact text in §PLAN record `r1` (source: `.pdca/issue-423-product-remainder-2/rv1/plan.md`, sha256 `3a00b8c1ffeff2b8a42068dcc268f8c227965df5a2cb88185907fc64d2c0676c`), not retyped here
- evidence_root: `.pdca/issue-423-product-remainder-2/rv1/` (attempts under `attempts/`)
- compatibility mode: `backward-compatible` (baseline = tests present at task start; do not change/delete/skip/weaken baseline tests; additive tests allowed; a required unauthorized public-contract/baseline-test change is DO→ACT stop)

## Original task

Пользовательская задача дословно:

> давай продолжим реализацию задачи 423, которая находится в отдельном бранче

Решения пользователя, перенесённые дословно:

> Весь остаток — whole remainder (all 38 unmet + 5 unverified product rows), not a single-provider pilot; `Autonomous + автокоммит ACT` — autonomous, auto-commit only in ACT on branch issue-423-softfactory, no approval gates.

Новый факт пользователя дословно (из диспетча драйвера):

> Published packages (primary-verified today on nuget.org flatcontainer): `Nextorm.Extensions.ClickHouse` / `MySql` / `Sqlite` / `MariaDb` latest = **1.0.2** (versions 1.0.0, 1.0.1, 1.0.2). `Nextorm.Scaffold[.linux-x64]` is still **1.1.3** — the CLI tool may NOT contain the fixes; the programmatic generator packages 1.0.2 are the route. DO must verify the actual entry points in the restored 1.0.2 packages; do not assume the CLI. No access/edit/publish in `nextorm.extensions`; consume exact IDs from nuget.org only.

> P-02 rows fixed upstream: nextorm.extensions#3 CLOSED commit `c829aad25a2f73347cc33ac7dd907c74ada67576` (MariaDB/MySQL `int(11)` display-width, author verified live MariaDB 11.4); nextorm.extensions#4 CLOSED commit `c16743133d3728b471d062848117a49789c2a263` (SQLite declared `DEFAULT 7` via `dflt_value`, emits NextORM 1.1.6 `ColumnDefaultAttribute`); nextorm.extensions#5 CLOSED commit `0827d1d164e89cc2e096fe251fde3b9fb6a06c49` (ClickHouse `Nullable` unwrap + publication).

## PLAN record

### r1

- Закреплённый PLAN — авторитетный полный оригинал: {"path": ".pdca/issue-423-product-remainder-2/rv1/plan.md", "sha256": "3a00b8c1ffeff2b8a42068dcc268f8c227965df5a2cb88185907fc64d2c0676c"}
- Полный текст плана запинен дословно по этому пути (не переписан, не переведён, не сокращён); точный ref выше — канонический источник критериев этого цикла.
- Терминальное решение PLAN (после финального CHECK `CHECK → PLAN`): `original task is infeasible under the stated constraints`, переход `PLAN → ACT` с `incomplete/STOP`, без `r=2`. Полный оригинал запинен дословно: {"path": ".pdca/issue-423-product-remainder-2/rv1/plan-terminal-decision.md", "sha256": "72dec18ce2cd9e6a6f855920f5e45f95293ffcc6c9e561f7012d1585e07d2c76"}. План r1 остаётся неизменным; критерии не ослаблены.

## Approval record

`not applicable: autonomous mode`

## DO result

Кандидат готов к передаче на CHECK (вердикт не выносится): HEAD `290e00e8961652105b5e8b1ac22fa2679feda118`, продуктовых/тестовых/docs изменений в N=2 нет (`git status --porcelain` — только предсуществующая hash-note N=1 и новый статус-файл). Статус реализации и статус доказанности ниже разделены.

| ID | единица | состояние | критерии | доказательства |
|---|---|---|---|---|
| U-P02 | P-02 на опубликованных 1.0.2 | done (CH proof; SQLite/Maria — точный gap входа) | `R-CH-P02`, `R-SQLITE-P02`, `R-MARIA-P02`, `R-P02-PUBLISHED` | `units/p02/summary.md`, `units/p02/pkg-api-dump.log` |
| U-GH04 | GH-04 required-column пробы | done | `GH-04` | `units/offline/logs/*-gh04.log` (6 провайдеров) |
| U-GH05 | GH-05 type/tighten пробы | done | `GH-05` | `units/offline/logs/*-gh05-*.log` (6 провайдеров) |
| U-BKT7 | R-BUCKET 7 подстрок (.b/.e/.f) | done | `R-BUCKET` (mysql b/e, mariadb b/e, sqlserver e, clickhouse b/f) | `units/offline/logs/*-bucket-e.log`, `clickhouse-bucket-f-ch.log`, `units/live/logs/*-onedb-*` |
| U-CH-I04B | ClickHouse opt-out distinct | done | `R-CH-I04B` | `units/offline/logs/clickhouse-ch-optout.log`, `units/live/logs/clickhouse-fkcheck-catalog.log` |
| U-GH06 | GH-06 one-DB live | done | `GH-06`, `GH-07` (частично, через .e/.f) | `units/live/summary.md`, `units/offline/logs/*-tablesuffix-gen.log` |
| U-REG | R-REG построчная привязка | done (с точным пределом 65 неперечисленных ключей) | `R-REG`, `GH-01`–`GH-03`, `GH-08`, `R-DOC-API` | `units/rreg/binding.tsv` sha256 ec92a5a5…, `units/rreg/binding.md`, `units/rreg/logs/` |

Per-row реализация/доказанность (ключевые): R-CH-P02 — метаданные+live на 1.0.2 exit 0, `Nullable(Int32)`→`int?`; R-SQLITE-P02 — каталог 1.0.2 отдаёт dflt_value=7, программный генератор в пакете отсутствует (gap входа); R-MARIA-P02 — live MariaDB 11.4 каталог 1.0.2 отдаёт int(11)+nullable, генератор-gaps аналогично; GH-04/GH-05 — точные отказы+empty-tables без DEFAULT по 6 провайдерам; R-BUCKET .b — one-DB TableSuffix live mysql/mariadb/clickhouse (SS/SQLite — указатели N=1, код не менялся); .e — bucket-API отказы mysql/mariadb/sqlserver/clickhouse; .f CH — конкретный cross-bucket отказ fk_xdb_child_parent, 0 артефактов; R-CH-I04B — opt-out после истории = null, opt-in точный отказ, live fkcheck без FK DDL. Точные пробелы перечислены в CHECK handoff.

### Re-gather round 1 (CHECK → DO, evidence-only)

Полный отчёт: `.pdca/issue-423-product-remainder-2/rv1/units/re-gather-r1/summary.md`. Кандидат start=end `290e00e…` (HEAD, porcelain, diff --stat только предсуществующая hash-note N=1).

- `p02-sqlite-102-entry` / `p02-mariadb-114-102-entry` (round 1/2): исчерпывающий осмотр всего восстановленного графа 1.0.2 (все типы public+nonpublic в 9 сборках Nextorm-семейства, `units/p02/logs-graph-dump-r1.log`, exit 0) — программного генератора для SQLite/MySql/MariaDb нет ни в пакетах 1.0.2, ни в зависимостях 1.1.5; точная missing-entry диагностика, catalog-пробы не повторялись, 0/0 неприменим без входа. Строки остаются `unverified`.
- `ch-fk-explicit-off-input` (round 1/2): публичная поверхность ClickHouse FK перечислена (6 методов, запись без флага, toggle отсутствует — grep 0 hits); различающие входы на эквивалентной seeded history (`units/offline/logs/clickhouse-ch-fk-off-r1.log`, exit 0): control null; declared-FK модель — отказ проекции, файлы неизменны; opt-in отказ затем Generate null; null-fk ArgumentNullException. Отдельного explicit-off входа не существует; replay не переименован. R-CH-I04B остаётся `unverified`.
- `reg-whole168-key-join` (round 1/2): 168 уникальных ключей восстановлены из авторитетных составляющих в версионированных статус-файлах (`units/rreg/binding-v2.tsv` sha256 `34ffdd939bc38e85b365c9ba1f99140eb26ee30edd6136a24d61e7d4f502a3ef`): 103 audit (68 met) + 20 SQLite v2 (13 met) + 45 preserved base (44 met + default-7 unmet) = 168; 125 carried met сходится по трём источникам; 28 ключей на провайдера, множества непересекающиеся. Оригинальные TSV отсутствуют в worktree и git (записано как предел); join — по составляющим с перекрёстными счётчиками.

### Re-gather round 2/2 (CHECK → DO, evidence-only, final)

Полный отчёт: `.pdca/issue-423-product-remainder-2/rv1/units/re-gather-r2/summary.md`. Кандидат start=end `290e00e…`.

- `p02-sqlite-102-entry` / `p02-mariadb-114-102-entry`: unfiltered callable-surface (все публичные члены всех видимых типов; LOAD_OK/GETTYPES_OK без ошибок загрузки) + package-asset листинг точных 1.0.2 nupkg — генератора нет; граница зафиксирована, probes не повторялись.
- `ch-fk-explicit-off-input`: полные сигнатуры 6 методов + FK-record верифицированы рефлексией кандидатной сборки; `DataContextBuilder` FK-членов 0; отдельного off-входа нет, nav/null не перезапускались.
- `reg-whole168-key-join`: `binding-v3.tsv` (sha256 `5eef016570acfe703f926fdaa56fc2fb97f1cf68ec8bc4fade68157ca26fd8e3`) — точные prior-run указатели + equivalence/fresh-run базы по строкам (96 bound-fresh-run / 72 bound-equivalence); P-01.b×6 привязан свежим targeted-прогоном (null + files unchanged, все провайдеры), SS P-02 — точный prior run + diff-эквивалентность, SQLite v2 — погрупповые указатели.

## CHECK record

Verdict: `not accepted` — complete original report as returned, pinned verbatim (one-character fidelity correction `DocFx`→`DocFX` per driver relay) at {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-1.md", "sha256": "a930dd069e57deb1560a90491790258943bfe0c2732c7b26dd536de2fe09c91d"} (judged handoff receipt MATCH in `check-handoff-receipt.log`). Routing: `CHECK → DO`, ONE consolidated evidence-only re-gather, round 1 of 2 (actions `p02-sqlite-102-entry`, `p02-mariadb-114-102-entry`, `ch-fk-explicit-off-input`, `reg-whole168-key-join`); counters unchanged (`N=2`, `r=1`, `n=1/3`); candidate unchanged `290e00e8961652105b5e8b1ac22fa2679feda118`.

Recheck verdict: `not accepted` — complete original report as returned, pinned verbatim at {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-2.md", "sha256": "fcb78cfda44da64b8f4599b41e95697d3a945271b709fe0bc04201d1a0b5d8af"} (round-1 receipt MATCH in `check-handoff-receipt-2.log`). Routing: `CHECK → DO` round 2/2 evidence-only (unfiltered callable-surface/package-asset check; complete CH FK signatures/config inputs; exact prior runs + input equivalence for carried rows starting with P-01.b×6, SQL Server P-02, SQLite v2); counters unchanged.

Final verdict: `not accepted` — complete original report as returned, pinned verbatim at {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-final.md", "sha256": "0ad719d0cc7b27ddb2bf60ce8e3c5871ab8817d3a67decb93371c90c1bd06c9e"} (round-2 receipt MATCH in `check-handoff-receipt-3.log`). Matrix: 40 `met` / 0 `unmet` / 3 `unverified` residual pairs; whole-168 binding `unverified` (165 = upper bound, not an accepted count). Routing: `CHECK → PLAN` (exact-route defect in `R-P02-PUBLISHED`); counters unchanged (`N=2`, `r=1`, `n=1/3`).

## ACT record

Outcome: **`incomplete` / STOP** — closed without acceptance, without `PASS`, without `done` and without credit for the cycle scope. Counters unchanged: `N=2`, `r=1`, `n=1/3`; no attempt added by `CHECK → PLAN → ACT`.

Cause (as determined by the originating phases, not re-decided here): final CHECK `not accepted` (40 `met` / 0 `unmet` / 3 `unverified` residual pairs; whole-168 binding `unverified`, 165 = upper bound) routed `CHECK → PLAN` on the exact-route defect; terminal PLAN outcome `original task is infeasible under the stated constraints` (pinned `plan-terminal-decision.md` sha256 `72dec18c…d2c76`). The exact 1.0.2 programmatic route for SQLite/MariaDB has no generator entry (unfiltered surface + package assets, round 2/2); ClickHouse explicit-off input absent in the frozen public paths; `R-REG` candidate applicability open. This is route infeasibility, not attempt exhaustion (`n=1/3` remains).

Residual `unverified`: `R-SQLITE-P02`, `R-MARIA-P02`, `R-CH-I04B`; composite `R-P02-PUBLISHED` `unmet` (1/3 complete: ClickHouse P-02 `met`); whole-168 threshold `unmet` (165 upper bound, not an accepted count). No product regression established. #423 remains OPEN; no issue close, no push, no merge, no new worktree. This status file is kept, never deleted.

Handoff / next authorized action: a new explicit user decision on the delivery vehicle or scope (e.g. CLI/other package vehicle or revised exact-version requirement), then a separately authorized cycle. This record is closed and is not auto-reopened.

## Lessons learned

Pinned retrospective source (verbatim, recorded from the pinned bytes): {"path": ".pdca/issue-423-product-remainder-2/rv1/retrospective-final.md", "sha256": "2a9e8cdeff1bb9abd0f9f8b737e2f3f31cff59e7d4d4fb1a1a27b8fd9d4cb290"}

## ACT retrospective — #423, cycle N=2

**Completion signal: retrospective complete.** This report does not change the recorded `PLAN → ACT incomplete/STOP` outcome or the status of #423. The candidate remained `290e00e8961652105b5e8b1ac22fa2679feda118`; neither evidence round changed the product, tests, docs, or counters (`N=2`, `r=1`, `n=1/3`). The status snapshot still shows ACT open pending persistence; recording this report and finalizing ACT belong to the executor.

**Record integrity.** I read the named handoff through `<!-- end CHECK handoff -->`. The host receipt records an exact-path SHA-256 `MATCH` for `1c467e445fd82c83a214e38c89ac9c8ed9c260f5650befc949fe1c54a8765e84` (`retro-handoff-receipt.log:2–7`). I relied on the host receipt, not a new hash computation. Evidence paths below are relative to `.pdca/issue-423-product-remainder-2/rv1/` unless otherwise noted.

### Findings

- **The cycle closed meaningful proof gaps without changing the candidate.** PLAN covered the whole remainder: 11 open rows plus candidate applicability for 157 carried rows, with the original 168-row denominator intact. Corrected one-database live fixtures showed both buckets and separate goose journals in the same physical database, shared SQL applied once, and no-op replays. Applicable inherited evidence did not need to be rerun. The final CHECK recorded all 39 residual bucket pairs and ClickHouse P-02 as met: **40 of 43 residual pairs**, with SQLite P-02, MariaDB P-02, and ClickHouse I-04.b still unverified. **165 was an upper bound, not an accepted count**; enumerating all 168 keys did not establish whole-matrix applicability. (`plan.md:45–60`; `units/live/summary.md:1–15`; `check-report-final.md:13–49`.)
- **`R-P02-PUBLISHED` failed at the exact delivery boundary, not at restore or database readiness.** PLAN made the published NuGet 1.0.2 programmatic route binding, not merely a suggested test method. ClickHouse `GenerateFromCatalog` emitted `int?` for `Nullable(Int32)` using both supplied metadata and a live catalog. SQLite exposed `DEFAULT 7`; live MariaDB 11.4.14 exposed `int(11)` and both nullability values. Neither catalog observation proves a generated mapping or the applicable snapshot/Initial **0/0** comparison. Round 1 inspected the restored graph but filtered the reported member names. Round 2 inspected the unfiltered public surface, recorded successful type loading, and inventoried the package assets. It established that the required SQLite and MariaDB/MySQL programmatic generator entries were absent on the pinned .NET 11 route. No generator invocation failed: there was no authorized entry to invoke. The terminal PLAN decision rested on that boundary, not on attempt exhaustion; upstream fixes or another CLI/package could not substitute for the frozen deliverable. (`plan.md:45,64–77`; `units/p02/summary.md:24–40`; `units/re-gather-r1/summary.md:5–14`; `units/re-gather-r2/summary.md:5–9`; `plan-terminal-decision.md:1–11`.)
- **The other two evidence gaps narrowed but did not close.** For `R-CH-I04B`, round 1 separated unset, navigation-model, opt-in, and null-input cases. It confirmed FK-free default behavior and the specific opt-in refusal, but the navigation failed at projection and null was rejected as an argument. Round 2 checked the public signatures, FK record, and examined builder surface; it found no distinct explicit-off input there. Replay is not explicit off. For `R-REG`, round 1 recovered all 168 keys from versioned constituents despite the missing original TSVs. Round 2 added six valid `P-01.b` no-op observations, but the **96 fresh / 72 equivalence** labels overstated evidence: PostgreSQL bucket rows cite a missing fresh log, SQL Server P-02 cites a historical summary and a change stat rather than fixture equivalence, and SQLite I-08.c/d cite diagnostics and plain live runs rather than the claimed fresh backfill/rebuild executions. These are proof gaps, not demonstrated regressions. (`units/re-gather-r1/summary.md:16–38`; `units/re-gather-r2/summary.md:11–29`; `check-report-final.md:25–29,43–51`.)

### Process defects and prevention

| Stable key · category | Symptom, cause, and observed effect | Prevention |
|---|---|---|
| `PDCA-423-EXACT-ROUTE` · PLAN feasibility / proof method | PLAN went `ready` while the callable surface of the exact published artifacts was still unknown. Release and upstream-fix records established provenance, not a callable delivery route. The package inquiry then needed a second evidence round because the first inventory filtered names and could continue after reflection errors. The unavailable route was established only at final CHECK; no substantive attempt was consumed. (`plan.md:3,45,73–77`; `check-report-2.md:48–56`; `plan-terminal-decision.md:1–9`.) | Treat a binding external delivery route as an unresolved feasibility dependency until the exact artifact, target framework, callable surface and output are established. When proving absence, inventory package assets and the full callable surface with loader errors explicit. Do not turn this into a universal PLAN gate or prescribe CHECK’s method. |
| `PDCA-423-FK-OFF-ORACLE` · verification design | The initial DO probe labeled ordinary `Generate` against saved history as explicit off. It changed history, not the FK input; `null` was a replay result. This recurred from N=1, required two evidence rounds to pin down the exposed surface, and left the explicit-off behavior unverified. (`units/offline/summary.md:15–17`; `check-report-1.md:25,52,59`; `units/re-gather-r2/summary.md:11–18`; N=1 `retrospective-final.md:5`.) | Define the unset/off/on inputs and observable outcomes before naming the probe. Hold history equivalent. If no distinct supported input is exposed, record that limitation instead of relabeling replay or refusal. |
| `PDCA-423-CARRY-BINDING` · evidence provenance | The first handoff accounted for 103 keys; the original local TSVs were unavailable. The rebuilt join fixed key coverage, but group-level pointers, an absent log, and a diff stat were labeled as row-level proof. The cause was treating identity reconciliation and candidate applicability as one step. Both rounds improved the record; neither closed `R-REG`. (`units/rreg/binding.md:1–14`; `units/re-gather-r1/summary.md:28–38`; `binding-v3.tsv:46,56–57,139–148` under `units/rreg/`; `check-report-final.md:49`.) | Preserve recoverable row identities separately from proof. For every carried result, cite the exact applicable run or show equivalence of the inputs that decide that row. Use targeted runs only where that link cannot be made. |
| `PDCA-423-HANDOFF-HELPER` · tooling readiness | `check_handoff.py` was absent in this worktree; why it was absent is not established. The executor used the manual `handoff.md` path with local assembly scripts. Readbacks, end markers, and host receipts preserved the dispatches; no lost contract, blocked CHECK, or extra attempt is attributable to the missing helper. (`make-check-handoff.py:88–100`; `make-retro-handoff.py:4–23`; cycle status `:124–131`; `retro-handoff-receipt.log:2–7`.) | Check helper availability at workspace setup and keep the documented manual assembly, readback, and host receipt as the fallback. A matching digest establishes byte identity, not correctness of the evidence inside. |

The package finding is a **confirmed limitation of the frozen external release**, not evidence that the current branch’s SQLite or MariaDB mapping behavior regressed. The ClickHouse finding is limited to the examined public generation paths; the unsupported physical-FK refusal itself behaved as expected. The regression-binding defect is in the proof record. The cycle did not establish a new product regression.

### Lessons

1. **Planning:** Carry forward the N=1 lesson about exact release artifacts. An upstream fix and a published package can both exist without a callable route to the required output.
2. **Verification:** Reproduce the input difference named by the criterion. The one-physical-database fixtures did this successfully; the initial explicit-off probe did not.
3. **Evidence and recovery:** Reconcile identities, validate applicability, and verify handoff bytes as separate steps. Keep the bounded re-gather discipline: four stable proving actions, two evidence-only rounds each, reuse of applicable results, and no counter drift.

**Limits and confidence.** High confidence in the recorded package boundary for the exact .NET 11 inputs, in the recovered key set, and in the distinction between the recorded terminal reason and attempt exhaustion. The two generated mappings and their comparisons, distinct explicit-off behavior, and full historical applicability remain unestablished. The original historical TSVs were absent; the reconstructed join is not a recovery of their bytes. The status snapshot had no N=2 defect-history entries yet. I used existing records only: no new verification, product access, writes, or requests for changes.

## Revision history

`none`

## Defect history

Process-defect spec: `docs/specs/design/D423-product-remainder-process-defects.md` (one spec for this task/cycle; full analysis there, keys carried here).

- `PDCA-423-EXACT-ROUTE` | r1 (observable across both re-gather rounds) | fixes applied 0 (evidence rounds only) | `plan-terminal-decision.md`; `units/p02/logs-unfiltered-r2.log`; `units/p02/logs-package-assets-r2.log`; spec §2 | last recurrence: final CHECK confirmed; terminal PLAN disposition; no escalation, stops at ACT boundary
- `PDCA-423-FK-OFF-ORACLE` | r1, rounds 1–2 (recurrence of N=1 lesson) | fixes applied 0 | `units/offline/logs/clickhouse-ch-fk-off-r1.log`; `units/offline/logs/clickhouse-fk-signatures-r2.log`; spec §2 | last recurrence: final CHECK confirmed; no distinct input exposed
- `PDCA-423-CARRY-BINDING` | r1, rounds 1–2 | fixes applied 0 (binding strengthened, not closed) | `units/rreg/binding-v3.tsv`; `units/rreg/logs/diff-41feda3-290e00e-migrations.log`; spec §2 | last recurrence: final CHECK confirmed binding gap; no regression inferred
- `PDCA-423-HANDOFF-HELPER` | r1 (workspace setup observation) | fixes applied 0 (manual fallback used) | `make-check-handoff.py`; `make-retro-handoff.py`; `retro-handoff-receipt.log` MATCH; spec §2 | last recurrence: none in cycle; manual route preserved all dispatches

## Changed files

- `.pdca/issue-423-product-remainder-2/rv1/plan.md` → pinned PLAN r1 (sha256 3a00b8c1…)
- `.pdca/status/issue-423-product-remainder-2.md` → created this cycle (this file)
- `.pdca/issue-423-product-remainder-2/rv1/units/**` → DO evidence (p02 packages/harness/logs, offline harness/logs/out, live scripts/logs/sql, rreg binding+logs) — локальное доказательство, в коммит не входит
- `.pdca/issue-423-product-remainder-2/rv1/check-report-final.md` → pinned final CHECK report verbatim (sha256 0ad719d0…)
- `.pdca/issue-423-product-remainder-2/rv1/plan-terminal-decision.md` → pinned terminal PLAN decision verbatim (sha256 72dec18c…)
- `.pdca/issue-423-product-remainder-2/rv1/retrospective-final.md` → pinned ACT retrospective verbatim (sha256 2a9e8cde…)
- `docs/specs/design/D423-product-remainder-process-defects.md` → process-defect spec for this cycle (4 stable keys, internal only)

## Git state

`status path: .pdca/status/issue-423-product-remainder-2.md — created this cycle · tracked (committed in the ACT auto-commit below)` — branch `issue-423-softfactory`; HEAD before ACT commit `290e00e8961652105b5e8b1ac22fa2679feda118`. ACT auto-commit: `1875341aa4d46946d05156bf630ecd74916c8e75` (`#423: close product-remainder cycle N=2 incomplete/STOP - exact 1.0.2 route infeasible for SQLite/MariaDB; residuals R-SQLITE-P02/R-MARIA-P02/R-CH-I04B unverified, R-P02-PUBLISHED unmet`), 3 files (new N=2 status, pre-existing N=1 hash-note delta, new process-defect spec), staged with explicit paths only and verified via `git diff --cached --name-status` before committing; local evidence under `.pdca/issue-423-product-remainder-2/rv1/**` was NOT staged. No push, no merge, no new worktree, no `gh` command, no issue close — #423 remains OPEN. Remaining delta after recording this hash: this status file modified in the working tree only (§Git state + the hash progress row), left uncommitted honestly — not amended, not pushed.

## Progress log

append-only, one row per event, never edited retroactively:

2026-12-12T14:56:03Z | PLAN | revision r1 | attempt n=1/3 | plan ready; pinned PLAN {"path": ".pdca/issue-423-product-remainder-2/rv1/plan.md", "sha256": "3a00b8c1ffeff2b8a42068dcc268f8c227965df5a2cb88185907fc64d2c0676c"} | .pdca/issue-423-product-remainder-2/rv1/plan.md
2026-12-12T14:56:03Z | DO | revision r1 | attempt n=1/3 | DO started | .pdca/status/issue-423-product-remainder-2.md
2026-12-12T14:56:03Z | DO | revision r1 | attempt n=1/3 | Notice: roslyn tool namespace is GONE; codegraph MCP (tools.codegraph inside execute; CLI code-graph-mcp) supersedes branch AGENTS.md / nextorm-pdca invariant 9 Roslyn-only text per global AGENTS.md; graph is approximate/name-based (no overload/generic/interface resolution) — verify semantics with dotnet build/tests/direct reads, never present a graph edge as a resolved symbol | .pdca/status/issue-423-product-remainder-2.md
2026-12-12T14:56:03Z | DO | revision r1 | attempt n=1/3 | Notice: caller-named plan reference path C:\Users\User\.config\opencode\skills\pdca\references\plan.md does not exist; loaded base skill directory is C:\Users\User\.agents\skills\pdca | .pdca/status/issue-423-product-remainder-2.md
2026-12-12T15:11:18Z | DO | revision r1 | attempt n=1/3 | Recovered after host error (invalid_request_error tool_choice transport failure; counters unchanged N=2 r=1 n=1/3; no completed run re-run; MariaDB live launch had not started — logs dir missing, wslc ps header-only — retry gets a new run record) | .pdca/issue-423-product-remainder-2/rv1/units/live/
2026-12-12T15:11:18Z | DO | revision r1 | attempt n=1/3 | P-02 package inventory + CH/SQLite probes completed: Extensions.* 1.0.2 nupkg sha256 recorded; ClickHouseSchemaGenerator.GenerateFromCatalog metadata probe exit 0 Nullable(Int32)->int?; SQLite catalog probe exit 0 dflt_value=7; no generator entry in Extensions.Sqlite/MySql/MariaDb 1.0.2 (type inventory) | .pdca/issue-423-product-remainder-2/rv1/units/p02/pkg-api-dump.log
2026-12-12T15:11:18Z | DO | revision r1 | attempt n=1/3 | Offline probes completed exit 0 each: GH-04 required-add refusal + empty-tables no-DEFAULT (6 providers), GH-05 type-change/tighten exact diagnostics (6), CH opt-out distinct null + opt-in refusal, CH cross-shard FK .f refusal 0 artifacts, bucket-e suffix refusals (mysql/maria/sqlserver/clickhouse), TableSuffix owner-map byte-identical west=north (mysql/maria/clickhouse) | .pdca/issue-423-product-remainder-2/rv1/units/offline/logs/
2026-12-12T15:25:49Z | DO | revision r1 | attempt n=1/3 | Live one-DB (TableSuffix, i423onedb, separate goose journals, shared once, repeats no-op) exit 0: MariaDB 11.4.14 + P-02 catalog failure preserved then retry on information_schema exit 0 int(11); MySQL 8.4.11 exit 0; ClickHouse 25.8-alpine exit 0 + fkcheck opt-out live + P-02 live generator int? exit 0; all containers cleaned, wslc ps header-only | .pdca/issue-423-product-remainder-2/rv1/units/live/logs/
2026-12-12T15:25:49Z | DO | revision r1 | attempt n=1/3 | Targeted reruns on HEAD 290e00e exit 0: mysql bucket 5/5, mariadb bucket 5/5, sqlserver bucket 6/6, clickhouse bucket 5/5, sqlite bucket 6/6, postgres migration 14/14; R-REG binding.tsv sha256 ec92a5a589a32c80613eea639a55ad9a53b74970e9fa7d2e437ed60b5f052bc0 (103 keys; 65-key limit recorded) | .pdca/issue-423-product-remainder-2/rv1/units/rreg/logs/
2026-12-12T15:26:27Z | DO | revision r1 | attempt n=1/3 | DO complete (candidate handed to CHECK; no verdict); CHECK handoff materialized and read back: check-b9ecb0181754201e5302e8d85cfd6dfd4412811b34b10ed3ae9b580e0cb3edf4.md sha256 b9ecb0181754201e5302e8d85cfd6dfd4412811b34b10ed3ae9b580e0cb3edf4 (68974 bytes, end marker present) | .pdca/issue-423-product-remainder-2/rv1/check-b9ecb0181754201e5302e8d85cfd6dfd4412811b34b10ed3ae9b580e0cb3edf4.md
2026-12-12T15:51:51Z | DO | revision r1 | attempt n=1/3 | Re-gather round 1/2 complete (evidence-only): p02 entries missing-entry diagnostic (graph dump exit 0); ch-fk explicit-off none exposed (distinct-input probe exit 0); reg 168 keys reconciled binding-v2.tsv sha256 34ffdd939bc38e85b365c9ba1f99140eb26ee30edd6136a24d61e7d4f502a3ef; candidate start=end 290e00e; NEW CHECK handoff check-70c9e5ab0cff8ec95fd8126dd2ea908697b4bb9f82bae17670cd50074c9442b7.md sha256 70c9e5ab0cff8ec95fd8126dd2ea908697b4bb9f82bae17670cd50074c9442b7 (71203 bytes, read back, end marker present); CHECK not dispatched, no verdict | .pdca/issue-423-product-remainder-2/rv1/units/re-gather-r1/summary.md
2026-12-12T15:52:35Z | CHECK | revision r1 | attempt n=1/3 | Host-side handoff receipt-2 computed (Get-FileHash SHA256): MATCH (computed 70c9e5ab0cff8ec95fd8126dd2ea908697b4bb9f82bae17670cd50074c9442b7, 71203 bytes); missing-evidence receipt only, counters/phase/outcome unchanged, not a defect or attempt | .pdca/issue-423-product-remainder-2/rv1/check-handoff-receipt-2.log
2026-12-12T15:58:41Z | DO | revision r1 | attempt n=1/3 | Re-gather round 2/2 complete (evidence-only, final): p02 unfiltered surface+assets boundary (exit 0); ch-fk complete signatures verified, no off input (exit 0); reg binding-v3.tsv sha256 5eef016570acfe703f926fdaa56fc2fb97f1cf68ec8bc4fade68157ca26fd8e3 (P-01.b fresh x6 exit 0, build-failure attempt preserved); candidate start=end 290e00e; NEW CHECK handoff check-a0e3e1cfb1358f6fc505c73cf2733e51bf5cd18ce38f13941f15f4eb2c326b93.md sha256 a0e3e1cfb1358f6fc505c73cf2733e51bf5cd18ce38f13941f15f4eb2c326b93 (72647 bytes, read back, end marker present); CHECK not dispatched, no verdict, no ACT | .pdca/issue-423-product-remainder-2/rv1/units/re-gather-r2/summary.md
2026-12-12T15:59:14Z | CHECK | revision r1 | attempt n=1/3 | Host-side handoff receipt-3 computed (Get-FileHash SHA256): MATCH (computed a0e3e1cfb1358f6fc505c73cf2733e51bf5cd18ce38f13941f15f4eb2c326b93, 72647 bytes); missing-evidence receipt only, counters/phase/outcome unchanged, not a defect or attempt | .pdca/issue-423-product-remainder-2/rv1/check-handoff-receipt-3.log
2026-12-12T16:05:58Z | CHECK | revision r1 | attempt n=1/3 | final verdict not accepted; pinned report {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-final.md", "sha256": "0ad719d0cc7b27ddb2bf60ce8e3c5871ab8817d3a67decb93371c90c1bd06c9e"}; matrix 40 met / 0 unmet / 3 unverified, whole-168 unverified (165 upper bound); routing CHECK → PLAN; counters unchanged | .pdca/issue-423-product-remainder-2/rv1/check-report-final.md
2026-12-12T16:05:58Z | PLAN | revision r1 | attempt n=1/3 | terminal outcome `original task is infeasible under the stated constraints`; pinned {"path": ".pdca/issue-423-product-remainder-2/rv1/plan-terminal-decision.md", "sha256": "72dec18ce2cd9e6a6f855920f5e45f95293ffcc6c9e561f7012d1585e07d2c76"}; routing PLAN → ACT incomplete/STOP; no r=2, no counter reset, no new DO/CHECK | .pdca/issue-423-product-remainder-2/rv1/plan-terminal-decision.md
2026-12-12T16:06:37Z | DO | revision r1 | attempt n=1/3 | ACT preparation: retrospective brief + retrospective handoff materialized (complete check.md + act.md retrospective contract inline, mode retrospective; section set and end marker verified; OS receipt MATCH); retrospective NOT dispatched; counters/phase/outcome unchanged (phase ACT, record open, outcome pending) | .pdca/issue-423-product-remainder-2/rv1/check-1c467e445fd82c83a214e38c89ac9c8ed9c260f5650befc949fe1c54a8765e84.md
2026-12-12T16:10:37Z | ACT | revision r1 | attempt n=1/3 | ACT closed incomplete/STOP: retrospective pinned {"path": ".pdca/issue-423-product-remainder-2/rv1/retrospective-final.md", "sha256": "2a9e8cdeff1bb9abd0f9f8b737e2f3f31cff59e7d4d4fb1a1a27b8fd9d4cb290"}; process-defect spec docs/specs/design/D423-product-remainder-process-defects.md (4 keys in Defect history); originating PLAN terminal infeasibility recorded, no PASS/done/credit, counters unchanged, #423 remains OPEN | .pdca/issue-423-product-remainder-2/rv1/retrospective-final.md
2026-12-12T16:10:59Z | ACT | revision r1 | attempt n=1/3 | ACT auto-commit 1875341aa4d46946d05156bf630ecd74916c8e75 on issue-423-softfactory (3 files: N=2 status, N=1 hash-note delta, process-defect spec; staged set verified via git diff --cached --name-status before commit); no push/merge/issue-close; remaining delta = this status file (hash record) left uncommitted honestly | .pdca/status/issue-423-product-remainder-2.md
2026-12-12T15:56:27Z | CHECK | revision r1 | attempt n=1/3 | recheck verdict not accepted; pinned report {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-2.md", "sha256": "fcb78cfda44da64b8f4599b41e95697d3a945271b709fe0bc04201d1a0b5d8af"}; routing CHECK → DO round 2/2 bounded evidence-only; counters unchanged; candidate start identity HEAD 290e00e, porcelain/diff unchanged | .pdca/issue-423-product-remainder-2/rv1/check-report-2.md
2026-12-12T15:28:08Z | CHECK | revision r1 | attempt n=1/3 | Host-side handoff receipt computed (Get-FileHash SHA256): MATCH (computed b9ecb0181754201e5302e8d85cfd6dfd4412811b34b10ed3ae9b580e0cb3edf4, 68974 bytes); missing-evidence receipt only, counters/phase/outcome unchanged, not a defect or attempt | .pdca/issue-423-product-remainder-2/rv1/check-handoff-receipt.log
2026-12-12T15:33:14Z | CHECK | revision r1 | attempt n=1/3 | verdict not accepted; pinned report {"path": ".pdca/issue-423-product-remainder-2/rv1/check-report-1.md", "sha256": "a930dd069e57deb1560a90491790258943bfe0c2732c7b26dd536de2fe09c91d"}; routing CHECK → DO one consolidated evidence-only re-gather (round 1 of 2: p02-sqlite-102-entry, p02-mariadb-114-102-entry, ch-fk-explicit-off-input, reg-whole168-key-join); counters unchanged; candidate start identity HEAD 290e00e8961652105b5e8b1ac22fa2679feda118, porcelain = pre-existing N=1 hash-note + new status file only | .pdca/issue-423-product-remainder-2/rv1/check-report-1.md
