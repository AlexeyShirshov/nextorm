# Cycle status: issue-26 / cycle 2

## Current state

- task: `issue-26` · form: `cycle` · specialized skill: `pdca-dotnet`
- mode: `autonomous`
- cycle: `N=2` · revision: `r=1` · attempt: `n=1/3`
- scope: вся задача GitHub #26 · status path: `.pdca/status/issue-26-2.md`
- goal: реализация GitHub #26 с полным комплектом файлов в целевом worktree и локальным автокоммитом после принятия — источники: §PLAN record и §Original task.
- phase: `ACT` · record: `completed` · outcome: `STOP (incomplete / blocked)`
- source: поручение пользователя (§Original task) · context refs: [GitHub #26](https://github.com/AlexeyShirshov/nextorm/issues/26), исторический статус указан в PLAN.
- criteria: `I26-01`–`I26-05` — §PLAN record `r1`, отчёт `pdca-planner` без изменений.
- evidence root: `.pdca/issue-26/rv1/`
- обязательная ретроспектива записана; независимый CHECK кандидата не запускался.

## Original task

```text
pdca по задаче 26 автономно автокомит
```

Уточнение:
```text
гитхаб
```

Последнее указание:
```text
так как ты запущен в автономном режиме, то одобрения не требуется
переноси все файлики по этой задаче в новый ворктри по этой ветке и реализуй задачу
```

## PLAN record

### r1

````markdown
# PLAN — GitHub #26, новый цикл `N=2` — готов к DO

**Форма:** `cycle` (обычный цикл). Согласованный способ — материализация через общий SQL-путь с уже существующими ветвями публичного конструктора и `member-init`; объём ограничен формами проекций и сценариями выдачи из спецификации #26, а также комплектом файлов этой задачи.

**Специализация:** `pdca-dotnet` (`coder+.NET`, наследует `pdca-coder`). Действует уже загруженный проектный регламент `nextorm-pdca`.

**Входной охват:** вся задача [GitHub #26](https://github.com/AlexeyShirshov/nextorm/issues/26), включая полноту её файлов в целевом worktree и локальный автокоммит принятого результата.

**Привязка:** `/home/alex/sources/nextorm-worktrees/issue-26-struct-projection`, ветка `feat/issue-26-struct-projection`, чистый исходный `HEAD afd041bc5795b127782514030414418ae1ed781a` после выполненного пользователем merge. Новый статус: `.pdca/status/issue-26-2.md`. Привязка цикла — целевой worktree, не историческая рабочая копия.

## Цель и критерии

**Задача дословно:** `pdca по задаче 26 автономно автокомит`  
**Уточнение дословно:** `гитхаб`  
**Последнее указание дословно:**
```text
так как ты запущен в автономном режиме, то одобрения не требуется
переноси все файлики по этой задаче в новый ворктри по этой ветке и реализуй задачу
```

**Запрошенный результат:** реализация GitHub #26 со всеми относящимися к задаче файлами в указанном worktree, закреплённая локальным автокоммитом.  
**Передаваемый результат:** та же реализация GitHub #26 с полным комплектом её файлов в указанном worktree и локальным автокоммитом.

- **I26-01 — Конструкторные проекции.** Предусмотренные #26 числовые `readonly struct` и `record struct` материализуются общим SQL-путём через публичный конструктор, с правильным типом и значениями строки, без отказа на допустимой конструкторной форме.
- **I26-02 — Изменяемые структуры.** Предусмотренные #26 проекции mutable struct через `member-init` возвращают структуры с правильными значениями заданных членов, без потери присваиваний.
- **I26-03 — Семантика выдачи.** Новые формы работают в SQL-сценариях выдачи и терминальных операций в границах #26. Потоковая выдача остаётся потоковой; поддержка не ограничена SQLite и не ломает ранее поддерживаемые SQL-проекции. Поддержка InMemory не добавляется.
- **I26-04 — Файлы задачи.** Все подлежащие переносу файлы #26 находятся в целевом worktree. Уже присутствующие файлы входят в комплект; повторное копирование не требуется. Исторический статус `N=1` не переносится и не меняется.
- **I26-05 — Локальная фиксация.** После положительного независимого CHECK принятый результат закреплён локальным автокоммитом в `feat/issue-26-struct-projection`, без push или merge со стороны контроллера. Это критерий завершения ACT, а не предварительное условие CHECK.

**Измерение:** цель функциональная. Числовой результат не запрошен; нулевые суммарные аллокации и ускорение не являются порогами приёмки.

## Ограничения, ресурсы и пробелы

- **Совместимость существующих тестов (`pdca-coder` §Existing-test compatibility).** Режим по умолчанию — `backward-compatible`. База — существующие тесты в проверенном чистом дереве на старте задачи, `afd041bc5795b127782514030414418ae1ed781a`, включая отслеживаемые `tests/nextorm.integration.tests/Sqlite/StructProjectionTerminalMatrixTests.cs` и `tests/nextorm.integration.tests/Sqlite/StructProjectionLiveTests.cs`. Процитированное выше поручение реализовать #26 допускает добавление новых тестов в рамках задачи. Пользователь не выбирал `non-backward-compatible` и не разрешал изменять, удалять, пропускать, отключать или ослаблять базовые тесты и их проверки.
- **Исторический STOP снят для нового цикла.** `N=1` остановился до DO и CHECK из-за отсутствия отдельно подготовленного и одобренного плана реализации (`/home/alex/sources/nextorm/.pdca/status/issue-26-1.md:46-56,97-110`). Явное указание пользователя отменяет ожидание отдельного одобрения, но не отменяет этот PLAN, его сохранение или независимый CHECK перед автокоммитом. Историческая запись остаётся неизменной.
- **Комплект файлов.** Спецификация, исходники задачи, SQLite-покрытие и оба исходника бенчмарков уже отслеживаются на исходном HEAD. Упомянутый в спецификации отчёт BenchmarkDotNet в этом дереве не найден. Это не блокирует вход в DO и не создаёт требования получить новый отчёт. Если ранее созданный отчёт входит в переносимый комплект, I26-04 распространяется и на него.
- **Доступ и среда.** Работа ограничена текущим worktree, разрешённым локальным коммитом и действующими правилами проекта и .NET 11. Готовность среды к выполнению и поведение реализации пока не установлены. Отсутствие прежнего push известно со слов пользователя; для контроллера запрет действует независимо от этого.
- **Milestone.** Расхождение между `1.0.10` в спецификации и `1.0.11` в GitHub не меняет объём #26; менять milestone не требуется.

**Минимальное решение:** довести согласованные формы проекций до полного результата в существующем общем SQL-пути. Отдельная реализация для SQLite сузила бы задачу, а расширение InMemory вышло бы за её пределы.

**Риски и STOP:** наличие исходников не доказывает готовность реализации; существующий отказ разрешения конструктора может затронуть допустимую проекцию. Без положительного независимого CHECK автокоммита нет. Если обязательный результат доказанно недостижим в действующих границах или исчерпан лимит цикла, исход — STOP с конкретной причиной, а не частичная приёмка. Уверенность в выборе формы высокая; выполнение критериев пока не установлено.

**Передача в DO:** по ссылке на этот PLAN, сохранённый без изменений в `.pdca/status/issue-26-2.md`: исходная задача и уточнения дословно, полный охват, критерии `I26-01`–`I26-05`, ограничения и запреты. После сохранения PLAN ожидания пользовательского одобрения нет.
````

## Approval record

`not applicable: autonomous mode` — одобрение PLAN не запрашивалось, ожидания нет.

## DO result

Точный полный отчёт DO: `.pdca/issue-26/rv1/attempts/1/do-result.md` (`N=2`, `r=1`, `n=1/3`). Реестр прогонов: `.pdca/issue-26/rv1/attempts/1/run-ledger.md`.

## CHECK record

`not run: DO → ACT; обязательная проверка cached path не может быть завершена по действующему контракту`.

## ACT record

`STOP (incomplete / blocked)` — исход DO → ACT (`cannot finish`) записан без приёмки. Источник: полный неизменённый DO-отчёт `.pdca/issue-26/rv1/attempts/1/do-result.md`, строки 1–7.

- Выполнено в DO: общий SQL runtime fix для member-init, три добавленных SQLite-теста, перенос исторического отчёта. Debug 0 предупреждений и ошибок, core 4343/4343, SQLite 106/106. Рабочие изменения оставлены как указано в §Changed files и §Git state.
- Причина: неизменённая команда acceptance выбрала 12 вместо обязательных 7 из-за пяти существующих CSV-вариантов; измерены 2, 10 получили ошибки SQLite setup; код процесса 0, 47.33 с. `.pdca/issue-26/rv1/attempts/1/benchmark-summary.md` и `acceptance-benchmark.log` в том же каталоге. Обязательное benchmark evidence отсутствует; продуктовый дефект из этого не выводится.
- Не подтверждено независимо: `I26-01`–`I26-04`, поскольку CHECK не проводился; по `I26-03` дополнительно не закрыт integration skip budget — 198 при бюджете 197 из-за неопубликованного NativeAOT runner, 8909 всего, 0 падений, код wrapper 1 (`.pdca/issue-26/rv1/attempts/1/integration-wrapper.log`). Сопоставимая дельта покрытия ветвей и mutation evidence отсутствуют. `I26-05` не выполнен: независимой приёмки нет, локальный коммит не разрешён. Сохранён `.pdca/issue-26/rv1/manifest.json` с открытыми строками.
- ACT закрыт: полный исходный отчёт `pdca-check` записан в §Lessons learned. Дополнительная попытка DO и CHECK кандидата не предусмотрены.

## Lessons learned

````markdown
# Ретроспектива закрытого цикла (`mode: retrospective`, ACT)

- **Цикл и счётчики:** `task=issue-26`, `form=cycle`, `N=2`, `r=1`, `n=1/3`.
- **Исход цикла:** `STOP (incomplete / blocked)` (переход `DO → ACT: cannot finish`). Исход не изменяется; приёмка, вердикт, матрица критериев и маршрутизация не формируются.
- **Статус фаз и отсутствующие свидетельства:**
  - **PLAN (`r1`):** выполнен и сохранён в `.pdca/status/issue-26-2.md` (`## PLAN record`, строки 35–82).
  - **DO (`n=1/3`):** выполнен до `cannot finish`, полный отчёт в `.pdca/issue-26/rv1/attempts/1/do-result.md` и реестр прогонов в `.pdca/issue-26/rv1/attempts/1/run-ledger.md`.
  - **CHECK:** `CHECK: not run` (не запускался и не реконструируется).
  - **Отсутствующие / незавершённые свидетельства:** независимая проверка `I26-01`–`I26-04` (`CHECK: not run`); валидный 7-кейсовый прогон `cached-path` (выбрано 12 кейсов, для 5 целевых cached/prepared кейсов результаты `NA`); закрытие бюджета пропусков интеграционного набора (`198` при бюджете `197`); сопоставимое покрытие ветвей (`branch-delta: open`); мутационное тестирование изменённых типов (`mutation: open`); локальный автокоммит (`I26-05: na`, не выполнялся без независимой приёмки).

---

## Анализ цикла (факты vs. выводы)

- **Что сработало (наблюдаемые факты):**
  - Точечное воспроизведение дефекта до правки (`runtime-probe-red.log`, код `2`: ожидаемый отказ `Cannot get ctor` на приватном изменяемом типе при прохождении `readonly`-кейса) и минимальная локализация фикса в `RowMaterializerBuilder.cs` и `RowMapperFactory.cs`.
  - Чистая сборка решения `dotnet build nextorm.slnx -c Debug` (`solution-debug-token-fixed.log`, код `0`, 0 предупреждений/ошибок), прохождение `nextorm.core.tests` (`4343/4343`, `core-tests.log`) и целевых SQLite-наборов #26 (`106/106`, `candidate-sqlite-final.log`).
  - Честная фиксация границ в DO и манифесте (`.pdca/issue-26/rv1/manifest.json`): при обнаружении неустранимого в границах задачи расхождения обязательного гейта `cached-path` цикл переведён в `DO → ACT (cannot finish)` без подгонки селекторов, порогов или ложной приёмки.
- **Что не сработало (наблюдаемые факты):**
  - Фиксированная команда `--anyCategories=acceptance` выбрала `12` бенчмарков вместо ожидаемых `7` из-за 5 параметризованных вариантов в `SqliteBenchmarkCsvFixedCost.Nextorm_WriteCsv_3Col`, а 10 из 12 кейсов завершились ошибками подготовки SQLite (`acceptance-benchmark.log`, `benchmark-summary.md`, дефект `I26-ACCEPTANCE-CASE-DRIFT`).
  - Полный интеграционный прогон под `run-integration-capped.py --full` завершился с `0` падений на `8909` тестах, но превысил skip budget на 1 (`198` вместо `197`) из-за отсутствия опубликованного NativeAOT runner (`integration-wrapper.log`).

---

## Уроки (Lessons learned)

### 1. Предварительная проверка инвариантов внешних гейтов (`--anyCategories=acceptance` и предпосылок skip-бюджета) до дорогостоящих прогонов
- **Категория:** `process / verification-gates`
- **Факт и указатели на свидетельства:** В попытке `r1/n1` команда `dotnet run --project benchmarks/nextorm.benchmark -c Release -- --anyCategories=acceptance` выбрала 12 кейсов вместо нормативных 7 (5 дополнительных строк дал существующий `SqliteBenchmarkCsvFixedCost.Nextorm_WriteCsv_3Col`), при этом 10 кейсов не выполнили SQLite setup (`.pdca/issue-26/rv1/attempts/1/benchmark-summary.md:1-15`, `.pdca/issue-26/rv1/attempts/1/run-ledger.md:19`, дефект `I26-ACCEPTANCE-CASE-DRIFT` в `.pdca/status/issue-26-2.md:121`). Аналогично, 574-секундный прогон `run-integration-capped.py --full` дал `0` падений, но вернул код `1` из-за `+1` пропуска от неопубликованного NativeAOT runner (`198 > 197`, `.pdca/issue-26/rv1/attempts/1/run-ledger.md:18`, `.pdca/status/issue-26-2.md:102,149`).
- **Что делать иначе в следующий раз:** Когда цикл обязан пройти фиксированные проектные гейты (`cached-path`, `skip budget`), на старте DO (или при разведке среды в PLAN) проверять состав выборки `--anyCategories=acceptance` (сухой листинг/фильтр и наличие рабочей БД бенчмарка) и наличие артефакта NativeAOT runner до запуска полного интеграционного набора. Если контрактный селектор бенчмарка уже разошёлся с кодовой базой вне области задачи, фиксировать этот блокер сразу, до длительных прогонов.

### 2. Сверка анализаторов (`xUnit1051`) и XML-документации (`CS1573`) при первом редактировании в репозитории с `TreatWarningsAsErrors=true`
- **Категория:** `build / test-hygiene`
- **Факт и указатели на свидетельства:** Промежуточные сборки в DO дважды останавливались на компиляторных/анализаторных правилах: `CS1573` из-за пропущенного тега `<param>` в XML-комментарии (`I26-DOC-PARAM`, `.pdca/issue-26/rv1/attempts/1/candidate-sqlite.log`, `.pdca/status/issue-26-2.md:117`) и `xUnit1051` из-за непереданного `TestContext.Current.CancellationToken` в добавленном тесте (`I26-TEST-TOKEN-ANALYZER`, `.pdca/issue-26/rv1/attempts/1/solution-debug.log`, `.pdca/status/issue-26-2.md:119`). Оба дефекта были устранены в той же попытке (`solution-debug-token-fixed.log`, код `0`).
- **Что делать иначе в следующий раз:** При добавлении параметров в публичные/внутренние методы с XML-документацией сразу синхронизировать `<param>`, а во всех асинхронных вызовах внутри тестов xUnit v3 сразу прокидывать `TestContext.Current.CancellationToken`.

---

## Ограничения и неопределённость (Limits and uncertainty)

- Независимая верификация кандидата (`pdca-check` в режиме CHECK) **не проводилась** (`CHECK: not run`). Утверждения о прохождении сборки, unit/SQLite-тестов и 0 падений в интеграционном наборе опираются исключительно на сохранённые артефакты DO в `.pdca/issue-26/rv1/attempts/1/` и не являются приёмкой критериев `I26-01`–`I26-05`.
- Влияние изменений в `RowMaterializerBuilder.cs` и `RowMapperFactory.cs` на производительность cached/prepared пути, дельту покрытия ветвей (`branch-delta`) и выживаемость мутантов (`mutation`) остаётся **неустановленным** (соответствующие строки манифеста `.pdca/issue-26/rv1/manifest.json` открыты, `status: "open"`).
- Причина ошибок подготовки SQLite в 10 из 12 кейсов `acceptance-benchmark` зафиксирована как факт прогона, но не расследовалась в рамках ретроспективы; продуктовый вывод из неё не делается.

## Сигнал завершения ретроспективы

`retrospective_status: complete` — ретроспективный анализ для `N=2`, `r=1`, `n=1/3` завершён и готов к записи исполнителем (`pdca-executor`) в раздел `## Lessons learned` файла `.pdca/status/issue-26-2.md` для закрытия записи цикла со статусом `STOP (incomplete / blocked)`.
````

## Revision history

`none`

## Defect history

`I26-RUNTIME-IMPLICIT-CTOR` | r1/n1 | 1 | `.pdca/issue-26/rv1/attempts/1/runtime-probe-red.log`, `.pdca/issue-26/rv1/attempts/1/candidate-sqlite-final.log` | воспроизведён и исправлен, эскалации не было.

`I26-DOC-PARAM` | r1/n1 | 1 | `.pdca/issue-26/rv1/attempts/1/candidate-sqlite.log` | CS1573 устранён до сборки кандидата.

`I26-TEST-TOKEN-ANALYZER` | r1/n1 | 1 | `.pdca/issue-26/rv1/attempts/1/solution-debug.log`, `.pdca/issue-26/rv1/attempts/1/solution-debug-token-fixed.log` | xUnit1051 устранён; повторная сборка код 0.

`I26-ACCEPTANCE-CASE-DRIFT` | r1/n1 | 0 | `.pdca/issue-26/rv1/attempts/1/benchmark-summary.md` | утверждённая команда выбирает 12 вместо 7, изменение категорий не входит в #26; DO → ACT.

## Changed files

- `.pdca/status/issue-26-2.md` → запись цикла.
- `src/nextorm.core/DataContext/Mapping/RowMaterializerBuilder.cs` → инициализация неявного struct ctor с проверкой формы.
- `src/nextorm.core/DataContext/Mapping/RowMapperFactory.cs` → явный opt-in из SQL-мапперов.
- `tests/nextorm.integration.tests/Sqlite/StructProjectionLiveTests.cs` → три добавленных теста; исходные проверки не изменены.
- `docs/specs/design/issue-26-benchmarks/NextORM.Benchmark.Issue26StreamingMaterializerBenchmark-report-github.md` → явно указанный отчёт из Git-объекта `7716ff962`, нормализованный blob идентичен; новая неиндексированная копия в текущем worktree (не изменяет результат сборок).
- `.pdca/issue-26/rv1/attempts/1/` → локальные логи, снимок diff, scoped design review; не индексируются.

## Git state

- status path: `.pdca/status/issue-26-2.md` — создан в этом цикле · `untracked`, не индексирован и не закоммичен.
- База кандидата: чистое дерево `feat/issue-26-struct-projection` на `afd041bc5795b127782514030414418ae1ed781a` до записи статуса; это также исходная база существующих тестов.
- Пауза на merge пользователя снята; локальный автокоммит разрешён только после положительного независимого CHECK. Push и merge со стороны контроллера запрещены. Три отслеживаемых исходных файла/теста изменены, восстановленный отчёт не отслеживается; ни один из четырёх не индексирован и не закоммичен.

## Progress log

2026-11-19T07:15:48Z | PLAN | revision 1 | attempt 0 | План готов и записан | .pdca/status/issue-26-2.md §PLAN record r1
2026-11-19T07:52:03Z | DO | revision 1 | attempt 1 | DO started | .pdca/status/issue-26-2.md §PLAN record r1
2026-11-19T07:59:01Z | DO | revision 1 | attempt 1 | SQLite-матрица на исходном дереве: 100/100, код 0; запущена принудительная пересборка для проверки расхождения со спецификацией | .pdca/issue-26/rv1/attempts/1/matrix-baseline.log
2026-11-19T08:14:15Z | DO | revision 1 | attempt 1 | Избирательная пересборка 0/0 и 103/103 SQLite; широкий селектор дал 3 инфраструктурных отказа контейнеров | .pdca/issue-26/rv1/attempts/1/baseline-rebuilt-tests.log
2026-11-19T08:14:15Z | DO | revision 1 | attempt 1 | Проба SQL runtime: ожидаемое падение mutable, 1/2 выполнено успешно, код 2 | .pdca/issue-26/rv1/attempts/1/runtime-probe-red.log
2026-11-19T08:14:15Z | DO | revision 1 | attempt 1 | Фикс общей SQL-материализации; CS1573 устранён | .pdca/issue-26/rv1/attempts/1/candidate-sqlite-xml-fixed.log
2026-11-19T08:14:15Z | DO | revision 1 | attempt 1 | xUnit1051 устранён; Debug 0/0, core 4343/4343, SQLite 106/106, коды 0 | .pdca/issue-26/rv1/attempts/1/candidate-sqlite-final.log
2026-11-19T08:14:15Z | DO | revision 1 | attempt 1 | Запущены последовательно capped integration и acceptance benchmark | .pdca/issue-26/rv1/attempts/1/integration-wrapper.log
2026-11-19T08:20:57Z | DO | revision 1 | attempt 1 | Notice: найден явно указанный исторический отчёт в Git-объекте; перенесён в неигнорируемый внутренний каталог, исходный checkout не открывался | .pdca/issue-26/rv1/attempts/1/historical-report-copy.log
2026-11-19T08:26:15Z | DO | revision 1 | attempt 1 | Capped integration: 8909, 0 падений, 198 пропусков, код 1 (skip budget 197) | .pdca/issue-26/rv1/attempts/1/integration-wrapper.log
2026-11-19T08:26:15Z | DO | revision 1 | attempt 1 | Acceptance: 12 выбрано вместо 7, 2 измерено, 10 ошибок настройки SQLite; код процесса 0 | .pdca/issue-26/rv1/attempts/1/benchmark-summary.md
2026-11-19T08:26:15Z | DO | revision 1 | attempt 1 | Evidence manifest: generate/validate/lint, коды 0/0/0; открытые строки сохранены | .pdca/issue-26/rv1/manifest.json
2026-11-19T08:26:15Z | DO | revision 1 | attempt 1 | DO → ACT: cannot finish; CHECK не запущен | .pdca/issue-26/rv1/attempts/1/do-result.md
2026-11-19T08:29:33Z | ACT | revision 1 | attempt 1 | Исход STOP (incomplete / blocked) записан; закрытие ожидает обязательную ретроспективу | .pdca/status/issue-26-2.md §ACT record
2026-11-19T08:38:27Z | ACT | revision 1 | attempt 1 | ACT closed: STOP (incomplete / blocked); ретроспектива записана, причины и незавершённые требования в §ACT record | .pdca/status/issue-26-2.md §Lessons learned
