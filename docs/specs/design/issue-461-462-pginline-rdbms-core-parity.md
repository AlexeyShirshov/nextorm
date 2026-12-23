# PgInline: паритет по RDBMS Core — инвентаризация дыр

- Статус: **draft (аудит)** — код по этому спеку ещё не пишется; нужен апрув владельца на объём и на текст GitHub-issue (§8).
- Дата: 2026-12-23. Ветка: `issue-461-462-pginline` (после merge `1.2.3`, коммит `d9e97689`).
- Требование владельца: «PgInline должен поддерживать все фичи rdbms.core».
- Связано: #461, #462 (standalone `nextorm.pginline` provider).

## 1. Объём требования

«RDBMS Core» — секция таксономии фич в `docs/features/feature-matrix.md:73-96` и
`docs/features/provider-registry.md:73`: **41 фича**, которую поддерживают все семь SQL-провайдеров,
плюс **Shared Core — 14 фич** (`feature-matrix.md:42-54`), итого **55**. Именно этот набор —
критерий паритета. PgInline сегодня сознательно вне матрицы:
`docs/connecting-providers/overview.md:43` — «it executes a limited set of PostgreSQL shapes».

## 2. Как устроено исполнение PgInline (база аудита)

- `PgInlineDataContext : DataContext` (core), диалект — `PostgresDialect.Instance`
  (`src/nextorm.pginline/PgInline/PgInlineDataContext.cs:23,69`). Оверрайдов всего два:
  `CreateDbConnection` и `CreateParam` (`:74-85`). Генерация SQL, планер, метаданные,
  интерцепторы и терминалы — общие с Npgsql-путём (`PostgresDataContext`).
- Исполнение — ADO-фасад: `PgInlineDbCommand` (`PgInlineDbCommand.cs:147-175`) переводит
  `@name`→`$n` и конвертирует значения через `PgInlineSqlTranslator.ToPgParameter`, движок
  выполняет настоящий PostgreSQL, `PgInlineDbDataReader` отдаёт буферизованные строки.
- Следствие: все compose-фичи (джойны, set-ops, CTE, window, LINQ-операторы, raw SQL) работают
  «по построению» ровно до мест, где значение параметра не биндится или значение колонки не
  материализуется. Дыры концентрируются в этих двух конвертерах, а не в генерации.

## 3. Инвентаризация по строкам матрицы

Легенда: **[S]** — работает по построению (общая генерация + скалярный путь), нужна живая
подтверждающая проверка [V]; **[G]** — есть дыра (ссылки на каталог §4).

### Shared Core (14)

| Фичи | Статус | Примечание |
|---|---|---|
| QCC-001 Where, QCC-003 Select, QCC-004 OrderBy, QCC-005 Offset/Limit | [S] | скалярные параметры; `byte`/`ushort`-свойства упираются в B1 |
| QEX-001 Prepared command, QEX-002 ToListAsync, QEX-003 ToAsyncEnumerable | [S] | `Prepare()` — no-op (`PgInlineDbCommand.cs:126`); async-обёртки базового DbDataReader над буфером |
| QLN-001, QLN-002 (AsQueryable / IRepository-источник) | [S] | тот же планер |
| DCX-001 IDataContext+dispose, DCX-002 DI | [S] | refcounted engine (`PgInlineDataContext.cs:25-47`) |
| DMP-001 Bind mapped CLR properties | [S]+[G] | скаляры — ок; типизированные массивы/ranges/векторы — B2–B4, R2–R5 |
| SPE-001 planning/execution roles | [S] | базовый `DataContext` |
| PIN-005 EDM export без подключения | [S] | пакет `nextorm.edm`, от провайдера не зависит |

### RDBMS Core (41)

