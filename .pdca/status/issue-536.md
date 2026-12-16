# Cycle status: issue-536 / cycle 1

## Current state

- task: `issue-536` · form: `cycle` · specialized skill: `pdca-dotnet` (inherits `pdca-coder` + `nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=2` (accepted candidate; ACT completed)
- scope: весь #536 · status path: `.pdca/status/issue-536.md` · evidence_root: `.pdca/issue-536/rv1/` — пути планера как даны, без переименования
- goal: нормализовать выражения при обработке узла — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted` (done) · plan_state: `ready` · plan_handoff: `.pdca/issue-536/rv1/plan-handoff.json` (sha256 `360eb93f4f87da9aed780790d0ce41fcbce39856f1d18a75406fed96fbf8287d`) · plan_ref: `.pdca/issue-536/rv1/plan-r1.md@r1` (sha256 `c75199cdbb6fcefd3953185bf7082b366a9399c6b9596c8cec13946332290a16`)
- source: #536 · context refs: `.pdca/ir-migrations/rv1/inputs/issues-533-559.json`, `.pdca/ir-migrations/rv1/inputs/baseline-dirty.txt`
- premise correction: HEAD `b883b729a90ff978f196e6f714a1fa0c23a237f8`, рабочее дерево чистое; #533/#534/#535 закрыты; старый HEAD `5a47fc57a953c2541bf1f76814090b5ea646d058` и `.pdca/ir-migrations/rv1/inputs/baseline-dirty.txt` — история r1, не текущая база и не test baseline; архивный патч не применён
- criteria: `C536-01`, `C536-02`, `C536-03`, `C536-04`, `C536-05`, `C536-06`, `P1` — exact text in §PLAN record `r1` (source: `.pdca/issue-536/rv1/plan-r1.md`), not retyped here
- next: ACT → EXIT for #536; next allowed collection step is starting #537 on the new tip after the scoped ACT commit (hash supplemented post-commit in §ACT record/§Progress log). `N=1, r=1, n=2`; no push/merge.

## Original task

#536 · Title: IR/C1: Нормализовать выражения при обработке узла

Блок **C1** целевой диаграммы #459 · частично. Соседние задачи: общий индекс в #459.

## Задача
Разрешать корреляцию, навигацию, преобразования и область видимости параметров при понижении узла без промежуточного нормализованного дерева.

## Приёмка
Проверить вложенные лямбды, сравнения с boxing и nullable, коррелированные подзапросы. Нет отдельного нормализующего визитора по поддереву.

Приложить результаты проверок на указанной ревизии. Сохранить публичный API и NativeAOT. Оптимизация производительности — после завершения архитектурной миграции.

Источник дословно: `.pdca/ir-migrations/rv1/inputs/issues-533-559.json` (№536, OPEN).

## PLAN record

### r1

{"path": ".pdca/issue-536/rv1/plan-r1.md", "sha256": "c75199cdbb6fcefd3953185bf7082b366a9399c6b9596c8cec13946332290a16", "revision": "r1"}

plan_ref: `.pdca/issue-536/rv1/plan-r1.md@r1` · plan_state: `ready` · plan_handoff: `.pdca/issue-536/rv1/plan-handoff.json` (sha256 `360eb93f4f87da9aed780790d0ce41fcbce39856f1d18a75406fed96fbf8287d`). Provenance: полный verbatim отчёт revalidated planner (session `ses_d85054c7affekC1qrMqjC1t8FU`, агент `pdca-planner`) передан драйвером и закреплён дословно; исходные критерии r1 `C536-01`–`C536-06` + `P1` сохранены (source: #536 дословно), новых критериев и изменений scope нет. Прежний summary сохранён побайтно как исторический `.pdca/issue-536/rv1/plan-r1-summary-historical.md` (sha256 `0810ccc77d59616cc1308efaea0e8ebc0fec4c86cb5896ea41d411819d80b505`); прежнее provenance-ограничение (bare session id `ses_d8ac390f0ffeuTjBS1A0OpTK1W`, полный отчёт не передавался) остаётся историей, и этот отчёт не выдаётся за восстановленный оригинал прежней сессии. Пути `status_path=.pdca/status/issue-536.md`, `evidence_root=.pdca/issue-536/rv1/` сохранены как выбрал планер, без переименования. Границы: только ветка `issue-459-ir-fusion`; текущая база HEAD `b883b729a90ff978f196e6f714a1fa0c23a237f8`, рабочее дерево чистое; #533/#534/#535 закрыты; старые HEAD `5a47fc57a953c2541bf1f76814090b5ea646d058` и baseline-dirty — история; архивный патч не применён.

## Approval record

`not applicable: autonomous mode` — collection ALL-barrier ещё не снят; `plan_state=ready` не является approval и не разрешает DO.

## DO result

Implemented candidate n=1; original DO report and round-1 supplement plus round-2 supplement: `.pdca/issue-536/rv1/do-report-n1.md`. Round-2 evidence: `.pdca/issue-536/rv1/attempts/n1/rg2/round2-summary.md`. C536-02 navigation trace recorded; isolated NativeAOT publish exit 0 with ILC and native/JIT oracle 47/47; public API builds were all withheld by low-memory preflight; server-provider tests were not run after `wslc.exe ps` exit 1 per instruction. Frozen source/test hashes match before/after. This is incomplete evidence gathering, not a DO verdict. Round-3 (rg3) host-signal supplement appended to the same DO report: live MySQL/SQLServer/MariaDB/ClickHouse bounded runs pass with reconciliation 0/0/0, Postgres primary fixture-blocked by missing `vector` extension with one direct candidate Fail vs baseline Pass recorded, compiled public-API dumps identical on net10.0/net11.0 (attrs-enhanced dump: only AssemblyInformationalVersion provenance differs); evidence `.pdca/issue-536/rv1/attempts/n1/rg3/`. Corrective candidate n=2 (defect `536-pg-outerapply-tvf-unbound-outer-parameter`): DO report `.pdca/issue-536/rv1/do-report-n2.md` (sha256 `f668172aa8cec4d3e3cf9b919861fb2c26f822f5aab8b2eb65247ac52b484151`), manifest `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json` (sha256 `a7fe6734cd9213f51cd0d887e7e80f1918a3400a1cb937b79108fd50c0e85341`). Fix: `TryTransformTableFunctionLambda` receiver-chain outer-member rewrite (`CorrelatedQueryExpressionVisitor.cs:1716-1739`). Evidence: PG direct 5/5 green (same case ID as RED, native-ID reconciliation clean), core focused 6/6 + subset 125/125 + full 4600/4600, SQLite unit 2412 pass/1 skip + live Ir 24/24, API dumps identical both TFMs, AOT native/JIT 47/47, perf 12/12 (BDN 81.34 s). No verdict issued by DO.

## CHECK record

Accepted PASS — route `CHECK → ACT` (driver-reported CHECK n6 verdict for corrective candidate `n=2`). The verbatim n6 report body was not present in this executor session and is not reconstructed here; the exact-source absence note is `.pdca/issue-536/rv1/check-report-n6-pass.md` (sha256 `ff80500840ead8bb018724bf31d0debd5276fa23e46449175ef5ec4a09f670a7`). Record basis: driver-supplied verdict summary (accepted; `C536-01`–`C536-06` and `P1` all `met`; defect `536-pg-outerapply-tvf-unbound-outer-parameter` `fixed`; route `CHECK → ACT`) plus the persisted predecessor/evidence chain below. This executor ran no CHECK and issued no verdict.

Candidate identity: `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json` sha256 `a7fe6734cd9213f51cd0d887e7e80f1918a3400a1cb937b79108fd50c0e85341`; four candidate files re-verified byte-identical to that manifest at ACT preparation. Counters `N=1, r=1, n=2` unchanged.

Predecessor chain (verbatim reports preserved, superseded as outcome): n4 `.pdca/issue-536/rv1/check-report-n4-rg3.md` (`not accepted — DEFECT → DO corrective`, `C536-01` `unmet` on n=1) → corrective DO n=2 (`.pdca/issue-536/rv1/do-report-n2.md`) → n5 `.pdca/issue-536/rv1/check-report-n5-n2recheck.md` (defect `fixed` on freeze n=2; `C536-01` `unverified` for live PostgreSQL correlation-after-JOIN / APPLY-after-APPLY forms; blocker `536-live-postgres-apply-tvf`; `n=3` not spent) → evidence-only `attempts/n2/rg-pg-direct/` addressing that blocker on the frozen candidate (form A after-Join and form B APPLY-after-APPLY, PostgreSQL 18.7, live-probe exit 0, 2/2 Pass, native-ID reconciliation missing/unexpected/duplicate = 0; temporary probe removed from product, copy in evidence) → driver-reported n6 accepted PASS.

| Criterion | Status | Record basis |
|---|---|---|
| `C536-01` | `met` | Driver-reported n6 PASS. Persisted chain: PG direct same-ID red→green (n1 4 Pass/1 Fail exit 1 vs baseline 1/1 exit 0; n2 5/5, `attempts/n2/live-postgres-direct-events.log`, `reconcile-postgres-direct.json`), n5 `unverified` gap closed by `attempts/n2/rg-pg-direct/` forms A/B 2/2 on PostgreSQL 18.7. |
| `C536-02` | `met` | Driver-reported n6 PASS; rg2 navigation trace (`attempts/n1/rg2/lowering-navigation.md`) plus core/SQLite n2 evidence per n5 matrix. |
| `C536-03` | `met` | Driver-reported n6 PASS; rg1 observations plus focused core and live SQLite n2 evidence per n5 matrix. |
| `C536-04` | `met` | Driver-reported n6 PASS; rg1 observations plus focused nested-lambda core test on n2 per n5 matrix. |
| `C536-05` | `met` | Driver-reported n6 PASS; focused core 6/6, affected subset 125/125, full core 4600/4600, bounded SQLite live 24/24 on n2 (`do-report-n2.md`, `attempts/n2/` receipts). |
| `C536-06` | `met` | Driver-reported n6 PASS; rg1 single-traversal observations plus n2 core/SQLite single-traversal checks per n5 matrix. |
| `P1` | `met` | Driver-reported n6 PASS; compiled public-API dumps identical net10.0/net11.0 within dump scope, isolated NativeAOT publish ILC + native/JIT oracle 47/47, perf acceptance 12/12 on n2 (`do-report-n2.md`, `attempts/n2/*summary*.json`). |

Findings: no remaining blocking product defect in the accepted outcome. Defect `536-pg-outerapply-tvf-unbound-outer-parameter` is `fixed` by the single applied fix in n=2 (`CorrelatedQueryExpressionVisitor.cs:1716-1739`); see §Defect history. Limitations carried from the persisted evidence: primary PostgreSQL T320/T324 remained seed-blocked by the missing `vector` extension in rg3/n5 — the missing forms were instead proved by the bounded direct probe in rg-pg-direct; MariaDB live proof in rg3 applied to SQL/TVF semantics under root substitution, not the `nextorm` login (n4). ACT stays `open` with outcome `pending` until the retrospective completes; this record issues no new verdict.


## ACT record

`completed` — outcome `accepted` (done); route `ACT → EXIT`. Verdict: PASS (driver-reported CHECK n6 accepted; the verbatim n6 report body is absent — exact-source absence note `.pdca/issue-536/rv1/check-report-n6-pass.md` sha256 `ff80500840ead8bb018724bf31d0debd5276fa23e46449175ef5ec4a09f670a7`, not reconstructed). Criteria: `C536-01`, `C536-02`, `C536-03`, `C536-04`, `C536-05`, `C536-06` and `P1` all `met`. Defect `536-pg-outerapply-tvf-unbound-outer-parameter`: `fixed` (1 applied fix, corrective DO n=2, `CorrelatedQueryExpressionVisitor.cs:1716-1739` receiver-chain rewrite; see §Defect history).

Accepted candidate identity: `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json` sha256 `a7fe6734cd9213f51cd0d887e7e80f1918a3400a1cb937b79108fd50c0e85341` (`N=1, r=1, n=2`, baseline `b883b729a90ff978f196e6f714a1fa0c23a237f8`; the three non-visitor files byte-identical to the n=1 freeze). Evidence refs: `.pdca/issue-536/rv1/do-report-n2.md`; predecessor CHECK chain `check-report-n4-rg3.md` → `check-report-n5-n2recheck.md` → `attempts/n2/rg-pg-direct/` (forms A/B, PostgreSQL 18.7, 2/2 native-ID clean); n=2 receipts under `.pdca/issue-536/rv1/attempts/n2/` (PG direct 5/5, core focused 6/6 + subset 125/125 + full 4600/4600, SQLite live 24/24, API dumps identical net10.0/net11.0, NativeAOT 47/47, perf 12/12 — per DO report, no new runs in ACT). Retrospective pinned verbatim in §Lessons learned: `.pdca/issue-536/rv1/retrospective-report.md` sha256 `2d05900eec1c28c0a3d45a5b46f0b6634d9de94475ca591e9705a2e5f5266761` (read-back verified).

Commit: hash recorded in the post-commit supplement to this section and to §Progress log (uncommitted metadata edit in this file; no second commit, no amend). Committed scope is exactly the 5 paths in §Changed files; no push/merge. Next authorized action: collection start of #537 on the new tip.


## Lessons learned

Source: `.pdca/issue-536/rv1/retrospective-report.md` sha256 `2d05900eec1c28c0a3d45a5b46f0b6634d9de94475ca591e9705a2e5f5266761` (CRLF). Full verbatim retrospective text follows (read-back verified identical to that file):

## Ретроспектива ACT — #536, `N=1 / r=1 / n=2`

### Что сработало

- **Архитектурное требование проверили отдельно от поведения.** Трассы rg1/rg2 показали, где возникают внешние привязки, выбираются ключи и восстанавливаются области видимости. Они также объяснили, почему `normalized` — результат понижения, а не вход заранее нормализованного дерева. Зелёные тесты и `ReduceCalls=1` сами по себе этого не доказывали. Источники: `attempts/n1/rg1/536-round1-observations.md:9–20`, `check-report-n3-final.md:9–16`.
- **Недоступность среды, регрессию и остаточный пробел в доказательствах не смешали.** После сбоя `wslc` CHECK приостановили без новой попытки; по сигналу хоста возобновили с аутентифицированной проверкой из тестового процесса. В PostgreSQL 11 исходов `Fail` относились к seed без `vector`, а независимый от seed тест выявил отдельный дефект `536-pg-outerapply-tvf-unbound-outer-parameter`: неизменённый тест прошёл на чистой базе, упал на `n=1` и прошёл на `n=2` с тем же `TestCaseUniqueID`. Оставшиеся формы — корреляцию после JOIN и APPLY-after-APPLY — проверили адресно на замороженном `n=2`: 2/2 по native IDs, без расходования `n=3`. Источники: `check-report-n3-final.md:19–26`, `check-report-n4-rg3.md:19–24`, `check-report-n5-n2recheck.md:3–5,19–24`, `attempts/n2/rg-pg-direct/reconcile-probe.json:5–29`.

### Дефекты процесса

Ключи ниже предложены для учёта; в §Defect history зафиксирован ключ продуктового дефекта, а не этих процессных находок. Пути к evidence приведены относительно `.pdca/issue-536/rv1/`.

| Категория / ключ | Наблюдение и последствие |
|---|---|
| Сохранность evidence — `536-process-raw-evidence-loss` | Для CHECK n2 и n6 сохранились только заметки об отсутствии дословных отчётов; исходный PLAN также сначала пришёл без полного текста, затем был закреплён полный отчёт revalidation, не выданный за оригинал. Повторный AOT publish перезаписал полный лог первого отказа, а предыдущие байты манифеста `n=1` не сохранились. Это разные наблюдаемые потери; общего технического источника запись не устанавливает. Источники: `.pdca/status/issue-536.md:38`, `check-report-n2-recheck.md:1–7`, `check-report-n6-pass.md:1–9`, `attempts/n1/rg2/round2-summary.md:13–17`, `attempts/n1/rg1/536-round1-observations.md:45–47`. |
| Исполнение — `536-process-build-gate-bypass` | Два AOT publish запустили при `MemAvailable` ниже `2 621 440 kB`. Оба завершились с exit 0, но не годились как доказательство: потребовался повтор после допустимого preflight, а затем изолированный publish с подтверждённым запуском ILC. В отличие от этого, четыре API-сборки в rg2 правильно не запустили. Источники: `do-report-n1.md:28–32`, `attempts/n1/rg2/round2-summary.md:13–23`. |
| Сверка тестов — `536-process-name-reconciliation` | Сводка rg3 называла сверку native-ID, но скрипт сопоставлял имена с XML. Нулевые расхождения по именам не доказывают сверку по ID. Решающий PostgreSQL Fail CHECK подтвердил напрямую по discovery и JSON events; после изменения ядра n5 отдельно потребовал обосновать применимость переиспользуемых результатов. Источники: `do-report-n1.md:105`, `check-report-n4-rg3.md:21–24`, `check-report-n5-n2recheck.md:21–22`. |
| Дрейф контракта — `536-process-benchmark-roster-drift` | Историческое ожидание «ровно семь» разошлось с исполняемой категорией `acceptance`: прошли все семь исходных кейсов и пять дополнительных CSV-вариантов. Состав объяснили; сравнение с baseline на другой версии .NET не выдали за доказательство регрессии или ускорения. Источники: `attempts/n1/rg1/536-round1-observations.md:35–43`, `check-report-n3-final.md:17`. |

### Три урока для #537 и следующих item той же lane

1. **Сохранять первичные артефакты при передаче, не в конце цикла.** Передавать executor полный текст отчёта или точную ссылку на него; выделять отдельный путь каждому запуску и каждой версии манифеста. Сохранять неудачный лог до повтора. Если источника нет, оставлять отметку об отсутствии, а не заменять его сводкой.
2. **Проверять готовность среды до затратного прогона.** Связать свежий memory preflight с фактическим запуском сборки так, чтобы ниже порога команда не стартовала. Для затронутых live-путей заранее проверить аутентификацию, версию и предпосылки seed. Если общая фикстура недоступна, адресный live-прогон может доказать конкретную недостающую форму, но не прохождение всей матрицы.
3. **Фиксировать, что именно доказывает каждый прогон.** Для IR связывать трассу привязки с наблюдаемым результатом; для live — хеши сборок и native discovery/terminal IDs; при смене ядра — указывать, почему конкретная форма осталась эквивалентной, а не ссылаться лишь на неизменную тестовую DLL. Для обязательной perf-проверки сверять фактический набор кейсов с контрактом и сопоставимость baseline до интерпретации чисел.

**Пределы.** Дословные CHECK n2 и n6 отсутствуют; текст и аргументация n6 не реконструированы, исход цикла не пересматривается. PostgreSQL T320/T324 остались заблокированы на seed; адресные A/B не доказывают их прохождение. MariaDB-прогоны подтверждают SQL/TVF-семантику под подменённым пользователем, не штатный логин `nextorm`. По доступным записям нельзя установить, была ли после n5 доведена native-ID-сверка остальных rg3-прогонов.

**Сигнал завершения:** ретроспектива возвращена драйверу для дословного закрепления executor в `## Lessons learned`. ACT остаётся открытым до закрепления и обратного чтения отчёта.


## Revision history

`none`

## Defect history

- `536-pg-outerapply-tvf-unbound-outer-parameter` | observed `N=1/r=1/n=1` (new key; no prior fix, no same-defect escalation) | applied fixes: `1` (corrective DO n=2, `CorrelatedQueryExpressionVisitor.cs:1716-1739` receiver-chain rewrite; fix count was `0` before n=2) | candidate-red `rg3/live-postgres-direct-events.log:13–20` (direct 4 Pass/1 Fail, exit 1) vs baseline-green `rg3/baseline-diagnostic/run-baseline-outerapply-receipt.json` (1/1, exit 0); fixed-green `attempts/n2/live-postgres-direct-events.log` + `reconcile-postgres-direct.json` (same TestCaseUniqueID now Pass, 5/5); CHECK `.pdca/issue-536/rv1/check-report-n4-rg3.md` | corrective DO started `n=2` (2026-12-16T06:37:04Z), candidate frozen; recurrence/escalation: none; CHECK n5 recorded `fixed` on freeze n=2 with `C536-01` then `unverified`, and driver-reported CHECK n6 accepted PASS closes the defect after the `attempts/n2/rg-pg-direct/` evidence

## Changed files

- `.pdca/issue-536/rv1/plan-r1.md` → заменён полным verbatim PLAN r1 handoff item 536 с уточнённой посылкой (sha256 `c75199cdbb6fcefd3953185bf7082b366a9399c6b9596c8cec13946332290a16`)
- `.pdca/issue-536/rv1/plan-r1-summary-historical.md` → побайтно сохранён исторический summary r1 (sha256 `0810ccc77d59616cc1308efaea0e8ebc0fec4c86cb5896ea41d411819d80b505`)
- `.pdca/issue-536/rv1/plan-handoff.json` → создан/обновлён handoff PLAN r1 (sha256 `360eb93f4f87da9aed780790d0ce41fcbce39856f1d18a75406fed96fbf8287d`)
- `.pdca/status/issue-536.md` → обновлён cycle status item 536 (этот файл)
- `src/nextorm.core/Visitors/Core/CorrelatedQueryExpressionVisitor.cs` → fused correlation lowering: shared registry placeholder, deferred correlated-builder clause lambdas, APPLY TVF outer-argument rewrite
- `src/nextorm.core/Query/Planning/Prepared/PreparedExpressionLowering.cs` → in-memory nullable/reference comparison aligned and emitted by the main node-by-node lowering traversal
- `tests/nextorm.core.tests/Ir/IrNodeNormalizationTests.cs` → stable tests for nested/correlated lowering, boxed query-expression comparisons, nullable navigation compare and no separate normalization traversal
- `tests/nextorm.integration.tests/Sqlite/Ir/SqliteIrNodeNormalizationLiveTests.cs` → bounded live SQLite coverage for nested correlation, boxed comparisons and nullable navigation
- `.pdca/issue-536/rv1/do-report-n1.md`, `.pdca/issue-536/rv1/check-handoff-n1.md` + `.pdca/issue-536/rv1/attempts/n1/candidate-manifest.json` → DO report, prepared CHECK packet and candidate receipt; complete logs/receipts retained under `attempts/n1/`
- `.pdca/issue-536/rv1/attempts/n1/aot/` → published NativeAOT executable and SQLite native library used by the bounded AOT run
- `.pdca/issue-536/rv1/attempts/n1/aot-valid/`, `aot-valid-evidence/`, and `aot-valid-evidence-summary.json` → valid-threshold publish/native evidence-only supplement (no candidate/product changes)
- `.pdca/issue-536/rv1/attempts/n1/rg1/` → round-1 evidence-only observation, source logs/hashes, provider inventory/diagnostics, benchmark reconciliation and provenance receipts; no product/test source changes
- `.pdca/issue-536/rv1/check-report-n1.md` → verbatim prior CHECK report retained; `.pdca/issue-536/rv1/check-handoff-rg1-n1.md` → fresh packet with same complete CHECK contract and updated evidence references
- `benchmarks/BenchmarkDotNet.Artifacts/results/NextORM.Benchmark.SqliteBenchmarkAny-report-{github.md,csv}` and `NextORM.Benchmark.SqliteBenchmarkWhere-report-{github.md,csv}` → generated tracked BDN outputs from the required acceptance command; uncommitted/unstaged
- `.pdca/issue-536/rv1/check-report-n2-recheck.md` → exact-source absence note for the driver-described recheck report; no reconstructed report text
- `.pdca/issue-536/rv1/check-report-n3-final.md` → verbatim final CHECK report from `ses_d82b37517ffeCtnwSEp790aasx`, SHA-256 `56872805d84aeed2c1e04aed6981e7642f1a583329decf9eb1a9ec9f8ccc5731`; `.pdca/issue-536/rv1/check-report-n3-record.log` → report/hash/candidate and git read-only verification receipt
- `.pdca/issue-536/rv1/attempts/n1/rg2/` → round-2 navigation trace, AOT publish/native receipts, API build-blocker preflights, wslc diagnostic/checkpoint, candidate hash receipts and updated CHECK packet
- `.pdca/issue-536/rv1/do-report-n1.md` → appended round-2 evidence-only supplement; original report and round-1 supplement retained
- `.pdca/issue-536/rv1/attempts/n1/rg3/` → round-3 host-signal evidence: wslc/readiness logs, frozen build + assembly hashes, per-provider discovery/run/reconciliation receipts, baseline diagnostic, compiled public-API dumps (incl. attrs-enhanced), candidate-hash receipts and rg3 verification summary; no product/test source changes
- `.pdca/issue-536/rv1/check-handoff-rg3-n1.md` → fresh CHECK packet for held-check recheck on rg3 evidence (earlier packets preserved unchanged)
- `.pdca/issue-536/rv1/check-report-n4-rg3.md` → verbatim CHECK n4 report (DEFECT → DO corrective), sha256 `a2555bf40666cb9a99a8cf5326553bf56b02f6ca49b922aeddabd78b9fc0ab56` after CRLF
- `src/nextorm.core/Visitors/Core/CorrelatedQueryExpressionVisitor.cs` (corrective n2) → `TryTransformTableFunctionLambda` also rewrites outer members in the receiver factory chain (e.g. under `WithOrdinality`), lines 1716–1739; hash `20154a1c…c92d`
- `.pdca/issue-536/rv1/attempts/n2/` → corrective n2 evidence: gated builds, PG direct red→green receipts/reconciliation, core focused/subset/full + SQLite unit/live logs, API/AOT/perf reruns with summaries, candidate manifest; n1 evidence untouched
- `.pdca/issue-536/rv1/do-report-n2.md` → corrective DO report n2 (cause, fix file:line, red/green receipts, reuse assessment, criteria evidence without verdict)
- `.pdca/issue-536/rv1/check-handoff-n2.md` → CHECK recheck packet for n2 candidate (earlier packets preserved unchanged)
- `.pdca/issue-536/rv1/check-report-n6-pass.md` → exact-source absence note for driver-reported CHECK n6 PASS (verbatim report unavailable in executor session; not reconstructed); sha256 `ff80500840ead8bb018724bf31d0debd5276fa23e46449175ef5ec4a09f670a7` after CRLF
- `.pdca/issue-536/rv1/act-retro-handoff.md` → retrospective handoff for `pdca-check` retrospective mode (act.md §Retrospective verbatim inline + #536 brief/evidence pointers; no candidate-mode contract); sha256 `7aed6678dbd9cf6f76c6f0bac8c93addc92f253858897748976d5be441849648` after CRLF
- `.pdca/issue-536/rv1/act-prep-n6.py`, `.pdca/issue-536/rv1/act-prep-n6.log` → ACT-preparation script and its execution/hash receipt; no product/test changes, no builds/tests, no staging/commit

Committed scope (ACT closure, exactly 5 paths):
- `src/nextorm.core/Visitors/Core/CorrelatedQueryExpressionVisitor.cs` → modified product (fused correlation lowering; corrective n=2 receiver-chain APPLY TVF outer-member rewrite)
- `src/nextorm.core/Query/Planning/Prepared/PreparedExpressionLowering.cs` → modified product (in-memory nullable/reference comparison in the main lowering traversal)
- `tests/nextorm.core.tests/Ir/IrNodeNormalizationTests.cs` → new test (nested/correlated lowering, boxed and nullable comparisons, no separate normalization traversal)
- `tests/nextorm.integration.tests/Sqlite/Ir/SqliteIrNodeNormalizationLiveTests.cs` → new test (bounded live SQLite coverage)
- `.pdca/status/issue-536.md` → this status file (ACT closure snapshot; commit-hash supplement is post-commit uncommitted metadata, see §ACT record)

Evidence artefacts under `.pdca/issue-536/rv1/**` other than this status file are not part of the commit.

На старте DO tracked product diff был пустым; task-owned diff относительно HEAD ограничен четырьмя product/test файлами, перечисленными выше. Остальные tracked product/test файлы не менялись. `.pdca/status/537.md`–`559.md` и collection status — pre-existing untracked bookkeeping, не изменялись этим DO.

## Git state

status path: `.pdca/status/issue-536.md` — updated this cycle · untracked, durable, not committed · branch `issue-459-ir-fusion` · HEAD `b883b729a90ff978f196e6f714a1fa0c23a237f8` · no staging/commit/push. Same-cycle product/test ledger remains exactly the four frozen candidate files with hashes in the manifest. Four prior tracked BDN result-file changes remain uncommitted/unstaged. Round-2 artifacts are under `.pdca/issue-536/rv1/attempts/n1/rg2/`; scratch source archives/builds remain under `/tmp/opencode/`. Round-3 artifacts are under `.pdca/issue-536/rv1/attempts/n1/rg3/`; baseline archive scratch remains under `/tmp/opencode/issue536-rg3-baseline/`. No other item status was modified. ACT closure: scoped commit of exactly the 5 paths in §Changed files is performed in this ACT turn (collection policy authorises one local commit per completed item after independent PASS; staged set verified pre-commit; no push/merge). Pre-commit HEAD `b883b729a90ff978f196e6f714a1fa0c23a237f8`. The commit hash is recorded in §ACT record/§Progress log as a post-commit supplement in this file — intentionally uncommitted (no second commit/amend). Four prior tracked BenchmarkDotNet result-file changes remain uncommitted/unstaged and are NOT in this commit; collection status and sibling item statuses are not in this commit either.

## Progress log

2026-12-14T15:57:03Z | PLAN | revision 1 | attempt 0 | plan ready; plan_state=ready; await collection ALL-barrier, DO not started | .pdca/issue-536/rv1/plan-r1.md@r1
2026-12-14T15:57:03Z | PLAN | revision 1 | attempt 0 | Notice: полный verbatim planner-отчёт в child-dispatch не передан; закреплены факты dispatch + дословный #536, драйвер сверяет полный оригинал до ALL-barrier/DO | .pdca/issue-536/rv1/plan-r1.md
2026-12-15T18:43:07Z | PLAN | revision 1 | attempt 0 | premise correction / revalidation PLAN r1; plan_state=ready; await ALL-barrier; DO не начат | `.pdca/issue-536/rv1/plan-r1.md@r1` sha256 `c75199cdbb6fcefd3953185bf7082b366a9399c6b9596c8cec13946332290a16`; plan_handoff `.pdca/issue-536/rv1/plan-handoff.json` sha256 `360eb93f4f87da9aed780790d0ce41fcbce39856f1d18a75406fed96fbf8287d`
2026-12-15T19:07:59Z | DO | revision 1 | attempt 1 | DO started; N=1 r=1 n=1; база HEAD `b883b729a90ff978f196e6f714a1fa0c23a237f8`, ветка `issue-459-ir-fusion`; проверка применимости PLAN r1 начата | `.pdca/status/issue-536.md`; evidence_root `.pdca/issue-536/rv1/attempts/n1/`
2026-12-15T20:37:40Z | DO | revision 1 | attempt 1 | implemented candidate frozen; temporary probe removed; core/unit evidence recorded; exact-final bounded SQLite build/live repeat remains unverified because pre-build MemAvailable 2117216 kB < 2621440 kB; no CHECK or verdict; `N=1 r=1 n=1` unchanged | `.pdca/issue-536/rv1/do-report-n1.md`; `.pdca/issue-536/rv1/attempts/n1/candidate-manifest.json`
2026-12-15T20:41:24Z | DO | revision 1 | attempt 1 | Notice: AOT publish was launched with MemAvailable 2158812 kB (< 2621440 kB), exit 0; output preserved but excluded from P1 proof; repeat publish/native run only after successful threshold preflight | `.pdca/issue-536/rv1/attempts/n1/aot-publish.log`; `.pdca/issue-536/rv1/attempts/n1/aot-native-test.log`
2026-12-15T20:48:05Z | DO | revision 1 | attempt 1 | CHECK candidate handoff prepared and read back; CHECK agent not launched per user; distinct judge model basis remains missing for driver confirmation; `N=1 r=1 n=1` unchanged | `.pdca/issue-536/rv1/check-handoff-n1.md`
2026-12-15T20:55:12Z | DO | revision 1 | attempt 1 | exact-final integration evidence gathered after successful MemAvailable preflight: integration build exit 0, 0 warnings/errors; bounded SQLite native-ID group 24/24 pass; AOT re-publish evidence still invalid (below gate), no AOT PASS claim | `.pdca/issue-536/rv1/attempts/n1/final-build-integration-tests-after-free-memory.log`; `.pdca/issue-536/rv1/attempts/n1/live-final/`
2026-12-16T03:35:16Z | DO | revision 1 | attempt 1 | evidence-only AOT re-gather on unchanged candidate: pre-publish MemAvailable 4824840 kB; publish exit 0 / zero IL warning lines; native xUnit 1/1, 47 native scenarios, 12 slices, 47 JIT and 47/47 equal; CHECK not launched. Provenance Notice: driver/user producer attestation conflicts with system model metadata; hold CHECK pending driver resolution | `.pdca/issue-536/rv1/attempts/n1/aot-valid-evidence-summary.json`; `.pdca/issue-536/rv1/do-report-n1.md`; `.pdca/issue-536/rv1/check-handoff-n1.md`
2026-12-16T04:39:53Z | DO | revision 1 | attempt 1 | evidence-only re-gather round 1 completed partially; prior CHECK report not accepted; source/lowering, SQLite provider scope, AOT origin, public source surface, benchmark reconciliation and manifest digest recorded; server-provider APPLY/TVF live runs blocked by wslc inspect/ps vsock failure and absent connection settings; no CHECK; frozen hashes and N=1 r=1 n=1 unchanged; ACT pending | `.pdca/issue-536/rv1/attempts/n1/rg1/536-round1-observations.md`; `.pdca/issue-536/rv1/check-report-n1.md`
2026-12-16T05:13:07Z | DO | revision 1 | attempt 1 | round-2 evidence-only re-gather partially completed: C536-02 navigation trace recorded; clean isolated NativeAOT publish exit 0 with ILC and native/JIT 47/47; API builds withheld on four MemAvailable preflights 1.799–1.802 GB (<2.5 GiB); read-only wslc ps exit 1 UtilAcceptVsock accept4 failed 110, so no server-provider tests; driver-reported recheck not accepted but exact raw report unavailable and noted; no CHECK; N=1 r=1 n=1 unchanged; ACT pending | `.pdca/issue-536/rv1/attempts/n1/rg2/round2-summary.md`; `.pdca/issue-536/rv1/check-report-n2-recheck.md`
2026-12-16T05:17:11Z | DO | revision 1 | attempt 1 | Notice: first isolated AOT publish attempt exited 1 (NETSDK1005 from a literal MSBuildProjectName intermediate path); its original full log was overwritten by the subsequent successful publish log before preservation; diagnosis and evidence-loss limit retained at `.pdca/issue-536/rv1/attempts/n1/rg2/aot-first-attempt-diagnostic.txt`; no product/test change; N=1 r=1 n=1 unchanged | `.pdca/issue-536/rv1/attempts/n1/rg2/aot-first-attempt-diagnostic.txt`; `.pdca/issue-536/rv1/attempts/n1/rg2/aot-publish.log`
2026-12-16T05:26:36Z | CHECK | revision 1 | attempt 1 | final report `not accepted — recoverable CHECK blocker`; C536-02..06 met, C536-01 live and P1 compiled API unverified; confirmed no product defects; budget exhausted; CHECK held pending host availability; counters N=1 r=1 n=1 unchanged; no corrective DO/PLAN/ACT, commit or #537 | `.pdca/issue-536/rv1/check-report-n3-final.md` sha256 `56872805d84aeed2c1e04aed6981e7642f1a583329decf9eb1a9ec9f8ccc5731`; `.pdca/issue-536/rv1/check-report-n3-record.log`
2026-12-16T06:33:24Z | DO | revision 1 | attempt 1 | evidence-only rg3 host-signal resume; wslc exit 0 + authenticated readiness per provider; frozen build exit 0; MySQL/SQLServer T320+T324 pass, MariaDB T320-positive/T324-refusal pass (root substitution disclosed), ClickHouse TVF 4/4 pass; Postgres primary seed-blocked by missing vector extension, direct path 4 Pass/1 Fail with baseline diagnostic Pass recorded; compiled public API identical net10.0/net11.0 within dump scope (attrs dump: only AssemblyInformationalVersion provenance differs); reconciliation missing/unexpected/duplicate 0 everywhere; CHECK packet rg3 rebuilt; CHECK held pending driver recheck, no verdict; counters N=1 r=1 n=1 unchanged; ACT pending | `.pdca/issue-536/rv1/attempts/n1/rg3/live-progress.md`; `.pdca/issue-536/rv1/attempts/n1/rg3/rg3-evidence-verification.json`; `.pdca/issue-536/rv1/check-handoff-rg3-n1.md`
2026-12-16T06:37:04Z | DO | revision 1 | attempt 2 | DO started (corrective); CHECK → DO for defect `536-pg-outerapply-tvf-unbound-outer-parameter` (new key, applied fixes 0 at start); CHECK n4 preserved verbatim; phase DO, counters N=1 r=1 n=2; no CHECK/ACT/commit | `.pdca/issue-536/rv1/check-report-n4-rg3.md`; `.pdca/status/issue-536.md`
2026-12-16T07:03:39Z | DO | revision 1 | attempt 2 | Reconciled persisted n=2 corrective DO evidence: n2 manifest hashes match current tree; same PostgreSQL direct OuterApply TestCaseUniqueID is green; discovery=terminal=5, all Pass, missing/unexpected/duplicate=0; focused core 6/6, affected subset 125/125, full core 4600/4600; SQLite unit 2412 pass/1 environment-gated skip, SQLite live 24/24; API net10/net11 dump comparison and AOT/perf evidence recorded in DO report; no CHECK rerun, candidate held for CHECK recheck, counters unchanged, no commit/#537 | `.pdca/issue-536/rv1/do-report-n2.md`; `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json`; `.pdca/issue-536/rv1/attempts/n2/reconcile-postgres-direct.json`
2026-12-16T07:04:47Z | DO | revision 1 | attempt 2 | Notice: corrected n2 DO report pointer; n2 candidate and receipts remain as already recorded, no rerun; counters unchanged | `.pdca/issue-536/rv1/do-report-n2.md`; `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json`
2026-12-16T07:32:29Z | DO | revision 1 | attempt 2 | evidence-only rg-pg-direct supplement on frozen n=2: temporary PG probe (deleted from product, copy in evidence) proved form A (OuterApply after Join binds p.Item2.Items) and form B (APPLY-after-APPLY binds p.Item2.Position + p.Item1.Id, incl. empty/SQL-NULL preservation); readiness PG 18.7 authenticated, live run exit 0 2/2 Pass, native-ID reconciliation 2/2 missing/unexpected/duplicate=0; candidate hashes unchanged before/after; CHECK not launched; counters N=1 r=1 n=2 unchanged | `.pdca/issue-536/rv1/attempts/n2/rg-pg-direct/commands.txt`; `.pdca/issue-536/rv1/attempts/n2/rg-pg-direct/reconcile-probe.json`; `.pdca/issue-536/rv1/do-report-n2.md`
2026-12-16T07:35:19Z | ACT | revision 1 | attempt 2 | CHECK → ACT accepted (driver-reported CHECK n6 PASS; verbatim report unavailable in this executor session — absence note preserved, not reconstructed); C536-01–C536-06+P1 met, defect `536-pg-outerapply-tvf-unbound-outer-parameter` fixed (1 applied fix); phase ACT record open, outcome pending until retrospective; counters N=1 r=1 n=2 unchanged; no product change, builds/tests, staging or commit in ACT preparation | `.pdca/issue-536/rv1/check-report-n6-pass.md` sha256 `ff80500840ead8bb018724bf31d0debd5276fa23e46449175ef5ec4a09f670a7`; `.pdca/issue-536/rv1/act-retro-handoff.md` sha256 `7aed6678dbd9cf6f76c6f0bac8c93addc92f253858897748976d5be441849648`; `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json` sha256 `a7fe6734cd9213f51cd0d887e7e80f1918a3400a1cb937b79108fd50c0e85341`
2026-12-16T07:37:48Z | ACT | revision 1 | attempt 2 | ACT closed; outcome accepted (done), record completed; retrospective pinned verbatim (sha256 `2d05900eec1c28c0a3d45a5b46f0b6634d9de94475ca591e9705a2e5f5266761`) in §Lessons learned and read back identical; scoped commit of exactly 5 paths follows in this turn (hash supplemented post-commit in this file as uncommitted metadata; no second commit/amend); ACT → EXIT; next collection step #537 on new tip; counters N=1 r=1 n=2 unchanged; no push/merge | `.pdca/issue-536/rv1/retrospective-report.md` sha256 `2d05900eec1c28c0a3d45a5b46f0b6634d9de94475ca591e9705a2e5f5266761`; `.pdca/issue-536/rv1/attempts/n2/candidate-manifest.json` sha256 `a7fe6734cd9213f51cd0d887e7e80f1918a3400a1cb937b79108fd50c0e85341`; `.pdca/status/issue-536.md`
