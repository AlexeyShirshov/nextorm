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

## Путь запросов, вставок, обновлений и удалений к встроенному PostgreSQL (PgInline, первые срезы)

[`PgInlinePostgresExecutor`](xref:NextORM.Postgres.PgInlinePostgresExecutor) выполняет параметризованный запрос Nextorm через автономный движок PgInline: встроенный сервер PostgreSQL в вашем процессе, доступный только через API PgInline. Оператор и значения параметров берутся из того же планировщика PostgreSQL, что и на пути Npgsql, но соединение Npgsql и объекты ADO.NET не участвуют ни в исполнении, ни в материализации, а `nextorm.core` не имеет зависимости от PgInline. Это первый срез, а не заявление о паритете: только буферизованные запросы `ToList`, простые одно-строчные `INSERT … RETURNING`, простые однотабличные `UPDATE … WHERE … RETURNING` с параметризованным значением и явным предикатом и простые однотабличные `DELETE … WHERE … RETURNING` с явным предикатом.

```csharp
using var executor = new PgInlinePostgresExecutor(dataDirectory);
using var ctx = new PostgresSqlDataContext(new DataContextBuilder().UsePostgresSql());

var rows = executor.ToList<Item>(ctx, ctx.From<Item>().Where(x => x.Id == 42));
```

Простая параметризованная вставка одной строки, собранная обычным конструктором вставки, выполняется на том же движке и возвращает типизированное значение самой мутации, материализованное из её части `RETURNING`:

```csharp
var names = executor.ExecuteInsertReturning(
    ctx.CreateInsertBuilder<Item>()
        .Values(new Item { Id = 44, Name = "gamma", Price = 3.5m, Active = true })
        .Returning(x => x.Name));
```

Простое параметризованное однотабличное обновление с явным предикатом выполняется на том же движке, меняет только строки, соответствующие предикату, и возвращает типизированное значение той же мутации, материализованное из её части `RETURNING`:

```csharp
var updatedNames = executor.ExecuteUpdateReturning(
    ctx.CreateUpdateBuilder<Item>()
        .Set(x => x.Name, newName)
        .Where(x => x.Id == targetId)
        .Returning(x => x.Name));
```

Простое параметризованное однотабличное удаление с явным предикатом выполняется на том же движке, удаляет только строки, соответствующие предикату, и возвращает типизированное значение той же мутации, материализованное из её части `RETURNING`; если совпадений нет, ничего не удаляется и строка не возвращается:

```csharp
var deletedNames = executor.ExecuteDeleteReturning(
    ctx.CreateDeleteBuilder<Item>()
        .Where(x => x.Id == targetId)
        .Returning(x => x.Name));
```

