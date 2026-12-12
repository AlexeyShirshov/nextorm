# Cycle status: sf-run_00mx9chh1b_7fbfc5088715 / cycle 1

## Current state

- task: `sf-run_00mx9chh1b_7fbfc5088715` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=1` · revision: `r=1` · attempt: `n=2`
- scope: `NextORM #423 / P-02, одна фикстура PostgreSQL, без правок продукта` · status path: `.pdca/status/sf-run_00mx9chh1b_7fbfc5088715-1.md`
- goal: `Независимо подтверждённый итог проверки штатного Nextorm.Scaffold 1.1.3` — §PLAN record и §Original task авторитетны
- phase: `ACT` · record: `completed` · outcome: `accepted`
- source: `исходное задание Soft Factory` · context refs: `evidence_root=.pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1`, `nextorm-pdca`
- criteria: `P02-01–P02-05` — точный текст в §PLAN record `r1`

## Original task

Запусти отдельный автономный цикл NextORM #423 для P-02 в worktree issue-423-softfactory. Используй штатный Nextorm.Scaffold строго версии 1.1.3 из изолированного каталога инструментов. В PLAN закрепи версию пакета; в DO и независимом CHECK зафиксируй фактически запущенный бинарник, версию и SHA-256.

Фикстура PostgreSQL: public.scaffold_amounts(id integer PRIMARY KEY, amount numeric(12,2) NOT NULL), без DEFAULT. Прежний отказ run_00mx9b3xi7_f668d873df0d относится к версии 1.0.0. Для 1.1.3 проверь отдельно, что генерация проходит и что штатный маппинг сохраняет numeric с точностью 12, масштабом 2 и NOT NULL. Одного CLR-типа decimal недостаточно.

Если все свойства выражены, независимый CHECK должен сверить сгенерированный маппинг и эффективные метаданные, сравнить нормализованный снимок с Initial эквивалентной модели и на той же истории подтвердить 0 новых SQL и 0 новых снимков. Если CLI откажет до генерации, зафиксируй свойства входной колонки, точную диагностику и отсутствие вывода. Если генерация пройдёт, но часть свойств потеряется, укажи какие; не подменяй штатный маппинг ручным и не засчитывай эквивалентность.

Разрешаю изолированные файлы под /tmp/opencode и отдельный временный контейнер PostgreSQL в WSLC только для этой проверки. Перед restore и каждой сборкой проверь MemAvailable ≥ 2621440 kB; выходы всех зависимостей держи вне worktree. Репозитории и существующие БД не меняй. Без staging, коммита, push и merge. #423 не закрывать.

## PLAN record

### r1

`{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-563b70d8c5f4665ad1ab0363470c6993bdb82b8c07553c57d658f1bf244e7a64.md","sha256":"563b70d8c5f4665ad1ab0363470c6993bdb82b8c07553c57d658f1bf244e7a64"}`

## Approval record

`not applicable: autonomous mode`

## DO result

Исходный отчёт DO n2: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-ac8404af48057e86a13ad07db4cf60e143cb58faff7fa8f4102111bc2601b02c.md","sha256":"ac8404af48057e86a13ad07db4cf60e143cb58faff7fa8f4102111bc2601b02c"}`.

Исходный отчёт DO: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-cb315e196332e46688119cd95fec37f3215267ea20ef052a6342ffdc5bd8edd4.md","sha256":"cb315e196332e46688119cd95fec37f3215267ea20ef052a6342ffdc5bd8edd4"}`

Штатный пакет `Nextorm.Scaffold` 1.1.3 и его Linux RID-пакет установлены из изолированного локального источника; `install-rid.log`: exit 0. На хосте бинарник не запустился из-за отсутствия GLIBC_2.38; в выделенном WSLC-контейнере запустился тот же бинарник (SHA-256 `9a5bac680926d3d62ee0fdaa0dc1f6b89a300f4af9f09e8ff263ec881f2f82e3`), но его `--version` сообщает `1.0.0+dab9fb4c3d765d136415fb7b35aceb2f3e75df3e`: версия пакета и самоотчёт бинарника расходятся.

