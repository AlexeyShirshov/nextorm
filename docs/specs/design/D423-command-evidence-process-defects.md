# D423 — процессные дефекты аудита `issue-423-command-evidence-remaining`

## 0. Метаданные

- **Дата:** 2026-12-07.
- **GitHub issue:** #423 — https://github.com/AlexeyShirshov/nextorm/issues/423.
- **Цикл:** `issue-423-command-evidence-remaining` / cycle 1, `N=1`, `r=1`, `n=1`; статус `.pdca/status/issue-423-command-evidence-remaining-1.md`.
- **Статус:** внутренняя запись процессных дефектов; не approved-спецификация и не продуктовый документ.
- **Итог цикла:** аудит 103 оставшихся строк принят (`accepted (audit)`, A1–A9 `met`, 103/103 observed); product PASS не достигнут (38 mandatory `unmet` + 5 `unverified`); #423 остаётся открытым.

## 1. Контекст

Цикл завершал доказательную запись по 103 оставшимся командным строкам пяти провайдеров (PostgreSQL 19, MySQL 21, MariaDB 21, SQL Server 21, ClickHouse 21) и собрал whole matrix 168 строк: 125 `met` / 38 `unmet` / 5 `unverified`. CHECK принял аудит, но не продукт. Ретроспектива ACT (pinned `.pdca/issue-423-command-evidence-remaining/rv1/report-59d6dba7ce820a2fbfb5c27ac854c1cde40f7f0df66ed2ea17b665953cb287da.md`) выделила четыре операционных дефекта — D1–D4. Ни один не является продуктовым дефектом или audit-находкой, и ни один не изменил строковые статусы, счётчики `N`/`r`/`n` или принятый аудит.

Ссылки на строки статуса ниже — по состоянию до финальной ACT-записи (pre-ACT), если не указано иное.

## 2. Дефекты

### C423R-HASH-AFTER-FREEZE (D1) — hash/manifest зафиксированы до финальной правки артефакта

- **Симптом:** в U5b TSV и `evidence.sha256` были зафиксированы до последней косметической правки: TSV `4dd4e4f1e7276549e69e75ad15a0f741b1da184ea5985e7b3eb4abbb62764d1f` → `729ac647252123fc61ea9168287a0ef9a195f4930d1fc32bca07f9e4f6ce1faf`, residual `d5ba9962…` → `1e636de9…`; манифест `evidence.sha256` перегенерирован (155 файлов, `0973e9d583f2fc73457bc71a2c819bba4bd19714abd500f86adeed2d8d86781b`, `sha256sum -c` rc=0, 155/155 OK).
- **Корень:** `unknown` — причина правки после freeze в записи не раскрыта («косметически», без деталей); операционно — правка артефакта после фиксации хэша/манифеста.
- **Эффект на попытки/циклы:** лишний reconciliation-проход (запись `2026-12-07T09:59:26Z`); ранняя progress-запись `09:55:14Z` осталась со старым хэшем; новых попыток/ревизий нет, строковые исходы, счётчики и аудит не менялись.
- **Свидетельства:** status §U5b «Hash reconciliation» (pre-ACT строка 179); progress log `09:55:14Z`/`09:59:26Z` (pre-ACT строки 293–294); `.pdca/issue-423-command-evidence-remaining/rv1/items/clickhouse/i09-p01a-p02/evidence.sha256`.
- **Предупреждение:** сначала финальная косметика/CRLF, затем hash/manifest; при неизбежной post-freeze правке — append-only reconciliation с повторным `sha256sum -c` (как и было сделано).

### C423R-TIMESTAMP-ORDER (D2) — немонотонный timestamp в progress log

- **Симптом:** запись U1c `2026-12-07T13:32:00Z` стоит между `2026-12-07T08:20:51Z` и `2026-12-07T08:41:00Z`.
- **Корень:** `unknown` — возможна опечатка (например, `08:32`) или сдвиг часов; истинное время U1c по записи не установить.
- **Эффект на попытки/циклы:** хронология U1c относительно U2a и таймлайн прерываний/восстановления неоднозначны; на evidence, строковые исходы и счётчики не влияет.
- **Свидетельства:** status §Progress log, запись U1c (pre-ACT строка 285) между `08:20:51Z` (284) и `08:41:00Z` (286).
- **Предупреждение:** одна шкала времени, монотонный порядок; позднюю запись вставлять в логическую позицию или явно помечать фактическое время и причину.

### C423R-STEP-LIMIT-RECORD (D3) — executor step-limit прерывания не осели в durable status

- **Симптом:** в статусе нет записей о повторных executor-прерываниях; факт есть только в retrospective brief и в CHECK-отчёте.
- **Корень:** прерывания восстанавливались из status/evidence (L3), но сам факт прерывания/resume не записывался как `Notice` в progress log — durable-запись содержит результат, а не событие.
- **Эффект на попытки/циклы:** из статуса нельзя восстановить число прерываний, затронутые единицы и точки resume; «recovered from status/evidence rather than restarted» опирается на запись сессии драйвера; счётчики, строки и аудит не менялись.
- **Свидетельства:** `.pdca/issue-423-command-evidence-remaining/rv1/retro-brief.md` строки 62–66; CHECK report `.pdca/issue-423-command-evidence-remaining/rv1/report-d9aa9c763790131fca23fdfa481ad982757748d9473de835f77e125220693078.md` строка 3; status §Progress log (отсутствие Notice-записей).
- **Предупреждение:** `Notice` на каждое прерывание/возобновление: единица, последняя durable точка, точка resume; счётчики не менять.

### C423R-ABSENCE-BUILD-UNIFORM (D4, minor, non-blocking) — разная полнота absence-build у MySQL

- **Симптом:** MySQL absence-build доказывает отсутствие двух методов прямым вызовом (2×CS0117) и третьего — reflection в том же `probe.log`; MariaDB/SQL Server/ClickHouse дают 3×CS0117 прямым вызовом.
- **Корень:** `unknown` — причина reflection-only для третьего метода не записана.
- **Эффект на попытки/циклы:** доказательство отсутствия для MySQL гетерогенно; статусы, счётчики и аудит не менялись; CHECK отметил это как non-blocking note.
- **Свидетельства:** status §U2b (pre-ACT строка 108); CHECK report `.pdca/issue-423-command-evidence-remaining/rv1/report-d9aa9c763790131fca23fdfa481ad982757748d9473de835f77e125220693078.md` строка 35 (non-blocking note); `.pdca/issue-423-command-evidence-remaining/rv1/items/mysql/i09-p01a-p02/boundary/logs/absence-build.log` и `probe.log`.
- **Предупреждение:** absence-build напрямую вызывает все три отсутствующих символа, чтобы ожидаемое число ошибок было одинаковым; если сигнатура не позволяет — явно документировать причину reflection.

## 3. Политика

Скиллы и конфигурация не редактируются внутри цикла (repo policy, AGENTS.md §PDCA: процессные дефекты получают отдельный спек; правила скиллов — только через обычный workflow после спека). Этот спек — внутренняя запись, без ссылок из публичных доков; продуктовые дефекты сюда не входят.