| Фичи | Статус | Примечание |
|---|---|---|
| QCC-002 `??` в фильтре | [S] | COALESCE в генерации |
| QCC-006/007/008/010 joins; QCC-014/019/020/021 set-ops | [S] | генерация общая; сервер — настоящий PostgreSQL |
| QCC-022/023/024 keyed set-ops (UnionBy/IntersectBy/ExceptBy, добавлены в 1.2.3) | [S]+[V] | row_number-обёртка генерируется core; живой тест обязателен |
| QCC-011 GroupBy+count; QFN-001 count() | [S] | count → bigint/Int64 (OID 20 в ридере) |
| QCC-012 CTE; QCC-016 ROW_NUMBER() | [S] | генерация общая |
| QEX-004 WriteJson, QEX-005 WriteCsv (flat projection) | [S]+[G] | семантика потоковых терминалов над буфером — ок; плоские проекции с interval/range/vector/money колонками — R3–R5, R8 |
| QFN-002 avg(x) | [S]+[G] | avg(int/numeric) → numeric ✓; avg(timestamp) → interval → дыра R3 |
| QLN-003 LINQ Join | [S] | тот же планер |
| QSL-001/002/003 FromSql / WithSql / параметры в raw SQL | [S]+[V] | транслятор понимает только `@name` из плана; соглашения по `$n` в пользовательском SQL подтвердить живым тестом |
| DCX-003 DataContextBuilder | [S] | `UsePgInline(dataDirectory)` |
| DMP-002 rename поля; DMP-003 MappingVariant | [S] | метаданные/планер общие |
| DOB-001/002 logging + IQueryInterceptor; DOB-004 preparation interceptor; DOB-005 entity access policy | [S] | хуки в базовом `DataContext` вокруг DbCommand |
| DOB-003 IConnectionInterceptor | [V] | проверить, что открытие фасада (`PgInlineDbConnection.Open`) проходит через тот же путь перехвата, что у остальных провайдеров (E5) |
| DWR-001 insert с явным ключом; DWR-002 update константой; DWR-003 delete по предикату | [S] | задокументированы и покрыты тестами (`docs/connecting-providers/pginline.md:39-57`) |
| DWR-012 Portable bulk insert | [S]+[G] | portable-режим core идёт через DbCommand; упирается в B1–B4 для типизированных колонок. COPY-режимы — postgres-специфика, вне объёма (§7) |
| DCM-001 ExecuteRaw (параметризованный) | [S]+[V] | фасадная команда; соглашения по плейсхолдерам подтвердить живым тестом |
| SPE-002 ISqlDialect; SPE-003 IQueryComponent.BuildQuery | [S] | диалект форвардится из `nextorm.postgres.sql` |
| PEX-001/002 SelectGroup/SelectGroupHaving (extensions); PEX-003 SelectWhereMin/Max (extensions) | [S] | генерация extensions/core общая; живой тест |

Итог инвентаризации: генерационных дыр нет ни одной — все пробелы в binding (B), материализации
(R) и сопутствующих путях (E). Ни одна строка не подтверждена живым прогоном имеющегося набора
тестов, кроме базовых insert/update/delete/transaction shape из `pginline.md`.

## 4. Каталог дыр

### Binding — `PgInlineSqlTranslator.ToPgParameter` (`PgInlineSqlTranslator.cs:123-156`)

- **B1. Скалярные `byte`, `sbyte`, `ushort` отсутствуют** — `NotSupportedException` на любом
  запросе/свойстве этих типов (есть short/int/long/uint/ulong/float/double/decimal).
- **B2. Массивы — только `int[]`** (`:150`). Нет `long[]`, `short[]`, `string[]`, `Guid[]`,
  `bool[]`, `float[]`, `double[]`, `decimal[]`, `uint[]`, `DateTime[]`, `DateOnly[]`,
  `TimeOnly[]`, `DateTimeOffset[]`, `bytea[]`. Для текстовых элементов нужен корректный
  array-literal с quoting/escaping (запятые, кавычки, backslash в строках).
- **B3. Векторные массивы** (`PgVector[]` и др.) не биндятся; на Npgsql-пути для них есть
  `PostgresVectorArrays` (`src/nextorm.postgres/Vector/PostgresVectorArrays.cs:16`).
