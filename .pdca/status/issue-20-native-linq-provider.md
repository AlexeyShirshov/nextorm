# issue-20-native-linq-provider

## Campaign state

Status: done
Mode: normal
Form: incremental   Overlay: pdca-dotnet
Goal: `M = 3 из 3` с соблюдением применимых `IQP-01`–`IQP-05`, сохранением нативной семантики и явным отказом для неподдерживаемых форм (PLAN, строка 34).
Global acceptance: § Original task; точный контракт в закреплённом PLAN, строки 20–40, 47–61.
Recipe: закреплённый PLAN, строки 24–40 (нормативный текст); принята исходная база `M₀=0/3`; единица прироста без потерь по PLAN.
Allowed surface: текущий worktree; для BASE-01 без продуктовых изменений.
Increment unit: одна новая выполненная возможность без потерь; BASE-01 фиксирует исходное состояние.
Floor: `ΔM ≥ 1` (предварительно)   Target: `M₀ + 1 = 1/3` как минимальный прирост от исходного состояния; цель кампании — 3 из 3.
Preparation ref: `.pdca/issue-20-native-linq-provider/preparation.md@r1`
Commit policy: none (PLAN; разрешение отсутствует).
Constraints: PLAN, строки 36–40, 59–63; не менять матрицу, не начинать DO без одобрения.
Effort accounting: PLAN, строка 62; прогноз, не лимит; BASE-01 завершён, фактические времена запусков в логах.
Baseline evidence: измерение принято и зафиксировано в ACT: `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md`.
Evidence root: `.pdca/issue-20-native-linq-provider-step-3/rv1/`
Steps: BASE-01 → исходной базы не было → кредит: установлена сопоставимая база `(S,C,E)=(не выполнено, не выполнено, не выполнено)`, `M₀=0/3` (знание, не прирост продукта) → accepted → `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md`, CHECK в записи шага.
  S → принятая база M₀=0/3 → кредит: нативный одиночный `Queryable.Select`, ΔM=+1, M=1/3 → accepted → `.pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md`.
  C → принятая база M=1/3 → кредит: нативный `Where → Select`, ΔM=+1, M=2/3 → accepted (CHECK; ACT открыт) → `.pdca/issue-20-native-linq-provider-step-3/rv1/report-e4f79d006bffb91981a7060243b28887d7d71442385e22473c263a16528ab290.md`.
  C — ACT закрыт, ретроспектива `.pdca/issue-20-native-linq-provider-step-3/rv1/report-943689325d2d2a4e844352f9701a2ce2b9f824afa09b22eb40d5a3e321df2b6c.md`; принятие и кредит выше неизменны.
  E → принятая основа M=2/3 → `accepted` в совмещённом CHECK; ΔM=+1, M=3/3; ACT завершён → `.pdca/issue-20-native-linq-provider-step-4/rv1/report-3f86707edca54598090828b284b33a4d53a5ac995485d59e0ab8efbc73b728d4.md`.
Current step: E   Phase: ACT   Cycle: 4   Plan revision: r1   Attempt: 1/3
Next-step seed: не применимо; кампания завершена.
Accepted knowledge: BASE-01: `(S,C,E)=(не выполнено, не выполнено, не выполнено)`, `M₀=0/3`; 16 нативных runtime DLL, Debug, net10.0/net11.0; проверено необходимое условие, не поведение SQL/live/perf. `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md`, `#### CHECK record`. S подтверждён на SQLite/net11.0, net10.0 — сборка (`.pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md`).
  C подтверждён на SQLite/net11.0; net10.0 — сборка и поставка, не live; E вне оценки. CHECK C в § Step records.
Assumptions and unknowns: Вектор подтверждён независимым CHECK; доступность live-среды не установлена.
Rejected approaches: см. ограничения PLAN; в этом цикле подходы не исполнялись.
Deferred: продуктовые шаги до решения planner и отдельного применимого одобрения.
Blockers: нет.
Protected/foreign: EF и Phase 0 вне объёма; матрица не изменяется; чужие изменения не учитываются.
Decisions: точный PLAN закреплён в § Step records; подготовка вынесена в неизменяемую ревизию r1.
Defect history: S-DESIGN-REPORT-LANGUAGE, S-BUILD-CREF, S-BUILD-PUBLIC-API (наблюдения DO), см. запись шага S. Процессная запись: [S-DESIGN-REPORT-LANGUAGE](../../docs/specs/design/issue-20-step-s-pdca-process-defect.md).
Checkpoint: done; E и вся цель accepted на неизменном кандидате, ACT завершён; N=4 / r1 / n=1/3, досбор 0/1, (S,C,E)=(met,met,met), M=3/3, ΔM E=+1, суммарно +3 от M₀=0/3. Предыдущий checkpoint: C принят; ACT завершён. `N=3 / r1 / n=1/3`, досбор 1/1, `(S,C,E)=(met,met,not met)`, `M=2/3`, `ΔM=+1` за C. Кампания открыта; PLAN E закреплён, одобрение ожидается, E не открыт.
Pending approval ref / Approval record: `issue-20-native-linq-provider/E:N4:r1:IQP-01-IQP-05+E-01+E-02+E-delta@sha256:d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24` / `approved` — пользователь «да», время записи 2026-12-03T14:23:51Z, лимит не выбран; PLAN закреплён 2026-12-03T14:21:20Z, явное одобрение получено; C закрыт, E DO начат.
Stop verdict:

## Original task

Точный источник без пересказа: закреплённый PLAN `{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14.md","sha256":"39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14"}`, блок «Исходное задание, дословно», строки 9–18.

## Preparation record

preparation_state: ready
preparation_ref: `.pdca/issue-20-native-linq-provider/preparation.md@r1`

## Baseline record

Baseline: accepted

`(S,C,E)=(не выполнено, не выполнено, не выполнено)`, `M₀=0/3`. Снято `2026-12-03T12:41:42Z` на `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d` (`issue-20/native-linq-provider`), Linux, .NET SDK 11.0.100, Debug; 8 нативных runtime-проектов × `net10.0` и `net11.0`. EF-адаптер, тесты, примеры, benchmarks, внешние IQueryable и генератор как runtime-компонент вне знаменателя. Фактический захват: `.pdca/issue-20-native-linq-provider-step-1/rv1/attempts/n1-semantic/13-metadata.log:1–20` (команда, exit 0, 16 SHA-256); семантическая сверка и границы `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md`, идентичность входов `.pdca/issue-20-native-linq-provider-step-1/rv1/attempts/n1-semantic/14-identity.log`. CHECK: `{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67.md","sha256":"56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67"}`. Preparation ref: `.pdca/issue-20-native-linq-provider/preparation.md@r1`. Это база для сравнения, не приёмка продукта.

## Checkpoint

Disposition: done
Basis: S closed / N=2 / r1 / n=2/3; принято `(S,C,E)=(выполнено, не выполнено, не выполнено)`, `M=1/3`, `ΔM=+1` от сохранённой базы M₀=0/3. CHECK: `.pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md`; ретроспектива: `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc.md","sha256":"3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc"}`.
Resume: предъявить точный PLAN C и получить отдельное явное одобрение `issue-20-native-linq-provider/C:N3:r1:IQP-01-IQP-05+C-01+C-delta@sha256:6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd`, затем передать новому executor. Историческое условие выполнено; C открыт после записи одобрения.
PLAN (C, `Where → Select`; N=3, r1): `{"path":".pdca/issue-20-native-linq-provider-step-3/rv1/report-6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd.md","sha256":"6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd"}`. Evidence root: `.pdca/issue-20-native-linq-provider-step-3/rv1/`. Принятая основа S — HEAD `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d` вместе с принятыми незакоммиченными файлами `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/candidate.sha256`, не один HEAD. Критерии `IQP-01`–`IQP-05`, `C-01`, `ΔM ≥ 1` по закреплённому PLAN.
Approved PLAN (S, `Queryable.Select`; N=2, r1): `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5.md","sha256":"9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5"}`. Evidence root: `.pdca/issue-20-native-linq-provider-step-2/rv1/`. Критерии `IQP-01`–`IQP-05`, S и `ΔM ≥ 1` без потерь — точный контракт в PLAN. Оценка 1–2 рабочих дня, не лимит.

C, историческая точка перед E: C принят; ACT завершён. `N=3 / r1 / n=1/3`, досбор 1/1, `(S,C,E)=(met,met,not met)`, `M=2/3`, `ΔM=+1` за C. Кампания открыта; PLAN E закреплён, одобрение ожидается, E не открыт.

Approved PLAN (E, `N=4 / r1`; критерии `IQP-01`–`IQP-05`, `E-01`, `E-02`, `ΔM ≥ 1`): `{"path": ".pdca/issue-20-native-linq-provider-step-4/rv1/report-d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24.md", "sha256": "d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24"}`. Evidence root: `.pdca/issue-20-native-linq-provider-step-4/rv1/`.

Resume: предъявить точный PLAN E и получить отдельное явное одобрение `issue-20-native-linq-provider/E:N4:r1:IQP-01-IQP-05+E-01+E-02+E-delta@sha256:d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24`; затем передать свежему executor. Принятая основа — текущий worktree с незакоммиченными S+C по `.pdca/issue-20-native-linq-provider-step-3/rv1/attempts/n1/candidate.sha256`, не чистый HEAD. До одобрения E не открыт, DO не начат.

Terminal: done / E / ACT completed / N=4 / r1 / n=1/3; досбор 0/1; (S,C,E)=(met,met,met), M=3/3, ΔM E=+1, суммарно +3. Следующего шага нет.

## Step records

### Step BASE-01

#### Current state

- task: `issue-20-native-linq-provider` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `normal`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: только исходное измерение без изменения продукта или матрицы · status path: `.pdca/status/issue-20-native-linq-provider.md`
- goal: установить сопоставимый `(S, C, E)` и `M₀`
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: завершённый входной PLAN · context refs: `.pdca/issue-20-native-linq-provider/preparation.md@r1`, `.pdca/issue-20-native-linq-provider-step-1/rv1/`
- criteria: `BASE-01` — точный контракт в r1, строка 44; измерительный контракт в строках 24–40.

#### Original task

См. неизменяемый источник в § Original task кампании.

#### PLAN record

##### r1

