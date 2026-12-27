# Провайдер ClickHouse

> Используйте `nextorm.clickhouse` для ClickHouse. Провайдер формирует SQL с параметрами `@name` (драйвер переписывает их в `{name:Type}`), идентификаторами в обратных кавычках, конкатенацией `concat(...)`, постраничной выборкой `limit`/`offset` и типами ClickHouse.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

На [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) доступны две перегрузки
(`src/nextorm.clickhouse/DI/ClickHouseDataSessionOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

var builder = new DataSessionBuilder()
    .UseClickHouseSession("Host=localhost;Port=8123;Username=default;Password=secret;Database=app");

using var session = builder.CreateDataSession();   // IDataSession
```

Также можно создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

using IDataSession session = new ClickHouseDataSession(
    "Host=localhost;Username=default;Database=app", new DataSessionBuilder());
```

> **Методы-расширения.** Эксклюзивные для ClickHouse fluent-члены — `Final`, `PreWhere`, `Settings`,
> `Sample`, `LimitBy`, `WithTotals`, `ArrayJoin`/`LeftArrayJoin`/`ArrayJoinElement`/`LeftArrayJoinElement`,
> `SemiJoin`/`AntiJoin`/`PasteJoin` и `j => j.Global()` — не входят в общий API `nextorm`.
> Они поставляются пакетом `nextorm.clickhouse` как методы-расширения; добавьте
> `using NextORM.ClickHouse;`, и цепочки ниже компилируются без изменений.

## Конкатенация строк

Диалект преобразует сложение строк в C# в вызов `concat(...)`:

```csharp
var query = session.From<ISimpleEntity>().Select(x => new { Label = "id:" + x.Id });
```

Сгенерированный SQL:

```sql
select concat('id:', id) as `Label`
 from simple_entity
```

## Обзор

[`ClickHouseDataSession`](xref:NextORM.ClickHouse.ClickHouseDataSession) (`src/nextorm.clickhouse/ClickHouseDataSession.cs`) оборачивает официальный
ADO.NET-провайдер `ClickHouse.Driver`. Он создаёт `ClickHouseConnection` из строки подключения и
возвращает [`Instance`](xref:NextORM.ClickHouse.ClickHouseDialect.Instance) из свойства `Dialect`.

[`ClickHouseDialect`](xref:NextORM.ClickHouse.ClickHouseDialect) (`src/nextorm.clickhouse/ClickHouseDialect.cs`) формирует SQL:

### Синтаксис SQL и скалярные функции

- маркер параметра `@name`; драйвер переписывает его в типизированную форму ClickHouse
  `{name:Type}` и выводит тип из значения .NET;
- идентификаторы и псевдонимы в обратных кавычках с экранированием встроенной обратной косой черты
  (`\` → `\\`) и встроенной обратной кавычки (`` ` `` → ``` `` ```). Это исправление специфично для
  ClickHouse: MySQL и MariaDB тоже квотируют обратными кавычками, но не считают обратную косую черту
  экранирующим символом внутри идентификатора, поэтому их квотирование не меняется;
- колонки `UInt64` и свойства/проекции `ulong`/`ulong?` считываются с помощью
  `DbDataReader.GetFieldValue<ulong>`, поэтому SQL-приведение не нужно. MySQL/MariaDB `BIGINT UNSIGNED`
  читается тем же методом;
- конкатенацию строк функцией `concat(a, b, ...)`;
- `coalesce(a, b)`, логические литералы `true`/`false` и `lengthUTF8(x)` для длины строки;
- `trimBoth`/`trimLeft`/`trimRight` для трёх видов trim;
- `now()` для локального времени и `now('UTC')` для UTC;
- `stdev`/`stdevp`/`var`/`varp` как `stddevSamp`/`stddevPop`/`varSamp`/`varPop`;
- `date_trunc(field, x)` как `dateTrunc('field', x)` (множественные ANSI-части субсекунд сворачиваются
  в единственные; `decade`/`century`/`millennium` бросают исключение), а `date_add`/`DateTime.Add*` —
  как выделенные функции `addYears`/`addQuarters`/…/`addSeconds` (`year`/`decade`/`century` продвигают
  операнд к `DateTime64(6)` и масштабируют `addYears`, поэтому тип SQL-результата этих единиц —
  `DateTime64(6)`, а CLR-API не меняется; `millennium` бросает исключение до выполнения — на
  закреплённом ClickHouse 25.8 поддерживаемые результаты годового семейства остаются в диапазоне
  1900–2299, арифметика за его пределами не поддерживается, входные значения нормализуются до
  микросекунд с отбрасыванием более тонкой точности), `end_of_month` — как `toLastDayOfMonth(x)`;

### Функции преобразования дат

- набор функций преобразования дат `SqlFunctions.ClickHouse.to_*` (поддержка определяется свойством
  [`DateConversion`](xref:NextORM.Core.ISqlDialect.DateConversion)):
  `to_date`/`to_date_time`/`to_date32` — как `toDate`/`toDateTime`/`toDate32`; аксессоры `to_year`/
  `to_quarter`/`to_month`/`to_day_of_month`/`to_day_of_week`/`to_day_of_year`/`to_hour`/`to_minute`/
  `to_second` (а также проекции `DateTime.Year`/`Month`/…) — как `toYear`/`toQuarter`/…, обёрнутые в
  `toInt32(...)` (иначе `DbDataReader` не может прочитать `UInt8`/`UInt16`); `to_start_of_*` —
  как `toStartOfYear`/`toStartOfQuarter`/`toStartOfMonth`/`toStartOfWeek`/`toStartOfDay`/
  `toStartOfHour`/`toStartOfMinute`/`toStartOfSecond`; `to_monday` — как `toMonday` (ISO-понедельник,
  тогда как `toStartOfWeek` начинает неделю с воскресенья); `to_yyyymm`/`to_yyyymmdd` — как
  `toInt32(toYYYYMM(...))`/`toInt32(toYYYYMMDD(...))`; `to_unix_timestamp` — как
  `toInt64(toUnixTimestamp(...))`;

### Агрегаты и функции JSON

