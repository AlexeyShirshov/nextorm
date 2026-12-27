# Необработанный SQL (Raw SQL)

## Запрет выполнения raw SQL

Чтобы запретить выполнение raw SQL, вызовите этот метод один раз при запуске
приложения, до создания любого SQL-контекста nextorm:

```csharp
NextORM.Core.DataSession.ConfigureRawSqlPolicy(disallowRawSql: true);
```

Настройка действует на все SQL-контексты nextorm в процессе: созданные напрямую
и полученные через DI в любом хосте. Без вызова метода первый SQL-контекст
фиксирует значение по умолчанию (`false`). Последующий вызов настройки вызывает
исключение, даже если передать то же значение.

Если nextorm не может определить сущность по метаданным, он считает
несопоставленный SQL-источник raw SQL. Привязка через `BindEntity` не исключает
raw-источник из запрета. Флаг действует и на raw SQL
в подготовленных запросах и пакетах. Если пакет содержит запрещённую
операцию, ни один его оператор не выполняется. Настройка не ограничивает
SQL, выполняемый через отдельное соединение ADO.NET.

> Заменяйте генерируемый SQL запроса вручную написанным текстом, сохраняя сопоставление строк nextorm.

**Предварительные требования:** [Запросы и проекции](../engine/index.md) · [Сущности и метаданные](../getting-started/03-entities-and-metadata.md) · [Кэш планов и переиспользование](../engine/03-plan-cache-and-reuse.md)

## Обзор

Используйте [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String))
или [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String)),
если нужно выполнить написанный вручную SQL, сохранив типизированный запрос как **форму результата**.
Сначала задайте проекцию: nextorm использует её для сопоставления сущностей, инициализации членов
и вложенных DTO.

Выберите точку входа по задаче:

* Заменить генерируемую инструкцию типизированного запроса: `WithSql` или `PrepareFromSql`.
* Включить сырой запрос как источник `FROM` и продолжить строить запрос: `FromSql`.
* Выполнить отдельную команду или прочитать несколько наборов результатов: `ExecuteRaw`. Для
  хранимой процедуры используйте `ExecuteProcedure`.

Основные перегрузки для запроса и EntityBuilder:

```csharp
// QueryCommand<TResult>
public static QueryCommand<TResult> WithSql<TResult>(this QueryCommand<TResult> queryCommand, string sql);
public static QueryCommand<TResult> WithSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params);

public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, PrepareFromSqlMode mode, CancellationToken cancellationToken = default);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this QueryCommand<TResult> queryCommand, string sql, object? @params, PrepareFromSqlMode mode, CancellationToken cancellationToken = default);

// EntityBuilder<TResult> convenience overloads
public static QueryCommand<TResult> WithSql<TResult>(this EntityBuilder<TResult> entity, string sql);
public static QueryCommand<TResult> WithSql<TResult>(this EntityBuilder<TResult> entity, string sql, object? @params);
public static IPreparedQueryCommand<TResult> PrepareFromSql<TResult>(this EntityBuilder<TResult> entity, string sql);
```

* [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String))
  возвращает [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1). Выполняйте его обычными
  терминалами, например [`ToListAsync`](xref:NextORM.Core.EntityBuilderExtensions.ToListAsync``1(NextORM.Core.EntityBuilder{``0},System.Object[]))
  или [`FirstAsync`](xref:NextORM.Core.EntityBuilderExtensions.FirstAsync``1(NextORM.Core.EntityBuilder{``0},System.Object[])).
  Как и другие команды, он использует неявный кэш планов.
* [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))
  возвращает [`IPreparedQueryCommand<TResult>`](xref:NextORM.Core.IPreparedQueryCommand`1).
  Выполняйте его методами контекста, например `dataSession.ToListAsync(prepared, ...)` или
  `dataSession.FirstAsync(prepared, ...)`.
* `@params` — обычный объект. Его **открытые свойства экземпляра** становятся именованными
  параметрами в порядке свойств; имя свойства служит именем параметра.
* `mode` — значение `[Flags]`. [`None`](xref:NextORM.Core.PrepareFromSqlMode.None) используется
  по умолчанию для буферизованного или скалярного выполнения. Это соответствует буферизованной форме,
  которую выбирает `PrepareBuffered()` без аргументов. Для потокового (небуферизованного) чтения используйте
  [`Streaming`](xref:NextORM.Core.PrepareFromSqlMode.Streaming). [`StoreInCache`](xref:NextORM.Core.PrepareFromSqlMode.StoreInCache)
  заполняет кэш планов. Все перегрузки по умолчанию используют `None`, поэтому подготовленный сырой
  SQL не попадает в кэш без явного запроса.

Необработанная инструкция передаётся дословно, включая комментарии. Заполнители параметров должны
соответствовать тому, что ожидает базовый провайдер ADO.NET (`@name` для SQL Server/PostgreSQL;
Microsoft.Data.Sqlite также принимает `@name`, хотя генерируемый nextorm SQL для SQLite использует
`$name`).

> **Сырые row-значения.** В PostgreSQL вручную написанная инструкция, проецирующая одну колонку
> `ROW(...)` или зарегистрированного вызывающим именованного composite-типа, материализует её в
> соответствующий `System.Tuple<...>` или именованный тип — см.
> [Сырые PostgreSQL-строки и composite-типы](#сырые-postgresql-строки-и-composite-типы). ClickHouse
> читает свою нативную колонку `tuple(...)` как `System.Tuple<...>`; плоский конструктор `(a, b)` в
> MySQL/MariaDB/SQLite — это поверхность билдера для прямых операндов предикатов `==`/`!=` (см.
> [Row values](../scalar-functions/06-arrays.md)), а не часть сырого SQL.

## [`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String))

Используйте `WithSql`, чтобы заменить генерируемую инструкцию и выполнить её обычным терминальным
методом запроса:

```csharp
var ids = await dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .WithSql("select id from simple_entity --this is custom sql")
    .ToListAsync();
```

```sql
-- executed as written
select id from simple_entity --this is custom sql
```

Таблицы `Вывод:` ниже показывают строки, которые возвращает каждый пример на сид-данных интеграционных тестов (`tests/nextorm.integration.tests/Providers/TestProviders/SqliteTestProvider.cs`).

Вывод:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

Необработанная инструкция с именованными параметрами:

```csharp
var rows = await dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .WithSql("select id from simple_entity where id = @id", new { id = 1 })
    .ToListAsync();
```

```sql
select id from simple_entity where id = @id
-- @id is bound from the property `id` of the params object
```

Вывод:

| Id |
|----|
| 1 |

## [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String))

Используйте `PrepareFromSql`, чтобы подготовить необработанную инструкцию и выполнить её через контекст.
Передавайте значения параметров при вызове метода, который выполняет команду:

```csharp
var prepared = dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .PrepareFromSql("select id from simple_entity", cancellationToken);

var ids = await dataSession.ToListAsync(prepared);
```

Вывод:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

Параметр из объекта params плюс параметр времени выполнения (`@norm_p0`), переданный в терминал:

```csharp
var prepared = dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .PrepareFromSql("select id from simple_entity where id = @id+@norm_p0", new { id = 1 }, cancellationToken);

var entity = await dataSession.FirstAsync(prepared, 1);
// id = 1 + 1 = 2
```

Вывод:

| Id |
|----|
| 2 |

## Сопоставление результата

Тип результата определяется запросом, который вы строите **до** подстановки SQL:

```csharp
// scalar
var ids = await dataSession.From<ISimpleEntity>()
    .Select(it => it.Id)
    .WithSql("select id from simple_entity")
    .ToListAsync();

// entity member-init
var entities = await dataSession.From<SimpleEntity>()
    .Select(it => new SimpleEntity { Id = it.Id })
    .WithSql("select id from simple_entity")
    .ToListAsync();

// DTO
var dtos = await dataSession.From<SimpleEntity>()
    .Select(it => new IdDto { Id = it.Id })
    .WithSql("select id from simple_entity")
    .ToListAsync();

public sealed class IdDto
{
    public int Id { get; set; }
}
```

Вывод:

| Id |
|----|
| 1 |
| 2 |
| 3 |
| 4 |
| 5 |
| 6 |
| 7 |
| 8 |
| 9 |
| 10 |

