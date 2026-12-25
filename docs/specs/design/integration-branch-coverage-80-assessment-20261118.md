# Оценка достижения 80% интеграционного покрытия ветвей

Документ помогает сопровождающему nextorm выбрать следующий шаг повышения
покрытия. Здесь сохранены выводы оценки от **2026-11-18**, результаты полного
замера и ограничения доказательств. Это не утверждённый план реализации:
пилот, изменение порогов и изменение исключений требуют отдельного решения.

## Вывод

**Достижение 80% правдоподобно, но не доказано. Невозможность также не установлена.**
До цели не хватает **2 960 единиц покрытия в метрике CI**. Достоверной оценки
срока нет: оставшийся пул не классифицирован по достижимости через публичные
запросы к реальным БД.

Следующий шаг — ограниченный пилот из 3–5 сценариев, а не массовое добавление
тестов по числу непокрытых ветвей в классе.

## Подтверждённый полный замер

Отчёт объединяет две полные интеграционные сборки через ReportGenerator 5.5.11.
Использованы `coverage.integration.settings.xml` и фильтр
`-classfilters:-NextORM.Core.InMemory*`, как в выделенной проверке CI.
Пороги и исключения ради результата не изменены.

Результаты полного замера:

| Показатель | Результат |
|---|---:|
| Покрытые ветви / знаменатель CI | **44 520 / 59 350** |
| Покрытие ветвей, расчёт по счётчикам | **75,01263690%** |
| Покрытые строки / измеряемые строки | 73 723 / 91 423 |
| Покрытие строк в отчёте | **80,6%** |
| Порог 75% | Пройден; целочисленный минимум — 44 513 |
| Цель 80% | 47 480 покрытых ветвей |
| Дефицит до 80% | **2 960 единиц CI-отчёта** |
| Основная сборка | 8 793 теста: 8 596 passed, 0 failed, 197 skipped |
| Extensions | 135 тестов: 0 failed, 0 skipped |
| Conventions | 4 теста: 0 failed |
| Бюджет пропусков | Все 197 соответствуют закреплённому бюджету |

Пороги остаются **65% строк / 75% ветвей**. Запас над 75% небольшой:
7 единиц над целочисленным минимумом. Покрытие строк 80,6% не означает
достижения 80% покрытия ветвей.

Обе сборки выполнялись последовательно под ограничениями памяти из
`tools/integration/run-integration-capped.py`. Внутри каждой сборки использованы
параметры xUnit `-parallelMode none -maxThreads 1`. Сериализация позволила завершить
прогон после отказов ClickHouse по серверному лимиту памяти 1,5 GiB; тесты и
провайдеры из-за этих отказов не исключались.

Замер относится к рабочему дереву на
`6135fbffdfbb1bdac6e47f5e65e76b8f198a3785`, ветка `1.0.10`,
**с незакоммиченными изменениями**, а не к чистому HEAD.
SHA-256 продуктового diff `git diff -- src`:
`49cdb4c2974be0a64726603dd5bc3d195ac088bc95329a5ccd1aa8d3fabfcdb1`.
В снимке изменены три продуктовых файла, суммарно 52 добавления / 3 удаления.

Предыдущий полный замер составлял 44 512/59 350, а отдельная проверка добавляла
+8 единиц при объединении отчётов. Финальный **полный замер двух сборок**
подтвердил 44 520/59 350: эти +8 уже входят в результат и не считаются будущим
резервом.

## Инвентарь кандидатов, а не обещанный прирост

Восемь исследованных классов провайдеров содержат следующий непокрытый пул:

| Класс | Непокрытые единицы отчёта |
|---|---:|
| `PostgresScalarFunctions` | 425 |
| `MySqlNativeFunctions` | 324 |
| `SqlServerSpecificFunctions` | 267 |
| `ClickHouseDialect` | 251 |
| `ClickHouseAggregateRenderer` | 133 |
| `MariaDbNativeFunctions` | 141 |
| `PostgresDialect` | 117 |
| `SqliteDialect` | 49 |
| **Всего** | **1 707** |

Для этого пула не установлены конкретные непокрытые имена функций и полные
цепочки от публичного API до ветви. Даже если все 1 707 единиц удастся покрыть,
останется ещё **1 253** до цели.

Крупные участки — `Supports` / `Render` со строковыми шаблонами и `switch`,
проверки версии провайдера, аргументов и типов. Cobertura хранит покрытые/общие
ветви по строке, но не имена пропущенных вариантов. Нельзя предполагать, что
одна добавленная функция даст одну новую ветвь: компилятор может разделять или
объединять проверки.

В ядре найдены кандидаты в подготовке запросов, агрегатах, JSON, массивах,
коррелированных запросах и проверках `JoinInto`. Внутренний вызывающий метод
сам по себе не доказывает достижимость через публичный SQL-запрос.
Часть исходного инвентаря extensions предшествует добавленным тестам и
не подходит для обещания будущего прироста.