- `string_agg(x, delimiter)` как `arrayStringConcat(groupArray(x), delimiter)`;
- `bit_and`/`bit_or`/`bit_xor` как `groupBitAnd`/`groupBitOr`/`groupBitXor`, `covar_pop`/`covar_samp`
  как `covarPop`/`covarSamp`, `corr` как `corr`, `arg_min`/`arg_max` как `argMin`/`argMax`, а
  фильтр агрегата — как комбинатор `-If` (`countIf`/`sumIf`/`avgIf`/`minIf`/`maxIf`, генерируемый для
  общего `SqlFunctions.Sql.count`/`sum`/`avg`/`min`/`max` при передаче предиката); агрегаты числа уникальных значений
  `uniq`/`uniq_exact`/`uniq_combined`/`uniq_hll12` — как `uniq`/`uniqExact`/`uniqCombined`/`uniqHLL12`,
  обёрнутые в `toInt64(...)` для нормализации нативного `UInt64` к объявленному CLR `long`; агрегаты
  количества (`count`/`count_distinct` и фильтрованный `countIf`, а также
  `count_big`/`count_big_distinct`) приводятся так же — в `toInt32(...)` для возвращающих `int`
  вариантов и `toInt64(...)` для 64-битных; параметрические агрегаты квантилей `quantile(level)(value)`/`quantileExact`/
  `quantileTiming` и `median`, обёрнутые в `toFloat64(...)` (чтобы любой вариант материализовался как
  `double`); `median` — обычный агрегат (одна строка на группу), а у общего
  `SqlFunctions.ClickHouse.percentile` нет нативного написания: вызов бросает `NotSupportedException`,
  а не становится псевдонимом `quantile`/`median`; агрегат произвольного значения `any_agg` — как `any` (кросс-провайдерно: `ANY_VALUE(x)` в
  MySQL), а агрегат последней строки `any_last` — как `anyLast`; возвращающие массивы агрегаты
  `group_array`/`group_uniq_array` — как `groupArray`/`groupUniqArray` (материализуются как CLR `T[]`);
  агрегаты последовательностей/воронки
  `window_funnel`/`sequence_match`/`retention` — как `windowFunnel`/`sequenceMatch`/`retention`
  (`windowFunnel`/`sequenceMatch` обёрнуты в `toInt32(...)`; `retention` нормализуется на сервере к
  объявленному `int[]`, а `top_k`, `top_k_weighted`, `group_array`, `group_uniq_array`, `array_map` и все
  три перегрузки `range` так же возвращают объявленный CLR-тип массива); извлекающие функции
  строкового JSON `json_extract_string`/`json_extract_int`/`json_extract_float`/`json_extract_bool`/
  `json_extract_raw`/`json_has`/`json_type` — как `JSONExtractString`/`JSONExtractInt`/`JSONExtractFloat`/
  `JSONExtractBool`/`JSONExtractRaw`/`JSONHas`/`JSONType`, `json_length` — как
  `toInt64(JSONLength(...))`, возвращающие массивы `json_extract_keys`/`json_extract_array_raw`/
  `json_extract_keys_and_values` — как `JSONExtractKeys`/`JSONExtractArrayRaw`/`JSONExtractKeysAndValues`
  (проецируются как `string[]`/`Tuple<string, T>[]`; тип значения последней — non-nullable generic), а быстрый разбор плоского JSON `visit_param_extract_string`/`_int`/`_float`/
  `_bool`/`_raw` — как `visitParamExtractString`/`visitParamExtractInt`/`visitParamExtractFloat`/
  `visitParamExtractBool`/`visitParamExtractRaw`; JSONPath-скаляры `json_value`/`json_query`/
  `json_exists` — как `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS`, а функции нативного JSON `json_all_paths`/
  `json_all_paths_with_types`/`to_json_string` — как `JSONAllPaths`/`JSONAllPathsWithTypes`/`toJSONString`
  (доступность также определяется свойством [`SupportsJsonExtract`](xref:NextORM.Core.ISqlDialect.SupportsJsonExtract));
  функции словарей `dict_get`/`dict_get_or_default`/
  `dict_has`/`dict_get_hierarchy`/`dict_get_children`/`dict_is_in` — как
   `dictGet`/`dictGetOrDefault`/`dictHas`/`dictGetHierarchy`/`dictGetChildren`/`dictIsIn`;

### Структура запросов и табличные функции

- модификатор супер-агрегации `GROUP BY ... WITH TOTALS` ([`SupportsGroupByWithTotals`](xref:NextORM.Core.ISqlDialect.SupportsGroupByWithTotals))
  через `EntityBuilder.WithTotals()`;
- `LIMIT n BY expr` ([`LimitBy`](xref:NextORM.Core.ISqlDialect.LimitBy)) через
  `EntityBuilder.LimitBy(...)`: не более `n` строк на каждое значение ключа; добавляется после `ORDER BY`
  и перед финальным `LIMIT`;
- табличные функции `numbers`/`numbers_mt` через `SqlFunctions.ClickHouse.numbers(...)` (колонка `number`
  типа `UInt64` приводится к `Int64` подзапросом-обёрткой, чтобы считыватель строк мог её материализовать) и
  `zeros`/`zeros_mt` через `SqlFunctions.ClickHouse.zeros(...)` (`IZerosRow`, колонка `zero UInt8`
  материализуется напрямую как `byte`); также предобъявлены серверные/кластерные табличные функции
  `url`/`s3`/`file`/`remote`/`remote_secure`/`cluster`/`cluster_all_replicas` (схема строки задаётся
  generic-интерфейсом `TRow` вызывающего и должна совпадать с аргументом `structure` или целевой
  таблицей); табличная функция `values` (`SqlFunctions.ClickHouse.values<TRow>(tuples)`) задаёт
  `structure` по типу `TRow`
  ([`SupportsResultSchema(TableFunctionSchema)`](xref:NextORM.Core.ISqlDialect.SupportsResultSchema(NextORM.Core.TableFunctionSchema)))
   и принимает список кортежей дословно как аргумент;

### Модификаторы запросов и соединения

- модификаторы запроса `FINAL`/`SAMPLE`/`PREWHERE`/`SETTINGS` через `Final()`, `Sample(ratio[, offset])`,
  `PreWhere(predicate)` и `Settings(("key", "value"), ...)`
  ([`SupportsFinal`](xref:NextORM.Core.ISqlDialect.SupportsFinal)/[`SupportsSample`](xref:NextORM.Core.ISqlDialect.SupportsSample)/[`SupportsPreWhere`](xref:NextORM.Core.ISqlDialect.SupportsPreWhere)/[`SupportsSettings`](xref:NextORM.Core.ISqlDialect.SupportsSettings));
  `FINAL`/`PREWHERE` требуют движка таблицы, который их поддерживает (движок `Memory` отклоняет оба).
