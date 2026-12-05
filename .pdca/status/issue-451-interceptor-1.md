# Cycle status: issue-451-interceptor / cycle 1

## Current state

- task: `issue-451-interceptor` · form: `cycle` · specialized skill: `pdca-dotnet` (`pdca-coder`)
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `поддерживаемые SQL-операции над сопоставленными сущностями` · status path: `.pdca/status/issue-451-interceptor-1.md`
- goal: `авторизация mapped-операций через существующую регистрацию interceptor`
- phase: `CHECK` · record: `open` · outcome: `not accepted` · Recovery
- source: `исходная задача и уточнение в диспетчеризации` · context refs: `docs/specs/design/2026-12-03-entity-access-policy-design.md:7–15,19–27,31–43,47–57`
- criteria: `INT-C1–INT-C6` — §PLAN record `r1`

## Original task

«что ты сделал? я тебя просил точку расширения, к которой будет подключатся пользователь и проверять сущность и операцию
это сделано?»

Уточнение:

«пользователь дожен уметь через interceptor регистрировать обработчик, в ктором будет проверять имеет ли право исполняющий совершать данную операцию над заданной сущностью»

## PLAN record

### r1

{"path": ".pdca/issue-451-interceptor/rv1/report-aabaf6f31cca207d1b093323957fef45d4898e3caf686c554432249695caaa70.md", "sha256": "aabaf6f31cca207d1b093323957fef45d4898e3caf686c554432249695caaa70"}

Режим совместимости: `backward-compatible`; базовый снимок `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`; разрешение на изменение существующих тестов или публичных контрактов отсутствует.

## Approval record

`not applicable: autonomous mode`

## DO result

Начата повторная привязка к базовому дереву. Регистрация подтверждена в `src/nextorm.core/DI/DataContextBuilder.cs:428–433,476–509,536–541`. Существующие callbacks `IQueryInterceptor` получают уже созданную команду (`src/nextorm.core/Interceptors/IQueryInterceptor.cs:34–51`) и сами не подходят как граница для INT-C3. `src/nextorm.core/Routing/CommandRouteSources.cs:28–45,52–83,88–108` собирает типы для маршрутизации, смешивает чтения и цели мутаций и поэтому не является готовой классификацией прав. `src/nextorm.core/DataContext/Cache/Commands/DbPreparedQueryCommand.cs:9–17,82–92` отделяет метаданные плана от контекста выполнения.

Добавлены opt-in API через существующий `AddInterceptor`, метаданные пар и проверки SQL-исполнения, двуязычный гайд и шесть SQLite кейсов. Это рабочий незамороженный снимок, не кандидат для CHECK: ещё не закрыты split eager и shard fan-out на уровне всей операции, а также проверка составных источников и путей исполнения.

Сборка core 01: exit 1, 0 предупреждений, 14 RS0016 по семи новым объявлениям на двух TFM; добавлены только новые строки в `PublicAPI.Unshipped.txt`. Сборка integration 01: exit 1, 0 предупреждений, xUnit1051 в новом тесте (исправлено, передан токен). Сборка integration 02 и SQLite-прогон не начались: MemAvailable 2082492 kB при пороге 2621440 kB. Логи: `.pdca/issue-451-interceptor/rv1/attempts/1/`.

Проверка DML перенесена после рендеринга типизированной команды, но до передачи в executor: рендеринг подготавливает источники и сохраняет приоритет прежней raw-проверки. Новая сборка не запускалась. Остаток реализации — единый preflight split eager / shard fan-out и проверка составных источников; остаток доказательств — сборка, SQLite и затронутые provider lanes, design/security evidence.

Notice: прежний дочерний `coder` `ses_db90d12ffffeDxjJwmFaQQs0AA` был допущен вне разрешённого графа ролей; запрос был только на чтение. Уведомление о завершении пока не поступило; побочные эффекты не подтверждены. Сохраняется исходный handle для reconciliation по уведомлению хоста, без повторной диспетчеризации или опроса.