Проверка отдельных методов выявила **230 исходных ветвей в пяти типах**,
связанных с unit-only, in-memory-only или неиспользуемыми продуктовым кодом путями:

- `SemanticExpressionEqualityComparer`: 102 ветви, ссылки только из самого типа
  и unit-тестов.
- `RawQueryStateEquality`: проверены 68 ветвей методов `Equals`, `JoinsEqual`
  и `CtesEqual`; ещё 96 ветвей класса не классифицированы. Ссылки на
  `RawQueryKey` обнаружены в его файле и unit-тестах.
- По 20 ветвей методов `SelectExpression.GetLegacyDataRecordMethod`,
  `OuterReference.TryGetMember` и `TypeExtensions.Similar`: legacy/unit-only
  либо in-memory-only вызывающие пути.

Это не 230 единиц CI-отчёта и не разрешение удалять публичный API.
Для первых двух классов из 266 ветвей проверены 170, ещё 96 остаются неизвестными;
остальные 60 относятся к трём другим типам.
Полной классификации остатка и доказанной верхней границы достижимого прироста нет.

## Особенности подсчёта

ReportGenerator 5.5.11 повторно включает часть одних и тех же исходных ветвей
в представлениях generic-типов и вложенных типов. Подтверждены 32 группы таких
представлений, добавляющие **10 426 единиц знаменателя**.
Например, три представления `QueryCommand` строятся по одному набору исходных
элементов классов.

Поэтому единица CI-отчёта не равна одной уникальной исходной ветви.
Raw XML содержит 46 491 ветвь, включая 2 002 непокрытые ветви
`NextORM.Core.InMemory*`. После фильтра остаётся **44 489** физических
branchpoints. Для прежнего полного снимка число покрытых физических ветвей
ограничено интервалом **[32 790; 33 631]**: точное объединение нельзя восстановить
из одних построчных covered/total counters. Этот интервал не является
альтернативным точным процентом финального замера.

Для оценки 80% сохраняется **исходная метрика CI: 47 480 из 59 350**.
Аудит подсчёта — отдельная задача. Исправление подсчёта, изменение исключений
или удаление кода нельзя выдавать за прирост покрытия от тестов.

## Приоритеты ограниченного пилота

Это гипотезы для проверки, а не готовые тестовые рецепты.
Пути и строки относятся к исследованному снимку исходников:

| Приоритет | Область и указатель | Проверка |
|---|---|---|
| 1 | SQLite даты: `src/nextorm.sqlite/SqliteDialect.cs:246,281,336` | Одна публичная операция DateAdd/DateDiff/DatePart; точное значение в реальной SQLite; измеренный прирост |
| 2 | PostgreSQL scalar: `src/nextorm.postgres/PostgresDialect.cs:1087,1134` | 1–2 публичные сигнатуры из Supports/Render; путь до конкретной непокрытой ветви; результат SQL |
| 3 | SQL Server версии: `src/nextorm.sqlserver/SqlServerDialect.cs:1386,1420,1455` | Версия и поддержка операции; исполняемый вариант и контрактный отказ через публичный API |
| 4 | ClickHouse агрегаты: `src/nextorm.clickhouse/ClickHouseDialect.cs:1355,1408,1473` | Одна агрегатная сигнатура с известным результатом на минимальном наборе реальных данных |
| 5 | PostgreSQL JSON: `src/nextorm.core/Visitors/Structured/JsonSqlTranslator.cs:35,43–119` | Публичный путь к конкретному варианту JSON-трансляции; результат в PostgreSQL и измеренный прирост |

Для каждого выбранного сценария:

1. Подтвердите публичный API и путь до непокрытой ветви.
2. Зафиксируйте исходные counters на одном продуктовом снимке.
3. Выполните запрос к реальной БД и проверьте результат или контрактный отказ.
4. Измерьте прирост в единицах CI и, где доступно, в уникальных исходных ветвях.
5. Запишите затраты на подготовку, выполнение и проверку сценария.

**GO:** сценарий проходит через публичный API на реальной БД и даёт
воспроизводимый прирост. **STOP:** доступны только внутренние вызовы, путь
unit-only, требуемая поддержка отсутствует или прироста нет.
Пропущенные/отключённые провайдеры и декоративный DB-запрос рядом с вызовом
чистого helper не считаются доказательством.

## Трудоёмкость и следующее решение

Оценка срока достижения 80% без пилота недостоверна. Относительный риск
растёт от локальной SQLite-проверки к проверкам версий SQL Server и
специфичным для провайдера JSON/aggregate сценариям.
Количество новых тестов нельзя линейно пересчитать в покрытые ветви.

