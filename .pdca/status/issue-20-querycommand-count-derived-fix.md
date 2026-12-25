# Cycle status: issue-20-querycommand-count-derived-fix / cycle 1

## Current state

- task: `issue-20-querycommand-count-derived-fix` · form: `cycle` (ordinary) · specialized skill: `pdca-dotnet` (inherits `pdca-coder`)
- mode: `normal`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1/3` (DO completed the finding and regression coverage on attempt 1; no retry consumed)
- scope: the five recorded `count.derived.*` gaps (`CD-DISTINCT`, `CD-UNION`, `CD-UNION-ALL`, `CD-INTERSECT`, `CD-EXCEPT`) as one local result; threshold `5/5`; explicitly not a full-parity claim · status path: `.pdca/status/issue-20-querycommand-count-derived-fix.md`
- goal: LINQ adapter accepts predicate-less `Count` over all five recorded scalar compositions and returns the exact native outer `Count` result in `QueryCommand`; all five form one accepted local result, no partial credit — §PLAN record r1 and §Original task are authoritative
- phase: `ACT` · record: `completed` · outcome: `accepted` (local scope only) — five recorded `count.derived.*` forms accepted as already-existing behavior confirmed by regression coverage, not five new product fixes and not full `QueryCommand` parity; final ACT completion claimed after the retrospective report was pinned and persisted in §Lessons learned; `N=1/r=1/n=1/3` unchanged; parent campaign stays `blocked`
- do finding: the five `count.derived.*` forms **already return the native outer `Count`** at HEAD `904ad12936d8e2fdb2f64479afcc372b7546fb1e` through both the `QueryCommand.AsQueryable()` bridge and the native `EntityBuilder.AsQueryable()` composition; the recorded "adapter rejects" premise is stale. The only DO change is five-form regression coverage (green from the first run); red→green is unavailable because the task-start candidate already passes all five. Evidence in §DO result.
- source: new explicit user instruction (local authorization) · context refs: `.pdca/status/issue-20-querycommand-parity.md` §Original task (SHA-256 `fe7077738c42bc7b1a19fcfaee96a5ebc76a4236ed42e4856e24ffbad0ab5908`, as of this write; parent remains `blocked`, unmodified); planner session `ses_db47f35a5ffeu4J0cgIYdpSveu`
- criteria: `CD-DISTINCT`, `CD-UNION`, `CD-UNION-ALL`, `CD-INTERSECT`, `CD-EXCEPT`, `CD-COMPAT`, `CD-LIVE`; threshold `5/5` — exact text in §PLAN record `r1` (source: pinned report), not retyped here
- evidence root: `.pdca/issue-20-querycommand-count-derived-fix/rv1/`
- constraints: backward-compatible; preserve every existing test/expectation/refusal assertion; no weakened/deleted/skipped tests; public API and native `QueryCommand` semantics unchanged; excluded surfaces EF, `ToNextOrmQueryable`, `L20-C-0192`, `InMemory`, `linq2db`, other gaps and re-proving `BR03-OWNER`; no Git actions; CRLF, CPM, `TreatWarningsAsErrors=true`; `MemAvailable >= 2621440 kB` immediately before every build-capable command; live evidence required if SQL generation, providers or the query engine are touched.
- baseline anchor: branch `issue-20/native-linq-provider`, HEAD `904ad12936d8e2fdb2f64479afcc372b7546fb1e`, clean tree at status creation (matches the PLAN anchor); no accepted parent baseline
- parent campaign: `.pdca/status/issue-20-querycommand-parity.md` stays `blocked`; its counters, baseline and status are not changed by this cycle; no full-parity claim

## Original task

«ты должен реализовать все, что поддерживается QueryCommand» — exact reference `.pdca/status/issue-20-querycommand-parity.md` §Original task.

New explicit user instruction (verbatim): «Локальный фикс count.derived.* (Recommended) — Разрешаю новую локальную итерацию по 5 записанным пробелам count.derived.{distinct,union,union-all,intersect,except} — без заявки на полный паритет, кампания остаётся blocked. Это повторяет схему BR-01..03.»

## PLAN record

### r1

Complete original planner report (pinned): `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/report-8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775.md","sha256":"8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775"}`

The pinned artefact above is the authoritative complete plan text; the passages below are quoted verbatim for criteria access.

**Запрошенный и сдаваемый результат — один и тот же:** LINQ-адаптер принимает `Count` без предиката над всеми пятью записанными скалярными композициями и возвращает точный результат соответствующего нативного внешнего `Count` в `QueryCommand`. Все пять входят в один принимаемый локальный результат, без частичного зачёта. Деление на единицы исполнения принадлежит DO.

