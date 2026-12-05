# Cycle status: issue-451-raw-sql-flag / cycle 1

## Current state

- task: `issue-451-raw-sql-flag` · form: `cycle` · specialized skill: `pdca-dotnet` (+ `pdca-coder`, `nextorm-pdca`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: только флаг запрета raw SQL · status path: `.pdca/status/issue-451-raw-sql-flag.md`
- goal: один флаг запрета raw SQL, по умолчанию выключен
- phase: `CHECK` · record: `open` · outcome: `not accepted`
- checkpoint: `awaiting availability change` — тот же зафиксированный кандидат; единственный досбор r1 завершён. Локально ожидается указатель на уже существующий, ставший доступным результат исполнения этого кандидата по конкретному пробелу; для серверов — отдельный сигнал о доступности авторизованного подключения. До сигнала запуск и повторная диспетчеризация CHECK не разрешены.
- source: §Original task · context refs: `.pdca/status/issue-451.md` (история)
- criteria: `451-RF1–451-RF3` и сохранённые требования по ссылкам в §PLAN record `r1`
- Mechanics: manual

## Original task

делаем один флаг на запрет raw sql

Источники: `.pdca/status/issue-451.md` → `## Original task` и `## Checkpoint`; сохранённые критерии: `.pdca/issue-451/rv1/preparation-r1.md:18–21,27,31–32`, `docs/specs/design/2026-12-03-entity-access-policy-design.md:31–51` в пределах raw-флага, как указано в PLAN.

## PLAN record

### r1

{"path":".pdca/issue-451-raw-sql-flag/rv1/report-37e2f908aee8314af4115a421b5596f1ac4f0ccba4f900776a7513256fcdfbbc.md","sha256":"37e2f908aee8314af4115a421b5596f1ac4f0ccba4f900776a7513256fcdfbbc"}

## Approval record

not applicable: autonomous mode

## DO result

В работе; кандидат не зафиксирован. Режим backward-compatible; baseline `bf859b30002f55f55ebd687b2335220411591165`. Разрешено только добавление флага; существующие тесты не менялись.

- Baseline core, `RawCommandInMemoryTests` — exit 0, 8/8, `.pdca/issue-451-raw-sql-flag/rv1/baseline-core.log`.
- Промежуточная сборка Core net11.0 — exit 1, 0 предупреждений, 2 ошибки RS0016, `.pdca/issue-451-raw-sql-flag/rv1/partial-core-build.log`. Добавлены обе записи API в Unshipped.
- Промежуточный SQLite sync/async direct guard — exit 0, 1/1, `.pdca/issue-451-raw-sql-flag/rv1/partial-sqlite-test.log`. Тест проверяет конкретную причину отказа и закрытое соединение; это не доказательство остальных путей.
- Продолжение: `expanded-sqlite-test.log` — exit 0, 50/50; `raw-source-sqlite-test.log` — exit 2, 50 passed/1 failed (неотмеченный `Select` для именованной таблицы); `raw-source-sqlite-retest.log` — exit 0, 2/2 после исправления. `prepared-cross-context.log` — exit 1, xUnit1051 (0 исполнено); в тест передан токен. Два следующих запуска не начаты: `prepared-cross-context-retest.log` и `guard-sqlite-final.log`, MemAvailable 1990184 и 2355140 kB, порог 2621440 kB. Все логи под `.pdca/issue-451-raw-sql-flag/rv1/`. Последнее наблюдение вне запуска: 1859800 kB.
- Расширен рабочий черновик: происхождение строкового источника, защита перед lease, проверка raw источника при рендеринге составных SQL-операций, проверка provenance при повторном использовании SQL-плана, EN/RU docs и тесты без изменения исходных проверок. Последние компилируемые правки не прошли сборку из-за memory gate. Конкретная оставшаяся работа: закрыть границы raw, обнаруживаемых при подготовке вложенных и составных запросов, не распространяя запрет на сгенерированные/лексически разрешённые CTE; проверить пути COPY и остальных провайдеров. Не передавать этот черновик в CHECK.
- Без сборки: добавлен обход источников deferred temporary table и pivot, исключено ошибочное распознавание квалифицированной физической таблицы как одноимённого CTE; добавлен положительный тест типизированного запроса при включённом флаге. Новых запусков сборки или тестов нет. `git diff --check` exit 0. Точный снимок рабочего черновика (не frozen candidate): `.pdca/issue-451-raw-sql-flag/rv1/do-paused-inputs.sha256`, SHA-256 `cd25c16e2c33a76502a885353c1a8d34db001a4b5673604cc275ae771254e012`.
- Схема возобновления: после снятия запрета и прохождения memory gate собрать и запустить узкие SQLite-тесты на этом снимке; закрыть оставшуюся классификацию лексически вложенных CTE и предисполнительную проверку составных batch-путей. Затем проверить PostgreSQL COPY и остальные применимые live provider paths; scoped design/security review и независимый CHECK ещё не проводились. Статус реализации — незавершённый рабочий черновик; статус доказательств — частичные результаты только для прежних снимков.
- Предыдущий незавершённый отчёт сохранён в `.pdca/issue-451-raw-sql-flag/rv1/do-resource-blocker.md`. Результат уже запущенной до новой инструкции ретроспективы сохранён только как исторический источник, не вердикт и не закрытие ACT: `{"path":".pdca/issue-451-raw-sql-flag/rv1/report-20554311df38319e671decaeb80842492dfc9de40dfa140b5a032ac251d99150.md","sha256":"20554311df38319e671decaeb80842492dfc9de40dfa140b5a032ac251d99150"}`.
- Уточнение к предыдущему checkpoint: реализована передача видимой области WITH в подзапросы, set operations и ссылки; тела проверяются по порядку подготовленных объявлений. Добавлена общая batch-проверка прямых SQL-шагов и query-bearing шагов до запуска, в том числе перед выбором соединения для variant/shard batch. Проверяется raw в рендеринге предиката и в SourceDataContext после проверки поддерживаемой формы. Добавлены SQLite assertions для типизированного CTE, raw CTE и обоих видов raw batch, уточнены обе страницы документации.
- Следующая точка принятия решения в DO: собрать этот снимок и прогнать выборку `DisallowRawSql` на SQLite, включая cross-context подготовку, типизированный/raw CTE и отказ пакета до открытия соединения. Статическая часть обеих правок выполнена; дальнейшая корректировка CTE зависит от фактического порядка/формы подготовленного дерева, корректировка составных batch — от того, сохраняет ли подготовка вложенный источник и воспроизводится ли семантический отказ до первого эффекта. Нет наблюдаемого нового дефекта, который обосновывал бы дополнительные изменения вслепую. Live-прогоны для других затронутых провайдеров и независимый CHECK ещё не выполнялись. Готовность реализации всего контракта не установлена; это не только отметка о недостающих live-доказательствах.
- Текущий черновой снимок: `.pdca/issue-451-raw-sql-flag/rv1/do-paused-inputs-02.sha256` (SHA-256 `cead7e49ca92cfa50c2e0f95e6c94c5a3f8facff3ac5f7990c522a5e88cd9e00`). `git diff --check` exit 0. Сборки и тесты при действующем запрете не запускались.
- Возобновление: «проверь щас, должно хватать». Baseline и все 14 хешей совпали; продуктовые файлы после возобновления не изменялись. Этот же нормализованный снимок теперь зафиксированный кандидат DO. SQLite `RawCommandTests`: exit 0, 54/54; Core `RawCommandInMemoryTests`: exit 0, 8/8; PostgreSQL net11.0 build: exit 0, 0 warnings/errors. Полные логи: `resume-sqlite-01.log`, `resume-core-01.log`, `resume-postgres-build.log` в evidence root. `candidate-observations.log` фиксирует тестовый и API delta и хеши сборок. Scoped design: `scoped-design.md`.
- Реализация передана к независимой проверке; критерии DO не принимает. Live proof не полон: `live-endpoint-inputs.log` показывает отсутствие пяти переменных подключения; `wslc` не найден в PATH (exit 1 при `command -v`). Серверные запуски не стартовали, ноль запусков, без подмены runtime. Нужны авторизованные текущие endpoint inputs, bounded runs и native xUnit ID reconciliation; SQLite execution уже наблюдалось, но отдельного native-ID receipt нет. Проверка совместимости, гарантий raw-графа, security и документов остаётся за CHECK.
- Остаток: полная классификация unbound named-table, фактические ранние границы потоков и экспорта, подготовленные и вложенные команды, составные пакеты, проверка совместимости вне raw scope, de novo тесты и live evidence по провайдерам, документы EN/RU, design/security evidence. `451-RF1–451-RF3` не проверены независимо; ни CHECK, ни коммит не выполнялись.

## CHECK record

Досбор по этому отчёту: `check-regather-observations.md`, `regather-identity.log`, `native-id-receipt.json` (SQLite 54/54, Core 8/8), `sqlite-binding-id-receipt.json` (11/11 SQL-generation, не live), сырые roster/events с exit 0; benchmark 2/12 с отсутствовавшей БД, затем 12/12 exit 0, 88 s, ratio 1.80 на доступной fixture. Сопоставимый baseline ratio не установлен. Авторизованный доступ к серверным endpoints не установлен; `live-setup-preflight.log`, `wsl-running-distros.log`. Четыре сгенерированных tracked отчёта возвращены к исходному индексу, evidence CSV сохранён; все 14 хешей продукта совпали. Не было правок кандидата, повторной попытки или коммита.

Независимый security review: `{"path":".pdca/issue-451-raw-sql-flag/rv1/report-bf5da55bc7edfc25e7fa87008ac801778b3e5b6d70f1cdfb158c2336844e7a22.md","sha256":"bf5da55bc7edfc25e7fa87008ac801778b3e5b6d70f1cdfb158c2336844e7a22"}`. Независимое наблюдение: `{"path":".pdca/issue-451-raw-sql-flag/rv1/report-48ad61fe61afd7e37271ce61d4efe40dbd9d7d3ece440781708620f98b3d2a57.md","sha256":"48ad61fe61afd7e37271ce61d4efe40dbd9d7d3ece440781708620f98b3d2a57"}`. Roslyn подтверждает публичную установку источника без отметки в именованном конструкторе и отдельный вызов joined renderers из standalone mutation; runtime witness для этих двух гипотез не получен. Решение за CHECK.

{"path":".pdca/issue-451-raw-sql-flag/rv1/report-606fcf2317971668954fbd3fe8ec1ae3ad4f8920d9d665e48453f4194d63d88c.md","sha256":"606fcf2317971668954fbd3fe8ec1ae3ad4f8920d9d665e48453f4194d63d88c"}

Повторный независимый CHECK, полный оригинал: `{"path":".pdca/issue-451-raw-sql-flag/rv1/report-5a4664e51c555ed320f6a9d8c2eae1d60661c22e6b6bc41a200fcae5b9b38471.md","sha256":"5a4664e51c555ed320f6a9d8c2eae1d60661c22e6b6bc41a200fcae5b9b38471"}`. RF1–RF3 остаются `unverified`; продуктовый обход не подтверждён ни для одной из двух гипотез высокого потенциального риска. Benchmark 12/12, 88 с; сопоставимого baseline нет.

Разделение работ по последней инструкции: File/Web и оставшиеся stream/`OrDefault` — отдельные локальные пробелы, не следствие отсутствия серверов. Доступны уже собранные наблюдения (File/Web: исходный порядок проверок; терминалы: выполненные SQLite выборки, в том числе CSV с нулём байтов), указанные в исходном повторном CHECK. Незавершённых запусков из единственного досбора нет. Новая локальная выборка или новое семантическое наблюдение сейчас стали бы вторым досбором, который CHECK не авторизовал.

Серверная диагностика из завершённого досбора: `live-endpoint-inputs.log`, `live-setup-preflight.log`, `wsl-running-distros.log`. `wslc` отсутствовал в PATH, `wsl.exe --list --running --quiet` показал Ubuntu-22.04 и podman-machine-default; наблюдаемых локальных слушателей на проверенных типовых портах не было. Подключения PostgreSQL, SQL Server, MySQL, MariaDB и ClickHouse не заданы. Аутентифицированное подключение не проверялось без авторизованного endpoint; серверные тесты не стартовали. Для возобновления нужен сигнал о доступности хотя бы одного конкретного разрешённого wslc endpoint для этого worker, с подключением через предусмотренный секретный канал, без значений в статусе или чате.

Последний CHECK (`Route local proof gaps`), полный оригинал: `{"path":".pdca/issue-451-raw-sql-flag/rv1/report-869bcb3dd2e5902925a65c003376f5cdb0b9cf25ff126b070ebff63b55d9cad2.md","sha256":"869bcb3dd2e5902925a65c003376f5cdb0b9cf25ff126b070ebff63b55d9cad2"}`.

## ACT record

pending

## Lessons learned

pending: retrospective not yet conducted

## Revision history

none

## Defect history

none

## Changed files

Рабочий черновик (не кандидат): `src/nextorm.core/DI/DataContextBuilder.cs`, `src/nextorm.core/PublicAPI.Unshipped.txt` (флаг и декларации API); `src/nextorm.core/DataContext/DataContext.cs`, `src/nextorm.core/DataContext/QueryExecutor.cs`, `src/nextorm.core/DataContext/QueryPlanner.cs`, `src/nextorm.core/DataContext/Cache/Commands/DbPreparedQueryCommand.cs`, `src/nextorm.core/Query/Commands/QueryCommand.cs` (перехваты и предварительная классификация); `src/nextorm.postgres/PostgresDataContext.cs` (COPY); `tests/nextorm.sqlite.tests/Raw/RawCommandTests.cs` (добавлен один тест). Запись цикла — этот файл.

Продолжение той же попытки: `src/nextorm.core/Builders/Entity/EntityBuilder.cs`, `src/nextorm.core/Expressions/FromExpression.cs` (provenance именованного источника); `docs/guide/14-raw-sql.md`, `docs/ru/guide/14-raw-sql.md` (обе версии); в ранее указанном тестовом файле теперь три новых теста.

Последний срез добавляет `src/nextorm.core/DataContext/SourceDataContext.cs` и обновляет уже перечисленные файлы. Точный актуальный перечень 14 файлов — `do-paused-inputs-02.sha256` из §DO result.

## Git state

status path: `.pdca/status/issue-451-raw-sql-flag.md` — created this cycle · untracked (durable on disk, not committed). Baseline `bf859b30002f55f55ebd687b2335220411591165`; существующая незатреканная история `.pdca/status/issue-451.md` не принадлежит этому циклу.

Внешнее событие после последнего CHECK. Наблюдаемый HEAD ветки `pdca/issue-451`: `a9295690b0636b7122782e9edcdc8503b93524ad` (`#451 Add opt-in raw SQL prohibition`), родитель `bf859b30002f55f55ebd687b2335220411591165`. Коммит выполнен primary, не исполнителем в ACT. Коммит содержит ровно 14 путей из `do-paused-inputs-02.sha256`; хеши этих путей в чистом tracked worktree совпадают 14/14. Staged/unstaged tracked изменений нет. Незатреканы только этот статус и `.pdca/status/issue-451.md`; исторический статус и очередь второй задачи не изменены. Никакого нового коммита, push или merge в рамках сверки.

Новые указания пользователя, сообщённые caller, в порядке получения (дословно):

> inmemory web и file провайдеры out of scope
> комить

> продолжай

Фиксация этих указаний и внешнего коммита не переписывает ранее записанный PLAN или заключение CHECK. CHECK остаётся открытым и `not accepted` для проверенного контракта и кандидата, RF1–RF3 не доказаны, серверные тесты не запускались. ACT не проводился; новые проверки и работы не запущены.

## Progress log

2026-12-05T06:04:29Z | PLAN | revision 1 | attempt 0 | plan ready | §PLAN record r1
2026-12-05T06:06:51Z | DO | revision 1 | attempt 1 | DO started; Notice: отложенная задача .pdca/status/issue-451.md:50 → :54, без изменения смысла | §DO result
2026-12-05T06:22:55Z | DO | revision 1 | attempt 1 | Промежуточный срез: 8 baseline, 2 ошибки RS0016 в первой сборке, 1 тест direct guard после регистрации API; CHECK не начат | §DO result
2026-12-05T06:36:18Z | DO | revision 1 | attempt 1 | Устранён наблюдаемый пробел named-table Select; последняя сборка не начата из-за порога свободной памяти | §DO result
2026-12-05T06:41:31Z | DO | revision 1 | attempt 1 | По новой инструкции ACT не начат; сохранён исторический отчёт, DO на паузе без сборки | §DO result
2026-12-05T06:52:58Z | DO | revision 1 | attempt 1 | Выполнена статическая доработка CTE и составных batch; сохранён текущий черновой снимок без сборки | §DO result
2026-12-05T07:04:28Z | DO | revision 1 | attempt 1 | Возобновлена та же попытка; сверены 14 хешей; SQLite 54/54, Core 8/8, PostgreSQL build 0/0; кандидат зафиксирован для CHECK | §DO result
2026-12-05T07:08:47Z | CHECK | revision 1 | attempt 1 | Независимый отчёт закреплён; not accepted | §CHECK record
2026-12-05T07:08:47Z | DO | revision 1 | attempt 1 | CHECK → DO: один объединённый досбор RF1–RF3 без исправления продукта | §CHECK record
2026-12-05T07:26:11Z | DO | revision 1 | attempt 1 | Досбор: 73 сведённых native IDs; benchmark 12/12 после восстановления fixture; сохранены security/scout и проверены 14 входов | §CHECK record
2026-12-05T07:29:27Z | CHECK | revision 1 | attempt 1 | Повторный CHECK закреплён; восстановимый блокер, CHECK открыт без второго досбора | §CHECK record
2026-12-05T07:37:10Z | CHECK | revision 1 | attempt 1 | Закреплён маршрут по локальным пробелам; CHECK открыт, ожидание двух независимых сигналов о доступности | §CHECK record
2026-12-05T09:29:16Z | CHECK | revision 1 | attempt 1 | Сверён внешний commit primary и записаны новые указания пользователя; вердикт и фаза без изменений | §Git state