Получено исходное уведомление хоста о завершении `ses_db90d12ffffeDxjJwmFaQQs0AA`: изменений, сборок и тестов от этой сессии не было. Источник: {"path": ".pdca/issue-451-interceptor/rv1/report-8fef6e572cd9f7ab16f16c52db2b5dacd29ae02638175386be2bd4912e6f3666.md", "sha256": "8fef6e572cd9f7ab16f16c52db2b5dacd29ae02638175386be2bd4912e6f3666"}.

Запущена проверка текущего незамороженного снимка с ограждением памяти: shell `sh_247014cec001wz0lnhWSC9eLaw`; `.pdca/issue-451-interceptor/rv1/attempts/1/build-integration-03.log`. SQLite-сценарии запускаются только после успешной сборки; итог ожидается по уведомлению хоста.

Получено завершение `sh_247014cec001wz0lnhWSC9eLaw`: сборка `build-integration-03.log` — exit 0, 0 предупреждений и 0 ошибок, `MemAvailable=3874248 kB`. In-process SQLite, селектор `-class NextORM.Integration.Tests.EntityAccessInterceptorTests`, `sqlite-auth-01.log` — exit 0, 6 выполнено, 0 ошибок/отказов/пропусков; native ID сборки `9586b9a0a3ff6b67225ce75fcb26cec968b012cb90f9bcc081bf83650981e228`, ID отдельных кейсов этим выводом не записаны. Логи в `.pdca/issue-451-interceptor/rv1/attempts/1/`. Это проверка реализованных путей, не всей задачи.

В `DataContext.ExecuteVariantBatch` сохранён прежний порядок настройки фрагмента и получения соединения при отсутствии access-interceptor; предварительное накопление фрагментов и единая проверка используются только на opt-in пути. Снимок отличается от `build-integration-03`; эти результаты не удостоверяют новый вариант. Split eager и отдельный `ShardQueryExecution` не завершены. Непреодолимый блокер не установлен.

Добавлен явный execution-local grant для согласования variant batch и shard fan-out простых list/stream путей: сначала готовятся планы всех buckets и проверяется объединение пар, затем grant передаётся только этим вызовам executor. Grant не входит в планы и не передаётся ambient-контекстом. Остались split eager (включая fan-out с загрузками), scalar fan-out и проверка остальных путей. Сборка core 02 (`.pdca/issue-451-interceptor/rv1/attempts/1/build-core-02.log`): `MemAvailable=3775292 kB`, exit 1, 0 предупреждений, 6 ошибок XML-документации CS1574/CS1573 на двух TFM. XML-ссылки исправлены, но повторный результат отсутствует.

Добавлены preflight скалярного fan-out и split eager (родитель, потомки и junction), включая fan-out с загрузками: grant передаётся явно от внешней операции к подготовленным и дочерним запросам. Core 03/04: exit 0, 0 ошибок/предупреждений, два TFM. Integration 04: exit 0, 0 ошибок/предупреждений; `sqlite-auth-02.log`: exit 1, 7 выполнено, 2 отказа из-за тестового маппинга `Children` как столбца. Тестовая модель исправлена отдельным mapped-типом родителя с `HasMany`; базовые тесты не менялись.

Запущена новая ограниченная сборка и затем SQLite roster/events по native IDs, handle `sh_247379072001TpPSLpyBzyarwB`; логи `build-integration-05.log`, `sqlite-auth-03-{roster,events}.log` под `.pdca/issue-451-interceptor/rv1/attempts/1/`. Результат ожидается. Freeze и CHECK не выполнялись.

Кандидат зафиксирован на месте: `.pdca/issue-451-interceptor/rv1/candidate.sha256` (19 путей, SHA-256 `c40afbf4ff2e5b4fd885198deb43fb05f560f610aecf65e953e1e8524db071a7`); старый raw-флаг не менялся, `BindEntity` не доказывает происхождение для opt-in. Итоговая сборка integration 06: exit 0, 0 предупреждений/ошибок, MemAvailable 3431064 kB. SQLite 04: roster и events exit 0, сверено 5 case IDs / 7 result IDs, 7 passed, 0 failed/skipped/missing/unexpected/duplicate. Полные логи и reconciliation в `.pdca/issue-451-interceptor/rv1/attempts/1/`. `sha256sum -c --quiet` после прогона exit 0.

