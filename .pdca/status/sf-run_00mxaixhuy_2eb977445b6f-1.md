# Cycle status: sf-run_00mxaixhuy_2eb977445b6f / cycle 1

## Current state

- task: `sf-run_00mxaixhuy_2eb977445b6f` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `ClickHouse, I-06.a–f, три версии миграции` · status path: `.pdca/status/sf-run_00mxaixhuy_2eb977445b6f-1.md`
- goal: `Шесть независимо оценённых статусов готовности доказательств для кандидата 41feda38462087ec35020184c3c845f0edf8b0cd со ссылками на первичные доказательства` — исходные формулировки в §PLAN record и §Original task
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `запрос пользователя для NextORM #423` · context refs: `.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/` (evidence_root)
- criteria: `I06-01–I06-05` — точный текст в §PLAN record `r1`

## Original task

Запусти новый автономный цикл I-06.a–f на ClickHouse для NextORM #423 в /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Точный кандидат — 41feda38462087ec35020184c3c845f0edf8b0cd. Возьми шесть строк ClickHouse из .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md и принятую фикстуру из .pdca/status/sf-run_00mx99h7h9_f8c1c072a33d-1.md. Сверь три исходных файла фикстуры по fixture-source.sha256 из run_00mx96p6l0_928e4b2ed76b.

Сначала сопоставь сохранённые входы, сборки и применённую историю с 41feda3. Если применимость доказательств подтверждается для всех шести строк, передай её независимому CHECK без нового прогона. Иначе разрешаю один сквозной прогон принятой фикстуры на ClickHouse 25.8.33.6:
- Initial создаёт i06_initial(id Int32, note Nullable(String), code Int32).
- v2 создаёт i06_added с теми же колонками.
- v3 добавляет к пустой i06_added extra_note Nullable(String) и extra_code Int32.
Сохрани маппинг RowNumber → id Int32. Подтверди, что снимки не отмечают id как ключ, а оба CREATE используют MergeTree ORDER BY (). Сгенерированный SQL вручную не правь.

Независимый CHECK должен связать три пары SQL/снимок и применённую историю с точным кандидатом. Подтверди 17/17 наблюдений каталога после трёх версий: имена, типы, Nullable и отсутствие явных DEFAULT, а также MergeTree и пустой ключ сортировки обеих таблиц. Непосредственно перед v3 должно быть 0 строк в i06_added. Для нового прогона сохрани точный вызов генератора, хеши входов и сборок, хеши всех шести файлов до и после применения. В CHECK оцени готовность доказательств по каждой строке; в ACT опубликуй шесть статусов со ссылками на первичные доказательства.

Разрешаю один временный контейнер ClickHouse в WSLC и изолированные файлы под /tmp/opencode. До первого restore проверь изоляцию выходов всех зависимостей; перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. Для restore задай таймаут оболочки не менее 120 секунд. При расхождении сохрани минимальное воспроизведение. Без правок продукта, существующих тестов и БД, staging, коммита, push и merge. I-06.g вне этого цикла. #423 не закрывать.

## PLAN record

### r1

`{"path":".pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-037dd76ab3e927c86868dea176ce6b53295246196ca4e959799af11ed96c34a9.md","sha256":"037dd76ab3e927c86868dea176ce6b53295246196ca4e959799af11ed96c34a9"}`

## Approval record

`not applicable: autonomous mode`

## DO result

Кандидат 41feda38462087ec35020184c3c845f0edf8b0cd заморожен с `.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate.sha256`; готов к независимому CHECK.

Исходный отчёт DO: `{"path": ".pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-3a824542543be3b95d8dd1ca740081d680624a7dc70b026febac7b24ffe6763f.md", "sha256": "3a824542543be3b95d8dd1ca740081d680624a7dc70b026febac7b24ffe6763f"}`. Режим backward-compatible, без разрешения менять продукт и существующие тесты; снимок до работы `.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/pre-work.sha256`, сравнение `.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/preservation.log`.

## CHECK record

`{"path": ".pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-f213ca7a756e84535f3e77ec13b0f355d84bebc8340b605307dbd357302f6fbc.md", "sha256": "f213ca7a756e84535f3e77ec13b0f355d84bebc8340b605307dbd357302f6fbc"}`

## ACT record

`completed; outcome: accepted`