- имена типов ClickHouse в приведениях (`Int32`, `Int64`, `Float64`, `Decimal(38, 10)`, …);
- разбиение на страницы `limit n` / `limit n offset m`; offset без limit превращается в
  `limit 18446744073709551615 offset m`, потому что ClickHouse принимает `offset` только вместе с `limit`;
- переносимый условный `iif` — как `if(condition, a, b)` ([`Iif`](xref:NextORM.Core.ISqlDialect.Iif),
  [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))), многоветвевный `multiIf` только для ClickHouse,
  собираемый через `when(...)`/`otherwise(...)` ([`MultiIf`](xref:NextORM.Core.ISqlDialect.MultiIf),
  [`IMultiIfRenderer.Render`](xref:NextORM.Core.IMultiIfRenderer.Render(System.Collections.Generic.IReadOnlyList{System.String},System.Type))), а оконные функции
  `percent_rank()`/`cume_dist()`, `nth_value(expr, n)` и учитывающие фрейм
  `lagInFrame(value[, offset[, default]])`/`leadInFrame(...)` поддерживаются
  ([`SupportsPercentRankCumeDist`](xref:NextORM.Core.ISqlDialect.SupportsPercentRankCumeDist),
  [`SupportsNthValue`](xref:NextORM.Core.ISqlDialect.SupportsNthValue),
  [`SupportsInFrameWindowFunctions`](xref:NextORM.Core.ISqlDialect.SupportsInFrameWindowFunctions));
- распределённый предикат `GLOBAL IN` через
  [`SqlFunctions.ClickHouse.global_in`](xref:NextORM.Core.ClickHouseFunctions.global_in``1(``0,NextORM.Core.QueryCommand{``0})) (по подзапросу или
  списку значений, [`SupportsGlobalPredicates`](xref:NextORM.Core.ISqlDialect.SupportsGlobalPredicates));
  отрицание — через C# `!` (`GLOBAL NOT IN`);
- модификаторы строгости/типа join `ANY`/`ALL`/`ASOF` через
  [`JoinOptions.WithStrictness`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.WithStrictness(NextORM.Core.JoinOptions,NextORM.Core.JoinStrictness)) в завершающей лямбде соединения
  ([`SupportsJoinStrictness`](xref:NextORM.Core.ISqlDialect.SupportsJoinStrictness),
  [`MakeJoinKeyword`](xref:NextORM.Core.ISqlDialect.MakeJoinKeyword(NextORM.Core.JoinType,NextORM.Core.JoinStrictness,System.Boolean,NextORM.Core.KeywordCase)), enum `JoinStrictness`).
  `LEFT ANY JOIN` оставляет одну правую строку на каждую левую, `ALL` — все совпадения, а `ASOF`
  требует хотя бы одной equi-колонки и неравенства последним. Для видов `SEMI`/`ANTI`/`PASTE` есть
  отдельные методы-построители: [`SemiJoin`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.SemiJoin``2(NextORM.Core.EntityBuilder{``0},NextORM.Core.EntityBuilder{``1},System.Linq.Expressions.Expression{System.Func{``0,``1,System.Boolean}},System.Action{NextORM.Core.JoinOptions}))/`AntiJoin` отдают
  только левые колонки для левых строк, у которых есть (соответственно нет) совпадение, а `PasteJoin`
  сопоставляет два источника по позиции строки без `ON` (строк — сколько у более короткой стороны).
   Поддержка определяется свойствами [`SupportsSemiAntiJoin`](xref:NextORM.Core.ISqlDialect.SupportsSemiAntiJoin)/`SupportsPasteJoin`.
  Вариант `GLOBAL` (правая сторона разрешается один раз и broadcast'ится для распределённых
  запросов) задаётся через [`JoinOptions.Global`](xref:NextORM.ClickHouse.ClickHouseEntityBuilderExtensions.Global(NextORM.Core.JoinOptions)) и
  комбинируется со strictness (`global left any join`,
  [`SupportsGlobalJoin`](xref:NextORM.Core.ISqlDialect.SupportsGlobalJoin)).

Объявленный контракт для агрегатов вариативности — общий: `Stdev`/`Var` дают `null` при нуле или одном
вносящем вклад значении, `Stdevp`/`Varp` — `null` при нуле и `0.0` при одном. Для этого изменения ветка
ClickHouse проверена только на генерации SQL (`stddevSamp`/`stddevPop`/`varSamp`/`varPop` выше), а не на
живом сервере: живой результат не заявлен, и нормализация NaN/Inf не подразумевается. Живыми ветками
этого изменения были SQLite и PostgreSQL.

Результат `avg` на ClickHouse следует контракту SQL: на пустом входе или входе, где все значения `NULL`,
он равен SQL `NULL`, а не нативному `nan`. Диалект восстанавливает это проверкой допустимости строк
вокруг агрегата — `if(count(x)=0, cast(null as Nullable(Float64)), avg(x))`, для фильтрованного AVG —
`if(countIf(isNotNull(x) AND p)=0, ..., avgIf(x, p))`, для оконного — та же проверка `count(x) over (...)`
с идентичными partition/order/frame. Проверка `nan`/`isFinite` не используется: считается число
допустимых строк, а не значение результата, поэтому настоящие `NaN` и ±бесконечность, полученные из
непустых данных, возвращаются без изменений. Это относится к обычному, `DISTINCT`, фильтрованному и
оконному AVG.

ClickHouse не поддерживает рекурсивные CTE, поэтому диалект объявляет каждый CTE просто через `with`.

### Объявление версии сервера

Версия сервера — это объявление вызывающего кода, а не результат опроса: без него провайдер
сохраняет закреплённую базовую версию 25.8 и отклоняет все функции, появившиеся позже. Если
развёртывание гарантированно работает на более новом сервере, объявите версию через
версионированный конструктор (перегрузки с строкой подключения и с внешним соединением):

```csharp
using var session = new ClickHouseDataSession(
    new Version(25, 9),
    "Host=localhost;Username=default;Database=app",
    new DataSessionBuilder());
```

Объявленная версия 25.9 или новее включает нативную `arrayExcept` для
`SqlFunctions.ClickHouse.array_except`; вызов с двумя массивами формирует SQL `arrayExcept(...)`
(нативная функция принимает ровно два массива, поэтому любая другая арность отклоняется до генерации
SQL). Контекст без объявленной версии отклоняет вызов. Если объявить более старую версию (например,
`25.8`), `NotSupportedException` называет и требуемую `25.9`, и объявленную версию и
бросается до генерации любого SQL.