Дизайн и пробелы доказательств: `.pdca/issue-451-interceptor/rv1/design-review.md`. Готовый handoff на независимый CHECK: {"path": ".pdca/issue-451-interceptor/rv1/check-96a144384c697159ff601e03945a0e79c8edc71d7c688db0557445703a63f2b9.md", "sha256": "96a144384c697159ff601e03945a0e79c8edc71d7c688db0557445703a63f2b9"}.

## CHECK record

Независимый CHECK, полный оригинал: {"path": ".pdca/issue-451-interceptor/rv1/report-362a23519def98d9ae6e2a1e7fea054fdf531cfedd4fde4cb07d078fa55539ea.md", "sha256": "362a23519def98d9ae6e2a1e7fea054fdf531cfedd4fde4cb07d078fa55539ea"}.

Независимый security-аудит — оригинал для передачи при перепроверке: {"path": ".pdca/issue-451-interceptor/rv1/report-38a16ef6f5993c12dc3095cc601d411e4465edcc4ec79a6e15ab7d06b9a325b6.md", "sha256": "38a16ef6f5993c12dc3095cc601d411e4465edcc4ec79a6e15ab7d06b9a325b6"}. Пакет первого CHECK не изменён.

CHECK → DO: один консолидированный дособор на неизменном кандидате, без новой попытки и без правок продукта. Независимое наблюдение scout, оригинал: {"path": ".pdca/issue-451-interceptor/rv1/report-e5e4dbca6036e4b28a3c8f987fc9b73e7b5e131028ec7f28f373e022fcc00cf7.md", "sha256": "e5e4dbca6036e4b28a3c8f987fc9b73e7b5e131028ec7f28f373e022fcc00cf7"}. Наблюдение не является вердиктом.

Дособор (`.pdca/issue-451-interceptor/rv1/attempts/1/`): существующие SQLite `InterceptorTests` и `QueryPreparerRawPolicyTests` — build/roster/events exit 0, 18 case IDs и 22 уникальных успешных результата, 0 пропусков/лишних/повторных ID (`check-unit-01-reconciliation.json`). Benchmark 01 — exit 0, но завершились только 2 из 12 измерений; 10 SQLite остановились на Error 14, отсутствовали оба пути разрешения данных по умолчанию. Отчёты сохранены до восстановления четырёх сгенерированных tracked BDN-файлов, чистых до прогона; хэши кандидата совпадают. Найден fixture с эталонным SHA-256 в `benchmarks/nextorm.benchmark/data/test.db`, сделана локальная копия. Повтор benchmark с fixture — handle `sh_247473026001Uc4agjy4z1hHn4`, исход ещё не получен.

PostgreSQL live COPY пока не начат: `wslc` отсутствует в PATH, `NEXTORM_POSTGRES_CONNECTION` не установлен; внешний ресурс не изменён. Диагностика `check-postgres-availability.log`.

Уточнение PostgreSQL: `wslc.exe` найден, прежний вывод по отсутствию `wslc` не означает отсутствия CLI. В текущем worker `wslc.exe ps` и независимый от контейнеров `wslc.exe --help` завершились exit 1 с `WSL ERROR: UtilAcceptVsock:281: accept4 failed 110`, до получения inventory/help. Логи `check-wslc-exe-{availability,ps,help}.log` в `attempts/1/`. Нет доступного авторизованного endpoint в worker; готовность и версия PostgreSQL не проверены, COPY не запускался. Ни одна фикстура не создана и ни один внешний экземпляр не изменён. Для продолжения нужен работающий WSL interop для `wslc.exe ps` либо приватный endpoint явно авторизованной собственной фикстуры в worker. Это ограничение ресурса, не результат продуктового теста.

