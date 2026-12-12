# Cycle status: sf-run_00mx9dl8lk_3d5af5f17630 / cycle 1

## Current state

- task: `sf-run_00mx9dl8lk_3d5af5f17630` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `Исправление и независимая приёмка P‑02; последующие действия по #423 и P‑05 не считаются выполненными` · status path: `.pdca/status/sf-run_00mx9dl8lk_3d5af5f17630-1.md`
- goal: `Исправить потерю точности 12 и масштаба 2 в миграционной модели NextORM и добавить регрессионный тест` — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `Исходная задача из запроса Soft Factory, дословно ниже` · context refs: `#423`, `run_00mx9chh1b_7fbfc5088715`, `.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1`
- criteria: `P02-01–P02-07, P02-SCOPE` — точный текст в §PLAN record `r1`

## Original task

Запусти новый автономный цикл NextORM #423 для исправления P-02 в постоянном worktree /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Возьми принятый независимый CHECK run_00mx9chh1b_7fbfc5088715 и его неизменённый ScaffoldContext.cs (SHA-256 65f2c35ab3b75b2189b3395be91f01a14b53aaa7ee41322e742eafc4e11db68f). Фикстура: public.scaffold_amounts(id integer PRIMARY KEY, amount numeric(12,2) NOT NULL), без DEFAULT.

Найди, где миграционная модель NextORM теряет (12,2) из сгенерированного Column(TypeName = "numeric(12,2)"), и исправь причину. Разрешаю точечную правку NextORM и регрессионный тест. Сгенерированный маппинг и Scaffold не меняй; существующие принятые и пользовательские правки сохрани.

В PLAN закрепи критерии: регрессия воспроизводит потерю (12,2) до исправления и проходит после него; штатный Initial сохраняет numeric(12,2) NOT NULL без DEFAULT и в SQL, и в снимке; PostgreSQL после применения Initial подтверждает точность 12 и масштаб 2. Независимый CHECK сверяет неизменённый Scaffold-маппинг с отдельно заданной эквивалентной моделью на сохранённой истории Initial и подтверждает 0 новых SQL и 0 новых снимков. Контрольные случаи: numeric без точности и масштаба остаётся без них; принятый сценарий public.scaffold_items сохраняет нулевую дельту. Не засчитывай совпадение двух снимков, если оба потеряли (12,2).

Разрешаю отдельный временный PostgreSQL-контейнер в WSLC и изолированные файлы под /tmp/opencode. До первого restore проверь, что выходы всех зависимостей вынесены за пределы worktree; непосредственно перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. Без staging, коммита, push и merge. #423 не закрывать.
После приёмки этого исправления сверь P‑02 с исходным контрактом #423. Для P‑05 отдельно согласуй состав локального коммита, затем проведи независимый CHECK всей задачи на точном кандидате. 

## PLAN record

### r1

`{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-3809fded80a379c046bbef2b35667c185db921af43bb01e64d35e45383280ab3.md","sha256":"3809fded80a379c046bbef2b35667c185db921af43bb01e64d35e45383280ab3"}`

## Approval record

`not applicable: autonomous mode`

## DO result

Кандидат реализован и заморожен; независимая приёмка не проводилась. Отчёт DO: `{"path": ".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-25c55b931bb9cdcbfe14bfbb8851dfe7889fed7dd28353682119e8cd5fc4179e.md", "sha256": "25c55b931bb9cdcbfe14bfbb8851dfe7889fed7dd28353682119e8cd5fc4179e"}`. Backward-compatible: разрешён новый тест, изменения существующих тестов не разрешены. Исходные хеши: `.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/pre-work.txt`.

Точный исходный ответ DO: `{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-da9f6c5d0062687528e03078fe5dab38620b79d96d826e75f72bfa7fe7297648.md","sha256":"da9f6c5d0062687528e03078fe5dab38620b79d96d826e75f72bfa7fe7297648"}`.

## CHECK record

Исходный независимый CHECK: `{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-1ecb6532b20f316f391c045a665b7553daf0af206b8bf7227a32619672355b96.md","sha256":"1ecb6532b20f316f391c045a665b7553daf0af206b8bf7227a32619672355b96"}`.

Диспозиция: `not accepted`; CHECK → DO для одного объединённого сбора доказательств на неизменном кандидате, без новой попытки. Открыты `P02-03`, `P02-04`, `P02-05`, `P02-SCOPE`. Запрошено независимое наблюдение для `P02-04`, `P02-05`, `P02-SCOPE`.

Сбор завершён; материалы по четырём критериям: `.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/attempts/n1/regather/regather-report.md`. Повторный CHECK ещё не вынес решение.

Повторный независимый CHECK: `{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-6b4f210a8073923ebe04ad01d4c233aef2b2573f13aa9c88b7e0a589565aa11c.md","sha256":"6b4f210a8073923ebe04ad01d4c233aef2b2573f13aa9c88b7e0a589565aa11c"}`. Диспозиция: `not accepted`; CHECK остаётся открыт в Recovery. P02-01–P02-07 — `met`, P02-SCOPE — `unverified`: нет достоверного входного состояния `PostgresMigrationDiff.cs` или равноценного доказательства сохранности прежних правок. Один разрешённый сбор исчерпан. Возобновление при поступлении такого свидетельства; повторный сбор и переходы в DO, PLAN или ACT не разрешены.

Подтверждена изменившаяся доступность исходного blob для P02-SCOPE: `.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/attempts/n1/recovery-862ccc50/availability.md`. CHECK остаётся открыт; ожидается независимая оценка, без нового сбора.