Фикстура создана (`fixture.log`, exit 0); генерация — exit 0, один файл, SHA-256 `65f2c35ab3b75b2189b3395be91f01a14b53aaa7ee41322e742eafc4e11db68f`. В штатном коде: `TypeName = "numeric(12,2)"`, `decimal` без `?`. Эффективные метаданные, сравнение Initial и миграционная дельта не установлены. Кандидат сохранён в изолированной среде для CHECK; все логи и baseline в `evidence_root/attempts/n1/` (`evidence_root` см. §Current state).

Попытка n2: исходный SHA-256 `ScaffoldContext.cs` сохранён. Внешний MSBuild props перенаправил выходы Proof и всех трёх зависимостей; `attempts/n2/paths.log` exit 0 до сборки. Сборка exit 0 (0 предупреждений, 0 ошибок), `model.log` exit 0: повторно получен `numeric NOT NULL` без `(12,2)` и без DEFAULT. Сравнение Initial/дельта не запускались. Сравнения `ignored-comparison.log` и `preservation.log` exit 0 (области см. пакет CHECK). Исторические выходы n1 не удалялись.

## CHECK record

Итоговый CHECK n2: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-b0770c48b21050b92439746c0613053a2d7b73e2b479412a1f054115b5495bf2.md","sha256":"b0770c48b21050b92439746c0613053a2d7b73e2b479412a1f054115b5495bf2"}`. Вердикт `accepted`; CHECK → ACT.

Исходный отчёт CHECK: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-954ec37e5fd5b0988f3844c7c5a43742ff41c0578fd4130554bf77befcb97cc4.md","sha256":"954ec37e5fd5b0988f3844c7c5a43742ff41c0578fd4130554bf77befcb97cc4"}`

`not accepted`; CHECK → DO: запрошен один объединённый дособор для `P02-01`, `P02-04`, `P02-05` на том же кандидате. Первый раунд дособора для этих критериев в r1, ещё не выполнен. Новая попытка или дефект не записываются; счётчики неизменны.

Дособор выполнен, независимая оценка ожидается. `attempts/n1/regather/package.log`: exe из официального RID-пакета 1.1.3 совпал по SHA-256 с запущенным; самоотчёт CLI остаётся 1.0.0+dab9fb4…. `model.log`: эффективные `numeric`, `NOT NULL`, отсутствие DEFAULT сохранены; precision 12 и scale 2 не выражены. Условное сравнение Initial и дельты не запускалось. `build.log`: exit 0, но выходы зависимостей попали в игнорируемые каталоги worktree вопреки ограничению. Новый пакет: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/attempts/n1/regather/check-9f2eb9e2c8f4a24654904f1e55ca43079583919872e2ed6191c2e507dcdec554.md","sha256":"9f2eb9e2c8f4a24654904f1e55ca43079583919872e2ed6191c2e507dcdec554"}`

Повторный CHECK после дособора, исходный отчёт: `{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-570f6044148fbf06bffeedfc76cf25b12c1e47dc49cc3d2f5c96d120ce60a1e4.md","sha256":"570f6044148fbf06bffeedfc76cf25b12c1e47dc49cc3d2f5c96d120ce60a1e4"}`.

`not accepted` на r1/n1: нарушена изоляция выходов зависимостей. Дособор r1 исчерпан. CHECK → DO, r1/n2: исправить только способ сборки и повторить затронутую проверку модели после проверки вычисленных путей всех зависимостей. Без повторной генерации, правок продукта или удаления существующих выходов.

## ACT record

`completed; outcome: accepted`

Принят результат проверки P-02 на `N=1`, `r=1`, `n=2/3`, не эквивалентность моделей. P02-01–P02-05 выполнены по ветке потери свойств, изоляция и память соблюдены в n2. Штатный бинарник выпуска 1.1.3 установлен по совпадению SHA-256 с бинарником внутри официального RID-пакета, несмотря на самоотчёт CLI `1.0.0+dab9fb4c3d765d136415fb7b35aceb2f3e75df3e`. На заданной фикстуре создан один файл; в эффективной модели миграций `numeric(12,2) NOT NULL` без DEFAULT стал `numeric NOT NULL` без DEFAULT: потеряны точность 12 и масштаб 2. Ручной маппинг не использован.

