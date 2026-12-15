# Cycle status: sf-run_00mxalshwk_0658de945a94 / cycle 1

## Current state

- task: `sf-run_00mxalshwk_0658de945a94` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `18 строк I-02.a–c, шесть провайдеров, кандидат 41feda38462087ec35020184c3c845f0edf8b0cd` · status path: `.pdca/status/sf-run_00mxalshwk_0658de945a94-1.md`
- goal: `Опубликовать 18 результатов независимого CHECK с первичными ссылками и происхождением доказательств` — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `исходный запрос Soft Factory` · context refs: `NextORM #423; .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md; evidence_root: .pdca/sf-run_00mxalshwk_0658de945a94/rv1`
- criteria: `U-A, U-B, U-C, D-TRANSFER, D-OFFLINE, D-EVIDENCE, D-REPORT` — точный текст в §PLAN record `r1` (источник: `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-167a5c7c96150b2b685a98f89fbd299bcd5c83d3b5d8cbf09aef89237af8ecb8.md`)

## Original task

Запусти новый автономный цикл I-02.a–c для NextORM #423 в /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Точный кандидат — 41feda38462087ec35020184c3c845f0edf8b0cd. Область — 18 строк I-02.a–c для PostgreSQL, SQL Server, SQLite, MySQL, MariaDB и ClickHouse из .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md.

Сначала проверь переносимость доказательств по каждой строке: для I-02.a–b возьми принятые шаги 5–10 по ссылкам из матрицы и поздние принятые истории I-06, где они подтверждают тот же сценарий; для I-02.c — S13-03 принятого шага 13. Привяжи к кандидату существенные входы: выбранные диалект и каталог, маппинг, предыдущий и целевой снимки, выпущенный SQL. Само совпадение провайдера или итоговой схемы не доказывает выбор правильной истории.

Для оставшихся пробелов разрешаю по одному офлайн-сценарию на провайдер, только с нужными стадиями. Используй два изолированных каталога: целевой пустой и контрольный с валидной историей того же диалекта для другой модели. Целевая нешардированная модель — i02_items(id с CLR-типом int и эффективным NOT NULL); для v2 добавь note с CLR-типом string? без DEFAULT. SQL-типы и настройки таблицы выбирает штатный диалект.

Независимый CHECK подтверждает:
- I-02.a: в пустом целевом каталоге появляется одна полная пара Initial SQL/снимок только для целевой модели; контрольная история не используется и не меняется.
- I-02.b: от сохранённого снимка Initial выпускается ровно одна следующая пара SQL/снимок: единственное изменение схемы — добавление nullable note. Initial остаётся побайтно прежним.
- I-02.c: повтор с тем же эффективным маппингом выпускает 0 SQL и 0 снимков; список и хеши файлов истории не меняются.

Сохрани команды, хеши входов и артефактов, списки и хеши обоих каталогов до и после проверяемых стадий. До выхода из CHECK подготовь 18 записей с результатами и первичными ссылками; в ACT опубликуй их с указанием, где доказательства перенесены, а где был новый прогон. При пробеле или расхождении зафиксируй точную строку и недостающий факт.

Разрешаю изолированные проекты, сборки и истории под /tmp/opencode. До первого restore или build проверь изоляцию выходов всех зависимостей; перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. Без запуска БД или goose, правок продукта и существующих тестов, staging, коммита, push и merge. I-02.d вне цикла. #423 не закрывать. 

## PLAN record

### r1

{"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-167a5c7c96150b2b685a98f89fbd299bcd5c83d3b5d8cbf09aef89237af8ecb8.md","sha256":"167a5c7c96150b2b685a98f89fbd299bcd5c83d3b5d8cbf09aef89237af8ecb8"}

## Approval record

`not applicable: autonomous mode`

## DO result

{"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-06f4746764d5c01b6a132d8be15f209c9d0c599b46ab981be3b5cd90c06f0f73.md","sha256":"06f4746764d5c01b6a132d8be15f209c9d0c599b46ab981be3b5cd90c06f0f73"}

