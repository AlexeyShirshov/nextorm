# Оконные функции

> Вычисляйте ранжирование, значения соседних строк и накопительные/оконные агрегаты по секции с помощью
> SQL-предложения `OVER`.

**Предварительные требования:** [Запросы и проекции](../engine/index.md) · [Группировка и агрегаты](05-grouping-and-aggregates.md) · [Сортировка и постраничная навигация](06-sorting-and-paging.md)

## Обзор

Оконные функции из [`SqlFunctions.Sql`](xref:NextORM.Core.SqlFunctions.Sql) вычисляют значение
для каждой строки в секции, не сворачивая строки в один результат агрегирования.

Каждый вызов возвращает маркер [`WindowFunction<T>`](xref:NextORM.Core.WindowFunction`1). Вызовите
`.Over(...)`, чтобы задать окно. Посетитель выражений преобразует маркер в SQL, а сам маркер не
выполняется.

В выражении запроса маркер имеет тип результата функции: `int` для
`row_number`/`rank`/`dense_rank`/`ntile`, `double` для `percent_rank`/`cume_dist` и `T?` для
функций значений и агрегатов.

[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame))
без аргументов генерирует пустую спецификацию (`over ()`). Чтобы задать только сортировку,
используйте перегрузку [`WindowOrder`](xref:NextORM.Core.WindowOrder), например
`Over(SqlFunctions.Sql.asc(() => e.Id))`. Деревья выражений C# не допускают именованные аргументы,
пропускающие предшествующий необязательный параметр, поэтому `Over(orderBy: ...)` в этом случае
не подходит. Вызовы `SqlFunctions.Sql.asc(expression)` и `SqlFunctions.Sql.desc(expression)`
возвращают [`WindowOrder`](xref:NextORM.Core.WindowOrder): ключ сортировки и направление
[`OrderDirection`](xref:NextORM.Core.OrderDirection).

Вызов оконной функции без
[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame))
— ошибка. Посетитель бросает `NotSupportedException` и упоминает `Over` в сообщении.

## Номер строки по секции

Чтобы пронумеровать строки внутри секции, передайте ключ секции и ключ сортировки в `.Over(...)`:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        rn = SqlFunctions.Sql.row_number().Over(partitionBy: () => e.Int, orderBy: () => e.Id)
    })
    .OrderBy(1, OrderDirection.Asc)
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id) as 'rn'
 from complex_entity
```

Таблицы `Вывод:` ниже показывают строки, которые возвращает каждый пример на сид-данных интеграционных тестов (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Вывод:

| Id | rn |
|----|----|
| 1 | 1 |
| 2 | 1 |
| 3 | 2 |

В заполненной `complex_entity` есть секция `nullableint` из одной строки (`id` 1) и секция из двух строк
(`id` 2, 3), поэтому `rn` равно 1, 1, 2.

## Функции

В таблице перечислены доступные функции и соответствующий им SQL:

| Функция | Вызов [`Sql`](xref:NextORM.Core.SqlFunctions.Sql) | Генерируемый SQL |
|---|---|---|
| Номер строки | `row_number()` | `row_number()` |
| Ранг (с пропусками) | `rank()` | `rank()` |
| Плотный ранг | `dense_rank()` | `dense_rank()` |
| Относительный ранг | `percent_rank()` | `percent_rank()` |
| Накопленное распределение | `cume_dist()` | `cume_dist()` |
| Интерполированный квантиль | `percentile_cont(fraction, property)` | `percentile_cont(f) within group (order by expr) over (...)` |
| Дискретный квантиль | `percentile_disc(fraction, property)` | `percentile_disc(f) within group (order by expr) over (...)` |
| Медиана (аналитическая) | `SqlFunctions.SqlServer.median(property)` / `SqlFunctions.MySql.median(property)` | `percentile_cont(0.5) within group (order by expr) over (...)` |
| Сегменты (бакеты) | `ntile(buckets)` | `ntile(n)` |
| Предыдущее значение | `lag(property[, offset[, defaultValue]])` | `lag(expr, offset[, default])` |
| Следующее значение | `lead(property[, offset[, defaultValue]])` | `lead(expr, offset[, default])` |
| Предыдущее значение в рамке (ClickHouse) | `SqlFunctions.ClickHouse.lag_in_frame(property[, offset[, defaultValue]])` | `lagInFrame(expr, offset[, default])` |
| Следующее значение в рамке (ClickHouse) | `SqlFunctions.ClickHouse.lead_in_frame(property[, offset[, defaultValue]])` | `leadInFrame(expr, offset[, default])` |
| Первое в рамке | `first_value(property)` | `first_value(expr)` |
| Последнее в рамке | `last_value(property)` | `last_value(expr)` |
| N-е в рамке | `nth_value(property, n)` | `nth_value(expr, n)` |
| Оконная сумма | `sum_over(property)` | `sum(expr)` |
| Оконное среднее | `avg_over(property)` | `avg(expr)` |
| Оконный минимум | `min_over(property)` | `min(expr)` |
| Оконный максимум | `max_over(property)` | `max(expr)` |
| Оконное количество | `count_over()` / `count_over(property)` | `count(*)` / `count(expr)` |

Варианты агрегатов имеют суффикс `_over`, чтобы не конфликтовать со скалярными агрегатами `sum`, `avg`,
`min`, `max` и `count`, используемыми с [`GroupBy`](xref:NextORM.Core.EntityBuilder`1.GroupBy``1(System.Linq.Expressions.Expression{System.Func{`0,``0}})).