`{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14.md","sha256":"39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14"}`

#### Approval record

Pending approval ref: `issue-20-native-linq-provider/BASE-01:N1:r1:BASE-01@sha256:39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14`

Одобрено пользователем: «да», прямой ответ на запрос по `issue-20-native-linq-provider/BASE-01:N1:r1:BASE-01@sha256:39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14`. Время записи: 2026-12-03T12:38:47Z; время ответа не передано. Отдельный лимит времени не выбран.

#### DO result

Измерение передано: `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md` — `(S,C,E)=(не выполнено, не выполнено, не выполнено)`, `M₀=0/3`. Запуски: закреплённые логи `.pdca/issue-20-native-linq-provider-step-1/rv1/attempts/n1-semantic/`; не независимая приёмка.

#### CHECK record

Точный независимый отчёт: `{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67.md","sha256":"56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67"}`

Checker: `ses_dc412f537ffesLCZcG988LH3aK`.

#### ACT record

Record: completed; outcome: accepted

Закрыт только BASE-01; основание — независимый CHECK `{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67.md","sha256":"56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67"}`. База `(S,C,E)=(не выполнено, не выполнено, не выполнено)`, `M₀=0/3` зафиксирована в § Baseline record; продукт и требования `IQP-01`–`IQP-05` не приняты, live-поведение и производительность этим шагом не установлены. Следующее допустимое действие — решение planner по § Checkpoint, не DO.

#### Lessons learned

Ретроспектива завершена, точный отчёт того же checker: `{"path":".pdca/issue-20-native-linq-provider-step-1/rv1/report-8fd2c8da5ffdaf6d39af48b840868df919862af20c9581eb122ea5a01174ba70.md","sha256":"8fd2c8da5ffdaf6d39af48b840868df919862af20c9581eb122ea5a01174ba70"}`.

#### Revision history

`none`

#### Defect history

`none`

#### Changed files

`.pdca/issue-20-native-linq-provider/preparation.md` — подготовка r1; `.pdca/issue-20-native-linq-provider-step-1/rv1/report-39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14.md` — точный PLAN; `.pdca/status/issue-20-native-linq-provider.md` — запись ожидания. Продукт не изменён.

#### Git state

status path: `.pdca/status/issue-20-native-linq-provider.md` — created this cycle · untracked (durable on disk, not committed). Git baseline: `issue-20/native-linq-provider` at `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d`. Подготовка и PLAN — локальные метаданные; ничего не индексировалось и не коммитилось.

#### Progress log

См. общий § Progress log: BASE-01, N=1.

### Step S

#### Current state

- task: `issue-20-native-linq-provider` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `normal`
- cycle: `N=2` · revision: `r=1` · attempt: `n=2`
- scope: одиночный `Queryable.Select` · status path: `.pdca/status/issue-20-native-linq-provider.md`
- goal: нативная проекция через `QueryCommand<TResult>`
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: PLAN границы шага · context refs: § Checkpoint, § Baseline record
- criteria: `IQP-01`–`IQP-05`, S, `ΔM ≥ 1` — § PLAN record

#### Original task

См. неизменяемый источник в § Original task кампании.

#### PLAN record

##### r1

`{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5.md","sha256":"9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5"}`; канонический входной PLAN с критериями — § Original task кампании.

#### Approval record

`issue-20-native-linq-provider/S:N2:r1:IQP-01-IQP-05+S-delta@sha256:9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5` / одобрено пользователем «да» на точный запрос; записано 2026-12-03T13:03:12Z; лимит времени не выбран.

#### DO result

Код среза S, SQLite-тесты и EN/RU docs подготовлены; сборка и live-подтверждение отсутствуют, вердикта нет. Candidate: `.pdca/issue-20-native-linq-provider-step-2/rv1/candidate.sha256`; наблюдение `.pdca/issue-20-native-linq-provider-step-2/rv1/candidate-observation.log`; дизайн `.pdca/issue-20-native-linq-provider-step-2/rv1/scoped-design.md`; запуски `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/run-index.md`. Режим backward-compatible; baseline тестов — `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d`, разрешения менять существующие тесты и контракты нет.

Однократный сбор завершён: `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/regather/result.md`. Кандидат неизменён. Core exit 1: CS0419 и RS0016 на обеих TFM; тестовые проекты exit 1: NETSDK1004. Выполнено 0 тестов; нет discovery и native IDs.

Попытка 2: `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/result.md`; новый кандидат `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/candidate.sha256`; кандидат готов к независимому CHECK, доказательства исполнения ожидают ресурса.

#### CHECK record

Точный исходный вердикт (`not accepted`), матрица и маршрут CHECK → DO: `{"path": ".pdca/issue-20-native-linq-provider-step-2/rv1/report-b1b8304b2c50a7b6e6b0b7444e77155753761cb2a36a0de7b342705f105d9c67.md", "sha256": "b1b8304b2c50a7b6e6b0b7444e77155753761cb2a36a0de7b342705f105d9c67"}`. CHECK остаётся открытым; один ограниченный сбор завершён, продукт не менялся. Наблюдение передано на повторный CHECK; независимое наблюдение EN/RU: `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-d8829c0500ce0598181dd46e5b4783d255c39d560e9a033938046bf1fbee819a.md","sha256":"d8829c0500ce0598181dd46e5b4783d255c39d560e9a033938046bf1fbee819a"}`.