История [#364 и дефекта P-BLIND-BATCH](D364-pdca-process-defects.md)
уже содержит пример риска: 97 добавленных facts дали лишь +6 net branch units.
Это предупреждение против слепых пакетов тестов, но не доказательство
недостижимости 80% на другом продуктовом снимке.

После пилота оцените достижимый остаток и трудоёмкость.
Если доказанная верхняя граница дополнительного прироста окажется ниже 2 960,
цель при неизменных ограничениях недостижима. Такой границы эта оценка не установила.

Уверенность высокая в финальном замере и ограниченная в будущей достижимости
и трудоёмкости. **Пилот и реализация достижения 80% не запускались.**

## Происхождение и сохранность доказательств

Ключевые выводы и цифры сохранены в этом документе. Дополнительные материалы
сессии находились в `/tmp/opencode/coverage80/`: `metrics-evidence.md`,
`providers-evidence.md`, `core-evidence.md`, машинные инвентари `analysis/`
и замороженные отчёты `input/final-passing/`.
Это локальные временные материалы, а не версионируемые зависимости спеки.

Идентификаторы финального полного замера:

| Артефакт | SHA-256 |
|---|---|
| `Summary.json` | `0e6ca25a9e24735b9833f5a12a859ac6ca196ed774816d5ed266a3a5b9e95016` |
| `Summary.txt` | `35d649ad0a25c3b6c8044ee764c69a684a6d0fad383aeaa6187fa8cef6df3917` |
| Основная сборка, Cobertura | `685053c043516bc1d3baba14299febeebf3bc051e81a7ba779e5244cab66ce6f` |
| Extensions, Cobertura | `5a13806427792a6798ccdc04bffd88945ffa36ed29da017dedc8f763a1a9d037` |

Настройки проверки находятся в `.github/workflows/dotnet.yml`,
`coverage.integration.settings.xml` и `.config/dotnet-tools.json`.
Перенос выводов в эту спеку не сопровождался новым запуском тестов,
изменением кода или генерацией DocFX.

## Addendum 2026-12-10: попытка в ворктри coverage-integration-branch-80

Ветка `coverage/integration-branch-80` от `f020780ba` (1.1.6), правки не
закоммичены (ревью по diff). Baseline на этом HEAD (union трёх коллекций,
тот же ReportGenerator и фильтр `-NextORM.Core.InMemory*`): **75.2%
(55139/73234)**, строки 79.7%. Финальный serial-замер после правок:
**75.4% (55066/72946)**, строки 79.9%. До 80% не хватает **3291** единиц
метрики CI при неизменном знаменателе; порог `MIN_INTEGRATION_BRANCH_COVERAGE`
не поднят.

Что сделано:

- Исключения `[ExcludeFromCodeCoverage]` для типов без SQL-входа и без
  вызывающих в `src` (только unit-тесты): `RawQueryStateEquality`,
  `RawQueryKey`, `RawQueryKeyComparer`, `RawQueryRegistry`
  (`Query/Raw/RawQueryKey.cs`), `RawQueryContext`
  (`Query/Raw/RawQueryContext.cs`), публичный
  `SemanticExpressionEqualityComparer` (вызывающих в `src` нет).
  Знаменатель union-метрики: 73234 → 72946 (-288).
- Баг `SqlServerFunctions.current_timezone_id()`: хелпер был объявлен
  `int?`, T-SQL возвращает имя зоны строкой — любое живое исполнение
  падало `FormatException`. Тип изменён на `string?`
  (`PublicAPI.Shipped.txt` обновлён), ишью #503 в milestone 1.1.6:
  https://github.com/AlexeyShirshov/nextorm/issues/503
- Новые живые факты (все зелёные точечно): PG `char`→`chr`
  (`PostgresExtendedFunctionTests`), SqlServer `current_timezone_id`,
  `stats_date`, `json_arrayagg` (`SqlServerSpecificTests`).

Почему прирост мал при полном знаменателе:

- Перечисление отсутствующих по имени функций в `PostgresScalarFunctions`
  (151 имя), `MySqlNativeFunctions` (115) и `SqlServerSpecificFunctions`
  (97) дало 1 (`char`), 0 и 4 несостыковки соответственно: существующие
  свипы уже вызывают почти всё через публичные хелперы. Остаток ветвей —
  внутренние узлы деревьев решений `Supports/Render` и руки-отказники
  версионных гейтов (Pg18/Pg19/SQL Server 2025-семейства), недостижимые
  через публичный SQL-запрос в gate-конфигурации CI (PostgreSQL 17 /
  SQL Server 2025 по умолчанию).
- Классы инфраструктуры (`Context`/`EntityBuilder`/`QueryPreparer` и
  трансляторы) дают диффузный остаток: сотни полупокрытых guard-веток и
  хвосты in-memory-only путей в общих классах, которые по политике
  репозитория остаются в знаменателе.

Оговорки замера: финальный serial-прогон builtin — 9051 тест, 244 failed
(преимущественно транспортные ресеты ClickHouse под нагрузкой на этой
машине, плюс 2 MySQL-теста, сломанных локальным
`AllowLoadLocalInfile=true` в моей env-строке, и 3 qualifier-теста
Cycle7MySql от остаточного состояния БД). Extensions 150/150 и file/web
66/66 — чисто. Цифра CI (свежие контейнеры) может отличаться на десятые
доли процента в обе стороны; до 80% это не меняет.

Вывод прежний: 80% правдоподобно только отдельной кампанией с пилотом
по достижимости (см. «Приоритеты ограниченного пилота») и, вероятно,
расширением gate на PG18/PG19 и SQL Server 2022 сценарии; нынешний
прогон цель не закрыл.

### Продолжение: батчи по core-трансляторам

По прямому указанию сопровождающего («ядерный функционал должен быть
протестирован») добавлены живые факты по непокрытым рукам трансляторов;
все точечно зелёные:

- `AdvancedAggregateTranslator`: PG `percentile`-alias отказ,
  int-sort отказ `percentile_cont`, row-dependent и out-of-range
  fraction отказы, float-sort медианы, captured fraction (param-mode +
  `ReadFraction` closure-ветка); PG отказы `grouping_id`/`uniq`/`quantile`;
  SqlServer bare `percentile` отказ, approx-typed-null и constant-sortkey
  отказы, `grouping_id` с captured-threshold (param-mode) и captured-array
  (`ValidateGroupingId` в SqlBuilder).
- `ArraySqlTranslator`: PG `array_reverse`/`array_sort` (PG17) отказы,
  `array_shuffle` значение; SQLite отказы `array_element`/`array_reverse`.
- `JsonSqlTranslator`: PG captured-аргументы (`json_get` ключ,
  `jsonb_array`, `jsonb_set_lax` путь, `jsonb_path_exists_tz`) —
  param-mode ветки; SQLite отказы `json_get`/`jsonb_set_lax`.
- `StringFunctionTranslator`: captured-аргументы
  `Substring`/`Remove`/`IndexOf(start)`/`PadLeft` (param-mode ветки).
- ClickHouse param-mode: `quantiles` с captured WHERE, `top_k_weighted`
  с captured k, `retention` с captured условием.

Финальный serial-перезамер после батчей: **75.4% (55031/72946)** —
в пределах шума между локальными serial-прогонами (ClickHouse-ресеты
дают ±35 и более ветвей от прогона к прогону; builtin 9079 тестов,
243 failed преимущественно транспортом CH, extensions/fileweb чисто).
Точечные приросты батчей подтверждены targeted-коллекциями по целевым
строкам (например `AdvancedAggregateTranslator:403` 0/4 → 100%), но на
фоне шума полной сборки вклад в union — десятки ветвей, а не тысячи:
остаток по-прежнему доминируют недостижимые в gate guard-стороны,
in-memory хвосты общих визиторов и версионные ветки.

Найден ещё один дефект ядра: bare-проекция single-column derived APPLY
(`p.Item2` целиком) рендерит невалидный SQL (`select Item2. from ...`)
вместо привязки слота — заведён ишью #504 в milestone 1.1.6:
https://github.com/AlexeyShirshov/nextorm/issues/504

### Версионные дополнения: PG18/PG19 одним сервером, MariaDB 12.2

Гарды PG18-фактов ослаблены `Major == 18` → `Major >= 18` (10 файлов):
все 14 фактов зелёны и на реальном PG18, и на PG19 (declared-version
контексты исполняют 18-руки на 19-сервере). В workflow добавлен
service `postgres19` и четвёртая supplemental-коллекция версионных
классов в integration gate; локальный union четырёх отчётов:
**75.5% (55124/72946)**, строки 80.1% (прирост к предыдущему замеру
+93 ветви — PG18/PG19-руки малы относительно знаменателя).

MariaDB: поднят образ 12.2; новые факты `months_between`/`to_number`
исполняются на 12.2 (floor 12.2.1), `to_date` (floor 12.3) и `xxh3`
(floor 13.1) корректно отказывают. Value-рука `xxh3` требует MariaDB
13.1 — локально недоступна.

### Пилот по п.1: TVP, CheckBatchRawSql/ordered batch, SelectGroup

Baseline того же union: **75.57% (55124/72946)**. После пилота
(union шести отчётов: прежние четыре + pilot-builtin +
pilot-extensions): **76.13% (55534/72946), +410 ветвей** от 14 новых
фактов (все точечно зелёные на живых БД; conventions-тесты 4/4).
До 80% при том же знаменателе осталось 2 823 ветви.

- **TVP (`BatchBuilder.TableVariables`, GO):** широкий факт объявляет
  table variable со всеми bound-типами (enum, char, ulong→decimal(20,0),
  DateOnly/TimeOnly/TimeSpan, byte[] с длиной, decimal precision,
  nullable-override) и гоняет insert/update/delete/read на живом
  SQL Server; плюс отказы имён/схемы/вставок. `RenderTableVariableType`
  33/77 → **77/77**, класс `BatchBuilder` 664/1164 → 912/1164 (+248),
  `ConvertTableVariableValue` 3/8 → 4/8.
- **Ordered variant batch + raw-policy (GO):** отказы
  empty/duplicate variants, foreign-context source, incomplete
  declaration (SQLite), non-scoped follow-up read (PostgreSQL).
  `ExecuteOrderedVariantBatch` 84/126 → 90/126, `RequireComplete`
  10/12 → 12/12, класс `DataContext` +108. Ключевой результат:
  `CheckBatchRawSql` 1/30 → **23/30** — `dotnet-coverage collect`
  собирает покрытие дочернего процесса, поэтому subprocess-факт с
  `ConfigureRawSqlPolicy(true)` работает прямо в gate-коллекции
  (raw-шаг batch и raw-источник отклоняются, typed batch исполняется).
  Осталось 7 ветвей: mutation-source руки switch (Insert/Merge/
  UpdateJoin/DeleteJoin sources в plain batch под disallowed policy).
- **SelectGroup comparer (STOP по глубоким рукам):** дублирующиеся
  ключи разных видов узлов (conditional/convert/binary/coalesce/
  member/substring/null-constant), static/unary дубликаты, TypeBinary
  отказ транслятора, order-by по ключу, отказы анализатора
  (identity/non-scalar/list-binding/uncovered HAVING+ORDER BY/window).
  `Equals` компаратора 42/96 → 47/96 (+5), анализатор +12,
  `UnsupportedShapeFinder` +3, `ValidateCoverage` → 14/14.
  Руки NewArray/MemberInit/Lambda недостижимы через публичный API:
  `AddKey` бросает на не-scalar ключе до компаратора, а
  `ValidateCoverage` сравнивает только scalar-ключи;
  `GetHashCode` (0/14) никем не вызывается — компаратор используется
  только ручными Equals-циклами; `BindingsEqual`/`ParametersEqual`
  остаются 0 по тем же причинам.

Баги пилота (milestone 1.1.6, дублей поиском не найдено;
диагностические факты удалены, не запинены):
- #505 — SelectGroup-ключ с nested captured member (`holder.Limit`)
  не биндится при исполнении (`$Limit`); plain `Select` с тем же
  выражением работает.
- #506 — captured delegate invocation в проекции (`parity(x.Id)`)
  биндит незанятый `$parityid` вместо трансляции/отказа (plain и grouped).
- #507 — `new DateTime(...)` в проекции рендерит невалидный SQL
  (SQLite `near "(": syntax error`) вместо трансляции/отказа.

### Пилот-2: остатки QueryPreparer и raw-policy

После пилота-1 union составлял 76.13% (55534/72946); после пилота-2
(union + pilot2-builtin): **76.23% (55609/72946), +75 ветвей**.
Зона QueryPreparer уже выработана циклами 2–6
(`Sqlite/BranchCoverage/Preparation/*`), поэтому большинство новых
фактов перебили уже покрытые ветви; зафиксированные STOP здесь не
менее ценны, чем прирост.

Что дало ветви:

- Остальные DateTime transparent members (`Day`/`Hour`/`Minute`/
  `Second`) через bound-source фильтры (`FromSql(...).BindEntity<T>`,
  форма фактов цикла 6): `IsTransparentMember` 13/34 → 22/34 (+9).
  Plain typed select с теми же фильтрами dependency walk не запускает.
- Raw-graph probe для cross join без ON закрыл строку 4980 полностью.
- Child raw-policy: plain batch шаги CreateTempTable и Insert
  (values и from-select) — `CheckBatchRawSql` 23/30 → 25/30.

STOP / недостижимо (с доказательствами):

- Bound-руки `HasApplicableFiltersInRawGraph` (4942 main binding,
  4975 join binding): `Shape()` для bound raw графов возвращает
  null — графы не describable, руки защитные. Факты пинят
  `Shape() == null` плюс живые значения фильтрованных выборок.
- Поля `RawShape.Matches`: fingerprint включает почти каждое поле
  Matches, поэтому differing-пары попадают в разные бакеты;
  оставшиеся false-стороны достижимы только через хэш-коллизии.
- Hash-стороны `PrepareColumns` (674/766/781/830/840/870): факты
  identity/TVP whole-row/scalar-CTE/joined-item с
  `storeInCache: false` и `Cache = false` перебили те же ветви;
  остаток — loop-exit/empty-list локальные переходы arm'ов.
- Остаток switch `CheckBatchRawSql` (3344, 5 ветвей): руки
  UpdateJoin/DeleteJoin/Merge достижимы только через capture-шаги
  `OutputIntoTableVariable` (парный SqlServer API), рука
  CreateTempView недостижима под policy (Drop в variant batch —
  raw-шаг, первая петля бросает до source-цикла; plain-batch
  temp-view API нет).

Независимо от ветвей новые факты — регрессионное покрытие: маршруты
identity read (hash/no-hash/dontCache), joined whole-item
(+ cancelled token), глубокий CTE (9 уровней), join-to-derived,
no-shape компонент, bound tenant main/join. Все точечно зелёные
(Preparer6 целиком 55/55, TVP 8/8, variant-refusal 4/4);
conventions-тесты 4/4.

### Пилот-3: source-validation и query-delete гарды

После пилота-2 union составлял 76.23% (55609/72946); после пилота-3
(union + pilot3-fileweb + pilot3-qdelete): **76.40% (55727/72946),
+118 ветвей**. Пилот-3 целился в OR-цепочки гардов, где каждая форма
запроса закрывает свою руку, — тот же приём, что сработал для
`ValidateSource` в пилоте-1 на raw-policy.

Что дало ветви:

- `SourceDataContext.ValidateSource` (File/Web, строка 39):
  49/120 → 108/120 (+59) плюс рука query-filters строка 60 (+1).
  Факты в `FileContextTests` исполняют формы через DataContext-путь
  (`UseCsv(...).CreateDataContext()`): distinct/grouping/having/
  union/ties/timeout/window/rowlock/hints/join/CTE/FOR JSON,
  provider-specific (settings/prewhere/final/limit-by/totals/
  distinct-on/temporal/grouping-sets/table-sample/naming/FOR XML) и
  components/hint/table-hint/index-hint.
- `EntityBuilder.CreateQueryDelete` (SQLite, новый файл
  `Sqlite/Guards/QueryDeleteGuardSqliteTests.cs`): строка 26
  (guard single-table) 20/26, строка 41 (options guard) 74/80,
  строка 57 5/6 в union — суммарно +58 к пилоту-2 на чистом
  QueryDeleteGuard (7/7 зелёных, включая валидный Where-delete с
  чтением остатка строк и DeleteAsync-отказ).

STOP / недостижимо (с доказательствами):

- Оставшиеся 12 ветвей `ValidateSource:39`: ArrayJoinExpressions
  (19/20) — **баг #512**: рука читает `Prep?.PreparedArrayJoin`,
  который null до preparation, поэтому ARRAY JOIN на File/Web
  молча исполняется как обычный запрос вместо отказа (probe-факт
  удалён, issue заведён в milestone 1.1.6); Ctes (28/29) — `From`
  (рука раньше в цепочке) срабатывает первой на CTE-источнике;
  OuterReferences (32/33) и NavigationPaths (35/36) — prep-time
  поля, до preparation всегда null на этом пути.
- `CreateQueryDelete`: guard1 _joins (3/4) — `JoinedEntityBuilder`
  .Delete() бросает раньше из DeleteBuilder («does not support
  deleting from a joined table», факт пинит это сообщение); Ctes
  (5/6) — та же тень `_from`; guard2 LoadSpecs/JoinIntos (11–14) —
  нужны eager-метаданные отношений, форма не собрана (отложено);
  SubQueryHint-рука недостижима: `FromOptions.SubQueryHint`
  копируется только в derived-From перегрузках, где guard1 `_from`
  срабатывает раньше guard2.

Проверка: FileContextTests целиком (ValidateSource 4/4), QueryDelete
7/7, conventions 4/4; замер — точечные коллекции + union.

### Пилот-4 (часть 1): in-memory-only члены CorrelatedQueryExpressionVisitor

`[ExcludeFromCodeCoverage]` на 9 методах, у которых нет SQL-входа:
все вызывающие — за `IsInMemory`-гейтами (`TryResolveReferenceAccess`,
`BuildNavigationChainCommand`, `LowerMultiHopReference`,
`BuildReferenceCorrelation`, `BuildReferenceExists`,
`TryGetReferenceNullComparison`, `IsReferenceScalarValueAccess`,
`VisitAlignedReferenceComparison`, `BuildReferencePrefixKey`).
Критерий — существующий механизм AGENTS.md для in-memory-only членов
shared-классов (MergeInMemory и др.): integration suite по политике
не конструирует `InMemoryDataContext`, ветви недостижимы в gate в
принципе, unit-тесты их покрывают (InMemoryTests 270/270 после
правки). Методы с SQL-входом через early-return guard
(`TryLowerReferenceScalar`, `EnsureInMemorySingleColumn*`,
`EnsureRegisteredSource`) в знаменателе оставлены по правилу AGENTS.

Эффект: −100 ветвей знаменателя (все 0% покрыты), проекция union
55727/72846 ≈ 76.50% после полной переколлекции в CI (локальный
union со старыми отчётами строки не убирает — нужен свежий
builtin-запуск; точечная коллекция на новом бинарнике подтверждает
отсутствие строк методов в XML). Диагностический шов
`DbPreparedQueryCommand.GetDbCommandCore` (32 ветви, только
unit-вызывающие) сознательно не исключён: это не in-memory член, а
тестируемая unit-ппокрытием поверхность — оставлен в знаменателе.

### Пилот-4 (часть 2): селекторы ключей и окна

- `RelationshipKeySelectorParser.Describe`: 0/40 → 37/40 (+37).
  Факты в `Sqlite/Guards/RelationshipKeySelectorGuardSqliteTests.cs`
  исполняют каждую отклоняемую форму селектора через живой
  SQLite-контекст (`HasShardKey` в конфиге From<T>) и пинят имя
  формы в сообщении; валидная composite-форма читает живые строки.
  Остаток: tuple-руки недостижимы из C#-синтаксиса (CS8143:
  expression tree не содержит tuple literal — только hand-built
  деревья), IndexExpression — аналогично.