Исход независимого CHECK: `accepted` для `41feda38462087ec35020184c3c845f0edf8b0cd`, ClickHouse I-06.a–f. I06-01–I06-04 подтверждены; независимая оценка I06-05 записана в CHECK, публикация — ниже.

| Строка | Статус | Проверенное состояние | Первичное доказательство |
|---|---|---|---|
| I-06.a | `met` | `00001_initial`: `i06_initial.note` — `Nullable(String)`, без явного DEFAULT | [00001_initial.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00001_initial.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00001_initial.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L30-L38) |
| I-06.b | `met` | `00001_initial`: `i06_initial.id` и `code` — обязательные `Int32`, без явного DEFAULT | [00001_initial.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00001_initial.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00001_initial.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L30-L38) |
| I-06.c | `met` | `00002_added`: во второй таблице `i06_added.note` — `Nullable(String)`, без явного DEFAULT | [00002_added.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00002_added.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00002_added.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L39-L50) |
| I-06.d | `met` | `00002_added`: `i06_added.id` и `code` — обязательные `Int32`, без явного DEFAULT | [00002_added.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00002_added.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00002_added.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L39-L50) |
| I-06.e | `met` | `00003_extended`: добавлен `extra_note Nullable(String)`, без явного DEFAULT | [00003_extended.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00003_extended.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00003_extended.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L54-L67) |
| I-06.f | `met` | `00003_extended`: в таблицу с **0 строк** добавлен обязательный `extra_code Int32`, без явного DEFAULT | [00003_extended.sql](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/sql/00003_extended.sql), [снимок](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate/snapshots/00003_extended.snapshot.json), [каталог](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log#L51-L67) |

Применены три исходных SQL (0/0/0); каталог 17/17, перед v3 — 0 строк, обе таблицы MergeTree с пустым ключом сортировки. Связь с кандидатом: [.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/applicability.log](../../.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/applicability.log) (552 совпавших входа, фикстура 3/3, файлы истории 6/6), [первичный журнал](../../.pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/regather/live.log). Новый прогон не потребовался.

Обязательных пробелов и расхождений нет. Результат ограничен принятой фикстурой, ClickHouse 25.8.33.6 и прямым применением через clickhouse-client: не подтверждает побайтовую идентичность DLL, Goose, непустую таблицу перед v3, другие провайдеры или I-06.g. Git-действий нет; #423 оставить открытым. Следующий шаг — независимая ретроспектива и запись её оригинала перед закрытием ACT.

## Lessons learned

{"path":".pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-fb8bf2849edbb9460fecea1a2b74fef2dfb8e622a011523752be2f4d6ff1c950.md","sha256":"fb8bf2849edbb9460fecea1a2b74fef2dfb8e622a011523752be2f4d6ff1c950"}

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/status/sf-run_00mxaixhuy_2eb977445b6f-1.md` → создана запись PLAN.
- §PLAN record `r1` → закреплён оригинал отчёта.

- `.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/` → сопоставление, контроль сохранности и отчёт DO.

- `.pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-f213ca7a756e84535f3e77ec13b0f355d84bebc8340b605307dbd357302f6fbc.md` → закреплён оригинал CHECK.

## Git state

status path: `.pdca/status/sf-run_00mxaixhuy_2eb977445b6f-1.md` — created this cycle · untracked (durable on disk, not committed). Git baseline не предоставлен; принадлежность иных изменений не установлена. Ничего не индексировалось.

## Progress log

2026-12-05T14:49:33Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1
2026-12-05T14:51:39Z | DO | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/attempts/n1/pre-work.sha256
2026-12-05T14:52:44Z | DO | revision 1 | attempt 1 | candidate frozen; CHECK pending | .pdca/sf-run_00mx99h7h9_f8c1c072a33d/rv1/attempts/n1/candidate.sha256
2026-12-05T14:55:03Z | CHECK | revision 1 | attempt 1 | accepted | .pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-f213ca7a756e84535f3e77ec13b0f355d84bebc8340b605307dbd357302f6fbc.md
2026-12-05T14:55:03Z | ACT | revision 1 | attempt 1 | CHECK → ACT; шесть статусов опубликованы, ожидается ретроспектива | §ACT record
2026-12-05T14:55:25.410Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxaixhuy_2eb977445b6f/rv1/report-fb8bf2849edbb9460fecea1a2b74fef2dfb8e622a011523752be2f4d6ff1c950.md
