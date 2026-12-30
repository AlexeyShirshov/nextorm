# Сущности и метаданные

> На этой странице вы узнаете, как связать тип CLR с таблицей, а его свойства — со столбцами. Начните с соглашений и добавляйте атрибуты или настройку в коде, если имена в базе отличаются. Чтобы запросить таблицу без типа сущности, используйте [`TableAlias`](xref:NextORM.Core.TableAlias).

**Предварительные требования:** [Установка](01-installation.md) · [Быстрый старт](02-quickstart.md).

## Обзор

Метаданные сущности ([`IEntityMetadata`](xref:NextORM.Core.IEntityMetadata)) описывают, как тип .NET
сопоставляется с таблицей базы данных. В них входят имя таблицы и схемы, соответствие свойств
столбцам, первичный ключ, преобразователи значений, связи и глобальные фильтры запросов.
По этому описанию NextORM строит SQL и преобразует строки результата в объекты .NET.

Выберите способ отображения, подходящий вашей модели:

1. **Начните с соглашений**, если имена CLR-типа и свойств совпадают с именами в базе. `From<T>()`
   построит отображение по форме типа и закэширует его. См. [Типы без атрибутов](#типы-без-атрибутов).
2. **Добавьте атрибуты** (`[SqlTable]`, `[Column]` и при необходимости `[Table]`), если хотите
   хранить настройки рядом с классом или интерфейсом.
3. **Настройте отображение в коде** с помощью `From<T>(cfg => …)`, если предпочитаете задавать его
   через цепочку методов.
4. **Обойдитесь без типа сущности**, если нужен разовый запрос по имени таблицы и столбцов. Начните
   с `From("table")` и читайте столбцы через [`TableAlias`](xref:NextORM.Core.TableAlias).

Имена, построенные по соглашению, можно привести к написанию базы данных с помощью
[соглашения об именовании](#соглашения-об-именовании). Имена из атрибутов и настройки в коде
используются дословно.

Если схема уже существует, можно [сгенерировать классы с маппингом и контекст
репозиториев](05-existing-database.md) вместо того, чтобы писать начальный маппинг вручную.

### Где NextORM хранит метаданные

NextORM определяет отображение, когда метаданные типа нужны впервые, например при вызове
`From<T>()`. Результат для варианта по умолчанию хранится в памяти процесса в
[`DataSessionCache.Metadata`](xref:NextORM.Core.DataSessionCache.Metadata) с ключом по типу CLR.
SQL-контексты и in-memory-контексты используют общий кэш. Пока в кэше есть отображение для `T`,
вызовы `From<T>()` и `From<T>(cfg => …)` используют его и не запускают новый делегат настройки.

[`DataSessionCache.Clear()`](xref:NextORM.Core.DataSessionCache.Clear) удаляет построенные
отображения. Подробнее см. [Управление кэшем](../engine/03-plan-cache-and-reuse.md#управление-кэшем).

### Инициализация метаданных без запроса и базы данных

[`EntityMetadataModels`](xref:NextORM.Core.EntityMetadataModels) строит и публикует отображения до
первого запроса, без создания контекста данных и подключения к базе данных. `Discover` определяет
область моделей — явные типы плюс подходящие типы из переданных сборок с непосредственным атрибутом
`[Table]` или `[SqlTable]` — и использует тот же контракт области, что и обнаружение моделей для
миграций:

```csharp
using NextORM.Core;

var metadata = EntityMetadataModels.Initialize(
    [typeof(Order).Assembly],
    typeof(ImportLog));   // явному POCO не нужны атрибут таблицы или регистрация
```

Обнаружение по сборкам включает закрытые интерфейсы и закрытые неабстрактные классы, пропуская
открытые generic-типы, абстрактные и неаннотированные типы. Явные типы включаются независимо от
атрибутов и просканированных сборок, а обнаружение никогда не читает кэш метаданных, поэтому тип,
ранее разрешённый через `From<T>()`, не становится найденной моделью. `Initialize` принимает список
типов моделей, `MappingVariant` или ваш `DataSessionBuilder` (с необязательным явным вариантом),
чтобы разрешение использовало настройки провайдера и варианта приложения. Уже опубликованные
отображения (включая fluent-настройки), сгенерированные метаданные и startup-регистрации
применяются так же, как при обычном разрешении; инициализация не продлевает срок жизни кэша.
Обнаружение и построение метаданных через отражение требуют сохранённых reflection-метаданных,
поэтому в приложениях с trimming или Native AOT передавайте явный список моделей.

Если тип не зарегистрирован, его нельзя использовать как источник `FROM`: NextORM выбросит
[`BuildSqlCommandException`](xref:NextORM.Core.BuildSqlCommandException) с именем типа.

## Атрибуты

`[SqlTable]` (в [`NextORM.Core`](xref:NextORM.Core)) задаёт имя таблицы; `[Column]` из `System.ComponentModel.DataAnnotations.Schema` задаёт имя столбца. `[Table]` из того же пространства имён также распознаётся как альтернатива `[SqlTable]`.

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [Column("id")]
    int Id { get; set; }
}
```

```sql
select id
 from simple_entity
```

* **Имя таблицы** - берётся из `[SqlTable]` (предпочтительно) или `[Table]`. Когда нет ни того, ни другого,
  используется имя типа CLR, так что `SimpleEntity` отображается на `SimpleEntity`. Поиск атрибута проходит
  по типу, а затем по его интерфейсам; при наличии обоих побеждает атрибут на интерфейсе.
* **Имя столбца** - берётся из `[Column]`, если он есть, иначе имя свойства используется дословно.
  При отображении классов по соглашениям свойства только для чтения пропускаются. Для интерфейсных
  сущностей со сгенерированной реализацией NextORM отображает и такие свойства.
* **`[Key]` и `[DatabaseGenerated]`** - `KeyAttribute` помечает первичный ключ, а
  `DatabaseGeneratedAttribute` - столбец, генерируемый базой данных (`DatabaseGeneratedOption.Identity`
  или `.Computed`). Запросы их игнорируют, но билдер вставки читает их: столбцы identity/computed
  исключаются из записываемых значений (см. [Изменение данных (INSERT)](../guide/17-insert-statement.md)).
  Если ключ не объявлен, свойство с именем `Id` или `<TypeName>Id` считается ключом по соглашению.
* **Бинарные столбцы** - свойство `byte[]` отображается на бинарный столбец (`bytea` в PostgreSQL,
  `varbinary`/`image` в SQL Server, `blob` в SQLite). `byte[]` можно также проецировать напрямую
  (`Select(x => x.Data)`) и сравнивать с параметром `byte[]` через [`Parameter`](xref:NextORM.Core.SqlFunctions.Parameter``1(System.Int32)).

### Интерфейс плюс класс

Метаданные атрибутов могут находиться на интерфейсе, тогда как запрос строго типизирован классом:

```csharp
[SqlTable("simple_entity")]
public interface ISimpleEntity
{
    [Key]
    [Column("id")]
    int Id { get; set; }
}

public class SimpleEntity : ISimpleEntity
{
    public int Id { get; set; }
}
```

`EntityMetadataBuilder` читает отображение из интерфейса: он определяет имя таблицы по реализуемым интерфейсам и для каждого записываемого свойства ищет совпадающее свойство интерфейса, чтобы найти `[Column]`. Тогда и `dataSession.From<ISimpleEntity>()`, и `dataSession.From<SimpleEntity>()` дают один и тот же SQL. Класс с атрибутами непосредственно на нём работает так же, без необходимости в интерфейсе.

## Типы без атрибутов

Типу не нужны атрибуты, чтобы быть доступным для запросов: [`From<T>()`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)) строит отображение по форме типа (и кэширует его) при первом использовании типа.

* **Имя таблицы** - имя типа CLR дословно. `Product` отображается на `Product`; интерфейс сохраняет свой
  префикс, поэтому `IProduct` отображается на `IProduct` (а не на `products`).
* **Имя столбца** - имя свойства дословно - без snake_case и без смены регистра. `Id` отображается на `Id`.
* **Свойства класса** - свойство отображается, если у него есть сеттер, в том числе непубличный.
  О свойствах интерфейса см. раздел [Запросите интерфейсную сущность](#запросите-интерфейсную-сущность).
* Построенные имена выводятся как есть, поэтому они должны точно совпадать с каталогом; включите
  [Квотирование идентификаторов](#квотирование-идентификаторов), чтобы провайдер заквотировал их, или примените
  [соглашение об именовании](#соглашения-об-именовании), чтобы транслировать их.

```csharp
public class Product
{
    public int Id { get; set; }
    public string? Name { get; set; }
    public decimal Price { get; }            // только get -> не отображается
    public int Stock { get; private set; }   // непубличный сеттер -> отображается
}

var rows = await dataSession.From<Product>()
    .Select(p => new { p.Id, p.Name })
    .ToListAsync();
```

```sql
select Id, Name
 from Product
```

## Запросите интерфейсную сущность

Используйте интерфейс как тип сущности, если нужен типизированный результат без собственного класса.
Генератор NextORM создаёт реализацию при компиляции. Регистрировать её или добавлять атрибуты для
включения генерации не нужно.

Чтобы прочитать столбец `id` из таблицы `simple_entity`, объявите интерфейс на уровне пространства имён:

```csharp
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

[SqlTable("simple_entity")]
public interface ISimpleRow
{
    [Column("id")]
    int Id { get; }
}
```

Через настроенный `dataSession` прочитайте строки как объекты `ISimpleRow`:

```csharp
var rows = dataSession.From<ISimpleRow>()
    .OrderBy(row => row.Id)
    .ToList();
```

Каждый объект реализует `ISimpleRow`, а его свойство `Id` доступно только для чтения и содержит
значение столбца `id`. Атрибуты в примере задают имена в SQL. Без них используются имена
`ISimpleRow` и `Id` с учётом настроенного соглашения об именовании.

Используйте `public` или иной доступный интерфейс. Например, `internal`-интерфейс из другой сборки
должен быть доступен сборке с запросом через `InternalsVisibleTo`. Объявляйте публичные свойства
экземпляра с `get`, `get; set;` или `get; init;`. NextORM учитывает атрибуты маппинга унаследованных
свойств. Методы, события, индексаторы, свойства интерфейсного типа и одноимённые унаследованные
свойства с конфликтующими типами не поддерживаются.

Укажите конкретный интерфейс как аргумент обобщённого типа или метода в компилируемом коде, как
в `From<ISimpleRow>()`. Генератор не обнаружит тип, который передаётся только во время выполнения.
Чтобы прочитать один столбец, используйте проекцию, например `Select(row => row.Id)`. О возврате
интерфейсной сущности после вставки см. раздел
[Возврат вставленных строк](../guide/17-insert-statement.md#возврат-вставленных-строк).
Сгенерированная реализация помечается как сгенерированный код; см.
[Сгенерированный код и навигация в IDE](../advanced/generated-code.md), чтобы просмотреть, отфильтровать или отладить её.

## Соглашения об именовании

Автоматически построенные имена из раздела [Типы без атрибутов](#типы-без-атрибутов) по умолчанию выводятся дословно. Соглашение об именовании приводит их к написанию базы данных - например, встроенный `SnakeCaseNamingConvention` превращает `SimpleEntity` в `simple_entity`, а `FirstName` в `first_name`. Настройте его на контексте:

```csharp
var builder = new DataSessionBuilder()
    .UseNamingConvention(SnakeCaseNamingConvention.Instance)
    .UseSqliteSession(connection);
```

или для отдельной команды через `WithNamingConvention(…)` (доступно на [`EntityBuilder<T>`](xref:NextORM.Core.EntityBuilder`1) и
[`QueryCommand<T>`](xref:NextORM.Core.QueryCommand`1)), точно так же, как `WithQuotedIdentifiers`:

```csharp
public class Product
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

var rows = await dataSession.From<Product>()
    .Where(p => p.Id > 1)
    .Select(p => new { p.Id, p.Name })
    .ToListAsync();

// select id, name
// from product where (id > 1)
```

Соглашение применяется только к именам, производным от имени типа/свойства CLR. Имя, объявленное через
`[SqlTable]`/`[Column]` или fluent-отображением, берётся дословно, поэтому смешанные отображения работают:

```csharp
[SqlTable("ExplicitTable")]
public class ExplicitEntity
{
    [Column("ExplicitColumn")] public int Value { get; set; }
    public string? FirstName { get; set; }   // -> first_name
}
```

Для интерфейсного источника ведущая `I` отбрасывается, если за ней следует ещё одна заглавная
(`IProduct` становится `product`, но `Idle` остаётся `idle`). Идущие подряд заглавные считаются одним
словом, поэтому `OrderID` становится `order_id`, а `HTTPServer` - `http_server`. Сочетайте соглашение с
[квотированием идентификаторов](#квотирование-идентификаторов), если транслированные имена всё ещё нужно квотировать.

Настройка для отдельной команды действует на всю внешнюю команду, поэтому задавайте `WithNamingConvention`
на выполняемом запросе, а не на вложенном подзапросе.

У [`INamingConvention`](xref:NextORM.Core.INamingConvention) два члена - `TableName(string clrName, bool isInterface)`
и `ColumnName(string propertyName)` - поэтому проект может подставить собственное написание; верните входное
значение без изменений, чтобы отказаться от трансляции.

## Fluent-регистрация

Вместо атрибутов передайте делегат конфигурации в [`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)). [`EntityMetadataBuilder<T>`](xref:NextORM.Core.EntityMetadataBuilder`1) предоставляет `Table(string)` и `Property(Expression<Func<T, object>>)`; возвращаемый [`EntityPropertyBuilder<T>`](xref:NextORM.Core.EntityPropertyBuilder`1) предоставляет `HasColumnName(string)`.