## Rank, dense rank и `asc`/`desc`

`rank()` оставляет пропуск после совпадения, `dense_rank()` — нет. Здесь обе используют перегрузку
[`WindowOrder`](xref:NextORM.Core.WindowOrder):

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.rank().Over(SqlFunctions.Sql.asc(() => e.Id)),
        dr = SqlFunctions.Sql.dense_rank().Over(SqlFunctions.Sql.asc(() => e.Id))
    })
    .ToList();
```

```sql
select id, rank() over (order by id) as 'r', dense_rank() over (order by id) as 'dr'
 from complex_entity
```

Убывающий ключ записывается через `SqlFunctions.Sql.desc`. Когда нужно несколько ключей (или смесь направлений),
используйте перегрузку `WindowOrder[]`; секции передаются через перегрузку с массивом:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.row_number().Over(
            partitionBy: new Expression<Func<object?>>[] { () => e.Int },
            orderBy: new[] { SqlFunctions.Sql.desc(() => e.Id) })
    })
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id desc) as 'r'
 from complex_entity
```

Для **одной** секции и **одного** ключа сортировки массивы не нужны: передайте выражение секции и
`WindowOrder` напрямую первыми двумя аргументами, а рамку — необязательным третьим. Генерируемый SQL
совпадает с формой с массивом из одного элемента выше:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        r = SqlFunctions.Sql.row_number().Over(
            () => e.Int,
            SqlFunctions.Sql.desc(() => e.Id)),
        running = SqlFunctions.Sql.sum_over(e.Id).Over(
            () => e.Int,
            SqlFunctions.Sql.asc(() => e.Id),
            frame: WindowFrame.RowsUnboundedPrecedingToCurrentRow)
    })
    .ToList();
```

```sql
select id, row_number() over (partition by nullableint order by id desc) as 'r', sum(id) over (partition by nullableint order by id rows between unbounded preceding and current row) as 'running'
 from complex_entity
```

## `lag` и `lead` со смещением и значением по умолчанию

`lag`/`lead` принимают необязательное смещение и значение по умолчанию. Значение по умолчанию заполняет
только **отсутствующую строку** на границе; значение `null` в существующей строке возвращается без
изменений:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        prev = SqlFunctions.Sql.lag(e.Id, 1, 0L).Over(SqlFunctions.Sql.asc(() => e.Id)),
        next = SqlFunctions.Sql.lead(e.Int, 2, 0).Over(SqlFunctions.Sql.asc(() => e.Id))
    })
    .ToList();
```