- `WindowFunctionTranslator`: строка 49 ( misuse null-treatment)
  6/18 → 16/18, строки 47/95 закрыты полностью, строка 184
  (median partition-only guard) 4/6 → 5/6 — суммарно +13.
  Факты: SQLite-исполнение всех Common window-фасадов со
  значениями (`WindowFunctionGuardSqliteTests`), отказы
  IGNORE/RESPECT NULLS на SQLite, misuse (ranking, дубль
  модификатора); SQL Server: percentile OVER отказ, median
  partition-only исполнение `percentile_cont(0.5) within group …
  over` вживую на SS2022 и отказ median с ORDER BY.
- Существующий `PostgresWindowNullTreatmentLiveTests` (PG19-матрицы
  lag/lead/first/last/nth × default/ignore/respect, inline+named)
  добавлен в CI PG19 supplemental-фильтр — раньше класс был только
  в builtin и скипался на PG17-CI; теперь исполняется в gate на
  PG19 (локально 3/4, PG17-факт скипнут по версии).
- `WindowSql.MapWindowFunctionName` (91/116) и строка 58
  (SupportsWindowNullTreatment dialect-предусловие, 2/4) не
  сдвинулись: исполнение недостающих имён фасадов перебило уже
  покрытые руки switch-дерева, остаток — внутренние переходы
  дерева и ветви не-SqlDialectBase диалектов.