```csharp
dataSession.From<SimpleEntity>(cfg => cfg
    .Table("simple_entity")
    .Property(x => x.Id)
    .HasColumnName("id"));
```

Чтобы отобразить несколько свойств, вызывайте [`Property`](xref:NextORM.Core.EntityMetadataBuilder`1.Property(System.Linq.Expressions.Expression{System.Func{`0,System.Object}})) по одному разу на член:

```csharp
public class Product
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

dataSession.From<Product>(cfg =>
{
    cfg.Table("products");
    cfg.Property(x => x.Id).HasColumnName("id");
    cfg.Property(x => x.Name).HasColumnName("name");
});
```

Правила fluent-пути ([`Build`](xref:NextORM.Core.EntityMetadataBuilder`1.Build)):

* если `Table(...)` опущен, имя таблицы автоматически строится из атрибутов, а затем из имени типа;
* если настроено хотя бы одно `Property(...)`, отображаются **только** эти свойства - автоматически
  обнаруженные свойства не добавляются;
* если не настроено ни одного свойства, все записываемые свойства отображаются автоматически по
  имени/`[Column]`.

## Сущности из необработанной таблицы: [`TableAlias`](xref:NextORM.Core.TableAlias)

Чтобы выполнить запрос, не нужны ни сущность, ни метаданные. Начните с имени таблицы через `From("table")` и читайте столбцы через [`TableAlias`](xref:NextORM.Core.TableAlias), передаваемый в [`Select`](xref:NextORM.Core.EntityBuilder`1.Select``1(System.Linq.Expressions.Expression{System.Func{`0,``0}}))/[`Where`](xref:NextORM.Core.EntityBuilder`1.Where(System.Linq.Expressions.Expression{System.Func{`0,System.Boolean}})):

```csharp
await foreach (var row in dataSession.From("simple_entity")
                                     .Select(tbl => new { Id = tbl.GetInt64("id") })
                                     .ToAsyncEnumerable())
{
    Console.WriteLine($"Id = {row.Id}");
}
```

```sql
select id
 from simple_entity
```

Методы-аксессоры [`TableAlias`](xref:NextORM.Core.TableAlias) (каждый принимает имя столбца и возвращает значение CLR для этого типа):

| Метод | Возвращает | Метод | Возвращает |
|---|---|---|---|
| `GetInt32(string)` | `int` | `GetNullableInt32(string)` | `int?` |
| `GetInt64(string)` | `long` | `GetNullableInt64(string)` | `long?` |
| `GetInt16(string)` | `short` | `GetNullableInt16(string)` | `short?` |
| `GetString(string)` | `string` | `GetNullableString(string)` | `string?` |
| `GetSingle(string)` | `float` | `GetNullableSingle(string)` | `float?` |
| `GetDouble(string)` | `double` | `GetNullableDouble(string)` | `double?` |
| `GetDateTime(string)` | `DateTime` | `GetNullableDateTime(string)` | `DateTime?` |
| `GetDecimal(string)` | `decimal` | `GetNullableDecimal(string)` | `decimal?` |
| `GetByte(string)` | `byte` | `GetNullableByte(string)` | `byte?` |
| `GetBoolean(string)` | `bool` | `GetNullableBoolean(string)` | `bool?` |
| `GetGuid(string)` | `Guid` | `GetNullableGuid(string)` | `Guid?` |
| `GetBytes(string)` | `byte[]` | `GetNullableBytes(string)` | `byte[]?` |
| `GetColumn(string)` | `object` | | |

[`TableAlias`](xref:NextORM.Core.TableAlias) также имеет индексатор `this[string]`, возвращающий [`TableColumn`](xref:NextORM.Core.TableColumn) с типизированными аксессорами [`AsInt`](xref:NextORM.Core.TableColumn.AsInt), [`AsString`](xref:NextORM.Core.TableColumn.AsString), [`AsNullableString`](xref:NextORM.Core.TableColumn.AsNullableString), [`AsBytes`](xref:NextORM.Core.TableColumn.AsBytes) и [`AsNullableBytes`](xref:NextORM.Core.TableColumn.AsNullableBytes) - это полезно, когда один и тот же псевдоним столбца упоминается в запросе с соединением/CTE:

```csharp
var query = dataSession.From("complex_entity")
    .Where(c => c["id"].AsInt > 1)
    .Select(c => new { Id = c["id"].AsInt });
```

[`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)) доступен и на конкретном [`DataSession`](xref:NextORM.Core.DataSession) (`dataSession.From("simple_entity")`), и как расширение на [`IDataSession`](xref:NextORM.Core.IDataSession), поэтому работает независимо от того, используется контекст через конкретный тип или через интерфейс. Независимо от сущностей, [`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)) также может обернуть подзапрос (`dataSession.From(innerQuery)`) или другой построитель сущности (`dataSession.From(entity)`).

## Квотирование идентификаторов

По умолчанию имена таблиц и столбцов выводятся дословно (см. [Различия провайдеров](#различия-провайдеров)),
поэтому физическое имя, совпадающее с зарезервированным словом, приходится заранее квотировать в
маппинге `[SqlTable]`/`[Column]`. Квотирование идентификаторов позволяет провайдеру сделать это самому.
Включите его на контексте:

```csharp
var builder = new DataSessionBuilder()
    .UseQuotedIdentifiers()
    .UseSqliteSession(connection);
```

или на отдельном запросе через `WithQuotedIdentifiers()` (есть на [`EntityBuilder<T>`](xref:NextORM.Core.EntityBuilder`1)
и [`QueryCommand<T>`](xref:NextORM.Core.QueryCommand`1)); `WithQuotedIdentifiers(false)` явно выключает его для
запроса, даже если на контексте он включён:

```csharp
var rows = await dataSession.From<ISimpleEntity>()
    .WithQuotedIdentifiers()
    .Where(e => e.Id > 1)
    .Select(e => new { e.Id })
    .ToListAsync();

// select "id"
// from "simple_entity" where ("id" > 1)     (PostgreSQL, SQLite)
// select [id]
// from [simple_entity] where ([id] > 1)     (SQL Server)
// select `id`
// from `simple_entity` where (`id` > 1)     (MySQL, MariaDB, ClickHouse)
```

Каждый провайдер использует свой разделитель и удваивает внутренний (`"a""b"`, `[a]]b]`, `` `a``b` ``).
Схемно-квалифицированное имя квотируется по частям (`"sales"."orders"`), а псевдонимы столбцов сохраняют
прежнее квотирование. Поэтому зарезервированное слово в физическом имени работает без ручного
квотирования:

```csharp
[SqlTable("orders")]
public interface IOrder
{
    [Column("select")] int Value { get; set; }
}
```

Квотирование сочетается с [соглашениями об именовании](#соглашения-об-именовании): сначала соглашение
транслирует автоматически построенное имя, затем квотирование защищает транслированный идентификатор.

## Различия провайдеров

Имена таблиц и столбцов выводятся **дословно** по умолчанию - NextORM не заключает идентификаторы в кавычки и не меняет регистр - поэтому строка в `[SqlTable]`/`[Column]`/`Table(...)`/`HasColumnName(...)` должна точно совпадать с именем в каталоге для каждого провайдера. [Квотирование идентификаторов](#квотирование-идентификаторов) включает квотирование на стороне провайдера.

| Провайдер | Поведение |
|---|---|
| SQLite | Имена используются как заданы. |
| libSQL | Имена используются как заданы. |
| SQL Server | Имена используются как заданы. |
| PostgreSQL | Имена используются как заданы; незаключённый в кавычки идентификатор со смешанным регистром или зарезервированным словом всё равно сворачивается сервером, поэтому объявляйте написание из каталога. |
| MySQL | Имена используются как заданы; при отрисовке SQL идентификаторы и псевдонимы выделяются обратными кавычками. |
| MariaDB | Имена используются как заданы; идентификаторы и псевдонимы выделяются обратными кавычками (драйвер и диалект MySQL). |
| ClickHouse | Имена используются как заданы; при отрисовке SQL идентификаторы и псевдонимы выделяются обратными кавычками. |
| In-memory | Идентичные метаданные, общие с SQL-контекстами через [`DataSessionCache`](xref:NextORM.Core.DataSessionCache). |

## Вариант сопоставления времени выполнения (одна сущность, несколько таблиц)

Один класс сущности может обращаться к разным физическим таблицам, схемам или наборам колонок в
зависимости от *варианта* времени выполнения — это механизм, на котором стоит multi-tenancy. Вариант
выбирает `IEntityVariantResolver`, отображает на имена `IEntityMetadataProvider`. Чтобы переопределить
вариант для одного запроса, передайте его в `From<T>`:

```csharp
var builder = new DataSessionBuilder()
    .UseVariantResolver(new TenantVariantResolver())
    .UseEntityMetadataProvider(new TenantMetadataProvider());

var rows = new SqliteDataSession(connectionString, builder)
    .From<Order>(new MappingVariant("acme"))
    .ToList();
```

`MappingVariant.Default` сохраняет обычный маппинг. Планы, метаданные и имена параметров изолированы по
варианту, а DML-билдеры определяют вариант до построения команды. Полный гайд:
[Вариант сопоставления времени выполнения](../guide/33-runtime-mapping-variant.md).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DMP-001`](../features/index.md#dmp-001) | Привязка сопоставленных свойств CLR к данным |
| [`DMP-002`](../features/index.md#dmp-002) | Переименование поля источника в метаданных |

## См. также

* [Установка](01-installation.md)
* [Быстрый старт](02-quickstart.md)
* [Внедрение зависимостей](04-dependency-injection.md)
* [Индекс документации](../index.md)

---

Source: `tests/nextorm.integration.tests/Support/Entities/Entities.cs:7`;
`tests/nextorm.integration.tests/CommonTestSuite/Raw/CommonTestSuite.SqlCommand.cs:37`;
`tests/nextorm.sqlite.tests/Metadata/MetadataRegistrationTests.cs:18`;
`src/nextorm.core/DataSession/Meta/Entities/EntityMetadataBuilder.cs:111`;
`src/nextorm.core/DataSession/Meta/Entities/EntityPropertyBuilder.cs:16`;
`src/nextorm.core/DataSession/Caches/DataSessionCache.cs:20`;
`tests/nextorm.sqlite.tests/SqlGeneration/SqlGenerationTests.cs:116`.