**Метрика:** число закрытых записанных пробелов из пяти. Для каждой формы сравнивается целочисленный результат на одинаковой композиции, проекции, данных и параметрах, при одинаковых провайдере, версии и конфигурации. Зачёт возможен только в условиях, где соответствующая нативная форма поддерживается: отказ адаптера или неподтверждённое совпадение не закрывают пробел. Порог **5/5** следует из явного разрешения на все пять форм. Строки 5–9 `.pdca/issue-20-querycommand-parity/rv1/baseline-reconciled-partial-ledger-v2.tsv` фиксируют исходные отказы, а не новое измерение на текущем HEAD или baseline кампании.

Во всех пяти критериях адаптер не отклоняет записанную допустимую композицию и возвращает ровно тот же `Count`, что и нативная форма, включая `0` при пустом результирующем наборе.

| ID | Принимаемое поведение |
|---|---|
| `CD-DISTINCT` | Считаются строки скалярной проекции после `Distinct`, а не строки до удаления дублей. |
| `CD-UNION` | Считаются строки результата `Union` с устранением дублей по нативной семантике, а не сумма размеров ветвей. |
| `CD-UNION-ALL` | Считаются все строки результата `UnionAll` с сохранением кратности, в том числе повторов между ветвями. |
| `CD-INTERSECT` | Считаются строки нативного пересечения, а не строки одной из исходных ветвей. |
| `CD-EXCEPT` | Считаются строки нативной разности **левой** ветви и правой, не обратной или симметричной разности. |
| `CD-COMPAT` | Публичный API, нативная семантика `QueryCommand`, ранее поддержанное поведение и все закреплённые отказы сохраняются. Разрешение на пять форм не разрешает принимать иные неподдерживаемые формы или ослаблять, удалять либо пропускать существующие тесты, ожидания и утверждения об отказе. |
| `CD-LIVE` | Если затронуты генерация SQL, провайдеры или движок запросов, обязательное поведение в применимых условиях подтверждено на живой СУБД. Недоступность обязательной среды не означает неприменимость и не даёт зачёта. |

## Approval record

`approved`: approval ref `issue-20-querycommand-count-derived-fix/N1/r1/CD-DISTINCT+CD-UNION+CD-UNION-ALL+CD-INTERSECT+CD-EXCEPT+CD-COMPAT+CD-LIVE/8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775` — approver: user (via driver message), recorded 2026-12-06T13:27:25.323453381+00:00; reason: approved the pinned PLAN; explicit effort choice: no limit; identity covered: task `issue-20-querycommand-count-derived-fix`, cycle `N=1`, revision `r=1`, criteria set above. No separate approval is claimed for any later revision.

## DO result

Candidate: task-start HEAD `904ad12936d8e2fdb2f64479afcc372b7546fb1e` plus new regression coverage in `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs` (SHA-256 `463087fad8996f507732b84d4fc6412823b3595035dae010e410ca6d45e23216`); **no product source change**. The recorded `count.derived.*` refusal premise is **refuted at this HEAD**: predicate-less `Count` over all five scalar compositions already returns the native outer `Count` through both the `QueryCommand.AsQueryable()` bridge and the native-root composition, and each adapter call executes one SQL `COUNT`. All five criteria are therefore **already implemented in the baseline**, not newly implemented; the added tests are green from their first run. Red→green could not be produced honestly: there is no unfixed candidate for these five forms in this checkout. This is the exact premise/process deviation for the driver and CHECK.

Units (DO execution was not otherwise split):
- `U1 baseline+probe` | done | `CD-DISTINCT`–`CD-EXCEPT` baseline evidence | task-start suite 82/82, probe 3/3, both exit 0; no product edit.
- `U2 five-form regression coverage` | done | `CD-DISTINCT`, `CD-UNION`, `CD-UNION-ALL`, `CD-INTERSECT`, `CD-EXCEPT`, `CD-COMPAT` | new test file; 5/5 exit 0.
- `U3 affected suite + build + live SQLite` | done | `CD-COMPAT`, `CD-LIVE` (SQLite) | 95/95 exit 0; build 0 warnings/0 errors exit 0.

Per-criterion status:
- `CD-DISTINCT` — **implemented in the baseline** (no product change); native outer `Count` 4, bridge 4, native-root adapter 4; one SQL `COUNT`. Test `Count_DerivedDistinct_MatchesNativeOuterCount` at `CountDerivedRegressionTests.cs:21`.
- `CD-UNION` — **implemented in the baseline**; native 5, bridge 5, native-root adapter 5 (8 branch rows collapse to 5); one SQL `COUNT`. Test at line 36.
- `CD-UNION-ALL` — **implemented in the baseline**; native `UnionAll` 8, bridge `Concat` 8, native-root `Concat` 8; duplicates preserved; one SQL `COUNT`. Test at line 56.
- `CD-INTERSECT` — **implemented in the baseline**; native 2, bridge 2, native-root adapter 2; one SQL `COUNT`. Test at line 76.
- `CD-EXCEPT` — **implemented in the baseline**; native/bridge/native-root left-minus-right 2; reversed 1; one SQL `COUNT` per call. Test at line 95.
- `CD-COMPAT` — **met for the candidate**: no product source change; the task-start baseline and the 95-test affected suite are green; no existing test/expectation/refusal assertion was weakened, deleted, disabled or skipped; public API and native `QueryCommand` semantics untouched.
- `CD-LIVE` — **met for SQLite live (in-process)**: the new tests compare adapter and native on a live SQLite database and assert the emitted `COUNT`. Server providers were not exercised: `NEXTORM_*_CONNECTION` is unset and the Docker endpoint is unavailable; the namespace-wide run selected 5 Postgres/SQL Server tests that failed closed at provider construction (`95 passed / 5 failed`, infrastructure, not a product result). No claim for MySQL/MariaDB/ClickHouse.

