# Cycle status: sf-run_00mxalc8nr_a50c87ee54e2 / cycle 1

## Current state

- task: `sf-run_00mxalc8nr_a50c87ee54e2` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: `18 строк I-01.a–c по шести провайдерам для кандидата 41feda38462087ec35020184c3c845f0edf8b0cd` · status path: `.pdca/status/sf-run_00mxalc8nr_a50c87ee54e2-1.md`
- goal: опубликовать в ACT 18 решений независимого CHECK с первичными ссылками — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `исходная задача NextORM #423` · context refs: §Original task; evidence root `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1`
- criteria: `I-01.a–c, R-01–R-03` — точный текст в §PLAN record `r1` по закреплённой ссылке

## Original task

Запусти новый автономный цикл I-01.a–c для NextORM #423 в /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Точный кандидат — 41feda38462087ec35020184c3c845f0edf8b0cd. Область — 18 строк I-01.a–c для PostgreSQL, SQL Server, SQLite, MySQL, MariaDB и ClickHouse из .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md.

Возьми принятую фикстуру шага 13: S13-01/02 и regather-providers-1.log в .pdca/sf-run_00mx4srknc_2774d23448ca-step-13/rv1/. Дополнительный источник для I-01.c — независимый CHECK r2 и таблица ACT в .pdca/status/sf-run_00mxajefiw_e28edd4c4843-1.md. Сначала сопоставь существенные входы холодного обнаружения, явной регистрации, эффективного маппинга и генерации Initial. Для каждой строки привяжи сохранённый результат к точному кандидату либо укажи недостающий факт. Зачёт I-06.g сам по себе не доказывает холодное обнаружение или исключение моделей.

Критерии независимого CHECK:
- I-01.a: холодное обнаружение в новом процессе включает DiscoveredTable и DiscoveredSqlTable из выбранной сборки; OutsideModel из другой сборки отсутствует.
- I-01.b: обычный ExplicitModel включается явной регистрацией; UnregisteredModel отсутствует. Набор таблиц в SQL Initial и снимке — ровно ExplicitModel, cold_table и cold_sql_table.
- I-01.c: в SQL Initial и нормализованном снимке для этих трёх таблиц числовое CLR-свойство проецируется в stored_number со штатным строковым типом диалекта после конвертера, NOT NULL, без ручной подстановки SQL-типа. Сверь выход холодного обнаружения с явным выбором того же набора.

Если сохранённых доказательств недостаточно, разрешаю по одному офлайн-сравнению Initial в двух режимах — холодное обнаружение с явной регистрацией и явный выбор того же набора — только для провайдеров с пробелом. Сохрани команды, хеши входов, SQL и снимки. Разрешаю изолированные проекты и выходы под /tmp/opencode; до первого restore или build подтверди изоляцию выходов всех зависимостей, перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB.

До выхода из CHECK подготовь 18 записей с решением и первичной ссылкой для каждой; в ACT опубликуй их и укажи, где перенесены доказательства, а где потребовался новый прогон. Без запуска БД или goose, правок продукта и существующих тестов, staging, коммита, push и merge. I-06 не повторять. #423 не закрывать.

## PLAN record

### r1

`{"path":".pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-3e656c631543ccd939d50ba42625424c3a4c07b181c1ec0244afe1274c1ff2a6.md","sha256":"3e656c631543ccd939d50ba42625424c3a4c07b181c1ec0244afe1274c1ff2a6"}`

## Approval record

`not applicable: autonomous mode`

## DO result

`{"path":".pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-abbe07b3405f3d69a71a692f517fdc0e520de045dac9174b9cae70917800287d.md","sha256":"abbe07b3405f3d69a71a692f517fdc0e520de045dac9174b9cae70917800287d"}`

Кандидат `41feda38462087ec35020184c3c845f0edf8b0cd` не менялся. Подготовлены первичные ссылки на 18 строк; независимая оценка ожидается. Режим совместимости: backward-compatible, разрешений на правки существующих тестов нет; сравнение `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/prework.log` и `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/attempts/n1/postwork.log`. Новых провайдерных прогонов нет.

Исходный ответ DO: `{"path":".pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-b1065a891cd7226ded2e2b1be342133d6f7dd5a9f021739c66565f6939ced4c6.md","sha256":"b1065a891cd7226ded2e2b1be342133d6f7dd5a9f021739c66565f6939ced4c6"}`.

## CHECK record

`{"path":".pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-24093ef6a938735874691bf2b0910d729fb1544420f444e9389c93cb3a8ae50e.md","sha256":"24093ef6a938735874691bf2b0910d729fb1544420f444e9389c93cb3a8ae50e"}`

## ACT record

`completed; outcome: accepted`

Исход `accepted` по независимому CHECK для кандидата `41feda38462087ec35020184c3c845f0edf8b0cd`: 18/18 строк `met`. R-01 и R-02 подтверждены CHECK; публикация ниже выполняет R-03. Перенесены доказательства по всем строкам, новых офлайн-сравнений — 0. Привязка к кандидату и основания достаточности — в §CHECK record.

**Первичные указатели:** `H` = `.pdca/sf-run_00mx4srknc_2774d23448ca-step-13/rv1`; `L` = `H/regather-providers-1.log`. В следующей таблице **каждая строка — перенос**, не новый прогон.