Кандидат заморожен по `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/candidate.sha256`. Точный отчёт сессии DO: {"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-8b9855a99746a23e4e574244cb1ff550a61a9dc372fd8b1b10ed15a456d3cb34.md","sha256":"8b9855a99746a23e4e574244cb1ff550a61a9dc372fd8b1b10ed15a456d3cb34"}

## CHECK record

{"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-ebd5e2ccfd657126dd1c62c4ca18890c3f3574f1e24044d8df91041b3428ae9f.md","sha256":"ebd5e2ccfd657126dd1c62c4ca18890c3f3574f1e24044d8df91041b3428ae9f"}

`not accepted`: 17/18; `U-B` (SQL Server / I-02.b) — `unverified`. Назначен один ограниченный офлайн-досбор без новой попытки: установить применимость правила или настройки nullability к выпущенному SQL либо зафиксировать, что настройка не задана. Без запуска БД/goose, повторов и изменений кандидата.

Досбор `U-B` выполнен (1 строка, SQL Server / I-02.b): `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/regather/U-B.md`. Установлено условное правило, настройка сценария не задана. Ожидается независимая оценка; единственный досбор использован.

Повторный CHECK: {"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-552f57dfd0dccb77420e25b25aa7f3458ddc1fa02f5cba42c87f42158a8cd25a.md","sha256":"552f57dfd0dccb77420e25b25aa7f3458ddc1fa02f5cba42c87f42158a8cd25a"}

`not accepted`, 17/18. `U-B / SQL Server / I-02.b` остаётся `unverified`: нет свидетельства о применимой настройке сессии или базы для выпущенного DDL. Единственный досбор исчерпан; продуктовый дефект не установлен. CHECK остаётся открыт; возобновление только при авторизованном сообщении о появлении свидетельства для этого сценария.

Авторизованная проверка SQL Server / I-02.b: хеши сверены (`.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/identity-before.log`). Единственный временный контейнер создан и удалён (remove exit 0). Readiness завершилась до запуска DDL: 6 таймаутов подключения, затем 2 отказа входа `sa`; предохранитель завершил запуск с exit 125 (`.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/ready.log`, `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/run.log`, `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/cleanup.log`). БД не создана, наблюдение `is_nullable` не получено. CHECK остаётся открыт, новый контейнер не запускался.

Целевая проверка SQL Server / I-02.b выполнена в отдельно разрешённом контексте: sqlcmd exit 0; `is_nullable=1` при `ANSI_NULL_DFLT_ON ON`; контейнер удалён, exit 0. `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-be33a7a5/check-brief.md`, `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-be33a7a5/run.log`. CHECK открыт до независимой оценки.

Финальный CHECK: {"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3.md","sha256":"da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3"}

## ACT record

`completed; outcome: accepted`

Исход независимого CHECK: `accepted`; подтверждены 18/18 строк для `41feda38462087ec35020184c3c845f0edf8b0cd`. Полный исходный отчёт: {"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3.md","sha256":"da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3"}. Все критерии CHECK подтверждены; публикация комплекта выполнена ниже. Переносов исторических результатов нет.

### Итоговые 18 записей

Пути в таблице относительно `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/`. Числа — новые SQL-файлы / снимки в целевом каталоге. Источник всех строк — новый офлайн-прогон соответствующего провайдера; **только для SQL Server / I-02.b** использовано также прямое наблюдение в БД. Исторических переносов нет.