Exact runs (exit status, key numbers, log under `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/`):

Run manifest with exact commands and selected cases: `run-manifest.md` (SHA-256 `0986d8e6ebe1b6d7d121035e7faca013a6b741a064cb18c4bfb3fc37adf79a6a`).

Prepared CHECK handoff (candidate mode, complete CHECK contract plus applicable `pdca-coder`/`pdca-dotnet` sections): `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/check-0f2d8487d635a963523937df0da6597ee477bea00db7873703063e465bf08557.md","sha256":"0f2d8487d635a963523937df0da6597ee477bea00db7873703063e465bf08557"}`.
- `dotnet test ... --filter "FullyQualifiedName~NativeQueryableCountTests|FullyQualifiedName~BridgeTranslationRegressionTests"` → exit 0, 82 total / 82 passed / 0 failed / 0 skipped, 41.6 s → `baseline-existing-tests.log`.
- probe at HEAD → exit 0, 3 total / 3 passed, 8.4 s → `probe-current-head-3.log` (first two probes 2/2 and 2/2 also exit 0; `probe-current-head.log`, `probe-current-head-2.log`).
- `dotnet test ... --filter "FullyQualifiedName~CountDerivedRegressionTests"` → exit 0, 5 total / 5 passed, 12.2 s → `regression-five-forms.log`.
- exact affected classes (four native-queryable/bridge classes + the new class) → exit 0, 95 total / 95 passed / 0 failed / 0 skipped, 20.3 s → `affected-native-queryable-exact.log`.
- namespace-wide attempt → exit 2, 100 total / 95 passed / 5 failed, all five failures are provider-unavailable constructor failures for Postgres/SQL Server → `affected-native-queryable.log` (recorded, not counted as a product failure).
- `dotnet build tests/nextorm.integration.tests -c Debug` → exit 0, 0 Warning(s), 0 Error(s), 12.6 s → `build-affected-project.log`.
- core convention tests (`IntegrationSuiteScopingTests` + `AssertionStyleTests`) → exit 0, 4 total / 4 passed, 14.7 s → `conventions.log`.

Docs: no change. `docs/guide/02-projections.md` and `docs/ru/guide/02-projections.md` already document `Count()`/`LongCount()` as native scalar commands on a supported projection and set-operation composition; this DO adds tests only and exposes no new user-visible behavior.

Deviation/blocker: the required red run is absent because the premise is refuted (the unfixed candidate is already green); the server-provider live gap is recorded. No PASS, no CHECK, no acceptance is claimed.

CHECK handoff correction (bookkeeping only; no product, test, evidence or counter change): the handoff recorded above was generated while the status still carried SHA-256 `0ff0521c640298fb0948ab5fcf8d9eee52a05e4a62c531a694ac56140c5ccc37`; the status was then finalised, so that embedded status hash and its `phase DO` pointer are stale. The delivered handoff is a corrected content-addressed `check-<hash>.md` under the same `rv1/` directory, produced from the original bytes with only those two pointers updated: the complete inline CHECK contract (`check.md`), the applicable `pdca-coder`/`pdca-dotnet` sections, the frozen candidate identity, the original task, the seven criteria and every evidence pointer are byte-identical. Its exact `{path, sha256}` is returned to the driver for the CHECK dispatch and pins the final status SHA-256; the original handoff stays unmodified as history. This status does not embed its own post-freeze hash, because recording it would change the hashed bytes; the corrected handoff's `Status:` line is the authoritative fingerprint of this file.

