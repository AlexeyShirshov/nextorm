# Провайдер SQLite

> Используйте `nextorm.sqlite` для файловой базы данных или базы в памяти. Провайдер формирует SQL с параметрами `$name`, постраничной выборкой `limit`/`offset`, `ifnull` и частями даты `strftime`, а также регистрирует пользовательские агрегаты `stdev`/`var`.

**Перед началом:** [Обзор провайдеров](overview.md) · [Быстрый старт](../getting-started/02-quickstart.md)

## Регистрация провайдера

Выберите перегрузку со строкой подключения, если контекст должен сам создать соединение и владеть
им. Передайте существующий `DbConnection`, если им владеет приложение. В первом примере используется
путь к файлу; в сборках `DEBUG` `UseSqliteSession(string)` также проверяет, что файл существует:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

var builder = new DataSessionBuilder().UseSqliteSession("app.db");
using var session = builder.CreateDataSession();
```

Чтобы повторно использовать соединение, которым владеет вызывающий код, передайте его явно:

```csharp
using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
var builder = new DataSessionBuilder().UseSqliteSession(connection);
using var session = builder.CreateDataSession();
```

Можно также создать контекст напрямую:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

using IDataSession session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());
```

## Обзор

[`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession) (`src/nextorm.sqlite/SqliteDataSession.cs`) оборачивает `Microsoft.Data.Sqlite`. Он создаёт
`SqliteConnection` из строки подключения, регистрирует пользовательские агрегатные функции на каждом
соединении, которое создаёт, и возвращает [`Instance`](xref:NextORM.Sqlite.SqliteDialect.Instance) из своего свойства `Dialect`.

[`SqliteDialect`](xref:NextORM.Sqlite.SqliteDialect) (`src/nextorm.sqlite/SqliteDialect.cs`) — это диалект:

- маркер параметра `$name`;
- конкатенация строк с помощью `||`;
- [`MakeCoalesce`](xref:NextORM.Core.ISqlDialect.MakeCoalesce(System.String,System.String)) формирует `ifnull(a, b)`;
- [`MakeNow`](xref:NextORM.Core.ISqlDialect.MakeNow(System.Boolean)) формирует `datetime('now')` и для локального, и для UTC (`SQLite has no now()`);
- части даты используют `cast(strftime(...) as integer)` для `year`/`month`/`day`/`hour`/`minute`/`second`
  и `dayofyear` (`%j`), с откатом к ANSI `extract(part from value)` для всего остального;
- `Math.Log` отображается на `ln(...)` (в SQLite `log()` — это логарифм по основанию 10);
- разбиение на страницы — `limit n` / `limit n offset m`; offset без limit становится `limit -1 offset m`.

## Пользовательские агрегатные функции

В Microsoft.Data.Sqlite нет авторегистрации на основе атрибутов, поэтому основная библиотека регистрирует свои пользовательские
агрегаты явно и один раз на соединение
(`src/nextorm.sqlite/SQLiteFunctions.cs`, вызывается из [`OnConnectionCreated`](xref:NextORM.Sqlite.SqliteDataSession.OnConnectionCreated(System.Data.Common.DbConnection))):

| Функция | Значение |
|---|---|
| `stdev` | выборочное стандартное отклонение (n−1) |
| `stdevp` | генеральное стандартное отклонение (n) |
| `var` | выборочная дисперсия (n−1) |
| `varp` | генеральная дисперсия (n) |

Все четыре используют один `VarianceAccumulator`; вариант возвращает `null`, когда непустых строк слишком мало
(меньше 2 для выборочного варианта, меньше 1 для генерального). Поскольку функции
уже названы `stdev`/`var`, SQLite не выполняет переименование агрегатов.

Это обещание null сохраняется и на границе CLR: четыре терминала на сущности и формы фасада
`Sql.stdev*`/`Sql.var*` возвращают `T?`, поэтому `null` из аккумулятора доходит до вызывающего как
`null`, а не бросает исключение на non-nullable `double`. Генеральный результат по одной строке
по-прежнему `0.0`, а дубликаты, свёрнутые `DISTINCT`, подчиняются тому же правилу кардинальности,
что и обычные формы.

```csharp
var stddev = session.From<IComplexEntity>()
    .Select(x => SqlFunctions.Sql.stdev((double)x.Id))
    .First();
```

```sql
select stdev(cast(id as double precision))
 from complex_entity
```

## Части даты, coalesce и `LIKE`

```csharp
var query = session.From<IComplexEntity>()
    .Select(x => new
    {
        Year = x.Datetime!.Value.Year,
        Fallback = x.String ?? "",
    });
```

```sql
select cast(strftime('%Y', dt) as integer) as 'Year', ifnull(somestring, '') as 'Fallback'
 from complex_entity
```

`SqlFunctions.Sql.like(column, pattern)` и `SqlFunctions.Sql.like(column, pattern, escapeChar)` формируют предикат
`like`; строковые методы (`Contains`, `StartsWith`, `EndsWith`) преобразуются в `like` с
соответствующими подстановочными знаками.

## Разбиение на страницы

```csharp
session.From<IComplexEntity>().Page(5, 10).Select(x => x.Id);   // limit 5 offset 10
session.From<IComplexEntity>().Offset(10).Select(x => x.Id);    // limit -1 offset 10
```

```sql
select id
 from complex_entity limit 5 offset 10
select id
 from complex_entity limit -1 offset 10
```

В SQLite нет `OFFSET` без `LIMIT`, поэтому запрос только с offset выдаёт сигнальное значение `limit -1`.

## Функции, специфичные для SQLite

`SqlFunctions.Sqlite` содержит специфичные для SQLite функции: функции ядра, JSON1, агрегаты,
функции дат, математическое расширение и полнотекстовый поиск FTS3/FTS4/FTS5. `json_each`/`json_tree`
и поиск FTS5 доступны как табличные функции. Другие провайдеры отклоняют вызов этих функций
с `NotSupportedException`.

```csharp
session.From<IComplexEntity>()
    .Select(x => new
    {
        Json = SqlFunctions.Sqlite.json_extract<string>(x.String, "$.name"),
        Kind = SqlFunctions.Sqlite.@typeof(x.String),
        Total = SqlFunctions.Sqlite.total(x.NullableInt),
        Pi = SqlFunctions.Sql.pi()
    });
```

Поставляемый агрегат — `total(value)`: он возвращает `double` и никогда не возвращает null, поэтому
пустая группа или группа из одних null даёт `0.0`.

### Полнотекстовый поиск (FTS3/FTS4/FTS5)

Функции FTS выполняют поиск по виртуальной таблице. Отдельный SQLite-построитель
`IDataSession.CreateSqliteFts5CommandBuilder(tableName)` возвращает `SqliteFts5CommandBuilder` для её
обслуживания; nextorm не создаёт саму таблицу. Запросы доступны, только если сборка SQLite содержит
соответствующий модуль; поставляемая сборка включает `fts3`, `fts4` и `fts5`. Функции запросов FTS
находятся в `SqlFunctions.Sqlite`, а команды обслуживания — в отдельном построителе.
Эти функции не связаны с общими для провайдеров предикатами `SqlFunctions.Sql.contains`/`freetext`: в SQLite
свойство [`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText) равно `false`, поэтому
эти предикаты вызывают `NotSupportedException`. Функции FTS доступны только для SQL; провайдер в памяти
также вызывает `NotSupportedException`.