Та же вставка может выполняться внутри транзакции, принадлежащей потребителю, на той же сессии. Вы начинаете её явно, выполняете вставку через транзакционный вариант метода, материализуете типизированное значение `RETURNING` из той же мутации и выбираете исход: `Commit()` сохраняет вставку, `Rollback()` (или освобождение дескриптора без завершения) её отменяет. Та же транзакция также выполняет параметризованный вариант запроса (`ToList(context, query, transaction)`): он выполняется на сессии транзакции и видит ещё не закоммиченную вставку до всякого коммита, возвращая буферизованный типизированный результат обычной материализацией; чтение не завершает транзакцию, поэтому последующий откат по-прежнему отменяет вставку. Транзакционный вход запроса выполняет только простой однотабличный `SELECT`: формы `JOIN`/нескольких источников (включая самоприсоединение), `WITH`/CTE (включая только читающие CTE), `UNION` и производные источники таблиц отклоняются до dispatch с сохранением транзакции без изменений. Та же транзакция также выполняет простое параметризованное однотабличное обновление выше через его транзакционный вариант (`ExecuteUpdateReturning(update, transaction)`): оно меняет только строки, соответствующие явному предикату, возвращает типизированное значение из части `RETURNING` той же мутации и не завершает транзакцию — `Commit()` сохраняет новое значение, а `Rollback()` (или освобождение дескриптора) восстанавливает прежнее. Та же транзакция также выполняет простое параметризованное однотабличное удаление выше через его транзакционный вариант (`ExecuteDeleteReturning(delete, transaction)`): оно удаляет только строки, соответствующие явному предикату, возвращает типизированное значение из части `RETURNING` той же мутации (пусто, если совпадений нет) и не завершает транзакцию — `Commit()` сохраняет удаление, а `Rollback()` (или освобождение дескриптора) восстанавливает удалённую строку. Та же транзакция также поддерживает одну именованную точку сохранения: `CreateSavepoint(name)` фиксирует точку после уже выполненной работы, а `RollbackToSavepoint(name)` с тем же точным именем отменяет только работу после неё — изменение до точки сохраняется, изменение после точки откатывается, и транзакция остаётся активной, поэтому штатный `Commit()` сохраняет только изменение до точки, а `Rollback()` (или освобождение дескриптора) по-прежнему отменяет всю транзакцию. До всякого отката к точке `ReleaseSavepoint(name)` с тем же точным именем вместо этого освобождает точку: она убирается, поэтому к ней больше нельзя ни откатиться, ни освободить её повторно, но работа до и после неё остаётся в по-прежнему активной транзакции — освобождение ни фиксирует её, ни завершает, дальнейшая работа внутри транзакции после освобождения возможна, штатный `Commit()` затем сохраняет всю эту работу, а `Rollback()` (или освобождение дескриптора) по-прежнему отменяет всю транзакцию. Одно создание точки и один откат к ней на транзакцию: второе создание точки (включая после освобождения — освобождение не позволяет создать ещё одну точку в той же транзакции), неизвестное имя, повторный откат к точке, повторное освобождение точки, откат к освобождённой точке, освобождение точки после отката к ней и вызовы точек на уже завершённой транзакции отклоняются до всякого обращения к базе этого вызова, без изменения данных и транзакции. Имя точки — от 1 до 63 единиц UTF-16 (длина строки .NET): начинается с буквы или подчёркивания, далее буквы, цифры, подчёркивания или знаки доллара. Буквы и цифры должны принадлежать базовой многоязычной плоскости (BMP): символ вне BMP занимает пару суррогатных единиц UTF-16 и не проходит эту проверку. После любого штатного завершения сессия принимает дальнейшую поддерживаемую работу. Транзакция локальная и синхронная, с изоляцией по умолчанию, в рамках единственного жизненного цикла движка исполнителя; активной может быть только одна транзакция — начало второй при активной первой отклоняется. Пока транзакция активна, любой другой вызов исполнителя (нетранзакционные варианты запроса и вставки/обновления/удаления) громко отклоняется до всякого обращения к базе вместо неявного присоединения, автокоммита или завершения транзакции, и отклонённый вызов не меняет её исход. Открытая ADO.NET-транзакция контекста построителя, транзакция другого исполнителя, уже завершённая транзакция, неподдерживаемые формы вставки/обновления/удаления и политики доступа к сущностям также отклоняются до изменения данных; существующий путь ADO.NET-транзакций (`ITransactionManager`) не меняется и сюда не подключается (enlistment).

```csharp
using (var transaction = executor.BeginNativeTransaction())
{
    var names = executor.ExecuteInsertReturning(insert, transaction);
    var seen = executor.ToList<Item>(ctx, ctx.From<Item>().Where(x => x.Id == insertedId), transaction);
    transaction.Commit(); // или transaction.Rollback()
}
```