Повторный CHECK (n=1): `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b.md","sha256":"4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b"}`; `not accepted`, CHECK → DO для исправления CS0419 и RS0016.

CHECK n2 (`not accepted`, открыт по Recovery): `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-5a83d16eb7dce73d97166c7b51b2c711eee554fca3ef3731ce38107bf20d33b0.md","sha256":"5a83d16eb7dce73d97166c7b51b2c711eee554fca3ef3731ce38107bf20d33b0"}`. S-BUILD-CREF и S-BUILD-PUBLIC-API признаны исправленными на n2. Сбор r1 использован 1/1; unit/SQLite runtime и native IDs не подтверждены.

Recovery: только ранее заблокированные unit/SQLite проверки выполнены; первичная сводка `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/recovery/result.md`. Результаты оценены тем же CHECK; см. итоговый закреплённый отчёт ниже.

Итоговый CHECK n2: `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md","sha256":"3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87"}`. `accepted` только для S; `M₀=0/3 → M=1/3`, `ΔM=+1`. C и E остаются.

#### ACT record

Record: completed; outcome: accepted. Принят только S на замороженном n2; `M₀=0/3 → M=1/3`, `ΔM=+1`, без потерь. Live — SQLite/net11.0, net10.0 — сборка. C/E и итоговый CHECK кампании остаются. Следующий шаг не открыт, см. § Checkpoint. CHECK: `.pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md`.

#### Lessons learned

Ретроспектива завершена; точный исходный отчёт: `{"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc.md","sha256":"3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc"}`.

#### Revision history

none

#### Defect history

S-DESIGN-REPORT-LANGUAGE | r1/n1 | 1 исправление доказательства, 0 продуктовых | `.pdca/issue-20-native-linq-provider-step-2/rv1/scoped-design-corrected.md` | первое наблюдение, эскалации нет.

S-BUILD-CREF | r1/n1–2 | 1 | `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/regather/core.log` | исправлено в n2, обе TFM без повторения (`.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/core-build.log`); эскалации нет.

S-BUILD-PUBLIC-API | r1/n1–2 | 1 | `.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/regather/core.log` | исправлено в n2, обе TFM без повторения (`.pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/core-build.log`); эскалации нет.

#### Changed files

- `src/nextorm.core/PublicAPI.Unshipped.txt` — добавлены только декларации S.
- `src/nextorm.core/Query/Linq/NextormQueryProvider.cs`
- `src/nextorm.core/Query/Linq/NextormQueryableExtensions.cs`
- `tests/nextorm.integration.tests/Core/NativeQueryable/NativeQueryableSelectTests.cs`
- `docs/guide/02-projections.md`
- `docs/ru/guide/02-projections.md`

- `docs/specs/design/issue-20-step-s-pdca-process-defect.md` — внутренняя запись о процессе, отдельно от принятого кандидата; не индексировалась.

#### Git state

status path: `.pdca/status/issue-20-native-linq-provider.md` — modified this cycle · untracked (durable on disk, not committed). Baseline: `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d`.

#### Progress log

См. общий § Progress log для N=2 / Step S.

### Step C

#### Current state

- task: `issue-20-native-linq-provider` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `normal`
- cycle: `N=3` · revision: `r=1` · attempt: `n=1`
- scope: один неиндексный `Where → Select`; E вне шага · status path: `.pdca/status/issue-20-native-linq-provider.md`
- goal: отложенная композиция в штатный `QueryCommand<TResult>`
- phase: `ACT` · record: `completed` · outcome: `accepted` (только C)
- source: § Original task · context refs: § Checkpoint, `.pdca/issue-20-native-linq-provider-step-3/rv1/`
- criteria: `IQP-01`–`IQP-05`, `C-01`, `ΔM ≥ 1` — точный текст в закреплённых PLAN.

#### Original task

См. § Original task кампании.

#### PLAN record

##### r1

`{"path":".pdca/issue-20-native-linq-provider-step-3/rv1/report-6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd.md","sha256":"6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd"}`

#### Approval record

Пользователь: «да» в прямом ответе на `issue-20-native-linq-provider/C:N3:r1:IQP-01-IQP-05+C-01+C-delta@sha256:6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd`; время исходного сообщения не передано, запись 2026-12-03T13:52:59Z; лимит времени не выбран.

#### DO result

Полный исходный отчёт DO: `{"path": ".pdca/issue-20-native-linq-provider-step-3/rv1/report-b0dab3a3c9e3e175048640c80608943a4d9655c12c1bbfc7ef9f23794a433cc6.md", "sha256": "b0dab3a3c9e3e175048640c80608943a4d9655c12c1bbfc7ef9f23794a433cc6"}`. Кандидат: `.pdca/issue-20-native-linq-provider-step-3/rv1/attempts/n1/candidate.sha256`; сохранение S: `.pdca/issue-20-native-linq-provider-step-3/rv1/attempts/n1/s-preservation.log`. Режим backward-compatible, без санкции на изменение существующих ожиданий.