- **B4. Range-значения не биндятся**: `RangeColumns` (overlaps) и range-литералы из 1.2.3
  (`src/nextorm.core/Visitors/Ranges/RangeColumnsSqlTranslator.cs`) порождают параметры,
  которых нет в свитче; нужен PG-текстовый формат диапазона с формами бесконечности.
- **B5. `TimeSpan` (interval) не биндится** — интервальная арифметика в фильтрах падает.
- **B6. Семантика `uint→Oid`, `ulong→Xid8`** (`:130-131`) — до-существующая; сравнения с
  int8-колонками держатся на серверных кастах. Помечена на проверку, не обязательно на переделку.

### Материализация — `PgInlineDbDataReader` (`PgInlineDbDataReader.cs:181-218,345-376`)

- **R1. Нет оверрайда `GetFieldValue<T>`** — работает дефолтное преобразование DbDataReader
  поверх `GetValue`; кастомные CLR-типы (векторы, ranges, enum, TimeSpan) им не обслуживаются.
- **R2. OID массивов неполны**: есть 1000/1005/1007/1009/1015/1016/1021/1022/1115/1182/1185/2951;
  нет numeric[] (1231), bytea[] (1001), time[] (1183), oid[] (1028), timetz[] (1270) и др. —
  всё падает в `_result.Get<object>` (`:216`), как и `GetFieldType → object`.
- **R3. interval (OID 1186) → `TimeSpan`** не парсится (требуется разбор PG-текста вида
  «1 day 02:00:00» из `_result.GetText`).
- **R4. Range/multirange OID** (3904, 3906, 3908, 3910, 3912, 3926, 4451+) не конвертируются;
  на Npgsql-пути материализация идёт через `PostgresRangeTypes`/`PostgresRange`
  (`src/nextorm.postgres/PostgresRange.cs:16,79`) — PgInline-ридер должен отдавать эквивалент
  либо конвертеры должны понимать текст.
- **R5. Vector/bit (кастомные OID расширений)** не конвертируются; дополнительно PgInline не
  наследует маппинг из `PostgresDataContext.cs:295-333` (колонки векторов парсятся через
  `PgVector.Parse` от текстового геттера) — у PgInline-контекста остаётся дефолтный core-маппинг.
- **R6. Enum-колонки (кастомные OID)**: `GetValue` отдаёт движковое значение, `GetFieldType`
  возвращает `object` — поведение core-конвертеров enum на этом пути не подтверждено.
- **R7. Kind у DateTime в массивах**: `DateTime.Parse` без стилей (`:212`) теряет Kind/UTC
  против Npgsql-пути — проверить.
- **R8. money[] (1232)** и прочие редкие массивы — в общем хвосте R2.

### Исполнение и сопутствующее

- **E1. WriteJson/WriteCsv** работают семантически (буфер вместо потока — задокументированная
  физика, не дыра), но плоские проекции с дырявыми типами (R3–R5) упадут — только это и чинить.
- **E2. Одна активная транзакция на общую сессию движка**; вложенные/конкурентные отказываются
  (`PgInlineDbConnection.cs:125`). Отдельной строкой RDBMS Core транзакции не значатся —
  остаётся задокументированным ограничением (§7).
- **E3. `ChangeDatabase` запрещён** (один-движок-один-БД) — только ADO-фасад, core API не страдает.
- **E4. Async**: базовые дефолты DbCommand оборачивают синхронное исполнение; отмена токена
  применяется только до/после — функциональный паритет, не дыра.
- **E5. DOB-003 и маршруты native-исполнителя**: подтвердить, что перехват открытия соединения
  и логирование срабатывают на всех маршрутах (фасад — да; `PgInlinePostgresExecutor*.cs` —
  уточнить потребителей в фазе реализации).

## 5. План срезов (код — следующим решением владельца)

1. **S1 Binding скаляров и массивов** (B1, B2, B3): полный набор интегральных + все массивы
   с корректным array-literal (quoting строк/дат); сначала проверить, есть ли у PgInline 0.1.12
   типизированные конструкторы `PgParameter` для массивов — предпочесть их тексту.
2. **S2 Ридер**: оверрайд `GetFieldValue<T>` (R1), недостающие массивные OID (R2, R8),
   interval→TimeSpan (R3), Kind у DateTime-массивов (R7).
