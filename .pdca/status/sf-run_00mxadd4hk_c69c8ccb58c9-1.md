# Cycle status: sf-run_00mxadd4hk_c69c8ccb58c9 / cycle 1

## Current state

- task: `sf-run_00mxadd4hk_c69c8ccb58c9` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=1`
- scope: весь P02-05 для NextORM #423 · status path: `.pdca/status/sf-run_00mxadd4hk_c69c8ccb58c9-1.md`
- goal: исправить оба проявления дефекта decimal в миграциях SQL Server и подтвердить регрессии — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: исходное задание Soft Factory · context refs: `.pdca/status/sf-run_00mxac7q67_fbacfe46af41-1.md`; evidence root: `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1`
- criteria: `P02-05-C01`–`P02-05-C04` — точный текст в §PLAN record `r1` по ссылке ниже

## Original task

Запусти новый автономный цикл исправления P02-05 для NextORM #423 в постоянном worktree /home/alex/sources/nextorm-worktrees/issue-423-softfactory. База — 78acecc016d299905d04551dc55db11204e83486. Возьми независимый CHECK из .pdca/status/sf-run_00mxac7q67_fbacfe46af41-1.md как доказательство дефекта. Разрешаю точечную правку миграций SQL Server в NextORM и регрессионный тест. Чужие изменения в worktree сохрани.

Исправь оба подтверждённых места: построение эффективной схемы должно сохранять явно заданный decimal(12,2) в DDL и снимке, а сравнение миграций должно читать предыдущий снимок с этим типом. Сохрани прежнее поведение CLR decimal без явного SQL-типа и совместимость со снимками с decimal(38,18).

Фикстура прежняя: dbo.scaffold_amounts(id int NOT NULL PRIMARY KEY, amount decimal(12,2) NOT NULL), без DEFAULT и IDENTITY. Используй штатный маппинг из официального Nextorm.Scaffold 1.1.3 без ручной правки. Для получения маппинга разрешён подтверждённый обход DEFAULT_SCHEMA=sys только во временной БД. Диагностику ошибки 208 не повторяй.

Независимый CHECK должен сверить каталог фикстуры, штатный маппинг, эффективный DDL и снимок: PK на id, точность 12, масштаб 2, NOT NULL, отсутствие DEFAULT и IDENTITY. Затем сравни штатный маппинг с сохранённой Initial, заданной независимо от исправляемого проектора. Приёмка — сравнение успешно завершилось, создано 0 новых SQL и 0 новых снимков, исходная история не изменилась. Нулевая дельта между двумя схемами с decimal(38,18) не засчитывается. Проверь также регрессию для decimal без явного типа и чтения прежнего снимка.

Разрешаю отдельный временный контейнер SQL Server в WSLC и файлы под /tmp/opencode. До первого restore проверь изоляцию выходов всех зависимостей; непосредственно перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB. Scaffold, существующие БД и исходный checkout не меняй. Без staging, коммита, push и merge. В ACT укажи точный кандидат, вердикт и ссылки на доказательства. #423 не закрывать.

## PLAN record

### r1

{"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-24512d3e309adf80a535fba96d97de7c6536d4215446228fe40545c4457a75d2.md","sha256":"24512d3e309adf80a535fba96d97de7c6536d4215446228fe40545c4457a75d2"}

## Approval record

`not applicable: autonomous mode`

## DO result

{"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-5a466effa63a1d56156d13b18391fefd05a8a30d73bb676e4b12c51048936932.md","sha256":"5a466effa63a1d56156d13b18391fefd05a8a30d73bb676e4b12c51048936932"}

Оригинал завершённого ответа DO: {"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-c310f8624b49c0bf430f9b664898d6ca49bdeea0e91d6c2ce9b09ed6a180caa1.md","sha256":"c310f8624b49c0bf430f9b664898d6ca49bdeea0e91d6c2ce9b09ed6a180caa1"}

Кандидат заморожен: `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/candidate.sha256`; live-доказательства ожидаются в CHECK.

## CHECK record

{"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-205dcbe28619613a25ccb8f7e7a98c11205157bce09492dfa43e5832c672fa49.md","sha256":"205dcbe28619613a25ccb8f7e7a98c11205157bce09492dfa43e5832c672fa49"}

CHECK → DO: только первый ограниченный сбор evidence для C01–C04 на том же кандидате. Попытка, ревизия и число фиксов не меняются.

Первый re-gather C01–C04 выполнен на том же кандидате: `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/observations.md`. Сравнение exit 0, новые SQL/снимки 0/0, история совпадает; адресные тесты exit 0, 4 из 4. Новый вердикт не вынесен. Пакет: {"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/check-51ed9852a78ba108610611f517d704593e25dcd3a54fbac315c621264082ec97.md","sha256":"51ed9852a78ba108610611f517d704593e25dcd3a54fbac315c621264082ec97"}.

Повторный независимый CHECK: {"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-630d3e913b39df1f8cfb53e1792839c998d165bb21c3d8baf768e3e72c1f9c98.md","sha256":"630d3e913b39df1f8cfb53e1792839c998d165bb21c3d8baf768e3e72c1f9c98"}

## ACT record

`completed; outcome: accepted`

Исход CHECK → ACT: `accepted`. Принят P02-05 для #423 на базе `78acecc016d299905d04551dc55db11204e83486`; точный кандидат — `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/candidate.sha256` (два файла миграций и регрессионный тест). Полный вердикт закреплён в §CHECK record.

- C01 `met`: каталог SQL Server, официальный Nextorm.Scaffold 1.1.3, DDL и снимок согласуются: единственный PK на `id`, `amount decimal(12,2)`, оба NOT NULL, без DEFAULT и IDENTITY. `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/migration-artifacts.log`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/observations.md`.
- C02 `met`: сравнение с независимой Initial `decimal(12,2)` завершилось с exit 0, 0 новых SQL и 0 новых снимков; имена и SHA-256 файлов истории совпали. `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/proof.log`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/result.log`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/history-before.sha256`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/history-after.sha256`.
- C03/C04 `met`: CLR decimal без явного типа сохраняет прежний `decimal(38,18)`; сравнение с прежним снимком работает. Адресный запуск 4/4, exit 0: `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/focus.log`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/focus.xml`.