Досбор 1/1 завершён без новой попытки. Точное независимое наблюдение scout: `{"path": ".pdca/issue-20-native-linq-provider-step-3/rv1/report-aa0b6dbdc8678ac905bbeb45b2f368b431ce1d43fd94efa070a369bcc8d3052b.md", "sha256": "aa0b6dbdc8678ac905bbeb45b2f368b431ce1d43fd94efa070a369bcc8d3052b"}`. Полный отчёт досбора DO: `{"path": ".pdca/issue-20-native-linq-provider-step-3/rv1/report-ac8fbf8656adeb388fe4e665796c5238d1aa43ca75f34f8cce470ad997d038f1.md", "sha256": "ac8fbf8656adeb388fe4e665796c5238d1aa43ca75f34f8cce470ad997d038f1"}`. Probe exit 0, один вызов, 0 наблюдаемых команд; кандидат не изменён.

#### CHECK record

Первый независимый CHECK: `{"path":".pdca/issue-20-native-linq-provider-step-3/rv1/report-a0d39ff9231f7751ea5f981a5cea609db3e9bf1fc5327dc8de6537d10ed32431.md","sha256":"a0d39ff9231f7751ea5f981a5cea609db3e9bf1fc5327dc8de6537d10ed32431"}` (`ses_dc3ca1ebdffeWf3sCFgJQhiEF3`). Исходный пакет: `.pdca/issue-20-native-linq-provider-step-3/rv1/check-14d670a66b294b49a03089bdd73d4d5928ea7313c7429abd98ed17b9deaf9c4d.md`.

Маршрут CHECK → DO: один ограниченный досбор доказательств без изменения кандидата и без новой попытки. Принятое M=1/3; дефекты продукта не установлены. Досбор завершён; повторный CHECK подготовлен для того же проверяющего, новый вердикт не получен.

Повторный независимый CHECK (`ses_dc3ca1ebdffeWf3sCFgJQhiEF3`): `{"path": ".pdca/issue-20-native-linq-provider-step-3/rv1/report-e4f79d006bffb91981a7060243b28887d7d71442385e22473c263a16528ab290.md", "sha256": "e4f79d006bffb91981a7060243b28887d7d71442385e22473c263a16528ab290"}`. Пакет: `.pdca/issue-20-native-linq-provider-step-3/rv1/check-20e15e4e6167e4714d28a945ac087a8d90db1ae56c924f6f63f010007f890d46.md`.

#### ACT record

Record: completed; outcome: accepted (только C, по независимому CHECK). `(S,C,E)=(met,met,not met)`, `M=2/3`, `ΔM=+1`, досбор 1/1. Ретроспектива закреплена в § Lessons learned. E не выбран и не одобрен; итоговый CHECK кампании не проводился.

#### Lessons learned

Ретроспектива завершена. Полный исходный отчёт `pdca-check` (`ses_dc3ca1ebdffeWf3sCFgJQhiEF3`): `{"path": ".pdca/issue-20-native-linq-provider-step-3/rv1/report-943689325d2d2a4e844352f9701a2ce2b9f824afa09b22eb40d5a3e321df2b6c.md", "sha256": "943689325d2d2a4e844352f9701a2ce2b9f824afa09b22eb40d5a3e321df2b6c"}`.

#### Revision history

none

#### Defect history

Новых нет; исходные записи см. в шаге S.

#### Changed files

- `src/nextorm.core/Query/Linq/NextormQueryProvider.cs`
- `src/nextorm.core/Query/Linq/NextormQueryableExtensions.cs`
- `tests/nextorm.integration.tests/Core/NativeQueryable/NativeQueryableCompositionTests.cs`
- `docs/guide/02-projections.md`
- `docs/ru/guide/02-projections.md`

#### Git state

status path: `.pdca/status/issue-20-native-linq-provider.md` — modified this cycle · untracked (durable on disk, not committed). База: HEAD и принятые незакоммиченные файлы S по манифесту в § Checkpoint. Две страницы tracked; файл провайдера, XML extension и новый тест untracked; ничего не проиндексировано. Кандидат и точный git ledger: `.pdca/issue-20-native-linq-provider-step-3/rv1/attempts/n1/final-identity.log`.

#### Progress log

См. общий § Progress log, N=3, Step C.

### Step E

#### Current state

- task: `issue-20-native-linq-provider` · form: `incremental` · specialized skill: `pdca-dotnet` (+ `nextorm-pdca`)
- mode: `normal`
- cycle: `N=4` · revision: `r=1` · attempt: `n=1`
- scope: только Count без предиката на собственном корне · status path: `.pdca/status/issue-20-native-linq-provider.md`
- goal: штатное скалярное выполнение Count с сохранением S+C
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: отдельное одобрение E · context refs: `.pdca/issue-20-native-linq-provider-step-4/rv1/`
- criteria: `IQP-01`–`IQP-05`, `E-01`, `E-02`, `ΔM ≥ 1`; тексты в закреплённых PLAN.

#### Original task

См. § Original task кампании.

#### PLAN record

##### r1

{"path":".pdca/issue-20-native-linq-provider-step-4/rv1/report-d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24.md","sha256":"d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24"}

#### Approval record

