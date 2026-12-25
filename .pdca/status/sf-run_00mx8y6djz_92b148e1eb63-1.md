# Cycle status: sf-run_00mx8y6djz_92b148e1eb63 / cycle 1

## Current state

- task: `sf-run_00mx8y6djz_92b148e1eb63` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `I06-BASE-COLUMN-NAMES в NextORM #423, включая три миграции PostgreSQL и сохранение принятой базы` · status path: `.pdca/status/sf-run_00mx8y6djz_92b148e1eb63-1.md`
- goal: `Исправить потерю явных имён унаследованных колонок и подтвердить результат регрессией и штатной историей миграций` — §PLAN record и §Original task авторитетны.
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `исходное задание пользователя в §Original task` · context refs: `§PLAN record r1, раздел «Опорные факты»`
- criteria: `I06-RED, I06-CAUSE, I06-FIX, I06-FIXTURE, I06-HISTORY, I06-PRESERVE` — точный текст в §PLAN record `r1`, раздел «Приёмка»

## Original task

Запусти новый автономный цикл NextORM #423 в worktree issue-423-softfactory для исправления I06-BASE-COLUMN-NAMES. Возьми сохранённое офлайн-воспроизведение из run_00mx8wurjq_d387aca7ddde и существующий тест tests/nextorm.postgres.tests/Metadata/PostgresInheritedColumnMigrationTests.cs. Перед каждой сборкой проверь MemAvailable ≥ 2621440 kB; собирай только нужный тестовый проект, без параллельных сборок. Сначала подтверди, что тест компилируется и падает именно на несовпадении имён. Затем установи причину потери явных имён унаследованных свойств, внеси точечную правку реализации и подтверди, что тест проходит. Сохрани поведение маппингов без явных имён и с намеренно заданным регистром. Сверь хеши неизменной фикстуры tools/i06-postgres-history/ по fixture-inputs.sha256 из run_00mx8uvyw9_6e9df8da0cbd. Штатно сгенерируй Initial для public.i06_initial (id integer PRIMARY KEY, note text NULL, code integer NOT NULL), v2 для public.i06_added с теми же колонками и v3 с extra_note text NULL и extra_code integer NOT NULL без DEFAULT на пустой i06_added. Независимый CHECK должен применить все три версии штатным Goose и сверить после каждой точные имена с учётом регистра, типы, NULL/NOT NULL и отсутствие незаданных DEFAULT. Разрешаю создать и удалить отдельный временный контейнер PostgreSQL в WSLC только для этой проверки. Сохрани принятую базу. Без коммита, push и merge. #423 не закрывать.

## PLAN record

### r1

`{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-ba368bdc8797089e87eedce40a7c26126c7918cc8be14e4f0b84f7747eebf6e4.md","sha256":"ba368bdc8797089e87eedce40a7c26126c7918cc8be14e4f0b84f7747eebf6e4"}`

## Approval record

`not applicable: autonomous mode`

## DO result

`{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-98796b47c91742b76c24c112a8a7badc8cf2dbf1b1c7e21b04ef844b82955569.md","sha256":"98796b47c91742b76c24c112a8a7badc8cf2dbf1b1c7e21b04ef844b82955569"}`

Режим: backward-compatible; изменение существующих тестов не разрешено и не выполнялось. База тестов: `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/baseline.sha256`. Кандидат реализован и зафиксирован. Точный исходный ответ DO: `{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-96ca3853b912045f9fc2f301efb17062678b3b5b8b313c614a02d4dde0802e71.md","sha256":"96ca3853b912045f9fc2f301efb17062678b3b5b8b313c614a02d4dde0802e71"}`.

## CHECK record

`{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-e38e2ca84b8fbd986dc8f466558beca61b4287881e998c2dd95e708dbedff0f6.md","sha256":"e38e2ca84b8fbd986dc8f466558beca61b4287881e998c2dd95e708dbedff0f6"}`