| C# | SQLite | Модуль |
|---|---|---|
| `Match(tableOrColumn, query)` | `tableOrColumn MATCH query` | FTS3/4/5 |
| `MatchTable<TEntity>(table, query)` | `table(query)` как источник `FROM` | FTS5 |
| `FTS5bm25(table)` / `FTS5bm25(table, weights…)` | `bm25(table[, weights…])` | FTS5 |
| `Highlight(table, columnIndex, startMatch, endMatch)` | `highlight(...)` | FTS5 |
| `Snippet(table, columnIndex, startMatch, endMatch, ellipses, tokens)` | `snippet(...)` | FTS5 |
| `Rank(table)` | `table.rank` (скрытая колонка) | FTS5 |
| `Rank(matchInfo)` | `rank(matchInfo)` (нужна UDF `rank`) | FTS3/4 |
| `RowId(table)` | `table.rowid` (скрытая колонка) | FTS3/4 |
| `FTS3Offsets(table)` | `offsets(table)` | FTS3/4 |
| `FTS3MatchInfo(table[, format])` | `matchinfo(table[, format])` | FTS3/4 |
| `FTS3Snippet(table, …)` | `snippet(table, …)` | FTS3/4 |

Первый аргумент вспомогательных функций (и имя таблицы в `Match`) — **доверенная константа**
имя таблицы; оно подставляется как quoted-идентификатор, поэтому никогда не строите его из
пользовательского ввода. `query` FTS привязывается как параметр, когда это значение времени выполнения, и подставляется
литералом, когда оно константно.

