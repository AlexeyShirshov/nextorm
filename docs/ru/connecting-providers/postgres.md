# Провайдер PostgreSQL

> Используйте `nextorm.postgres` для PostgreSQL. Провайдер формирует SQL с параметрами `@name`, постраничной выборкой `limit`/`offset`, `coalesce`, частями даты `extract` и агрегатами `stddev`/`variance`; поддерживает `INTERSECT ALL`/`EXCEPT ALL` и требует заключать псевдонимы в двойные кавычки.

**Перед началом:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

Используйте строку подключения, если контекст должен сам создать соединение и владеть им:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var builder = new DataContextBuilder().UsePostgres(
    "Host=localhost;Database=app;Username=app;Password=secret");
using var ctx = builder.CreateDataContext();
```

Чтобы повторно использовать соединение, которым владеет вызывающий код, передайте его в `UsePostgres`:

```csharp
using var connection = new Npgsql.NpgsqlConnection("Host=localhost;Database=app;...");
var builder = new DataContextBuilder().UsePostgres(connection);
using var ctx = builder.CreateDataContext();
```

Можно также создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.Postgres;

using IDataContext ctx = new PostgresDataContext(
    "Host=localhost;Database=app;...", new DataContextBuilder());
```

## Обзор

[`PostgresDataContext`](xref:NextORM.Postgres.PostgresDataContext) (`src/nextorm.postgres/PostgresDataContext.cs`) оборачивает `Npgsql`. Он создаёт
`NpgsqlConnection` и передаёт значения параметров null как `DBNull` (Npgsql отклоняет значение параметра null).

[`PostgresDialect`](xref:NextORM.Postgres.PostgresDialect) (`src/nextorm.postgres/PostgresDialect.cs`) — это диалект:

- маркер параметра `@name`;
- конкатенация строк с помощью `||`;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) формирует `coalesce(a, b)`;
- логические литералы — `true`/`false`;
- идентификаторы используют двойные кавычки ([`Escape`](xref:NextORM.Core.ISqlDialect.Escape(System.String)) возвращает `"name"`), и [`MakeColumnReference`](xref:NextORM.Core.ISqlDialect.MakeColumnReference(System.String)) тоже квотирует имя,
  чтобы квотированный псевдоним сохранялся, когда на него ссылаются из внешнего запроса;
- производные таблицы и табличные функции должны иметь псевдонимы ([`RequireSubqueryAlias`](xref:NextORM.Core.ISqlDialect.RequireSubqueryAlias) равно `true`, и его
  следствием является то, что псевдоним выдаётся всегда);
- `INTERSECT ALL` / `EXCEPT ALL` поддерживаются ([`SupportsIntersectExceptAll`](xref:NextORM.Core.ISqlDialect.SupportsIntersectExceptAll) равно `true`);
- массивы поддерживаются ([`SupportsArrays`](xref:NextORM.Core.ISqlDialect.SupportsArrays) равно `true`): параметры-массивы с квантификаторами
  `any`/`all` и функции для массивов, с двумя исключениями по имени ([`SupportsArrayFunction`](xref:NextORM.Core.ISqlDialect.SupportsArrayFunction(System.String)):
  `array_reverse` отклоняется на любой версии PostgreSQL, а `array_sort` доступна только при явно заданной версии 18+);
- JSON/JSONB поддерживается ([`SupportsPostgresJsonSql`](xref:NextORM.Core.ISqlDialect.SupportsPostgresJsonSql) равно `true`, только PostgreSQL; нативное хранение `jsonb` —
  [`SupportsJson`](xref:NextORM.Core.ISqlDialect.SupportsJson)): агрегаты `json_agg`/`jsonb_agg`, функции
  построения/доступа и операторы `->`/`->>`/`@>`/`?`, а параметры `JsonDocument`/`JsonElement`/`JsonNode`
  привязываются как `jsonb`;
- `greatest`/`least` и предложение `FILTER (WHERE ...)` у агрегатов включены ([`SupportsGreatestLeast`](xref:NextORM.Core.ISqlDialect.SupportsGreatestLeast) равно `true`, а
  [`AggregateFilterStyle`](xref:NextORM.Core.ISqlDialect.AggregateFilterStyle) — `AnsiFilter`, когда настроенная версия сервера не задана или 9.4+, а на версии
  ниже 9.4 диалект отклоняет фильтрующие агрегаты через `NotSupportedException`);
- `date_trunc` включён ([`SupportsDateTrunc`](xref:NextORM.Core.ISqlDialect.SupportsDateTrunc) равно `true`);
- арифметика дат включена ([`SupportsDateArithmetic`](xref:NextORM.Core.ISqlDialect.SupportsDateArithmetic) равно `true`): `SqlFunctions.Sql.date_add`/`end_of_month`
  и методы `DateTime.Add*` преобразуются в интервальную арифметику PostgreSQL
  (`x + (n * interval '1 day')`, `date_trunc('month', x) + interval '1 month - 1 day'`);
- колонка `TimeSpan` отображает PostgreSQL `interval` только для значений с **нулевыми месяцами**:
  возвращённый interval с ненулевой месячной составляющей (любого знака) отклоняется через
  `InvalidCastException` с указанием календарных месяцев. При нулевых месяцах дни и микросекунды
  конвертируются точно с проверкой переполнения: непредставимое значение вызывает `OverflowException`,
  а не циклическое переполнение. Колонки `time`/`timetz` используют аксессор
  `TimeSpan` драйвера, а для колонки `time` поддерживается проекция `TimeOnly` (точность до
  микросекунды, значение проверяется на принадлежность суткам);
- агрегаты `string_agg`/`array_agg` включены ([`SupportsStringArrayAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStringArrayAggregates) равно `true`);
- полнотекстовый поиск включён ([`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText) равно `true`): `SqlFunctions.Sql.contains` преобразуется в
  `to_tsvector(col) @@ plainto_tsquery(search)`, а `freetext` — `websearch_to_tsquery(search)`;
  ранжирование доступно через встроенные функции `SqlFunctions.Postgres.ts_rank`/`ts_rank_cd`/`ts_headline` (доступность определяется
  [`SupportsTextSearchFunctions`](xref:NextORM.Core.ISqlDialect.SupportsTextSearchFunctions));
- расширенная библиотека скалярных функций включена ([`SupportsExtendedScalarFunctions`](xref:NextORM.Core.ISqlDialect.SupportsExtendedScalarFunctions) равно `true`):
  дополнительные математические (`asin`, `cbrt`, `mod`, ...), строковые (`split_part`,
  `lpad`, `initcap`, ...), POSIX-регулярные выражения (`regexp_replace`, `regexp_like`, ...), дата/время
  (`make_interval`, `justify_days`, `justify_hours`, `to_char`, `to_date`, ...), `num_nulls`/`num_nonnulls`
  и помощник типа `pg_typeof`;
- функции сведений о сеансе включены ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions) равно `true`):
  `SqlFunctions.Sql.current_user`/`session_user`/`current_schema` представлены ключевыми словами, а
  `current_database`/`version` — как `current_database()`/`version()`;
- генераторы UUID включены ([`UuidGenerators`](xref:NextORM.Core.ISqlDialect.UuidGenerators) равно `true`):
  `SqlFunctions.Sql.gen_random_uuid()` формирует `gen_random_uuid()` (PostgreSQL 13+), а
  `uuidv7()` — как `uuidv7()` только при **явно** заданной версии сервера 18 или новее; ниже 18 и при
  незаданной версии вызов отклоняется при подготовке с `NotSupportedException`, и UUID v4 не подставляется;
- логические, битовые, статистические и упорядоченные агрегаты включены ([`SupportsBooleanAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBooleanAggregates),
  [`SupportsBitAggregates`](xref:NextORM.Core.ISqlDialect.SupportsBitAggregates), [`SupportsStatisticalAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStatisticalAggregates) и [`SupportsOrderedAggregates`](xref:NextORM.Core.ISqlDialect.SupportsOrderedAggregates) равны `true`):
  `bool_and`/`bool_or`/`every`, `bit_and`/`bit_or`/`bit_xor`, `corr`/`covar_*`/`regr_*` и
  `percentile_cont`/`percentile_disc`/`mode` с `WITHIN GROUP`;
