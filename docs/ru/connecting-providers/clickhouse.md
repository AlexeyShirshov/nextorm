# Провайдер ClickHouse

> Используйте `nextorm.clickhouse` для ClickHouse. Провайдер формирует SQL с параметрами `@name` (драйвер переписывает их в `{name:Type}`), идентификаторами в обратных кавычках, конкатенацией `concat(...)`, постраничной выборкой `limit`/`offset` и типами ClickHouse.

**Предварительные требования:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

На [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder) доступны две перегрузки
(`src/nextorm.clickhouse/DI/ClickHouseDataContextOptionsBuilderExtensions.cs`):

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

var builder = new DataContextBuilder()
    .UseClickHouse("Host=localhost;Port=8123;Username=default;Password=secret;Database=app");

using var ctx = builder.CreateDataContext();   // IDataContext
```

Также можно создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.ClickHouse;

using IDataContext ctx = new ClickHouseDataContext(
    "Host=localhost;Username=default;Database=app", new DataContextBuilder());
```

> **Методы-расширения.** Эксклюзивные для ClickHouse fluent-члены — `Final`, `PreWhere`, `Settings`,
> `Sample`, `LimitBy`, `WithTotals`, `ArrayJoin`/`LeftArrayJoin`/`ArrayJoinElement`/`LeftArrayJoinElement`,
> `SemiJoin`/`AntiJoin`/`PasteJoin` и `j => j.Global()` — не входят в общий API `nextorm`.
> Они поставляются пакетом `nextorm.clickhouse` как методы-расширения; добавьте
> `using NextORM.ClickHouse;`, и цепочки ниже компилируются без изменений.

## Конкатенация строк

Диалект преобразует сложение строк в C# в вызов `concat(...)`:

```csharp
var query = ctx.From<ISimpleEntity>().Select(x => new { Label = "id:" + x.Id });
```

Сгенерированный SQL:

```sql
select concat('id:', id) as `Label`
 from simple_entity
```

## Обзор

[`ClickHouseDataContext`](xref:NextORM.ClickHouse.ClickHouseDataContext) (`src/nextorm.clickhouse/ClickHouseDataContext.cs`) оборачивает официальный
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
using var ctx = new ClickHouseDataContext(
    new Version(25, 9),
    "Host=localhost;Username=default;Database=app",
    new DataContextBuilder());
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
public sealed class Declared25Context : ClickHouseDataContext
{
    public Declared25Context(string connectionString, DataContextBuilder optionsBuilder)
        : base(new Version(25, 9), connectionString, optionsBuilder)
    {
    }
}

var builder = new DataContextBuilder();
builder.Factory = b => new Declared25Context(connectionString, b);   // путь через DI
```

Второе, отличающееся объявление для того же типа бросает `InvalidOperationException` до подготовки
любого запроса. Конструкторы с клиентом и источником данных неверсионированные: они всегда создают
диалект закреплённой базовой версии.

## Табличные параметры

ClickHouse эмулирует табличный параметр нативным массивом, связываемым через `ProcedureParameter.Table<T>` ([`SupportsTableValuedParameters`](xref:NextORM.Core.ISqlDialect.SupportsTableValuedParameters) равно `true`): скалярный тип строки связывается как `Array(T)`, а тип-сущность — как `Array(Tuple(col1, col2, ...))`, и сервер разворачивает массив через `arrayJoin`. Провайдер задаёт драйверу явный `ClickHouseType` (оборачивая nullable-колонку в `Nullable(...)`), потому что драйвер выводит non-nullable тип из CLR-значения и иначе не смог бы сериализовать null-элемент или пустой массив. Столбец `decimal` связывается как объявленный `Decimal(p, s)` (из `[DecimalPrecision(p, s)]` или fluent-отображения) либо как `Decimal(38, 10)`, если ничего не объявлено.

```csharp
using var ctx = new ClickHouseDataContext(
    "Host=localhost;Username=default;Database=app", new DataContextBuilder());

// Скалярный набор: select arrayJoin(@ids).
using var scalar = ctx.ExecuteRaw(
    "select arrayJoin(@ids) as value order by value",
    [ProcedureParameter.Table("ids", new[] { 3, 1, 2 })]);
var values = scalar.Read<int>();   // [1, 2, 3]