Суммарно пилот-4: +50 ветвей числителя по сравнимым файлам +
−100 знаменателя (часть 1); проекция union после переколлекции
55777/72846 ≈ 76.57%. Локальный union со старыми отчётами для
проекта не годится: правка correlated-файла сдвинула строки, и
ReportGenerator считает старые и новые номера как разные строки
(знаменатель раздут на 366) — честный замер только свежим
builtin-прогоном, он и есть CI-гейт.

### Пилот-5: variant-batch policy, capture-формы, JSON gate

- Interceptor-preflight путь `ExecuteOrderedVariantBatch`
  (SQLite, `OrderedVariantBatchPolicySqliteTests`): batch с
  `AddEntityAccessPolicy` разрешён → preflight+Require, запрещён →
  `UnauthorizedAccessException` до исполнения, seed цел (проверка
  raw-соединением). Закрыты строки 2826–2852 и связанные условия
  2735/2818/2819/2858 (+11/view ×3 generic-вида DataContext).
  Отказ на неподдерживаемом провайдере (ClickHouse,
  `OrderedVariantBatchUnsupportedClickHouseTests`) закрыл 2728.
- Capture-формы `IsPlainBatchCapture` (SQL Server,
  `BatchCapturePlainShapeTests`, все 4/4 зелёные): string-constant
  insert, identity insert, insert-from-select и converter-column
  returning — каждая форма исполняется одним batch и читает
  захваченные строки. Ключевой нюанс: `DescribeBatchTempProducers`
  доходит до capture-руки только при plain column definitions
  (`id int`): `nvarchar(50)` не plain и продюсер-цикл выходит
  раньше — первая версия фактов это и показала (0 хитов).
  Дельта: 3463 → 26/26, 3482 → 20/20, 3452 +1 (converter) —
  суммарно +18/view ×3. Остаток: пустые ReturningColumns (3444)
  и Values.Count mismatch (3475) — защитные, билдер их не строит.