```sql
select id, lag(id, 1, 0) over (order by id) as 'prev', lead(nullableint, 2, 0) over (order by id) as 'next'
 from complex_entity
```

### `lagInFrame` / `leadInFrame` (ClickHouse)

[`lagInFrame`](xref:NextORM.Core.ClickHouseFunctions.lag_in_frame``1(``0))/[`leadInFrame`](xref:NextORM.Core.ClickHouseFunctions.lead_in_frame``1(``0)) в ClickHouse — аналоги `lag`/`lead`,
учитывающие фрейм; они доступны как `SqlFunctions.ClickHouse.lag_in_frame`/`lead_in_frame`
([`SupportsInFrameWindowFunctions`](xref:NextORM.Core.ISqlDialect.SupportsInFrameWindowFunctions)). Обычные
`lag`/`lead` смотрят на весь партишен и на ClickHouse отвергают явный фрейм с `BAD_ARGUMENTS`;
frame-варианты вычисляются внутри упорядоченного фрейма, поэтому частичный фрейм может дать значение по
умолчанию там, где стандартная функция вернула бы строку партишена:

```csharp
var startingFrame = WindowFrame.Rows(WindowFrameBound.CurrentRow, WindowFrameBound.Following(1));

var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        prev = SqlFunctions.Sql.lag(e.Id, 1, 0L).Over(SqlFunctions.Sql.asc(() => e.Id)),
        prevInFrame = SqlFunctions.ClickHouse.lag_in_frame(e.Id, 1, 0L)
            .Over(SqlFunctions.Sql.asc(() => e.Id), startingFrame)
    })
    .ToList();
```

```sql
-- ClickHouse: во фрейме [current row, 1 following] нет предшествующей строки, поэтому prevInFrame всегда 0
select id,
       lag(id, 1, 0) over (order by id) as `prev`,
       lagInFrame(id, 1, 0) over (order by id rows between current row and 1 following) as `prevInFrame`
 from complex_entity
```

## Оконные агрегаты

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        total = SqlFunctions.Sql.sum_over(e.Id).Over(partitionBy: () => e.Int),
        n = SqlFunctions.Sql.count_over().Over(partitionBy: () => e.Int)
    })
    .ToList();
```

```sql
select id, sum(id) over (partition by nullableint) as 'total', count(*) over (partition by nullableint) as 'n'
 from complex_entity
```

`avg_over` наследует контракт группового `avg`: целочисленное свойство даёт `double?`, а SQL Server
расширяет аргумент внутри агрегата (`avg(cast(id as float)) over (...)`); остальные диалекты
сохраняют нативный аргумент — ровно как описано в разделе
[типы результата и аргументы AVG](05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg).
Поэтому накопительное среднее никогда не теряет дробную часть:

```csharp
var rows = dataSession.From<ISimpleEntity>()
    .Select(e => new
    {
        e.Id,
        runningAvg = SqlFunctions.Sql.avg_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.RowsUnboundedPrecedingToCurrentRow)
    })
    .ToList();
```

```sql
select id, avg(id) over (order by id rows between unbounded preceding and current row) as 'runningAvg'
 from simple_entity