Та же вставка, тот же параметризованный запрос, тот же параметризованный однотабличный `UPDATE … WHERE … RETURNING` и тот же параметризованный однотабличный `DELETE … WHERE … RETURNING` могут также выполняться внутри транзакции, принадлежащей потребителю и начатой асинхронно на уже открытом движке: `await executor.BeginNativeTransactionAsync()`, затем `await executor.ExecuteInsertReturningAsync(insert, transaction)`, затем `await transaction.CommitAsync()` для сохранения или `await transaction.RollbackAsync()` для отмены (освобождение дескриптора без явного завершения по-прежнему откатывает её синхронно; асинхронное освобождение дескриптора не предлагается). Типизированное значение `RETURNING` материализуется из той же мутации до выбора исхода, а после любого штатного завершения сессия принимает дальнейшую поддерживаемую работу. Асинхронный вариант запроса (`ToListAsync(context, query, transaction)`) выполняется на сессии транзакции и видит ещё не закоммиченную асинхронную вставку до всякого коммита, возвращая буферизованный типизированный результат обычной материализацией; чтение не завершает транзакцию, поэтому последующий асинхронный откат по-прежнему отменяет вставку. Асинхронный транзакционный вход запроса выполняет только простой однотабличный `SELECT` с теми же отклонениями до dispatch, что и синхронный транзакционный запрос (формы `JOIN`/нескольких источников, `WITH`/CTE, `UNION` и производные источники таблиц, открытая ADO.NET-транзакция контекста, транзакция другого исполнителя или уже завершённая транзакция, политики доступа к сущностям), оставляя активную транзакцию без изменений. Асинхронный вариант обновления (`ExecuteUpdateReturningAsync(update, transaction)`) выполняется на сессии транзакции, меняет только строки, соответствующие его явному параметризованному предикату, и возвращает буферизованное типизированное значение из `RETURNING` той же мутации; обновление не завершает транзакцию, поэтому асинхронный коммит сохраняет новое значение, а асинхронный откат восстанавливает прежнее. Для асинхронного входа обновления применяются те же отклонения до записи, что и для синхронного транзакционного обновления (отсутствие явного предиката, неподдерживаемые формы обновления/проекции/отображения, открытая ADO.NET-транзакция контекста построителя, транзакция другого исполнителя или уже завершённая транзакция, синхронно начатая транзакция, политики доступа к сущностям), оставляя активную транзакцию и её данные без изменений. Асинхронный вариант удаления (`ExecuteDeleteReturningAsync(delete, transaction)`) выполняется на сессии транзакции, удаляет только строки, соответствующие его явному параметризованному предикату, и возвращает буферизованное типизированное значение из `RETURNING` той же мутации (пусто, если ничего не совпало); удаление не завершает транзакцию, поэтому асинхронный коммит сохраняет удаление, а асинхронный откат (или освобождение дескриптора) восстанавливает удалённую строку. Для асинхронного входа удаления применяются те же отклонения до записи, что и для синхронного транзакционного удаления (отсутствие явного предиката, `All()`, `Limit()`/упорядочивание, key-only и прочие неподдерживаемые формы удаления/проекции/отображения, открытая ADO.NET-транзакция контекста построителя, транзакция другого исполнителя или уже завершённая транзакция, синхронно начатая транзакция, политики доступа к сущностям), оставляя активную транзакцию и её данные без изменений. Открытие самого движка остаётся синхронным — транзакция начинается на уже созданном исполнителе. Синхронные и асинхронные вызовы никогда не смешиваются внутри одной транзакции: пока активна асинхронно начатая транзакция, синхронные варианты вставки/запроса/обновления/удаления, синхронные `Commit()`/`Rollback()` и синхронные методы точек сохранения отклоняются до всякого обращения к базе без присоединения, автокоммита или завершения транзакции, и наоборот — асинхронные варианты вставки/запроса/обновления/удаления и `CommitAsync()`/`RollbackAsync()` отклоняют синхронно начатую транзакцию. Для асинхронного входа вставки применяются те же отклонения до записи, что и для синхронной транзакционной вставки (неподдерживаемые формы вставки, открытая ADO.NET-транзакция контекста построителя, транзакция другого исполнителя или уже завершённая транзакция, политики доступа к сущностям), и они оставляют активную транзакцию без изменений. В асинхронно начатой транзакции `await transaction.CreateSavepointAsync(name)` создаёт одну именованную точку сохранения, а `await transaction.RollbackToSavepointAsync(name)` один раз откатывает к ней. Действуют те же правила имени и точное сравнение с учётом регистра, что и для синхронных методов. Работа до точки остаётся в активной транзакции, работа после точки отменяется. `CommitAsync()` сохраняет работу до точки, а `RollbackAsync()` по-прежнему отменяет и её. Недопустимое или несовпадающее имя, откат до создания точки, второе создание, повторный откат к точке и вызовы на завершённой транзакции отклоняются до обращения к базе, без изменения данных и состояния транзакции. Асинхронные методы точек сохранения отклоняют синхронно начатую транзакцию. `await transaction.ReleaseSavepointAsync(name)` освобождает точку до отката к ней. Работа до и после точки остаётся в активной транзакции до коммита или отката. Действуют те же ограничения освобождения, что и в синхронной транзакции. Отмена операции не поддерживается; транзакция локальная, с изоляцией по умолчанию, в рамках единственного жизненного цикла движка исполнителя, и активной одновременно может быть только одна транзакция — любого режима.