Назначен один объединённый re-gather на том же кандидате по I06-HISTORY, I06-CAUSE и I06-PRESERVE; запрошено независимое наблюдение scout. Это сбор доказательств, не исправление; N=1, r=1, n=1/3 и история дефектов сохранены.

### Re-gather: N=1, r=1, n=1/3, тот же кандидат

Исходный запрос CHECK: `{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-e38e2ca84b8fbd986dc8f466558beca61b4287881e998c2dd95e708dbedff0f6.md","sha256":"e38e2ca84b8fbd986dc8f466558beca61b4287881e998c2dd95e708dbedff0f6"}`. Независимое наблюдение scout: `{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-7216243fe40c0a83ed8a02dc5d22e1321b55eb62296ac28b613bda29f938d963.md","sha256":"7216243fe40c0a83ed8a02dc5d22e1321b55eb62296ac28b613bda29f938d963"}`.

- **I06-HISTORY:** Goose v3.26.0, PostgreSQL 17.12 в отдельном WSLC-контейнере. `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/live.log`: exit 0, версии 1/2/3 — каждая exit 0; 6/6 артефактов по хешам до и после; удаление проверочного контейнера exit 0. `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/catalog-{1,2,3}.tsv` и `versions-{1,2,3}.txt` — полные наблюдения обеих таблиц; `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/schema-compare.log`: exit 0, 3/3 состояний (3/6/8 колонок), точные имена, типы, nullable, PK и DEFAULT, 0 расхождений, 0 строк непосредственно перед v3 (`pre-v3-count.txt`).
- **I06-CAUSE:** scout, строки 9–15, проследил сохранение явного имени при построении метаданных, повторный поиск по DeclaringType, сравнение PropertyInfo, fallback к CLR-имени и новую локальную ветвь. Граница наблюдения: конкретное неравенство двух runtime экземпляров PropertyInfo отдельно не измерено (строка 36); исходный красный результат сохранён. CHECK просил наблюдение с file:line, а не повтор тестов или сборку.
- **I06-PRESERVE:** scout, строки 17–23: оба типа P‑02 декларируют свойства непосредственно; для них предикат DeclaringType != type ложен, используется прежняя ветвь. Исторический compare.log (по ссылке scout) фиксирует эквивалентный Initial и 0 новых миграций; условие для повторной проверки отсутствует, новый запуск P‑02 не выполнялся. `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/preservation.log`: замороженный scope-манифест 4001/4001, P‑02 6/6; при обращении нашей единственной правки в памяти хеш ранее изменённого файла совпал с предрабочим, необъяснённых изменений защищённых файлов не осталось. Scout отдельно записал отказ shell для запроса истории (строка 38); атрибуция сторонней правки не требовалась, так как нет остаточного отличия от baseline.

Остальные три критерия имеют ранее записанные evidence. Новых сборок, продуктовых правок, попыток или ревизий не было. Вердикт принадлежит CHECK.

### Повторный CHECK — accepted

`{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-f6cd9e3a314add6681e70c5e37b97f8570ce77cb590f65fc0367b5ea280efad0.md","sha256":"f6cd9e3a314add6681e70c5e37b97f8570ce77cb590f65fc0367b5ea280efad0"}`

## ACT record

`completed; outcome: accepted`

Исход CHECK → ACT: `accepted` — I06-BASE-COLUMN-NAMES принят по всем шести критериям: I06-RED, I06-CAUSE, I06-FIX, I06-FIXTURE, I06-HISTORY, I06-PRESERVE. Обязательных незакрытых требований нет. Точный источник: `{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-f6cd9e3a314add6681e70c5e37b97f8570ce77cb590f65fc0367b5ea280efad0.md","sha256":"f6cd9e3a314add6681e70c5e37b97f8570ce77cb590f65fc0367b5ea280efad0"}`.

