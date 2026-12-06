# Cycle status: sf-run_00mxajefiw_e28edd4c4843 / cycle 1

## Current state

- task: `sf-run_00mxajefiw_e28edd4c4843` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=2` · attempt: `n=1`
- scope: `I-06.g, шесть провайдеров на 41feda38462087ec35020184c3c845f0edf8b0cd` · status path: `.pdca/status/sf-run_00mxajefiw_e28edd4c4843-1.md`
- goal: `Шесть статусов независимой проверки I-06.g с первичными ссылками и указанием переноса или нового прогона` — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `исходное поручение Soft Factory` · context refs: §Original task; evidence root `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv2`
- criteria: `S13-02 в границах I-06.g; I-06.g-01–03` — точный текст в §PLAN record `r2`; пересмотрен только I-06.g-03

## Original task

Запусти новый автономный цикл I-06.g для NextORM #423 в /home/alex/sources/nextorm-worktrees/issue-423-softfactory. Точный кандидат — 41feda38462087ec35020184c3c845f0edf8b0cd. Проверь PostgreSQL, SQL Server, SQLite, MySQL, MariaDB и ClickHouse. Источники: строки I-06.g принятой матрицы .pdca/sf-run_00mxaff1qc_b8515b08e290/rv1/attempts/n3/matrix.md и критерий S13-02 принятого шага 13 в .pdca/sf-run_00mx4srknc_2774d23448ca-step-13/rv1/report-0d9659a8d935d3f6920cae81364b8c765ece5bd8f2697bbed7a2459e739e0f1d.md. Уже принятые I-06.a–f не повторяй.

Переиспользуй исторический маппинг: числовое CLR-свойство с конвертером в строку и физическим именем stored_number. Для каждого провайдера закрепи по исходной фикстуре ожидаемый строковый SQL-тип и nullability. Сначала сопоставь существенные входы: модели и регистрацию конвертера, путь проекции схемы и генерации Initial, сохранённые SQL, снимок и наблюдение фактической схемы. Если этого достаточно для переноса, передай доказательства в CHECK без нового прогона.

Для каждого оставшегося пробела разрешаю один минимальный прогон Initial с тем же маппингом на точном кандидате. Сгенерируй SQL и снимок штатным путём, сохрани точный вызов и хеши входов, сборок и артефактов. Примени неизменённый SQL к новой временной БД. Независимый CHECK должен подтвердить по каждому провайдеру, что SQL, снимок и фактическая схема согласуются: stored_number, ожидаемый строковый физический тип после конвертера и ожидаемая nullability. Не подменяй результат конвертера ручным переопределением SQL-типа. В ACT опубликуй шесть статусов с первичными ссылками и укажи, где перенесены прежние доказательства, а где был новый прогон.

Разрешаю изолированные проекты, сборки и временный файл SQLite под /tmp/opencode. Для серверных провайдеров разрешаю по одному временному контейнеру в WSLC только при необходимости прогона; запускай их последовательно и удаляй после проверки. До первого restore проверь изоляцию выходов всех зависимостей; перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. При расхождении сохрани минимальное воспроизведение. Без правок продукта, существующих тестов и БД, staging, коммита, push и merge. #423 не закрывать. 

## PLAN record

### r1

`{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/report-c44b74a2ee45187e5e35ec790e9dcdf6e4da06e57894bb8a0a80a7ac6324c00e.md","sha256":"c44b74a2ee45187e5e35ec790e9dcdf6e4da06e57894bb8a0a80a7ac6324c00e"}`

### r2

`{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-b1c00d29b6a1b8cd2c1b12fe1406100d0dcc7c25206233c893cac17be484473c.md","sha256":"b1c00d29b6a1b8cd2c1b12fe1406100d0dcc7c25206233c893cac17be484473c"}`

## Approval record

`not applicable: autonomous mode`

## DO result

### r1 / n1 — исходящий результат

`{"path": ".pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/report-347ada57e8b5621a5ad2b8e4deeece8549ea85e89d70034b1f6f11c803613c10.md", "sha256": "347ada57e8b5621a5ad2b8e4deeece8549ea85e89d70034b1f6f11c803613c10"}`

Кандидат `41feda38462087ec35020184c3c845f0edf8b0cd`; четыре переноса, два новых Initial. Исходное сообщение DO: `{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/report-9ebddda296b2e140d4656bede6cb32aca82ed7cae02564cc28d713764f3cbd49.md","sha256":"9ebddda296b2e140d4656bede6cb32aca82ed7cae02564cc28d713764f3cbd49"}`.

### r2 / n1

`{"path": ".pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-0c388daee6a483edae104df577a1ced6b70c9cd9632e22381f7e80dea82a411e.md", "sha256": "0c388daee6a483edae104df577a1ced6b70c9cd9632e22381f7e80dea82a411e"}`

Кандидат неизменён; шесть записей подготовлены, повторных прогонов нет. Исходное сообщение DO: `{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-1977ed2532259b59281d920c893c2314a5d1babc981844f0643812a7d77fd192.md","sha256":"1977ed2532259b59281d920c893c2314a5d1babc981844f0643812a7d77fd192"}`.

## CHECK record

### r1 / n1 — исходящий вердикт

`{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/report-a6a51bcf33e49ed3c5c74144ae95900ece4a817e5229d67f0ce563c955ad79e9.md","sha256":"a6a51bcf33e49ed3c5c74144ae95900ece4a817e5229d67f0ce563c955ad79e9"}`

Диспозиция исходного CHECK: `not accepted` → PLAN; 6/6 строк схемы подтверждены, I-06.g-03 — блокирующий дефект контракта. На момент этой диспозиции ревизия оставалась r1.

### r2 / n1

`{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-2e3c1ae68268b8df0e746a7b669a7f38a6ca90fac5041b974dda023204517726.md","sha256":"2e3c1ae68268b8df0e746a7b669a7f38a6ca90fac5041b974dda023204517726"}`

## ACT record

`completed; outcome: accepted`

Исход `accepted` по независимому CHECK r2. I-06.g, точный кандидат `41feda38462087ec35020184c3c845f0edf8b0cd`: 6/6 провайдеров; S13-02 в границах I-06.g и I-06.g-01/02/03 — `met`. Исходный отчёт и основания по каждому критерию закреплены в §CHECK record r2.

**Публикация шести статусов I-06.g.** Во всех трёх таблицах выбранной фикстуры совпали `stored_number`, полный строковый тип и запрет `NULL` в SQL Initial, нормализованном снимке и фактическом каталоге.

`H` = `.pdca/sf-run_00mx4srknc_2774d23448ca-step-13/rv1/`; `N1` = `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/attempts/n1/`; `R2` = `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/`.

| Провайдер | Статус r2 и происхождение | Наблюдение каталога для `stored_number` | Первичные доказательства: SQL, снимок и каталог |
|---|---|---|---|
| PostgreSQL | `met`, перенос | `text`, `is_nullable=NO` | `H/regather-providers-1.log:19–30`; `H/recovery-PostgreSQL.log:6–11` |
| SQL Server | `met`, новый Initial в r1 | `nvarchar`, длина `-1` означает `max`; `is_nullable=NO` | `N1/SQLServer/{sql,snap}/`; `N1/SQLServer-apply.log:23–35` (`sqlcmd`, применение и запрос — exit 0) |
| SQLite | `met`, новый Initial в r1 | `TEXT`, `pragma_table_info.notnull=1` | `N1/SQLite/{sql,snap}/`; `N1/SQLite-apply.log:1–10` (`sqlite3 -bail`, применение и запрос — exit 0) |
| MySQL | `met`, перенос | `text`, `is_nullable=NO` | `H/regather-providers-1.log:47–58`; `H/recovery-MySQL.log:5–10` |
| MariaDB | `met`, перенос | `text`, `is_nullable=NO` | `H/regather-providers-1.log:61–72`; `H/recovery-MariaDB.log:5–10` |
| ClickHouse | `met`, перенос | Полный `system.columns.type` — `String`, не `Nullable(String)` | `H/regather-providers-1.log:75–87`; `H/recovery-ClickHouse.log:5–10` |

Границы: результат только для указанной фикстуры и кандидата; четыре переноса не являются свежими запусками, два новых Initial выполнены в r1, в r2 прогонов не было. Пробелов CHECK и расхождений для минимального воспроизведения нет. I-06.a–f не переоткрывались; продукт, существующие тесты и БД не изменялись. Нет отложенного действия Git; #423 остаётся открытым.

Следующий шаг: независимая ретроспектива и запись её оригинала в §Lessons learned. До записи ретроспективы ACT остаётся `open`.

## Lessons learned

{"path":".pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-20855cb2f80b8447ba810eb95a615a2e5ca8db0acedf062b5d306556dc9dd2d3.md","sha256":"20855cb2f80b8447ba810eb95a615a2e5ca8db0acedf062b5d306556dc9dd2d3"}

## Revision history

2026-12-05T15:44:57Z | r1 → r2 | I-06.g-03: отделена готовность шести записей к CHECK от обязательной публикации в ACT; исходящая попытка N=1/r1/n1 — §DO result и §CHECK record; прежние доказательства остаются в rv1.

## Defect history

`I06G-ACT-PUBLICATION-BEFORE-CHECK-EXIT` | r1/n1 | 0 исправлений | §CHECK record; `docs/specs/design/D423-i06g-act-publication-defect.md` | первое наблюдение; CHECK → PLAN, без эскалации; r2: одна коррекция контракта (PLAN называет тот же дефект `I-06.g-03/check-act-order`), исправлений продукта 0, повторного наблюдения нет

## Changed files

- `.pdca/status/sf-run_00mxajefiw_e28edd4c4843-1.md` → создана открытая запись PLAN.
- §PLAN record `r1` → закреплён неизменённый отчёт планировщика.

- `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/attempts/n1/` → сравнения, логи, SQL, снимки и манифесты кандидата.
- §DO result → закреплённый отчёт; `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/check-brief.md` → brief CHECK.

- §CHECK record → закреплён оригинал CHECK.
- `docs/specs/design/D423-i06g-act-publication-defect.md` → отдельная запись о процессном дефекте.

- §PLAN record `r2` → закреплён исходный пересмотренный PLAN `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-b1c00d29b6a1b8cd2c1b12fe1406100d0dcc7c25206233c893cac17be484473c.md`.

- `.pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/` → закреплённый DO, шесть записей, проверка идентичности и CHECK handoff.

## Git state

`status path: .pdca/status/sf-run_00mxajefiw_e28edd4c4843-1.md — created this cycle · untracked (durable on disk, not committed)`. Git baseline не передан; до записи этот путь отсутствовал на диске и в индексе. Состояние иных изменений не атрибутируется. Staging и коммит не выполнялись.

## Progress log

2026-12-05T15:09:20Z | PLAN | revision 1 | attempt 1 | План готов и записан; DO не начат | §PLAN record r1
2026-12-05T15:19:40Z | DO | revision 1 | attempt 1 | DO started | .pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/attempts/n1/prework.log
2026-12-05T15:24:00Z | DO | revision 1 | attempt 1 | CS7022 в harness; устранена лишняя автогенерация точки входа, новый build exit 0; продукта не касается | .pdca/sf-run_00mxajefiw_e28edd4c4843/rv1/attempts/n1/build.log, build-2.log
2026-12-05T15:24:00Z | DO | revision 1 | attempt 1 | Кандидат зафиксирован для CHECK; четыре переноса и два новых Initial | §DO result
2026-12-05T15:41:24Z | CHECK | revision 1 | attempt 1 | Исходный вердикт not accepted: I06G-ACT-PUBLICATION-BEFORE-CHECK-EXIT, 0 исправлений | §CHECK record
2026-12-05T15:41:24Z | PLAN | revision 1 | attempt 1 | CHECK → PLAN; сохранены кандидат, доказательства и счётчики | §CHECK record
2026-12-05T15:44:57Z | PLAN | revision 2 | attempt 1 | Replanned: I-06.g-03, готовность до CHECK → ACT, публикация в ACT (r1→r2); исходящая N=1/r1/n1 сохранена; PLAN готов, DO не начат | §PLAN record r2
2026-12-05T15:45:22Z | DO | revision 2 | attempt 1 | DO started; сохранение кандидата и комплектация доказательств без повторных прогонов | .pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/anchor.log
2026-12-05T15:45:59Z | DO | revision 2 | attempt 1 | Кандидат зафиксирован; шесть строк готовы к оценке, 4/4 хеша совпали, без повторных прогонов | §DO result r2/n1
2026-12-05T15:47:33Z | CHECK | revision 2 | attempt 1 | Независимый CHECK: accepted, 6/6; снятие прежнего замечания подтверждено | §CHECK record r2/n1
2026-12-05T15:47:33Z | ACT | revision 2 | attempt 1 | CHECK → ACT; опубликованы шесть статусов, ожидается ретроспектива | §ACT record
2026-12-05T15:48:03.185Z | ACT | revision 2 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxajefiw_e28edd4c4843/rv2/report-20855cb2f80b8447ba810eb95a615a2e5ca8db0acedf062b5d306556dc9dd2d3.md