`issue-20-native-linq-provider/E:N4:r1:IQP-01-IQP-05+E-01+E-02+E-delta@sha256:d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24` — пользователь «да»; записано 2026-12-03T14:23:51Z; точное одобрение PLAN E, лимит времени не выбран.

#### DO result

Точный отчёт: `{"path": ".pdca/issue-20-native-linq-provider-step-4/rv1/report-f722361100e430baa28f9529bb45ac8947a378b81a5f97eb3d1d08626e482f3a.md", "sha256": "f722361100e430baa28f9529bb45ac8947a378b81a5f97eb3d1d08626e482f3a"}`. База — принятый C `attempts/n1/candidate.sha256`, 7/7 совпадений до E; HEAD `dbc9417b9286625ddaffc15e0ae898f4d7f20d2d` плюс принятые незакоммиченные S+C. Режим backward-compatible; разрешений менять существующие тесты или API нет.


#### CHECK record

E — `accepted`; вся цель — `accepted` на том же кандидате. Точный отчёт: `{"path": ".pdca/issue-20-native-linq-provider-step-4/rv1/report-3f86707edca54598090828b284b33a4d53a5ac995485d59e0ab8efbc73b728d4.md", "sha256": "3f86707edca54598090828b284b33a4d53a5ac995485d59e0ab8efbc73b728d4"}`. Досбор 0/1.


#### ACT record

Record: completed; outcome: accepted (совмещённый CHECK); E и кампания `done`. `(S,C,E)=(met,met,met)`, `M=3/3`, `ΔM=+1` от принятых S+C; N=4 / r1 / n=1/3, досбор 0/1. Суммарный прирост +3 от M₀=0/3. Кандидат не изменён: 8/8 совпадений с `.pdca/issue-20-native-linq-provider-step-4/rv1/attempts/n1/candidate.sha256`. Приёмка live: SQLite/Debug/net11.0, одиночный Select, Where → Select, Count без предиката на собственном корне и проверенные отказы. net10.0 — сборка и упаковка, не отдельный live. Другие диалекты, формы LINQ и производительность не подтверждены. Остатка обязательной работы нет.

#### Lessons learned

Ретроспектива E завершена; исходный отчёт и уроки: `{"path": ".pdca/issue-20-native-linq-provider-step-4/rv1/report-dabd199781cb860eac269f4551a525cb75fce949e577fb8b67ac5fe82b0105b3.md", "sha256": "dabd199781cb860eac269f4551a525cb75fce949e577fb8b67ac5fe82b0105b3"}`.

#### Revision history

none

#### Defect history

Новых нет; предыдущие сохранены в кампании.

#### Changed files

- `src/nextorm.core/Query/Linq/NextormQueryProvider.cs` — нативный терминальный Count.
- `src/nextorm.core/Query/Linq/NextormQueryableExtensions.cs` — синхронизация XML-описания.
- `tests/nextorm.integration.tests/Core/NativeQueryable/NativeQueryableCountTests.cs` — добавлены SQLite-проверки.
- `docs/guide/02-projections.md`, `docs/ru/guide/02-projections.md` — пример и границы Count.


#### Git state

`.pdca/status/issue-20-native-linq-provider.md` — изменён в цикле, untracked; новый тест и два файла провайдера untracked (последние два содержат S+C основу); оба гайда tracked/modified. Итог кампании в границах кандидата: 3 tracked modified (оба гайда и PublicAPI.Unshipped.txt), 5 untracked файлов кандидата (два LINQ-исходника и три тестовых файла); статус untracked отдельно. Ничего не индексировалось, не коммитилось, не отправлялось и не сливалось.


#### Progress log

См. общий журнал N=4 / E.

## Campaign outcome

Вся цель `accepted` независимым CHECK на кандидате E; `done`, ACT завершён. `(S,C,E)=(met,met,met)`, M=3/3; ΔM E=+1, суммарно +3. Источник и границы — Step E → CHECK record и ACT record.

## Lessons learned

Ретроспектива всей кампании завершена; исходный отчёт с уроками: `{"path": ".pdca/issue-20-native-linq-provider-step-4/rv1/report-dabd199781cb860eac269f4551a525cb75fce949e577fb8b67ac5fe82b0105b3.md", "sha256": "dabd199781cb860eac269f4551a525cb75fce949e577fb8b67ac5fe82b0105b3"}`.

## Progress log