Benchmark 02 завершён: exit 0, 12/12, wall 91.67 s, cached/prepared 2.02, исторические 1.87 несопоставимы по версии runtime. Полные метрики в `check-benchmark-02-run.log` и `benchmark-02-results/`; четыре task-owned сгенерированных tracked BDN-файла восстановлены после сохранения отчётов, frozen manifest сверён. Остаток функциональных пробелов и точные неизменённые оригиналы включены в recheck: {"path": ".pdca/issue-451-interceptor/rv1/check-6cd4d9bb8f81a9698e1ec017117016fee29574bee10a73c40503b5395898a9bb.md", "sha256": "6cd4d9bb8f81a9698e1ec017117016fee29574bee10a73c40503b5395898a9bb"}.

Наблюдение, предоставленное пользователем от первичной сессии (оригинальные stdout/handle не предоставлены):

> Independent primary checks for current interceptor cycle: exact `wslc.exe ps` exit 1 with `WSL ... UtilAcceptVsock:281: accept4 failed 110`; retry with WSL_INTEROP unset returned same; native Windows `cmd.exe /d /c ver` also fails identically. This localizes current problem to WSL→Windows interop rather than wslc command spelling or provider auth. The earlier startup-policy fixtures were cleaned up; no Podman switch or destructive WSL restart authorized. Record exact verified infrastructure diagnosis (without rerunning it immediately) and continue any unrelated in-scope work and CHECK on available evidence. Resume COPY only if actual alternate authorized local fixture route becomes available. No fake PASS.

Последний независимый CHECK (`Recheck interceptor proof`), полный оригинал: {"path": ".pdca/issue-451-interceptor/rv1/report-6a4ecbfd820d4f6cbfe60a0fce32ca3f6e1033afe07fae47077f7454425196c3.md", "sha256": "6a4ecbfd820d4f6cbfe60a0fce32ca3f6e1033afe07fae47077f7454425196c3"}. Recovery остаётся открытым; дособор r1 исчерпан. Ожидается только сообщение об изменившейся доступности явно авторизованного локального маршрута. Без повторного сбора, опроса, DO/PLAN/ACT или коммита.

Recovery, только PostgreSQL COPY: по сигналу пользователя сокет `/run/WSL/2_interop` применён только к отдельным командам; `wslc.exe ps` exit 0 (`attempts/1/check-wslc-init-ps.log`). Два запуска уникальных owned PostgreSQL 19.0 фикстур на loopback — exit 1, `WSAEADDRINUSE` на 15661 и 15551. Причина конфликтов при публикации не установлена. Полные ID внешних экземпляров до/после совпали (15/15 оба раза), owned экземпляров не осталось; COPY не запускался. Evidence-only runner собран: build 01 exit 1 (CS0101), build 02 exit 0, без предупреждений/ошибок; продукт, кандидат и счётчики не изменены.

Дополнение на тот же CHECK: {"path": ".pdca/issue-451-interceptor/rv1/check-a17f5cbd64daf6fb73bf277032bfd20903e91c76e5f8afe5370c740e596a7bf6.md", "sha256": "a17f5cbd64daf6fb73bf277032bfd20903e91c76e5f8afe5370c740e596a7bf6"}. Новый вердикт не получен.

Диагностика COPY без нового запуска фикстуры: нативный Windows bind/release обоих портов успешен (exit 0); дистрибутив WSL в mirrored mode, `ss` не показал listeners (exit 0). Это наблюдение после отказа, не проверка внутренней VM/publisher в момент сбоя. Отказ локализован до PostgreSQL, на публикации порта wslc; точный источник конфликта не установлен. Логи `attempts/1/copy-bind-{windows,wsl}-observation.log`. Пакет на тот же CHECK: {"path": ".pdca/issue-451-interceptor/rv1/check-6502ffc031e2335def0f137e83271ddd61089ee19b610f54a000c8e6fb3a041c.md", "sha256": "6502ffc031e2335def0f137e83271ddd61089ee19b610f54a000c8e6fb3a041c"}.