Источники: итоговый отчёт в §CHECK record; первичные `attempts/n1/{fixture,scaffold,output,tool-container-dir}.log`, `attempts/n1/regather/package.log`, `attempts/n2/{paths,build,model,ignored-comparison,preservation}.log` под evidence_root. Вывод ограничен указанными бинарником, фикстурой и моделью миграций проверенного checkout. SQL не применялся; сравнение Initial и счётчики SQL/снимков не запускались, нулевая дельта не заявлена. Нарушение изоляции в n1 остаётся в истории; исправление проверено на n2. Дополнительный прогон не нужен, Git-действий нет, #423 не закрывать. Следующее действие — независимая ретроспектива и запись её исходного отчёта для закрытия ACT.

## Lessons learned

{"path":".pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-a7a37766c3df9dcb2f12ddc6c1cb600337540a6dcb55ae5a2dfb0ac85b9f7728.md","sha256":"a7a37766c3df9dcb2f12ddc6c1cb600337540a6dcb55ae5a2dfb0ac85b9f7728"}

## Revision history

`none`

## Defect history

`build-output-isolation` | r1/n1 | исправлений 1 (r1/n2) | §CHECK record, `attempts/n1/regather/build.log`, `attempts/n2/paths.log`, `attempts/n2/build.log` | исправление подтверждено CHECK n2; повторения и эскалации не было.

## Changed files

- `.pdca/status/sf-run_00mx9chh1b_7fbfc5088715-1.md` → запись PLAN.
- Архив исходного PLAN → точная ссылка в §PLAN record `r1`.
- `evidence_root/attempts/n1/` → журналы, идентичность кандидата, baseline и сравнение.

## Git state

`status path: .pdca/status/sf-run_00mx9chh1b_7fbfc5088715-1.md — created this cycle · untracked (durable on disk, not committed)`

Git baseline не предоставлен; атрибуция других изменений неизвестна. Статус и архив PLAN не индексированы. Коммит не предусмотрен.

## Progress log

2026-12-04T19:00:59Z | PLAN | revision 1 | attempt 1 | plan ready; DO не начат | §PLAN record r1
2026-12-04T19:02:36Z | DO | revision 1 | attempt 1 | DO started | attempts/n1/baseline.log
2026-12-04T19:04:56Z | DO | revision 1 | attempt 1 | Кандидат зафиксирован; независимая проверка ожидается | attempts/n1/output.log
2026-12-04T19:07:00Z | CHECK | revision 1 | attempt 1 | not accepted; CHECK → DO: дособор P02-01, P02-04, P02-05 без изменения кандидата | §CHECK record
2026-12-04T19:12:21Z | CHECK | revision 1 | attempt 1 | Дособор P02-01/04/05 передан на независимую оценку | attempts/n1/regather/
2026-12-04T19:13:35Z | CHECK | revision 1 | attempt 1 | not accepted: build-output-isolation, исправлений 0 | §CHECK record
2026-12-04T19:13:35Z | DO | revision 1 | attempt 2 | CHECK → DO: разрешено исправление способа сборки; DO ещё не начат | §CHECK record
2026-12-04T19:14:17Z | DO | revision 1 | attempt 2 | DO started: исправление build-output-isolation | §CHECK record
2026-12-04T19:15:32Z | DO | revision 1 | attempt 2 | Исправление build-output-isolation применено, исправлений 1; кандидат готов к CHECK | attempts/n2/
2026-12-04T19:17:03Z | CHECK | revision 1 | attempt 2 | accepted; исправление build-output-isolation подтверждено | §CHECK record
2026-12-04T19:17:03Z | ACT | revision 1 | attempt 2 | CHECK → ACT: accepted, запись открыта до ретроспективы | §ACT record
2026-12-04T19:18:14.768Z | ACT | revision 1 | attempt 2 | ACT completed (accepted) | .pdca/sf-run_00mx9chh1b_7fbfc5088715/rv1/report-a7a37766c3df9dcb2f12ddc6c1cb600337540a6dcb55ae5a2dfb0ac85b9f7728.md