```

Вывод для строк с `id` 1, 2, 3 (`[1, 2, 3]`):

| Id | runningAvg |
|----|----|
| 1 | 1 |
| 2 | 1.5 |
| 3 | 2 |

## Рамки (frames)

Рамка ограничивает строки, которые видит агрегат. [`WindowFrame`](xref:NextORM.Core.WindowFrame) имеет фабричные методы для обеих
единиц рамки SQL, а [`WindowFrameBound`](xref:NextORM.Core.WindowFrameBound) — границы:

| Фабрика | Генерирует |
|---|---|
| [`Rows`](xref:NextORM.Core.WindowFrame.Rows(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `rows between <start> and <end>` |
| [`Range`](xref:NextORM.Core.WindowFrame.Range(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `range between <start> and <end>` |
| [`Groups`](xref:NextORM.Core.WindowFrame.Groups(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `groups between <start> and <end>` (группы-ровесники) |
| [`Rows`](xref:NextORM.Core.WindowFrame.Rows(NextORM.Core.WindowFrameBound,NextORM.Core.WindowFrameBound)) | `rows between <preceding> preceding and <following> following` |
| [`RowsUnboundedPrecedingToCurrentRow`](xref:NextORM.Core.WindowFrame.RowsUnboundedPrecedingToCurrentRow) | `rows between unbounded preceding and current row` |
| [`RangeUnboundedPrecedingToCurrentRow`](xref:NextORM.Core.WindowFrame.RangeUnboundedPrecedingToCurrentRow) | `range between unbounded preceding and current row` |

| Граница | Генерирует |
|---|---|
| [`UnboundedPreceding`](xref:NextORM.Core.WindowFrameBound.UnboundedPreceding) | `unbounded preceding` |
| [`Preceding`](xref:NextORM.Core.WindowFrameBound.Preceding(System.Int32)) | `<n> preceding` |
| [`CurrentRow`](xref:NextORM.Core.WindowFrameBound.CurrentRow) | `current row` |
| [`Following`](xref:NextORM.Core.WindowFrameBound.Following(System.Int32)) | `<n> following` |
| [`UnboundedFollowing`](xref:NextORM.Core.WindowFrameBound.UnboundedFollowing) | `unbounded following` |

Агрегат с накопительной рамкой и скользящее окно:

```csharp
var rows = dataSession.From<IComplexEntity>()
    .Select(e => new
    {
        e.Id,
        running = SqlFunctions.Sql.sum_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.RowsUnboundedPrecedingToCurrentRow),
        sliding = SqlFunctions.Sql.sum_over(e.Id).Over(
            SqlFunctions.Sql.asc(() => e.Id),
            WindowFrame.Rows(1, 1))
    })
    .ToList();
```

```sql
select id, sum(id) over (order by id rows between unbounded preceding and current row) as 'running', sum(id) over (order by id rows between 1 preceding and 1 following) as 'sliding'
 from complex_entity
```

Рамка может исключать строки вокруг текущей через
[`WindowFrame.WithExclusion`](xref:NextORM.Core.WindowFrame.WithExclusion(NextORM.Core.WindowFrameExclusion)) и
[`WindowFrameExclusion`](xref:NextORM.Core.WindowFrameExclusion):

| Исключение | Генерирует |
|---|---|
| [`NoOthers`](xref:NextORM.Core.WindowFrameExclusion.NoOthers) | `exclude no others` (по умолчанию) |
| [`CurrentRow`](xref:NextORM.Core.WindowFrameExclusion.CurrentRow) | `exclude current row` |
| [`Group`](xref:NextORM.Core.WindowFrameExclusion.Group) | `exclude group` (текущая строка и её ровесники) |
| [`Ties`](xref:NextORM.Core.WindowFrameExclusion.Ties) | `exclude ties` (только ровесники) |

## Именованные окна

Спецификацию окна можно объявить один раз на запросе и переиспользовать несколькими оконными
функциями — генерируется один SQL-`WINDOW`-клауза. Объявите её через
`EntityBuilder<TEntity>.Window(name, partitionBy, orderBy, frame)` и ссылайтесь через
`Over("name")`; ключи `ORDER BY` строятся хелперами `Asc`/`Desc` у builder'а.

```csharp
var e = dataSession.From<IComplexEntity>();

var rows = e
    .Window("w", partitionBy: [x => x.Int], orderBy: [e.Asc(x => x.Id)])
    .Select(x => new
    {
        x.Id,
        rn = SqlFunctions.Sql.row_number().Over("w"),
        total = SqlFunctions.Sql.sum_over(x.Id).Over("w")
    })
    .ToList();
```

```sql
select id, row_number() over w as 'rn', sum(id) over w as 'total'
 from complex_entity window w as (partition by nullableint order by id)