CHECK-requested evidence re-gather (not an implementation attempt; `N=1/r=1/n=1/3` unchanged; no product-source change; no acceptance and no PASS):
- CHECK request (forwarded verbatim): «на том же замороженном продуктовом кандидате представить (1) один ограниченный SQLite-прогон либо уже существующие эквивалентные результаты по пяти именованным пустым композициям, с `native outer == bridge == native-root == 0`, фактической выборкой и exit code; (2) наблюдение сравнения кандидата с исходным `904ad129…` в разрешённых границах, различающее добавленный тест и изменения существующего продукта, тестов, фикстур или конфигурации. Нужен результат сравнения, не копии файлов и не diff.»
- Candidate: same frozen product candidate `904ad12936d8e2fdb2f64479afcc372b7546fb1e`; the test-only file now contains ten tests (five populated + five empty-result forms), SHA-256 `dcad325dff7551034678177f4ff37cecad7c603f38b10c8a5f412faf8c6d158a` (previous five-test version `463087fad8996f507732b84d4fc6412823b3595035dae010e410ca6d45e23216`); no product source change.
- Empty-result coverage: `distinct`, `union`, `union-all`, `intersect` and `except` over two empty tables with the same schema, data, provider and configuration; each test asserts native outer `context.From(command).Count() == 0`, `command.AsQueryable().Count() == 0`, native-root adapter `Count() == 0` (and bridge-root adapter `0`), plus one emitted SQL `COUNT(` per call. New tests at `:122`, `:136`, `:154`, `:172`, `:190`; the five existing populated tests at `:21`, `:36`, `:56`, `:76`, `:95` are unchanged.
- Build (compilable input changed; `MemAvailable=5273204 kB`): exact command in the run record; exit `0`, 0 Warning(s), 0 Error(s) → `build-affected-project-empty-forms-20261206T140320Z.log`.
- Test run: run ID `n1-empty-forms-20261206T140320Z`; SQLite in-process; class filter `FullyQualifiedName~CountDerivedRegressionTests` (class, not namespace); `MemAvailable=3888204 kB`; exit `0`, 10 total / 10 passed / 0 failed / 0 skipped, 5.9 s → `empty-forms-20261206T140320Z.log`.
- Per-form, expected = actual (`native outer / bridge / native-root`): distinct `0/0/0`; union `0/0/0`; union-all `0/0/0`; intersect `0/0/0`; except `0/0/0`. The actual values are the passing equality assertions; each adapter call emitted one SQL `COUNT(`.
- Candidate vs baseline `904ad129`: `git status --short -- src tests` → only the new test file; `git diff --stat 904ad129 -- src tests` → empty; `git ls-files --others --exclude-standard -- src tests` → only the new test file. No modified tracked product/test/fixture/config file → `candidate-vs-baseline-20261206T140320Z.log`.
- Detailed run record: `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/empty-forms-run-20261206T140320Z.md`.
- Refreshed CHECK handoff (same complete CHECK contract; only the status hash, candidate hash and re-gather evidence pointers updated) supersedes `check-49f998239669fda82e4268f374567ce40ed9b0aa0d43b88606cd521d04e46fff.md`; its exact `{path, sha256}` is returned to the driver and pins this status's final SHA-256.
- Residual: red→green still unavailable (the baseline already returns the native counts; no product fix exists to turn red); server providers remain unverified; SQLite live only. No acceptance, no PASS.

## CHECK record

`accepted` → CHECK → ACT at `N=1/r=1/n=1/3`. Exact original final CHECK report from `ses_db457b1b1ffex9cZSE5A41Dmb7` («Финальный CHECK после досбора», full text), pinned by the verified transport: `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/report-b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5.md","sha256":"b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5"}`. The report accepts the local result on the unchanged product at `904ad129…` (5/5 forms, all seven criteria `met`, SQLite live including empty results), expressly as confirmation of existing behavior plus regression coverage, not five new product fixes; no new attempt, parent campaign `blocked`, no full-parity claim. Per-criterion matrix with evidence pointers in §ACT record.

## ACT record

Outcome: `accepted` for the local scope only — the five recorded `count.derived.*` forms (`CD-DISTINCT`, `CD-UNION`, `CD-UNION-ALL`, `CD-INTERSECT`, `CD-EXCEPT`) are accepted as **already-existing behavior confirmed by regression coverage**, not as five new product fixes, and **not** as full `QueryCommand` parity. Exact independent CHECK report: `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/report-b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5.md","sha256":"b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5"}` (see §CHECK record). No new attempt; counters `N=1/r=1/n=1/3` unchanged.

Per-criterion matrix (CHECK verdict; complete report by reference):

| ID | Status | CHECK evidence pointer |
|---|---|---|
| `CD-DISTINCT` | `met` | CHECK report row `CD-DISTINCT`; `run-manifest.md:31,37–46`; `empty-forms-run-20261206T140320Z.md:35,41–45` |
| `CD-UNION` | `met` | CHECK report row `CD-UNION`; `run-manifest.md:32,37–46`; `empty-forms-run-20261206T140320Z.md:36,41–45` |
| `CD-UNION-ALL` | `met` | CHECK report row `CD-UNION-ALL`; `run-manifest.md:33,37–46`; `empty-forms-run-20261206T140320Z.md:37,41–45` |
| `CD-INTERSECT` | `met` | CHECK report row `CD-INTERSECT`; `run-manifest.md:34,37–46`; `empty-forms-run-20261206T140320Z.md:38,41–45` |
| `CD-EXCEPT` | `met` | CHECK report row `CD-EXCEPT`; `run-manifest.md:35,37–46`; `empty-forms-run-20261206T140320Z.md:39,41–45` |
| `CD-COMPAT` | `met` | CHECK report row `CD-COMPAT`; `candidate-vs-baseline-20261206T140320Z.log:1–8`; `baseline-existing-tests.log:4–10`; `affected-native-queryable-exact.log:4–10` |
| `CD-LIVE` | `met` | CHECK report row `CD-LIVE`; `empty-forms-run-20261206T140320Z.md:5–11,25–45`; `run-manifest.md:37–43`; `candidate-vs-baseline-20261206T140320Z.log:1–8` |

