# Cycle status: sf-run_00mx8vz6cy_27db883bbefd / cycle 1

## Current state

- task: `sf-run_00mx8vz6cy_27db883bbefd` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=2`
- scope: `NextORM #423: PostgreSQL I-06, одна сохранённая фикстура, две таблицы, три версии` · status path: `.pdca/status/sf-run_00mx8vz6cy_27db883bbefd-1.md`
- goal: `Сгенерировать Initial, v2 и v3 из сохранённой фикстуры и независимо подтвердить каждое состояние PostgreSQL` — точные требования в §PLAN record и §Original task.
- phase: `ACT` · record: `completed` · outcome: `incomplete`
- source: `задание пользователя, переданное Soft Factory` · context refs: `nextorm-pdca; предшествующий run_00mx8uvyw9_6e9df8da0cbd; evidence_root .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1`
- criteria: `I06-INPUT, I06-MEM, I06-HISTORY, I06-INITIAL, I06-V2, I06-V3, I06-DEFAULT, I06-BASE` — точный текст в §PLAN record `r1`, источник `plan_ref`.
- DO → ACT: исправление в пределах r1 недоступно; ожидается независимая ретроспектива.

## Original task

Запусти новый автономный цикл NextORM #423 в worktree issue-423-softfactory для PostgreSQL I-06. Используй сохранённые исходники tools/i06-postgres-history/ из завершённого run_00mx8uvyw9_6e9df8da0cbd и сверь их с fixture-inputs.sha256 того запуска. Непосредственно перед сборкой проверь MemAvailable ≥ 2621440 kB. Собери фикстуру и сгенерируй три версии: Initial создаёт public.i06_initial (id integer PRIMARY KEY, note text NULL, code integer NOT NULL); v2 добавляет public.i06_added с теми же колонками; v3 добавляет в пустую i06_added колонки extra_note text NULL и extra_code integer NOT NULL без DEFAULT. В PLAN укажи, какие nullable-аннотации и явные настройки маппинга определяют каждую колонку; ранее принятые доказательства по конвертеру учти отдельно. Независимый CHECK должен применить все три версии штатным Goose и после каждой сверить в каталоге физические типы, NULL/NOT NULL и отсутствие незаданных DEFAULT. Разрешаю создать и удалить отдельный временный контейнер PostgreSQL в WSLC только для этой проверки. Сохрани принятую базу. Без коммита, push и merge. #423 не закрывать.

## PLAN record

### r1

plan_ref: `{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-e1b984d4c5998e0e1f1e9708b42dffb594794692112bfd2ee2b4c4d05be146a6.md","sha256":"e1b984d4c5998e0e1f1e9708b42dffb594794692112bfd2ee2b4c4d05be146a6"}`

## Approval record

`not applicable: autonomous mode`

## DO result

do_ref: `{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-978b12b618292c584985527f78fdc8e5572359de37e169b7c70d3b917fd692eb.md","sha256":"978b12b618292c584985527f78fdc8e5572359de37e169b7c70d3b917fd692eb"}`

Кандидат: `.pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/candidate.sha256`, SHA-256 манифеста `4e2fd91ca5c9f182cbc8866af224920840ff01ee97d162e94256c3d4498e91c1`. В `attempts/n1/history/` — 3 SQL и 3 снимка; исходники не изменены.

- `fixture-inputs.log`: exit 0, 2/2; `build.log`: exit 0, 4646572 kB перед сборкой, 0 warnings, 0 errors; `generate.log`: exit 0, версии 1–3.
- `baseline.log` и два `*-before.sha256`: снимок до сборки; `preservation.log` и `status-compare.log`: exit 0, 35/35 хешей совпали, HEAD и Git status неизменны. `prior-baseline.log`: exit 1, единственное расхождение — статус предыдущего цикла, завершённый в ACT после его исходного снимка; нового изменения этого статуса нет.
- Совместимость: backward-compatible по умолчанию, разрешений на изменение тестов или API нет; тесты и продукт не редактировались. База сравнения — указанный снимок, включая незакоммиченные файлы.
- Независимое применение Goose и каталожная сверка 3 состояний не запускались: это оставлено CHECK.

