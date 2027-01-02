# Провайдер PostgreSQL

> Используйте `nextorm.postgres` для PostgreSQL. Провайдер формирует SQL с параметрами `@name`, постраничной выборкой `limit`/`offset`, `coalesce`, частями даты `extract` и агрегатами `stddev`/`variance`; поддерживает `INTERSECT ALL`/`EXCEPT ALL` и требует заключать псевдонимы в двойные кавычки.

**Перед началом:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

Используйте строку подключения, если контекст должен сам создать соединение и владеть им:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var builder = new DataSessionBuilder().UsePostgresSession(
    "Host=localhost;Database=app;Username=app;Password=secret");
using var session = builder.CreateDataSession();
```

Чтобы повторно использовать соединение, которым владеет вызывающий код, передайте его в `UsePostgresSession`:

```csharp
using var connection = new Npgsql.NpgsqlConnection("Host=localhost;Database=app;...");
var builder = new DataSessionBuilder().UsePostgresSession(connection);
using var session = builder.CreateDataSession();
```

Можно также создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.Postgres;

using IDataSession session = new PostgresDataSession(
    "Host=localhost;Database=app;...", new DataSessionBuilder());
```

## Обзор

[`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession) (`src/nextorm.postgres/PostgresDataSession.cs`) оборачивает `Npgsql`. Он создаёт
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
using var current = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder());

// Привязка к 9.3: предложение FILTER (WHERE ...) у агрегатов отклоняется.
using var legacy = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(9, 3));

// Привязка к 17: array_sort() и uuidv7() тоже отклоняются при подготовке; array_reverse отклоняется всегда.
using var pg17 = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(17, 0));

// Версия 18: array_sort() и uuidv7() используют встроенные функции; array_reverse по-прежнему отклоняется.
using var pg18 = new PostgresDataSession("Host=localhost;Database=app;...", new DataSessionBuilder(), new Version(18, 0));
```

Версия неизменяема и фиксируется на **конкретный тип контекста** на всё время жизни процесса. Два
контекста одного конкретного типа, запрашивающие разные версии, бросают `InvalidOperationException`;
чтобы работать с несколькими версиями в одном процессе, объявите для каждой отдельный подкласс
контекста:

```csharp
public sealed class Postgres93DataSession : PostgresDataSession
{
    public Postgres93DataSession(string connectionString, DataSessionBuilder builder)
        : base(connectionString, builder, new Version(9, 3)) { }
}
```

## Разбиение на страницы

```csharp
session.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<ISimpleEntity>().Offset(10).Select(x => x.Id);    // offset 10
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
var query = session.From<IComplexEntity>()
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
var stdev = session.From<IComplexEntity>().Select(x => SqlFunctions.Sql.stdev((double)x.Id));  // stddev(...)
var varp  = session.From<IComplexEntity>().Select(x => SqlFunctions.Sql.varp((double)x.Id));   // var_pop(...)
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

session.From<IComplexEntity>().Where(e => SqlFunctions.Postgres.any(e.Id, ids));      // (id = any(@p0))
session.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(ids));    // id = any(@p0)
session.From<IComplexEntity>().Where(e => e.Id == SqlFunctions.Postgres.any(SqlFunctions.Parameter<long[]>(0))); // id = any(@norm_p0)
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

session.From<IReservation>()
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

using var session = new PostgresDataSession(connectionString, new DataSessionBuilder());
session.From<IComplexEntity>()
    .Where(e => SqlFunctions.Postgres.json_get_text(SqlFunctions.Parameter<JsonDocument>(0), "name") == "Alice")
    .Select(e => e.Id)
    .ToList(document);

session.From<IComplexEntity>()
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
session.From<IComplexEntity>()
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

В PostgreSQL [`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0}))
и [`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) формируют
соответствующие операции SQL напрямую. См. [поддержку вариантов `All` у других провайдеров](../guide/08-set-operations.md#intersectall-и-exceptall).

```csharp
var q = a.Select(x => x.Id).IntersectAll(b.Select(x => x.Id));   // ... intersect all ...
```

PostgreSQL рассматривает `NULL` как наибольшее значение, поэтому `ORDER BY … DESC` ставит группу `NULL` первой. Общий
набор тестов избегает зависимости от этого; тест провайдера фиксирует это явно.

```csharp
var r = session.From<IComplexEntity>()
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
var r = session.From<IComplexEntity>()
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
await using var stream = session.From<BinaryEntity>()
    .Where(x => x.Id == 1)
    .Select(x => x.Payload)
    .ToStream();          // открывает DbDataReader с CommandBehavior.SequentialAccess

using var reader = session.From<Document>()
    .Where(x => x.Id == 1)
    .Select(x => x.Body)
    .ToTextReader();
```

Поток владеет объектом `DbDataReader` и командой, созданной для этого вызова, пока вы его не освободите
или не прочитаете до конца потока, что освобождает их автоматически; контекст при этом остаётся открытым. Проекция должна содержать ровно одну колонку `byte[]` или `string`,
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

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `PG`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-pg"></a>[`QCC-001-PG`](#qcc-001-pg) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-pg"></a>[`QCC-002-PG`](#qcc-002-pg) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-pg"></a>[`QCC-003-PG`](#qcc-003-pg) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-pg"></a>[`QCC-004-PG`](#qcc-004-pg) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-pg"></a>[`QCC-005-PG`](#qcc-005-pg) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-pg"></a>[`QCC-006-PG`](#qcc-006-pg) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-pg"></a>[`QCC-007-PG`](#qcc-007-pg) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-pg"></a>[`QCC-008-PG`](#qcc-008-pg) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-009-pg"></a>[`QCC-009-PG`](#qcc-009-pg) | [Соединение `FULL JOIN`](../features/index.md#qcc-009) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-pg"></a>[`QCC-010-PG`](#qcc-010-pg) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-pg"></a>[`QCC-011-PG`](#qcc-011-pg) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-pg"></a>[`QCC-012-PG`](#qcc-012-pg) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-013-pg"></a>[`QCC-013-PG`](#qcc-013-pg) | [Типизированный рекурсивный CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| <a id="qcc-014-pg"></a>[`QCC-014-PG`](#qcc-014-pg) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-015-pg"></a>[`QCC-015-PG`](#qcc-015-pg) | [`INTERSECT ALL` / `EXCEPT ALL`](../features/index.md#qcc-015) | [IntersectAll и ExceptAll](../guide/08-set-operations.md#intersectall-и-exceptall) |
| <a id="qcc-016-pg"></a>[`QCC-016-PG`](#qcc-016-pg) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-017-pg"></a>[`QCC-017-PG`](#qcc-017-pg) | [Именованные окна (`WINDOW`)](../features/index.md#qcc-017) | [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| <a id="qcc-018-pg"></a>[`QCC-018-PG`](#qcc-018-pg) | [Поиск ближайших векторов через `VectorSearch`](../features/index.md#qcc-018) | [Общий API векторов и поиска](../guide/36-ai-and-vector-search.md#общий-api-векторов-и-поиска) |
| <a id="qcc-019-pg"></a>[`QCC-019-PG`](#qcc-019-pg) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-pg"></a>[`QCC-020-PG`](#qcc-020-pg) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-pg"></a>[`QCC-021-PG`](#qcc-021-pg) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-pg"></a>[`QCC-022-PG`](#qcc-022-pg) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-pg"></a>[`QCC-023-PG`](#qcc-023-pg) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-pg"></a>[`QCC-024-PG`](#qcc-024-pg) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-pg"></a>[`QEX-001-PG`](#qex-001-pg) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-pg"></a>[`QEX-002-PG`](#qex-002-pg) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-pg"></a>[`QEX-003-PG`](#qex-003-pg) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-pg"></a>[`QEX-004-PG`](#qex-004-pg) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-pg"></a>[`QEX-005-PG`](#qex-005-pg) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-006-pg"></a>[`QEX-006-PG`](#qex-006-pg) | [Поток `ToStream` для одной бинарной колонки](../features/index.md#qex-006) | [Терминалы](../guide/28-large-objects.md#терминалы) |
| <a id="qex-007-pg"></a>[`QEX-007-PG`](#qex-007-pg) | [`ToDataReader` для нескольких колонок](../features/index.md#qex-007) | [Терминалы](../guide/28-large-objects.md#терминалы) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-pg"></a>[`QFN-001-PG`](#qfn-001-pg) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-pg"></a>[`QFN-002-PG`](#qfn-002-pg) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-pg"></a>[`QFN-003-PG`](#qfn-003-pg) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-pg"></a>[`QFN-004-PG`](#qfn-004-pg) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-005-pg"></a>[`QFN-005-PG`](#qfn-005-pg) | [Календарное усечение `SqlFunctions.Sql.date_trunc`](../features/index.md#qfn-005) | [Усечение даты (PostgreSQL, SQL Server, ClickHouse)](../scalar-functions/03-date-and-time.md#усечение-даты-postgresql-sql-server-clickhouse) |
| <a id="qfn-006-pg"></a>[`QFN-006-PG`](#qfn-006-pg) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-pg"></a>[`QLN-001-PG`](#qln-001-pg) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-pg"></a>[`QLN-002-PG`](#qln-002-pg) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-pg"></a>[`QLN-003-PG`](#qln-003-pg) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-pg"></a>[`QSL-001-PG`](#qsl-001-pg) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-pg"></a>[`QSL-002-PG`](#qsl-002-pg) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-pg"></a>[`QSL-003-PG`](#qsl-003-pg) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-pg"></a>[`DCX-001-PG`](#dcx-001-pg) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-pg"></a>[`DCX-002-PG`](#dcx-002-pg) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-pg"></a>[`DCX-003-PG`](#dcx-003-pg) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| <a id="dcx-004-pg"></a>[`DCX-004-PG`](#dcx-004-pg) | [Переданное приложением соединение `DbConnection`](../features/index.md#dcx-004) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-pg"></a>[`DMP-001-PG`](#dmp-001-pg) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-pg"></a>[`DMP-002-PG`](#dmp-002-pg) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-pg"></a>[`DMP-003-PG`](#dmp-003-pg) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-pg"></a>[`DRT-001-PG`](#drt-001-pg) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-pg"></a>[`DRT-002-PG`](#drt-002-pg) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-pg"></a>[`DRT-003-PG`](#drt-003-pg) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-pg"></a>[`DOB-001-PG`](#dob-001-pg) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-pg"></a>[`DOB-002-PG`](#dob-002-pg) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-pg"></a>[`DOB-003-PG`](#dob-003-pg) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-pg"></a>[`DOB-004-PG`](#dob-004-pg) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-pg"></a>[`DOB-005-PG`](#dob-005-pg) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-pg"></a>[`DWR-001-PG`](#dwr-001-pg) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-pg"></a>[`DWR-002-PG`](#dwr-002-pg) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-pg"></a>[`DWR-003-PG`](#dwr-003-pg) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-004-pg"></a>[`DWR-004-PG`](#dwr-004-pg) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-005-pg"></a>[`DWR-005-PG`](#dwr-005-pg) | [Полный `Merge` с ветками совпадения](../features/index.md#dwr-005) | [Полный MERGE](../guide/21-merge-statement.md#полный-merge) |
| <a id="dwr-006-pg"></a>[`DWR-006-PG`](#dwr-006-pg) | [`UPDATE` по соединению (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Обновление из join](../guide/19-update-statement.md#обновление-из-join) |
| <a id="dwr-007-pg"></a>[`DWR-007-PG`](#dwr-007-pg) | [`Delete` по `INNER JOIN`](../features/index.md#dwr-007) | [Удаление по соединению](../guide/18-delete-statement.md#удаление-по-соединению) |
| <a id="dwr-008-pg"></a>[`DWR-008-PG`](#dwr-008-pg) | [Возврат строк после вставки (`Returning`)](../features/index.md#dwr-008) | [Возврат вставленных строк](../guide/17-insert-statement.md#возврат-вставленных-строк) |
| <a id="dwr-009-pg"></a>[`DWR-009-PG`](#dwr-009-pg) | [Возврат строк после обновления (`Returning`)](../features/index.md#dwr-009) | [Возврат обновлённых строк](../guide/19-update-statement.md#возврат-обновлённых-строк) |
| <a id="dwr-010-pg"></a>[`DWR-010-PG`](#dwr-010-pg) | [Возврат строк после удаления (`Returning`)](../features/index.md#dwr-010) | [Возврат удалённых строк](../guide/18-delete-statement.md#возврат-удалённых-строк) |
| <a id="dwr-012-pg"></a>[`DWR-012-PG`](#dwr-012-pg) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |
| <a id="dwr-013-pg"></a>[`DWR-013-PG`](#dwr-013-pg) | [Массовая вставка `Native`](../features/index.md#dwr-013) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-001-pg"></a>[`DSC-001-PG`](#dsc-001-pg) | [Материализация запроса в таблицу (`ToTable`)](../features/index.md#dsc-001) | [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы) |
| <a id="dsc-002-pg"></a>[`DSC-002-PG`](#dsc-002-pg) | [Материализация во временную таблицу (`ToTempTable`)](../features/index.md#dsc-002) | [Создание временной таблицы](../guide/20-create-table-as.md#создание-временной-таблицы) |
| <a id="dsc-004-pg"></a>[`DSC-004-PG`](#dsc-004-pg) | [Временное представление в группе бакетов (`CreateView`)](../features/index.md#dsc-004) | [Временные представления в SQLite и PostgreSQL](../guide/20-create-table-as.md#временные-представления-в-sqlite-и-postgresql) |
| <a id="dsc-005-pg"></a>[`DSC-005-PG`](#dsc-005-pg) | [Очистка таблицы (`CreateTruncateBuilder`)](../features/index.md#dsc-005) | [Очистка таблицы (TRUNCATE)](../guide/18-delete-statement.md#очистка-таблицы-truncate) |
| <a id="dsc-006-pg"></a>[`DSC-006-PG`](#dsc-006-pg) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-pg"></a>[`DCM-001-PG`](#dcm-001-pg) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| <a id="dcm-002-pg"></a>[`DCM-002-PG`](#dcm-002-pg) | [Вызов хранимой процедуры (`ExecuteProcedure`)](../features/index.md#dcm-002) | [Хранимые процедуры (ExecuteProcedure)](../guide/14-raw-sql.md#хранимые-процедуры-executeprocedure) |
| <a id="dcm-003-pg"></a>[`DCM-003-PG`](#dcm-003-pg) | [Табличный параметр `ProcedureParameter.Table`](../features/index.md#dcm-003) | [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |
| <a id="dcm-004-pg"></a>[`DCM-004-PG`](#dcm-004-pg) | [SQL-пакет читающих запросов (`Batch`)](../features/index.md#dcm-004) | [Выполнение утверждений одним батчем](../guide/25-sql-batch.md) |

### Транзакции и точки сохранения

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dss-001-pg"></a>[`DSS-001-PG`](#dss-001-pg) | [Начало, фиксация и откат транзакции](../features/index.md#dss-001) | [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |
| <a id="dss-002-pg"></a>[`DSS-002-PG`](#dss-002-pg) | [Присоединение транзакции из переданного `DbConnection`](../features/index.md#dss-002) | [Встраивание в существующую транзакцию](../guide/23-transactions.md#встраивание-в-существующую-транзакцию) |
| <a id="dss-003-pg"></a>[`DSS-003-PG`](#dss-003-pg) | [Создание точки сохранения и откат к ней](../features/index.md#dss-003) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |
| <a id="dss-004-pg"></a>[`DSS-004-PG`](#dss-004-pg) | [Освобождение точки сохранения на сервере](../features/index.md#dss-004) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-pg"></a>[`SPE-001-PG`](#spe-001-pg) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-pg"></a>[`SPE-002-PG`](#spe-002-pg) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-pg"></a>[`SPE-003-PG`](#spe-003-pg) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-pg"></a>[`PEX-001-PG`](#pex-001-pg) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-pg"></a>[`PEX-002-PG`](#pex-002-pg) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-pg"></a>[`PEX-003-PG`](#pex-003-pg) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-001-pg"></a>[`PIN-001-PG`](#pin-001-pg) | [Мост EF Core `CreateNextOrmContext`](../features/index.md#pin-001) | [Интеграция с Entity Framework Core: обзор](../advanced/integration-efcore.md#обзор) |
| <a id="pin-002-pg"></a>[`PIN-002-PG`](#pin-002-pg) | [Драйвер LINQPad: динамический режим](../features/index.md#pin-002) | [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных) |
| <a id="pin-003-pg"></a>[`PIN-003-PG`](#pin-003-pg) | [Драйвер LINQPad: статический режим](../features/index.md#pin-003) | [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста) |
| <a id="pin-004-pg"></a>[`PIN-004-PG`](#pin-004-pg) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-pg"></a>[`PIN-005-PG`](#pin-005-pg) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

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
`src/nextorm.postgres/PostgresDialect.cs`, `src/nextorm.postgres/PostgresDataSession.cs`,
`src/nextorm.postgres/DI/PostgresDataSessionOptionsBuilderExtensions.cs`.

## Нативный экспорт JSON через COPY (PostgreSQL 19+)

Чтобы выгрузить результат запроса с `Where` и `Select`, используйте [расширение `CopyJson`](../guide/30-streaming-data.md#postgres-copy-json).

Метод `PostgresDataSession.CopyJson` передаёт таблицу через PostgreSQL `COPY TO STDOUT (FORMAT JSON)`. Передавайте имена схемы и таблицы отдельно, без кавычек. Партиционированная таблица экспортируется напрямую вместе с её секциями; клиентский запрос или объединение не нужны. При `forceArray: false` PostgreSQL выдаёт по одному JSON-объекту на строку, при `forceArray: true` — один JSON-массив.

```csharp
await context.CopyJson("public", "events", writer, forceArray: true, cancellationToken);
```

`TextWriter` принадлежит вызывающему коду: при необходимости сбросьте его буфер или освободите его. Пока выполняется COPY, не используйте тот же контекст параллельно. Подключённый сервер должен быть PostgreSQL 19 или новее. Этот метод отличается от клиентских `WriteJson` и `WriteCsv` и от `BulkInsert`, который импортирует через бинарный COPY. Метод не импортирует текст или CSV.

## Нативный импорт текста и CSV через COPY (PostgreSQL 19+)

Передайте `TextReader` с данными в формате PostgreSQL COPY в `PostgresDataSession.CopyText`. Укажите имена схемы и таблицы отдельно, без SQL-кавычек. `csv: false` выбирает текстовый формат PostgreSQL (табуляции и экранирование COPY), `csv: true` — CSV. PostgreSQL пропускает заданное число заголовков в начале; для входа без заголовков укажите `headerLines: 0`.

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

## Встроенный PostgreSQL через PgInline

Установите `nextorm.pginline` вместо `nextorm.postgres` и настройте контекст через
`UsePgInline(dataDirectory)`, точно так же, как `UseSqliteSession(filepath)`: контекст выполняет
параметризованные запросы, вставки, обновления и удаления Nextorm (с `RETURNING` и без) и
транзакции контекста на встроенном движке PostgreSQL в вашем процессе, без соединения Npgsql.
Несколько контекстов одного каталога разделяют единственный движок; результаты буферизуются
движком. Настройку, транзакции, владение и ограничения см. на странице
[провайдера PgInline](pginline.md).

## Формирование SQL PostgreSQL без драйвера (`nextorm.postgres.sql`)

Диалект PostgreSQL (`PostgresDialect`, типы значений pgvector `PgVector`/`PgHalfVector`/`PgSparseVector`/`PgBit` и имена типов диапазонов) также поставляется в пакете `nextorm.postgres.sql` — без Npgsql, поверх одного `nextorm.core`. Пакет `nextorm.postgres` зависит от него, поэтому существующие потребители сохраняют те же типы и поведение без изменений; разделение пакетов лишь убирает драйвер из графа зависимостей тех, кому нужен только SQL. Его контекст `PostgresSqlDataSession` предназначен только для планирования: он формирует параметризованные операторы PostgreSQL и никогда не подключается.

```csharp
using var session = new PostgresSqlDataSession(new DataSessionBuilder().UsePostgresSql());

var prepared = session.PrepareSqlQuery(
    session.From<Item>().Where(x => x.Id == 42 && x.Name == "alpha"),
    CancellationToken.None);

// prepared.Sql        -> параметризованный текст SELECT PostgreSQL (плейсхолдеры @name)
// prepared.Parameters -> дескрипторы параметров (имя + значение CLR) в порядке плейсхолдеров
```

`PrepareSqlQuery` (доступен на каждом контексте базы данных, API ядра) формирует оператор через диалект контекста, не создавая ни одного объекта ADO.NET-команды или параметра и ничего не сохраняя в общий кэш планов; формы, которые нейтральный планировщик не может представить, — собственный raw SQL вызывающего, временные источники, CTE с модификацией данных или отложенной пакетной вставкой, режим документа JSON, — громко отклоняются с `NotSupportedException` вместо приближённого воспроизведения. Контекст только для планирования так же громко и до любого ввода-вывода отказывается подключаться или создавать параметр ADO.NET: исполнение на сервере остаётся за `PostgresDataSession` из пакета `nextorm.postgres`. Передавайте версию сервера (`UsePostgresSql(builder, version)` или конструктор контекста), чтобы SQL-формы, ограниченные версией, формировались только для движков, которые их поддерживают. Флаги возможностей диалекта, завязанные на драйвер (батчи Npgsql, потоковые LOB-доступы, отображение хранимых процедур), описывают подключённого провайдера и не являются обещаниями режимов исполнения этого SQL-пакета.