Preserved findings and limits:
- Premise refutation: the five recorded `count.derived.*` ledger rows (`.pdca/issue-20-querycommand-parity/rv1/baseline-reconciled-partial-ledger-v2.tsv`, rows 5–9) are stale at HEAD `904ad12936d8e2fdb2f64479afcc372b7546fb1e`; the unchanged candidate already returns the native outer `Count`; no red→green was available because the baseline is already green. CHECK recorded the premise finding `refuted` and accepted the observed behavior; this is not a fix of a reproduced defect.
- Candidate: test-only `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs`, SHA-256 `dcad325dff7551034678177f4ff37cecad7c603f38b10c8a5f412faf8c6d158a`, ten tests (five populated + five empty-result forms); **no product source change**.
- Runs: baseline 82/82; probe 3/3; five-form 5/5; re-gather 10/10 SQLite-live (exit 0); affected exact roster 95/95; build 0 Warning(s)/0 Error(s); conventions 4/4; over-selected namespace 100 total / 95 passed / 5 failed at provider construction (infrastructure, not a product result). Logs under `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/`; run record `empty-forms-run-20261206T140320Z.md`.
- Comparison: only the new test file; no modified tracked product, existing test, fixture or configuration file (`candidate-vs-baseline-20261206T140320Z.log`).
- Server providers: unverified and not claimed; `CD-LIVE` is SQLite in-process only. The invalid `--list-tests --filter` discovery invocation is documented as not a run.
- Entry context: the new user authorization opened this local cycle from the parent campaign's terminal `blocked` state (`N=4/r1/n=1/3`, ACT completed `incomplete/STOP`, no accepted baseline; terminal N=4 PLAN `report-dc2f47246959027f292433a39a1475ac45b39c541282827f472a27ac92fc2635.md`); parent campaign `.pdca/status/issue-20-querycommand-parity.md` remains `blocked` and untouched (SHA-256 `fe7077738c42bc7b1a19fcfaee96a5ebc76a4236ed42e4856e24ffbad0ab5908`); no full-parity claim.
- Residual/unfinished: none for the seven local criteria (all `met`). The only unfinished ACT obligation is the mandatory retrospective: `## Lessons learned` stays `pending: retrospective not yet conducted`; a packet with the complete inline retrospective protocol is prepared for a fresh `pdca-check` in retrospective mode. Final ACT completion is **not** claimed until the raw retrospective report is persisted verbatim or by exact reference. Next authorized action: dispatch that packet.

Final ACT completion: the exact original retrospective report from `ses_db44c9697ffeewBKn7kgDHgFfF` («Ретроспектива `issue-20-querycommand-count-derived-fix`», full text) was pinned by the verified transport and persisted verbatim in §Lessons learned: `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/report-de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614.md","sha256":"de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614"}`. The earlier sequencing condition is satisfied; final ACT completion is now claimed for `N=1/r=1/n=1/3` as an accepted local result. No new attempt, no full-parity claim, parent campaign remains `blocked`; no Git actions.

## Lessons learned

Exact original retrospective report from `ses_db44c9697ffeewBKn7kgDHgFfF` («Ретроспектива `issue-20-querycommand-count-derived-fix`», full text), pinned by the verified transport: `{"path":".pdca/issue-20-querycommand-count-derived-fix/rv1/report-de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614.md","sha256":"de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614"}`. Recorded verbatim below.

**Ретроспектива `issue-20-querycommand-count-derived-fix`**

Ссылки на строки ниже относятся к `.pdca/status/issue-20-querycommand-count-derived-fix.md`.

1. **Границы и полномочия.** PLAN родительского N4 разрешал измерять полную базу, но не исправлять продукт. После `incomplete/STOP` основанием для отдельного цикла стало новое разрешение пользователя на пять форм, а не наличие пяти строк в реестре. Локальный PLAN закрепил порог `5/5`, и пользователь утвердил его до DO. Такую границу стоит сохранять явно: локальный результат не меняет базу, счётчики или статус `blocked` родительской кампании. **Основание:** строки 19–35, 49–51, 128; ограничения N4 — в указанном там отчёте PLAN, строки 23–30.

