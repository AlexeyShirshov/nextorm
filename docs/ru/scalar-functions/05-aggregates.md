# Агрегаты строк и массивов

`SqlFunctions.Sql.string_agg` доступен в PostgreSQL, SQL Server 2017+, ClickHouse, MySQL/MariaDB и SQLite
([`SupportsStringAgg`](xref:NextORM.Core.ISqlDialect.SupportsStringAgg), по умолчанию берёт значение зонтичного
[`SupportsStringArrayAggregates`](xref:NextORM.Core.ISqlDialect.SupportsStringArrayAggregates)),
а также вычисляется in process провайдером in-memory ([`QFN-006-MEM`](../features/provider-registry.md#qfn-006-mem)), которому флаг диалекта не нужен.
В ClickHouse он рендерится как `arrayStringConcat(groupArray(x), delimiter)`, в MySQL/MariaDB — как
`group_concat(x separator delimiter)`, в SQLite — как `group_concat(x, delimiter)`. У провайдера in-memory
значения `null` не дают вклада (и разделителя), пустой или состоящий только из `null` вход даёт `null`,
а значения конкатенируются в порядке встречи строк запросом или группой: `OrderBy` несгруппированного
агрегата задаёт порядок конкатенации, а внутри группы дополнительная сортировка не применяется.
`SqlFunctions.Postgres.array_agg` ([`SupportsArrayAgg`](xref:NextORM.Core.ISqlDialect.SupportsArrayAgg)) требует типа-массива, поэтому доступен только в
PostgreSQL. Результат `array_agg` — колонка-массив:

```csharp
var names = dataContext.From<IComplexEntity>()
    .Select(e => SqlFunctions.Sql.string_agg(e.String, ","))
    .First();
```

```sql
-- PostgreSQL / SQL Server
select string_agg(somestring, ',')
 from complex_entity
-- ClickHouse
select arrayStringConcat(groupArray(somestring), ',')
 from complex_entity
-- MySQL/MariaDB
select group_concat(somestring separator ',')
 from complex_entity
-- SQLite
select group_concat(somestring, ',')
 from complex_entity
```

| C# | SQL | Провайдеры |
|---|---|---|
| `SqlFunctions.Sql.string_agg(x, delimiter)` | `string_agg(x, delimiter)` / `arrayStringConcat(groupArray(x), delimiter)` / `group_concat(x separator delimiter)` / `group_concat(x, delimiter)` | PostgreSQL, SQL Server, ClickHouse, MySQL/MariaDB, SQLite, in-memory (in process) |
| `SqlFunctions.Postgres.array_agg(x)` | `array_agg(x)` | PostgreSQL |

## Вычисляемые операнды агрегатов

В PostgreSQL аргумент агрегата также может быть вычисляемым выражением, а не только столбцом: конкатенация
строк для `string_agg` и сложение целых чисел для `array_agg` рендерятся непосредственно внутри вызова
агрегата, а захваченные значения привязываются как параметры:

```csharp
var suffix = "!";
var delta = 10;
var names = dataContext.From<IComplexEntity>()
    .Where(e => e.Id == 1)
    .Select(e => SqlFunctions.Sql.string_agg(e.String + suffix, ","))
    .First();
var shifted = dataContext.From<IComplexEntity>()
    .Where(e => e.Id <= 2)
    .Select(e => SqlFunctions.Postgres.array_agg(e.Id + delta))
    .First();
```

Описания пустого входа и группы из одних NULL ниже относятся к разным случаям. Агрегатный запрос без
`GROUP BY` возвращает одну строку даже при пустом входе. Обычный `GROUP BY` на пустом входе не образует
групп и не возвращает строк; запрос с `ROLLUP`, `CUBE` или `GROUPING SETS`, включающим пустую группировку
`()`, всё же может вернуть строку общего итога. Группа из одних NULL — это существующая группа, в которой
аргумент агрегата равен NULL во всех строках.

## SQL Server 2025: `product`

`SqlFunctions.SqlServer.product(value)` рендерит агрегат `PRODUCT` SQL Server 2025 в агрегатном
контексте. Результат сохраняет тип входа (`int?` для столбца `int`), NULL-строки игнорируются. Если до
агрегата не доходит ни одного не-NULL значения — из-за пустого входа без группировки или потому, что
существующая группа содержит только NULL, — результатом будет SQL `NULL`:

```csharp
var rows = dataContext.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new { e.Int, Product = SqlFunctions.SqlServer.product(e.Id) })
    .ToList();
```

```sql
select nullableint, product(id) as [Product]
 from complex_entity
 group by nullableint
```

Агрегат доступен **только в SQL Server 2025 (мажорная версия 17)** и следует версионному флагу
[`SupportsProductAggregate`](xref:NextORM.Core.ISqlDialect.SupportsProductAggregate) (который, в свою
очередь, следует
[`SupportsSqlServer2025Functions`](xref:NextORM.Core.ISqlDialect.SupportsSqlServer2025Functions)). Он
предлагается только в агрегатном контексте — без оконного развёртывания `OVER`. Контекст, объявленный
для 16, неверсионированный контекст или объявление только edition отклоняет вызов до SQL с `The PRODUCT
function requires SQL Server major version 17 or later; declared major version: 16.` (или `…
unspecified.`). Edition никогда не подменяет объявленную мажорную версию.

## SQL Server: `ANY_VALUE` отклонён

`SqlFunctions.SqlServer.any_value(value)` существует как **детерминированный отказ**, а не как агрегат.
На сборке SQL Server `17.0.5005.3` движок отклонил `ANY_VALUE` с `Msg 195` и в агрегатной форме, и в
форме `OVER ()`, на уровнях совместимости 160 и 170 и при `PREVIEW_FEATURES = ON`, поэтому
поддерживаемый контракт выполнения для SQL Server не установлен. Каждый вызов — прямой или внутри
запроса — бросает `NotSupportedException` с
`SqlFunctions.SqlServer.any_value (ANY_VALUE) is refused: SQL Server build 17.0.5005.3 rejected this
function with Msg 195, including with preview features enabled; no supported SQL Server execution
contract is established.` Отказ поднимается до генерации SQL и до создания любой команды, а соседний
агрегат того же запроса по-прежнему выполняется.

Вызов отклоняет **движок SQL Server**; это не ограничение CLR или области выполнения. Переносимый `CommonFunctions.any_agg` — другой член: на SQL Server он
остаётся выключенным (`SupportsAnyValueAggregate = false`) и **не** заменяется этим отказом; провайдеры,
которые его включают (MySQL/MariaDB через `ANY_VALUE`, ClickHouse через `any`), сохраняют свою
диспетчеризацию без изменений.

## Семейство агрегатов SQL Server (2019 и 2022)

Эти функции работают в контексте агрегации: два приблизительных квантиля — упорядоченные
агрегаты с записью `WITHIN GROUP (ORDER BY …)` без оконной формы, у `approx_count_distinct` оконной формы
нет в самом движке, а `checksum_agg` — чей нативный вид `OVER` движок принимает — здесь предлагается
только в агрегатной форме. `grouping_id` — аналитический член семейства, ему нужна сгруппированная
команда.

| Член | SQL | CLR-результат | Пустой вход без группировки / существующая группа из одних NULL | Требование |
|---|---|---|---|---|
| `approx_count_distinct(value)` | `approx_count_distinct(value)` | `long` (`bigint`) | `0` / `0` | мажорная версия 15 (SQL Server 2019) |
| `checksum_agg(value)` | `checksum_agg(value)` | `int?` (`int`) | `NULL` / `NULL` | любое объявление (без версионного порога) |
| `grouping_id(expressions...)` | `grouping_id(a, b, …)` | `int` | не агрегат; `0` при обычном `GROUP BY`, иначе маска подытогов | любое объявление; только сгруппированная команда |
| `approx_percentile_cont(fraction, value)` | `approx_percentile_cont(f) within group (order by value)` | `double?` (`float(53)`) | `NULL` / `NULL` | мажорная версия 16 (SQL Server 2022) |
| `approx_percentile_disc(fraction, value)` | `approx_percentile_disc(f) within group (order by value)` | `T?` — тип входного выражения сортировки (`int?` для столбца `int`) | `NULL` / `NULL` | мажорная версия 16 (SQL Server 2022) |

```csharp
var rows = dataContext.From<IComplexEntity>()
    .GroupBy(e => new { e.Int, e.Boolean })
    .Select(e => new
    {
        e.Int,
        e.Boolean,
        Distinct = SqlFunctions.SqlServer.approx_count_distinct(e.Int),
        Checksum = SqlFunctions.SqlServer.checksum_agg(e.Int),
        Group = SqlFunctions.SqlServer.grouping_id(e.Int, e.Boolean),
        Median = SqlFunctions.SqlServer.approx_percentile_cont(0.5, e.Int),
        MedianValue = SqlFunctions.SqlServer.approx_percentile_disc(0.5, e.Int)
    })
    .ToList();
```

```sql
select nullableint, b,
       approx_count_distinct(nullableint) as [Distinct],
       checksum_agg(nullableint) as [Checksum],
       grouping_id(nullableint, b) as [Group],
       approx_percentile_cont(0.5) within group (order by nullableint) as [Median],
       approx_percentile_disc(0.5) within group (order by nullableint) as [MedianValue]
 from complex_entity
 group by nullableint, b
```

`approx_count_distinct`, `approx_percentile_cont` и `approx_percentile_disc` следуют тому же
версионному контракту, что и [`product`](#sql-server-2025-product): меньшая объявленная мажорная
версия, неверсионированный контекст или объявление только edition отклоняют вызов **до SQL**, и edition
никогда не подменяет версию.

```text
The APPROX_COUNT_DISTINCT function requires SQL Server major version 15 or later; declared major version: 14.
The APPROX_PERCENTILE_CONT function requires SQL Server major version 16 or later; declared major version: 15.
```

### `approx_count_distinct`

`approx_count_distinct(value)` возвращает `long` (`bigint`). NULL-строки не считаются, поэтому и пустой
вход без группировки, и существующая группа из одних NULL дают `0` — не SQL NULL. Это оценка, а не точный `count(distinct …)`:
когда важна точность, используйте `SqlFunctions.Sql.count_distinct`. Постоянный NULL-операнд рендерится
как `CAST(NULL AS <тип>)`, потому что «голый» `NULL` даёт Msg 8117 (`Operand data type NULL is invalid
for approx_count_distinct operator.`). У движка нет формы `OVER` (Msg 4113), и здесь предлагается только
агрегатный контекст.

### `checksum_agg`

`checksum_agg(value)` возвращает `int?` (`int`). NULL-строки пропускаются. Пустой вход без группировки и
существующая группа из одних NULL в обоих случаях дают `NULL`. Значение не зависит от порядка, но
**не** является стабильной идентичностью и не годится как хеш для сравнения: одинаковые значения взаимно уничтожаются
(`checksum_agg` по `(5, 5)` — `0`, по `(5)` — `5`, по `(5, 6)` — `3`), то есть он обнаруживает изменение,
а не содержимое. Версионного порога нет: его рендерит любая объявленная мажорная версия SQL Server,
включая неверсионированное объявление. Постоянный NULL-операнд рендерится как `CAST(NULL AS int)`
(«голый» `NULL` — Msg 8117, `Operand data type NULL is invalid for checksum_agg operator.`). Предлагается
только агрегатная форма, хотя сам движок принял бы `checksum_agg(...) over (...)`.

### `grouping_id`

`grouping_id(expressions...)` рендерит `grouping_id(a, b, …)` и возвращает `int`. Аргументы
`params object?[]` разворачиваются в один SQL-аргумент на каждое выражение группировки; захваченный
массив отклоняется. Две обязанности **проверяются до SQL**, при нуле выполненных операторов, а не
оставляются серверу с его Msg 8161:

* каждый аргумент должен совпадать с выражением `GROUP BY`, иначе
  `The GROUPING_ID function requires every argument to match a GROUP BY expression.` (выражения
  сравниваются компаратором плана выражений запроса, поэтому эквивалентное выражение совпадает);
* вызов допустим только в списке `SELECT`, в `HAVING` и в `ORDER BY` команды с `GROUP BY`; отсутствие
  контекста группировки — или вызов в `WHERE`, в `ON` соединения или в самом `GROUP BY` — отклоняется с
  `The GROUPING_ID function requires a GROUP BY context.`

Обычный `GROUP BY` сообщает `0` для каждой строки. `ROLLUP` и `GROUPING SETS` сообщают маску
подытогов: установленный бит на каждое агрегированное выражение, причём **последний** аргумент — младший
бит, поэтому `grouping_id(grp, value)` при `rollup(grp, value)` даёт `0` для строки детализации, `1` для
подытога по `grp` и `3` для общего итога. Версионного порога нет.

### `approx_percentile_cont` и `approx_percentile_disc`

`approx_percentile_cont(fraction, value)` возвращает `double?` (`float(53)`) и интерполирует;
`approx_percentile_disc(fraction, value)` возвращает тип входного выражения сортировки (`T?`, например
`int?` для столбца `int`) и возвращает входное значение. NULL-строки пропускаются; пустой вход без
группировки и существующая группа из одних NULL дают `NULL` для обоих членов. Запись — `WITHIN GROUP
(ORDER BY value)`, а концы `0` и `1` точны.

Дробь — это `double` в `[0, 1]`, никогда не проценты 0–100, и она должна быть независима от строки:
литерал или захваченная переменная. Дробь, зависящая от строки (`(double)e.Int`), отклоняется при
генерации SQL с `The fraction for approx_percentile_disc on SQL Server must be a constant or a captured
scalar.`, а литерал или захваченное значение `NaN`, бесконечное или вне `[0, 1]` отклоняется с
`The fraction for approx_percentile_cont on SQL Server must be finite and between 0 and 1 inclusive.`
Дробь — рантайм-параметр запроса рендерится как параметр; тогда тот же диапазон проверяет движок
(Msg 8727).

Перегрузки `OVER` нет ни у одного из членов: это упорядоченные (ordered-set) агрегаты, только
`WITHIN GROUP`, поэтому форму `OVER` через публичный интерфейс записать нельзя. Если форма `OVER` всё
же будет сконструирована другим способом, движок отвергнет её с Msg 4113 (`The function
'approx_percentile_cont' is not a valid windowing function, and cannot be used with the OVER clause.`).

Ключ `ORDER BY` должен быть столбцом, параметром или вычисляемым выражением. SQL Server отвечает
Msg 5309 (`Windowed functions, aggregates and NEXT VALUE FOR functions do not support constants as ORDER
BY clause expressions.`) на литерал или NULL — типизированный `CAST(NULL AS int)` всё равно остаётся
константой, — поэтому такой вызов отклоняется при генерации SQL, а захваченная переменная становится
параметром и выполняется.

### Приблизительные результаты и их оговорка

`approx_count_distinct` и оба приблизительных квантиля — статистические оценки: для квантилей вендор
документирует максимальную ошибку ранга около **1,33 % при 99 % доверия**, а подсчёт различных значений
также является оценкой. Это статистическая граница вендора, а **не** детерминированный допуск, который
обещает эта библиотека: последовательные запуски могут вернуть разные значения. Поэтому тесты проверяют
CLR-тип, попадание значения в границы входа и поведение при NULL/пустой группе, но никогда — равенство
одному ожидаемому числу. `checksum_agg` и `grouping_id` точны.

## Фильтр агрегатов (FILTER)

`count`/`count_big`/`min`/`max`/`avg`/`sum` и строковые/массивные агрегаты принимают дополнительный
аргумент `Expression<Func<bool>>`, который фильтрует строки, видимые агрегату. Предикат фильтра —
обычный предикат запроса и может ссылаться на колонки и параметры. Способ записи выбирает
[`AggregateFilterStyle`](xref:NextORM.Core.ISqlDialect.AggregateFilterStyle): PostgreSQL и SQLite
генерируют ANSI-предложение `filter (where ...)`, ClickHouse — комбинатор `-If` (`countIf`/`sumIf`/...),
а MySQL/MariaDB и SQL Server отклоняют вызов. В PostgreSQL ANSI-предложение требует версии сервера 9.4
или новее; диалект, настроенный на более старую `Version`, отклоняет вызов через
`NotSupportedException`, а незаданная версия предполагает 9.4+ (см.
[провайдер PostgreSQL](../connecting-providers/postgres.md#версия-сервера)). Провайдер in-memory вычисляет
фильтрованную форму `string_agg` in process: вклад дают только строки, прошедшие предикат, с теми же
правилами пропуска `null` и пустого входа, что и у нефильтрованной формы:

```csharp
var rows = dataContext.From<IComplexEntity>()
    .GroupBy(e => new { e.Int })
    .Select(e => new
    {
        e.Int,
        Big = SqlFunctions.Sql.count(() => e.Id > 10L),
        Total = SqlFunctions.Sql.sum(e.Id, () => e.Boolean == true)
    })
    .ToList();
```

```sql
select nullableint, count(*) filter (where (id > 10)) as "Big", sum(id) filter (where (b = true)) as "Total"
 from complex_entity group by nullableint
```

В ClickHouse тот же запрос генерирует `toInt32(countIf((id > 10)))` и `sumIf(id, (b = true))`.

MariaDB явно отклоняет `GROUPING` в этом каталоге; см.
[каталог MariaDB](08-reference.md#mariadb-catalogue).

## Медиана и квантили

Четыре имени непереносимы и намеренно не взаимозаменяемы: `percentile_cont` интерполирует,
`percentile_disc` возвращает входное значение, `median` — фиксированный случай `0.5`, а общий член
`percentile` отклоняется везде вместо того, чтобы стать псевдонимом непрерывной формы.

| C# | SQL | Провайдеры |
|---|---|---|
| `SqlFunctions.Postgres.percentile_cont(fraction, () => x)` | `percentile_cont(f) within group (order by x)` (`double precision`) | PostgreSQL: упорядоченный агрегат, одна строка на группу; только сортировка с плавающей точкой |
| `SqlFunctions.Postgres.percentile_disc(fraction, () => x)` | `percentile_disc(f) within group (order by x)` (сохраняет тип выражения сортировки) | PostgreSQL: упорядоченный агрегат |
| `SqlFunctions.Postgres.median(() => x)` | `percentile_cont(0.5) within group (order by x)` | PostgreSQL: агрегат, одна строка на группу |
| `SqlFunctions.Sql.percentile_cont(fraction, x).Over(...)`, `percentile_disc(fraction, x).Over(...)` | `percentile_cont(f) within group (order by x) over (...)` | SQL Server (`float(53)`), MariaDB (`double(18,10)`): аналитическая форма, одна строка на входную строку, окно только с `partition by` |
| `SqlFunctions.SqlServer.median(x).Over(...)`, `SqlFunctions.MySql.median(x).Over(...)` | `percentile_cont(0.5) within group (order by x) over (...)` | SQL Server, MariaDB: аналитическая форма, одна строка на входную строку, окно только с `partition by` |
| `SqlFunctions.ClickHouse.median(x)` | `toFloat64(median(x))` | ClickHouse: агрегат семейства `quantile` (приблизительный) |
| общий `percentile(fraction, value)` | `NotSupportedException` | все провайдеры |

Дробь — это `double` в `[0, 1]`, никогда не проценты 0–100; она должна быть конечной и константной
(литерал или захваченная переменная), а зависящая от строки дробь отклоняется при генерации SQL. SQLite
отклоняет `median` и любые квантили (в поставляемой сборке нет агрегата `median` и указан
`SQLITE_ENABLE_PERCENTILE=0`, а nextorm не эмулирует их), MySQL отклоняет все четыре (нет ни `MEDIAN(…)`,
ни `PERCENTILE_*`), а ClickHouse отклоняет имена квантилей: его `median` — нативный агрегат семейства
`quantile`, и для переносимых написаний не создаётся псевдонима `quantile*`. Аналитические формы
обязательно завершаются `Over(...)`, а оконный `ORDER BY` или рамка отклоняются.

## Функции, возвращающие наборы (PostgreSQL)

`SqlFunctions.Postgres.generate_series` и `SqlFunctions.Postgres.unnest` — это предобъявленные
runtime-фабрики [`TvfEntityBuilder<T>`](../guide/13-table-valued-functions.md), поэтому собственная фабрика не нужна:

```csharp
var numbers = dataContext
    .From(() => SqlFunctions.Postgres.generate_series(1L, 3L))
    .Select(r => r.Value)
    .ToList();

var elements = dataContext
    .From(() => SqlFunctions.Postgres.unnest(SqlFunctions.Parameter<long[]>(0)))
    .Select(r => r.Value)
    .ToList(new long[] { 1, 2, 3 });
```

`generate_series` проецируется на [`Value`](xref:NextORM.Core.SqlFunctions.IGenerateSeriesRow.Value), а `unnest` — на
[`Value`](xref:NextORM.Core.SqlFunctions.IUnnestRow`1.Value); обе соответствуют единственной колонке, которую возвращает функция.

## Агрегатные функции PostgreSQL

Члены ниже дополняют агрегатную поверхность PostgreSQL. Это обычные агрегаты `pg_proc` — или, для
агрегатов SQL/JSON и `grouping`, конструкции уровня парсера без строки в `pg_proc` — с проверкой по
каждому имени; любой другой провайдер, включая in-memory, при трансляции выбрасывает
`NotSupportedException`. `json_agg`, `jsonb_agg`, `json_object_agg` и `jsonb_object_agg` по-прежнему
документированы вместе с JSON-функциями в разделе [JSON и JSONB](07-json-and-xml.md).

В описаниях ниже фраза «пустой вход даёт одну строку» означает агрегатный запрос без `GROUP BY`: он
возвращает одну строку результата, а значение агрегата в ней может быть SQL `NULL`. Обычный
сгруппированный запрос с нулём входных строк не образует групп и не возвращает строк; `ROLLUP`, `CUBE`
или `GROUPING SETS` могут вернуть строку общего итога, если включают пустую группировку `()`. Группа из
одних NULL существует, поэтому результат для неё может отличаться от результата на пустом входе.

### `any_value`

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.any_value(x)` | `any_value(x)` |

`any_value` возвращает произвольное значение группы (`anyelement → anyelement`, PostgreSQL 16+), причём
и аргумент, и результат сохраняют собственный тип аргумента (`integer` остаётся `integer`). Это агрегат
`pg_proc` PostgreSQL, а не переносимый `Sql.any_agg`. Поскольку результат полиморфен, nextorm требует
одноколоночную CLR-форму — примитив, строку, дату/время, decimal, `Guid` или массив байтов — и
отклоняет любой другой `T` до генерации SQL; при необходимости проецируйте значение с явным
преобразованием. Существующая группа из одних NULL даёт SQL `NULL`; агрегатный запрос без `GROUP BY`
на пустом входе возвращает одну строку со значением `NULL`.

### Регрессионные суммы (`regr_sxx`, `regr_sxy`, `regr_syy`)

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.regr_sxx(y, x)` | `regr_sxx(y, x)` |
| `SqlFunctions.Postgres.regr_sxy(y, x)` | `regr_sxy(y, x)` |
| `SqlFunctions.Postgres.regr_syy(y, x)` | `regr_syy(y, x)` |

Оба операнда — обобщённые (`TY?`/`TX?`); перегрузки агрегата в PostgreSQL принимают `double precision`,
и результат — `double precision` (`double?`). `regr_sxx` равен
`sum(X^2) - sum(X)^2/N`, `regr_syy` — то же по `Y`, а `regr_sxy` — `sum(X*Y) - sum(X)*sum(Y)/N`. Пара
с NULL-операндом пропускается; группа с единственной не-NULL парой даёт `0` (измерено). Существующая
группа из одних NULL даёт SQL `NULL`; агрегатный запрос без `GROUP BY` на пустом входе возвращает одну
строку со значением `NULL`.

### `xmlagg`

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.xmlagg(x)` | `xmlagg(cast(x as xml))` |

В PostgreSQL есть единственный агрегат `xmlagg(xml) → xml`: `xmlagg(text)` и `xmlagg(integer)` дают
`42883` "function … does not exist" (измерено), поэтому операнд приводится к `xml` и обязан содержать
XML-разметку, которую принимает тип `xml`. Результат — конкатенация документов группы без разделителя,
и Npgsql материализует результат `xml` как `string` (измерено), что и объявляет член. NULL-операнды
пропускаются. Существующая группа из одних NULL даёт SQL `NULL`; агрегатный запрос без `GROUP BY` на
пустом входе возвращает одну строку со значением `NULL`.

### Строгие и уникальные JSON-агрегаты

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.json_agg_strict(x)` | `json_agg_strict(x)` |
| `SqlFunctions.Postgres.jsonb_agg_strict(x)` | `jsonb_agg_strict(x)` |
| `SqlFunctions.Postgres.json_object_agg_unique(k, v)` | `json_object_agg_unique(k, v)` |
| `SqlFunctions.Postgres.json_object_agg_unique_strict(k, v)` | `json_object_agg_unique_strict(k, v)` |

Агрегаты PostgreSQL 16. Две массивные формы игнорируют NULL-значения: существующая группа из одних
NULL даёт `[]` (а не массив null, измерено), а агрегатный запрос без `GROUP BY` на пустом входе
возвращает одну строку со значением SQL `NULL`. Результат `json`/`jsonb` читается как строка.
`json_object_agg_unique` сохраняет NULL-значение как JSON `null`, а `json_object_agg_unique_strict`
отбрасывает пару с NULL-значением; оба поднимают `22030` при дубликате ключа и `22004` при NULL-ключе
(измерено на 17.11), а агрегатный запрос без `GROUP BY` на пустом входе возвращает одну строку со
значением SQL `NULL`.

### Агрегаты SQL/JSON (`json_arrayagg`, `json_objectagg`)

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.json_arrayagg(x)` | `json_arrayagg(x)` |
| `SqlFunctions.Postgres.jsonb_arrayagg(x)` | `json_arrayagg(x returning jsonb)` |
| `SqlFunctions.Postgres.json_objectagg(k, v)` | `json_objectagg(k value v)` |
| `SqlFunctions.Postgres.json_objectagg_unique(k, v)` | `json_objectagg(k value v with unique keys)` |
| `SqlFunctions.Postgres.jsonb_objectagg(k, v)` | `json_objectagg(k value v returning jsonb)` |

Конструкции уровня парсера PostgreSQL 17 без строки в `pg_proc`. `json_arrayagg` по умолчанию работает
как `ABSENT ON NULL`: NULL-значения отбрасываются, существующая группа из одних NULL даёт `[]`, а
агрегатный запрос без `GROUP BY` на пустом входе возвращает одну строку со значением SQL `NULL`.
`json_objectagg` принимает ровно одну пару на вызов (`key value value`; форма из двух пар через
запятую — это `42601`) и по умолчанию работает как `NULL ON NULL`, сохраняя дубликаты ключей, а
`with unique keys` поднимает `22030`; NULL-ключ поднимает `22004`, а агрегатный запрос без `GROUP BY` на
пустом входе возвращает одну строку со значением SQL `NULL`. Ключ не
приводится — сервер сам приводит его к тексту (измерено на целочисленном ключе). `jsonb_arrayagg` и
`jsonb_objectagg` — имена членов для пунктов `RETURNING jsonb`, поскольку функций с такими именами в
PostgreSQL нет. У построителя нет места для внутреннего списка аргументов агрегата, поэтому `ORDER BY …`,
`ABSENT|NULL ON NULL` и `DISTINCT` не экспонируются; написание `DISTINCT` на 17.11 — синтаксическая
ошибка (`42601`, измерено). Любой результат — это `json`/`jsonb`, читаемый как строка.

### `grouping`

| C# | SQL |
|---|---|
| `SqlFunctions.Postgres.grouping(column)` | `grouping(column)` |

Один бит идентичности супер-агрегата текущей строки: `0`, когда строка группирует колонку, и `1`, когда
строка — супер-агрегат, который её агрегировал. Аргумент обязан быть выражением собственного списка
группировки запроса — иначе `42803` — и функция полезна только внутри группировки
`GROUP BY ROLLUP`/`CUBE`/`GROUPING SETS`; в обычном `GROUP BY` она допустима и всегда равна `0`.
`GroupByRollup(...)` в nextorm порождает такую группировку (как и `GroupByCube`/`GroupByGroupingSets`),
поэтому `grouping` можно проецировать рядом с агрегатными колонками. Вызов без аргументов `grouping()` —
синтаксическая ошибка (`42601`), а результат — `integer` (`int?`). Измерено на 17.11. Для каждой строки
возвращается `0` или `1`; случая NULL или пустого входа у неё нет.

## Каталог агрегатов ClickHouse

Остаточный каталог агрегатов ClickHouse типизирован на `ClickHouseFunctions` и диспетчеризуется
`AdvancedAggregateTranslator` через возможность `IClickHouseAggregateRenderer`, существующую только для
ClickHouse (у остальных провайдеров она `null`, поэтому вызов падает до SQL). Параметрические агрегаты
используют грамматику вендора с двумя скобками — параметры accuracy/level/limit идут ведущими
CLR-аргументами, а аргументы-значения образуют вторую пару, — и результат нормализуется к
объявленной CLR-форме (`toInt64`, `toInt32`, `toFloat64` или составное приведение для `Array`/`Tuple`).

| Группа | Члены |
|---|---|
| Статистика | `entropy`, `simple_linear_regression`, `delta_sum`, `delta_sum_timestamp`, `gini`, `skew_pop`, `skew_samp`, `kurt_pop`, `kurt_samp`, `rank_corr`, `contingency`, `cramers_v`, `cramers_v_bias_corrected`, `theils_u`, `welch_t_test`, `mann_whitney_u_test`, `kolmogorov_smirnov_test`, `mean_z_test`, `analysis_of_variance`, `student_t_test`, `student_t_test_one_sample` |
| Квантили | `quantile_tdigest`, `quantile_gk`, `quantile_dd`, `quantile_bfloat16`, `quantile_prometheus_histogram`, `quantiles`, `quantiles_exact`, `quantiles_exact_low`, `quantiles_exact_high`, `quantiles_exact_weighted`, `quantiles_timing`, `quantiles_tdigest`, `quantiles_bfloat16`, `quantiles_dd`, `quantiles_gk`, `quantiles_prometheus_histogram`, `uniq_up_to` |
| Top-K и карты | `approx_top_k`, `approx_top_sum`, `any_heavy`, `max_map`, `min_map` |
| Семейство group-array | `group_array`, `group_array_moving_avg`, `group_array_moving_sum`, `group_array_sample`, `group_array_sorted`, `group_array_last`, `group_array_insert_at`, `group_array_intersect`, `group_concat` |
| Счётчики и суммы | `sum_count`, `sum_kahan`, `histogram`, `sparkbar`, `group_format`, `max_intersections` (+`max_intersections_position`) |
| Выбор строки | `first_value`, `last_value` (агрегатные формы; оконные формы остаются на `CommonFunctions`) |
| Последовательности | `sequence_count`, `sequence_match_events`, `sequence_next_node` |
| Time series | `time_series_group_sum`, `time_series_group_rate_sum`, `time_series_instant_rate_to_grid`, `time_series_rate_to_grid`, `time_series_resample_to_grid_with_staleness`; оконные `exponential_time_decayed_sum`/`_max`/`_count`/`_avg` (дополните `Over(...)`) |

В закреплённой базовой версии 25.8 функции `gini`, `student_t_test_one_sample`, `group_format` и
`quantile_prometheus_histogram` были введены позже 25.8, а `time_series_group_sum` и
`time_series_group_rate_sum` уже удалены. Их оболочки всё равно рендерят имена вендора, поэтому живой
тест ожидает от этого сервера `UNKNOWN_FUNCTION`. Отдельно, `sequence_next_node` требует
`allow_experimental_funnel_functions`, а сеткам time-series нужен
`allow_experimental_time_series_aggregate_functions`. Три члена остаются отклонёнными
(`stochastic_linear_regression`, `stochastic_logistic_regression`,
`exponential_moving_average`: непрозрачные состояния `AggregateFunction`) — см.
[ClickHouse-specific SQL › Неподдерживаемые функции](../guide/provider-specific-sql/clickhouse.md#неподдерживаемые-функции).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`QFN-006`](../features/index.md#qfn-006) | `SqlFunctions.Sql.string_agg` |