- набор упорядоченных квантилей дополнен составной функцией `median`
  (`SqlFunctions.Postgres.median(() => x)` → `percentile_cont(0.5) within group (order by x)`,
  **агрегат**: одна строка на группу) под отдельным флагом
  [`SupportsOrderedPercentiles`](xref:NextORM.Core.ISqlDialect.SupportsOrderedPercentiles).
  Непрерывная форма интерполирует, поэтому `percentile_cont` и `median` требуют выражения сортировки
  с плавающей точкой и отклоняют целочисленное/numeric
  (`The percentile_cont function on PostgreSQL requires a floating-point sort expression.`);
  `percentile_disc` сохраняет тип выражения сортировки. Дробь — это `double` в `[0, 1]`, а не
  проценты, и проверяется до генерации SQL; у общего `SqlFunctions.Postgres.percentile` нет встроенного
  написания, вызов бросает `NotSupportedException`;
- имена агрегатов переотображаются: `stdev`→`stddev`, `stdevp`→`stddev_pop`, `var`→`variance`,
  `varp`→`var_pop`;
- `Math.Log` отображается на `ln(...)` (в PostgreSQL `log()` — это логарифм по основанию 10);
- `SqlFunctions.Postgres.log(base, x)` формирует `log((base)::numeric, (x)::numeric)`: единственная
  двухаргументная перегрузка — `log(numeric, numeric)`, поэтому оба операнда приводятся к `numeric`,
  а `null` в операнде даёт SQL `NULL`;
- `Math.Round(x, digits)` приводит первый аргумент `double`/`float` к `numeric`
  (`round((x)::numeric, digits)`): в PostgreSQL нет `round(double precision, integer)`;
- `SqlFunctions.Postgres.setseed(seed)` формирует `setseed(seed)` (доступность определяется свойством
  [`SupportsRandomSeed`](xref:NextORM.Core.ISqlDialect.SupportsRandomSeed)); `setseed` в PostgreSQL
  возвращает `void`, поэтому проецируемое значение всегда `null`;
- `DateTime.Now` преобразуется в `now()`, а `DateTime.UtcNow` — в `now() at time zone 'utc'`;
- части даты выражаются через `extract(part from value)`; `SqlFunctions.Sql.extract(part, value)`
  покрывает `quarter`/`week` (ISO)/`dow`/`isodow`, а `SqlFunctions.Sql.date_part("epoch", value)`
  формирует `cast(extract(epoch from value) as double precision)`;
- разбиение на страницы — `limit n` / `limit n offset m`; запрос только с offset выдаёт только `offset m`.

Агрегаты вариативности следуют общему контракту кардинальности: `Stdev`/`Var` дают `null` при нуле или
одном вносящем вклад значении, `Stdevp`/`Varp` — `null` при нуле и `0.0` при одном. Результат —
настоящий `Nullable<T>`, поэтому выборочный агрегат по пустому или однострочному набору
материализуется как `null`.

## Версия сервера

Можно задать версию сервера, чтобы определить доступность зависящего от версии синтаксиса. Настройка
**явная** — nextorm никогда не опрашивает живой сервер. Передайте версию через параметр `Version`
конструктора контекста; если его не задать, предполагается
PostgreSQL 9.4 или новее, поэтому предложение ANSI `FILTER (WHERE ...)` у агрегатов остаётся
включённым. Версия ниже 9.4 его отключает: фильтрующий агрегат бросает `NotSupportedException`.

Функции массивов и UUID с проверкой по имени — сознательное исключение из этого разрешающего
поведения незаданной версии. В PostgreSQL нет `array_reverse` ни в одном текущем релизе, а `array_sort`
и `uuidv7` появились только в 18, поэтому незаданная версия **отклоняет все три при подготовке**, а не
предполагает версию. Явная 18+ включает `array_sort`/`uuidv7`; `array_reverse` отклоняется на любой
версии. Остальные проверки доступности при незаданной версии не меняются; запасной вариант (`NULL`,
неизменённый массив, UUID v4) не подставляется.

```csharp
// Версия не задана: фильтрующие агрегаты включены (предполагается 9.4+), а array_reverse, array_sort и uuidv7 отклоняются.
using var current = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder());

// Привязка к 9.3: предложение FILTER (WHERE ...) у агрегатов отклоняется.
using var legacy = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(9, 3));

// Привязка к 17: array_sort() и uuidv7() тоже отклоняются при подготовке; array_reverse отклоняется всегда.
using var pg17 = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(17, 0));

// Версия 18: array_sort() и uuidv7() используют встроенные функции; array_reverse по-прежнему отклоняется.
using var pg18 = new PostgresDataContext("Host=localhost;Database=app;...", new DataContextBuilder(), new Version(18, 0));
```

Версия неизменяема и фиксируется на **конкретный тип контекста** на всё время жизни процесса. Два
контекста одного конкретного типа, запрашивающие разные версии, бросают `InvalidOperationException`;
чтобы работать с несколькими версиями в одном процессе, объявите для каждой отдельный подкласс
контекста:

```csharp
public sealed class Postgres93DataContext : PostgresDataContext
{
    public Postgres93DataContext(string connectionString, DataContextBuilder builder)
        : base(connectionString, builder, new Version(9, 3)) { }
}
```

## Разбиение на страницы

```csharp
ctx.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
ctx.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // offset 10
```

```sql
select id
 from simple_entity limit 5 offset 10
select id
 from simple_entity offset 10
```

`OFFSET` может появляться сам по себе, но `LIMIT` должен идти первым, когда присутствуют оба. Поскольку PostgreSQL
не требует внедрённой сортировки, `ORDER BY` не добавляется.

## Coalesce, части даты и агрегаты

```csharp
var query = ctx.From<IComplexEntity>()
    .Select(x => new
    {
        Fallback = x.String ?? "",
        Year = x.Datetime!.Value.Year,
    });
```

```sql
select coalesce(somestring, '') as "Fallback", extract(year from dt) as "Year"
 from complex_entity
```

```csharp
var stdev = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.stdev((double)x.Id));  // stddev(...)
var varp  = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.varp((double)x.Id));   // var_pop(...)
```

`count` и `count_big` оба формируют `count(*)`, потому что `count` в PostgreSQL уже возвращает 64-битное
целое.

## Массивы

PostgreSQL — единственный поддерживаемый провайдер с нативными массивами; функции для массивов
находятся в [`Postgres`](xref:NextORM.Core.SqlFunctions.Postgres) ([`Sql`](xref:NextORM.Core.SqlFunctions.Sql) остаётся кросс-провайдерным). Массив передаётся одним
параметром, поэтому `column = any(@array)` работает и с runtime-параметром, и с захваченным массивом,
а SQL не зависит от количества элементов:

```csharp
var ids = new long[] { 1, 2, 3 };

ctx.From<IComplexEntity>().Where(e => SqlFunctions.Postgres.any(e.Id, ids));      // (id = any(@p0))
ctx.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(ids));    // id = any(@p0)
ctx.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(SqlFunctions.Parameter<long[]>(0))); // id = any(@norm_p0)
```

```sql
select id
 from complex_entity where (id = any(@p0))
```