Принятый кандидат — незакоммиченное состояние HEAD `d6772f44d1245392bdef59b8d4b6ab6970efc7cf` по `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/candidate.sha256`. До правки один тест упал на имени, после правки тот же тест прошёл и проект дал 2018/2018; см. `red-test.log`, `green-target.log`, `green-project.log` под `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/`. Фикстура 2/2 (`fixture-inputs.log`); 3/3 штатные миграции Goose подтверждены на PostgreSQL без расхождений, перед v3 0 строк, временный контейнер удалён (`.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/live.log`, `schema-compare.log`). Принятая база сохранена (`.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/preservation.log`).

Границы из CHECK: равенство конкретных runtime-экземпляров PropertyInfo отдельно не измерялось; P‑02 принят по неизменности исполняемой ветви и историческому результату, не по новому запуску. Приёмка относится только к I06 и не закрывает #423. Кандидат и доказательства оставить на месте; commit, push и merge не предусмотрены. Следующий шаг — независимая ретроспектива и запись её точного источника перед завершением ACT; новых проверок и работ по продукту нет.

## Lessons learned

{"path":".pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-3adb4d3fa2b9907631d095403773bd6282d99dd4ec87d781e63dff30ca7369ae.md","sha256":"3adb4d3fa2b9907631d095403773bd6282d99dd4ec87d781e63dff30ca7369ae"}

## Revision history

`none`

## Defect history

I06-BASE-COLUMN-NAMES | r1/n1 | 1 | `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/red-test.log`, `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/green-target.log` | воспроизведено до правки; после правки в DO не наблюдалось; эскалации не было

## Changed files

- `.pdca/status/sf-run_00mx8y6djz_92b148e1eb63-1.md` → создана запись PLAN.
- Закреплённый оригинал PLAN → точная ссылка в §PLAN record `r1`. 
- `src/nextorm.postgres/Migrations/PostgresMigrationSchema.cs` → сохранение унаследованных имён в PostgreSQL migration projection.
- `.pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/` → baseline, кандидат, логи и штатная история.

## Git state

status path: `.pdca/status/sf-run_00mx8y6djz_92b148e1eb63-1.md` — created this cycle · untracked (durable on disk, not committed). Входной HEAD указан в PLAN; отдельный Git baseline не предоставлен, принадлежность предшествующих изменений этому циклу не установлена. Коммит не разрешён. `src/nextorm.postgres/Migrations/PostgresMigrationSchema.cs` — отслеживается, был изменён до цикла, добавлена только точечная DO-правка, ничего не индексировалось.

## Progress log

2026-12-04T12:23:44Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1
2026-12-04T12:24:58Z | DO | revision 1 | attempt 1 | DO started | §PLAN record r1
2026-12-04T12:31:52Z | DO | revision 1 | attempt 1 | I06-BASE-COLUMN-NAMES: expected-negative, 1/1; применён 1 фикс, затем green 1/1 | .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/red-test.log; .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/green-target.log
2026-12-04T12:31:52Z | DO | revision 1 | attempt 1 | кандидат зафиксирован; ожидается независимый CHECK | §DO result
2026-12-04T12:33:37Z | CHECK | revision 1 | attempt 1 | CHECK not accepted; назначен re-gather без новой попытки | §CHECK record
2026-12-04T12:40:06Z | CHECK | revision 1 | attempt 1 | объединённый re-gather записан; вердикт ожидается | .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/live.log; .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/schema-compare.log; .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/attempts/n1/regather/preservation.log; §CHECK record
2026-12-04T12:41:56Z | CHECK | revision 1 | attempt 1 | повторный CHECK: accepted, 6/6 | .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-f6cd9e3a314add6681e70c5e37b97f8570ce77cb590f65fc0367b5ea280efad0.md
2026-12-04T12:41:56Z | ACT | revision 1 | attempt 1 | CHECK → ACT; запись открыта до ретроспективы | §ACT record
2026-12-04T12:42:23.669Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mx8y6djz_92b148e1eb63/rv1/report-3adb4d3fa2b9907631d095403773bd6282d99dd4ec87d781e63dff30ca7369ae.md
