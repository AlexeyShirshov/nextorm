# Cycle status: sf-run_00mxatk0t9_ccf9a5a149c2 / cycle 1

## Current state

- task: `sf-run_00mxatk0t9_ccf9a5a149c2` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: срез I-03.a–b — 12 строк (PostgreSQL, SQL Server, SQLite, MySQL, MariaDB, ClickHouse) для I-03.a и I-03.b на кандидате `41feda38462087ec35020184c3c845f0edf8b0cd`; исходная ведомость — `.pdca/sf-run_00mxaskghk_ce29b4c4be6d/rv1/matrix.md`, рабочая — `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/matrix-updated.md` · status path: `.pdca/status/sf-run_00mxatk0t9_ccf9a5a149c2-1.md`
- goal: опубликованная в ACT ведомость 12 статусов с первичными ссылками и отметкой «перенос» или «новый прогон», независимо подтверждённая CHECK по каждому провайдеру — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: задание SOFT-FACTORY (автономный режим) · context refs: кандидат `41feda38462087ec35020184c3c845f0edf8b0cd`; матрица аудита `.pdca/sf-run_00mxaskghk_ce29b4c4be6d/rv1/matrix.md`; прежний цикл `.pdca/sf-run_00mxaff1qc_b8515b08e290-1.md`
- criteria: `U-SCOPE`, `U-TRANSFER`, `U-INITIAL`, `U-I03A`, `U-I03B`, `U-CHECK`, `U-ACT`, `P-ALL` — exact text in §PLAN record `r1` (source: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-728f5ad5d8b244ee0f3a6e142b7fc543394640e1b7de5c69ebf3a460a6dc0849.md`)

## Original task

Запусти новый автономный цикл I-03.a–b для NextORM #423 в /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Точный кандидат — 41feda38462087ec35020184c3c845f0edf8b0cd. Область — 12 строк I-03.a–b для PostgreSQL, SQL Server, SQLite, MySQL, MariaDB и ClickHouse из .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md. Используй сохранённую матрицу аудита .pdca/sf-run_00mxaskghk_ce29b4c4be6d/rv1/matrix.md как рабочую ведомость; команды из remainder.md не выполняй, это заглушки.

Сначала проверь перенос исторических доказательств I-03: шаг с ручной правкой неоднозначного переименования в .pdca/sf-run_00mx4srknc_2774d23448ca (строки 1156–1160, 1233–1237 статуса) и его первичные журналы. Свяжи существенные входы — модель, маппинг, сгенерированный SQL, ручную правку, целевой снимок и применённую историю — с кандидатом. Для каждой строки зачти перенос только при эквивалентности этих входов.

Для оставшихся пробелов разрешаю один сквозной прогон на провайдер:
1. v1 Initial: таблица i03_items(id int NOT NULL PK, marker text NULL, obsolete text NULL) и отдельная таблица i03_extra(id int NOT NULL PK). Примени v1 штатным goose, вставь строки с маркером в marker.
2. I-03.a: модель удаляет obsolete и таблицу i03_extra. Генерация должна выдать отдельное явное предупреждение о потере данных для каждого удаления. Зафиксируй предупреждения, примени SQL, подтверди удаление и сохранность marker.
3. I-03.b: модель переименовывает marker в label. Сгенерированный SQL заменяет drop/add на ручное RENAME COLUMN штатным синтаксисом диалекта; целевой снимок остаётся тем же. Примени SQL и подтверди сохранность значений под label. Повторная генерация с тем же маппингом даёт 0 SQL и 0 снимков.
Сгенерированный SQL вручную правится только в сценарии rename; для I-03.a SQL не редактируй.

Независимый CHECK по каждому провайдеру подтверждает: отдельные предупреждения для каждого удаления, сохранение данных при rename, тот же целевой снимок и 0/0 после rename. В ACT опубликуй 12 статусов с первичными ссылками и укажи перенос или новый прогон.

Разрешаю изолированные проекты, сборки, истории и файл SQLite под /tmp/opencode, штатный goose и по одному временному контейнеру WSLC на серверный провайдер при необходимости, последовательно, с удалением после сохранения логов. Используй Windows-клиент "/mnt/c/Program Files/WSL/wslc.exe". До первого restore/build проверь изоляцию выходов всех зависимостей; перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. Без правок продукта и существующих тестов, доступа к рабочим БД, staging, коммита, push и merge. #423 не закрывать.

## PLAN record

### r1

Полный PLAN планировщика `pdca-planner` (source: session `ses_aut_softfactory_run_00mxatk0t9_ccf9a5a149c2`, message `msg_247bc79fb0016LjTGsTQp1htms`), закреплён и читается целиком: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-728f5ad5d8b244ee0f3a6e142b7fc543394640e1b7de5c69ebf3a460a6dc0849.md` (sha256: `728f5ad5d8b244ee0f3a6e142b7fc543394640e1b7de5c69ebf3a460a6dc0849`). Form: `cycle`; specialized skill: `pdca-dotnet`; состояние возврата: `ready`.

## Approval record

`not applicable: autonomous mode`

## DO result

Полный DO-отчёт: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/do-result.md` (sha256 `33849e23f5a661f7c2d50464defb51efe1794fb66076ff764b44d9f8e2cbe98f`). Source DO: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-eadc92c458d88208cfc75e9fcf31d65536ce681c4598fa61937206b9233fa8b4.md` (sha256 `eadc92c458d88208cfc75e9fcf31d65536ce681c4598fa61937206b9233fa8b4`), source `ses_aut_softfactory_run_00mxatk0t9_ccf9a5a149c2_executor/msg_247d0f7b7001FiTxPIAeiWjHGx`. Кандидат заморожен: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/candidate.sha256` (sha256 `a997ef2f12d3f7ac2736e7ab7df213ca23264fd466de24e23ad20789dedfae0b`).

- Перенос исторических I-03: проверен, не зачтён ни для одной из 12 строк (генераторы и модели исторических прогонов отличаются от кандидата; первичные SQL/snapshot отсутствуют) — `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/transfer/transfer-audit.md`.
- Новый сквозной прогон: SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse — 6/6 exit 0; v1 применён штатным goose; I-03.a — по 2 отдельных warning, SQL применён без правки, удаления подтверждены, marker сохранён; I-03.b — 1 warning, ручной RENAME, target snapshot тот же, значения под label сохранены, повторная генерация 0 SQL/0 снимков; полные журналы — `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/<Provider>/run.log`.
- Ведомость 12 строк — `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/matrix-updated.md`; статусы до CHECK — `unverified`. Временные WSLC-контейнеры удалены. DO вердикта не выносит.

## CHECK record

`not accepted` (CHECK → DO, один ограниченный дособор `P-ALL`). Полный оригинал: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md` (sha256 `9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca`), source `ses_aut_softfactory_run_00mxatk0t9_ccf9a5a149c2_check/msg_247d17e6b001llSYtZZyvzh51A`.

- 12/12 поведенческих строк I-03.a/I-03.b — `met`; `U-SCOPE`, `U-TRANSFER`, `U-INITIAL`, `U-I03A`, `U-I03B`, `U-CHECK` — `met`; `U-ACT` — `unverified` (ACT ещё не начался; не дефект DO); `P-ALL` — `unverified`.
- Блокирующее замечание `P-ALL`: предварительная проверка изоляции выходов всех зависимостей до первого restore/build не установлена; `n1/build/isolation.log:3–12` не содержит `nextorm.core.sourcegenerator` и не соответствует исправленной раскладке. Нужен bounded re-gather существующей записи команды/результата; сборку, контейнеры и миграции не повторять.
- Сопутствующее `build-log-preservation` — `confirmed`: журнал первой сборки перезаписан; 6 прогонов не опровергает; продуктовых дефектов нет.
- Handoff dispatch: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/check-a0bb7eee4ed0de91734ed5f60d3e1d9048bbd0a12b905b18dc2593b99775c5b8.md` (sha256 `a0bb7eee4ed0de91734ed5f60d3e1d9048bbd0a12b905b18dc2593b99775c5b8`).

### Re-gather `P-ALL` (`attempts/n1/regather/`)

Запрос CHECK выполнен без повторной сборки, контейнеров и миграций; кандидат и счётчики не изменены. Полный отчёт: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md`; точные записи сессий: `regather/session-writes.tsv`, `regather/opencode-sessions.json`, `regather/opencode-executor-messages.json`, `regather/opencode-driver-messages.json`.

- Существующая предсборочная запись: whole-tree archive `regather/candidate.tar` (19:50:37, sha256 `2ca870f17f7cba5a0c04ca552ff371c08c2a5c2eb074ba6a7df448356f907a4a`, 764 entries, 14 `nextorm.core.sourcegenerator`) и `n1/build/isolation.log` (19:50:59, sha256 `1f152737…`, 7 direct refs, без `sourcegenerator`).
- Первая сборка (19:50:59) exit 1 из-за неверных refs; вторая (19:51:14) exit 0/0, все 9 проектов под `/tmp`, включая `nextorm.core.sourcegenerator`; первая запись `build.log` перезаписана, её вывод восстановлен из session message (`regather/first-build-output.recovered.log`).
- Явная предсборочная запись не перечисляет выход генератора; whole-tree archive покрывает его исходник; вывод виден только в первой успешной сборке. `P-ALL` оценивает CHECK; при недостаточности пробел остаётся.
- Packet: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/check-43baaf7b4209403906d9f1b27ad1c12730bf6c2f980898434502695103b9c077.md` (sha256 `43baaf7b4209403906d9f1b27ad1c12730bf6c2f980898434502695103b9c077`).

### Recheck after re-gather (`P-ALL`)

`accepted` (CHECK → ACT). Полный оригинал: `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83.md` (sha256 `2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83`), source `ses_aut_softfactory_run_00mxatk0t9_ccf9a5a149c2_check/msg_247d7d69000162roLEuRNZE5dM`.

- 12/12 поведенческих строк I-03.a/I-03.b — `met`; `U-SCOPE`, `U-TRANSFER`, `U-INITIAL`, `U-I03A`, `U-I03B`, `U-CHECK` — `met`; `U-ACT` — `unverified` только до публикации в ACT (публикуется этим ACT); `P-ALL` — `met` (изоляция 9/9; whole-tree archive до первой сборки).
- Прежнее блокирующее замечание `P-ALL` — `refuted`; процессная находка `build-log-preservation` — `confirmed`; продуктового дефекта нет; счётчики `N=1`, `r=1`, `n=1/3` не менялись.

## ACT record

`completed; outcome: accepted`

Outcome: accepted (ACT остаётся open до записи обязательной ретроспективы); цикл `N=1`, `r=1`, `n=1/3`. Принят весь срез I-03.a–b для кандидата `41feda38462087ec35020184c3c845f0edf8b0cd`.

**Опубликованная ведомость 12 статусов:** `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/act-ledger.md` (sha256 `83d2320ae5ba17c450af8b4b9f998d3a3258736e15c8c870c92a780941413856`): 12/12 `met`, все — «новый прогон»; перенос исторических доказательств не зачтён. Критерии: `U-SCOPE`, `U-TRANSFER`, `U-INITIAL`, `U-I03A`, `U-I03B`, `U-CHECK`, `P-ALL` — `met`; `U-ACT` — опубликован этим ACT.

**Evidence:** принятый CHECK `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83.md` (sha256 `2b79d88c…`); начальный CHECK `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md`; DO `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/do-result.md`; кандидат `41feda3`; манифест `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/candidate.sha256` (sha256 `a997ef2f…`); рабочая ведомость `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/matrix-updated.md` (sha256 `5dd8c8be…`); первичные журналы `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/<Provider>/run.log`; re-gather `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md`.

**Ограничения и замечания:** продуктовых дефектов нет; процессные находки `build-log-preservation` (confirmed) и `prebuild-isolation-record` (неполная предсборочная запись, закрыта whole-tree archive) — `docs/specs/design/D423-pdca-process-defects.md`; транспортная адаптация `wslc exec -i` → argv-only exec + host goose; рабочие БД не использовались, временные контейнеры удалены; продукт, существующие тесты и конфиги не менялись; два ранее существовавших untracked test-файла не созданы этим циклом; staging, commit, push, merge не выполнялись; `#423` не закрыт.

**Handoff:** обязательная ретроспектива подготовлена — `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/retrospective/check-abd07154aeb6e871fb7208aebeacb1c373eb66c3416b74daf1b1a6ec34bbdd94.md` (sha256 `abd07154…`); `## Lessons learned` остаётся `pending` до записи независимого отчёта; ACT остаётся open, executor adapter завершает его после ретроспективы. Следующий авторизованный шаг — ретроспектива; новых циклов в этом срезе нет. Статус-файл сохраняется.

## Lessons learned

{"path":".pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-fcec577b7b90c9294a83ba9024a83cd6a79e6fb4534e625fcf67cdf99a3fb392.md","sha256":"fcec577b7b90c9294a83ba9024a83cd6a79e6fb4534e625fcf67cdf99a3fb392"}

## Revision history

`none`

## Defect history

Продуктовых дефектов нет; `P-ALL` — недостающее evidence (re-gather), не дефект и не попытка; после re-gather — `refuted`; счётчики не меняются.

`build-log-preservation` | r1/n1 | исправлений: 0 | `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/do-result.md:99–101`; CHECK `report-9218ba1c…md:33`; recheck `report-2b79d88c…md:18` | confirmed; 6 прогонов не опровергает; первое наблюдение, эскалация не требуется; см. `docs/specs/design/D423-pdca-process-defects.md`.

`prebuild-isolation-record` | r1/n1 | исправлений: 0 | `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/build/isolation.log`; `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md`; CHECK `report-9218ba1c…md:31–35`; recheck `report-2b79d88c…md:3` | неполная предсборочная запись; закрыта whole-tree archive, блокирующее замечание `refuted`; без попытки/счётчиков; см. `docs/specs/design/D423-pdca-process-defects.md`.

## Changed files

- `.pdca/status/sf-run_00mxatk0t9_ccf9a5a149c2-1.md` → записан CHECK `not accepted`, CHECK → DO transition и прогресс
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md` → закреплённый CHECK-отчёт
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-eadc92c458d88208cfc75e9fcf31d65536ce681c4598fa61937206b9233fa8b4.md` → закреплённый source DO
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-728f5ad5d8b244ee0f3a6e142b7fc543394640e1b7de5c69ebf3a460a6dc0849.md` → закреплённый PLAN (без изменений)
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/transfer/` → аудит переноса I-03
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/` → 6 сквозных прогонов, build/probe identity, do-result, candidate.sha256
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/matrix-updated.md` → рабочая ведомость 12 строк
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/check-brief.md` + `check-a0bb7eee…md` → CHECK handoff
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/` → pre-build record, session history, archive, recovered first build, coverage и fresh check brief
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/check-43baaf7b…md` → refreshed CHECK packet
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83.md` → закреплённый принятый CHECK
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/act-ledger.md` → опубликованная ведомость 12 статусов
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/retrospective/check-brief.md` + `check-abd07154…md` → подготовленная ретроспектива
- `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/check-abd07154aeb6e871fb7208aebeacb1c373eb66c3416b74daf1b1a6ec34bbdd94.md` → транспортная копия ретроспективного handoff по ожидаемому транспортному пути (byte-identical к `attempts/n1/retrospective/`, sha256 `abd07154…`)
- `docs/specs/design/D423-pdca-process-defects.md` → реестр процессных дефектов цикла
- правок продукта, существующих тестов и конфигов нет

## Git state

- status path: `.pdca/status/sf-run_00mxatk0t9_ccf9a5a149c2-1.md` — created and modified this cycle · untracked (durable on disk, not committed)
- baseline: HEAD `41feda38462087ec35020184c3c845f0edf8b0cd` (кандидат); явная Git-база циклом не передана; сборка — `git archive` кандидата (`2ca870f1…`)
- product delta: none; существующие untracked test-файлы `tests/nextorm.postgres.tests/Metadata/PostgresInheritedColumnMigrationTests.cs` и `PostgresMixedOwnerMapTests.cs` не созданы этим циклом и не входят в кандидата
- docs/process delta: `docs/specs/design/D423-pdca-process-defects.md` — new, untracked; no commit
- evidence root `.pdca/sf-run_00mxatk0t9_ccf9a5a149c2/` исключён `.gitignore:78`; `.pdca/status/**` версионируется, но файл не staged/committed
- staging, commit, push, merge: не выполнялись

## Progress log

2026-12-05T19:46:01Z | PLAN | revision 1 | attempt 1 | plan ready; PLAN открыт, DO не начат; источник — ses_aut_softfactory_run_00mxatk0t9_ccf9a5a149c2/msg_247bc79fb0016LjTGsTQp1htms | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-728f5ad5d8b244ee0f3a6e142b7fc543394640e1b7de5c69ebf3a460a6dc0849.md
2026-12-05T19:49:30Z | DO | revision 1 | attempt 1 | DO started; transfer-аудит, затем изолированный сквозной прогон по провайдерам | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/transfer/
2026-12-05T20:05:59Z | DO | revision 1 | attempt 1 | transfer-аудит завершён: перенос не зачтён 12/12; требуется новый прогон | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/transfer/transfer-audit.md
2026-12-05T20:05:59Z | DO | revision 1 | attempt 1 | сквозной прогон завершён: 6/6 exit 0 (SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse); временные контейнеры удалены | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/
2026-12-05T20:05:59Z | DO | revision 1 | attempt 1 | Notice: wslc exec -i stdin path падает на UtilAcceptVsock; применён argv-only exec + localhost-port и штатный goose на хосте; контейнеры удалены | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/Postgres/container-remove.log
2026-12-05T20:05:59Z | DO | revision 1 | attempt 1 | кандидат заморожен | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/candidate.sha256 (sha256 a997ef2f12d3f7ac2736e7ab7df213ca23264fd466de24e23ad20789dedfae0b)
2026-12-05T20:05:59Z | CHECK | revision 1 | attempt 1 | handoff упакован; независимый CHECK ожидается | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/check-a0bb7eee4ed0de91734ed5f60d3e1d9048bbd0a12b905b18dc2593b99775c5b8.md
2026-12-05T20:09:25Z | CHECK | revision 1 | attempt 1 | not accepted; 12/12 behavioral met; U-ACT unverified (ACT не начат); P-ALL unverified (нет записи предварительной проверки изоляции); CHECK → DO bounded re-gather; счётчики не меняются | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md
2026-12-05T20:09:25Z | DO | revision 1 | attempt 1 | CHECK → DO; re-gather P-ALL ожидается; сборку, контейнеры и миграции не повторять | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-9218ba1c59275753844163d9c2fed5cd675b4ce951b258706ac0a4a59c6ce5ca.md
2026-12-05T20:09:25Z | CHECK | revision 1 | attempt 1 | Notice: build-log-preservation confirmed (журнал первой сборки перезаписан); продуктового эффекта нет | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/do-result.md:99–101
2026-12-05T20:13:19Z | DO | revision 1 | attempt 1 | re-gather P-ALL выполнен: session history, pre-build archive/isolation.log, recovered first build; без повторной сборки/контейнеров/миграций | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/readiness.md
2026-12-05T20:13:19Z | CHECK | revision 1 | attempt 1 | refreshed handoff упакован; recheck P-ALL ожидается | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/regather/check-43baaf7b4209403906d9f1b27ad1c12730bf6c2f980898434502695103b9c077.md
2026-12-05T20:17:01Z | CHECK | revision 1 | attempt 1 | accepted; 12/12 + P-ALL met; CHECK → ACT | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-2b79d88c0e38cc5ff254d793ff32b6e88a5bc8373d2a331416070a6a0286dc83.md
2026-12-05T20:17:01Z | ACT | revision 1 | attempt 1 | ACT prepared accepted; 12 статусов опубликованы; process-defect register D423 записан | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/act-ledger.md; docs/specs/design/D423-pdca-process-defects.md
2026-12-05T20:17:01Z | ACT | revision 1 | attempt 1 | ретроспектива подготовлена; ACT open до записи отчёта | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/retrospective/check-abd07154aeb6e871fb7208aebeacb1c373eb66c3416b74daf1b1a6ec34bbdd94.md
2026-12-05T20:20:04Z | ACT | revision 1 | attempt 1 | transport: ретроспективный handoff скопирован в rv1/ по ожидаемому пути; sha256 совпал, оригинал не изменён | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/attempts/n1/retrospective/transport-copy.log
2026-12-06T05:33:42.859Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxatk0t9_ccf9a5a149c2/rv1/report-fcec577b7b90c9294a83ba9024a83cd6a79e6fb4534e625fcf67cdf99a3fb392.md