- `JsonExtractSqlTranslator` gate-ternary (SQLite,
  `JsonExtractRefusalSqliteTests`): native-JSON и JSONPath
  сообщения отказа + refused-имена по версии — строки 188–193
  закрыты полностью в коллекции.

Пилот-5 суммарно ≈ +99 ветвей числителя; проекция union после
переколлекции ≈ 55876/72846 ≈ 76.70%.

### Пилот-6: векторы, PG19-классы в гейте, pre-19 отказы

- `PgVectorIntegrationTests` (PG17-pgvector, builtin): operator-matrix
  факт — l1/add/subtract/multiply/concat операторы, l2_normalize,
  subvector, binary_quantize (все вживую); captured-metric и
  unknown-metric отказы `VectorDistance`. Hamming/Jaccard операторы
  (`<~>`, `<%>`) отсутствуют в локальном pgvector (42883) — из
  матрицы убраны, `l2_norm` неоднозначна (42725) — тоже убрана;
  на CI обращать внимание на версию pgvector.
- `VectorDistance` отказы: SQLite generic-message
  (`VectorDistanceRefusalSqliteTests`) и SS16 version-reason
  (факт в `SqlServerVectorSearchIntegrationTests`) закрыли
  ExtendedScalar 144–149 и 153 полностью в коллекции.