```

Имя должно быть обычным SQL-идентификатором. Повтор имени на одном запросе, недопустимое имя или
`Window` перед последующим `Join` отклоняются. NextORM включает именованные окна для PostgreSQL,
MySQL, MariaDB, ClickHouse и SQLite ([`SupportsNamedWindows`](xref:NextORM.Core.ISqlDialect.SupportsNamedWindows)).
Провайдеры SQL Server и libSQL отклоняют именованные окна с `NotSupportedException`.

## Обработка NULL в оконных функциях PostgreSQL 19

Вызывайте `IgnoreNulls()` или `RespectNulls()` перед `Over(...)` для `lag`,
`lead`, `first_value`, `last_value` или `nth_value`. `IgnoreNulls()` пропускает
значения NULL, а `RespectNulls()` учитывает их. Без модификатора SQL и поведение
сервера не меняются.

```csharp
var inline = e.Select(x =>
    SqlFunctions.Sql.lag(x.Int).IgnoreNulls().Over(SqlFunctions.Sql.asc(() => x.Id)));
var named = e.Window("w", orderBy: [e.Asc(x => x.Id)]).Select(x =>
    SqlFunctions.Sql.lag(x.Int).RespectNulls().Over("w"));
```

Укажите версию сервера при настройке `PostgresDataSession`, например
`new Version(19, 0)` для PostgreSQL 19.0. Явные модификаторы отклоняются для
старых версий PostgreSQL, без указанной версии и у других провайдеров.

## Различия между провайдерами

Оконные функции соответствуют ANSI, и каждый SQL-провайдер, поддерживаемый nextorm, поддерживает
единицы рамки `ROWS` и `RANGE`, поэтому большая часть SQL одинакова, за исключением заключения в
кавычки идентификаторов (одинарные кавычки, квадратные скобки или двойные кавычки для псевдонима; см.
[Обзор провайдеров](../connecting-providers/overview.md)). Пару `percent_rank()`/`cume_dist()` поддерживают все
провайдеры ([`SupportsPercentRankCumeDist`](xref:NextORM.Core.ISqlDialect.SupportsPercentRankCumeDist)).
Единственная непереносимая value-функция — `nth_value`: в SQL Server нет `NTH_VALUE`, поэтому
[`SupportsNthValue`](xref:NextORM.Core.ISqlDialect.SupportsNthValue) заставляет его отклонять вызов
через `NotSupportedException`, тогда как PostgreSQL, MySQL/MariaDB, SQLite и ClickHouse рендерят
`nth_value(expr, n)`.

Новые возможности гейтятся по отдельности:

- **Именованные окна** ([`SupportsNamedWindows`](xref:NextORM.Core.ISqlDialect.SupportsNamedWindows)) —
  см. [`QCC-017` в матрице фичей](../features/feature-matrix.md#qcc-017).
- **Единица рамки `GROUPS`** ([`SupportsWindowFrameGroups`](xref:NextORM.Core.ISqlDialect.SupportsWindowFrameGroups)) —
  PostgreSQL (11+), ClickHouse и SQLite (3.28+); SQL Server, MySQL и MariaDB её отклоняют.
- **`EXCLUDE` рамки** ([`SupportsWindowFrameExclusion`](xref:NextORM.Core.ISqlDialect.SupportsWindowFrameExclusion)) —
  PostgreSQL и SQLite; SQL Server, MySQL, MariaDB и ClickHouse её отклоняют.

Второе исключение — оконные квантили: `percentile_cont`/`percentile_disc` непереносимы как оконные
функции. SQL Server и MariaDB рендерят их как
`percentile_cont(f) within group (order by x) over (...)` под флагом
[`SupportsPercentileWindow`](xref:NextORM.Core.ISqlDialect.SupportsPercentileWindow); PostgreSQL выражает
квантили упорядоченным **агрегатом**
([`SqlFunctions.Postgres.percentile_cont`](xref:NextORM.Core.PostgresFunctions.percentile_cont``1(System.Double,System.Linq.Expressions.Expression{System.Func{``0}}))), а
MySQL, SQLite и ClickHouse отклоняют оконную форму через `NotSupportedException`.

У медианы нет собственного написания ни в SQL Server, ни в MariaDB: `SqlFunctions.SqlServer.median(value)` и
`SqlFunctions.MySql.median(value)` — та же аналитическая композиция с фиксированной дробью `0.5`
(`percentile_cont(0.5) within group (order by value) over (...)`), поэтому вызов обязательно завершается
[`Over`](xref:NextORM.Core.WindowFunction`1.Over(NextORM.Core.WindowOrder,NextORM.Core.WindowFrame)), как и оконные квантили.
Это **аналитические**, а не агрегатные формы: они сохраняют одну строку на входную строку, тогда как агрегат
сворачивает каждую группу в одну строку. Поддерживается только окно с одним `partition by` (`.Over(partitionBy: ...)`
или пустое `over ()`); оконный `ORDER BY` или рамка отклоняются, потому что порядок берётся из аргумента-значения.
Дробь `percentile_cont`/`percentile_disc` — это `double` в `[0, 1]`, а не проценты; она должна быть конечной и
не зависящей от строки (литерал или захваченная переменная), а зависящая от строки дробь отклоняется при
генерации SQL. Упорядоченные агрегаты PostgreSQL никогда не принимают `OVER`, а общий член
`percentile(fraction, value)` отклоняется всеми провайдерами — он никогда не является псевдонимом
непрерывной формы.