2. **Проверка исходной предпосылки.** DO проверил записанный отказ до правки продукта. На `904ad129…` все пять форм уже возвращали ожидаемый результат на SQLite. Поэтому результат цикла — регрессионные тесты, а не пять исправлений; воспроизведённого перехода red→green нет. Для работы по историческому реестру полезно сначала сравнить поведение на текущем кандидате с нативным результатом и отдельно назвать, что именно добавил цикл. Почему прежняя запись разошлась с текущим наблюдением, материалы не устанавливают. **Основание:** строки 53–69, 122–126, 162–165.

3. **Полнота доказательств.** Условие «включая `0`» относилось к каждой форме, а первые пять тестов покрыли только непустые результаты. Число прошедших тестов также не показывало, что прежние проверки не менялись. CHECK объединил оба вопроса в один досбор: точный запуск класса дал `10/10`, exit `0`, с `0/0/0` для каждой пустой формы; сравнение `src` и `tests` с исходным состоянием показало только новый тестовый файл. В следующий раз эти два свидетельства стоит включить в первую передачу. Точная выборка класса здесь полезнее запуска пространства имён: тот захватил пять серверных тестов, остановившихся ещё в конструкторах провайдеров. **Основание:** строки 35–47, 76–80, 90–100.

**Пределы.** Финальный CHECK зафиксировал локальную приёмку после досбора, без новой попытки (`N=1/r=1/n=1/3`); история дефектов пуста. Наблюдения ограничены SQLite in-process: серверное поведение и полный паритет из них не следуют. Ретроспектива использует существующие записи, без новых запусков или изменений. **Основание:** строки 102–108, 122–141.

**Ретроспектива завершена.** Запись отчёта в ACT этим сигналом не подтверждается.

## Revision history

`none`

## Defect history

`none`

## Changed files

- `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs` → ten-test regression coverage: five populated forms (tests at `:21`, `:36`, `:56`, `:76`, `:95`) plus five empty-result forms (tests at `:122`, `:136`, `:154`, `:172`, `:190`), SHA-256 `dcad325dff7551034678177f4ff37cecad7c603f38b10c8a5f412faf8c6d158a` (previous five-test-only version `463087fad8996f507732b84d4fc6412823b3595035dae010e410ca6d45e23216`); no product source change.
- `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/empty-forms-run-20261206T140320Z.md` → CHECK-requested re-gather record; full logs `empty-forms-20261206T140320Z.log`, `build-affected-project-empty-forms-20261206T140320Z.log`, `candidate-vs-baseline-20261206T140320Z.log` (all local, Git-ignored via `.pdca/*`).
- `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5.md` → pinned exact final CHECK report (verdict `accepted`), SHA-256 `b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5`; source session `ses_db457b1b1ffex9cZSE5A41Dmb7` («Финальный CHECK после досбора», full text).
- `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614.md` → pinned exact original retrospective report (full text persisted in §Lessons learned), SHA-256 `de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614`; source session `ses_db44c9697ffeewBKn7kgDHgFfF` («Ретроспектива `issue-20-querycommand-count-derived-fix`», full text).
- `.pdca/status/issue-20-querycommand-count-derived-fix.md` → cycle record updated with approval, DO finding and evidence.
- `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775.md` → pinned planner report (unchanged; see §PLAN record).
- `.pdca/scripts/report_ref.py` → staged helper copy (unchanged; SHA-256 `e0677e69b75219de214a34a508d0d845bc8284e08d314091d13c2c8bf816a9c6`).
- `.pdca/scripts/check_handoff.py` → byte-identical staged copy of `pdca/scripts/check_handoff.py` (SHA-256 `4a387705f443227185bc679cc1dd04e522aaa2c82261cf8c933fd48dca12d830`) used for the candidate CHECK handoff; no product file changed.

## Git state

status path: `.pdca/status/issue-20-querycommand-count-derived-fix.md` — created and modified this cycle · untracked (durable on disk, not committed); no add/stage/commit/push. New test file: `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs` — created this cycle · untracked; no product source file changed. Baseline: branch `issue-20/native-linq-provider`, HEAD `904ad12936d8e2fdb2f64479afcc372b7546fb1e`, clean tree at creation (matches the PLAN anchor); no accepted parent baseline. Same-cycle touched files: the status (untracked), the new test file (untracked), the pinned report and the helper copy under `.pdca/` (both ignored by Git via `.pdca/*` and `/.pdca/scripts/`); parent campaign `.pdca/status/issue-20-querycommand-parity.md` unchanged (SHA-256 `fe7077738c42bc7b1a19fcfaee96a5ebc76a4236ed42e4856e24ffbad0ab5908`). Status freeze for CHECK: the final SHA-256 of this file is pinned in the corrected CHECK handoff generated after the last status edit; no self-hash is embedded, because writing the post-edit hash into this file would change the hashed bytes. After the CHECK-requested re-gather the file is re-frozen: the refreshed CHECK handoff pins its final SHA-256 under the same convention; the evidence logs and run record under `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/` are local and Git-ignored; still no add/stage/commit/push. The ACT write is the final freeze for the retrospective packet: the packet pins this file's final SHA-256 under the same no-self-hash convention; the pinned CHECK report, the retrospective brief and the packet are local under `.pdca/issue-20-querycommand-count-derived-fix/rv1/` (Git-ignored); the status remains untracked; the parent campaign is untouched. The retrospective persistence is the final status edit: the exact original retrospective report is pinned under the same `rv1/` directory (Git-ignored) and persisted verbatim in §Lessons learned; final ACT completion is claimed; the status and the test file remain untracked/uncommitted, with no add/stage/commit/push; the final status SHA-256 is returned with the ACT finalization, not embedded, under the no-self-hash convention.