2026-12-03T12:27:33Z | PLAN | revision r1 | attempt 0 | issue-20-native-linq-provider / BASE-01 / N=1: PLAN готов; ожидается одобрение | `.pdca/issue-20-native-linq-provider-step-1/rv1/report-39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14.md`
2026-12-03T12:38:47Z | PLAN | revision r1 | attempt 0 | BASE-01 / N=1: одобрено пользователем «да» | `issue-20-native-linq-provider/BASE-01:N1:r1:BASE-01@sha256:39bb2fbc85bf8b1ff6cd17c74a4547e4ace757854cb84ab9f5f86de36fe15c14`
2026-12-03T12:38:47Z | DO | revision r1 | attempt 1 | BASE-01 / N=1: DO started | `.pdca/issue-20-native-linq-provider-step-1/rv1/`
2026-12-03T12:41:42Z | DO | revision r1 | attempt 1 | BASE-01 / N=1: измерение завершено, ожидается CHECK | `.pdca/issue-20-native-linq-provider-step-1/rv1/baseline-do.md`
2026-12-03T12:43:48Z | CHECK | revision r1 | attempt 1 | BASE-01 / N=1: записан независимый CHECK accepted только для измерения | `.pdca/issue-20-native-linq-provider-step-1/rv1/report-56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67.md`
2026-12-03T12:43:48Z | ACT | revision r1 | attempt 1 | BASE-01 / N=1: переход CHECK → ACT; ожидается ретроспектива | `.pdca/issue-20-native-linq-provider-step-1/rv1/report-56a70f61fde8b72b3d39ab0dc8b7b12c97d9aeb6226ec3b5dff20b62a163bc67.md`
2026-12-03T12:45:33Z | ACT | revision r1 | attempt 1 | BASE-01 / N=1: ретроспектива закреплена, ACT closed / accepted; кампания открыта | `.pdca/issue-20-native-linq-provider-step-1/rv1/report-8fd2c8da5ffdaf6d39af48b840868df919862af20c9581eb122ea5a01174ba70.md`
2026-12-03T12:48:43Z | ACT | revision r1 | attempt 1 | BASE-01 / N=1 boundary: PLAN S готов, ожидается отдельное одобрение; шаг не открыт | `.pdca/issue-20-native-linq-provider-step-2/rv1/report-9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5.md`
2026-12-03T13:03:12Z | PLAN | revision r1 | attempt not started | issue-20-native-linq-provider / Step S / N=2: approval recorded | issue-20-native-linq-provider/S:N2:r1:IQP-01-IQP-05+S-delta@sha256:9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5
2026-12-03T13:03:12Z | DO | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: DO started | .pdca/issue-20-native-linq-provider-step-2/rv1/report-9bca707931297a42d6f4d5e88cf49d6b888439abc03b35bc7ab8d67443288ba5.md
2026-12-03T13:05:30Z | DO | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: кандидат подготовлен, proof gaps записаны | .pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/run-index.md
2026-12-03T13:09:05Z | CHECK | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: not accepted, CHECK → DO для одного сбора | {"path": ".pdca/issue-20-native-linq-provider-step-2/rv1/report-b1b8304b2c50a7b6e6b0b7444e77155753761cb2a36a0de7b342705f105d9c67.md", "sha256": "b1b8304b2c50a7b6e6b0b7444e77155753761cb2a36a0de7b342705f105d9c67"}
2026-12-03T13:09:05Z | DO | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: исправлен только отчёт; начат сбор, без новой попытки | .pdca/issue-20-native-linq-provider-step-2/rv1/scoped-design-corrected.md
2026-12-03T13:09:35Z | DO | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: однократный сбор завершён, core exit 1; тестов 0 | .pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n1/regather/result.md
2026-12-03T13:12:55Z | DO | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: независимое наблюдение получено, передача на повторный CHECK; сбор 1/1 | .pdca/issue-20-native-linq-provider-step-2/rv1/report-d8829c0500ce0598181dd46e5b4783d255c39d560e9a033938046bf1fbee819a.md
2026-12-03T13:15:52Z | CHECK | revision r1 | attempt 1 | issue-20-native-linq-provider / Step S / N=2: not accepted, substantive CHECK → DO | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b.md","sha256":"4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b"}
2026-12-03T13:15:52Z | DO | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: начато исправление S-BUILD-CREF и S-BUILD-PUBLIC-API | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b.md","sha256":"4ca19ca536cc91a89aa7afd93884bef2239da62115d0d174e5e5f8c6984e563b"}
2026-12-03T13:23:05Z | DO | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: кандидат с исправлениями подготовлен; core exit 0, тесты не стартовали | .pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/result.md
2026-12-03T13:25:05Z | CHECK | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: not accepted, CHECK открыт по Recovery; сбор 1/1 | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-5a83d16eb7dce73d97166c7b51b2c711eee554fca3ef3731ce38107bf20d33b0.md","sha256":"5a83d16eb7dce73d97166c7b51b2c711eee554fca3ef3731ce38107bf20d33b0"}
2026-12-03T13:32:25Z | CHECK | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: Recovery разрешён «щас проверь», возобновлена только заблокированная проверка | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-720f7890c8452f80135afae79c7fbbc0ef25f3ef9d17e38ad84759d94dff811e.md","sha256":"720f7890c8452f80135afae79c7fbbc0ef25f3ef9d17e38ad84759d94dff811e"}
2026-12-03T13:36:52Z | CHECK | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: проверка по Recovery выполнена, передача тому же CHECK | .pdca/issue-20-native-linq-provider-step-2/rv1/attempts/n2/recovery/result.md
2026-12-03T13:39:41Z | CHECK | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: accepted, M=1/3, ΔM=+1; CHECK → ACT, ретроспектива ожидается | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87.md","sha256":"3fc9daaa9667f0354f405cdc8034829afee22df344834a0f87f8b83cfeb9fb87"}
2026-12-03T13:41:56Z | ACT | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: ACT closed, accepted, M=1/3 ΔM=+1, остаток C/E; следующий шаг не открыт | {"path":".pdca/issue-20-native-linq-provider-step-2/rv1/report-3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc.md","sha256":"3f105cf90600ae49e98dbf8480245a8d7167fa7a46a56b8aa8aabf77ad2677bc"}
2026-12-03T13:49:32Z | PLAN | revision r1 | attempt 2 | issue-20-native-linq-provider / Step S / N=2: boundary PLAN для будущего C/N=3 закреплён; ожидание одобрения, DO не открыт | {"path":".pdca/issue-20-native-linq-provider-step-3/rv1/report-6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd.md","sha256":"6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd"}
2026-12-03T13:52:59Z | DO | N=3 | Step C | r1 | n1 | DO started; approval recorded | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-6d90b58b62f8467f7d1253012f6614bfad42ad4873a04a65a03af1719db1dfbd.md`
2026-12-03T14:01:12Z | CHECK | N=3 | Step C | r1 | n1 | DO candidate frozen; independent CHECK pending | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-b0dab3a3c9e3e175048640c80608943a4d9655c12c1bbfc7ef9f23794a433cc6.md`
2026-12-03T14:04:16Z | CHECK | N=3 | Step C | r1 | n1 | not accepted: пробел доказательств; дефект продукта не установлен | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-a0d39ff9231f7751ea5f981a5cea609db3e9bf1fc5327dc8de6537d10ed32431.md`
2026-12-03T14:04:16Z | DO | N=3 | Step C | r1 | n1 | CHECK → DO: досбор 1/1, кандидат неизменен, M=1/3 | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-a0d39ff9231f7751ea5f981a5cea609db3e9bf1fc5327dc8de6537d10ed32431.md`
2026-12-03T14:10:44Z | DO | N=3 | Step C | r1 | n1 | досбор 1/1 завершён, probe exit 0 / 1 вызов / 0 SQL-команд | `.pdca/issue-20-native-linq-provider-step-3/rv1/attempts/n1/gather-1/probe.log`
2026-12-03T14:10:44Z | CHECK | N=3 | Step C | r1 | n1 | повторный CHECK ожидается, кандидат неизменен, принятое M=1/3 | `ses_dc3ca1ebdffeWf3sCFgJQhiEF3`
2026-12-03T14:13:06Z | CHECK | N=3 | Step C | r1 | n1 | accepted: C, M=2/3, ΔM=+1, досбор 1/1 | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-e4f79d006bffb91981a7060243b28887d7d71442385e22473c263a16528ab290.md`
2026-12-03T14:13:06Z | ACT | N=3 | Step C | r1 | n1 | ACT открыт; ретроспектива ожидается | `ses_dc3ca1ebdffeWf3sCFgJQhiEF3`
2026-12-03T14:14:46Z | ACT | N=3 | Step C | r1 | n1 | ACT closed, accepted C; M=2/3, ΔM=+1; E не выбран и не одобрен | `.pdca/issue-20-native-linq-provider-step-3/rv1/report-943689325d2d2a4e844352f9701a2ce2b9f824afa09b22eb40d5a3e321df2b6c.md`
2026-12-03T14:21:20Z | PLAN | N=4 | Step E | r1 | n— | PLAN закреплён; ожидается отдельное одобрение; C остаётся закрытым на N=3/r1/n=1/3 | `.pdca/issue-20-native-linq-provider-step-4/rv1/report-d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24.md`
2026-12-03T14:23:51Z | PLAN | revision 1 | attempt 1 | E/N4: одобрено «да», без лимита | issue-20-native-linq-provider/E:N4:r1:IQP-01-IQP-05+E-01+E-02+E-delta@sha256:d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24
2026-12-03T14:23:51Z | DO | revision 1 | attempt 1 | E/N4: DO started, C ACT закрыт | .pdca/issue-20-native-linq-provider-step-4/rv1/report-d5b48962cb78bc1818f81f4f3705d245f15b60de0c9a4c0795848ff93c7e5a24.md
2026-12-03T14:30:48Z | DO | revision 1 | attempt 1 | E/N4: кандидат передан на независимый совмещённый CHECK | .pdca/issue-20-native-linq-provider-step-4/rv1/report-f722361100e430baa28f9529bb45ac8947a378b81a5f97eb3d1d08626e482f3a.md
2026-12-03T14:33:47Z | CHECK | revision 1 | attempt 1 | E/N4: E и вся цель accepted; досбор 0/1; M=3/3, ΔM=+1 | .pdca/issue-20-native-linq-provider-step-4/rv1/report-3f86707edca54598090828b284b33a4d53a5ac995485d59e0ab8efbc73b728d4.md
2026-12-03T14:33:47Z | ACT | revision 1 | attempt 1 | E/N4: ACT открыт; ожидается ретроспектива E и кампании | .pdca/issue-20-native-linq-provider-step-4/rv1/report-3f86707edca54598090828b284b33a4d53a5ac995485d59e0ab8efbc73b728d4.md
2026-12-03T14:35:48Z | ACT | revision 1 | attempt 1 | E/N4: ACT closed, E и кампания done; досбор 0/1, M=3/3, ΔM E=+1, суммарно +3 | .pdca/issue-20-native-linq-provider-step-4/rv1/report-dabd199781cb860eac269f4551a525cb75fce949e577fb8b67ac5fe82b0105b3.md