Список `select` определяет, какие элементы проекции nextorm может заполнить. Имена его столбцов должны
точно совпадать с сопоставленными именами столбцов или именами `[Column]`.

## Композиция сырого SQL как источника `FROM`

Используйте [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object)),
чтобы сделать сырой SQL-фрагмент **источником** запроса вместо сопоставленной таблицы. После этого его
можно фильтровать, присоединять, группировать, проецировать и разбивать на страницы, как любой другой.

Читайте колонки через аксессоры [`TableAlias`](xref:NextORM.Core.TableAlias), например
`t["id"].AsInt`. Именованные параметры привязываются по той же конвенции объекта `params`.

```csharp
var rows = dataSession
    .FromSql("select id, somestring from complex_entity where id > @min", new { min = 5 })
    .Select(t => new { Id = t["id"].AsInt })
    .ToList();
```

```sql
select t1.id
 from (select id, somestring from complex_entity where id > @min) as "t1"
```

Фрагмент может быть и **присоединяемой** стороной (рендерится как производная таблица с псевдонимом):

```csharp
var rows = dataSession
    .From<ISimpleEntity>()
    .Join(dataSession.FromSql("select id from complex_entity"), (s, r) => s.Id == r["id"].AsInt)
    .Select(p => new { p.Item1.Id, R = p.Item2["id"].AsInt })
    .ToList();
```

```sql
select t1.id, t2.id
 from simple_entity as "t1"
 join (select id from complex_entity) as "t2" on t1.id = t2.id
```

Фрагмент эмитится дословно (передавайте только доверенный SQL). Провайдер включается через
[`SupportsRawSqlSource`](xref:NextORM.Core.ISqlDialect.SupportsRawSqlSource); его включают все SQL-провайдеры,
а SQLite опускает псевдоним производной таблицы, когда источник не присоединяется.

### Привязка сырого источника к метаданным сущности

По умолчанию сырой источник `FROM` передаётся как есть, и [глобальный фильтр запросов](../advanced/query-filters.md)
к нему не применяется — nextorm не знает, какие столбцы раскрывает фрагмент. Вызовите
[`BindEntity<TEntity>`](xref:NextORM.Core.EntityBuilderExtensions.BindEntity``1(NextORM.Core.EntityBuilder{NextORM.Core.TableAlias},System.Collections.Generic.IReadOnlyCollection{System.String}))
**первой** операцией над источником, чтобы объявить тип сущности и выходные столбцы, которые возвращает
фрагмент; тогда каждый активный фильтр, все столбцы которого объявлены, применяется по мере возможности,
а фильтр с отсутствующими столбцами пропускается с предупреждением `RawSourceFilterSkipped` на категории
логгера `NextORM.QueryFilters` (уровень `Warning`, причина `MissingColumns`; в сообщение попадают **физические
имена mapped-столбцов**, которые читает фильтр). При пустом объявленном списке столбцов фильтр с доказанной
пустой зависимостью применяется, а фильтр, зависящий от столбца, или неопределённый фильтр пропускается с
причиной `UndeterminedColumns`. Ничего из этого не бросает исключение:

```csharp
public static EntityBuilder<TEntity> BindEntity<TEntity>(
    this EntityBuilder<TableAlias> source,
    IReadOnlyCollection<string> availableColumns)
```

```csharp
var rows = dataSession
    .FromSql("select id, tenant_id from complex_entity where id > @min", new { min = 5 })
    .BindEntity<ComplexEntity>(["id", "tenant_id"])
    .Where(t => t.Id > 10)
    .ToList();
```

```sql
-- SQLite; остальные провайдеры квалифицируют производную таблицу как "t1" и кавычат столбцы по-своему
select id, tenant_id as 'TenantId'
 from (select id, tenant_id from complex_entity where id > @min)
 where (id > 10)
```

- Имена столбцов — это **выходные/SQL-имена** сырого списка `select` (сконфигурированное отображение
  столбца имеет приоритет над авто-именем), сравниваются регистронезависимо.
- Композиция, записанная поверх нетипизированного источника до `BindEntity`, переносится на
  привязанный билдер: `Where`/`PreWhere`, `OrderBy`, группировка/`Having`, `LimitBy`/`DistinctOn`,
  постраничный вывод, область фильтров и модификаторы источника перепривязываются к привязанному типу.
  Соединение, проекция, eager load, компонент запроса, array join или именованное окно по-прежнему
  бросают `InvalidOperationException`, а другая форма источника или привязка к `TableAlias` —
  `NotSupportedException`.
- Список — это объявление вызывающего, а не зондирование схемы: nextorm не разбирает SQL, не добавляет и
  не переименовывает столбцы и не проверяет, что столбцы действительно существуют.
- Привязка применяет фильтры лишь по мере возможности и **не** является гарантией безопасности: фильтр,
  столбцы которого вы не указали, молча пропускается, поэтому принудительное ограничение строк держите в
  самом SQL.
- Привязка не относится к `WithSql`/`PrepareFromSql`/`ExecuteRaw`, а провайдер in-memory по-прежнему
  отклоняет `FromSql` с `NotSupportedException`.

#### Самодостаточная привязка и приоритет отображения

Привязка **самодостаточна**: `BindEntity<TEntity>` регистрирует отображение `TEntity` в контексте по
тому же пути, что и `From<TEntity>()`, поэтому типизированная проекция члена и материализация сущности
работают, даже если тип никогда раньше не запрашивался через LINQ. Предварительный `From<TEntity>()` не
нужен:

```csharp
// Предварительного From<ComplexEntity>() нет: привязка регистрирует отображение.
var ids = dataSession
    .FromSql("select id, somestring from complex_entity")
    .BindEntity<ComplexEntity>(["id", "somestring"])
    .Select(t => t.Id)
    .ToList();
```

- Регистрация **процесс-глобальна**, как и у `From<TEntity>()`; повторная привязка ничего не делает.
- Уже сконфигурированное отображение `From<TEntity>(cfg)` **сохраняется** — оно имеет приоритет над
  авто-отображением. Сконфигурированное имя столбца, конвертер или фильтр, заданные до привязки, не
  перезаписываются, поэтому регистрируйте пользовательское отображение **до** привязки, когда оно нужно.
- Регистрация отображения сущности **не** затрагивает кэш авто-разрешения табличных параметров: путь TVP
  ведёт собственный кэш, уступает сконфигурированному отображению и никогда не засевает сущностное
  отображение в `Metadata`. Отображение, существующее только для TVP, не считается зарегистрированным
  отображением сущности; `DataSessionCache.Clear()` очищает оба кэша, и последующая привязка заново
  регистрирует тип.
- По-настоящему сломанное отображение падает **во время привязки**, а не порождает запрос, у которого
  фильтры молча отброшены.

Привязка действует на источник: присоединённый сырой источник использует собственную привязку
`BindEntity<TEntity>` и собственные объявленные столбцы (никогда — привязку главного источника или другого
вхождения), а его совместимые фильтры добавляются в `ON` именно этого соединения. Фильтры главного источника
всегда вычисляются по его собственной привязке; в присоединённой команде они перепривязываются к главному
псевдониму проекции `Item1` и помещаются в `WHERE`. `SourceOrdinal` обозначает пропущенный источник — `0`
для главного источника и `j + 1` для соединения с индексом `j`, при этом считаются все соединения, привязанные
и непривязанные. Соединение `CROSS`/`CROSS APPLY` не имеет `ON`, поэтому у привязанного источника на таком
соединении совместимые фильтры помещаются в `WHERE`, и nextorm никогда не выдумывает `ON`.

## Выполнение сырых команд (`ExecuteRaw`)

[`WithSql`](xref:NextORM.Core.EntityExtensions.WithSql``1(NextORM.Core.EntityBuilder{``0},System.String)) и [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object)) сохраняют типизированный запрос и заменяют его часть. Используйте `ExecuteRaw` для отдельной команды DDL/DML, произвольного текста команды или команды с
несколькими наборами результатов. Для вызова хранимой процедуры по имени используйте `ExecuteProcedure`.
Оба API возвращают [`ProcedureResult`](xref:NextORM.Core.ProcedureResult):