| Провайдер | Строка | SQL/снимки | Статус | Первичное свидетельство |
|---|---|---:|---|---|
| PostgreSQL | I-02.a | 1/1 | `met` | `Postgres.log:2–5` — Initial для `public.i02_items` |
| PostgreSQL | I-02.b | 1/1 | `met` | `Postgres.log:6–8` — добавлен только `note text`, Initial неизменен |
| PostgreSQL | I-02.c | 0/0 | `met` | `Postgres.log:9–11` — списки и хеши совпали |
| SQL Server | I-02.a | 1/1 | `met` | `SqlServer.log:2–5` — Initial для `dbo.i02_items` |
| SQL Server | I-02.b | 1/1 | `met` | `SqlServer.log:6–8` — версия 2, Initial неизменен; `recovery-be33a7a5/batch.sql:12–18`, `sqlcmd.log:2–3` в том же каталоге проверки — у добавленного `note` значение `is_nullable=1` |
| SQL Server | I-02.c | 0/0 | `met` | `SqlServer.log:9–11` — списки и хеши совпали |
| SQLite | I-02.a | 1/1 | `met` | `Sqlite.log:2–5` — Initial для `main.i02_items` |
| SQLite | I-02.b | 1/1 | `met` | `Sqlite.log:6–8` — добавлен только `note TEXT`, Initial неизменен |
| SQLite | I-02.c | 0/0 | `met` | `Sqlite.log:9–11` — списки и хеши совпали |
| MySQL | I-02.a | 1/1 | `met` | `MySql.log:2–5` — Initial для `i02_items` |
| MySQL | I-02.b | 1/1 | `met` | `MySql.log:6–8` — добавлен только `note text`, Initial неизменен |
| MySQL | I-02.c | 0/0 | `met` | `MySql.log:9–11` — списки и хеши совпали |
| MariaDB | I-02.a | 1/1 | `met` | `MariaDb.log:2–5` — Initial для `i02_items`, отдельная контрольная история |
| MariaDB | I-02.b | 1/1 | `met` | `MariaDb.log:6–8` — добавлен только `note text`, собственный снимок MariaDB |
| MariaDB | I-02.c | 0/0 | `met` | `MariaDb.log:9–11` — списки и хеши совпали |
| ClickHouse | I-02.a | 1/1 | `met` | `ClickHouse.log:2–5` — Initial с `id Int32`, таблица `MergeTree` |
| ClickHouse | I-02.b | 1/1 | `met` | `ClickHouse.log:6–8` — добавлен только `note Nullable(String)`, Initial неизменен |
| ClickHouse | I-02.c | 0/0 | `met` | `ClickHouse.log:9–11` — списки и хеши совпали |

### Матрица критериев

| ID | Статус | Основание |
|---|---|---|
| `U-A` | `met` | 6/6. При существующей контрольной версии 1 генератор вернул версию 1 и CREATE только для целевой модели. Контрольные файлы не изменились. Это проверка выбора истории, не трассировка всех чтений. |
| `U-B` | `met` | 6/6. Из сохранённого Initial получена одна пара версии 2; единственная дельта — nullable `note` без DEFAULT. Хеши обоих файлов Initial сохранились. Для SQL Server применимость установлена каталогом БД, а не предположением о настройке. |
| `U-C` | `met` | 6/6. Повтор V2 дал 0/0; списки и хеши файлов обоих каталогов до и после совпали. |
| `D-TRANSFER` | `met` | `transfer.md:7–24`: 18 решений о переносимости. Несовпадающие исторические сценарии не засчитаны. |
| `D-OFFLINE` | `met` | По одному офлайн-сценарию генерации на провайдер, 6/6 с `exit=0`. Отдельно разрешённая проверка SQL Server применила готовые файлы, не повторяя генерацию (`status`, §CHECK record; `recovery-be33a7a5/run.log:5–13`). |
| `D-EVIDENCE` | `met` | Команды, входы, пары и хеши обоих каталогов сохранены. `recovery-be33a7a5/inputs.sha256:1–5` связывает исходные SQL и снимок с пакетом проверки; `batch.sql` и `sqlcmd.log` связывают настройку с наблюдением. |
| `D-REPORT` | `met` на выходе CHECK | Готовы ровно 18 записей с первичными ссылками и происхождением. Публикация этого комплекта ещё не выполнена и остаётся обязанностью ACT. |

**Предел:** SQL Server / I-02.b принято только для сессии с явно установленным `ANSI_NULL_DFLT_ON ON`; это не гарантия генератора при иных настройках. Предыдущий инфраструктурный отказ до DDL не засчитан как продуктовый отказ. Остальные 17 строк не повторялись; I-02.d вне области. Продукт и тесты не менялись; действий Git нет; #423 остаётся открыт.

**Передача:** обязательная независимая ретроспектива по записанным материалам. После записи её исходного отчёта — завершить ACT; новых прогонов не требуется.

## Lessons learned