3. **S3 Ranges в обе стороны** (B4, R4): выяснить продукт-тип параметра из
   `RangeColumnsSqlTranslator` и точки входа конвертеров в `PostgresRange.cs`; текстовый
   формат диапазона как единый носитель.
4. **S4 Векторы и enum** (R5, R6): решение — переиспользовать маппинг `PostgresDataContext`
   (вынести в общий хелпер) или дать PgInline-контексту свой оверрайд; enum — по факту
   ожиданий core-конвертеров.
5. **S5 Живые тесты по строкам матрицы** (T2 ниже) + проверка E1/E5/QSL/DCM соглашений.
6. **S6 Документация и матрицы** (D1–D3 ниже).

Тесты:
- **T1 (локально, без движка)**: расширить `PgInlineSqlTranslatorTests` (B1–B5) и
  `PgInlineDbDataReaderTests` (R1–R3) — существующие харнессы в
  `tests/nextorm.pginline.tests/` это позволяют; на хосте они зелёные и сейчас (18/19, см. §6).
- **T2 (живые, только CI)**: в стиле `StandaloneProviderTests` — по одному живому сценарию на
  строку §3 с колонками-носителями дыр (byte/ushort-свойства, массивы разных типов, range,
  interval, вектор, enum; keyed set-ops; WriteJson/WriteCsv; FromSql/ExecuteRaw; bulk Portable;
  extensions). Прогон полного `CommonTestSuite` через новый `ITestProvider` — отдельное
  решение (stretch), не критерий срезов S1–S5.

Документация:
- **D1**: добавить PgInline 13-й колонкой в `docs/features/feature-matrix.md`,
  `docs/features/provider-registry.md`, `docs/connecting-providers/overview.md` (и счётчики
  «12 провайдеров» → 13); выяснить, есть ли генератор таблиц/картинок
  (`docs/features/assets/*.svg`) в `tools/` — если нет, правки вручную.
- **D2**: переписать Limitations в `docs/connecting-providers/pginline.md` по факту закрытия
  дыр (COPY остаётся вне объёма; буферизация — физика движка, формулировку сохранить честно).
- **D3**: зеркальные правки в `docs/ru/**`.

## 6. Ограничение проверки

На текущем хосте живой движок недоступен: glibc 2.35 < требуемых PgInline 0.1.12 ≥ 2.39
(`PlatformNotSupportedException` в `DetectRid`); контейнерного рантайма в PATH нет.
Юнит-тесты (T1) проверяются локально; живые (T2) — только в CI на ubuntu-latest
(glibc 2.39). Это ограничение среды, не качества срезов S1–S4, — но приёмка паритета
возможна только после зелёного CI-прогона T2.

## 7. Вне объёма (не RDBMS Core)

- COPY bulk-режимы, `CopyJson`/`CopyText` — postgres-специфика (#461-скоуп паритета с
  PostgreSQL целиком — отдельное решение владельца).
- QEX-006 `ToStream`, QEX-007 `ToDataReader` — секция «Query differences outside the cores».
- QCC-018 `VectorSearch` — региональная postgres/SQLServer фича; биндинг векторов (B3/R5)
  делается в любом случае, полный поиск — нет.
- Core-новинки 1.2.3 вне строк RDBMS Core: `ExtremeBy`/`MaxBy`/`MinBy`, `Index()`/row-numbering
  — генерация общая, исполнение обычное; рекомендуются spot-check тестами в S5, критерием
  паритета не являются.
- Физический стриминг/LOB (результаты буферизуются движком) и одна транзакция на сессию (E2) —
  задокументированные ограничения движка; семантика API при этом сохраняется.

## 8. Tracking — issue созданы