```csharp
var query = "hello";

var rows = session.From<Article>()
    .Where(x => SqlFunctions.Sqlite.Match("article_fts", query))
    .OrderBy(x => x.RowId)
    .Select(x => new
    {
        x.RowId,
        x.Title,
        Score = SqlFunctions.Sqlite.FTS5bm25("article_fts"),
        Preview = SqlFunctions.Sqlite.Snippet("article_fts", 1, "[", "]", "...", 8)
    })
    .ToList();
```

```sql
select rowid, title, bm25("article_fts") as 'Score',
       snippet("article_fts", 1, '[', ']', '...', 8) as 'Preview'
 from article_fts
where "article_fts" match $query
order by rowid
```

У FTS5 есть также табличная форма `FROM` — `MatchTable`, которая композируется как любой другой
источник (`From(() => ...)`):

```csharp
var rows = session
    .From(() => SqlFunctions.Sqlite.MatchTable<Article>("article_fts", query))
    .OrderBy(x => x.RowId)
    .Select(x => new { x.RowId, x.Title })
    .ToList();
```

```sql
select rowid, title
 from "article_fts"($query) order by rowid
```

У FTS3/4 нет встроенного `rank`: SQLite разрешает `rank(matchinfo(...))` через **зарегистрированную
на соединении SQL UDF** с именем `rank`, которую провайдер не регистрирует. Зарегистрируйте её на
каждом соединении, иначе запрос упадёт при выполнении с `SQLite Error 1: no such function: rank`:

```csharp
using Microsoft.Data.Sqlite;

using var connection = new SqliteConnection("Data Source=app.db");
connection.CreateFunction<byte[]?, long>("rank", static matchInfo =>
{
    // Оцените blob matchinfo() (см. документацию SQLite по matchinfo); здесь просто сумма байт.
    long score = 0;
    if (matchInfo is not null)
        foreach (var b in matchInfo)
            score += b;
    return score;
});
```

```csharp
var scores = session.From<Article>()
    .Where(x => SqlFunctions.Sqlite.Match("article_fts", "hello"))
    .Select(x => new
    {
        x.RowId,
        Score = SqlFunctions.Sqlite.Rank(SqlFunctions.Sqlite.FTS3MatchInfo("article_fts"))
    })
    .ToList();
```

Создайте и заполните виртуальную таблицу FTS сырым SQL: nextorm не выполняет эти шаги. Для обслуживания
FTS5 используйте SQLite-построитель команд `IDataSession.CreateSqliteFts5CommandBuilder(string tableName)`:

| Операция | SQL-форма | Примечание |
|---|---|---|
| `AutoMerge(value)` | `('automerge', value)` | `value` — 0..16; другие значения бросают |
| `CrisisMerge(value)` | `('crisismerge', value)` | `value` должен быть неотрицательным; `0`/`1` проходят без изменений |
| `Merge(pages)` | `('merge', pages)` | любое знаковое `int`, передаётся без изменений |
| `Optimize()` | `('optimize')` | одноколоночная форма |
| `Rebuild()` | `('rebuild')` | одноколоночная форма; недоступна для contentless-таблиц FTS5 |
| `IntegrityCheck(checkExternalContent = null)` | `('integrity-check')` / `('integrity-check', 0\|1)` | одноколоночная, когда флаг опущен; при `true` проверяется и внешнее содержимое |

Каждая операция возвращает новый неизменяемый builder; терминалы — `ToSql()` (генерирует SQL без
обращения к базе), `Execute()` (`int` затронутых строк) и `ExecuteAsync(CancellationToken = default)`
(`Task<int>`). Вызов терминала до выбора операции бросает `InvalidOperationException`.
Двухколоночная форма `"rank"` используется для `automerge`/`crisismerge`/`merge`, одноколоночная —
для `optimize`/`rebuild` (и для `integrity-check` с опущенным флагом). Это команды обслуживания, а не
скалярные или табличные функции и не часть `SqlFunctions.Sqlite`. Имя таблицы
отклоняется, если оно null, пустое, состоит из пробелов или содержит символ NUL.