Конкретный тип контекста несёт одно неизменяемое объявление, потому что кэш планов ключуется типом
контекста. Объявляйте каждую версию своим подклассом:

```csharp
// Один тип контекста = одно неизменяемое объявление.
public sealed class Declared25Context : ClickHouseDataSession
{
    public Declared25Context(string connectionString, DataSessionBuilder optionsBuilder)
        : base(new Version(25, 9), connectionString, optionsBuilder)
    {
    }
}

var builder = new DataSessionBuilder();
builder.SessionFactory = b => new Declared25Context(connectionString, b);   // путь через DI
```

Второе, отличающееся объявление для того же типа бросает `InvalidOperationException` до подготовки
любого запроса. Конструкторы с клиентом и источником данных неверсионированные: они всегда создают
диалект закреплённой базовой версии.

## Поиск по векторам

Общий API `VectorSearch` (`QCC-018-CH`) сопоставляет общее значение `Vector` с нативной колонкой
`Array(Float32)`: параметры привязываются как `Array(Float32)`, а сохранённые значения читаются
обратно как `Vector`. Метрики используют нативные `cosineDistance` (Cosine), `L2Distance`
(Euclidean) и инвертированный `dotProduct` (DotProduct, поэтому выдаваемое расстояние — это
отрицательное скалярное произведение, и меньшее значение означает более близкий вектор, как у всех
провайдеров). `SqlFunctions.VectorDistance` использует те же нативные формы.

Режим `Exact` оборачивает нативный вызов в `toFloat64(...)`, поэтому его сортировка не может
задействовать индекс `vector_similarity`: точный поиск всегда возвращает настоящий topK среди
отфильтрованных строк, даже при наличии ANN-индекса. Режим `Approximate` сохраняет непокрытый
вызов `cosineDistance`/`L2Distance` — форму, которую может обслужить подходящий индекс
`vector_similarity('hnsw', ...)`, — и поддерживается только для прямого запроса к таблице без
фильтра. Запрос с фильтром в приближённом режиме и приближённый запрос `DotProduct` отклоняются с
именами метрики и режима (ClickHouse применил бы постфильтрацию или полное сканирование с
префильтрацией, а индекс 25.8 поддерживает только `cosineDistance` и `L2Distance`); в этих случаях
используйте `Exact`. DDL таблицы и индекса управляется приложением:

```sql
CREATE TABLE documents
(
    id Int32,
    embedding Array(Float32),
    INDEX idx_embedding embedding TYPE vector_similarity('hnsw', 'cosineDistance', 3)
)
ENGINE = MergeTree
ORDER BY id;
```

