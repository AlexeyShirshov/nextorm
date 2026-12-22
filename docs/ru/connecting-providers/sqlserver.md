# Провайдер SQL Server

> Используйте `nextorm.sqlserver` для Microsoft SQL Server и Azure SQL. Провайдер формирует SQL с маркерами параметров `@name`, постраничной выборкой `top(n)` / `offset … fetch` (добавляя `ORDER BY`, когда это необходимо), конкатенацией `+`, функциями `isnull`, `datepart`, `count_big` и идентификаторами в квадратных скобках.

**Перед началом:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

Выберите способ подключения по владельцу соединения:

```csharp
using NextORM.Core;
using NextORM.SqlServer;

var builder = new DataContextBuilder()
    .UseSqlServer("Server=localhost;Database=app;Trusted_Connection=True;TrustServerCertificate=True");
using var ctx = builder.CreateDataContext();
```

Передайте существующий `DbConnection` в `UseSqlServer`, если приложению нужно управлять сроком его жизни:

```csharp
using var connection = new Microsoft.Data.SqlClient.SqlConnection("Server=localhost;Database=app;...");
var builder = new DataContextBuilder().UseSqlServer(connection);
using var ctx = builder.CreateDataContext();
```

Можно также создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.SqlServer;

using IDataContext ctx = new SqlServerDataContext(
    "Server=localhost;Database=app;...", new DataContextBuilder());
```

## Обзор

[`SqlServerDataContext`](xref:NextORM.SqlServer.SqlServerDataContext) (`src/nextorm.sqlserver/SqlServerDataContext.cs`) использует `Microsoft.Data.SqlClient`.
Он создаёт `SqlConnection` и передаёт null-параметры как `DBNull` (иначе SqlClient не отправит значение).
Кроме того, контекст переопределяет `MapColumnExpression`, чтобы читать числовые столбцы без упаковки
значений в `object`. Типизированные методы чтения SqlClient строго проверяют расширение, а тип хранения
столбца известен только после открытия считывателя. Поэтому преобразователь во время выполнения
определяет тип через `IDataRecord.GetFieldType`, читает значение соответствующим типизированным методом и
преобразует его с помощью `Convert.To<T>` (сопоставление `GetNumericGetter`/`GetTypedConversion` также
используется терминалом CSV). Для типов хранения за пределами закрытого набора числовых типов применяется
`GetValue`/`Convert.ChangeType`.

[`SqlServerDialect`](xref:NextORM.SqlServer.SqlServerDialect) (`src/nextorm.sqlserver/SqlServerDialect.cs`) — это диалект:

- маркер параметра `@name`;
- идентификаторы заключаются в квадратные скобки ([`Escape`](xref:NextORM.Core.ISqlDialect.Escape(System.String)) возвращает `[name]`), включая ссылки на столбцы, чтобы псевдонимы, которые
  конфликтуют с ключевыми словами T-SQL, оставались пригодными;
- отображение типов: `byte`→`tinyint`, `short`→`smallint`, `int`→`int`, `long`→`bigint`, `float`→`real`,
  `double`→`float`, `decimal`→`decimal(38, 10)`;
- длина строки — `len(...)`, части даты — `datepart(part, value)`, `DateTime.Now`/`UtcNow` —
  `getdate()`/`getutcdate()`;
- `Math.Truncate` становится `round(x, 0, 1)`, а `Math.Round` подставляет отсутствующий аргумент длины:
  `round(x, 0)`;
- в T-SQL нет логического типа, поэтому выражение с логическим значением, используемое как значение, материализуется как
  `cast(case when ... then 1 else 0 end as bit)`; в контексте условия логический `CASE` сравнивается
  с `1`.

Наконец, в SQL Server нет ключевого слова `RECURSIVE` (рекурсивные CTE объявляются только с `with`) и
предоставляется `option (maxrecursion n)` для повышения глубины по умолчанию.

## Разбиение на страницы: `TOP` и `OFFSET … FETCH`

```csharp
ctx.From<ISimpleEntity>().Limit(5).Select(x => x.Id);
// select top(5) id
// from simple_entity