| Провайдер | Поведение |
|---|---|
| SQLite | Полная поддержка `OVER`, именованные окна, `GROUPS` и `EXCLUDE`; псевдонимы столбцов в одинарных кавычках (`as 'rn'`). |
| libSQL | Полная поддержка `OVER`, именованные окна, `GROUPS` и `EXCLUDE`; псевдонимы столбцов в одинарных кавычках (`as 'rn'`). |
| SQL Server | Полная поддержка `OVER`; нет именованных окон, `GROUPS`, `EXCLUDE` и `nth_value`; псевдонимы в квадратных скобках (`as [rn]`). |
| PostgreSQL | Полная поддержка `OVER`, именованные окна, `GROUPS` (11+) и `EXCLUDE`; псевдонимы в двойных кавычках (`as "rn"`). |
| MySQL | Поддержка `OVER` и именованных окон; нет `GROUPS`, нет `EXCLUDE`; псевдонимы столбцов в обратных кавычках (`` as `rn` ``). |
| MariaDB | Поддержка `OVER` и именованных окон; нет `GROUPS`, нет `EXCLUDE`; псевдонимы в обратных кавычках. |
| ClickHouse | Поддержка `OVER`, именованных окон и `GROUPS`; нет `EXCLUDE`; псевдонимы в обратных кавычках. |
| In-memory | Не применимо: оконные функции рендерятся SQL-диалектами и не являются частью провайдера in-memory. |

## Позиционная нумерация

`Index()` превращает упорядоченный источник в нумерованную последовательность: каждая строка
получает свою 1-based позицию в итоговом порядке источника. `SelectIndexed`/`WhereIndexed` отдают
эту позицию в проекцию или предикат; движок рендерит её как `row_number() over (order by ...)` по
производному источнику.

```csharp
var numbered = session.From<Invoice>().OrderBy(i => i.DueDate).Index().ToList();
// numbered[0].Item — первый счёт; numbered[0].Index == 1

// Пагинация до нумерации: страница и есть логическая последовательность, поэтому она
// перенумеровывается с 1.
var pageFirst = session.From<Invoice>().OrderBy(i => i.DueDate).Page(3, 2)
    .SelectIndexed((i, position) => new { i.Id, Position = position }).ToList();
// ids 3,4,5 -> позиции 1,2,3

// Пагинация после нумерации: позиции остаются позициями полной упорядоченной последовательности.
var pageLast = session.From<Invoice>().OrderBy(i => i.DueDate).Index().Page(3, 2).ToList();
// ids 3,4,5 -> позиции 3,4,5
```