Последний независимый CHECK (`Assess interceptor evidence`), полный оригинал: {"path": ".pdca/issue-451-interceptor/rv1/report-57b986c8719706750cd04ac28471284b4b4957ac1655a954966f66508bd5a694.md", "sha256": "57b986c8719706750cd04ac28471284b4b4957ac1655a954966f66508bd5a694"}. CHECK/Recovery открыт, `not accepted`; единственный дособор r1 исчерпан, продуктовый дефект не установлен. Кандидат и счётчики прежние.

Только COPY Recovery: `wslc 3.0.5.0`, единственная динамическая публикация `127.0.0.1::5432` exit 0; выделен только `127.0.0.1:53734->5432/tcp`. PostgreSQL 19.0 проверен из .NET worker, readiness exit 0 после одного exit 2. Native roster/events exit 0, 1 case / 1 result / 1 passed: `attempts/1/copy-dynamic-reconciliation.json`. Обычный typed COPY JSON: отказ по `ProbeRow + Select + executing context` дал 0 байт и 0 callback; разрешение на той же команде вернуло строку. Это не проверка binary bulk или остальных пробелов INT-C2–C5. Owned full ID `8da64ac8281596261f962fd2bec2dadc22872b933acdd44ed8319ec64d5e0bbe` удалён, exit 0, внешние 15 ID совпадают, owned осталось 0 (`copy-dynamic-cleanup-receipt.json`). Кандидат не менялся, повторной сборки и нового цикла/попытки не было.

Готовый пакет на тот же CHECK: {"path": ".pdca/issue-451-interceptor/rv1/check-29961825af2d9b99f753f51bc3c59a8fb16a35aa8048ce4b221e2f663882b74c.md", "sha256": "29961825af2d9b99f753f51bc3c59a8fb16a35aa8048ce4b221e2f663882b74c"}. Новый вердикт не получен.

Последний независимый CHECK (`Assess PostgreSQL COPY proof`), полный оригинал: {"path": ".pdca/issue-451-interceptor/rv1/report-3a4262851bfab8ccaa20e37cdc62ddd63f3116be911b4fb5fea10c8a171fd739.md", "sha256": "3a4262851bfab8ccaa20e37cdc62ddd63f3116be911b4fb5fea10c8a171fd739"}. Блокер публикации снят только для выполненного typed COPY SELECT; очистка по полному ID и сохранение 15 внешних ID подтверждены выше. CHECK открыт, `not accepted` из-за недостаточности доказательств INT-C2–C5; единственный дособор r1 исчерпан. Нет автоматического перехода, новых тестов или исправлений. Кандидат и счётчики прежние.

## ACT record

`pending`

## Lessons learned

`pending: retrospective not yet conducted`

## Revision history

`none`

## Defect history

`none`

## Changed files

`.pdca/status/issue-451-interceptor-1.md` — запись текущего цикла.
`src/nextorm.core/Interceptors/{EntityAccessRequirements,IEntityAccessInterceptor}.cs`, `src/nextorm.core/DataContext/{DataContext,DataContextDependencies,QueryExecutor,QueryPlanner}.cs`, `src/nextorm.core/DataContext/Cache/Commands/DbPreparedQueryCommand.cs`, `src/nextorm.core/DataContext/Roles/IBatchExecutor.cs`, `src/nextorm.core/Builders/Bulk/PreparedBatch.cs`, `src/nextorm.core/PublicAPI.Unshipped.txt`, `src/nextorm.postgres/PostgresDataContext.cs` — незавершённая реализация.
`docs/{,ru/}infrastructure/02-interceptors.md`, `tests/nextorm.integration.tests/Sqlite/EntityAccessInterceptorTests.cs` — документация и новые тесты.
`src/nextorm.core/Sharding/FanOut/{ShardQuery,ShardQueryExecution}.cs` — preflight list/stream по всем buckets для простого fan-out.
`src/nextorm.core/Builders/Entity/{EntityBuilderEagerLoading,EntityBuilderExtensions,MetadataEagerLoadBinding}.cs` — составное исполнение split eager с explicit grant.

## Git state