```csharp
var builder = session.CreateSqliteFts5CommandBuilder("article_fts");
var sql = builder.AutoMerge(4).ToSql();
// INSERT INTO "article_fts" ("article_fts", "rank") VALUES ('automerge', 4)
var affected = builder.Optimize().Execute();
```

Этот построитель команд работает только с SQLite: любой другой провайдер вызывает
`NotSupportedException($"{dialect.GetType().Name} does not support SQLite FTS5 maintenance commands.")`
до любого доступа к базе. При успехе `Execute`/`ExecuteAsync` возвращают `int` затронутых строк
драйвера — неотрицательный для успешной команды обслуживания; nextorm не обещает фиксированного
числа или значения (это не число страниц и не счётчики восстановления). Нативные ошибки SQLite
пробрасываются. `Rebuild` недоступна для contentless-таблиц FTS5, а `IntegrityCheck(true)` проверяет
и внешнее содержимое.

Полный список, нативное написание в SQLite и требования к версии/опциям сборки — в разделе
[Специфичный для SQLite SQL](../guide/provider-specific-sql/sqlite.md).

## Ограничения

В SQLite нет поддержки подзапросов `ANY`/`ALL`. `SqlFunctions.Sql.any(...)` / `SqlFunctions.Sql.all(...)` транслируются в
SQL, и база данных отклоняет их во время выполнения с `SqliteException` — сбой не возникает
во время трансляции.

```csharp
// Throws Microsoft.Data.Sqlite.SqliteException when executed.
await session.From<ISimpleEntity>()
    .Where(it => it.Id == SqlFunctions.Sql.any(session.From<IComplexEntity>().Select(c => c.Id)))
    .Select(it => it.Id)
    .ToListAsync();
```

[`IntersectAll`](xref:NextORM.Core.QueryCommand`1.IntersectAll``1(NextORM.Core.QueryCommand{``0})) и [`ExceptAll`](xref:NextORM.Core.QueryCommand`1.ExceptAll``1(NextORM.Core.QueryCommand{``0})) отклоняются диалектом с `NotSupportedException`, потому что в SQLite
нет `intersect all` / `except all`.

Терминалы `ToStream`/`ToTextReader` позволяют читать одну колонку `byte[]`/`string` без загрузки всего
значения в память. В SQLite нет встроенного локатора строк, поэтому `Microsoft.Data.Sqlite` возвращает
потоковый `SqliteBlob`, только если запрос также выбирает `rowid`; диалект добавляет его в конец запроса
через [`LobLocatorColumn`](xref:NextORM.Core.ISqlDialect.LobLocatorColumn), оставляя значение LOB на позиции `0`.
Поэтому источник должен быть обычной rowid-таблицей. Для `view` или таблицы `WITHOUT ROWID`
**одноколоночное потоковое** чтение завершается исходным исключением
`Microsoft.Data.Sqlite.SqliteException: no such column: rowid`: для этого скалярного пути с локатором нет
буферизованного обходного варианта. Многоколоночный `ToDataReader` ниже использует отдельный
буферизованный путь без локатора. См. [Потоковое чтение больших объектов](../guide/28-large-objects.md).

Многоколоночный терминал `ToDataReader`/`ToDataReaderAsync` в SQLite **поддерживается**. Он использует
отдельную буферизованную подготовку для каждого вызова (`storeInCache: false`), а не LOB-путь с
`SequentialAccess`: `rowid` не добавляется, поэтому `FieldCount` равен числу колонок проекции, а порядковые
номера соответствуют `Select`. Такой `DbDataReader` буферизует результат целиком, а не читает его частями:
колонка `byte[]`/`string` внутри многоколоночной проекции полностью загружается в память. Поэтому для
одной большой LOB-колонки используйте `ToStream`/`ToTextReader`. Возвращённый объект чтения принадлежит
вызывающему коду: освободите его, чтобы освободить объект чтения провайдера и созданную для вызова команду.
Контекст при этом остаётся открытым и пригодным для работы.