## Progress log

2026-12-06T13:22:30.250194815+00:00 | PLAN | revision 1 | attempt 0 | plan pinned: complete original planner report `ses_db47f35a5ffeu4J0cgIYdpSveu` («PLAN — локальный фикс `count.derived.*`») via `.pdca/scripts/report_ref.py opencode`; SHA-256 `8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775` | `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775.md`
2026-12-06T13:23:30.278571306+00:00 | PLAN | revision 1 | attempt 0 | status created from the base CYCLE RECORD skeleton; plan recorded; approval ref pending (normal mode); DO not started | `.pdca/status/issue-20-querycommand-count-derived-fix.md`
2026-12-06T13:27:25.323453381+00:00 | PLAN | revision 1 | attempt 0 | user approved the pinned PLAN and chose no effort limit (normal mode) | approval ref `issue-20-querycommand-count-derived-fix/N1/r1/CD-DISTINCT+CD-UNION+CD-UNION-ALL+CD-INTERSECT+CD-EXCEPT+CD-COMPAT+CD-LIVE/8f124c5cd5bec0aa0b836324288c3965f27be5a9fbd2bb4e06271d4dfbf35775`
2026-12-06T13:27:25.323453381+00:00 | DO | revision 1 | attempt 1/3 | DO started; establishing the task-start baseline before any edit | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/`
2026-12-06T13:32:27Z | DO | revision 1 | attempt 1/3 | task-start baseline: `NativeQueryableCountTests` + `BridgeTranslationRegressionTests` 82/82 passed, 0 failed, 0 skipped, exit 0 | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/baseline-existing-tests.log`
2026-12-06T13:44:25Z | DO | revision 1 | attempt 1/3 | five-form probe at HEAD `904ad129`: distinct/union/union-all/intersect/except already return the native outer `Count` through the bridge and native-root adapters; 3/3 passed, exit 0; recorded "adapter rejects" premise refuted, no product change | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/probe-current-head-3.log`
2026-12-06T13:50:24Z | DO | revision 1 | attempt 1/3 | five-form regression coverage added: 5/5 passed, exit 0; red baseline unavailable because the unfixed candidate already passes | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/regression-five-forms.log`; `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs`
2026-12-06T13:51:14Z | DO | revision 1 | attempt 1/3 | namespace-wide selection accidentally included Postgres/SQL Server provider tests: 100 total / 95 passed / 5 failed at provider construction (unavailable environment); not a product result | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/affected-native-queryable.log`
2026-12-06T13:51:55Z | DO | revision 1 | attempt 1/3 | exact affected classes + new tests: 95/95 passed, 0 failed/skipped, exit 0 | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/affected-native-queryable-exact.log`
2026-12-06T13:52:24Z | DO | revision 1 | attempt 1/3 | affected project build: exit 0, 0 Warning(s), 0 Error(s) | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/build-affected-project.log`
2026-12-06T13:53:12Z | DO | revision 1 | attempt 1/3 | DO result recorded: candidate = baseline + five-form regression tests; five criteria already implemented, red unavailable, SQLite live met, server providers unverified; CHECK not run | `.pdca/status/issue-20-querycommand-count-derived-fix.md`
2026-12-06T13:55:16Z | DO | revision 1 | attempt 1/3 | core convention tests (`IntegrationSuiteScopingTests` + `AssertionStyleTests`): 4/4 passed, exit 0; new test file accepted as SQLite-backed integration coverage | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/conventions.log`
2026-12-06T13:56:04Z | DO | revision 1 | attempt 1/3 | run manifest with exact commands, selected cases and red/live status recorded | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/run-manifest.md` (SHA-256 `0986d8e6ebe1b6d7d121035e7faca013a6b741a064cb18c4bfb3fc37adf79a6a`)
2026-12-06T13:57:07Z | DO | revision 1 | attempt 1/3 | CHECK handoff prepared (candidate mode; complete CHECK contract + applicable `pdca-coder`/`pdca-dotnet` sections) | `.pdca/issue-20-querycommand-count-derived-fix/rv1/check-0f2d8487d635a963523937df0da6597ee477bea00db7873703063e465bf08557.md` (SHA-256 `0f2d8487d635a963523937df0da6597ee477bea00db7873703063e465bf08557`)
2026-12-06T14:00:00Z | DO | revision 1 | attempt 1/3 | status finalised for the CHECK handoff: phase `CHECK`, record `open`, outcome `pending` (not accepted), awaiting independent CHECK; counters unchanged N=1/r=1/n=1/3; no product/test/evidence change | `.pdca/status/issue-20-querycommand-count-derived-fix.md`
2026-12-06T14:00:00Z | DO | revision 1 | attempt 1/3 | CHECK handoff pointer corrected and re-pinned: complete CHECK contract and brief byte-identical, only the stale status SHA-256 (`0ff0521c640298fb0948ab5fcf8d9eee52a05e4a62c531a694ac56140c5ccc37`) and `phase DO` pointer updated; original handoff retained unchanged; final status hash pinned in the corrected handoff | content-addressed `check-<hash>.md` under `.pdca/issue-20-querycommand-count-derived-fix/rv1/` (exact hash returned to the driver)
2026-12-06T14:03:20Z | DO | revision 1 | attempt 1/3 | CHECK requested one bounded evidence re-gather (five empty compositions + candidate-vs-baseline); test-only file extended with five empty-result tests, SHA-256 `dcad325dff7551034678177f4ff37cecad7c603f38b10c8a5f412faf8c6d158a`; no product change; counters unchanged | `tests/nextorm.integration.tests/Core/NativeQueryable/CountDerivedRegressionTests.cs`; run ID `n1-empty-forms-20261206T140320Z`
2026-12-06T14:07:02Z | DO | revision 1 | attempt 1/3 | affected project build (`MemAvailable=5273204 kB`): exit 0, 0 Warning(s), 0 Error(s) | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/build-affected-project-empty-forms-20261206T140320Z.log`
2026-12-06T14:07:15Z | DO | revision 1 | attempt 1/3 | SQLite class run (`MemAvailable=3888204 kB`): exit 0, 10 total / 10 passed / 0 failed / 0 skipped; five empty forms native/bridge/native-root all `0` | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/empty-forms-20261206T140320Z.log`
2026-12-06T14:07:33Z | DO | revision 1 | attempt 1/3 | candidate vs baseline `904ad129`: only the new test file; no tracked `src tests` modifications, fixtures or configuration | `.pdca/issue-20-querycommand-count-derived-fix/rv1/attempts/n1/candidate-vs-baseline-20261206T140320Z.log`
2026-12-06T14:08:41Z | DO | revision 1 | attempt 1/3 | status re-frozen for the CHECK re-gather; refreshed handoff pins the final status SHA-256 under the no-self-hash convention; `N=1/r=1/n=1/3` unchanged; no acceptance/PASS | `.pdca/status/issue-20-querycommand-count-derived-fix.md`
2026-12-06T14:11:21Z | CHECK | revision 1 | attempt 1/3 | final CHECK returned `accepted` → ACT; exact full report pinned from `ses_db457b1b1ffex9cZSE5A41Dmb7` («Финальный CHECK после досбора»); all seven criteria `met`; no new attempt | `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5.md` (SHA-256 `b29c4dfcf774ebea801546e6b70d48328be69f1c6f8b3b653ecbfd160b673ba5`)
2026-12-06T14:12:02Z | ACT | revision 1 | attempt 1/3 | ACT recorded `accepted` for the local scope only: five `count.derived.*` forms as already-existing behavior confirmed by regression coverage, not five new fixes and not full parity; counters `N=1/r=1/n=1/3` unchanged; parent campaign `blocked`; final ACT completion pending the mandatory retrospective | `.pdca/status/issue-20-querycommand-count-derived-fix.md`
2026-12-06T14:12:02Z | ACT | revision 1 | attempt 1/3 | retrospective packet prepared for a fresh `pdca-check` in retrospective mode with the complete inline protocol; `## Lessons learned` stays `pending: retrospective not yet conducted`; final ACT completion only after the raw retrospective is persisted | retrospective brief/packet under `.pdca/issue-20-querycommand-count-derived-fix/rv1/` (exact packet pair returned to the driver)
2026-12-06T14:14:24Z | ACT | revision 1 | attempt 1/3 | exact original retrospective report pinned from `ses_db44c9697ffeewBKn7kgDHgFfF` («Ретроспектива `issue-20-querycommand-count-derived-fix`», full text) and persisted verbatim in §Lessons learned; final ACT completion claimed; counters `N=1/r=1/n=1/3` unchanged; no new attempt | `.pdca/issue-20-querycommand-count-derived-fix/rv1/report-de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614.md` (SHA-256 `de3f5be9d56652e525c36a661465bcaad9d7cc90ac08ad9668ed8bbe0ffba614`)