// Набор сущностей: select t.1, t.2 from (select arrayJoin(@rows) as t).
using var entity = ctx.ExecuteRaw(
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

Формы `format(JSONEachRow, ...)`, `values()` и `input()` для связанного параметра **не** используются — `format`/`values` требуют литеральной структуры, а `input` допустим только в `INSERT ... SELECT`, поэтому поддерживаемая эмуляция — именно массив. В ClickHouse **нет хранимых процедур** ([`SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures) равно `false`, а `ExecuteProcedure` бросает `NotSupportedException`), поэтому параметр потребляется SQL из `ExecuteRaw`/`ExecuteRawAsync`, вызывающим `arrayJoin` самостоятельно. `TypeName` — только для SQL Server и отклоняется через `ArgumentException`. Пустой набор связывается пустым массивом, а null-элементы, nullable-колонки и пустые наборы покрыты тестами провайдера. Поддерживаются только CLR-типы с маппингом на ClickHouse — набор скалярных колонок (целочисленные типы, `float`/`double`, `decimal` как объявленный `Decimal(p, s)` или `Decimal(38, 10)`, `bool`, `string`/`char`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`, перечисление как его базовое число; `TimeOnly` как `String` в инвариантном формате `HH:mm:ss.fffffff`, `TimeSpan` как `Int64` в объявленной единице длительности (по умолчанию тики), `byte[]` как `String`); любой другой тип колонки бросает `NotSupportedException`. Колонка `byte[]` связывается как `String`, поэтому читатель строк возвращает `string`, а не `byte[]` — не полагайтесь на круговой путь `byte[]`. Набор отправляется одним параметром-массивом, без стриминга и копирования, поэтому для очень больших наборов используйте API бинарной вставки драйвера. См. [Сырой SQL: табличные параметры](../guide/14-raw-sql.md#табличные-параметры).

## Массовая вставка

Встроенный путь использует `ClickHouseClient.InsertBinaryAsync` и собственный клиент контекста; для него нужен
`ClickHouse.Driver` (`ClickHouseClient`/`ClickHouseDataSource` — перегрузки `UseClickHouse`). Настройки клиента
копируются для вставки; объект настроек вызывающего и настройки соединения никогда не мутируются.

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
  [`UseQuotedIdentifiers`](xref:NextORM.Core.DataContextBuilder.UseQuotedIdentifiers(System.Boolean))).
- Терминалы потокового чтения LOB (`ToStream`/`ToTextReader`) отклоняются через `NotSupportedException`:
  у `ClickHouse.Driver` нет потоковых геттеров (см.
  [Потоковое чтение больших объектов](../guide/28-large-objects.md)).

## Поддерживаемые фичи

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-009`](../features/index.md#qcc-009), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-014`](../features/index.md#qcc-014), [`QCC-015`](../features/index.md#qcc-015), [`QCC-016`](../features/index.md#qcc-016), [`QCC-017`](../features/index.md#qcc-017), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002), [`QFN-003`](../features/index.md#qfn-003), [`QFN-004`](../features/index.md#qfn-004), [`QFN-005`](../features/index.md#qfn-005), [`QFN-006`](../features/index.md#qfn-006) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL в запросах | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003), [`DCX-004`](../features/index.md#dcx-004) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Маршрутизация и шардирование | [`DRT-001`](../features/index.md#drt-001), [`DRT-002`](../features/index.md#drt-002), [`DRT-003`](../features/index.md#drt-003) |
| Наблюдение и политики доступа | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Изменение данных | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-012`](../features/index.md#dwr-012), [`DWR-013`](../features/index.md#dwr-013) |
| Схема и миграции | [`DSC-001`](../features/index.md#dsc-001), [`DSC-005`](../features/index.md#dsc-005), [`DSC-006`](../features/index.md#dsc-006) |
| Команды и пакеты | [`DCM-001`](../features/index.md#dcm-001), [`DCM-003`](../features/index.md#dcm-003) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Операторы пакета расширений | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Интеграции и инструменты | [`PIN-002`](../features/index.md#pin-002), [`PIN-003`](../features/index.md#pin-003), [`PIN-004`](../features/index.md#pin-004), [`PIN-005`](../features/index.md#pin-005) |

## См. также

- [Обзор провайдеров](overview.md)
- [MySQL](mysql.md)
- [MariaDB](mariadb.md)
- [In-memory](in-memory.md)
- [Ограничения и что вне области](../advanced/limitations.md)

---

Source: `src/nextorm.clickhouse/ClickHouseDialect.cs`, `src/nextorm.clickhouse/ClickHouseDataContext.cs`,
`src/nextorm.clickhouse/DI/ClickHouseDataContextOptionsBuilderExtensions.cs`,
`tests/nextorm.clickhouse.tests/Dialect/ClickHouseDialectTests.cs`, `tests/nextorm.clickhouse.tests/SqlGeneration/SqlGenerationTests.cs`.