```csharp
// DataSession и роль IRawCommandExecutor на IDataSession
public ProcedureResult ExecuteRaw(string sql, params IReadOnlyList<ProcedureParameter> parameters);

// async: у развёрнутой формы нет токена; CancellationToken передаётся коллекционной формой
public Task<ProcedureResult> ExecuteRawAsync(string sql, params IReadOnlyList<ProcedureParameter> parameters);
public Task<ProcedureResult> ExecuteRawAsync(string sql, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default);

// перегрузка без параметров для асинхронного IDataSession
public static Task<ProcedureResult> ExecuteRawAsync(this IDataSession dataSession, string sql, CancellationToken cancellationToken = default);
```

**Маршрутизированные команды.** `ExecuteRaw`, `ExecuteRawAsync` и `ExecuteProcedure` выполняются на
собственном соединении контекста и не несут вариант сопоставления, поэтому таблицу бакета на его шарде
они не адресуют. Бакет адресуется через `FromSql` с вариантом (токен `{qualified}` даёт физическое имя)
либо через контекст, уже направленный на этот шард — см.
[«Шардирование и горизонтальное партиционирование»](35-sharding-and-horizontal-partitioning.md).

Поскольку `parameters` — коллекция `params`, параметры можно передать развёрнутым списком или
коллекцией. Например, `ExecuteRaw(sql, new ProcedureParameter("min", 0))` и
`ExecuteRaw(sql, [new ProcedureParameter("min", 0)])` эквивалентны.
`ExecuteProcedure(name, new ProcedureParameter("a", 1))` использует ту же развёрнутую форму.

Параметр `params` должен быть последним (CS0231). Поэтому асинхронные методы принимают развёрнутую
форму без токена отмены: `ExecuteRawAsync(sql, new ProcedureParameter(...))`. Чтобы передать
`CancellationToken`, используйте коллекционную форму: `ExecuteRawAsync(sql, [p1, p2], cancellationToken)`.
Для `ExecuteProcedureAsync` действует то же правило.

Текст инструкции передаётся дословно и **не** проходит через планировщик запросов, поэтому он никогда не переиспользует кэш планов; кэш мапперов результатов ведётся по **форме результата** (упорядоченные имена столбцов читателя и тип результата), а не по тексту SQL, поэтому произвольные инструкции не разрастаются в кэше.

> **SQL-инъекции.** `sql` выполняется дословно; планировщик не параметризует его. Никогда не конкатенируйте недоверенный ввод в текст — передавайте значения через `ProcedureParameter` и ссылайтесь на них плейсхолдерами.

> **Почему `ProcedureParameter`, а не params-объект?** `WithSql`, `PrepareFromSql` и `FromSql`
> используют планировщик запросов. Они принимают его конвенцию params-объекта: обычного объекта,
> чьи публичные свойства становятся именованными параметрами в порядке свойств, например
> `new { id = 1 }`.
>
> `ExecuteRaw` обходит планировщик и передаёт текст дословно, поэтому свойства объекта не
> перечисляются. Объявляйте каждый параметр по имени через `ProcedureParameter`. Помимо `Name` и
> `Value`, он хранит параметры ADO.NET `Direction`, `DbType`, `Size` и `TypeName`, а также строки
> табличного параметра `Table<T>`. Этот дескриптор подходит для выходных и возвращаемых параметров
> и `ExecuteProcedure`; анонимный объект может задавать только входные значения.