status path: `.pdca/status/issue-451-interceptor-1.md` — created this cycle · untracked (durable on disk, not committed). База `1e68e5b7b3db96e130f7a6148f01f9082074cc5b`, без tracked-изменений; пять существующих untracked-статусов и process-defects spec вне ledger. Ничего не staged.

## Progress log

2026-12-05T15:38:01Z | PLAN | revision 1 | attempt 1 | plan ready | §PLAN record r1
2026-12-05T15:40:38Z | DO | revision 1 | attempt 1 | DO started: повторная привязка | §DO result
2026-12-05T16:14:26Z | DO | revision 1 | attempt 1 | API, базовые точки исполнения, документация и тесты; проверка остановлена порогом памяти | §DO result
2026-12-05T16:16:03Z | DO | revision 1 | attempt 1 | Notice: лишняя диспетчеризация не повторяется; уточнена точка DML-проверки | §DO result
2026-12-05T16:20:53Z | DO | revision 1 | attempt 1 | Получено завершение прежнего handle; запущена ограниченная проверка | §DO result
2026-12-05T16:23:16Z | DO | revision 1 | attempt 1 | Сборка exit 0, SQLite 6/6 exit 0 | §DO result
2026-12-05T16:30:57Z | DO | revision 1 | attempt 1 | Сохранён прежний порядок variant batch без обработчика | §DO result
2026-12-05T16:45:47Z | DO | revision 1 | attempt 1 | Добавлен execution-local grant; ошибки XML исправлены после core 02 | §DO result
2026-12-05T17:19:48Z | DO | revision 1 | attempt 1 | Добавлены split eager и scalar fan-out; исправлена тестовая модель после SQLite 02 | §DO result
2026-12-05T17:26:07Z | DO | revision 1 | attempt 1 | Кандидат зафиксирован; build exit 0, SQLite 7/7, handoff готов | §DO result
2026-12-05T17:29:27Z | CHECK | revision 1 | attempt 1 | Закреплён оригинал security-аудита для последующего маршрута; текущий пакет не изменён | §CHECK record
2026-12-05T17:31:02Z | CHECK | revision 1 | attempt 1 | Закреплён оригинал независимого CHECK | §CHECK record
2026-12-05T17:31:02Z | DO | revision 1 | attempt 1 | CHECK → DO: консолидированный дособор на том же кандидате | §CHECK record
2026-12-05T17:37:33Z | DO | revision 1 | attempt 1 | Закреплено наблюдение scout; 22 SQLite результата сверены; повтор BDN с эталонным fixture | §CHECK record
2026-12-05T17:40:00Z | DO | revision 1 | attempt 1 | Benchmark 12/12; handoff с оставшимися пробелами готов | §CHECK record
2026-12-05T17:42:20Z | DO | revision 1 | attempt 1 | Проверен wslc.exe: WSL interop не запускает ps и help; хэши кандидата без изменений | §CHECK record
2026-12-05T17:46:04Z | CHECK | revision 1 | attempt 1 | Закреплён повторный CHECK: not accepted, открытый Recovery; добавлено атрибутированное наблюдение о WSL interop | §CHECK record
2026-12-05T18:05:28Z | CHECK | revision 1 | attempt 1 | Recovery COPY: interop работает, запуск тестовой фикстуры блокируется публикацией loopback | §CHECK record
2026-12-05T18:10:40Z | CHECK | revision 1 | attempt 1 | Windows bind обоих портов успешен; WSL не показывает listeners; новый запуск не выполнялся | §CHECK record
2026-12-05T18:13:06Z | CHECK | revision 1 | attempt 1 | Закреплён вердикт Assess interceptor evidence; CHECK/Recovery открыт | §CHECK record
2026-12-05T18:18:29Z | CHECK | revision 1 | attempt 1 | Динамический loopback и PostgreSQL 19.0 COPY: 1/1, owned cleanup подтверждён | §CHECK record
2026-12-05T18:21:10Z | CHECK | revision 1 | attempt 1 | Закреплён Assess PostgreSQL COPY proof; ресурсный блокер снят для прогона, CHECK не принят | §CHECK record