Границы: каталог и неизменённый официальный маппинг взяты из сохранённого live-запуска; DDL и сравнение запущены с DLL кандидата. Диагностика 208 не повторялась. Обязательных пробелов по P02-05 нет. Git-действий не назначено и не выполнено; #423 не закрывать. Следующий шаг — независимая ретроспектива и запись её оригинала для завершения ACT.

## Lessons learned

{"path":".pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-45ee14d3094d47e8530d2d0b208364ae8ef781c01aa08422c6519da029cfd7ce.md","sha256":"45ee14d3094d47e8530d2d0b208364ae8ef781c01aa08422c6519da029cfd7ce"}

## Revision history

`none`

## Defect history

`P02-05-sqlserver-decimal-initial` | предыдущий диагностический цикл, rv1/n1 ; текущий r1/n1 | 1 | `.pdca/status/sf-run_00mxac7q67_fbacfe46af41-1.md`; `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/red-test.log`, `.pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/green-focus.log` | исторический CHECK сохранён; CHECK подтвердил дефект на базе; повторный CHECK опроверг оба проявления на кандидате в пределах заданной фикстуры (§CHECK record); нового фикса и эскалации нет

## Changed files

- `.pdca/status/sf-run_00mxadd4hk_c69c8ccb58c9-1.md` → создана запись PLAN.
- Закреплённый оригинал PLAN → точный путь в §PLAN record `r1`.

- `src/nextorm.sqlserver/Migrations/SqlServerMigrationSchema.cs`, `src/nextorm.sqlserver/Migrations/SqlServerMigrationDiff.cs` → исправление.
- `tests/nextorm.sqlserver.tests/Metadata/SqlServerDecimalMigrationTests.cs` → новые регрессии.

## Git state

status path: `.pdca/status/sf-run_00mxadd4hk_c69c8ccb58c9-1.md` — created this cycle · untracked (durable on disk, not committed). Заданная база: `78acecc016d299905d04551dc55db11204e83486`. Два tracked исходника изменены вне индекса, новый тест untracked. Staging и коммит не выполнялись.

## Progress log

2026-12-05T12:18:10Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1
2026-12-05T12:28:49Z | DO | revision 1 | attempt 1 | DO started (время записи) | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/pre-work.log
2026-12-05T12:28:49Z | DO | revision 1 | attempt 1 | кандидат заморожен; independent CHECK не запускался | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/candidate.sha256
2026-12-05T12:31:27Z | CHECK | revision 1 | attempt 1 | not accepted: запрошен ограниченный сбор evidence C01–C04 | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-205dcbe28619613a25ccb8f7e7a98c11205157bce09492dfa43e5832c672fa49.md
2026-12-05T12:31:27Z | DO | revision 1 | attempt 1 | CHECK → DO: только re-gather, без новой попытки и без изменения кандидата | §CHECK record
2026-12-05T12:34:01Z | CHECK | revision 1 | attempt 1 | re-gather C01–C04 передан на повторный CHECK; кандидат не менялся | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/attempts/n1/regather/observations.md
2026-12-05T12:35:50Z | CHECK | revision 1 | attempt 1 | accepted, C01–C04 met | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-630d3e913b39df1f8cfb53e1792839c998d165bb21c3d8baf768e3e72c1f9c98.md
2026-12-05T12:35:50Z | ACT | revision 1 | attempt 1 | CHECK → ACT open; ожидается независимая ретроспектива | §ACT record
2026-12-05T12:36:25.579Z | ACT | revision 1 | attempt 1 | ACT completed (accepted) | .pdca/sf-run_00mxadd4hk_c69c8ccb58c9/rv1/report-45ee14d3094d47e8530d2d0b208364ae8ef781c01aa08422c6519da029cfd7ce.md