Созданы 2026-12-23 после апрува владельца точных тел: репозиторий `AlexeyShirshov/nextorm`,
milestone **1.2.4** (дублей поиском `PgInline RDBMS` / `pginline parity` не найдено — только
родители #461/#462 и трекер остатков #582):

- S1 → [#639](https://github.com/AlexeyShirshov/nextorm/issues/639)
- S2 → [#640](https://github.com/AlexeyShirshov/nextorm/issues/640)
- S3 → [#641](https://github.com/AlexeyShirshov/nextorm/issues/641)
- S4 → [#642](https://github.com/AlexeyShirshov/nextorm/issues/642)
- S5 → [#643](https://github.com/AlexeyShirshov/nextorm/issues/643)
- S6 → [#644](https://github.com/AlexeyShirshov/nextorm/issues/644)

Тела ниже сохранены как опубликованные (включая строку Start branch, добавленную в тела после создания issue).

### 8.1 S1 — binding

Заголовок: `PgInline parity S1: bind all scalar and array parameter types (B1–B3)`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§4: B1–B3, B6 check; §5: S1). Related remainder: #582 (RP-07 array forms).

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: PgInline shares SQL generation with the Npgsql PostgreSQL path (same `PostgresDialect` and planner via `PgInlineDataContext`); the parity gaps for RDBMS Core features are in parameter binding and result materialization, not in SQL generation. Binding lives in `PgInlineSqlTranslator.ToPgParameter` (`src/nextorm.pginline/PgInline/PgInlineSqlTranslator.cs`), whose type switch covers scalars plus `int[]` only.

Scope:
- Bind `byte`, `sbyte`, `ushort` (B1).
- Bind arrays of every element type used by mapped properties and literal comparisons: `long[]`, `short[]`, `string[]`, `Guid[]`, `bool[]`, `float[]`, `double[]`, `decimal[]`, `uint[]`, `DateTime[]`, `DateOnly[]`, `TimeOnly[]`, `DateTimeOffset[]`, `bytea[]` (B2), including correct array-literal quoting/escaping for text elements (commas, quotes, backslashes).
- Bind vector arrays (`PgVector[]` and siblings, B3), reusing the text format of `PostgresVectorArrays` on the Npgsql path where applicable.
- Prefer typed `PgParameter` constructors of PgInline 0.1.12 over text format where the engine API offers them; otherwise use `PgType.Unknown` text and let the server infer the type from context.
- Verify the existing `uint -> Oid` / `ulong -> Xid8` mappings against int8 comparisons (B6); change only if a live test proves them wrong.

Acceptance:
- Unit tests in `tests/nextorm.pginline.tests` (`PgInlineSqlTranslatorTests`) cover every type above.
- Unsupported types still fail loudly with `NotSupportedException` (no silent stringification).
- Live confirmation is covered by the S5 live-test ticket; PgInline 0.1.12 needs glibc >= 2.39, so live runs are CI-only (ubuntu-latest).

Out of scope: range values (S3 ticket, B4), multidimensional arrays (#582 RP-07), COPY bulk modes (spec §7).
```

### 8.2 S2 — reader

Заголовок: `PgInline parity S2: PgInlineDbDataReader materialization for arrays and interval (R1–R3, R7–R8)`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§4: R1–R3, R7–R8; §5: S2). Related remainder: #582 (RP-07 array forms).

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: PgInline shares SQL generation with the Npgsql PostgreSQL path (same `PostgresDialect` and planner via `PgInlineDataContext`); the parity gaps for RDBMS Core features are in parameter binding and result materialization, not in SQL generation. Result reading lives in `PgInlineDbDataReader` (`src/nextorm.pginline/PgInline/PgInlineDbDataReader.cs`): `GetValue` is an OID switch with a `_result.Get<object>` fallback, and there is no `GetFieldValue<T>` override.

Scope:
- Override `GetFieldValue<T>` so mapped types materialize through explicit conversions instead of the default DbDataReader conversion over `GetValue` (R1).
- Cover missing array OIDs in `GetValue`/`GetFieldType`: numeric[] 1231, bytea[] 1001, time[] 1183, oid[] 1028, timetz[] 1270, money[] 1232 (R2, R8).
- Parse interval (OID 1186) from engine text into `TimeSpan` (R3) — also unblocks `avg(timestamp)` results (QFN-002) and interval columns in flat WriteJson/WriteCsv projections (QEX-004/005). If `TimeSpan` parameter binding shares this code path, cover it here or in S1, whichever lands first.
- Preserve DateTime Kind semantics in timestamp arrays to match the Npgsql path (R7).

Acceptance:
- `PgInlineDbDataReaderTests` cover the new OID conversions and `GetFieldValue<T>` for array/`TimeSpan` targets, including NULL elements.
- Existing contract preserved: SQL NULL read as a non-nullable value still fails loudly.

Out of scope: ranges (S3), vectors/bit/enum (S4), multidimensional arrays (#582 RP-07).
```

### 8.3 S3 — ranges

Заголовок: `PgInline parity S3: range parameters and range materialization (B4, R4)`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§4: B4, R4; §5: S3).

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: 1.2.3 added RangeColumns translation and `overlaps` range filters. On the Npgsql path, range parameters and results go through `PostgresRangeTypes`/`PostgresRange` (`src/nextorm.postgres/PostgresRange.cs`); the PgInline translator and reader have no range handling at all, so any query binding or returning a range fails.

Scope:
- Determine the CLR product type the core range translators place into planned parameters, and bind it from `PgInlineSqlTranslator` using PostgreSQL range text (inclusive/exclusive bounds, unbounded sides, empty ranges) (B4).
- Materialize range and multirange columns (OIDs 3904/3906/3908/3910/3912/3926, 4451+) into the types the core/PostgreSQL converters expect on the Npgsql path — either equivalent objects from the reader or a text contract those converters already accept; decide from the `PostgresRange` conversion entry points and keep both paths in agreement (R4).

Acceptance:
- Translator unit tests for bound formatting including infinite/empty bounds; reader unit tests for range text parsing per OID family.
- Live `overlaps` + RangeColumns round-trip covered by the S5 live-test ticket (CI-only, glibc >= 2.39).

Out of scope: multirange-specific fluent API beyond materialization; other providers.
```

### 8.4 S4 — vectors and enums

Заголовок: `PgInline parity S4: vector/bit/enum binding and materialization (R5–R6)`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§4: R5–R6; §5: S4).

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: `PgInlineDataContext` derives from core `DataContext`, not from `PostgresDataContext`, so it does not inherit vector column mapping (`PostgresDataContext.cs` MapVectorColumn via `PgVector.Parse` over the text getter) and the reader returns the engine fallback object for vector/bit/enum OIDs (runtime-assigned extension OIDs). Scalar vector parameters already bind in the translator; vector arrays are S1 (B3).

Scope:
- Materialize vector columns into `PgVector`/`PgHalfVector`/`PgSparseVector` and bit columns into `PgBit` by parsing engine text, sharing logic with the Npgsql path instead of duplicating it (extract/share the helper if needed) (R5).
- Decide and implement enum materialization for custom enum OIDs (engine text/int -> enum) consistent with core converters (R6); fix `GetFieldType` for custom OIDs if materializer switches depend on it.

Acceptance:
- Reader unit tests with text-backed vector/bit/enum columns; `GetFieldValue<T>` returns the typed values.
- No regression to scalar/array conversions from S2.

Out of scope: QCC-018 VectorSearch fluent feature (spec §7) — binding/materialization only.
```

### 8.5 S5 — live tests

Заголовок: `PgInline parity S5: live tests for every RDBMS Core matrix row`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§3 inventory, §5 S5/T2, E1/E5). Depends on S1–S4.

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: PgInline shares SQL generation with the Npgsql PostgreSQL path, so the RDBMS Core inventory in the spec is "works by construction" until proven on the live embedded engine. This ticket is the proof. It runs in the style of the existing `StandaloneProviderTests` in `tests/nextorm.pginline.tests`.

Scope:
- One live scenario per matrix row group: joins and set operations including keyed set operations QCC-022–024; GroupBy/CTE/window (QCC-011/012/016); aggregates including `avg(timestamp)` (QFN-001/002); QLN-003; QSL-001–003 (FromSql/WithSql/parameters, including placeholder conventions); DWR-001–003; DWR-012 Portable bulk insert; DCM-001 ExecuteRaw; PEX-001–003; DOB-001–005 interceptor/logging spot checks; QEX-004/005 WriteJson/WriteCsv flat projections.
- Typed columns exercising the S1–S4 holes end-to-end: `byte`/`ushort` properties, typed arrays, ranges via `overlaps`/RangeColumns, interval, vector, enum.
- Spot-check adjacent 1.2.3 core features outside the RDBMS Core rows if cheap: ExtremeBy/MaxBy/MinBy, Index() row numbering (informational, not acceptance).

Acceptance:
- New live tests in `tests/nextorm.pginline.tests` pass in CI (ubuntu-latest, glibc 2.39+). On glibc 2.35 hosts they fail at engine open (`PgInline requires glibc 2.39 or later`) — expected locally; do not hide that behind silent skips without recording the reason.
- Any failure found is fixed against S1–S4 scope, not papered over in tests.

Out of scope: running the full CommonTestSuite against PgInline as a provider (separate decision); streaming-vs-buffering semantics (#582 RP-05).
```

### 8.6 S6 — docs and matrices

Заголовок: `PgInline parity S6: add PgInline to feature matrices and provider docs (EN/RU)`

```markdown
Part of #461 and #462. Spec: `docs/specs/design/issue-461-462-pginline-rdbms-core-parity.md` (§1, §5 S6/D1–D3). Depends on S5 for the claims being documented.

Start branch: `issue-461-462-pginline` at `d9e97689` (the PgInline provider branch, already merged with `1.2.3`). Do not start from the `1.2.4` release branch — `nextorm.pginline` is not on it yet.

Context: PgInline is currently excluded from the support matrices — `docs/connecting-providers/overview.md` states that nextorm.pginline does not appear in the support matrix because it executes a limited set of PostgreSQL shapes. Once RDBMS Core parity is proven (S5), the claim must be visible where users compare providers.

Scope:
- Add PgInline as the 13th provider column in `docs/features/feature-matrix.md` and `docs/features/provider-registry.md`: shared Core and RDBMS Core rows checked (as proven by S5), PostgreSQL-specific rows marked only where actually supported; update provider/family counts (12 -> 13).
- Remove the exclusion sentence in `docs/connecting-providers/overview.md`; rewrite Limitations in `docs/connecting-providers/pginline.md` to the post-parity truth (COPY stays out of scope; result buffering is engine physics and the wording must stay honest).
- Mirror every change in `docs/ru/**` (feature-matrix, provider-registry, overview, pginline).
- Check whether the matrix tables/SVG assets have a generator in `tools/`; regenerate if so, otherwise hand-edit consistently.

Acceptance:
- EN and RU matrices, registry and overview agree; links and anchors are valid (DocFX is CI/user-run only — do not run it locally).
- No links from public docs to `docs/specs/**`.

Out of scope: claiming PostgreSQL-specific features not proven by S5.
```

## 9. Evidence (ключевые ссылки)

- Binding: `src/nextorm.pginline/PgInline/PgInlineSqlTranslator.cs:123-156` (свитч типов, только `int[]`).
- Ридер: `src/nextorm.pginline/PgInline/PgInlineDbDataReader.cs:181-218,345-376` (OID-свитчи, фолбэк в `Get<object>`).
- Контекст: `src/nextorm.pginline/PgInline/PgInlineDataContext.cs:23,69,74-85`.
- Векторный маппинг Npgsql-пути: `src/nextorm.postgres/PostgresDataContext.cs:155-156,295-333`;
  массивы векторов: `src/nextorm.postgres/Vector/PostgresVectorArrays.cs:16`.
- Ranges: `src/nextorm.postgres/PostgresRange.cs:16,79`; транслятор core:
  `src/nextorm.core/Visitors/Ranges/RangeColumnsSqlTranslator.cs`.
- Матрица и исключение PgInline: `docs/features/feature-matrix.md:21,42-96`;
  `docs/connecting-providers/overview.md:43`; ограничения провайдера:
  `docs/connecting-providers/pginline.md:92-99`.