### n2 — blocked

do_ref: `{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-d98f73f1df33fdc8a5103206ecaf6bbe03be6cc8770409c6678a85c22ab6c581.md","sha256":"d98f73f1df33fdc8a5103206ecaf6bbe03be6cc8770409c6678a85c22ab6c581"}`

`.pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n2/scope.log`: сверка действующей базы exit 0 (35/35). Сохранённая фикстура уже объявляет `id`, `note`, `code`; изменение её маппинга нарушит I06-INPUT. Штатная проекция получает имя через `PostgresMigrationSchema.cs:28–33` и `DefaultEntityMetadataProvider.cs:36–45` и материализует его как quoted identifier (`PostgresMigrationSchema.cs:54–63`). Замороженный SQL n1 уже содержит неправильные имена до запуска Goose. Ручная правка SQL или каталога не является результатом штатной генерации. Изменение проекции либо провайдера метаданных затронет сохранённую реализацию, за пределами замороженного объёма. Точная причина расхождения разрешения унаследованных членов не доказана.

Правок продукта, фикстуры, тестов или SQL нет; сборка и повторный live CHECK не запускались. Исправлений применено 0. Нужен отдельно разрешённый продуктовый fix, затем новый штатный комплект из той же фикстуры и независимая проверка трёх состояний; I06-INITIAL, I06-V2 и I06-V3 остаются невыполненными на n1.

## CHECK record

check_ref: `{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-39619f8b56ca3f1f9277320cc7c11dfcbc314f8481bef60a9f3662ae24f6f2eb.md","sha256":"39619f8b56ca3f1f9277320cc7c11dfcbc314f8481bef60a9f3662ae24f6f2eb"}`

`not accepted` → однократный сбор доказательств по I06-HISTORY, I06-INITIAL, I06-V2, I06-V3, I06-DEFAULT, I06-BASE. Проверено 0/3 обязательных состояний; дефект реализации не установлен, внешний наблюдатель не запрошен.

Сбор доказательств завершён; вердикт ожидается. `.pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/regather/live.log`: exit 0, Goose 3.26.0/PostgreSQL 17.12, 3/3 версий, 3/6/8 колонок, 0 строк перед v3, удаление временного контейнера exit 0. Комплект 6/6 по хешам до и после. `schema-compare.log` фиксирует 15 расхождений точных имён: `Id`, `Note`, `Code` вместо `id`, `note`, `code`; остальные поля сравнения совпали для всех 17 наблюдений. `preserve-final.log`: HEAD/status и 35/35 содержательных хешей совпали; `issue.log`: exit 0, #423 OPEN. Все пути — под `.pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/regather`.

Повторный CHECK (кандидат n1): check_ref: `{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-30d2bf7f2e91dddf00dae7f6024476546ae2c33db6feacd527681c2d8c0f3f8d.md","sha256":"30d2bf7f2e91dddf00dae7f6024476546ae2c33db6feacd527681c2d8c0f3f8d"}`

`not accepted` → DO по I06-BASE-COLUMN-NAMES. 3/3 миграций применены; I06-INITIAL, I06-V2, I06-V3 не выполнены из-за физических имён базовых колонок. Причина не установлена. Объём правок не расширен.

CHECK n2: `not run` — DO не выпустил новый кандидат. Отчёты выше относятся к n1.

## ACT record

`completed; outcome: incomplete`

`incomplete` — DO → ACT, N=1/r1/n2. Согласно §DO result, n2 `do_ref`, штатная генерация выдаёт `"Id"`, `"Note"`, `"Code"` при неизменной проверенной фикстуре с `id`, `note`, `code`; исправление сохранённой реализации требует отдельного разрешения. Правка фикстуры нарушит I06-INPUT, ручная правка SQL подменит штатный результат. Точная первопричина не установлена.