{"path":".pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-4af7033b51246dcecef364c120274dbaddc23c1788f7ce8a6b2e0fd573dd2359.md","sha256":"4af7033b51246dcecef364c120274dbaddc23c1788f7ce8a6b2e0fd573dd2359"}

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/status/sf-run_00mxalshwk_0658de945a94-1.md` → открытая запись PLAN.
- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-167a5c7c96150b2b685a98f89fbd299bcd5c83d3b5d8cbf09aef89237af8ecb8.md` → закреплённый исходный отчёт PLAN.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/` → манифест, оценка переноса и первичные офлайн-доказательства.
- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-06f4746764d5c01b6a132d8be15f209c9d0c599b46ab981be3b5cd90c06f0f73.md` → закреплённый исходный отчёт DO.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-8b9855a99746a23e4e574244cb1ff550a61a9dc372fd8b1b10ed15a456d3cb34.md` → закреплённый отчёт сессии DO.
- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-ebd5e2ccfd657126dd1c62c4ca18890c3f3574f1e24044d8df91041b3428ae9f.md` → закреплённый исходный отчёт CHECK.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/regather/` → досбор по U-B и пакет повторного CHECK.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-552f57dfd0dccb77420e25b25aa7f3458ddc1fa02f5cba42c87f42158a8cd25a.md` → закреплённый отчёт повторного CHECK.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/` → протокол авторизованной проверки и диагностика WSLC.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-be33a7a5/` → первичные логи, хеши и пакет целевой проверки U-B.

- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3.md` → исходный принятый CHECK.
- `.pdca/sf-run_00mxalshwk_0658de945a94/rv1/retrospective-brief.md` → вход независимой ретроспективы.

## Git state

status path: `.pdca/status/sf-run_00mxalshwk_0658de945a94-1.md` — created this cycle · untracked (durable on disk, not committed). Baseline не предоставлен; атрибуция прочих изменений неизвестна. Изменений продукта нет; записи PLAN не индексировались, коммит не разрешён.

## Progress log

2026-12-05T16:09:22Z | PLAN | revision 1 | attempt 1 | PLAN готов и записан; DO не начат | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-167a5c7c96150b2b685a98f89fbd299bcd5c83d3b5d8cbf09aef89237af8ecb8.md
2026-12-05T16:09:58Z | DO | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/baseline.json
2026-12-05T16:19:19Z | DO | revision 1 | attempt 1 | Кандидат заморожен; готов к CHECK | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/candidate.sha256
2026-12-05T16:21:43Z | CHECK | revision 1 | attempt 1 | CHECK not accepted: 17/18; запрошен ограниченный досбор U-B без новой попытки | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-ebd5e2ccfd657126dd1c62c4ca18890c3f3574f1e24044d8df91041b3428ae9f.md:42–44
2026-12-05T16:23:23Z | CHECK | revision 1 | attempt 1 | Досбор U-B записан; повторная оценка ожидается | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/regather/U-B.md
2026-12-05T16:24:40Z | CHECK | revision 1 | attempt 1 | Повторный CHECK not accepted: 17/18; U-B открыт, досбор исчерпан | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-552f57dfd0dccb77420e25b25aa7f3458ddc1fa02f5cba42c87f42158a8cd25a.md:17–19
2026-12-05T16:37:48Z | CHECK | revision 1 | attempt 1 | Возобновление заблокировано до DDL: SQL Server login failed | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-f2aa3af3/ready.log
2026-12-05T17:05:57Z | CHECK | revision 1 | attempt 1 | Получено разрешённое свидетельство U-B; ожидается независимая оценка | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/attempts/n1/recovery-be33a7a5/sqlcmd.log
2026-12-05T17:07:57Z | CHECK | revision 1 | attempt 1 | accepted: 18/18 | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-da3b8c83b809649a6ab71fd99a9542ebf379fdc1eb3c87ca7a3778eda47c5db3.md
2026-12-05T17:07:57Z | ACT | revision 1 | attempt 1 | Комплект из 18 записей опубликован; ретроспектива ожидается | .pdca/status/sf-run_00mxalshwk_0658de945a94-1.md §ACT record
2026-12-05T17:08:25.287Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxalshwk_0658de945a94/rv1/report-4af7033b51246dcecef364c120274dbaddc23c1788f7ce8a6b2e0fd573dd2359.md