Итоговый независимый CHECK после Recovery: `{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-0cdd00f68ccca2b1ddffe62a7fb28247755f2b800e9e6393b508dc0162b2b380.md","sha256":"0cdd00f68ccca2b1ddffe62a7fb28247755f2b800e9e6393b508dc0162b2b380"}`; `accepted`, CHECK → ACT.

## ACT record

`completed; outcome: accepted`

Исход: `accepted` в пределах P‑02 на замороженном кандидате (`.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/candidate.sha256`); источник вердикта: `{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-0cdd00f68ccca2b1ddffe62a7fb28247755f2b800e9e6393b508dc0162b2b380.md","sha256":"0cdd00f68ccca2b1ddffe62a7fb28247755f2b800e9e6393b508dc0162b2b380"}`. Все восемь обязательных критериев `met`, открытых пробелов и принятых исключений нет.

- P02-01: целевой тест до исправления упал из-за потери `(12,2)` (exit 1), после исправления 2019/2019 без пропусков (exit 0), `red-test.log`, `green-test.log`.
- P02-02/03/07: SQL и снимок штатного Initial сохраняют `numeric(12,2) NOT NULL` без DEFAULT; применение сохранённого SQL и запрос каталога дали 12/2 (оба exit 0), `amounts-initial/`, `attempts/n1/regather/live.log`.
- P02-04/05/06: Scaffold и отдельно объявленная модель на одной истории дают 0/0; plain numeric остаётся без модификатора; scaffold_items даёт 0/0. `amounts.log`, `green-test.log`, `control.log` и независимое наблюдение в `attempts/n1/regather/`.
- P02-SCOPE: неизменный Scaffold, сохранённые тесты и прежние правки подтверждены; Recovery закрыл пробел по `PostgresMigrationDiff.cs`, `attempts/n1/recovery-862ccc50/availability.md`. Все пути к evidence относительны `.pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1`.

ACT открыт до независимой ретроспективы. После ACT — отдельная сверка P‑02 с исходным контрактом #423; P‑05 не принят, состав локального коммита требует отдельного согласования, затем независимый CHECK всей задачи на точном кандидате. Никаких Git-действий в ACT, #423 не закрывать.

## Lessons learned

{"path":".pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-87bd2b369637b14ba3985f94f6856f61b5b98f20dce305b84173757e931c4d30.md","sha256":"87bd2b369637b14ba3985f94f6856f61b5b98f20dce305b84173757e931c4d30"}

## Revision history

`none`

## Defect history

P-02 | r1/n1 | 1 | `red-test.log`, `green-test.log` под evidence root | повторного проявления в unit suite не наблюдалось; эскалации нет

## Changed files

- `.pdca/status/sf-run_00mx9dl8lk_3d5af5f17630-1.md` → открытая запись PLAN.
- Точный оригинал PLAN закреплён в evidence root по ссылке в §PLAN record.

- `src/nextorm.postgres/Migrations/PostgresMigrationSchema.cs` и `src/nextorm.postgres/Migrations/PostgresMigrationDiff.cs` → точечный fix поверх существующих изменений.
- `tests/nextorm.postgres.tests/PostgresNumericMigrationTests.cs` → новый тест.

## Git state

- status path: `.pdca/status/sf-run_00mx9dl8lk_3d5af5f17630-1.md` — created this cycle · untracked (durable on disk, not committed).
- Git baseline не передан; HEAD при записи: `d6772f44d1245392bdef59b8d4b6ab6970efc7cf`. Принадлежность ранее существовавших изменений не установлена. Staging и коммит не выполнялись.

- Два файла миграций tracked, изменены в worktree поверх исходного состояния; новый тест untracked. Delta DO не индексировалась.

## Progress log

2026-12-04T19:34:04Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1
2026-12-04T19:42:03Z | DO | revision 1 | attempt 1 | DO started | pre-work.txt
2026-12-04T19:45:07Z | DO | revision 1 | attempt 1 | P-02: красный тест воспроизвёл потерю; применён один фикс, кандидат заморожен | §DO result; candidate.sha256
2026-12-04T19:47:07Z | CHECK | revision 1 | attempt 1 | not accepted; запрошен первый bounded re-gather без изменения кандидата и счётчиков | §CHECK record
2026-12-04T19:53:37Z | CHECK | revision 1 | attempt 1 | bounded re-gather завершён, повторный вердикт ожидается | .pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/attempts/n1/regather/regather-report.md
2026-12-04T19:55:00Z | CHECK | revision 1 | attempt 1 | повторный CHECK: not accepted, Recovery (P02-SCOPE) | .pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-6b4f210a8073923ebe04ad01d4c233aef2b2573f13aa9c88b7e0a589565aa11c.md
2026-12-05T05:59:17Z | CHECK | revision 1 | attempt 1 | Recovery: подтверждена доступность входного blob на том же кандидате | .pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/attempts/n1/recovery-862ccc50/availability.md
2026-12-05T06:00:58Z | CHECK | revision 1 | attempt 1 | accepted (P‑02), CHECK → ACT | §CHECK record
2026-12-05T06:00:58Z | ACT | revision 1 | attempt 1 | запись открыта, ретроспектива ожидается | §ACT record
2026-12-05T06:01:31.698Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mx9dl8lk_3d5af5f17630/rv1/report-87bd2b369637b14ba3985f94f6856f61b5b98f20dce305b84173757e931c4d30.md