Собственный полнотекстовый поиск SQLite (`FTS3/FTS4/FTS5`) доступен (см.
[Полнотекстовый поиск](#полнотекстовый-поиск-fts3fts4fts5)), как и отдельный SQLite-построитель команд
обслуживания FTS5 (`CreateSqliteFts5CommandBuilder`). Кросс-провайдерные предикаты
`SqlFunctions.Sql.contains`/`freetext` на SQLite недоступны: свойство
[`SupportsFullText`](xref:NextORM.Core.ISqlDialect.SupportsFullText) равно `false`. Другие провайдеры
отклоняют команды обслуживания с `NotSupportedException`; `Rebuild` недоступна для contentless-таблиц
FTS5.

## Массовая вставка

В SQLite нет нативного bulk API, поэтому каждая массовая вставка идёт портируемым путём
`INSERT ... VALUES`: `Mode.Native` отклоняется по имени до перечисления источника, `Auto` всегда
разрешается в портируемый путь, а `Portable` — его явная форма. Сертифицированная конфигурация — **файловая
база** (межпроцессного сервера нет).

- Батч делится по `MaxBatchSize`/`MaxParameters`/`MaxSqlLength`; каждый чанк — одно утверждение.
- `KeepIdentity` пишет явную identity-колонку; `IgnoreDuplicates` использует `INSERT OR IGNORE`, а
  `Returning*` — `RETURNING` (SQLite 3.35+).
- `CheckConstraints=false` выполняется временной прагмой `PRAGMA foreign_keys` вокруг записи и отклоняется внутри
  активной транзакции (там прагма не действует); `KeepNulls=false` допускается только для формы, эквивалентной
  значениям по умолчанию, а
  `TableLock`/`FireTriggers` отклоняются.
- `DatabaseName` добавляет квалификатор attached/main/temp базы там, где диалект это поддерживает; `ServerName`
  отклоняется (перенаправления нет).
- `Timeout` — один бюджет на весь вызов вокруг записей; истёкший бюджет даёт `TimeoutException`, а отмена
  вызывающего всегда побеждает.

См. [Массовая вставка](../guide/22-bulk-insert.md).

## Различия провайдеров

| Аспект | SQLite |
|---|---|
| Маркер параметра | `$name` |
| Конкатенация | `||` |
| Подстановка при `NULL` | `ifnull` |
| `greatest` / `least` | `max` / `min` (скалярные, 2+ аргумента; возвращают NULL, если хотя бы один аргумент NULL) |
| Условная функция | `iif(cond, a, b)` (SQLite 3.32+) |
| Оконные функции | `percent_rank()`, `cume_dist()`, `nth_value(expr, n)` поддерживаются |
| Логический литерал | `1` / `0` |
| Квотирование идентификаторов | одинарные кавычки (`as 't1'`) |
| Псевдоним производной таблицы | не требуется |
| Псевдоним TVF | не требуется |
| `*ALL` | не поддерживается |
| Подзапросы `ANY`/`ALL` | отклоняются базой данных при выполнении |
| Полнотекстовый поиск | Запросы FTS3/FTS4/FTS5 через `SqlFunctions.Sqlite` (`Match`, FTS5 `FTS5bm25`/`Highlight`/`Snippet`/`Rank`, помощники FTS3/4, табличный `MatchTable` FTS5; FTS3/4 `Rank` требует зарегистрированной на соединении UDF `rank`); отдельный SQLite-построитель команд обслуживания FTS5 (`CreateSqliteFts5CommandBuilder`: `AutoMerge`/`CrisisMerge`/`Merge`/`Optimize`/`Rebuild`/`IntegrityCheck`, синхронные и асинхронные терминалы возвращают `int` затронутых строк); кросс-провайдерные `contains`/`freetext` бросают |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | поддерживается (`blob` / `text`; источник должен раскрывать `rowid` — на `view`/`WITHOUT ROWID` падает с `SqliteException: no such column: rowid`) |
| Многоколоночный reader (`ToDataReader`/`ToDataReaderAsync`) | поддерживается (буферизованный, без локатора; LOB не чанками; не-LOB проекции и LOB-колонка внутри многоколоночного select) |
| Функции сведений о сеансе | `version()` → `sqlite_version()` (нет информации о пользователе/схеме/БД) |

## Поддерживаемые фичи

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `SQLITE`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-sqlite"></a>[`QCC-001-SQLITE`](#qcc-001-sqlite) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-sqlite"></a>[`QCC-002-SQLITE`](#qcc-002-sqlite) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-sqlite"></a>[`QCC-003-SQLITE`](#qcc-003-sqlite) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-sqlite"></a>[`QCC-004-SQLITE`](#qcc-004-sqlite) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-sqlite"></a>[`QCC-005-SQLITE`](#qcc-005-sqlite) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-sqlite"></a>[`QCC-006-SQLITE`](#qcc-006-sqlite) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-sqlite"></a>[`QCC-007-SQLITE`](#qcc-007-sqlite) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-sqlite"></a>[`QCC-008-SQLITE`](#qcc-008-sqlite) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-009-sqlite"></a>[`QCC-009-SQLITE`](#qcc-009-sqlite) | [Соединение `FULL JOIN`](../features/index.md#qcc-009) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-sqlite"></a>[`QCC-010-SQLITE`](#qcc-010-sqlite) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-sqlite"></a>[`QCC-011-SQLITE`](#qcc-011-sqlite) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-sqlite"></a>[`QCC-012-SQLITE`](#qcc-012-sqlite) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-013-sqlite"></a>[`QCC-013-SQLITE`](#qcc-013-sqlite) | [Типизированный рекурсивный CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| <a id="qcc-014-sqlite"></a>[`QCC-014-SQLITE`](#qcc-014-sqlite) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-016-sqlite"></a>[`QCC-016-SQLITE`](#qcc-016-sqlite) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-017-sqlite"></a>[`QCC-017-SQLITE`](#qcc-017-sqlite) | [Именованные окна (`WINDOW`)](../features/index.md#qcc-017) | [Именованные окна](../guide/11-window-functions.md#именованные-окна) |
| <a id="qcc-019-sqlite"></a>[`QCC-019-SQLITE`](#qcc-019-sqlite) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-sqlite"></a>[`QCC-020-SQLITE`](#qcc-020-sqlite) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-sqlite"></a>[`QCC-021-SQLITE`](#qcc-021-sqlite) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-sqlite"></a>[`QCC-022-SQLITE`](#qcc-022-sqlite) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-sqlite"></a>[`QCC-023-SQLITE`](#qcc-023-sqlite) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-sqlite"></a>[`QCC-024-SQLITE`](#qcc-024-sqlite) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-sqlite"></a>[`QEX-001-SQLITE`](#qex-001-sqlite) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-sqlite"></a>[`QEX-002-SQLITE`](#qex-002-sqlite) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-sqlite"></a>[`QEX-003-SQLITE`](#qex-003-sqlite) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-sqlite"></a>[`QEX-004-SQLITE`](#qex-004-sqlite) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-sqlite"></a>[`QEX-005-SQLITE`](#qex-005-sqlite) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-006-sqlite"></a>[`QEX-006-SQLITE`](#qex-006-sqlite) | [Поток `ToStream` для одной бинарной колонки](../features/index.md#qex-006) | [Терминалы](../guide/28-large-objects.md#терминалы) |
| <a id="qex-007-sqlite"></a>[`QEX-007-SQLITE`](#qex-007-sqlite) | [`ToDataReader` для нескольких колонок](../features/index.md#qex-007) | [Терминалы](../guide/28-large-objects.md#терминалы) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-sqlite"></a>[`QFN-001-SQLITE`](#qfn-001-sqlite) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-sqlite"></a>[`QFN-002-SQLITE`](#qfn-002-sqlite) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |
| <a id="qfn-003-sqlite"></a>[`QFN-003-SQLITE`](#qfn-003-sqlite) | [Стандартное отклонение `SqlFunctions.Sql.stdev(x)`](../features/index.md#qfn-003) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-004-sqlite"></a>[`QFN-004-SQLITE`](#qfn-004-sqlite) | [Дисперсия `SqlFunctions.Sql.var(x)`](../features/index.md#qfn-004) | [stdev / stdevp / var / varp](../guide/05-grouping-and-aggregates.md#stdev--stdevp--var--varp) |
| <a id="qfn-006-sqlite"></a>[`QFN-006-SQLITE`](#qfn-006-sqlite) | [`SqlFunctions.Sql.string_agg`](../features/index.md#qfn-006) | [Агрегаты строк и массивов](../scalar-functions/05-aggregates.md) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-sqlite"></a>[`QLN-001-SQLITE`](#qln-001-sqlite) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-sqlite"></a>[`QLN-002-SQLITE`](#qln-002-sqlite) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-sqlite"></a>[`QLN-003-SQLITE`](#qln-003-sqlite) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-sqlite"></a>[`QSL-001-SQLITE`](#qsl-001-sqlite) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-sqlite"></a>[`QSL-002-SQLITE`](#qsl-002-sqlite) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-sqlite"></a>[`QSL-003-SQLITE`](#qsl-003-sqlite) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-sqlite"></a>[`DCX-001-SQLITE`](#dcx-001-sqlite) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-sqlite"></a>[`DCX-002-SQLITE`](#dcx-002-sqlite) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-sqlite"></a>[`DCX-003-SQLITE`](#dcx-003-sqlite) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |
| <a id="dcx-004-sqlite"></a>[`DCX-004-SQLITE`](#dcx-004-sqlite) | [Переданное приложением соединение `DbConnection`](../features/index.md#dcx-004) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-sqlite"></a>[`DMP-001-SQLITE`](#dmp-001-sqlite) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-sqlite"></a>[`DMP-002-SQLITE`](#dmp-002-sqlite) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-sqlite"></a>[`DMP-003-SQLITE`](#dmp-003-sqlite) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-sqlite"></a>[`DRT-001-SQLITE`](#drt-001-sqlite) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-sqlite"></a>[`DRT-002-SQLITE`](#drt-002-sqlite) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-sqlite"></a>[`DRT-003-SQLITE`](#drt-003-sqlite) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-sqlite"></a>[`DOB-001-SQLITE`](#dob-001-sqlite) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-sqlite"></a>[`DOB-002-SQLITE`](#dob-002-sqlite) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-sqlite"></a>[`DOB-003-SQLITE`](#dob-003-sqlite) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-sqlite"></a>[`DOB-004-SQLITE`](#dob-004-sqlite) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-sqlite"></a>[`DOB-005-SQLITE`](#dob-005-sqlite) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-sqlite"></a>[`DWR-001-SQLITE`](#dwr-001-sqlite) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-sqlite"></a>[`DWR-002-SQLITE`](#dwr-002-sqlite) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-sqlite"></a>[`DWR-003-SQLITE`](#dwr-003-sqlite) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-004-sqlite"></a>[`DWR-004-SQLITE`](#dwr-004-sqlite) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-006-sqlite"></a>[`DWR-006-SQLITE`](#dwr-006-sqlite) | [`UPDATE` по соединению (`CreateUpdateJoinBuilder`)](../features/index.md#dwr-006) | [Обновление из join](../guide/19-update-statement.md#обновление-из-join) |
| <a id="dwr-008-sqlite"></a>[`DWR-008-SQLITE`](#dwr-008-sqlite) | [Возврат строк после вставки (`Returning`)](../features/index.md#dwr-008) | [Возврат вставленных строк](../guide/17-insert-statement.md#возврат-вставленных-строк) |
| <a id="dwr-009-sqlite"></a>[`DWR-009-SQLITE`](#dwr-009-sqlite) | [Возврат строк после обновления (`Returning`)](../features/index.md#dwr-009) | [Возврат обновлённых строк](../guide/19-update-statement.md#возврат-обновлённых-строк) |
| <a id="dwr-010-sqlite"></a>[`DWR-010-SQLITE`](#dwr-010-sqlite) | [Возврат строк после удаления (`Returning`)](../features/index.md#dwr-010) | [Возврат удалённых строк](../guide/18-delete-statement.md#возврат-удалённых-строк) |
| <a id="dwr-012-sqlite"></a>[`DWR-012-SQLITE`](#dwr-012-sqlite) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-001-sqlite"></a>[`DSC-001-SQLITE`](#dsc-001-sqlite) | [Материализация запроса в таблицу (`ToTable`)](../features/index.md#dsc-001) | [Создание постоянной таблицы](../guide/20-create-table-as.md#создание-постоянной-таблицы) |
| <a id="dsc-002-sqlite"></a>[`DSC-002-SQLITE`](#dsc-002-sqlite) | [Материализация во временную таблицу (`ToTempTable`)](../features/index.md#dsc-002) | [Создание временной таблицы](../guide/20-create-table-as.md#создание-временной-таблицы) |
| <a id="dsc-004-sqlite"></a>[`DSC-004-SQLITE`](#dsc-004-sqlite) | [Временное представление в группе бакетов (`CreateView`)](../features/index.md#dsc-004) | [Временные представления в SQLite и PostgreSQL](../guide/20-create-table-as.md#временные-представления-в-sqlite-и-postgresql) |
| <a id="dsc-006-sqlite"></a>[`DSC-006-SQLITE`](#dsc-006-sqlite) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-sqlite"></a>[`DCM-001-SQLITE`](#dcm-001-sqlite) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |
| <a id="dcm-003-sqlite"></a>[`DCM-003-SQLITE`](#dcm-003-sqlite) | [Табличный параметр `ProcedureParameter.Table`](../features/index.md#dcm-003) | [Табличные параметры](../guide/14-raw-sql.md#табличные-параметры) |
| <a id="dcm-004-sqlite"></a>[`DCM-004-SQLITE`](#dcm-004-sqlite) | [SQL-пакет читающих запросов (`Batch`)](../features/index.md#dcm-004) | [Выполнение утверждений одним батчем](../guide/25-sql-batch.md) |

### Транзакции и точки сохранения

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dss-001-sqlite"></a>[`DSS-001-SQLITE`](#dss-001-sqlite) | [Начало, фиксация и откат транзакции](../features/index.md#dss-001) | [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |
| <a id="dss-002-sqlite"></a>[`DSS-002-SQLITE`](#dss-002-sqlite) | [Присоединение транзакции из переданного `DbConnection`](../features/index.md#dss-002) | [Встраивание в существующую транзакцию](../guide/23-transactions.md#встраивание-в-существующую-транзакцию) |
| <a id="dss-003-sqlite"></a>[`DSS-003-SQLITE`](#dss-003-sqlite) | [Создание точки сохранения и откат к ней](../features/index.md#dss-003) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |
| <a id="dss-004-sqlite"></a>[`DSS-004-SQLITE`](#dss-004-sqlite) | [Освобождение точки сохранения на сервере](../features/index.md#dss-004) | [Вложенные транзакции и savepoints](../guide/23-transactions.md#вложенные-транзакции-и-savepoints) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-sqlite"></a>[`SPE-001-SQLITE`](#spe-001-sqlite) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-sqlite"></a>[`SPE-002-SQLITE`](#spe-002-sqlite) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-sqlite"></a>[`SPE-003-SQLITE`](#spe-003-sqlite) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-sqlite"></a>[`PEX-001-SQLITE`](#pex-001-sqlite) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-sqlite"></a>[`PEX-002-SQLITE`](#pex-002-sqlite) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-sqlite"></a>[`PEX-003-SQLITE`](#pex-003-sqlite) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-001-sqlite"></a>[`PIN-001-SQLITE`](#pin-001-sqlite) | [Мост EF Core `CreateNextOrmContext`](../features/index.md#pin-001) | [Интеграция с Entity Framework Core: обзор](../advanced/integration-efcore.md#обзор) |
| <a id="pin-002-sqlite"></a>[`PIN-002-SQLITE`](#pin-002-sqlite) | [Драйвер LINQPad: динамический режим](../features/index.md#pin-002) | [Динамический режим: настройка базы данных](../advanced/linqpad-driver.md#динамический-режим-настройка-базы-данных) |
| <a id="pin-003-sqlite"></a>[`PIN-003-SQLITE`](#pin-003-sqlite) | [Драйвер LINQPad: статический режим](../features/index.md#pin-003) | [Статический режим: настройка контекста](../advanced/linqpad-driver.md#статический-режим-настройка-контекста) |
| <a id="pin-004-sqlite"></a>[`PIN-004-SQLITE`](#pin-004-sqlite) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-sqlite"></a>[`PIN-005-SQLITE`](#pin-005-sqlite) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Обзор провайдеров](overview.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [In-memory](in-memory.md)
- [Ограничения и неподдерживаемые возможности](../advanced/limitations.md)

---

Source: `tests/nextorm.sqlite.tests/Dialect/SqliteDialectTests.cs:23,29,42,50`,
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:120,133,142,152,161,173,204,217,892`,
`tests/nextorm.integration.tests/Sqlite/SqliteSpecificTests.cs:16,30`,
`src/nextorm.sqlite/SqliteDialect.cs`, `src/nextorm.sqlite/SQLiteFunctions.cs`,
`src/nextorm.sqlite/SqliteDataSession.cs`, `src/nextorm.sqlite/DI/SqliteDataSessionOptionsBuilderExtensions.cs`.