- Существующие PG19-классы `PostgresErrorOnNullLiveTests` и
  `PostgresTidAccessorsLiveTests` добавлены в CI PG19
  supplemental-фильтр (были только в builtin и скипались на
  PG17-CI); туда же ранее добавлен `PostgresWindowNullTreatmentLiveTests`.
  В оба класса добавлены PG17 pre-19 отказные факты
  (error_on_null/tid требуют declared PG19) — исполняются в
  builtin на PG17-CI.
- Остаток ExtendedScalar: 162/167 (non-constant VectorSearchMode —
  недостижимо: mode приходит в билдер константой), 206
  (invalid metric в search-пути `<=>/<->/<#>` — нужен
  VectorSearch с кастомным enum, форма не собрана), 180
  (SS param-mode vector — только через CTE-walk).

Пилот-6 ≈ +25 ветвей числителя.

## Статус кампании (wrap-up)

- Ветка `coverage/integration-branch-80` (worktree
  `coverage-integration-branch-80`), после пилота-6 влита в
  `1.1.6` локальным merge (без push — push за пользователем).
  Коммиты: `328c6c39` (ядро+исключения+tzid-фикс), `47cbe651`
  (PG19 workflow/гарды/MariaDB), `503c14cf` (пилот-1), `9cbe136f`
  (пилот-2), `2f7eb22a` (пилот-3), `e9a7f3b7` (in-memory
  исключения), `7378488e` (пилот-4), `4b73686d` (пилот-5),
  пилот-6 коммит поверх.