| Провайдер | Критерий | Решение | Первичная ссылка и наблюдение |
|---|---|---|---|
| PostgreSQL | I-01.a | `met` | `L:4` — оба обнаруживаемых типа присутствуют, `OutsideModel` исключён. |
| PostgreSQL | I-01.b | `met` | `L:4,19–30` — `ExplicitModel` включён, `UnregisteredModel` исключён; в SQL и снимке ровно три требуемые таблицы. |
| PostgreSQL | I-01.c | `met` | `L:19–32` — во всех трёх `stored_number text NOT NULL`, в снимке `Nullable:false`; Initial двух режимов эквивалентны. |
| SQL Server | I-01.a | `met` | `L:4` — тот же проверенный холодный набор, без `OutsideModel`. |
| SQL Server | I-01.b | `met` | `L:4,33–44` — явная модель включена, незарегистрированной нет; точная тройка в обоих выходах. |
| SQL Server | I-01.c | `met` | `L:33–46` — три `nvarchar(max) NOT NULL` для `stored_number`, полный тип сохранён в снимке; режимы эквивалентны. |
| SQLite | I-01.a | `met` | `L:4`, `H/regather-case.xml:1` — холодный набор и оба исключения; отдельный тест принятой фикстуры выполнен. |
| SQLite | I-01.b | `met` | `L:4–16` — `ExplicitModel`, `cold_sql_table`, `cold_table` и никакой четвёртой таблицы ни в SQL, ни в снимке. |
| SQLite | I-01.c | `met` | `L:5–18` — три `stored_number TEXT NOT NULL`, снимок согласован; режимы эквивалентны. |
| MySQL | I-01.a | `met` | `L:4` — общий холодный набор содержит оба типа выбранной сборки, но не `OutsideModel`. |
| MySQL | I-01.b | `met` | `L:4,47–58` — явная регистрация и исключение согласуются с точной тройкой в SQL и снимке. |
| MySQL | I-01.c | `met` | `L:47–60` — три `stored_number text NOT NULL`, в снимке `Nullable:false`; режимы эквивалентны. |
| MariaDB | I-01.a | `met` | `L:4` — тот же холодный набор и исключение внешней модели. |
| MariaDB | I-01.b | `met` | `L:4,61–72` — явная модель есть, незарегистрированной нет; точная тройка в обоих выходах MariaDB. |
| MariaDB | I-01.c | `met` | `L:61–74` — три `stored_number text NOT NULL`, снимок помечен `mariadb`; собственный результат сравнения режимов. |
| ClickHouse | I-01.a | `met` | `L:4` — тот же холодный набор, без `OutsideModel`. |
| ClickHouse | I-01.b | `met` | `L:4,75–87` — явная модель включена; только три требуемые таблицы в SQL и снимке. |
| ClickHouse | I-01.c | `met` | `L:75–89` — три `stored_number String`, не `Nullable(String)`; снимок подтверждает `Nullable:false`, режимы эквивалентны. |

Ограничения: исторический журнал показывает одну сторону каждой пары и зафиксированный результат выполненного сравнения; новый побайтовый пересчёт, шесть независимых холодных стартов и новый запуск на кандидате не заявлены. Прежний CHECK I-06.g использован только как дополнительное подтверждение маппинга. Продукт и существующие тесты не менялись; действий Git и закрытия #423 не требуется. Следующее действие: независимая ретроспектива, затем запись её оригинала и завершение ACT.

## Lessons learned

{"path":".pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-e401a1762d6f395e3be8e881874479a305f50fb894654fa456cdfba625eee52c.md","sha256":"e401a1762d6f395e3be8e881874479a305f50fb894654fa456cdfba625eee52c"}

## Revision history

`none`

## Defect history

`none`

## Changed files

- `.pdca/status/sf-run_00mxalc8nr_a50c87ee54e2-1.md` → создана открытая запись PLAN.
- Закреплённый оригинал PLAN → ссылка в §PLAN record `r1`.

- `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/prework.log`, `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/attempts/n1/` → baseline, сравнение и построчная ведомость DO.
- `.pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/check-brief.md` и закреплённый CHECK-пакет → передача кандидата.

## Git state

`status path: .pdca/status/sf-run_00mxalc8nr_a50c87ee54e2-1.md — created this cycle · untracked (durable on disk, not committed)`

Git baseline не передан (хеш кандидата — идентификатор проверки, не baseline рабочего дерева). Проверены только пути записи и evidence root; существующие изменения не атрибутируются циклу. Не индексировано и не закоммичено.

## Progress log

2026-12-05T15:55:10Z | PLAN | revision 1 | attempt 1 | plan ready | §PLAN record r1
2026-12-05T15:56:59Z | DO | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/prework.log
2026-12-05T15:58:06Z | DO | revision 1 | attempt 1 | Кандидат зафиксирован, evidence передано для CHECK | .pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-abbe07b3405f3d69a71a692f517fdc0e520de045dac9174b9cae70917800287d.md
2026-12-05T16:00:08Z | CHECK | revision 1 | attempt 1 | Независимый CHECK: accepted, 18/18 | §CHECK record
2026-12-05T16:00:08Z | ACT | revision 1 | attempt 1 | CHECK → ACT; опубликованы 18 решений, ожидается ретроспектива | §ACT record
2026-12-05T16:00:32.058Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxalc8nr_a50c87ee54e2/rv1/report-e401a1762d6f395e3be8e881874479a305f50fb894654fa456cdfba625eee52c.md