Функции для массивов (`cardinality`, `array_length`, `array_position`, ...) и операторы `@>`/`&&`
описаны в разделе [Скалярные функции](../scalar-functions/06-arrays.md#массивы-postgresql). Два имени
отклоняются при подготовке даже на PostgreSQL: `array_reverse` (ни один релиз её не предоставляет) и
`array_sort` ниже явно заданной версии 18+. Остальные провайдеры отклоняют функции для массивов с
`NotSupportedException`.

## pgvector

Провайдер предоставляет четыре типа значений pgvector: `NextORM.Postgres.PgVector` (`vector`),
`PgHalfVector` (`halfvec`), `PgSparseVector` (`sparsevec`) и `PgBit` (`bit`). Каждый — `readonly struct` с
конечными координатами (`PgBit` хранит биты), `Dimensions` (или `Length`), индексатором с нуля,
`ToArray()`, текстовым форматом PostgreSQL в `ToString()` и разбором `Parse(string)`; `PgVector`
дополнительно реализует поэлементные `+`/`-`/`*`, умножение на `float` и `Normalize()`. Значения
передаются как текст PostgreSQL, поэтому плагин источника данных `UseVector()` не нужен. Массивы этих
типов отображаются на `vector[]`, `halfvec[]`, `sparsevec[]` и `bit[]`, а nullable-варианты преобразуют
SQL `NULL` в `null`.

Методы-маркеры в `SqlFunctions.Postgres` переводят из LINQ-выражений операторы расстояния `<->`, `<=>`,
`<#>`, `<+>`, `<~>` и `<%>`, поэлементные операторы `+`/`-`/`*`/`||` и функции `vector_dims`,
`vector_norm`, `l2_norm`, `l2_normalize`, `subvector`, `binary_quantize`, `hamming_distance` и
`jaccard_distance` в `SELECT`, `WHERE` и `ORDER BY … Take(k)`. Они доступны только на PostgreSQL и
отклоняются при подготовке на всех остальных провайдерах. Для операций расстояния размерности должны
совпадать, для операций `bit` — длины; иначе PostgreSQL возвращает ошибку. Расширение pgvector, столбцы и
индексы создаёт приложение, а не nextorm.

См. [SQL PostgreSQL](../guide/provider-specific-sql/postgresql.md#значения-pgvector).

### Унифицированный API поиска ближайших соседей

Core API `EntityBuilder<TEntity>.VectorSearch(...)` принимает общий тип `Vector` и существующие типы
PostgreSQL `PgVector`, `PgHalfVector` и `PgSparseVector`, если тип query-вектора совпадает с типом
отображённого свойства (`PgBit` остаётся для PostgreSQL-only маркеров расстояния между битами). Результат
содержит каждую сущность и её `Distance`; меньшие значения ближе. Общие метрики — косинусная,
евклидова/L2 и dot product (отрицательное скалярное произведение). PostgreSQL-specific маркеры
`SqlFunctions.Postgres` и типы pgvector сохраняются, включая дополнительные операции L1, Hamming и
Jaccard.

`Exact` использует функции расстояния pgvector (`cosine_distance`, `l2_distance` или
`negative_inner_product`) и для проекции `Distance`, и для сортировки, гарантируя точный поиск
ближайших соседей среди строк, отобранных источником. Эти функции не могут
использовать индексы расстояния HNSW/IVFFlat; точный поиск ближайших соседей вычисляет расстояния без
ANN-сортировки и может быть медленнее. `Approximate` использует операторы расстояния pgvector
(`<=>`, `<->` или `<#>`), которые допускают использование подходящего индекса HNSW или IVFFlat;
планировщик PostgreSQL сам решает, использовать ли доступный индекс. Поведение SQL Server не изменилось:
точный поиск использует `VECTOR_DISTANCE`, приближённый — явно выбранную грамматику `VECTOR_SEARCH`.
Установите pgvector, создайте подходящую колонку вектора и управляйте любым ANN-индексом в DDL
приложения. См. [унифицированный API и SQL PostgreSQL](../guide/provider-specific-sql/postgresql.md#унифицированный-api-поиска-ближайших-соседей).

## Range-типы

PostgreSQL — единственный поддерживаемый провайдер с нативными range-типами (`int4range`, `int8range`,
`numrange`, `tsrange`, `tstzrange`, `daterange`). Для колонки или параметра используйте
[`Range<T>`](xref:NextORM.Core.Range`1), общий для всех провайдеров тип; провайдер передаёт его через
Npgsql и считывает обратно, сохраняя неограниченные границы и пустой диапазон. Специфичные для PostgreSQL операции над диапазонами
(`overlaps`, `range_contains`/`range_contained_by`, `range_union`, `lower`/`upper`/`isempty`,
конструкторы и `empty_range<T>()`) находятся в
[`Postgres`](xref:NextORM.Core.SqlFunctions.Postgres); их доступность определяется свойством
[`SupportsRanges`](xref:NextORM.Core.ISqlDialect.SupportsRanges):

```csharp
var window = new Range<int>(15, 25);   // [15,25)

ctx.From<IReservation>()
    .Where(e => SqlFunctions.Postgres.overlaps(e.During, window))
    .Select(e => e.Id)
    .ToList();                          // (during && @p0)
```

Типы multirange (`int4multirange`…`datemultirange`) сопоставляются с `Range<T>[]` и используют те же имена
операторов, перегруженные для multirange, плюс `multirange`, `range_merge` и агрегаты
`range_agg`/`range_intersect_agg`. Полный список функций —
[Специфичный для PostgreSQL SQL](../guide/provider-specific-sql/postgresql.md#multirange).

In-memory-провайдер вычисляет все операции над диапазонами и мультидиапазонами с той же семантикой; остальные
провайдеры отклоняют её с `NotSupportedException`. Полная таблица — в разделе
[Специфичный для PostgreSQL SQL](../guide/provider-specific-sql/postgresql.md#range-типы).

## JSON и JSONB

PostgreSQL — единственный поддерживаемый провайдер с `json`/`jsonb`. Свойство `[JsonColumn]` отображает
CLR-объект на нативную колонку `jsonb` на чтение и запись (`Auto` storage; `Native` принудительно
включает `jsonb`, `Text` — текст), поэтому объект проходит цикл insert, update и `RETURNING`. Параметр
`JsonDocument`, `JsonElement` или `JsonNode` привязывается как `jsonb`, поэтому операторы доступа и
функции работают напрямую:

```csharp
using System.Text.Json;

var document = JsonDocument.Parse("""{"name":"Alice","tags":["a","b"]}""");

using var ctx = new PostgresDataContext(connectionString, new DataContextBuilder());
ctx.From<IComplexEntity>()
    .Where(e => SqlFunctions.Postgres.json_get_text(SqlFunctions.Parameter<JsonDocument>(0), "name") == "Alice")
    .Select(e => e.Id)
    .ToList(document);

ctx.From<IComplexEntity>()
    .Select(e => SqlFunctions.Postgres.jsonb_agg(e.String));   // jsonb_agg(somestring)
```

Привязка параметров провайдером: обычный параметр-строка с JSON привязывается как
`text`. Шесть аксессоров `json_get`/`json_get_text`/`json_get_path`/`json_get_path_text` (перегрузки по
строковому ключу и по индексу) работают локально в трансляторе — они применяют **контекстную SQL-типизацию**
к сырому клиентскому значению документа (литерал, захваченное значение или явный параметр) и разбирают его
как `jsonb` в сгенерированном SQL, а ключ/индекс/путь типизируют как `text`/`integer`/`text[]`. Нативная
колонка `json`/`jsonb` или серверное JSON-выражение выводятся без приведения, поэтому их типы операнда и
результата не меняются. Для любой другой JSON-функции разбирайте строку через
`SqlFunctions.Postgres.json_cast(value)`. «Голое» свойство `JsonNode`/`JsonNode?` (объявленное ровно как
`JsonNode`, не `JsonObject`/`JsonArray`)
читает нативную колонку `json`/`jsonb`: текст читается и разбирается для корней-объектов, массивов и
скаляров, как в скалярной (`Select(x => x.Data)`), так и в составной проекции. SQL `NULL` и JSON-литерал
`null` оба материализуются в CLR `null`. Объявленные свойства `JsonObject`/`JsonArray` и «голая»
*скалярная* проекция `JsonDocument`/`JsonElement` в эту поддержку не входят (отображайте их через
`[JsonColumn]` или проецируйте `JsonDocument`/`JsonElement` в именованной форме). Отображение
`[JsonColumn]` и привязка JSON-параметров не меняются, DDL колонок nextorm не генерирует.
Полный список функций и операторов (`json_agg`, `jsonb_build_object`, `->`, `->>`, `#>`, `@>`, `?`, `?|`, `?&`, ...)
описан в разделе [Скалярные функции](../scalar-functions/07-json-and-xml.md#json-и-jsonb-postgresql).
Другие провайдеры не поддерживают эти функции и операторы: вызов приводит к `NotSupportedException`.

`SqlFunctions.Sql.base64_encode` и `base64_decode` используют пару ядра `encode(value, 'base64')` /
`decode(value, 'base64')` (у результата encode явно удаляется завершающий перевод строки).
`SqlFunctions.Sql.crypt_gen_random` вызывает `gen_random_bytes` из расширения **`pgcrypto`**:
расширение должно быть установлено на сервере (`CREATE EXTENSION pgcrypto`). nextorm его не
устанавливает и не детектирует отсутствие — отсутствующее расширение проявляется нативной ошибкой
провайдера.

## Дополнительные функции и возможности

PostgreSQL также включает `greatest`/`least`, `date_trunc`, агрегаты `string_agg`/`array_agg`, предложение
`FILTER (WHERE ...)` у агрегатов, переносимый `iif` (формирует `case when ... then ... else ... end`),
оконные функции `percent_rank`/`cume_dist`/`nth_value` и встроенные наборные табличные функции
`generate_series`, `unnest`, `regexp_matches`, `regexp_split_to_table`, `jsonb_array_elements(_text)`,
`jsonb_each(_text)`, `jsonb_object_keys`, `jsonb_path_query`, `ts_stat` и record-функции
`jsonb_to_record`/`jsonb_to_recordset`
([`SqlFunctions.Postgres.jsonb_to_record<TRow>(json)`](xref:NextORM.Core.PostgresFunctions), схема
результата формируется как список определений колонок в псевдониме из `TRow` вызывающего под
[`SupportsResultSchema(TableFunctionSchema)`](xref:NextORM.Core.ISqlDialect.SupportsResultSchema(NextORM.Core.TableFunctionSchema))):

```csharp
ctx.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new
    {
        e.Int,
        Names = SqlFunctions.Sql.string_agg(e.String, ","),
        Big = SqlFunctions.Sql.count(() => e.Id > 10L)
    });   // string_agg(somestring, ',') ... count(*) filter (where (id > 10))
```

Они описаны в разделе
[Скалярные функции](../scalar-functions/05-aggregates.md#агрегаты-строк-и-массивов). SQLite
также принимает предложение `FILTER`; остальные функции доступны только в PostgreSQL.

## Операции над множествами `*ALL` и порядок NULL

PostgreSQL — единственный поддерживаемый реляционный провайдер, реализующий `INTERSECT ALL` и `EXCEPT ALL`.
Поэтому [`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0}))/[`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) формируют соответствующие SQL-операции напрямую.

```csharp
var q = a.Select(x => x.Id).IntersectAll(b.Select(x => x.Id));   // ... intersect all ...
```

PostgreSQL рассматривает `NULL` как наибольшее значение, поэтому `ORDER BY … DESC` ставит группу `NULL` первой. Общий
набор тестов избегает зависимости от этого; тест провайдера фиксирует это явно.

```csharp
var r = ctx.From<IComplexEntity>()
    .OrderByDescending(it => it.Int)
    .Select(it => new { it.Id })
    .ToList();
// r[0].Id == 1 (the row whose Int is NULL)
```

## Явное размещение NULL

В PostgreSQL есть `NULLS FIRST`/`NULLS LAST`, поэтому [`NullsPosition`](xref:NextORM.Core.NullsPosition)
`First`/`Last` добавляют этот модификатор напрямую, а [`ISqlDialect.SupportsNullsOrdering`](xref:NextORM.Core.ISqlDialect.SupportsNullsOrdering)
равен `true`:

```csharp
var r = ctx.From<IComplexEntity>()
    .OrderBy(it => it.Int, NullsPosition.Last)
    .Select(it => new { it.Id })
    .ToList();
// order by nullableint NULLS LAST
```

Размещение не зависит от направления: `First`/`Last` сохраняют свою группу даже при нисходящем ключе
(`order by nullableint desc NULLS FIRST`). `NullsPosition.Default` не генерирует клаузу и сохраняет
умолчание PostgreSQL, которое зависит от направления и противоположно SQLite/SQL Server/MySQL/MariaDB:
по возрастанию null идут **последними**, по убыванию — **первыми** (null считается наибольшим значением).
Поскольку модификатор нативный, ключ генерируется один раз, `DISTINCT`/`DISTINCT ON` не требуют особой
обработки, а параметризованный ключ привязывается один раз. См.
[Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md#упорядочивание-null-и-размещение).

## Большие объекты (потоковое чтение LOB)

Одну колонку `byte[]` или `string` можно читать как `Stream`/`TextReader`, не загружая значение целиком
в управляемую память .NET. Npgsql предоставляет `GetStream`/`GetTextReader` для `bytea` и `text`, поэтому
PostgreSQL — один из трёх провайдеров, поддерживающих потоковые терминалы для LOB (наряду с SQL Server
и SQLite):

```csharp
await using var stream = ctx.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();          // открывает DbDataReader с CommandBehavior.SequentialAccess

using var reader = ctx.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();
```

Поток владеет объектом `DbDataReader` и командой, созданной для этого вызова, пока вы его не освободите;
контекст при этом остаётся открытым. Проекция должна содержать ровно одну колонку `byte[]` или `string`,
иначе возникает `InvalidOperationException`. MySQL/MariaDB, ClickHouse и провайдер в памяти отклоняют
эти терминалы с `NotSupportedException`. См. [Потоковое чтение больших объектов](../guide/28-large-objects.md).

PostgreSQL также поддерживает многоколоночные терминалы `ToDataReader`/`ToDataReaderAsync`. Они возвращают
объект `DbDataReader` в режиме `SequentialAccess`, принадлежащий вызывающему коду. Вызывающий может читать
все колонки и строки (в том числе несколько LOB-колонок по порядку), не материализуя результат. SQLite
тоже поддерживает этот терминал, но использует буферизованный `DbDataReader` без локатора и
`SequentialAccess`, то есть не читает LOB частями. MySQL/MariaDB, ClickHouse и провайдер в памяти не
поддерживают последовательное чтение и отклоняют эти вызовы.

## Псевдонимы

Производные таблицы и табличные функции должны иметь псевдонимы в двойных кавычках:

```sql
select t1.value, t2.somestring as "String"
 from all_rows() as "t1"
 join complex_entity as "t2" on t1.id = t2.id
```

## Массовая вставка

Нативный путь — бинарный `COPY ... FROM STDIN (FORMAT BINARY)` через `NpgsqlBinaryImporter` на собственном
соединении контекста; `Auto` выбирает его для совместимого запроса, `Native` отклоняет по имени вместо
откатa, а `Portable` пишет `INSERT ... VALUES` (единственный путь для `Returning*`).

- Строки идут в один importer; конечный `MaxBatchSize` запускает по одному importer на ограниченный чанк,
  который завершается (`Complete`) при успехе и освобождается при ошибке или отмене.
- `KeepIdentity` сохраняет явную identity-колонку в списке колонок `COPY`; переносимая вставка добавляет
  `OVERRIDING SYSTEM VALUE`.
- `IgnoreDuplicates` есть только на портируемом пути (`ON CONFLICT DO NOTHING`). `TableLock`, `FireTriggers` и
  `CheckConstraints=false` отклоняются по имени; `KeepNulls=false` допускается только для формы,
  эквивалентной значениям по умолчанию (каждая записываемая колонка допускает NULL, а её SQL-значение
  по умолчанию равно NULL или не задано).
- `DatabaseName` адресует только текущую базу соединения: её именование — no-op, другая база отклоняется по
  имени; `ServerName` отклоняется (перенаправления нет).
- `Timeout` — один бюджет на весь вызов, питающий таймаут importer и связанный токен; истёкший бюджет даёт
  `TimeoutException`, а отмена вызывающего всегда побеждает.

См. [Массовая вставка](../guide/22-bulk-insert.md).

## Различия провайдеров

| Аспект | PostgreSQL |
|---|---|
| Маркер параметра | `@name` |
| Разбиение на страницы | `limit n` / `limit n offset m` / `offset m` |
| Внедряемая сортировка при разбиении на страницы | нет |
| Конкатенация | `||` |
| Унифицированный поиск ближайших соседей по векторам | общий API; exact использует функции расстояния pgvector (не обслуживается ANN-индексами), approximate — операторы расстояния, допускающие HNSW/IVFFlat |
| Подстановка при `NULL` | `coalesce` |
| Логический литерал | `true` / `false` |
| Квотирование идентификаторов | двойные кавычки (`as "t1"`) |
| Псевдоним производной таблицы / TVF | требуется |
| `*ALL` | поддерживается |
| Массивы | поддерживаются (`any(@array)`, `cardinality`, ...) |
| JSON/JSONB | поддерживается (`json_agg`, `->`, ...; нативные колонки `json`/`jsonb` через `[JsonColumn]`; параметры `JsonDocument`/`JsonElement`/`JsonNode` привязываются как `jsonb`) |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`, `ToDataReader`) | поддерживается (`SequentialAccess`; одна колонка `byte[]`/`string` или многоколоночный `DbDataReader`, принадлежащий вызывающему) |
| `greatest` / `least` / `date_trunc` | поддерживаются (`greatest`/`least` игнорируют NULL-аргументы) |
| Условная функция | `iif(cond, a, b)` → `case when cond then a else b end` |
| Оконные функции | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` поддерживаются |
| `date_add` / `end_of_month` / `DateTime.Add*` | интервальная арифметика (`x + (n * interval '1 day')`) |
| `string_agg` / `array_agg` / `filter` у агрегатов | поддерживаются (`filter` у агрегатов требует 9.4+; незаданная версия — ≥9.4) |
| Медиана / квантили | `SqlFunctions.Postgres.median(() => x)` → `percentile_cont(0.5) within group (order by x)` (агрегат, одна строка на группу; сортировка только с плавающей точкой); `percentile_cont`/`percentile_disc` — ordered-set; общий `percentile` бросает (`SupportsOrderedPercentiles`) |
| Версия сервера | настраивается явно через `Version` у контекста |
| Функции сведений о сеансе | `current_user`, `session_user`, `current_schema`, `current_database()`, `version()` |
| Табличные функции | `generate_series`, `unnest`, `regexp_matches`, `regexp_split_to_table`, `jsonb_array_elements(_text)`, `jsonb_each(_text)`, `jsonb_object_keys`, `jsonb_path_query`, `ts_stat`, `jsonb_to_record`/`jsonb_to_recordset` (схема из `TRow`) |
| Рекурсивный CTE | `with recursive` (без опции max-recursion) |
| `stdev` / `stdevp` | `stddev` / `stddev_pop` |
| `var` / `varp` | `variance` / `var_pop` |
| `DateTime.Now` / `UtcNow` | `now()` / `now() at time zone 'utc'` |
| Размещение null при `ORDER BY` (по умолчанию) | null сортируются как наибольшее значение: `DESC` ставит их первыми, `ASC` — последними |
| Явное размещение NULL (`NullsPosition`) | нативные `NULLS FIRST`/`NULLS LAST` ([`SupportsNullsOrdering`](xref:NextORM.Core.ISqlDialect.SupportsNullsOrdering)) |

## См. также

- [Обзор провайдеров](overview.md)
- [SQLite](sqlite.md)
- [SQL Server](sqlserver.md)
- [In-memory](in-memory.md)
- [Ограничения и неподдерживаемые возможности](../advanced/limitations.md)

---

Source: `tests/nextorm.postgres.tests/Dialect/PostgresDialectTests.cs:21,27,41,49`,
`tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs:117,130,139,151,160,172,199,211,223,248,788,976`,
`tests/nextorm.integration.tests/Postgres/PostgresSpecificTests.cs:15,24`,
`src/nextorm.postgres/PostgresDialect.cs`, `src/nextorm.postgres/PostgresDataContext.cs`,
`src/nextorm.postgres/DI/PostgresDataContextOptionsBuilderExtensions.cs`.

## Нативный экспорт JSON через COPY (PostgreSQL 19+)

Чтобы выгрузить результат запроса с `Where` и `Select`, используйте [расширение `CopyJson`](../guide/30-streaming-data.md#postgres-copy-json).

Метод `PostgresDataContext.CopyJson` передаёт таблицу через PostgreSQL `COPY TO STDOUT (FORMAT JSON)`. Передавайте имена схемы и таблицы отдельно, без кавычек. Партиционированная таблица экспортируется напрямую вместе с её секциями; клиентский запрос или объединение не нужны. При `forceArray: false` PostgreSQL выдаёт по одному JSON-объекту на строку, при `forceArray: true` — один JSON-массив.

```csharp
await context.CopyJson("public", "events", writer, forceArray: true, cancellationToken);
```

`TextWriter` принадлежит вызывающему коду: при необходимости сбросьте его буфер или освободите его. Пока выполняется COPY, не используйте тот же контекст параллельно. Подключённый сервер должен быть PostgreSQL 19 или новее. Этот метод отличается от клиентских `WriteJson` и `WriteCsv` и от `BulkInsert`, который импортирует через бинарный COPY. Метод не импортирует текст или CSV.

## Нативный импорт текста и CSV через COPY (PostgreSQL 19+)

Передайте `TextReader` с данными в формате PostgreSQL COPY в `PostgresDataContext.CopyText`. Укажите имена схемы и таблицы отдельно, без SQL-кавычек. `csv: false` выбирает текстовый формат PostgreSQL (табуляции и экранирование COPY), `csv: true` — CSV. PostgreSQL пропускает заданное число заголовков в начале; для входа без заголовков укажите `headerLines: 0`.

```csharp
await context.CopyText("public", "events", reader, csv: true, headerLines: 2,
    setNullOnConversionError: true, cancellationToken);
```

`setNullOnConversionError: true` включает `ON_ERROR SET_NULL`: поле с ошибкой преобразования типа становится SQL NULL, а сервер продолжает обработку строки. Параметр не исправляет неверный формат данных или нарушения ограничений. При `false` PostgreSQL останавливается при ошибке преобразования. Читатель принадлежит вызывающему коду. Пока выполняется COPY, не используйте тот же контекст параллельно.

В PostgreSQL 18 или новее используйте `CopyTextWithRejectLimit(schema, table, source, csv, rejectLimit)`, чтобы пропускать строки с ошибками преобразования типов при нативном импорте текста или CSV. Задайте положительный `rejectLimit`. PostgreSQL использует `ON_ERROR ignore` и `REJECT_LIMIT`: COPY завершается успешно при достижении лимита и ошибкой при отклонении ещё одной строки. Неверный формат данных и нарушения ограничений не становятся пропускаемыми ошибками преобразования. Этот метод не меняет работу `CopyText` для PostgreSQL 19.

Это нативный импорт текста/CSV с клиента через `COPY FROM STDIN`, а не `WriteJson`, `WriteCsv`, экспорт через COPY JSON или бинарный `BulkInsert`.

## Типы PostgreSQL 19 `oid8` и `regdatabase` в Npgsql 10.0.3

NextORM не предоставляет нативного сопоставления этих типов с CLR для Npgsql 10.0.3. Драйвер отклоняет чтение `oid8` без приведения как `ulong` или `string`, а `regdatabase` — как `uint` или `string`. Он также отклоняет соответствующие числовые и строковые параметры, если задать `DataTypeName` непосредственно как `oid8` или `regdatabase`. Сопоставление обычного `oid` не означает поддержку этих типов.

Отдельно от наблюдений при прямой работе с Npgsql были получены результаты NextORM на PostgreSQL 19.0
(`server_version_num` 190000), где Npgsql 10.0.3 был загружен в том же процессе:

| Тип | Чтение нативного поля через `ExecuteRaw` и `ProcedureResult.Read<T>()` | Входной параметр `ExecuteRaw` с дескриптором `ProcedureParameter` по умолчанию |
| --- | --- | --- |
| `oid8` | `Read<ulong>()` завершился с `InvalidCastException`: драйвер сообщил, что чтение поля как `System.Object` не поддерживается. | Значение `4294967297UL` отклонено без `NpgsqlDbType` или `DataTypeName`. Серверный тип параметра не наблюдался. |
| `regdatabase` | `Read<uint>()` завершился с `InvalidCastException`: драйвер сообщил, что чтение поля как `System.Object` не поддерживается. | Значение `5U` дошло до PostgreSQL как `xid` со значением `5`, а не как `regdatabase`. |

Запросы чтения явно возвращали поля двух нативных типов SQL. Запросы с параметрами определяли тип,
полученный PostgreSQL, без приведения входного значения к одному из целевых типов. Эти результаты
относятся только к указанным вызовам и дескрипторам, а не к другим способам маппинга или привязки параметров.

На границе SQL приведите результат к `text`, чтобы прочитать его как строку. Для передачи значения используйте обычный строковый параметр и приведение на сервере. Например, используйте `CAST(@value AS text)::oid8` с десятичной строкой `4294967297` или `CAST(@value AS text)::regdatabase` с именем базы `postgres`. Сервер по-прежнему проверяет входные значения; эти приведения не добавляют нативного сопоставления типов.

## Хранение рекомендаций для планировщика (PostgreSQL 19)

Расширение PostgreSQL [`pg_stash_advice`](https://www.postgresql.org/docs/19/pgstashadvice.html) хранит
рекомендации по идентификатору запроса. Перед использованием попросите администратора обеспечить
доступность модуля и его зависимости `pg_plan_advice`, создать расширение в базе, из которой
управляют хранилищами, и подтвердить, что вычисление идентификаторов запросов включено. Модуль должен
быть загружен в каждом сеансе, который применяет сохранённые рекомендации. Используйте роль с правом
управления хранилищем. NextORM не устанавливает модули и не управляет хранилищем.
Метод `Hint()` для `pg_hint_plan` работает отдельно.

Выберите хранилище (`pg_stash_advice.stash_name`) и выполните написанный вами SQL через `ExecuteRaw`
в одном сеансе PostgreSQL. Получите идентификатор запроса из `EXPLAIN (VERBOSE)` и проверьте, что
план сообщает о совпадении рекомендации без ошибки её применения. Выбор другого хранилища не
гарантирует перепланирования подготовленного запроса. В тесте на PostgreSQL 19.0 после выбора
хранилища сервер сохранил сканирование только по индексу. После освобождения и повторной подготовки
того же SQL сервер выбрал запрошенное последовательное сканирование и подтвердил применение
рекомендации. Это подтверждает путь raw SQL для данного случая, а не SQL, генерируемый NextORM,
или его кэш запросов.

## Извлечение полей идентификатора строки (PostgreSQL 19+)

В контексте PostgreSQL 19 или новее передавайте `PgTid` в `SqlFunctions.Postgres.tid_block` и `tid_offset`. Методы возвращают `long?` и `int?` соответственно; для идентификатора NULL результат также NULL. Номер блока отсчитывается от нуля, а номер указателя строки обычно отсчитывается от единицы; это не смещение в байтах. Методы извлекают поля, не проверяя существование строки. Физический идентификатор может измениться после обновления или перезаписи таблицы; не используйте его как стабильный ключ.

```csharp
var address = new PgTid(42, 7);
var query = context.From<SomeRow>().Select(_ => new
{
    Block = SqlFunctions.Postgres.tid_block(address),
    Offset = SqlFunctions.Postgres.tid_offset(address)
});
```

## Отказ при SQL NULL (PostgreSQL 19+)

В запросе через контекст, настроенный для PostgreSQL 19+, `SqlFunctions.Postgres.error_on_null(row.Amount)` возвращает типизированный операнд без изменений или выдаёт ошибку PostgreSQL `22004`, если операнд равен SQL NULL. Используйте операнд с известным типом PostgreSQL, например типизированный столбец: нетипизированный NULL не позволяет определить полиморфную сигнатуру. Функция проверяет сам операнд, но не отдельные поля составного значения.

## Путь запросов и мутаций через встроенный PostgreSQL (PgInline)

[`PgInlinePostgresExecutor`](xref:NextORM.Postgres.PgInlinePostgresExecutor) выполняет операторы
Nextorm для PostgreSQL через автономный движок PgInline: встроенный сервер PostgreSQL в вашем
процессе, доступный только через API PgInline. Текст оператора и значения параметров приходят из
того же нейтрального планировщика и диалекта PostgreSQL, что и на пути Npgsql, и формируются без
создания `DbCommand`/`DbParameter`; исполнение и материализация строк используют только PgInline и
обычный маппинг Nextorm, поэтому Npgsql-подключение и объекты ADO.NET не участвуют, а
`nextorm.core` не получает зависимости от PgInline.

```csharp
using var executor = new PgInlinePostgresExecutor(dataDirectory);
using var ctx = new PostgresSqlDataContext(new DataContextBuilder().UsePostgresSql());

var rows = executor.ToList<Item>(ctx, ctx.From<Item>().Where(x => x.Id == 42));
var rowsAsync = await executor.ToListAsync<Item>(
    ctx, ctx.From<Item>().Where(x => x.Id == 42), cancellationToken);
```

Буферизованные запросы и переиспользование подготовки. `ToList(context, query)` и
`ToListAsync(context, query[, cancellationToken])` планируют нейтрально, подготавливают
переведённый оператор на движке и переиспользуют подготовленный оператор в последующих совместимых
вызовах (тот же текст SQL и OID типов параметров), связывая текущие значения параметров каждого
вызова. Кэш принадлежит исполнителю; перегрузки с `storeInCache: false` используют временный
подготовленный оператор для одного вызова и не меняют ни кэш исполнителя, ни общий флаг `Cache`
запроса, поэтому последующий вызов с кэшем снова его переиспользует. Параметры с неуказанным
(`null`) типом обходят подготовку, а не угадываются. Нетранзакционные точки входа отклоняют вызов,
пока активна нативная транзакция; варианты маппинга, политики доступа к сущностям и открытая
ADO.NET-транзакция контекста отклоняются до выполнения. Отложенные временные источники следуют обычному потоку ленивых временных таблиц Nextorm
(`AsTempTable()` / `AsTempView()` + `From(source)`): исполнитель формирует тот же пакет
drop/create/read и атомарно выполняет его через PgInline на своей сессии, поэтому источник заново
материализуется при каждом чтении, а очищающий drop временного представления удаляет его после
чтения. Однонаправленный `Stream`/`StreamAsync` не может выполнить такой пакет и отклоняет запрос
с временным источником до I/O; сначала материализуйте его через `ToList`/`ToListAsync`. Читающий
запрос с изменяющим данные CTE (`With(name, returning
insert/update/delete).From(name)`) формируется нейтральным планировщиком и выполняется напрямую без
кэширования планов. Нейтральный планировщик по-прежнему отклоняет пользовательские raw
SQL-переопределения, отложенные bulk-CTE и режим JSON-документа.

DML и RETURNING. `ExecuteInsertReturning`, `ExecuteUpdateReturning` и `ExecuteDeleteReturning` (а
также их синхронные и асинхронные транзакционные перегрузки) выполняют параметризованные builders
мутаций через тот же нейтральный рендерер мутаций и материализуют строки `RETURNING` скомпилированным
маппером. Поддерживаются одно- и многострочный `INSERT … VALUES`, `INSERT … SELECT`, однотабличный
`UPDATE` с явным предикатом или формой по ключу и присваиваниями констант, ссылок на столбцы или
выражений, а также однотабличный `DELETE` с явным предикатом или явным полным удалением `All()`;
преобразователи значений применяются к записываемым столбцам и проекциям `RETURNING`. Обработка
конфликтов INSERT доступна на том же пути: `OnConflictDoNothing()` с `RETURNING` пропускает
конфликтующие строки и возвращает только вставленные, а `OnConflictDoSelect(...)` принимается лишь
когда настроенный диалект нацелен на PostgreSQL 19 или новее, и отклоняется до записи на диалекте
PostgreSQL 17. `ExecuteMergeReturning` выполняет key-upsert Nextorm `MergeBuilder`
(`WhenMatchedUpdate()`/`WhenNotMatchedInsert()`) или полную ветвевую форму `MERGE` и материализует
возвращённые строки; активные query-фильтры на цели merge отклоняются до записи. Многотабличные
`UPDATE … FROM … RETURNING` и `DELETE … USING … RETURNING` выполняются через
`ExecuteUpdateJoinReturning` / `ExecuteDeleteJoinReturning` (и их транзакционные и асинхронные
перегрузки), а чтение изменяющего данные CTE (`With(name, update/delete returning).From(name)`)
выполняется через `ToList`/`ToListAsync`/`Stream`/`StreamAsync`. До изменения данных по-прежнему
громко отклоняются: `ReturningIdentity()` без селектора (используйте `ReturningIdentity(selector)`,
`ReturningKey()` или `Returning(...)`), `OUTPUT … INTO`, bulk-returning и формы с переопределением
identity, динамические столбцы, ссылки на столбцы в значениях INSERT, `UPDATE` без предиката/ключа,
builders мутаций по временным целям/источникам, ограниченные `Limit()`/упорядоченные/только по ключу
удаления, нестандартные варианты маппинга, политики доступа к сущностям и открытая
ADO.NET-транзакция контекста.

Raw-команды и процедуры. `ExecuteRaw(sql, parameters)` и `ExecuteRawAsync` выполняют один
параметризованный оператор SQL и возвращают буферизованный
[`PgInlineRawResult`](xref:NextORM.Postgres.PgInlineRawResult) (`Columns`, `RowCount`, `AffectedRows`,
`CommandTag`, `IsNull`, `Get<T>`, `GetNullable<T>`, `GetText`, `Scalar<T>`). `ExecuteProcedure(name,
parameters)` и `ExecuteProcedureAsync` выполняют `CALL name(...)`. Именованные плейсхолдеры `@name`
связываются со значениями `ProcedureParameter`; поддерживаются только входные параметры —
направления `Output`, `InputOutput`, `ReturnValue` и табличные параметры (`TypeName`) отклоняются до
любого I/O. У этих методов есть перегрузки с активной синхронной или асинхронной нативной
транзакцией. Один raw-вызов выполняет один оператор; для нескольких операторов используйте
`ExecuteBatch`.

Пакеты. `ExecuteBatch(statements, mode)` и `ExecuteBatchAsync` выполняют упорядоченный список
[`PgInlineBatchStatement`](xref:NextORM.Postgres.PgInlineBatchStatement) в режиме
`PgInlineBatchMode.Atomic` (одна транзакция: сбой откатывает предыдущие операторы) или
`PgInlineBatchMode.Sequential` (сбой останавливает пакет и сохраняет предыдущие операторы) и
возвращают [`PgInlineBatchResult`](xref:NextORM.Postgres.PgInlineBatchResult) с результатом на
каждый оператор. Сбойный пакет выбрасывает [`PgInlineBatchException`](xref:NextORM.Postgres.PgInlineBatchException)
с `FailedIndex`, `CompletedResults`, `Rollback` и `CleanupError`. Доступны транзакционные перегрузки.
`Batch()` / `Batch(mode)` запускают fluent
[`PgInlineBatchBuilder`](xref:NextORM.Postgres.PgInlineBatchBuilder) над builders Nextorm: он
принимает побочные шаги `Insert(...)`, `Update(...)`, `Delete(...)` и `Raw(...)`, за которыми следует
один результатный терминал `Query(context, query)` (например
`executor.Batch().Insert(insert).Update(update).Query(ctx, query).ToList()`), выполняет их по
порядку в выбранном режиме и материализует строки запроса скомпилированным маппером;
`Execute()`/`ExecuteAsync()` возвращают результаты по каждому оператору для пакета только из мутаций.
Все шаги должны использовать один контекст данных, а запрос с отложенным временным источником внутри
fluent-пакета отклоняется (читайте его через `ToList`/`ToListAsync`).

COPY, потоковое чтение и LOB. `CopyFrom(sql, source[, progress])` и `CopyTo(sql, destination[, progress])`
вместе с асинхронными формами выполняют явные операторы `COPY … FROM STDIN` / `COPY … TO STDOUT`
через потоки, принадлежащие вызывающему коду, возвращают `PgInlineCopyResult` (`Rows`,
`BytesTransferred`, `ColumnCount`, `Format`, `CommandTag`) и необязательный прогресс
`IProgress<long>`; ранний сбой потока оставляет сессию пригодной. Перегрузки с активной нативной
транзакцией (`CopyFrom(sql, source, transaction)` / `CopyTo(sql, destination, transaction)`, включая
формы с прогрессом и асинхронные) выполняют передачу на сессии этой транзакции, поэтому откат
отменяет импортированные строки, а фиксация их сохраняет. `Stream(context, query)` и `StreamAsync`
(с синхронными и асинхронными транзакционными перегрузками) возвращают
[`PgInlinePostgresReader<TResult>`](xref:NextORM.Postgres.PgInlinePostgresReader`1) — однонаправленный
построчный reader (`Read`, `ReadAsync`, `Current`, `Columns`, `FieldCount`, `CommandTag`,
`AffectedRows`), использующий тот же маппер; освободите reader до следующей команды на исполнителе
или транзакции. Буферизованные значения `bytea` и текста, включая `null`, материализуются как
`byte[]` и `string`. На однонаправленном reader-е потоковая LOB-проекция
(`TableAlias.GetStream`/`GetTextReader` или `TableColumn.AsStream`/`AsTextReader`, не более одной и
последней в проекции) материализуется как построчный `Stream`/`TextReader` поверх значения текущей
строки, действительный до следующего `Read`/`ReadAsync`; буферизованный путь `ToList` по-прежнему
отклоняет такие проекции. В PgInline 0.1.10 нет серверного почастичного LOB-потока, поэтому
построчное значение материализуется из значения текущей строки, а не читается инкрементально с
сервера.

Типы, преобразователи и pgvector. Материализация охватывает `Int16`/`Int32`/`Int64`, `float`/`double`,
`decimal`, `bool`, `string`, `Guid`, `DateOnly`, `TimeOnly`, `DateTime`/`DateTimeOffset`
(timestamp/timestamptz), `byte[]`, `JsonElement` (json/jsonb), перечисления,
`IPropertyValueConverter`/`JsonColumnConverter` и nullable-значения, включая SQL `NULL`. Типы pgvector
`PgVector`, `PgHalfVector`, `PgSparseVector`, `PgBit` и независимый от провайдера `Vector`
связываются с OID типа расширения и материализуются из текстового представления, когда расширение
установлено (`create extension vector`); установка расширения остаётся задачей хоста.
 Значения `integer[]` в PostgreSQL связываются из параметров `int[]` и материализуются обратно в `int[]`,
включая пустые массивы и SQL `NULL`; остальные типы элементов массивов отклоняются до ввода-вывода.
Чтение `integer[]` с элементом SQL `NULL` внутри массива в `int[]` вызывает `FormatException`.

Транзакции и точки сохранения. `BeginNativeTransaction()` и `BeginNativeTransaction(isolationLevel)`
(а также перегрузки `BeginNativeTransactionAsync` с `CancellationToken`) начинают единственную
локальную транзакцию, принадлежащую потребителю, на движке исполнителя.
Для PgInline `0.1.10` был установлен предел «одна сессия на движок». В проверенной интеграции Nextorm с
PgInline `0.1.11` в одной сессии подтверждены savepoints, commit, rollback, `DisposeAsync` и отмена
запроса с заранее отменённым токеном. Поддержка двух независимых сессий и межсессионная видимость для
этой версии не установлены. Поддерживаются уровни
`ReadUncommitted`, `ReadCommitted` (по умолчанию), `RepeatableRead` и `Serializable`; остальные
значения `IsolationLevel` отклоняются до I/O, а `PgInlinePostgresTransaction.IsolationLevel`
сообщает запрошенный уровень. `Commit`, `Rollback`, их формы `Async(CancellationToken)`, `Dispose` и
`DisposeAsync` определяют исход: освобождение активной транзакции откатывает её (асинхронно для
`DisposeAsync`), тогда как освобождение после явной фиксации или отката сохраняет этот исход.
Синхронные и асинхронные операции никогда не смешиваются; пока транзакция активна, не участвующие в
ней точки входа исполнителя и повторный старт отклоняются до I/O. Поддерживается несколько именованных
точек сохранения с порядком PostgreSQL: `CreateSavepoint(name)` / `CreateSavepointAsync` создаёт
уникальное активное имя; `RollbackToSavepoint(name)` / `RollbackToSavepointAsync` отменяет работу
после неё и уничтожает точки, созданные позже, оставляя именованную доступной для повторного отката к
ней или освобождения; `ReleaseSavepoint(name)` / `ReleaseSavepointAsync` удаляет именованную и более
поздние точки без отмены или фиксации чего-либо. Неизвестные, повторяющиеся, освобождённые или
уничтоженные имена отклоняются до I/O. Заранее отменённый асинхронный токен отклоняет вызов до I/O,
не завершая транзакцию.

Независимые от ADO.NET эквиваленты существующих точек входа PostgreSQL (задача #461):

| Существующая точка входа PostgreSQL | Нативный эквивалент PgInline |
|---|---|
| LINQ-терминалы `PostgresDataContext` | `PgInlinePostgresExecutor.ToList` / `ToListAsync` / `Stream` / `StreamAsync` |
| `ExecuteRaw` / `ExecuteRawAsync` (`ProcedureResult`, владеющий `DbDataReader`) | `ExecuteRaw` / `ExecuteRawAsync`, возвращающие буферизованный `PgInlineRawResult` с типизированными доступами |
| `ExecuteProcedure` / `ExecuteProcedureAsync` | `ExecuteProcedure` / `ExecuteProcedureAsync` (`CALL`; только входные параметры) |
| Builders INSERT/UPDATE/DELETE с RETURNING | `ExecuteInsertReturning`, `ExecuteUpdateReturning`, `ExecuteDeleteReturning`, `ExecuteUpdateJoinReturning`, `ExecuteDeleteJoinReturning`, `ExecuteMergeReturning` и асинхронные транзакционные перегрузки |
| ADO.NET API транзакций и точек сохранения (`ITransactionManager`) | `BeginNativeTransaction(...)`, `PgInlinePostgresTransaction` (commit/rollback/savepoints/isolation/cancellation/async dispose) |
| `Batch(...)` / пакетные команды провайдера | `ExecuteBatch` / `ExecuteBatchAsync` с `PgInlineBatchStatement`, или fluent-билдер `Batch()` / `Batch(mode)` над builders Nextorm и одним запросом |
| `PostgresCopyExtensions` / потоки `COPY` | `CopyFrom` / `CopyTo` (+ async, + перегрузки с нативной транзакцией) с явным SQL `COPY` |
| `LobStream` / `ToStream` / потоковые reader-ы | reader строк `Stream` / `StreamAsync` (с потоковыми LOB-проекциями через `GetStream`/`GetTextReader`) плюс буферизованные `byte[]`/`string`; почастичного серверного LOB-потока в PgInline 0.1.10 нет |

Владение и оставшиеся пределы. Исполнитель открывает движок в конструкторе и владеет им;
освобождение исполнителя освобождает движок. PgInline 0.1.10 закрыла
[pginline#80](https://github.com/AlexeyShirshov/pginline/issues/80) upstream (2026-12-15): после
чистого освобождения следующий жизненный цикл движка может последовательно начаться в том же
процессе с другим каталогом данных, тогда как повторное открытие того же каталога в процессе и
параллельные движки вне этой гарантии, поэтому создавайте один исполнитель на процесс, пока
потребительские проверки не покроют каждый RID. `PostgresSqlDataContext` предоставляет диалект и
планирование и никогда не подключается. Нативный исполнитель не направляет через себя отложенные
bulk-CTE, режим JSON-документа, политики доступа к сущностям, варианты маппинга, внешнее
ADO.NET-присоединение к транзакции, `OUTPUT … INTO`, builders мутаций по временным целям/источникам,
ограниченные удаления, bulk-returning и INSERT с переопределением identity, динамические столбцы,
потоковое чтение пакета с отложенным временным источником или серверные почастичные LOB-потоки; эти
формы громко отклоняются до I/O вместо тихого обходного пути. `ON CONFLICT DO SELECT` существует
только в диалекте PostgreSQL 19+ и отклоняется на диалекте PostgreSQL 17. Версию движка PostgreSQL и доступные
расширения сообщает встроенный движок; они не выводятся из версии NuGet-пакета.

## Формирование SQL PostgreSQL без драйвера (`nextorm.postgres.sql`)

Диалект PostgreSQL (`PostgresDialect`, типы значений pgvector `PgVector`/`PgHalfVector`/`PgSparseVector`/`PgBit` и имена типов диапазонов) также поставляется в пакете `nextorm.postgres.sql` — без Npgsql, поверх одного `nextorm.core`. Пакет `nextorm.postgres` зависит от него, поэтому существующие потребители сохраняют те же типы и поведение без изменений; разделение пакетов лишь убирает драйвер из графа зависимостей тех, кому нужен только SQL. Его контекст `PostgresSqlDataContext` предназначен только для планирования: он формирует параметризованные операторы PostgreSQL и никогда не подключается.

```csharp
using var ctx = new PostgresSqlDataContext(new DataContextBuilder().UsePostgresSql());

var prepared = ctx.PrepareSqlQuery(
    ctx.From<Item>().Where(x => x.Id == 42 && x.Name == "alpha"),
    CancellationToken.None);

// prepared.Sql        -> параметризованный текст SELECT PostgreSQL (плейсхолдеры @name)
// prepared.Parameters -> дескрипторы параметров (имя + значение CLR) в порядке плейсхолдеров
```

`PrepareSqlQuery` (доступен на каждом контексте базы данных, API ядра) формирует оператор через диалект контекста, не создавая ни одного объекта ADO.NET-команды или параметра и ничего не сохраняя в общий кэш планов; формы, которые нейтральный планировщик не может представить, — собственный raw SQL вызывающего, временные источники, CTE с модификацией данных или отложенной пакетной вставкой, режим документа JSON, — громко отклоняются с `NotSupportedException` вместо приближённого воспроизведения. Контекст только для планирования так же громко и до любого ввода-вывода отказывается подключаться или создавать параметр ADO.NET: исполнение на сервере остаётся за `PostgresDataContext` из пакета `nextorm.postgres`. Передавайте версию сервера (`UsePostgresSql(builder, version)` или конструктор контекста), чтобы SQL-формы, ограниченные версией, формировались только для движков, которые их поддерживают. Флаги возможностей диалекта, завязанные на драйвер (батчи Npgsql, потоковые LOB-доступы, отображение хранимых процедур), описывают подключённого провайдера и не являются обещаниями режимов исполнения этого SQL-пакета.

## Встроенный PostgreSQL через PgInline

Для встроенного движка PostgreSQL без Npgsql установите `nextorm.pginline`
вместо `nextorm.postgres`:

```sh
dotnet add package nextorm.pginline
```

Постройте запрос через `PostgresSqlDataContext` и передайте контекст и запрос в
`PgInlinePostgresExecutor.ToList` или `ToListAsync`. Оба типа находятся в
`NextORM.Postgres`. Контекст только формирует SQL; исполнитель выполняет его и
владеет движком для указанного каталога данных. Перед запросом по маппингу
создайте схему БД. По умолчанию результаты буферизуются; `Stream`/`StreamAsync`
предоставляют однонаправленный построчный reader.

Для нативной транзакции вызовите `BeginNativeTransaction(...)` или
`BeginNativeTransactionAsync(...)` у того же исполнителя, передайте транзакцию в
соответствующую перегрузку запроса, raw-команды или `RETURNING` и явно
зафиксируйте или откатите её (в том числе асинхронно). В транзакции поддерживаются
простые запросы к одной таблице; несколько точек сохранения, уровни изоляции,
отмена и асинхронное освобождение описаны выше.

Существующие потребители `nextorm.postgres` могут сохранить пакет и импорты.
Два типа PgInline перенаправляются в `nextorm.pginline.dll` и больше не
определены в `nextorm.postgres.dll`. Для подключения к внешнему серверу
PostgreSQL по-прежнему используйте `nextorm.postgres` с Npgsql.