Поддержка векторного поиска ограничена ClickHouse 25.8: необъявленный диалект сохраняет закреплённый
базис 25.8 и поддерживает векторный поиск; диалект с объявленной версией сервера старше 25.8 его отклоняет. Участие индекса проверяйте через
`EXPLAIN indexes = 1` (запись `Skip` с именем индекса `vector_similarity`). Требования и
ограничения режимов см. в разделе
[точный и приближённый поиск по провайдерам](../guide/36-ai-and-vector-search.md#точный-и-приближённый-поиск-по-провайдерам).

## Табличные параметры

ClickHouse эмулирует табличный параметр нативным массивом, связываемым через `ProcedureParameter.Table<T>` ([`SupportsTableValuedParameters`](xref:NextORM.Core.ISqlDialect.SupportsTableValuedParameters) равно `true`): скалярный тип строки связывается как `Array(T)`, а тип-сущность — как `Array(Tuple(col1, col2, ...))`, и сервер разворачивает массив через `arrayJoin`. Провайдер задаёт драйверу явный `ClickHouseType` (оборачивая nullable-колонку в `Nullable(...)`), потому что драйвер выводит non-nullable тип из CLR-значения и иначе не смог бы сериализовать null-элемент или пустой массив. Столбец `decimal` связывается как объявленный `Decimal(p, s)` (из `[DecimalPrecision(p, s)]` или fluent-отображения) либо как `Decimal(38, 10)`, если ничего не объявлено.

```csharp
using var session = new ClickHouseDataSession(
    "Host=localhost;Username=default;Database=app", new DataSessionBuilder());

// Скалярный набор: типизированный источник arrayJoin по захваченному массиву.
var ids = new[] { 3, 1, 2 };
var values = session.FromArrayJoin(() => ids)
    .OrderBy(r => r.Value)
    .Select(r => r.Value)
    .ToList();   // [1, 2, 3]

// Набор сущностей: select t.1, t.2 from (select arrayJoin(@rows) as t).
using var entity = session.ExecuteRaw(
    "select t.1 as Id, t.2 as Name from (select arrayJoin(@rows) as t) order by Id",
    [ProcedureParameter.Table("rows", new[]
    {
        new TvpRow { Id = 2, Name = "beta" },
        new TvpRow { Id = 1, Name = null },
    })]);
var rows = entity.Read<TvpRow>();

public sealed class TvpRow
{
    public int Id { get; set; }
    public string? Name { get; set; }
}
```

Формы `format(JSONEachRow, ...)`, `values()` и `input()` для связанного параметра **не** используются — `format`/`values` требуют литеральной структуры, а `input` допустим только в `INSERT ... SELECT`, поэтому поддерживаемая эмуляция — именно массив. В ClickHouse **нет хранимых процедур** ([`SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures) равно `false`, а `ExecuteProcedure` бросает `NotSupportedException`), поэтому параметр-сущность потребляется SQL из `ExecuteRaw`/`ExecuteRawAsync`, вызывающим `arrayJoin` самостоятельно, а скалярный набор вместо этого может использовать типизированный источник [`FromArrayJoin`](xref:NextORM.ClickHouse.ClickHouseTvfExtensions.FromArrayJoin``1(NextORM.Core.IDataSession,System.Linq.Expressions.Expression{System.Func{``0[]}})) по захваченному массиву. `TypeName` — только для SQL Server и отклоняется через `ArgumentException`. Пустой набор связывается пустым массивом, а null-элементы, nullable-колонки и пустые наборы покрыты тестами провайдера. Поддерживаются только CLR-типы с маппингом на ClickHouse — набор скалярных колонок (целочисленные типы, `float`/`double`, `decimal` как объявленный `Decimal(p, s)` или `Decimal(38, 10)`, `bool`, `string`/`char`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`, перечисление как его базовое число; `TimeOnly` как `String` в инвариантном формате `HH:mm:ss.fffffff`, `TimeSpan` как `Int64` в объявленной единице длительности (по умолчанию тики), `byte[]` как `String`); любой другой тип колонки бросает `NotSupportedException`. Колонка `byte[]` связывается как `String`, поэтому читатель строк возвращает `string`, а не `byte[]` — не полагайтесь на круговой путь `byte[]`. Набор отправляется одним параметром-массивом, без стриминга и копирования, поэтому для очень больших наборов используйте API бинарной вставки драйвера. См. [Сырой SQL: табличные параметры](../guide/14-raw-sql.md#табличные-параметры).

## Массовая вставка

Встроенный путь использует `ClickHouseClient.InsertBinaryAsync` и собственный клиент контекста; для него нужен
`ClickHouse.Driver` (`ClickHouseClient`/`ClickHouseDataSource` — перегрузки `UseClickHouse`). Настройки клиента
копируются для вставки; объект настроек вызывающего и настройки соединения никогда не мутируются.

Встроенный путь вызывается обычным построителем массовой вставки; группа `ClickHouse(...)` задаёт параллелизм
и сессию:

```csharp
var written = session.CreateBulkInsertBuilder<IOrder>(o => o.ClickHouse(new ClickHouseBulkInsertOptions
    {
        MaxDegreeOfParallelism = 4,
    }))
    .Values(new[]
    {
        new Order { CustomerId = 1, Total = 10m },
        new Order { CustomerId = 2, Total = 20m },
    })
    .BulkInsert();
// written == 2
```

- `ClickHouse(new ClickHouseBulkInsertOptions { ... })` несёт `MaxDegreeOfParallelism` и `UseSession`: `null`
  сохраняет настроенное значение/сессию, `true` требует фактический session id, а `false` явно запрашивает
  безсессионную нетемпоральную вставку. Параллелизм больше единицы нельзя сочетать с сессией (ClickHouse
  допускает одну конкурентную команду на сессию) — запрос отклоняется по имени; неположительный параллелизм —
  ошибка аргумента.
- Адаптер читает источник ограниченными чанками (`MaxBatchSize`, по умолчанию 10 000 строк), дожидается
  каждого вызова драйвера до чтения следующего чанка и сообщает прогресс только после завершения чанка.
- Записываемы только обычные колонки и колонки `DEFAULT`: сопоставленный столбец ALIAS или MATERIALIZED
  отклоняется по имени (каталог читается один раз на цель). `KeepIdentity` пишет явное значение.
- `IgnoreDuplicates`, `Returning*`, `TableLock`, `FireTriggers` и `CheckConstraints=false` отклоняются;
  `KeepNulls=false` допускается только для формы, эквивалентной значениям по умолчанию.
- `DatabaseName` формирует `db.table`; `ServerName` отклоняется (перенаправления нет). `Timeout` — один бюджет
  на весь вызов со связанной отменой; истёкший бюджет даёт `TimeoutException`, а отмена побеждает.

Класс `ClickHouseBulkCopy` из `ClickHouse.Driver` 1.4.0 **не** устарел — устарел только его метод
`InitAsync`, — поэтому причиной использования `InsertBinaryAsync` является не класс: бинарный API вставки
несёт копию настроек на конкретную вставку и контракт session/parallelism. См.
[Массовая вставка](../guide/22-bulk-insert.md).

## Различия провайдера

В таблице собраны особенности диалекта:

| Аспект | ClickHouse |
|---|---|
| Маркер параметра | `@name` (драйвер переписывает его в `{name:Type}`) |
| Табличные параметры | связанный `Array(T)` (скаляр) / `Array(Tuple(...))` (сущность), разворачиваемый через `arrayJoin(@p)`; `TypeName` отклоняется, хранимых процедур нет |
| Конкатенация | `concat(a, b)` |
| Подстановка при `NULL` | `coalesce` |
| Логический литерал | `true` / `false` |
| Квотирование идентификаторов | обратные кавычки (`` as `t1` ``); встроенные `\` и обратная кавычка экранируются |
| Псевдоним производной таблицы | требуется |
| Псевдоним TVF | требуется |
| `*ALL` | поддерживается |
| Рекурсивный CTE | не поддерживается (модификатор `recursive` опускается) |
| `date_trunc` | `dateTrunc('field', x)` |
| Арифметика дат | `addDays(x, n)` … `addYears(x, (n) * 10)`; `toLastDayOfMonth(x)` |
| Приведение / части даты | `toDate`/`toDateTime`/`toDate32`, `toYear`/… (как `toInt32(...)`), `toStartOf*`, `toMonday`, `toInt32(toYYYYMM(...))`/`toInt32(toYYYYMMDD(...))`, `toInt64(toUnixTimestamp(...))` |
| `string_agg` | `arrayStringConcat(groupArray(x), delimiter)` (без `array_agg`) |
| Битовые / статистические агрегаты | `groupBitAnd`/`groupBitOr`/`groupBitXor`; `corr`/`covarPop`/`covarSamp` |
| Агрегаты регрессии | не поддерживаются (`regr_*` — только PostgreSQL) |
| Логические агрегаты | не поддерживаются (`bool_and`/`bool_or`/`every` — только PostgreSQL) |
| Фильтрованный агрегат | комбинатор `-If` `countIf`/`sumIf`/`avgIf`/`minIf`/`maxIf`, генерируемый из общего API фильтрации (без ANSI `filter (where ...)`) |
| ArgMin / ArgMax | `argMin`/`argMax` |
| quantile / median | `quantile(0.5)(x)`, `quantileExact(0.9)(x)`, `quantileTiming(0.5)(x)`, `median(x)` (как `toFloat64(...)`, агрегат: одна строка на группу); общий `percentile` и оконные `percentile_cont`/`percentile_disc` бросают `NotSupportedException` |
| any_agg (произвольное значение) | `any(x)` (кросс-провайдерно; `ANY_VALUE(x)` в MySQL) |
| any_last (последняя строка) | `anyLast(x)` |
| Условная функция | `iif(cond, a, b)` → `if(cond, a, b)`; `multi_if(when(c1, v1), ..., otherwise(v))` → `multiIf(c1, v1, ..., v)` |
| Оконные функции | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` поддерживаются; `lag_in_frame`/`lead_in_frame` → `lagInFrame`/`leadInFrame` (учитывают фрейм; обычные `lag`/`lead` на ClickHouse отвергают явный фрейм) |
| Строковый JSON | `JSONExtractString`, `JSONExtractInt`, `JSONExtractFloat`, `JSONExtractBool`, `JSONExtractRaw`, `JSONHas`, `toInt64(JSONLength(...))`, `JSONType`, `JSONExtractKeys`/`JSONExtractArrayRaw` (`string[]`), `JSONExtractKeysAndValues` (`Tuple<string, T>[]`), `visitParamExtract*`, `JSON_VALUE`/`JSON_QUERY`/`JSON_EXISTS` (JSONPath) |
| Функции встроенного JSON | `json_all_paths` → `JSONAllPaths` (проецируется как `string[]`), `json_all_paths_with_types` → `JSONAllPathsWithTypes` (тип `Map(String, String)` передаётся как `Dictionary<string, string>`; преобразовать его в коллекцию можно через `mapKeys`/`mapValues`), `to_json_string` → `toJSONString`; все принимают значение `JSON` (`CAST(col AS JSON)` для колонки `String`); тип колонки `JSON` сопоставляется только с обычным `JsonObject` |
| Словари | `dictGet`, `dictGetOrDefault`, `dictHas`, `dictGetHierarchy`, `dictGetChildren`, `dictIsIn` (нужен сконфигурированный `CREATE DICTIONARY`) |
| Функции сведений о сеансе | `currentUser()`, `currentDatabase()`, `version()` (`session_user`/`current_schema` недоступны) |
| `GROUP BY ... WITH TOTALS` | `with totals` (отдельная строка итогов не отдаётся `ClickHouse.Driver`) |
| `LIMIT n BY expr` | `limit [offset, ]n by col1, col2` (перед финальным `LIMIT`) |
| Модификаторы запроса | `final`, `sample r [offset o]`, `prewhere`, `settings k = v` (`FINAL`/`PREWHERE` требуют поддерживающего движка таблицы) |
| Табличные функции | `numbers`/`numbers_mt` (колонка `UInt64 number` приводится к `Int64`), `zeros`/`zeros_mt` (`zero UInt8`), `generateRandom` (встроенные `generate_random()`/`generate_random(seed)` фиксируют структуру `id UInt64, value Float64, name String` и приводят `id` к `Int64`), а также серверные/кластерные `url(url, format, structure)`, `s3(url, format, structure)`, `file(path, format, structure)`, `remote(addresses, db, table)`, `remote_secure(...)`, `cluster(cluster, db, table)`, `cluster_all_replicas(...)` (схема строки — generic-интерфейс `TRow` вызывающего), `values` (структура из `TRow`) |
| Функции массивов | Для колонок и выражений `Array(T)` доступны `length`, `has`, `indexOf`, `hasAny`, `hasAll`, `startsWith`, `endsWith`, `hasSubstr`, `arrayStringConcat`, `splitByChar`, `arraySort`, `arrayReverse`, `arrayDistinct`, `range`, `arrayEnumerate`, `arrayCumSum`, `arraySlice` и `arrayPushBack`. CLR-метод `string.Split` преобразуется в SQL `splitByChar(separator, value)` под [`StringSplit`](xref:NextORM.Core.ISqlDialect.StringSplit) (разделитель должен состоять из одного символа). `arrayJoin(array)` разворачивает массив, возвращая строку на каждый элемент; `EntityBuilder.ArrayJoin`/`LeftArrayJoin` добавляют клаузу `[left ]array join expr, ...`. Варианты `ArrayJoinElement`/`LeftArrayJoinElement` связывают развёрнутый элемент с `ArrayJoinProjection<TEntity, TElement>.Element`, а исходную сущность помещают в `.Item1`; выражению назначается псевдоним, на который ссылается `p.Element` (см. [`ClickHouseFunctions`](xref:NextORM.Core.ClickHouseFunctions), [`ArrayJoinKind`](xref:NextORM.Core.ArrayJoinKind), [`ArrayJoinProjection`](xref:NextORM.Core.ArrayJoinProjection`2)) |
| Кортежи | Нативная колонка/выражение `Tuple(...)` проецируется как `System.Tuple<...>` (арность 1–7). `Tuple.Create(a, b, ...)` формирует SQL `tuple(a, b, ...)`, а `System.Tuple<...>.ItemN` — `tupleElement(t, n)`; оба варианта используют [`SupportsTupleFunctions`](xref:NextORM.Core.ISqlDialect.SupportsTupleFunctions). `untuple` не поддерживается, поскольку меняет набор колонок результата |
| Нативный тип колонки JSON | Тип колонки `JSON` с корнем-объектом: свойство `[JsonColumn]` (`Auto`/`Native`: POCO/`JsonObject`/`JsonDocument`/`JsonElement` с корнем-объектом) и `JsonObject`/`JsonDocument`/`JsonElement` (чтение и параметр) преобразуются в него; массивы и скалярные корни сразу отклоняются. Верхнеуровневую скалярную проекцию `Select(x => x.Doc)` не обрабатывает классификатор проекций ядра — используйте анонимный тип или DTO. `Text` сохраняет колонку `String`; обычная строка `string` и устаревший псевдоним `Object('json')` не поддерживаются. См. [Поддержка JSON](../guide/16-json.md#отобразить-clr-объект-на-нативную-json-колонку) |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | `NotSupportedException` (у драйвера нет потоковых геттеров) |

### Строковые литералы и экранирование в LIKE

Встроенный строковый литерал заключается в одинарные кавычки, апострофы и обратные слэши
удваиваются, а остальные символы C0 записываются как `\xNN`. Клауза `ESCAPE` **никогда** не
выдаётся: движок отвергает любое её написание, а литерал шаблона `LIKE` уже несёт `\%`/`\_`.
Поэтому пользовательский символ экранирования `LIKE` (третий аргумент `SqlFunctions.Sql.like`)
сразу вызывает `NotSupportedException` с упоминанием ClickHouse.

```sql
select `Id` as `Id`
 from simple_entity
 where `Name` like 'a\%b'
```

## Замечания и ограничения

- Нативная `arrayExcept` существует только с ClickHouse 25.9. `SqlFunctions.ClickHouse.array_except`
  остаётся в публичном API: необъявленный контекст сохраняет отказ закреплённой 25.8
  (`NotSupportedException` на этапе трансляции, SQL не генерируется), контекст с объявленной 25.9
  или новее генерирует SQL `arrayExcept(...)`, а контекст с объявленной более старой версией отклоняет
  вызов сообщением с требуемой `25.9` и объявленной версией. См.
  [Объявление версии сервера](#объявление-версии-сервера).
- SQL для `GROUP BY ... WITH TOTALS` генерируется корректно, но официальный `ClickHouse.Driver`
  возвращает строку итогов отдельным блоком ответа, который не отдаётся через `IDataReader`, поэтому
  материализуются только строки групп. Другой драйвер может предоставлять итоги через свой интерфейс
  чтения; nextorm только добавляет модификатор в SQL.
- Параметры ClickHouse передаются как параметры HTTP-запроса. Для массовой вставки следует
  использовать нативный бинарный путь провайдера (см. [Массовая вставка](#массовая-вставка)), который
  построитель запросов предоставляет через `CreateBulkInsertBuilder`; утверждение
  `INSERT ... VALUES` остаётся портируемым запасным вариантом (`Mode.Portable`).
- Для `null`-значений параметров тип ClickHouse невозможно вывести только из значения CLR. Когда
  запрос связывает параметр `null`, задайте явный тип параметра на уровне драйвера (например,
  пользовательским резолвером) или приведите маркер параметра в SQL.
- ClickHouse отвергает явный оконный фрейм у стандартных `lag`/`lead` (и других не учитывающих фрейм
  оконных функций) с `BAD_ARGUMENTS`. Когда расчёт должен учитывать фрейм, используйте
  `SqlFunctions.ClickHouse.lag_in_frame`/`lead_in_frame`; их «обычные» аналоги `lag`/`lead`
  фрейм-агностичны.
- `multi_if` возвращает общий супертип, который ClickHouse выводит для ветвей. Если `TResult` — числовой
  CLR-тип, весь вызов приводится к нему (`cast(multiIf(...) as Int64)`, `Float64`, ...), потому что иначе
  ClickHouse материализует общий тип (например `UInt8` для маленьких целых литералов), не совпадающий с
  объявленным CLR `TResult`; нечисловые результаты (строка, дата) не кастуются, поэтому для них выбирайте
  `TResult`, совпадающий с ветвями.
- Функции нативного JSON (`json_value`/`json_query`/`json_exists`, `json_all_paths`/
  `json_all_paths_with_types`/`to_json_string`) включаются флагом `SupportsJsonExtract`. Пара
  `JSONAllPaths` принимает нативное значение `JSON` (колонку `String` приведите через
  `CAST(col AS JSON)`); `json_all_paths` проецируется как `string[]`, а `json_all_paths_with_types`
  отдаёт нативный `Map(String, String)` как `Dictionary<string, string>` (мост к коллекции —
  `mapKeys`/`mapValues`). Нативный *тип колонки* `JSON` имеет корень-объект и обслуживает свойство
  `[JsonColumn]` (`Auto`/`Native`: POCO/`JsonObject`/`JsonDocument`/`JsonElement` с корнем-объектом), а
  также «голые» `JsonObject`/`JsonDocument`/`JsonElement` в проекции и параметре; проецируйте через
  анонимный тип или DTO, потому что «голый» скаляр верхнего уровня `Select(x => x.Doc)` не
  обрабатывается ядровым классификатором проекции. Пустой `{}` остаётся непустым значением, а SQL `NULL`
  в `Nullable(JSON)` остаётся отличным от него. Массивы и скалярные корни сразу отклоняются с
  `NotSupportedException`; чтение «голой» `string` из колонки `JSON` и легаси-алиас `Object('json')` не
  поддерживаются — алиасу нужен connection-level `allow_experimental_object_type` (который nextorm
  никогда не выставляет), и даже тогда чтение материализуется как `Tuple<SByte,String>`, а не через
  нативный транспорт `JsonObject`
  ([Поддержка JSON](../guide/16-json.md#отобразить-clr-объект-на-нативную-json-колонку)).
- В `hits_v1` и других широких таблицах колонок намного больше, чем объявляет интерфейс сущности.
  Вместо маппинга всех колонок лишние можно спроецировать по имени через
  [`SqlFunctions.Column<T>`](xref:NextORM.Core.SqlFunctions.Column``1(System.Object,System.String)) (см.
  [Запросы и проекции](../guide/02-projections.md#колонки-по-имени)); имя — сырое имя,
  всегда безопасно квотируемое диалектом (независимо от опции
  [`UseQuotedIdentifiers`](xref:NextORM.Core.DataSessionBuilder.UseQuotedIdentifiers(System.Boolean))).
- Терминалы потокового чтения LOB (`ToStream`/`ToTextReader`) отклоняются через `NotSupportedException`:
  у `ClickHouse.Driver` нет потоковых геттеров (см.
  [Потоковое чтение больших объектов](../guide/28-large-objects.md)).

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `CH`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-ch"></a>[`QCC-001-CH`](#qcc-001-ch) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-ch"></a>[`QCC-002-CH`](#qcc-002-ch) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-ch"></a>[`QCC-003-CH`](#qcc-003-ch) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-ch"></a>[`QCC-004-CH`](#qcc-004-ch) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-ch"></a>[`QCC-005-CH`](#qcc-005-ch) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-ch"></a>[`QCC-006-CH`](#qcc-006-ch) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-ch"></a>[`QCC-007-CH`](#qcc-007-ch) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-ch"></a>[`QCC-008-CH`](#qcc-008-ch) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-009-ch"></a>[`QCC-009-CH`](#qcc-009-ch) | [Соединение `FULL JOIN`](../features/index.md#qcc-009) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-ch"></a>[`QCC-010-CH`](#qcc-010-ch) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-ch"></a>[`QCC-011-CH`](#qcc-011-ch) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-ch"></a>[`QCC-012-CH`](#qcc-012-ch) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-014-ch"></a>[`QCC-014-CH`](#qcc-014-ch) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-015-ch"></a>[`QCC-015-CH`](#qcc-015-ch) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll и ExceptAll](../guide/08-set-operations.md#intersectall-и-exceptall) |
| <a id="qcc-016-ch"></a>[`QCC-016-CH`](#qcc-016-ch) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-017-ch"></a>[`QCC-017-CH`](#qcc-017-ch) | [Именованные окна (`WINDOW`)](../features/index.md#qcc-017) | [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| <a id="qcc-018-ch"></a>[`QCC-018-CH`](#qcc-018-ch) | [Поиск ближайших векторов через `VectorSearch`](../features/index.md#qcc-018) | [Общий API векторов и поиска](../guide/36-ai-and-vector-search.md#общий-api-векторов-и-поиска) |
| <a id="qcc-019-ch"></a>[`QCC-019-CH`](#qcc-019-ch) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-ch"></a>[`QCC-020-CH`](#qcc-020-ch) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-ch"></a>[`QCC-021-CH`](#qcc-021-ch) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-ch"></a>[`QCC-022-CH`](#qcc-022-ch) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-ch"></a>[`QCC-023-CH`](#qcc-023-ch) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-ch"></a>[`QCC-024-CH`](#qcc-024-ch) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-ch"></a>[`QEX-001-CH`](#qex-001-ch) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-ch"></a>[`QEX-002-CH`](#qex-002-ch) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-ch"></a>[`QEX-003-CH`](#qex-003-ch) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-ch"></a>[`QEX-004-CH`](#qex-004-ch) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-ch"></a>[`QEX-005-CH`](#qex-005-ch) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-ch"></a>[`QFN-001-CH`](#qfn-001-ch) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-ch"></a>[`QFN-002-CH`](#qfn-002-ch) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-ch"></a>[`QFN-003-CH`](#qfn-003-ch) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-ch"></a>[`QFN-004-CH`](#qfn-004-ch) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-005-ch"></a>[`QFN-005-CH`](#qfn-005-ch) | [Календарное усечение `SqlFunctions.Sql.date_trunc`](../features/index.md#qfn-005) | [Усечение даты (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#усечение-даты-postgresql-sql-server-clickhouse) |
| <a id="qfn-006-ch"></a>[`QFN-006-CH`](#qfn-006-ch) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-ch"></a>[`QLN-001-CH`](#qln-001-ch) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-ch"></a>[`QLN-002-CH`](#qln-002-ch) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-ch"></a>[`QLN-003-CH`](#qln-003-ch) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-ch"></a>[`QSL-001-CH`](#qsl-001-ch) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-ch"></a>[`QSL-002-CH`](#qsl-002-ch) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-ch"></a>[`QSL-003-CH`](#qsl-003-ch) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-ch"></a>[`DCX-001-CH`](#dcx-001-ch) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-ch"></a>[`DCX-002-CH`](#dcx-002-ch) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-ch"></a>[`DCX-003-CH`](#dcx-003-ch) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| <a id="dcx-004-ch"></a>[`DCX-004-CH`](#dcx-004-ch) | [Переданное приложением соединение `DbConnection`](../features/index.md#dcx-004) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-ch"></a>[`DMP-001-CH`](#dmp-001-ch) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-ch"></a>[`DMP-002-CH`](#dmp-002-ch) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-ch"></a>[`DMP-003-CH`](#dmp-003-ch) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-ch"></a>[`DRT-001-CH`](#drt-001-ch) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-ch"></a>[`DRT-002-CH`](#drt-002-ch) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-ch"></a>[`DRT-003-CH`](#drt-003-ch) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-ch"></a>[`DOB-001-CH`](#dob-001-ch) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-ch"></a>[`DOB-002-CH`](#dob-002-ch) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-ch"></a>[`DOB-003-CH`](#dob-003-ch) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-ch"></a>[`DOB-004-CH`](#dob-004-ch) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-ch"></a>[`DOB-005-CH`](#dob-005-ch) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-ch"></a>[`DWR-001-CH`](#dwr-001-ch) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-ch"></a>[`DWR-002-CH`](#dwr-002-ch) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-ch"></a>[`DWR-003-CH`](#dwr-003-ch) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-012-ch"></a>[`DWR-012-CH`](#dwr-012-ch) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| <a id="dwr-013-ch"></a>[`DWR-013-CH`](#dwr-013-ch) | [Массовая вставка `Native`](../features/index.md#dwr-013) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-001-ch"></a>[`DSC-001-CH`](#dsc-001-ch) | [Материализация запроса в таблицу (`ToTable`)](../features/index.md#dsc-001) | [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы) |
| <a id="dsc-005-ch"></a>[`DSC-005-CH`](#dsc-005-ch) | [Очистка таблицы (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Очистка таблицы (TRUNCATE)](../guide/18-delete-statement.md#очистка-таблицы-truncate) |
| <a id="dsc-006-ch"></a>[`DSC-006-CH`](#dsc-006-ch) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-ch"></a>[`DCM-001-CH`](#dcm-001-ch) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| <a id="dcm-003-ch"></a>[`DCM-003-CH`](#dcm-003-ch) | [Табличный параметр `ProcedureParameter.Table`](../features/index.md#dcm-003) | [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-ch"></a>[`SPE-001-CH`](#spe-001-ch) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-ch"></a>[`SPE-002-CH`](#spe-002-ch) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-ch"></a>[`SPE-003-CH`](#spe-003-ch) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-ch"></a>[`PEX-001-CH`](#pex-001-ch) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-ch"></a>[`PEX-002-CH`](#pex-002-ch) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-ch"></a>[`PEX-003-CH`](#pex-003-ch) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-002-ch"></a>[`PIN-002-CH`](#pin-002-ch) | [Драйвер LINQPad: динамический режим](../features/index.md#pin-002) | [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных) |
| <a id="pin-003-ch"></a>[`PIN-003-CH`](#pin-003-ch) | [Драйвер LINQPad: статический режим](../features/index.md#pin-003) | [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста) |
| <a id="pin-004-ch"></a>[`PIN-004-CH`](#pin-004-ch) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-ch"></a>[`PIN-005-CH`](#pin-005-ch) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Обзор провайдеров](overview.md)
- [MySQL](mysql.md)
- [MariaDB](mariadb.md)
- [In-memory](in-memory.md)
- [Ограничения и что вне области](../advanced/limitations.md)

---

Source: `src/nextorm.clickhouse/ClickHouseDialect.cs`, `src/nextorm.clickhouse/ClickHouseDataSession.cs`,
`src/nextorm.clickhouse/DI/ClickHouseDataSessionOptionsBuilderExtensions.cs`,
`tests/nextorm.clickhouse.tests/Dialect/ClickHouseDialectTests.cs`, `tests/nextorm.clickhouse.tests/SqlGeneration/SqlGenerationTests.cs`.