```csharp
using (var transaction = await executor.BeginNativeTransactionAsync())
{
    var names = await executor.ExecuteInsertReturningAsync(insert, transaction);
    var seen = await executor.ToListAsync<Item>(ctx, ctx.From<Item>().Where(x => x.Id == insertedId), transaction);
    var updated = await executor.ExecuteUpdateReturningAsync(update, transaction);
    var deleted = await executor.ExecuteDeleteReturningAsync(delete, transaction);
    await transaction.CommitAsync(); // или await transaction.RollbackAsync()
}
```

Владение: исполнитель открывает движок для своего каталога данных и владеет им; освобождение исполнителя освобождает движок. `PostgresSqlDataContext` предоставляет диалект и планирование; строка подключения ему не нужна. PgInline 0.1.10 закрыла [pginline#80](https://github.com/AlexeyShirshov/pginline/issues/80) в upstream (2026-12-15): после штатного освобождения следующий жизненный цикл движка может последовательно стартовать в том же процессе с другим каталогом данных, а повторное открытие того же каталога данных в процессе и параллельные движки остаются вне этой гарантии. Последовательные жизненные циклы через этот исполнитель для потребителей Nextorm пока не проверены (включая все RID), поэтому создавайте один исполнитель на процесс, пока такие проверки не появятся.

Вне объёма этого среза (громко отклоняется с `NotSupportedException` до изменения данных вместо тихого изменения смысла): прочий DML (`DELETE` без явного предиката, с `All()`, с `Limit()`/упорядочиванием, key-only или с соединением/CTE, upsert/merge, `UPDATE` с соединением или без явного ограничивающего предиката), многострочные и пакетные вставки, `INSERT … SELECT`, `OUTPUT … INTO` и терминалы идентификации (`ReturningIdentity`/`ReturningKey`), предложения конфликтов уникальности, динамические колонки и присваивания-ссылки на колонки или вычисляемые выражения в обновлении; несколько точек, повторный откат к точке, транзакции с нестандартной изоляцией, вложенные и параллельные транзакции, внешнее enlistment и транзакционные формы сверх принадлежащих потребителю транзакций вставки/запроса/обновления/удаления и асинхронных вставки/запроса/обновления/удаления с поддержкой одной точки сохранения, описанной выше, потоковое чтение и LOB-колонки, batches и временные источники, `COPY`, процедуры, варианты маршрутизации и политики доступа к сущностям. Материализация колонок (включая возвращаемую или записываемую колонку) пока не применяет конвертеры значений. Материализация колонок покрывает типы целочисленные, с плавающей точкой, decimal, логические, строковые, `Guid`, даты и времени, `byte[]` и `JsonElement`; подготовленный план строится на каждый вызов и не сохраняется в общий кэш планов.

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
`PgInlinePostgresExecutor.ToList`. Оба типа находятся в `NextORM.Postgres`.
Контекст только формирует SQL; исполнитель выполняет его и владеет движком
для указанного каталога данных. Перед запросом по маппингу создайте схему БД.

Для нативной транзакции вызовите `BeginNativeTransaction()` или
`BeginNativeTransactionAsync()` у того же исполнителя, передайте транзакцию в
соответствующую перегрузку запроса или `RETURNING` и явно зафиксируйте или
откатите её. В транзакции поддерживаются простые запросы к одной таблице.
Результаты буферизуются.

Существующие потребители `nextorm.postgres` могут сохранить пакет и импорты.
Два типа PgInline перенаправляются в `nextorm.pginline.dll` и больше не
определены в `nextorm.postgres.dll`. Для подключения к внешнему серверу
PostgreSQL по-прежнему используйте `nextorm.postgres` с Npgsql.