`ProcedureResult` удерживает команду и её читатель открытыми до освобождения. В SQL Server **без MARS** открытый читатель блокирует любые другие команды на том же соединении, поэтому освободите результат перед следующей командой в контексте. Итог провайдера по затронутым строкам фиксируется, когда этот читатель освобождается; см. [Затронутые строки (`RecordsAffected`)](#затронутые-строки-recordsaffected).

### Освобождение ресурсов

Используйте `ExecuteSql`, если SQL не содержит недоверенных данных, не требует параметров и вам не
нужен результат, например для `PRAGMA` в SQLite:

```csharp
await dataSession.ExecuteSql("PRAGMA cache_size = -16384", cancellationToken);
```

`ExecuteSql` вызывает `ExecuteRawAsync` с исходным SQL, пустым набором параметров и тем же токеном
отмены. Метод не читает строки и не возвращает число затронутых строк. Он дожидается асинхронного
освобождения результата и не подавляет ошибки выполнения или освобождения. Чтобы передать параметры
или получить результат, используйте `ExecuteRawAsync`.

`ProcedureResult` владеет командой ADO.NET и читателем до момента освобождения; соединение по-прежнему принадлежит контексту. Всегда освобождайте результат (`using`/`await using`), чтобы команда и читатель были освобождены, а соединение снова стало свободным. `Dispose`/`DisposeAsync` идемпотентны.

```csharp
using var result = dataSession.ExecuteRaw("delete from simple_entity where id = @id", [new ProcedureParameter("id", 7)]);
// Read не вызывается: инструкция не возвращает набор результатов
```

### Затронутые строки (`RecordsAffected`)

[`ProcedureResult`](xref:NextORM.Core.ProcedureResult) также предоставляет отчёт провайдера о числе затронутых строк:

```csharp
// ProcedureResult
public int RecordsAffected { get; }
```

* **Значение.** Число строк, затронутых DML-инструкциями команды, как его сообщает драйвер, — включая `0` для инструкции, не изменившей ничего. Оно равно `-1`, когда у команды нет метаданных о затронутых строках (запрос, например обычный `SELECT`) или когда значение ещё недоступно.
* **Когда оно заполняется.** Итог фиксируется в момент освобождения читателя: при `Dispose`/`DisposeAsync` (синхронно или асинхронно) либо неявно, когда `OutputParameters`/`ReturnValue` закрывает читатель при первом обращении. Пока читатель открыт, свойство остаётся `-1` — частичное чтение **не** является признаком завершения, и геттер никогда не читает живой читатель. Читайте свойство после того, как результат прочитан до конца или освобождён.
* **Ранний `Dispose` допустим.** Освобождение до чтения всех наборов результатов всё равно фиксирует итог: потому что фиксация происходит при освобождении и не зависит от того, как далеко продвинулось чтение наборов. Для команды, чей драйвер сообщает итог, единственный способ сохранить sentinel `-1` — никогда не освобождать читатель (неосвобождённый результат).
* **Не бросает и не сбрасывается.** Геттер возвращает кэшированный `int` и никогда не обращается к читателю, поэтому он безопасен до, во время и после освобождения и не бросает после освобождения результата; повторный `Dispose` или повторное обращение сохраняют зафиксированное значение и никогда его не сбрасывают.
* **Это не число строк или наборов.** Это DML-итог драйвера, а не число строк, материализованных `Read<T>()`, и не число наборов результатов; nextorm не суммирует инструкции и не считает прочитанные строки, API по отдельным инструкциям нет.
* **ClickHouse.** Его драйвер не сообщает осмысленный DML-итог: он возвращает `0` и для DML, и для запросов, поэтому `0` здесь — значение драйвера, а не число строк. Хранимые процедуры и прочие неподдерживаемые формы по-прежнему бросают `NotSupportedException`, как описано ниже.

Результат, возвращённый [`ExecuteProcedure`](#хранимые-процедуры-executeprocedure), предоставляет то же свойство.

### DML и DDL

Команда без набора результатов не требует чтения: выполните её и освободите результат. `Read<T>()` на таком результате бросает `InvalidOperationException` (наборов результатов нет), поэтому `ExecuteRaw` используется исключительно ради побочного эффекта.

```csharp
using (dataSession.ExecuteRaw("create table raw_log (id integer, message text)"))
{
}

using (dataSession.ExecuteRaw(
    "insert into raw_log (id, message) values (@id, @message)",
    [
        new ProcedureParameter("id", 1),
        new ProcedureParameter("message", "hello"),
    ]))
{
}
```

### Скалярные результаты

`Read<T>()` переходит к следующему набору результатов и материализует его. Если `T` — скаляр, читается столбец 0 каждой строки. Первый `Read` пропускает ведущие наборы без столбцов; когда наборов больше нет, `Read<T>()` бросает `InvalidOperationException`. SQL `NULL`, прочитанный как non-nullable скаляр, возвращает `default` (например, `0` для `int`); читайте через nullable `T` (`int?`), чтобы увидеть `NULL`.

```csharp
using var result = dataSession.ExecuteRaw("select count(*) as total from simple_entity");

IReadOnlyList<int> totals = result.Read<int>();
var total = totals[0];
```

### Сущности в результате

Если `T` — отображаемая сущность, каждый столбец текущего набора сопоставляется со свойством по **имени столбца читателя**, без учёта регистра, в два прохода: сначала с отображённым именем столбца, затем с именем CLR-свойства для ещё несопоставленных свойств. Каждый столбец читателя связывается не более чем с одним свойством, а каждое свойство — не более одного раза; дублированное имя столбца читателя связывается с первым вхождением, последующие игнорируются. Столбцы без подходящего свойства игнорируются, а свойства без столбца остаются со значением по умолчанию (сопоставление не обязано покрывать всю сущность). Свойство `Range<T>`, хранимое двумя столбцами, переупорядочивается так, чтобы нижняя граница шла непосредственно перед верхней; неполная пара в читателе отбрасывается. У `T` должен быть конструктор без параметров. Тип, который никогда не запрашивался через LINQ, отображается **на лету** своим отображением по умолчанию (атрибуты и авто-имена, с применением конвенции именования контекста к авто-именам).

```csharp
[SqlTable("raw_orders")]
public sealed class RawOrder
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

// развёрнутая params-форма; коллекционная [new ProcedureParameter("min", 0)] эквивалентна
using var result = dataSession.ExecuteRaw(
    "select name, id from raw_orders where id > @min order by id",
    new ProcedureParameter("min", 0));

IReadOnlyList<RawOrder> orders = result.Read<RawOrder>();
```

Всё, что не является ни скаляром, ни отображаемой сущностью с конструктором без параметров, бросает `NotSupportedException` (см. [Сопоставление, параметры и кэширование](#сопоставление-параметры-и-кэширование)).

### Сырые PostgreSQL-строки и composite-типы

Сырая инструкция PostgreSQL может проецировать **одну колонку-запись** — анонимный `ROW(a, b, ...)` или
именованный composite-тип, — и `Read<T>()` материализует её в объявленную CLR-форму:

* анонимный `ROW(a)` … `ROW(a, ..., g)` (арность 1..7) материализуется в соответствующий
  `System.Tuple<...>` (`Tuple<T1>` … `Tuple<T1, ..., T7>`), а
* именованный composite-тип, **зарегистрированный вызывающим** через Npgsql `MapComposite<T>`,
  материализуется в этот именованный `T`.

Запись обязана быть **единственной** колонкой набора результатов, а каждое поле — типом, который сырой
путь уже читает как скаляр (тот же allow-list, что и у обычной скалярной колонки). Форма колонки-записи
входит в ключ кэша маппера результатов, как и у любой другой сырой формы.

Анонимному `ROW(...)` регистрация не нужна — полный `NpgsqlDataSourceBuilder` по умолчанию отображает
колонку-запись в `object[]`, сохраняющий `null`:

```csharp
using var result = dataSession.ExecuteRaw(
    "select row(id, somestring) as r from complex_entity order by id");

IReadOnlyList<System.Tuple<int, string?>> rows =
    result.Read<System.Tuple<int, string?>>();
```

Именованный composite — это регистрируемый вызывающим тип драйвера, поэтому постройте
`NpgsqlDataSource`, зарегистрируйте в нём composite и передайте `dataSource.CreateConnection()` в
существующий конструктор контекста для внешнего соединения (здесь composite `entity_row` объявлен как
`create type entity_row as (id integer, somestring text)`):

```csharp
var dataSource = new NpgsqlDataSourceBuilder(connectionString)
    .MapComposite<EntityRow>("entity_row")   // регистрируем именованный composite-тип
    .Build();

await using var dataSession = new PostgresDataSession(
    dataSource.CreateConnection(), new DataSessionBuilder());

using var result = dataSession.ExecuteRaw(
    "select row(id, somestring)::entity_row as r from complex_entity order by id");

IReadOnlyList<EntityRow> rows = result.Read<EntityRow>();
```

nextorm не добавляет публичного API и глобального маппера драйвера, а путь строки подключения
(собственный `CreateDbConnection` nextorm) не меняется.

Классификация composite авторитетна: колонка считается именованным composite только тогда, когда это подтверждает загруженный каталог типов Npgsql, — никогда по dotted-имени типа данных или форме исключения. На чистом каталоге неотображённый некомпозитный тип (например `hstore` или `ltree`) даёт обычную ошибку "None of the result-set columns (...) matches a mapped property", а не диагностику named-composite; настоящий composite, чей тип отсутствует в загруженном каталоге, деградирует до той же обычной ошибки, пока нет авторитетных метаданных типа (осознанный компромисс — холодный каталог не даёт вердикт о composite вместо вводящего в заблуждение). Composite, зарегистрированный через `MapComposite<T>`, по-прежнему материализуется, а незарегистрированный composite на прогретом каталоге по-прежнему сообщает специфичный для composite guard (его нужно зарегистрировать, прежде чем читать). Контексты nextorm используют общий на уровне процесса неявный источник данных Npgsql, ключом которого служит строка подключения; перезагрузка типов должна выполняться для источника, связанного с той же строкой подключения, что используется контекстом.

Семантика `NULL`:

* SQL `NULL` для всей колонки-записи ⇒ CLR `null` (для nullable/ссылочного объявленного типа); запись
  не открывается.
* непустая запись, у которой **все** поля `NULL`, ⇒ **непустой** объект с элементами `null` (никогда не
  `null`).
* `NULL` в поле, объявленном **nullable**-типом, ⇒ CLR `null`; значение никогда не подменяется
  `default` (`0`, `""`, `false`).
* `NULL` в поле, объявленном **non-nullable value-типом**, ⇒ `InvalidOperationException`, никогда не
  `default(T)`.

Неподдерживаемые формы бросают `NotSupportedException` с сообщением
`PostgreSQL raw-row materialization is not supported: <reason>.`: результат типа
`System.ValueTuple<...>`, арность ≥8 или `Tuple<..., TRest>`, вложенный `ROW(ROW(...))`, пустой `ROW()`,
несколько колонок-записей в одной строке, смесь записи и скалярных колонок, незарегистрированный
именованный composite и именованный composite, объявленный как `System.Tuple`. Несоответствие данных
после открытия записи — поле, которое не удаётся преобразовать в объявленный тип элемента, — бросает
`InvalidOperationException` с сообщением `PostgreSQL raw-row materialization failed: <reason>.`, сохраняя
исключение драйвера в `InnerException`, когда оно есть.

Только PostgreSQL материализует сырую колонку-запись в кортеж или именованный composite. У SQL Server,
MySQL/MariaDB, SQLite и контекста in-memory нет серверного row/composite-типа результата, а ClickHouse уже
читает свою нативную колонку `tuple(...)` как `System.Tuple<...>`.

### Несколько наборов результатов

Каждый вызов `Read<T>()` переходит к следующему набору результатов и материализует все его строки. Уже прочитанные наборы больше не возвращаются. Когда следующего набора нет, `Read<T>()` бросает `InvalidOperationException`. Чтобы читать наборы с разными типами элементов, перечисляйте сам объект результата (см. [Курсоры наборов результатов](#курсоры-наборов-результатов)).

```csharp
using var result = dataSession.ExecuteRaw("select 1 as a; select 2 as b");

IReadOnlyList<int> first = result.Read<int>();   // [1]
IReadOnlyList<int> second = result.Read<int>();  // [2]
// result.Read<int>(); бросает InvalidOperationException
```

#### Курсоры наборов результатов

Позиционный `Read<T>()` всегда читает *следующий* набор как тот же самый `T`, поэтому он не справляется с командой, чьи наборы требуют разных типов элементов. Перечисление самого объекта результата вместо этого выдаёт наборы результатов со столбцами как курсоры [`ResultSet`](xref:NextORM.Core.ResultSet); каждый курсор читает **свой** набор с собственным `T` — нетерпеливо через `Read<T>()` или лениво через `ReadAsync<T>(ct)`. Асинхронный двойник — `await foreach (var set in result)`. Та же модель курсоров и те же правила обхода ниже действуют и для [`BatchResult`](25-sql-batch.md#несколько-наборов-результатов).

```csharp
using var result = dataSession.ExecuteRaw("select 1 as id; select 'two' as label");

foreach (var set in result)
{
    if (set.Index == 0)
    {
        IReadOnlyList<int> ids = set.Read<int>();            // [1]
    }
    else
    {
        IReadOnlyList<string> labels = set.Read<string>();   // ["two"]
    }

    // ...либо асинхронно:
    // await foreach (var value in set.ReadAsync<int>(cancellationToken)) { }
}
```

Курсор предоставляет:

- `Index` — его 0-based позиция только среди наборов **со столбцами**.
- `FieldCount` — число столбцов в наборе.
- `ColumnNames` — снимок, взятый при создании курсора; остаётся валидным после того, как внешний обход продвинулся.
- `Read<T>()` / `ReadAsync<T>(ct)` — одноразовое чтение этого набора (нетерпеливое или ленивое).

Правила обхода:

- **Одноразовый и однонаправленный.** Повторное перечисление объекта результата или смешивание перечисления с позиционными `Read<T>()`/`ReadAsync<T>()` бросает `InvalidOperationException`. Каждый набор можно прочитать один раз; повторное чтение или курсор, использованный после того как внешний обход продвинулся или завершился, бросает `InvalidOperationException`. Курсор, владеющий результат которого освобождён, бросает `ObjectDisposedException`.
- **Наборы без столбцов пропускаются.** Ведущие, промежуточные и замыкающие наборы без столбцов (DDL/DML) пропускаются и не влияют на `Index`; набор со столбцами, но без строк всё равно выдаётся. Непрочитанные строки текущего набора автоматически отбрасываются при продвижении обхода, поэтому следующий набор читается целиком.
- **Отмена.** `await foreach (var set in result.WithCancellation(ct))` отменяет внешний обход; `set.ReadAsync<T>(ct)` соблюдает собственный токен. Отмена бросает `OperationCanceledException` и окончательно завершает обход.
- **Выходные параметры.** `OutputParameters`/`ReturnValue` остаются доступными после исчерпания наборов, но чтение их первыми закрывает читатель, поэтому последующее перечисление бросает `InvalidOperationException`; обращение к выходным параметрам во время активного обхода отклоняется.
- **Владение.** Освобождение внешнего перечислителя (например, `break` в `foreach`) инвалидирует его курсоры, но не освобождает `ProcedureResult`; `using`/`await using` по-прежнему освобождают читатель и команду.

Буферизующий `ReadAllAsync`, материализующий все наборы сразу, намеренно не предоставляется: обход однонаправленный и потребляет по одному набору за раз.

В отличие от потокового `ProcedureResult`, [`BatchResult`](25-sql-batch.md#несколько-наборов-результатов) перечисляет нетерпеливый буфер в памяти через тот же интерфейс курсоров и те же правила обхода; он не владеет читателем и не освобождается.

### Асинхронное выполнение

`ExecuteRawAsync` открывает читатель асинхронно; `ReadAsync<T>()` возвращает `IAsyncEnumerable<T>` по строкам текущего набора. `await using` асинхронно освобождает результат. Параметр `params` обязан быть последним, поэтому `CancellationToken` нельзя совместить с развёрнутой формой: передавайте токен коллекционной формой `ExecuteRawAsync(sql, [p1, p2], cancellationToken)` либо используйте развёрнутую форму без токена `ExecuteRawAsync(sql, new ProcedureParameter(...))`.

```csharp
await using var result = await dataSession.ExecuteRawAsync(
    "select id from simple_entity order by id",
    Array.Empty<ProcedureParameter>(),
    cancellationToken);

var ids = new List<int>();
await foreach (var id in result.ReadAsync<int>(cancellationToken))
    ids.Add(id);
```

### Выходные параметры и возвращаемое значение

[`ProcedureParameter`](xref:NextORM.Core.ProcedureParameter) описывает имя, значение и параметры ADO.NET `Direction`, `DbType`, `Size` и `TypeName`:

```csharp
public readonly record struct ProcedureParameter(
    string Name,
    object? Value,
    ParameterDirection Direction = ParameterDirection.Input,
    DbType? DbType = null,
    int? Size = null,
    string? TypeName = null);
```

Выходные параметры и возвращаемое значение объявляются через направление. ADO.NET заполняет их только после закрытия читателя, поэтому `OutputParameters` и `ReturnValue` закрывают читатель **при первом обращении** и отбрасывают ещё не прочитанный набор результатов. Пример ниже рассчитан на SQL Server (`exec` с выходными параметрами); поддержку обеспечивает базовый провайдер ADO.NET:

```csharp
using var result = dataSession.ExecuteRaw(
    "exec @result = dbo.usp_Add @a = @a, @b = @b, @sum = @sum output",
    [
        new ProcedureParameter("result", null, ParameterDirection.ReturnValue),
        new ProcedureParameter("a", 2),
        new ProcedureParameter("b", 3),
        new ProcedureParameter("sum", null, ParameterDirection.Output, DbType.Int32),
    ]);

var sum = result.OutputParameters[0].Value;   // closes the reader and returns 5
var returnValue = result.ReturnValue;         // same snapshot
```

`OutputParameters` — это `IReadOnlyList<ProcedureOutputParameter>` (`Name`, `Value`, `Direction`); `DBNull` нормализуется в `null`. `ReturnValue` — значение параметра `ParameterDirection.ReturnValue`, или `null`, если он не объявлен. Оба свойства возвращают снимок, поэтому живой `DbParameter` наружу не выдаётся.

`ReturnValue` заполняется только для **типа команды хранимой процедуры** (см. [`ExecuteProcedure`](#хранимые-процедуры-executeprocedure)) и только там, где у провайдера есть статус возврата (SQL Server). Текстовая команда, например `EXEC`, зависит от провайдера и обычно оставляет его незаданным — захватывайте значение через параметр `ParameterDirection.Output`.

`TypeName` (имя типа провайдера для структурированного / табличного параметра) поддерживается **только в SQL Server**, где он также помечает параметр `SqlDbType.Structured`. Он по-прежнему работает с устаревшим значением `DataTable`/`IEnumerable<SqlDataRecord>`, но рекомендуемая точка входа — [`ProcedureParameter.Table<T>`](#табличные-параметры). PostgreSQL, MySQL/MariaDB, SQLite и ClickHouse отклоняют `TypeName` через `ArgumentException` (они эмулируют табличный параметр связанным массивом или JSON-документом, и именованного типа у них нет); только в in-memory табличных параметров нет вовсе.

### Хранимые процедуры (`ExecuteProcedure`)

Хранимая процедура вызывается по имени через выделенный API, который отправляет команду с `CommandType.StoredProcedure`:

```csharp
// DataSession и роль IRawCommandExecutor на IDataSession
public ProcedureResult ExecuteProcedure(string name, params IReadOnlyList<ProcedureParameter> parameters);

// async: у развёрнутой формы нет токена; CancellationToken передаётся коллекционной формой
public Task<ProcedureResult> ExecuteProcedureAsync(string name, params IReadOnlyList<ProcedureParameter> parameters);
public Task<ProcedureResult> ExecuteProcedureAsync(string name, IReadOnlyList<ProcedureParameter> parameters, CancellationToken cancellationToken = default);

// перегрузка без параметров для асинхронного IDataSession
public static Task<ProcedureResult> ExecuteProcedureAsync(this IDataSession dataSession, string name, CancellationToken cancellationToken = default);
```

> **SQL-инъекция.** `name` **не** заключается в кавычки, не экранируется и не параметризуется — он подставляется как текст команды. Никогда не передавайте недоверенный ввод как имя процедуры. Имена параметров передаются без префикса провайдера (например `@` в SQL Server).

Результат — тот же [`ProcedureResult`](xref:NextORM.Core.ProcedureResult), что и у `ExecuteRaw`: `Read<T>()`/`ReadAsync<T>()` читают наборы результатов процедуры по порядку, а `OutputParameters`/`ReturnValue` закрывают читатель при первом обращении. Поддержка объявляется через [`ISqlDialect.SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures): **SQL Server, PostgreSQL и MySQL/MariaDB** выполняют процедуры; **SQLite, libSQL, ClickHouse и in-memory** бросают `NotSupportedException` до открытия соединения.

```csharp
// SQL Server: собственный статус возврата процедуры приходит через параметр ReturnValue.
using var result = dataSession.ExecuteProcedure(
    "dbo.usp_Add",
    [
        new ProcedureParameter("result", null, ParameterDirection.ReturnValue, DbType.Int32),
        new ProcedureParameter("a", 2, DbType.Int32),
        new ProcedureParameter("b", 3, DbType.Int32),
        new ProcedureParameter("sum", null, ParameterDirection.Output, DbType.Int32),
    ]);

var outputs = result.OutputParameters;   // "sum" -> 5
var returnValue = result.ReturnValue;    // статус возврата процедуры
```

| Провайдер | Генерируемый вызов | Примечания |
|---|---|---|
| SQL Server | `exec name ...` | Параметры `Output`/`InputOutput` и параметр `ReturnValue` для собственного статуса возврата процедуры. |
| PostgreSQL | `CALL name(...)` | Вызывает **процедуры** (PostgreSQL 11+) и только их. Значение параметра `INOUT`/`OUT` возвращается столбцом строки результата, и Npgsql копирует его в `OutputParameters` при закрытии читателя — поэтому для процедуры с `INOUT` `OutputParameters` заполнен. Для **функции** используйте `ExecuteRaw`. |
| MySQL / MariaDB | `CALL name(...)` | Параметры `IN`, `OUT` и `INOUT` (`OutputParameters`), а также наборы результатов через `Read<T>()`. Возвращаемого значения нет. |
| SQLite / libSQL / ClickHouse / in-memory | — | `NotSupportedException` (capability равна `false`). |

Функция PostgreSQL вызывается через `ExecuteRaw`:

```csharp
using var result = dataSession.ExecuteRaw("select f(@a) as value", [new ProcedureParameter("a", 21)]);
var value = result.Read<int>()[0];
```

### Табличные параметры

Таблицу можно передать **параметром** (а не источником `FROM`) через фабрики `ProcedureParameter.Table<T>`, которые создают входной параметр с набором строк `IEnumerable<T>`:

```csharp
public static ProcedureParameter Table<T>(string name, IEnumerable<T> rows);
public static ProcedureParameter Table<T>(string name, string typeName, IEnumerable<T> rows);
```

Например, скалярный набор связывается с одним столбцом, а набор сущностей — по одному столбцу на отображаемое свойство:

```csharp
var ids = ProcedureParameter.Table("ids", new[] { 1, 2, 3 });   // один столбец int

var employees = ProcedureParameter.Table("rows", new[]          // по столбцу на отображаемое свойство
{
    new TvpRow { Id = 1, Name = "alpha" },
    new TvpRow { Id = 2, Name = "beta" },
});
```

Далее параметр передаётся в `ExecuteRaw`/`ExecuteProcedure` как любой другой входной параметр; SQL, потребляющий его, зависит от провайдера (см. таблицу и примеры по провайдерам ниже).

* **Тип строки.** **Скалярный** тип строки (примитив, `string`, `decimal`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly`, `TimeSpan`, `byte[]`, перечисление или nullable от них) связывается с одним столбцом. Любой другой тип считается **отображаемой сущностью**: столбцы — это её невычисляемые отображаемые свойства в порядке метаданных, **включая identity-столбцы** (то же отображение, что и у bulk insert). Свойство `Range<T>` отображается на два столбца и не поддерживается.
* **Capability.** Признак [`ISqlDialect.SupportsTableValuedParameters`](xref:NextORM.Core.ISqlDialect.SupportsTableValuedParameters) включает возможность: **SQL Server** связывает нативно, **PostgreSQL, MySQL/MariaDB и SQLite** эмулируют типизированным массивом или JSON-документом, **ClickHouse** эмулирует связанным `Array(T)`/`Array(Tuple(...))`, разворачиваемым на сервере через `arrayJoin(@p)`, а `NotSupportedException` бросают **in-memory и libSQL**.
* **`TypeName`** — **только SQL Server** (пользовательский табличный тип). PostgreSQL, MySQL/MariaDB, SQLite и ClickHouse отклоняют его через `ArgumentException`; там вызывайте `Table(name, rows)`.
* **Точность/масштаб decimal.** Столбец `decimal` отображаемой сущности может объявить точность/масштаб атрибутом [`DecimalPrecision`](xref:NextORM.Core.DecimalPrecisionAttribute) (`[DecimalPrecision(12, 4)]`) или fluent-методом `Property(x => x.Amount).DecimalPrecision(12, 4)`. Пара провайдер-нейтральна и валидируется относительно типа, фактически связываемого для столбца, как precision `1..38` и `0 <= scale <= precision` (максимум SQL Server). Требуется связанный провайдерный тип `decimal`: не-`decimal` модель, отображённая через конвертер значений в `decimal`, принимается, а `decimal`-модель, отображённая в не-`decimal` представление (конвертер в `string` или отображение `JsonColumn`), отклоняется. Пара вне диапазона бросает `ArgumentOutOfRangeException` (имя параметра — `precision` или `scale`); не-`decimal` связанный тип или пара с объявлением только одного из precision/scale бросает `InvalidOperationException`. Тогда SQL Server связывает столбец как `decimal(precision, scale)`, а ClickHouse — как `Decimal(precision, scale)`; без объявления действует дефолт провайдера (SQL Server `decimal(38,18)`, ClickHouse `Decimal(38, 10)`). У скалярного типа строки `decimal` нет свойства для аннотации, поэтому он сохраняет дефолт провайдера.
* **Fluent-отображение и атрибуты.** Объявление хотя бы одного свойства через fluent (`Property(x => ...)`) отображает **только** свойства, объявленные в билдере для этой сущности; атрибуты (`[Column]`, [`DecimalPrecision`](xref:NextORM.Core.DecimalPrecisionAttribute) и остальные) на свойствах, которые не были объявлены, не строятся автоматически и игнорируются. Объявите в билдере каждое нужное свойство либо полностью полагайтесь на атрибуты и не объявляйте свойства через fluent.
* **Конвертеры значений в `TimeSpan`.** Общий шов записи позволяет конвертеру владеть провайдерным представлением — сконвертированный `TimeSpan` связывается как есть, без приведения к целочисленной единице длительности. У табличного параметра нет нативного связывания длительности на провайдерах без типа длительности (SQL Server, SQLite, ClickHouse), поэтому столбец отображаемой сущности, конвертер которого нацелен на `TimeSpan`, отклоняется через `NotSupportedException` при построении столбцов: связывайте сконвертированное значение как его целочисленное хранение. В PostgreSQL `interval` и MySQL/MariaDB `TIME` нативны и сохраняют сконвертированное значение. Это только **запись**: чтение колонки **сущности** из сырого SQL идёт по обычному правилу маппера — PostgreSQL `interval`, значение которого несёт ненулевую месячную составляющую (любого знака), в колонку `TimeSpan` бросает `InvalidCastException`, а значение с нулевыми месяцами конвертируется точно, — тогда как скалярный (`ExecuteScalar<T>`), сырые scalar/composite- и JSON-пути под это правило не подпадают.
* **Пустой набор.** Пустая последовательность допустима и связывается с пустой таблицей.
* `name`/`rows` валидируются (`ArgumentException` для пустого имени, `ArgumentNullException` для null-последовательности), а табличный параметр доступен только на вход.

SQL, потребляющий параметр, зависит от провайдера:

| Провайдер | Как связывается `T` | Пример SQL с `@p` |
|---|---|---|
| SQL Server | `SqlDbType.Structured` + `TypeName` (пользовательский табличный тип), поток `SqlDataRecord` | `select sum(value) as total from @p` |
| PostgreSQL | скаляр → типизированный массив; сущность → документ `jsonb` | `select sum(x) as total from unnest(@p) as x` / `select x."Id", x."Name" from jsonb_to_recordset(@p) as x("Id" int, "Name" text)` |
| MySQL / MariaDB | JSON-документ | `select t.Id, t.Name from JSON_TABLE(@p, '$[*]' COLUMNS(Id INT PATH '$.Id', Name varchar(100) PATH '$.Name')) as t` |
| SQLite | JSON-документ | `select value from json_each(@p)` / `select json_extract(value, '$.Id') as Id from json_each(@p)` |
| ClickHouse | связанный `Array(T)` (скаляр) / `Array(Tuple(...))` (сущность), разворачиваемый через `arrayJoin` | `select arrayJoin(@p) as value` / `select t.1, t.2 from (select arrayJoin(@p) as t)` |
| libSQL | — | `NotSupportedException` |
| In-memory | — | `NotSupportedException` |

SQL Server требует пользовательский табличный тип:

```sql
create type dbo.IdList as table (value int not null);
```

```csharp
using var result = dataSession.ExecuteRaw(
    "select sum(value) as total from @p",
    [ProcedureParameter.Table("p", "dbo.IdList", new[] { 1, 2, 3 })]);

var total = result.Read<int>()[0];   // 6
```

В SQL Server тип CLR каждого столбца выбирает фиксированный тип T-SQL (пользовательский табличный тип должен совпасть по порядку столбцов):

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

Столбец `decimal` использует точность/масштаб, объявленные через `[DecimalPrecision]` или fluent-отображение, по умолчанию — `decimal(38,18)`. Для другой точности/масштаба у любого другого типа или длины строки, отличной от `max`, объявите пользовательский табличный тип явно и передайте устаревший `DataTable` с `ProcedureParameter.TypeName` вместо фабрики `Table<T>`.

Эмулирующие провайдеры (PostgreSQL, MySQL/MariaDB, SQLite) сериализуют строки в JSON по таким правилам: `null` → JSON `null`, `DateTime`/`DateTimeOffset` → строки ISO-8601, `DateOnly` → `yyyy-MM-dd`, `TimeOnly` → `HH:mm:ss.fffffff`, `TimeSpan` → инвариантная форма `c`, если у провайдера есть нативный тип длительности (PostgreSQL `interval`, MySQL/MariaDB `TIME`), иначе — его хранимое целое (объявленная единица длительности или тики, например в SQLite), `Guid` → форма `D`, `byte[]` → base64, перечисления → число базового типа, а `NaN`/`±∞` → `NotSupportedException` (нет JSON-представления). Эти JSON-правила относятся к **записи** табличного параметра и не покрываются правилом маппера interval → `TimeSpan`, которое действует для смэппированных колонок сущности (включая чтение сущности из сырого SQL).

В PostgreSQL набор сущностей — это документ `jsonb`, ключи объектов которого равны отображаемым именам столбцов:

```csharp
using var result = dataSession.ExecuteRaw(
    "select x.\"Id\", x.\"Name\" from jsonb_to_recordset(@rows) as x(\"Id\" int, \"Name\" text)",
    [ProcedureParameter.Table("rows", employees)]);
```

В ClickHouse скалярный набор — нативный `Array(T)`, а набор сущностей — `Array(Tuple(...))`; сервер разворачивает и то, и другое через `arrayJoin`. У скалярного набора есть типизированный источник — `FromArrayJoin` по захваченному массиву, а набор сущностей разворачивается сырым SQL ниже:

```csharp
public sealed class TvpRow
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

// скалярный набор -> типизированный источник arrayJoin по захваченному массиву
var ids = new[] { 3, 1, 2 };
var values = dataSession.FromArrayJoin(() => ids)
    .OrderBy(r => r.Value)
    .Select(r => r.Value)
    .ToList();   // [1, 2, 3]

// набор сущностей -> select t.1, t.2 from (select arrayJoin(@rows) as t)
using (var result = dataSession.ExecuteRaw(
    "select t.1 as Id, t.2 as Name from (select arrayJoin(@rows) as t) order by Id",
    [ProcedureParameter.Table("rows", new[]
    {
        new TvpRow { Id = 2, Name = "beta" },
        new TvpRow { Id = 1, Name = null },
    })]))
{
    var rows = result.Read<TvpRow>();
}
```

В ClickHouse нет хранимых процедур, поэтому табличный параметр-сущность потребляется SQL из `ExecuteRaw`/`ExecuteRawAsync`, вызывающим `arrayJoin` — `ExecuteProcedure` там бросает `NotSupportedException` ([`SupportsStoredProcedures`](xref:NextORM.Core.ISqlDialect.SupportsStoredProcedures)); скалярный набор вместо этого использует типизированный источник `FromArrayJoin` из примера выше, который связывает захваченный массив тем же единственным параметром-массивом. Провайдер задаёт драйверу явный `ClickHouseType`, оборачивая nullable-колонку в `Nullable(...)`, поэтому null-элемент и пустой массив переживают круговой путь; пустой набор связывается пустым массивом, а null-элементы, nullable-колонки и пустые наборы покрыты тестами провайдера. Поддерживаются только CLR-типы с маппингом на ClickHouse (набор скалярных колонок: целочисленные типы, `float`/`double`, `decimal` как `Decimal(38, 10)`, `bool`, `string`/`char`, `Guid`, `DateTime`/`DateTimeOffset`/`DateOnly`, перечисление как его базовое число; `TimeOnly` связывается как `String` в инвариантном формате `HH:mm:ss.fffffff`, `TimeSpan` — как `Int64` в объявленной единице длительности (по умолчанию тики), `byte[]` — как `String`); любой другой тип колонки бросает `NotSupportedException`. Колонка `decimal` связывается как `Decimal(38, 10)` по умолчанию либо как объявленный `Decimal(precision, scale)`. Скалярный `sbyte`/`ushort`/`uint`/`ulong` связывается как нативный `Int8`/`UInt16`/`UInt32`/`UInt64`, а `char` — как `String` — тот же тип ClickHouse, что и у соответствующей колонки сущности. Колонка `byte[]` связывается как `String`, поэтому читатель строк возвращает её как `string`, а не `byte[]` — не полагайтесь на круговой путь `byte[]`. Весь набор связывается одним параметром-массивом — это не потоковый и не бинарный bulk-путь, поэтому очень большие наборы оставляйте API массовой вставки провайдера.

### Сопоставление, параметры и кэширование

* **Кэш мапперов — по форме, не по SQL.** Маппер результатов кэшируется по упорядоченным именам столбцов читателя и типу результата, поэтому две инструкции с одинаковой формой делят один маппер, а произвольный текст SQL не разрастает кэш. Значения параметров по-прежнему лучше передавать как [`ProcedureParameter`](xref:NextORM.Core.ProcedureParameter), а не встраивать — и ради защиты от инъекций, и чтобы текст SQL оставался стабильным.
* **Сопоставление.** `T` — либо скаляр (столбец 0), либо отображаемая сущность с конструктором без параметров. Любой другой тип бросает `NotSupportedException`.
* **Службы контекста.** Сырые команды идут через тот же исполнитель, что и остальной контекст, поэтому они учитывают текущую транзакцию, таймаут команды, интерцепторы и логирование.
* **Поддержка провайдеров.** Контекст in-memory не поддерживает сырые команды и бросает `NotSupportedException`. Хранимые процедуры требуют `ISqlDialect.SupportsStoredProcedures` (SQL Server, PostgreSQL, MySQL/MariaDB); SQLite, libSQL и ClickHouse бросают `NotSupportedException` до открытия соединения. Табличные параметры требуют `ISqlDialect.SupportsTableValuedParameters` (SQL Server, PostgreSQL, MySQL/MariaDB, SQLite, ClickHouse); in-memory и libSQL бросают `NotSupportedException`.

## Различия между провайдерами

| Провайдер | Поведение |
|---|---|
| SQLite | Инструкция передаётся дословно; параметры связываются по имени (`@name` работает с `Microsoft.Data.Sqlite`; генерируемый SQL обычно использует `$name`). |
| libSQL | Инструкция передаётся дословно; параметры связываются по имени (`$name`). |
| SQL Server | Инструкция передаётся дословно; параметры `@name`. |
| PostgreSQL | Инструкция передаётся дословно; параметры `@name`. |
| MySQL | Инструкция передаётся дословно; параметры `@name`. |
| MariaDB | Инструкция передаётся дословно; параметры `@name`. |
| ClickHouse | Инструкция передаётся дословно; параметры `@name` (драйвер переписывает их в `{name:Type}`). |
| In-memory | [`PrepareFromSql`](xref:NextORM.Core.EntityExtensions.PrepareFromSql``1(NextORM.Core.EntityBuilder{``0},System.String)) и [`FromSql`](xref:NextORM.Core.DataSessionExtensions.FromSql(NextORM.Core.IDataSession,System.String,System.Object)) не поддерживаются ([`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) бросает `NotSupportedException`); для необработанных инструкций используйте SQL-провайдер. |

## Администрирование сервера PostgreSQL

NextORM строит и выполняет запросы приложения и может отправлять SQL, написанный вызывающим кодом. В NextORM нет специализированных fluent-билдеров для `REPACK`, администрирования логической репликации или autovacuum. Если вы отправляете административную команду через `ExecuteRaw`, PostgreSQL определяет, доступна ли она и разрешена ли в этом сеансе и транзакции. Выполнение raw SQL не гарантирует поддержку конкретной команды. Серверные политики, например autovacuum, настраивайте средствами администрирования PostgreSQL.

Для чтения системного представления можно передать собственный запрос через общий механизм raw SQL; это не специализированный API для системных представлений. В [примере с тегами запросов](15-query-hints.md) представление `pg_stat_activity` используется для поиска помеченных команд. Документированные [системные функции PostgreSQL](../scalar-functions/09-system-functions.md) — отдельный API: функции чтения `pg_*` не являются отображениями системных представлений.

Для настроек времени выполнения `current_setting` читает значение, `set_config` задаёт его на время транзакции или сеанса, а `pg_settings_get_flags` возвращает флаги указанной настройки. Эти функции не управляют постоянной конфигурацией сервера. Улучшения планировщика, ввода-вывода и проверок внешних ключей в PostgreSQL не требуют нового API NextORM.

### PostgreSQL 19: WAIT FOR LSN

Если ваше приложение пишет на основной сервер PostgreSQL 19 и читает с асинхронной реплики, см. требования к применению журнала в описании [команды WAIT](https://www.postgresql.org/docs/19/sql-wait.html). Методы NextORM `ExecuteRaw` и `ExecuteRawAsync` отправляют написанный вами SQL через соединение контекста данных. Они не выбирают реплику, не фиксируют позицию записи и не управляют повторными попытками или переключением при отказе. Наличие общего API для raw SQL не подтверждает интеграцию NextORM с этим сценарием на реплике.

1. После фиксации записи на основном сервере получите и сохраните целевую позицию в журнале (LSN) не раньше конца записи о фиксации нужной транзакции.
2. Самостоятельно выберите соединение с репликой PostgreSQL 19. На реплике, которая будет обслуживать чтение, выполните `WAIT FOR LSN` как команду верхнего уровня до получения снимка или взятия блокировок запросом чтения. Выполняйте ожидание вне блока транзакции или первой командой в нём. Режим по умолчанию `standby_replay` ждёт применения журнала предзаписи (WAL) до целевой позиции; запись или сброс WAL на диск сами по себе не означают его применения.
3. Задайте положительный серверный `TIMEOUT`, чтобы ограничить ожидание. Нулевое или отсутствующее значение означает неограниченное ожидание на сервере. При таймауте или повышении реплики до достижения цели считайте ожидание неуспешным и не переходите к чтению. С `NO_THROW` проверяйте возвращаемый статус: `success`, `timeout` или `not in recovery`. Без этой опции PostgreSQL сообщает об ошибке при таймауте или повышении реплики во время ожидания. Другие ошибки по-прежнему возможны.
4. Читайте с выбранной реплики только после успешного ожидания и с новым снимком. Если ожидание не удалось либо роль сервера или временная шкала изменилась, перед повтором или выбором резервного варианта проверьте сервер назначения и актуальность целевого LSN. PostgreSQL сравнивает числовые значения LSN, а не временные шкалы; при необходимости приложение проверяет временную шкалу самостоятельно.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCM-001`](../features/index.md#dcm-001) | Параметризованная команда `ExecuteRaw` |
| [`DCM-002`](../features/index.md#dcm-002) | Вызов хранимой процедуры (`ExecuteProcedure`) |
| [`DCM-003`](../features/index.md#dcm-003) | Табличный параметр `ProcedureParameter.Table` |
| [`QSL-001`](../features/index.md#qsl-001) | Сырой табличный источник `FromSql` |
| [`QSL-002`](../features/index.md#qsl-002) | Замена SQL типизированного запроса (`WithSql`) |
| [`QSL-003`](../features/index.md#qsl-003) | SQL-параметры в `FromSql` |

## См. также

* [Кэш планов и переиспользование](../engine/03-plan-cache-and-reuse.md) — способы переиспользования запросов.
* [Скалярные функции](../scalar-functions/index.md) — оставайтесь в LINQ вместо перехода к необработанному SQL.
* [Обзор провайдеров](../connecting-providers/overview.md) — заполнитель параметра для каждого провайдера.

---

Source: `src/nextorm.core/Query/Commands/QueryCommandExtensions.cs:7`, `src/nextorm.core/Builders/Entity/EntityExtensions.cs:5`, `src/nextorm.core/Query/RawSqlOverride.cs:3`, `src/nextorm.core/DataSession/InMemory/InMemoryDataSession.cs:634`, `src/nextorm.core/DataSession/DataSessionExtensions.cs` (`FromSql`), `src/nextorm.core/DataSession/Sql/SqlSourceRenderer.cs` (`MakeRawSqlSource`);
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:671`, `:698`, `:713`;
`src/nextorm.core/DataSession/Procedures/ProcedureParameter.cs`, `src/nextorm.core/DataSession/Procedures/ProcedureResult.cs`, `src/nextorm.core/DataSession/Roles/IRawCommandExecutor.cs` (`ExecuteRaw`/`ExecuteRawAsync`/`ExecuteProcedure`/`ExecuteProcedureAsync`, включая expanded-перегрузки с `params`), `src/nextorm.core/DataSession/DataSession.cs` (конкретные реализации тех же перегрузок сырых команд), `src/nextorm.core/DataSession/Dialect/ISqlDialect.cs` (`SupportsStoredProcedures`, `SupportsTableValuedParameters`), `tests/nextorm.sqlite.tests/Raw/RawCommandTests.cs`, `tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.Raw.cs`, `tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.StoredProcedures.cs`, `src/nextorm.core/DataSession/Parameters/TableParameterValue.cs`, `src/nextorm.core/DataSession/Parameters/TableParameterBinder.cs`, `src/nextorm.core/DataSession/Procedures/ProcedureParameter.cs` (`Table<T>`), `src/nextorm.sqlserver/SqlServerDataSession.cs`, `src/nextorm.postgres/PostgresDataSession.cs`, `src/nextorm.mysql/MySqlDataSession.cs`, `src/nextorm.sqlite/SqliteDataSession.cs`, `src/nextorm.clickhouse/ClickHouseDataSession.cs`, `tests/nextorm.clickhouse.tests/Raw/TableValuedParameterTests.cs`, `tests/nextorm.integration.tests/ClickHouse/ClickHouseTableValuedParameterTests.cs`.

## PostgreSQL 19: EXPLAIN с данными ввода-вывода

Чтобы получить план PostgreSQL 19 через `EXPLAIN (ANALYZE, IO)`, передайте собственную команду в `ExecuteRaw`. `ANALYZE` выполняет команду; для диагностики используйте доверенный `SELECT` только для чтения, если побочные эффекты не нужны. Формат JSON возвращает текст плана в одной строке результата. Поля ввода-вывода зависят от узла сканирования и фактической активности; `IO` не гарантирует ненулевых счётчиков.

```csharp
using var result = dataSession.ExecuteRaw("EXPLAIN (ANALYZE, IO, FORMAT JSON) SELECT 42");
string plan = result.Read<string>()[0];
```

Этот вызов обходит планировщик и кэш планов NextORM. Он не дописывает опции к LINQ-запросу или уже подготовленной команде NextORM. Если в том же сеансе явно отправить `EXPLAIN ... EXECUTE` для подготовленной сервером команды, PostgreSQL может повторно использовать её план; это не доказывает новое планирование. `Hint()` остаётся отдельным путём комментариев для `pg_hint_plan`, а не опцией EXPLAIN.