ctx.From<ISimpleEntity>().Page(5, 10).Select(x => x.Id);
// select id
// from simple_entity order by (select null as anyorder)
// offset 10 rows
// fetch next 5 rows only
```

SQL Server отклоняет `OFFSET`/`FETCH` без `ORDER BY`, поэтому когда у запроса с разбиением на страницы нет сортировки, диалект
внедряет постоянную сортировку `(select null as anyorder)` ([`GetPagingOrderBy`](xref:NextORM.Core.ISqlDialect.GetPagingOrderBy(NextORM.Core.QueryCommand))). Запрос только с offset выдаёт
`offset m rows` и без `fetch`. Когда у запроса уже есть `ORDER BY`, ничего не внедряется.

```csharp
ctx.From<ISimpleEntity>().Offset(10).OrderBy(x => x.Id).Select(x => x.Id);
// ... order by id offset 10 rows
```

`WITH TIES` поддерживается только с `TOP(n) WITH TIES` и без offset. Если задать положительный
`OFFSET` вместе с `WithTies()` — например, `Page(5, 3).WithTies()` или
`Offset(3).Limit(5).WithTies()`, — подготовка завершится с `NotSupportedException` до генерации SQL,
его отправки серверу или помещения в кэш. T-SQL допускает `WITH TIES` с `TOP`, но не с
`OFFSET … FETCH … ONLY`. Используйте `WithTies()` без `OFFSET` либо обычную постраничную выборку без
ties.

## Агрегаты и скалярные функции

```csharp
var count = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.count_big());        // count_big(*)
var std   = ctx.From<IComplexEntity>().Select(x => SqlFunctions.Sql.stdev((double)x.Id)); // stdev(...)
```

`count_big` / `count_big_distinct` формируют `count_big(...)`; обычные `count`/`count_distinct` — `count(...)`.
`stdev`, `stdevp`, `var` и `varp` сохраняют свои имена: SQL Server поддерживает их напрямую.
`Math.Round`, `Math.Truncate`, `len`, `datepart`, `getdate` и `isnull` формируют SQL, показанный выше.
Агрегаты стандартного отклонения и дисперсии следуют общему контракту кардинальности: `Stdev`/`Var` дают `null` при нуле или
одном вносящем вклад значении, `Stdevp`/`Varp` — `null` при нуле и `0.0` при одном, а два и более
значений сохраняют нативные формулы SQL Server. Результат nullable-агрегата возвращается вызывающему коду
как `null`, а не вызывает исключение при преобразовании к `double`, поэтому один и тот же запрос возвращает одинаковую форму
здесь и на других провайдерах.

Для BASE64 требуется SQL Server 2025: на нём `SqlFunctions.Sql.base64_encode` и `base64_decode` формируют
`BASE64_ENCODE`/`BASE64_DECODE`, без compatibility level и preview-флага. `base64_decode` принимает
`varchar`, поэтому столбец `nvarchar` нужно привести. `crypt_gen_random` и decimal-функции
`parse`/`try_parse` (`decimal(38,18)`, фиксированный `en-US`) доступны на том же сервере. nextorm не
опрашивает версию сервера, поэтому на старом сервере вызов сформированной функции завершается
ошибкой сервера «not a recognized function».
SQL Server 2022+ также включает `greatest`/`least` (стандартный синтаксис) и `SqlFunctions.Sql.date_trunc`,
который формирует `datetrunc(part, value)` и сводит множественные ANSI-части к единственным
T-SQL-написания (`milliseconds` → `millisecond`); `decade`/`century`/`millennium` выбрасывают исключение.
Арифметика дат использует встроенный синтаксис: `SqlFunctions.Sql.date_add(field, amount, value)` формирует
`dateadd(field, amount, value)` (а `decade`/`century`/`millennium` сворачиваются в масштабированное
прибавление `year`), `SqlFunctions.Sql.date_diff(field, start, end)` — `datediff(field, start, end)`,
`SqlFunctions.Sql.date_from_parts(year, month, day)` — `datefromparts(year, month, day)`,
`SqlFunctions.Sql.end_of_month(value)` — `eomonth(value)`.

Форматирование дат и чисел намеренно **не** входит в общий для провайдеров набор функций: T-SQL `FORMAT`
принимает .NET-шаблон (и зависит от CLR; SQL Server 2012+), тогда как PostgreSQL `to_char` и `%`-шаблоны
`DATE_FORMAT`/`strftime`/`formatDateTime` остальных провайдеров используют несовместимые языки шаблонов,
поэтому переносимого аргумента `template` нет. Для форматирования на SQL Server объявляйте
`[SqlFunction("format")]`; PG-эквивалент — `SqlFunctions.Postgres.to_char`.

SQL Server 2017+ включает
`SqlFunctions.Sql.string_agg` → `string_agg(value, delimiter)`. Типа-массива нет, поэтому `array_agg`
по-прежнему выбрасывает исключение ([`SupportsArrayAgg`](xref:NextORM.Core.ISqlDialect.SupportsArrayAgg) равно `false`). SQL Server 2016+ также
включает текстовые JSON-функции ([`SupportsTextJson`](xref:NextORM.Core.ISqlDialect.SupportsTextJson)): `SqlFunctions.SqlServer.json_value`, `SqlFunctions.SqlServer.json_query`,
`SqlFunctions.SqlServer.json_modify` и `SqlFunctions.SqlServer.isjson` формируют SQL с соответствующими именами T-SQL над текстовой колонкой,
используя строку JSONPath (`'$.name'`); функции `json`/`jsonb` из PostgreSQL по-прежнему
вызывают исключение. Типизированный набор строк `OPENJSON ... WITH (...)` объявляется фабрикой
`TvfEntityBuilder<T>`, чей `withClause` несёт тело клаузы (см. гайд по табличным функциям).
Предикаты полнотекстового поиска `SqlFunctions.Sql.contains` и `SqlFunctions.Sql.freetext` ([`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText))
формируют T-SQL `contains(...)`/`freetext(...)` и требуют полнотекстового индекса на колонке.
`SqlFunctions.Sql.iif(condition, whenTrue, whenFalse)` формирует `iif(...)`
([`Iif`](xref:NextORM.Core.ISqlDialect.Iif), написание через [`IIifRenderer.Render`](xref:NextORM.Core.IIifRenderer.Render(System.String,System.String,System.String))), а
`SqlFunctions.SqlServer.choose(index, ...)` — `choose(...)` ([`SupportsChoose`](xref:NextORM.Core.ISqlDialect.SupportsChoose));
специализированное написание `SqlFunctions.SqlServer.iif` по-прежнему работает по наследованию.
Функции состояния сеанса ([`SessionInfoFunctions`](xref:NextORM.Core.ISqlDialect.SessionInfoFunctions)) формируют
`SqlFunctions.Sql.current_user()`/`session_user()` как ключевые слова ANSI, а
`current_schema()`/`current_database()`/`version()` — как `schema_name()`/`db_name()`/`@@version`.
SQL Server формирует оконные квантили `SqlFunctions.Sql.percentile_cont(fraction, property).Over()` и
`percentile_disc(...)` как `percentile_cont(fraction) within group (order by property) over (...)`
([`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow)); точной
упорядоченно-агрегатной формы у него нет. Медиана — та же нативная композиция:
`SqlFunctions.SqlServer.median(value).Over(...)` формирует
`percentile_cont(0.5) within group (order by value) over (...)`, одна строка на входную строку (не на
группу); поддерживается только окно с `partition by`, поэтому оконный `ORDER BY` или рамка отклоняются,
а вызов обязан быть завершён `Over(...)`. У общего `SqlFunctions.SqlServer.percentile` нет отдельного
нативного написания — вызов бросает `NotSupportedException`. Дроби — это `double` в `[0, 1]`, а не
проценты, и проверяются до генерации SQL. Агрегат произвольного значения `any_agg` (`ANY_VALUE`)
**не** включён: T-SQL даёт `ANY_VALUE` только в SQL Server 2025 / Fabric, чего версионно-агностичный
диалект предположить не может.
Методы типа XML `SqlFunctions.SqlServer.xml_value(xml, xpath, sqlType)`,
`xml_query(xml, xpath)` и `xml_exist(xml, xpath)`
([`XmlFunctions`](xref:NextORM.Core.ISqlDialect.XmlFunctions)) формируют
постфиксную форму T-SQL `xmlcol.value('xpath', 'type')` / `xmlcol.query('xpath')` / `xmlcol.exist('xpath')`;
XQuery и SQL-тип обязаны быть строковыми литералами. Строковый метод `.nodes` доступен как
`SqlFunctions.SqlServer.xml_nodes(xml, xpath)` и используется как коррелированный источник
`CrossApply`/`OuterApply`: он формирует `<xml>.nodes('xpath') as [alias]([value])`, а развёрнутый
`IXmlNodesRow.Value` проецируется скалярными методами выше (операнд обязан быть колонкой внешней строки,
XQuery — строковым литералом).
Блокирующие табличные хинты ([`SupportsTableHints`](xref:NextORM.Core.ISqlDialect.SupportsTableHints)) добавляются как `WITH (hint, ...)` после
источника (после его псевдонима, если он есть): `ctx.From<IComplexEntity>(o => o.WithTableHint("nolock"))` даёт `from complex_entity with (nolock)`,
а источник с псевдонимом — `... as [t1] with (nolock)`.
Блокировка строк использует тот же механизм: `ForUpdate`/`ForShare`
([`Lock`](xref:NextORM.Core.ISqlDialect.Lock),
[`ILockRenderer.UsesTableHints`](xref:NextORM.Core.ILockRenderer.UsesTableHints)) привязывают
`with (updlock)`/`with (holdlock)` к каждому физическому источнику `FROM`/`JOIN` вместо завершающего
предложения `FOR UPDATE`/`FOR SHARE` ([`FromOptions.ForUpdate`](xref:NextORM.Core.FromOptions.ForUpdate)/[`JoinOptions.ForUpdate`](xref:NextORM.Core.JoinOptions.ForUpdate)
нацелены на один источник). Режим [`LockWaitMode`](xref:NextORM.Core.LockWaitMode) добавляет `nowait` или
`readpast` в тот же хинт (`with (updlock, nowait)` / `with (updlock, readpast)`); `readpast` приближает `SKIP LOCKED`.
`QueryCommand.ForJson(...)` ([`SupportsForJson`](xref:NextORM.Core.ISqlDialect.SupportsForJson)) — терминал: выполняет
запрос и возвращает весь набор результатов одним JSON-документом (`FOR JSON PATH`/`FOR JSON AUTO`, с
необязательными `ROOT('...')` и `INCLUDE_NULL_VALUES`), а `QueryCommand.ForXml(...)`
([`SupportsForXml`](xref:NextORM.Core.ISqlDialect.SupportsForXml)) делает то же для `FOR XML RAW/AUTO/EXPLICIT/PATH` (с
необязательными именем элемента строки, `ROOT('...')` и `ELEMENTS`). `QueryCommand.WithForJson(...)`/
`WithForXml(...)` присоединяют предложение без выполнения.

Кроме того, `SqlFunctions.SqlServer` предоставляет обширный набор скалярных функций T-SQL. Доступность
каждой функции проверяется по имени через
[`ISqlServerFunctions`](xref:NextORM.Core.ISqlDialect.SqlServerFunctions); все остальные провайдеры её
отвергают:

- **Дата/время:** семейство часов/смещения `sysdatetime`/`sysdatetimeoffset`/`sysutcdatetime`,
  `switchoffset`/`todatetimeoffset` (строковое смещение или минуты со знаком) и семейство
  конструкторов `timefromparts`/`smalldatetimefromparts`/`datetimefromparts`/`datetime2fromparts`/
  `datetimeoffsetfromparts` (точность `*FROMPARTS` должна быть константой `0..7`);
- **Бинарные/checksum:** `checksum`/`binary_checksum` (минимум один аргумент; форма с подстановочным
  знаком `checksum(*)` не открыта), `compress`/`decompress` (GZIP над `varbinary(max)`) и
  псевдослучайная `rand`/`rand(seed)`;
- **Метаданные:** `col_length`, `col_name`, `ident_incr`/`ident_seed`, `index_col`,
  `object_definition`/`object_id`/`object_name`/`object_schema_name`, `stats_date`,
  `db_id`/`db_name`/`original_db_name`, `schema_id`/`schema_name`, `type_id`/`type_name`,
  `filegroup_id`/`filegroup_name`/`file_id`/`file_idex`/`file_name`, `current_timezone`/
  `current_timezone_id`, `getansinull`, `parsename` и `publishingservername`;
- **Строки/преобразование:** `stuff` и `str`; `isdate`/`isnumeric` возвращают нативный T-SQL `int`
  (1/0), а не `bit`; `formatmessage` принимает строку формата или id из `sys.messages` и не более 20
  аргументов.

Семь функций возвращают изменяемое состояние соединения, сеанса или инструкции:
`CURRENT_REQUEST_ID`, `CURRENT_TRANSACTION_ID`, `XACT_STATE`, `IDENT_CURRENT`, `MIN_ACTIVE_ROWVERSION`,
`ROWCOUNT_BIG` и `SCOPE_IDENTITY`. Они сохраняют нативную семантику SQL Server, но nextorm не гарантирует
построчную стабильность или непрерывность соединения между запросами. Получение identity — отдельная
операция: не используйте `SCOPE_IDENTITY`/`IDENT_CURRENT` для чтения ключа последней вставки; для этого
предназначен `ReturningIdentity<TKey>()`. В этот набор также входят функции с конфигурационными
значениями и идентичностью той же области: `CURRENT_TIMEZONE`/`CURRENT_TIMEZONE_ID`, `SERVER_NAME`,
`HOST_ID`, `HOST_NAME`, `APP_NAME`, `SUSER_NAME` и `ORIGINAL_LOGIN`. См.
[гайд по скалярам T-SQL](../guide/provider-specific-sql/sqlserver.md#скаляры-t-sql).

## Рекурсивные CTE и `maxRecursion`

```csharp
// Ветви UNION должны возвращать один тип, поэтому здесь используется именованный тип результата.
public sealed class CteNumberRow { public int n { get; set; } }

var anchor = e.Where(s => s.Id == 1).Select(s => new CteNumberRow { n = s.Id });
var step = ctx.From("nums").Where(t => t["n"].AsInt < 5).Select(t => new CteNumberRow { n = t["n"].AsInt + 1 });
var body = anchor.UnionAll(step);

var sql = ctx.WithRecursive("nums", body, 100).From("nums")
    .Select(t => new CteNumberRow { n = t["n"].AsInt });
```

```sql
with nums as (
    select ... union all select ...
)
select n
 from nums option (maxrecursion 100)
```

Модификатор `recursive` опускается (в T-SQL его нет), а `maxRecursion` добавляется в конец инструкции.
SQL Server по умолчанию ограничивает глубину значением 100; задайте другой предел, только если он вам нужен.

## Операции над множествами `*ALL`

В SQL Server нет ни `INTERSECT ALL`, ни `EXCEPT ALL`. Вызов [`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0})) или [`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) бросает
`NotSupportedException` из диалекта до того, как какой-либо SQL достигнет базы данных; [`Intersect`](xref:NextORM.Core.QueryCommand`1.Intersect``1(NextORM.Core.QueryCommand{``0})) и [`Except`](xref:NextORM.Core.QueryCommand`1.Except``1(NextORM.Core.QueryCommand{``0}))
(без `ALL`) работают.

```csharp
// Throws NotSupportedException mentioning IntersectAll.
var q = a.Select(x => x.Id).IntersectAll(b.Select(x => x.Id));
```

## Псевдонимы

Производные таблицы (подзапрос в `FROM`) и табличные функции должны иметь псевдонимы, а идентификаторы используют
квадратные скобки:

```sql
select t1.value, t2.somestring as [String]
 from all_rows() as [t1]
 join complex_entity as [t2] on t1.id = t2.id
```

## Табличные параметры

SQL Server связывает табличный параметр нативно через пользовательский табличный тип: передайте имя типа в `ProcedureParameter.Table(name, typeName, rows)`. Строки передаются потоком как `SqlDataRecord` (один переиспользуемый record на перечисление), поэтому большой набор не буферизуется. Скалярный тип строки отображается на один столбец; тип-сущность — на её невычисляемые столбцы в порядке метаданных, включая identity-столбцы. Столбец `decimal` использует точность/масштаб, объявленные через `[DecimalPrecision(p, s)]` или fluent-отображение, по умолчанию — `decimal(38,18)`. Пустая последовательность связывается с пустой таблицей. См. [Сырой SQL](../guide/14-raw-sql.md#табличные-параметры).

```sql
create type dbo.IdList as table (value int not null);
```

```csharp
using var result = dataContext.ExecuteRaw(
    "select sum(value) as total from @p",
    [ProcedureParameter.Table("p", "dbo.IdList", new[] { 1, 2, 3 })]);

var total = result.Read<int>()[0];   // 6
```

Тип CLR каждого столбца выбирает фиксированный тип T-SQL; пользовательский табличный тип должен совпасть по порядку столбцов:

| CLR | T-SQL |
|---|---|
| `bool` | `bit` |
| `char` | `nchar(1)` |
| `sbyte`, `short` | `smallint` |
| `byte` | `tinyint` |
| `ushort`, `int` | `int` |
| `uint`, `long` | `bigint` |
| `ulong` | `decimal(20,0)` |
| `float` | `real` |
| `double` | `float` |
| `decimal` | `decimal(38,18)` (или объявленный `decimal(p,s)`) |
| `string` | `nvarchar(max)` |
| `Guid` | `uniqueidentifier` |
| `DateTime` | `datetime2` |
| `DateTimeOffset` | `datetimeoffset` |
| `DateOnly` | `date` |
| `TimeOnly` | `time` |
| `TimeSpan` | `bigint` (объявленная единица длительности или тики) |
| `byte[]` | `varbinary(max)` |

Точность/масштаб столбца `decimal` берётся из `[DecimalPrecision]` или fluent-отображения (по умолчанию `decimal(38,18)`). Для другой точности/масштаба у любого другого типа или длины строки, отличной от `max`, объявите табличный тип явно и передайте устаревший `DataTable` с `ProcedureParameter.TypeName`. Пустая последовательность связывается как незаданный параметр, который SqlClient отправляет как пустую таблицу.

## Большие объекты (потоковое чтение LOB)

Одну колонку `byte[]` или `string` можно читать как `Stream`/`TextReader`, не загружая значение целиком
в управляемую память .NET. SqlClient предоставляет `GetStream`/`GetTextReader` для `varbinary(max)` и
`nvarchar(max)`. Потоковое чтение требует `CommandBehavior.SequentialAccess`; без него значение
буферизуется. nextorm включает этот режим для LOB:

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

SQL Server также поддерживает многоколоночные терминалы `ToDataReader`/`ToDataReaderAsync`. Они возвращают
объект `DbDataReader` в режиме `SequentialAccess`, принадлежащий вызывающему коду. Вызывающий может читать
все колонки и строки (в том числе несколько LOB-колонок по порядку), не материализуя результат. SQLite
тоже поддерживает этот терминал, но использует буферизованный `DbDataReader` без локатора и
`SequentialAccess`, то есть не читает LOB частями. MySQL/MariaDB, ClickHouse и провайдер в памяти не
поддерживают последовательное чтение и отклоняют эти вызовы.

## Массовая вставка

`CreateBulkInsertBuilder` пишет нативным путём `SqlBulkCopy`, когда `Mode` — `Auto` (по умолчанию) и все
запрошенные опции совместимы; `Native` отклоняет по имени вместо откатa, а `Portable` пишет
`INSERT ... VALUES` (единственный путь для `Returning*`).

- `MaxBatchSize` отображается в `SqlBulkCopy.BatchSize`; незаданное значение остаётся дефолтом драйвера
  (`0`, один батч).
- `KeepIdentity` отображается в `SqlBulkCopyOptions.KeepIdentity`; переносимая вставка вместо этого
  оборачивается в `SET IDENTITY_INSERT ... ON/OFF`.
- `CheckConstraints`/`TableLock`/`KeepNulls`/`FireTriggers` отображаются в соответствующие флаги
  `SqlBulkCopyOptions`; `false` учитывается отсутствием запроса флага, а `KeepNulls=false` принимается
   только для формы, эквивалентной значениям по умолчанию.
- Типизированная группа задаёт внутреннюю транзакцию:
  `SqlServer(new SqlServerBulkInsertOptions { UseInternalTransaction = true })` выставляет
  `SqlBulkCopyOptions.UseInternalTransaction` для батча драйвера. Комбинация с внешней транзакцией контекста
  недопустима, при нескольких батчах покрыт только текущий, а на портируемом пути запрос отклоняется.
- `Timeout` — один бюджет на весь вызов: оставшееся время становится `BulkCopyTimeout` (минимум 1 с), а
  истёкший бюджет даёт `TimeoutException`; отмена вызывающего всегда побеждает.
- `DatabaseName` входит в состав составного имени; `ServerName` отклоняется (массовая вставка никогда не
  перенаправляется на другой сервер).

Набор буферизуется в `DataTable` до копирования, потому что `SqlBulkCopy` нужны метаданные типов колонок;
лимит чанка делит батчи драйвера, но не этот буфер. См. [Массовая вставка](../guide/22-bulk-insert.md).

## Нативная колонка `json` (SQL Server 2025)

В SQL Server 2025 (17.x) появился **отдельный встроенный тип `json`**: сервер сообщает его как `json` в
метаданных колонки, это не псевдоним `nvarchar`, и он работает при любом уровне совместимости базы.
nextorm его не обнаруживает — возможность является чистой функцией объявленных вами версии сервера и
редакции движка, поэтому генерация SQL не зависит ни от соединения, ни от уровня совместимости, ни от
похода за метаданными.

| Построение контекста | `SupportsJson` | Хранение `[JsonColumn]` на колонке `json` |
|---|---|---|
| `new SqlServerDataContext(connectionString, builder)` — по умолчанию, без версии | `false` | только текст: `Auto`/`Text` пишут `nvarchar`, `Native` бросает `NotSupportedException` |
| `new SqlServerDataContext(new Version(16, 0), connectionString)` — SQL Server 2016–2022 | `false` | как в контексте без версии: только текст, `Native` отклоняется до выполнения любой команды |
| `new SqlServerDataContext(new Version(17, 0), connectionString)` — SQL Server 2025+ | `true` | `json`: `Auto`/`Text`/`Native` разрешаются в один и тот же текстовый конвертер |
| `new SqlServerDataContext(SqlServerEngineEdition.SqlDatabase, connectionString)` — Azure SQL Database | `true` | из объявленной редакции: движок сообщает major-версию 12, поэтому редакцию нужно объявить (`Auto`/`Text`/`Native` разрешаются в один и тот же текстовый конвертер). Только модульные тесты: живого экземпляра Azure не было |
| `…AzureSqlManagedInstance` / `…MicrosoftFabricSqlDatabase` — Azure SQL Managed Instance / база данных SQL в Microsoft Fabric | `true` | как выше; база данных SQL в Microsoft Fabric — редакция 12, а редакция 11 («Azure Synapse serverless SQL pool, или Microsoft Fabric») её **не** включает. Только модульные тесты |

Редакция движка задаётся **вызывающим кодом**: nextorm никогда не читает `SERVERPROPERTY('EngineEdition')`,
поэтому генерация SQL остаётся чистой функцией объявленного состояния. Конкретный тип контекста владеет
одним неизменяемым объявлением `(версия, редакция)` — план-кэш ключуется типом контекста, — и
конфликтующее объявление бросает `InvalidOperationException` до выполнения любой команды. Объявление
включение поддержки не меняет тип колонки `nvarchar` на `json`, а `Auto` сохраняет текстовый транспорт.

```csharp
// Конструктор «версия первой»: объявленная версия открывает возможности, зависящие от версии.
using var dataContext = new SqlServerDataContext(new Version(17, 0), connectionString);
```

Перегрузка `(Version, DbConnection)` предназначена для соединения, которым владеет вызывающий код.
Тип контекста хранит одно неизменяемое объявление `(версия, редакция движка)`, а план-кэш использует тип
контекста как ключ. Поэтому повторное создание *того же* типа с конфликтующим объявлением любой из
компонент (другая версия, другая редакция либо сначала без объявления, а затем с ним) приводит к
`InvalidOperationException` до выполнения команды. Используйте отдельный подкласс `SqlServerDataContext`
для каждого объявления.

### Транспорт и ограничения

* Представление — обычная CLR-строка `string`: параметры выводятся как `nvarchar`, DOM-параметра нет,
  `SqlDbType.Json` не выставляется, двойной сериализации нет.
* В контексте, где возможность включена явно заданной основной версией 17+ либо редакцией
  Azure/Fabric SQL database — `Auto`, `Text` и `Native` разрешаются в один и тот же конвертер,
  поэтому существующее отображение `[JsonColumn]` на `nvarchar` остаётся байт-в-байт тем же, когда вы
  добавляете аргумент версии или редакции.
* Нативная колонка `json` хранит **только документы-объекты и массивы**. Скалярные корни (строка,
  число, булево) и документ JSON `null` отклоняет **сервер** ошибкой **13609** — для таких полезных
  нагрузок используйте хранение `Text`. Это ограничение сервера, а не отказ библиотеки, и nextorm не
  добавляет для него собственной клиентской валидации.
* JSON `null` в текстовом хранении — это четырёхсимвольный текст `null` (`DATALENGTH` 8 в `nvarchar`),
  который остаётся отличным от SQL `NULL`.

### Миграция

nextorm не генерирует DDL колонок, поэтому перевод колонки из `nvarchar(max)` в `json` — изменение схемы,
которое вы делаете в базе, например `alter table t alter column payload json` отдельным шагом релиза.
Со стороны библиотеки всё работает в обоих случаях: то же отображение `[JsonColumn]` пишет тот же текст
в колонку любого из двух типов, а `Auto` никогда не перенацеливает существующее отображение сам.
Объявление редакции движка — в равной степени объявление на стороне библиотеки: оно никогда не изменяет
колонку.

## Поиск по векторам

Общий API поиска ближайших соседей работает со свойством `Vector`, отображённым на SQL Server
`VECTOR(n)`. Размерность задаётся в схеме базы и должна быть объявлена явно; nextorm не выводит её для
автоматического DDL. Возможности векторного расстояния и поиска требуют, чтобы вызывающий код объявил
major-версию SQL Server не ниже 17. Версия не опрашивается, поэтому обычная перегрузка `UseSqlServer`
без версии эти возможности не включает.

Выберите грамматику `VECTOR_SEARCH` явно при настройке builder; она не выводится из major-версии:

```csharp
using NextORM.Core;
using NextORM.SqlServer;

var builder = new DataContextBuilder().UseSqlServer(
    connectionString, new Version(17, 0), SqlServerVectorSearchSyntax.TopN);
using var ctx = builder.CreateDataContext();
```

`SqlServerVectorSearchSyntax.TopN` выдаёт `TOP (k)` и `TOP_N = k` в вызове `VECTOR_SEARCH`.
`SqlServerVectorSearchSyntax.WithApproximate` вместо этого выдаёт `TOP (k) WITH APPROXIMATE`, без
аргумента `TOP_N`. Выбирайте грамматику по возможностям целевого движка/сборки, а не только по номеру
версии. Точный поиск использует `VECTOR_DISTANCE` и `TOP (k)`; приближённый — `VECTOR_SEARCH`, и
неподдерживаемый синтаксис не приводит к автоматическому откату на точный поиск.

Для приближённого выполнения также требуются preview-функция базы и соответствующий векторный индекс
DiskANN. Для создания индекса таблице нужен первичный ключ и не менее 100 векторов, не равных NULL.
Включите функцию до векторных операций и создайте индекс через управляемый приложением DDL, например:

```sql
ALTER DATABASE SCOPED CONFIGURATION SET PREVIEW_FEATURES = ON;
CREATE VECTOR INDEX ix_document_embedding
    ON dbo.document (embedding)
    WITH (METRIC = 'cosine', TYPE = 'DiskANN');
```

Метрика индекса должна совпадать с метрикой запроса; индекс нужен до приближённого поиска, без молчаливого
отката на точный путь. SQL Server поддерживает косинусную, евклидову/L2 и dot-product дистанции
(отрицательное скалярное произведение); меньшие значения `Distance` означают более близких соседей.
Approximate требует положительный `topK`, прямой физический источник-таблицу сущности и отсутствие
пользовательской сортировки, paging, соединений, группировки, `DISTINCT` и производного источника.
Метрики PostgreSQL L1, Hamming и Jaccard не подменяются. Формы SQL и различия PostgreSQL описаны в
руководствах по [SQL Server](../guide/provider-specific-sql/sqlserver.md#поиск-ближайших-соседей-по-векторам)
и [PostgreSQL](../guide/provider-specific-sql/postgresql.md#унифицированный-api-поиска-ближайших-соседей).
Библиотека выдаёт только явно выбранную грамматику и не опрашивает поддержку синтаксиса: `TopN`
проверен вживую на SQL Server `17.0.5005.3`, а `WithApproximate` имеет только покрытие генерации SQL
и требует проверки на целевой сборке движка.

Общий контракт векторов и конвейер эмбеддингов/поиска на уровне приложения описаны в руководстве
[«ИИ и векторный поиск»](../guide/36-ai-and-vector-search.md).

## Различия провайдеров

| Аспект | SQL Server |
|---|---|
| Маркер параметра | `@name` |
| Только limit | `top(n)` |
| Limit + offset | `offset m rows fetch next n rows only` |
| Только offset | `offset m rows` |
| Разбиение на страницы без `ORDER BY` | внедряет `order by (select null as anyorder)` |
| Конкатенация | `+` |
| Подстановка при `NULL` | `isnull` |
| Логический литерал | `1` / `0` (материализация bit) |
| Квотирование идентификаторов | квадратные скобки (`as [t1]`) |
| Псевдоним производной таблицы / TVF | требуется |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`, `ToDataReader`) | поддерживается (`SequentialAccess`; одна колонка `byte[]`/`string` или многоколоночный `DbDataReader`, принадлежащий вызывающему) |
| `*ALL` | не поддерживается (бросает исключение) |
| Рекурсивный CTE | `with` + `option (maxrecursion n)` |
| Имена агрегатов | `stdev`/`var` нативные; доступен `count_big` |
| `greatest` / `least` | поддерживаются (SQL Server 2022+; игнорируют NULL-аргументы) |
| `date_trunc` | `datetrunc(part, value)` (SQL Server 2022+) |
| `date_add` / `date_diff` / `date_from_parts` / `end_of_month` | `dateadd(field, amount, value)` / `datediff(field, start, end)` / `datefromparts(y, m, d)` / `eomonth(value)` |
| `string_agg` / `array_agg` | `string_agg` поддерживается (SQL Server 2017+); `array_agg` — нет (бросает исключение) |
| Текстовый JSON | `json_value` / `json_query` / `json_modify` (SQL Server 2016+) |
| Функции сведений о сеансе | `current_user`, `session_user`, `schema_name()`, `db_name()`, `@@version` |
| Часы/смещение/`*FROMPARTS` T-SQL | `sysdatetime` / `sysdatetimeoffset` / `sysutcdatetime` / `switchoffset` / `todatetimeoffset` / `timefromparts` / `smalldatetimefromparts` / `datetimefromparts` / `datetime2fromparts` / `datetimeoffsetfromparts` (доступность проверяется по имени) |
| Бинарные/checksum/прочие T-SQL | `checksum` / `binary_checksum` / `compress` / `decompress` / `rand` / `stuff` / `str` / `isdate` / `isnumeric` / `formatmessage` (доступность проверяется по имени) |
| Метаданные T-SQL | `col_length` / `col_name` / `object_id` / `object_name` / `db_id` / `db_name` / `schema_id` / `schema_name` / `type_id` / `type_name` / `file_id` / `file_name` / `current_timezone` / `parsename` / `stats_date` и остальные семейства A-D (доступность проверяется по имени) |
| Оконные квантили | `percentile_cont`/`percentile_disc` как `... within group (order by x) over (...)` (SQL Server 2012+) |
| Медиана (аналитическая) | `SqlFunctions.SqlServer.median(v).Over(...)` → `percentile_cont(0.5) within group (order by v) over (...)`: одна строка на входную строку; окно только с `partition by` (`ORDER BY`/рамка отклоняются) |
| Общий квантиль | не поддерживается: `SqlFunctions.SqlServer.percentile` бросает `NotSupportedException` |
| Агрегат произвольного значения | не поддерживается (`ANY_VALUE` только в SQL Server 2025 / Fabric) |
| Условные функции | `iif(...)` (переносимая, [`Iif`](xref:NextORM.Core.ISqlDialect.Iif)) / `choose(...)` ([`SupportsChoose`](xref:NextORM.Core.ISqlDialect.SupportsChoose)) |
| Предикаты полнотекстового поиска | `contains(...)` / `freetext(...)` (колонка должна быть полнотекстово проиндексирована) |
| Полнотекстовое ранжирование | табличные функции `containstable(table, column, search)` / `freetexttable(...)` возвращают `KEY`/`RANK` ([`SqlFunctions.SqlServer`](xref:NextORM.Core.SqlFunctions.SqlServer), [`IKeyRankRow<TKey>`](xref:NextORM.Core.SqlFunctions.IKeyRankRow`1)) |
| Регулярные выражения | `regexp_like(value, pattern, 'c'/'i')` / `regexp_replace(value, pattern, replacement, 1, 0, 'c'/'i')` (SQL Server 2025+; для `regexp_like` дополнительно нужен уровень совместимости БД 170) |
| Блокирующие табличные хинты | `with (hint, ...)` после источника, после его псевдонима, если он есть ([`WithTableHint`](xref:NextORM.Core.FromOptions.WithTableHint(System.String[]))) |
| Блокировка строк | `ForUpdate`/`ForShare` добавляют `with (updlock)`/`with (holdlock)` к **каждому** физическому источнику `FROM`/`JOIN`; [`FromOptions.ForUpdate`](xref:NextORM.Core.FromOptions.ForUpdate)/[`JoinOptions.ForUpdate`](xref:NextORM.Core.JoinOptions.ForUpdate) нацелены на один источник ([`Lock`](xref:NextORM.Core.ISqlDialect.Lock), [`ILockRenderer.UsesTableHints`](xref:NextORM.Core.ILockRenderer.UsesTableHints)); [`LockWaitMode`](xref:NextORM.Core.LockWaitMode) добавляет `nowait`/`readpast` (`with (updlock, nowait)`/`with (updlock, readpast)`) |
| Нативный bulk copy | `SqlBulkCopy`; [`BulkInsertOptions`](xref:NextORM.Core.BulkInsertOptions) `CheckConstraints`/`TableLock`/`KeepNulls`/`FireTriggers` отображаются в `SqlBulkCopyOptions`, а [`SqlServerBulkInsertOptions.UseInternalTransaction`](xref:NextORM.Core.SqlServerBulkInsertOptions.UseInternalTransaction) выставляет флаг внутренней транзакции (см. [Массовая вставка](../guide/22-bulk-insert.md#опции-bulk-copy-в-sql-server)) |
| JSON-вывод | весь набор одним JSON-документом, терминальные `for json path` / `for json auto` ([`ForJson`](xref:NextORM.Core.QueryCommand`1.ForJson(NextORM.Core.ForJsonMode,System.String,System.Boolean,System.Object[]))) |
| XML-вывод | весь набор одним XML-документом, терминальные `for xml raw/auto/explicit/path` ([`ForXml`](xref:NextORM.Core.QueryCommand`1.ForXml(NextORM.Core.ForXmlMode,System.String,System.String,System.Boolean,System.Object[]))) |
| Методы типа XML | `xml.value('xpath', 'type')` / `xml.query('xpath')` / `xml.exist('xpath')` / `xml.nodes('xpath') as [alias]([value])` ([`XmlFunctions`](xref:NextORM.Core.ISqlDialect.XmlFunctions)) |
| `AVG` по целочисленному столбцу | усекается до целого |
| Размещение null при `ORDER BY … DESC` | null сортируются последними по умолчанию |
| Поиск ближайших соседей по векторам | SQL Server 2025+ (`VECTOR_DISTANCE` для exact; явно выбранная грамматика `VECTOR_SEARCH` для approximate; см. [Поиск по векторам](#поиск-по-векторам)) |

## Поддерживаемые фичи

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-009`](../features/index.md#qcc-009), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-016`](../features/index.md#qcc-016), [`QCC-018`](../features/index.md#qcc-018), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005), [`QEX-006`](../features/index.md#qex-006), [`QEX-007`](../features/index.md#qex-007) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002), [`QFN-003`](../features/index.md#qfn-003), [`QFN-004`](../features/index.md#qfn-004), [`QFN-005`](../features/index.md#qfn-005), [`QFN-006`](../features/index.md#qfn-006) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL в запросах | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003), [`DCX-004`](../features/index.md#dcx-004) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Маршрутизация и шардирование | [`DRT-001`](../features/index.md#drt-001), [`DRT-002`](../features/index.md#drt-002), [`DRT-003`](../features/index.md#drt-003) |
| Наблюдение и политики доступа | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Изменение данных | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-005`](../features/index.md#dwr-005), [`DWR-006`](../features/index.md#dwr-006), [`DWR-007`](../features/index.md#dwr-007), [`DWR-008`](../features/index.md#dwr-008), [`DWR-009`](../features/index.md#dwr-009), [`DWR-010`](../features/index.md#dwr-010), [`DWR-011`](../features/index.md#dwr-011), [`DWR-012`](../features/index.md#dwr-012), [`DWR-013`](../features/index.md#dwr-013) |
| Схема и миграции | [`DSC-001`](../features/index.md#dsc-001), [`DSC-003`](../features/index.md#dsc-003), [`DSC-005`](../features/index.md#dsc-005), [`DSC-006`](../features/index.md#dsc-006) |
| Команды и пакеты | [`DCM-001`](../features/index.md#dcm-001), [`DCM-002`](../features/index.md#dcm-002), [`DCM-003`](../features/index.md#dcm-003), [`DCM-004`](../features/index.md#dcm-004) |
| Транзакции и точки сохранения | [`DSS-001`](../features/index.md#dss-001), [`DSS-002`](../features/index.md#dss-002), [`DSS-003`](../features/index.md#dss-003) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Операторы пакета расширений | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Интеграции и инструменты | [`PIN-001`](../features/index.md#pin-001), [`PIN-002`](../features/index.md#pin-002), [`PIN-003`](../features/index.md#pin-003), [`PIN-004`](../features/index.md#pin-004), [`PIN-005`](../features/index.md#pin-005) |

## См. также

- [Обзор провайдеров](overview.md)
- [SQLite](sqlite.md)
- [PostgreSQL](postgres.md)
- [In-memory](in-memory.md)
- [Ограничения и неподдерживаемые возможности](../advanced/limitations.md)

---

Source: `tests/nextorm.sqlserver.tests/Dialect/SqlServerDialectTests.cs:25,37,43,52,60,69,84,93,102`,
`tests/nextorm.sqlserver.tests/SqlGeneration/SqlGenerationTests.cs:133,146,160,185,218,231,249,268,856,1044`,
`tests/nextorm.integration.tests/SqlServer/SqlServerSpecificTests.cs:24,43`,
`src/nextorm.sqlserver/SqlServerDialect.cs`, `src/nextorm.sqlserver/SqlServerDataContext.cs`,
`src/nextorm.sqlserver/DI/SqlServerDataContextOptionsBuilderExtensions.cs`.