Точка нумерации — место оператора в логической последовательности, которую написал вызывающий:
`OrderBy` должен быть уже применён, а `Skip`/`Take` или операция над множествами, применённые до
нумерации, входят в нумерованную последовательность, поэтому пагинация перед `Index()` нумерует
страницу с 1. Пагинация после нумерации сохраняет назначенные позиции.

Операции над множествами подчиняются тому же правилу размещения: результат whole-element
операции над множествами, упорядоченный до шага нумерации, является нумерованной
последовательностью и нумеруется целиком; проверенный случай —
`left.Union(right).OrderBy(...).Index()`. Движок нумерации не добавляет собственной поддержки
операций над множествами: форма команды, всё ещё несущая операцию над множествами на границе
команды нумерации, отклоняется типизированным `NotSupportedException` с причиной, как и остальные
неподдерживаемые формы ниже. Не выводите произвольную композицию операций над множествами из
случая union.

Пустой источник не даёт строк; первая строка непустого источника всегда имеет позицию 1.
Неупорядоченный источник отклоняется с `NotSupportedException`: без `ORDER BY` у строки нет
определённой позиции. Шаг
доступен на fluent-билдере и на сущностном `QueryCommand`. Провайдер in-memory не поддерживается, а
формы, которые производный источник не может выразить (группировка, соединения, `DISTINCT`, явное
размещение NULL или строковое сравнение в ключе сортировки), отклоняются с причиной.

Нативный LINQ-провайдер отображает индексированные `Queryable.Select`, `Queryable.Where` и
`Queryable.Index()` на шаг движка. Операторы CLR 0-based, поэтому провайдер сообщает
`enginePosition - 1`: `Index()` возвращает кортеж `(int Index, T Item)` с 0-based индексом, а
индексированные перегрузки получают 0-based `i`.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`QCC-016`](../features/index.md#qcc-016) | `ROW_NUMBER()` с условием окна в `OVER` |
| [`QCC-017`](../features/index.md#qcc-017) | Именованные окна (`WINDOW`) |

## См. также

* [Группировка и агрегаты](05-grouping-and-aggregates.md) — скалярные агрегаты, которые затеняют варианты `_over`.
* [Сортировка и постраничная навигация](06-sorting-and-paging.md) — сортировка внешнего запроса, выбирающего столбцы окна.
* [Обзор провайдеров](../connecting-providers/overview.md) — кавычки для псевдонимов и флаги возможностей провайдеров.

---

Source: `src/nextorm.core/Query/Windows/WindowFunctions.cs` ([`WindowFunction<T>`](xref:NextORM.Core.WindowFunction`1), [`WindowOrder`](xref:NextORM.Core.WindowOrder), frame enums, [`WindowFrameBound`](xref:NextORM.Core.WindowFrameBound), [`WindowFrame`](xref:NextORM.Core.WindowFrame)); `src/nextorm.core/Query/Windows/WindowDefinition.cs` ([`WindowDefinition`](xref:NextORM.Core.WindowDefinition), [`NamedWindowOrderKey`](xref:NextORM.Core.NamedWindowOrderKey)); `src/nextorm.core/Query/SqlFunctions/SqlFunctions.cs` (`asc`/`desc`, functions);
`src/nextorm.core/Visitors/Windows/WindowFunctionTranslator.cs`, `src/nextorm.core/Visitors/Windows/WindowSql.cs`;
`tests/nextorm.integration.tests/CommonTestSuite/Queries/Rows/CommonTestSuite.Window.cs`, `tests/nextorm.integration.tests/Postgres/PostgresSpecificTests.cs` (named windows/`GROUPS`/`EXCLUDE`);
`tests/nextorm.core.tests/SqlRendering/WindowFunctionMarkerTests.cs`;
generated SQL: `tests/nextorm.postgres.tests/SqlGeneration/SqlGenerationTests.cs`, `tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs`.