На n1 сгенерированы и применены Goose три версии; сохранены каталожные данные и независимый отказ по I06-BASE-COLUMN-NAMES (§CHECK record). На n2 сохранность базы подтверждена: 35/35, exit 0 (`.pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n2/scope.log`); правок, сборки, нового кандидата и CHECK на n2 не было. Последнее наблюдение #423 — OPEN (`attempts/n1/regather/issue.log`). Зачёта цели и новой попытки нет.

Остаток: I06-INITIAL, I06-V2 и I06-V3 остаются невыполненными на n1. Для будущего продолжения нужно отдельно разрешённое исправление, штатная генерация из той же фикстуры и независимая проверка всех трёх версий, без изменения уже заданных критериев. Текущий следующий шаг — только независимая ретроспектива; ACT остаётся открытым до записи её оригинала.

## Lessons learned

{"path":".pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-e844890807be55af13a2f273e65c36c029ffcc8d4d84be2490bf72ea5a610e6b.md","sha256":"e844890807be55af13a2f273e65c36c029ffcc8d4d84be2490bf72ea5a610e6b"}

## Revision history

`none`

## Defect history

I06-BASE-COLUMN-NAMES | r1/n1 | 0 | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/regather/schema-compare.log; §CHECK record, повторный check_ref | первое подтверждение, рецидива после исправления нет; эскалация не требуется

## Changed files

- `.pdca/status/sf-run_00mx8vz6cy_27db883bbefd-1.md` → создана запись PLAN и записан результат DO.
- `attempts/n1/` под evidence_root → результат генерации, манифест и логи.
- `plan_ref` (§PLAN record `r1`) → сохранён оригинальный отчёт PLAN.

## Git state

status path: `.pdca/status/sf-run_00mx8vz6cy_27db883bbefd-1.md` — создан в этом цикле · untracked (durable on disk, not committed). Продуктовые файлы не менялись. Базовое состояние Git для этой записи не передано; существующие изменения не приписаны этому циклу.

## Progress log

2026-12-04T11:24:19Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1, plan_ref
2026-12-04T11:25:40Z | DO | revision 1 | attempt 1 | DO started | attempts/n1/baseline.log
2026-12-04T11:26:29Z | DO | revision 1 | attempt 1 | кандидат заморожен, CHECK ожидается | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/candidate.sha256
2026-12-04T11:28:00Z | CHECK | revision 1 | attempt 1 | CHECK: not accepted; 0/3 live | §CHECK record, check_ref
2026-12-04T11:28:00Z | DO | revision 1 | attempt 1 | CHECK → DO: однократный сбор доказательств, без новой попытки | §CHECK record, check_ref
2026-12-04T11:29:32Z | DO | revision 1 | attempt 1 | сбор доказательств завершён; 3/3 состояний, 15 расхождений имён | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n1/regather/schema-compare.log
2026-12-04T11:30:47Z | CHECK | revision 1 | attempt 1 | not accepted: I06-BASE-COLUMN-NAMES | §CHECK record, повторный check_ref
2026-12-04T11:30:47Z | DO | revision 1 | attempt 2 | CHECK → DO: попытка разрешена, не начата | §Defect history, I06-BASE-COLUMN-NAMES
2026-12-04T11:34:32Z | DO | revision 1 | attempt 2 | DO started: проверка допустимости исправления | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n2/scope.log
2026-12-04T11:34:32Z | DO | revision 1 | attempt 2 | blocked; правки не применены; DO → ACT | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/attempts/n2/scope.log
2026-12-04T11:35:10Z | ACT | revision 1 | attempt 2 | DO → ACT incomplete; ожидается ретроспектива | §DO result n2, do_ref
2026-12-04T11:35:38.618Z | ACT | revision 1 | attempt 2 | ACT completed (incomplete) | .pdca/sf-run_00mx8vz6cy_27db883bbefd/rv1/report-e844890807be55af13a2f273e65c36c029ffcc8d4d84be2490bf72ea5a610e6b.md