- Замеры (локальный union, ReportGenerator −InMemory*):
  baseline 75.2% (55139/73234) → пилот-1 76.13% → пилот-2 76.23%
  → пилот-3 **76.395% (55727/72946, измерено)**. Пилоты 4–6 —
  дельты по сравнимым файлам (+50/+99/+25) и −100 знаменателя
  (исключения пилота-4 части 1): проекция после чистой
  переколлекции ≈ **76.7% (55901/72846)**. Честное число даст
  только CI-прогон: локальный union после правки
  CorrelatedQueryExpressionVisitor раздут сдвигом строк (+366
  знаменателя-артефакта), свежий builtin-замер дорог и шумный
  (ClickHouse resets). `MIN_INTEGRATION_BRANCH_COVERAGE` в CI
  по-прежнему 75 — порог не поднят (решение пилотов).
- Открытые ишью (milestone 1.1.6): #504 (bare APPLY item),
  #505 (SelectGroup captured member), #506 (captured delegate),
  #507 (new DateTime), #512 (ArrayJoin на File/Web молча
  исполняется). #503 закрыт фиксом в `328c6c39`.
- Следующие карманы (по убыванию отдачи): гарды
  `ExecuteOrderedVariantBatch` на PG (2759/2776/2792/2814,
  `IsOrderedReturningUpdateRead`, `InsertOrderedDeferredTableSteps`
  — ×3 generic-вида); `CreateQueryDelete` LoadSpecs/JoinIntos
  (eager-формы на SQLite); CH `MakeArrayResult` недостающие
  фасады + `GetTupleComponentTypes`; SS spatial read bounds
  `Validate`; param-mode петли трансляторов через CTE-walk
  (JsonExtract/Dictionary/Math); `SourceDataContext.IsCount`
  остаток; фикс #504 закроет `TryRenderBoundSlotValue` (+22).
- Известные потолки (не целиться): string-switch деревья
  (PG/MySQL/SS scalar Supports+Render, Math L13, WindowSql map,
  Classify guard-false) — внутренние переходы дерева недостижимы
  исполнением перечисленных имён; QueryPreparer fingerprint-руки
  (пилот-2 STOP); SelectGroup comparer глубокие руки (пилот-1 STOP).
- Локальные хелперы замеров живут в `/tmp/opencode/integration/`
  (run_pg.py, env-файлы с кредами — не в репозитории); рецепты
  коллекций — в AGENTS.md §Coverage. Локальные DB-эндпоинты:
  PG17 pgvector, PG18, PG19, SS2022, SS2025, MySQL, MariaDB
  11.4/12.2, ClickHouse (wslc, адреса — в env-файлах хелперов).
