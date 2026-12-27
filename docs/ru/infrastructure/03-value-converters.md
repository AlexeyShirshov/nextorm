# Конвертеры значений и JSON-колонки

Используйте **конвертер значения**, когда тип свойства CLR отличается от представления, которое
хранится в колонке. Например, конвертер хранит `enum` как текст, `DateTimeOffset` — как строку
заданного формата, строго типизированное значение (`Money`) — как `decimal`, а произвольный объект —
как JSON.

## Объявление конвертера

Унаследуйтесь от `ValueConverter<TModel, TProvider>` и переопределите два типизированных
преобразования. Движок применяет их автоматически и при чтении, и при записи, а также кэширует
типизированный инвокер, чтобы value-типы не упаковывались на каждую строку.

```csharp
public enum Status { Unknown, Active, Closed }

public sealed class StatusConverter : ValueConverter<Status, string>
{
    public override string? ConvertToProvider(Status model) => model.ToString();
    public override Status ConvertFromProvider(string? provider) => Enum.Parse<Status>(provider!);
}
```

Подключение атрибутом:

```csharp
[SqlTable("orders")]
public sealed class Order
{
    public long Id { get; set; }

    [ValueConverter(typeof(StatusConverter))]
    public Status Status { get; set; }
}
```

или через fluent-конфигурацию:

```csharp
session.From<Order>(b => b
    .Table("orders")
    .Property(x => x.Status).HasConversion(new StatusConverter()));
```

`HasConversion<TModel, TProvider>` принимает либо экземпляр `ValueConverter<TModel, TProvider>`,
либо пару выражений преобразования:

```csharp
b.Property(x => x.Status).HasConversion<Status, string>(
    status => status.ToString(),
    text => Enum.Parse<Status>(text));
```

## Встроенный конвертер enum

Случай enum-as-string достаточно частый, чтобы поставляться готовым конвертером:
`EnumToStringConverter<TEnum>` хранит имя перечисления (`Enum.ToString()`) и разбирает его обратно
через `Enum.Parse<TEnum>`, поэтому заменяет написанный выше `StatusConverter`. Подключается любой из
форм:

```csharp
[ValueConverter(typeof(EnumToStringConverter<Status>))]
public Status Status { get; set; }
```

```csharp
b.Property(x => x.Status).HasConversion(new EnumToStringConverter<Status>());
```

Он работает и для nullable-свойства (`Status?`): SQL `NULL` по-прежнему отображается в `null` без
вызова конвертера. Пишите собственный конвертер, если нужно другое представление провайдера
(например, номер перечисления) или разбор без учёта регистра.

## Прямая реализация интерфейса

`ValueConverter<TModel, TProvider>` реализует `IPropertyValueConverter`, и именно этот интерфейс
использует движок. Наследование от базового класса — обычный путь, но `IPropertyValueConverter`
можно реализовать напрямую, когда тип модели неизвестен на этапе компиляции (например, конвертер
строится из метаданных времени выполнения) или когда один экземпляр конвертера переиспользуется для
нескольких свойств с разными CLR-типами:

```csharp
public sealed class InvariantStringConverter : IPropertyValueConverter
{
    public Type ProviderType => typeof(string);

    public bool ConvertsNulls => false;

    public object? ConvertToProvider(object? model)
        => model is null ? null : Convert.ToString(model, CultureInfo.InvariantCulture);

    public object? ConvertFromProvider(object? provider)
        => provider;
}
```

`ProviderType` — это представление, которое хранит колонка: движок использует его, чтобы выбрать
типизированный аксессор чтения и типизировать привязываемый параметр записи. `ConvertsNulls` имеет
тот же смысл, что и у базового класса (см. «Семантика NULL»).

Прямая реализация подключается так же, как типизированная, любой из форм:

```csharp
session.From<Order>(b => b
    .Table("orders")
    .Property(x => x.Payload).HasConversion(new InvariantStringConverter()));
```

```csharp
[ValueConverter(typeof(InvariantStringConverter))]
public object? Payload { get; set; }
```

Относительно базового класса вы теряете две вещи: значения упаковываются на каждой строке (нет
кэшированного типизированного инвокера), и маппинг не может проверить, что модель конвертера
совпадает со свойством, — эта проверка опирается на базовый `ValueConverter<TModel, TProvider>`.
Несовпадение тогда всплывает как ошибка приведения при первом исполнении, а не при построении
маппинга.

## JSON-колонки

`[JsonColumn]` хранит любой сериализуемый CLR-объект как JSON. **Форма хранения** выбирается
диалектом:

### Выберите форму хранения

- `JsonColumnStorage.Auto` (по умолчанию) — нативное представление JSON, где оно есть у провайдера
  (PostgreSQL `jsonb`, ClickHouse `JSON` с корнем-объектом, `json` в SQL Server для контекста,
  объявившего major-версию 17+ или редакцию движка Azure/Fabric SQL database), иначе текстовая колонка;
- `JsonColumnStorage.Native` — требует именно нативного **представления**, а не просто JSON-колонки на
  сервере, и бросает `NotSupportedException` с именем диалекта там, где представления нет (MySQL,
  MariaDB, SQLite) или где объявленное состояние до него не дотягивается (SQL Server без объявления
  major-версии 17 и без подходящей редакции, включая конструктор по умолчанию без версии);
- `JsonColumnStorage.Text` — принудительно текстовая колонка.

### Представления у провайдеров

Нативное представление провайдера — `JsonElement` в PostgreSQL, `JsonObject` в ClickHouse и обычная
CLR-строка `string` в SQL Server 2025+ (там колонки `json` перевозятся как текст: параметры остаются
`nvarchar`, DOM-значение не привязывается, дважды ничего не сериализуется). Нативный
`JSON` в ClickHouse имеет корень-объект, поэтому модель, не сериализующаяся в JSON-объект, бросает
`NotSupportedException` — для корней-массивов/скаляров используйте `Text`. Легаси-алиас ClickHouse
`Object('json')` в этой интеграции не поддерживается; см.
[Поддержка JSON](../guide/16-json.md#отобразить-clr-объект-на-нативную-json-колонку).

**Тип JSON-колонки — ещё не нативное представление.** В MySQL 8 есть колонка `json`, а `JSON` в
MariaDB — псевдоним `LONGTEXT` с ограничением `json_valid()`. Однако `MySqlConnector` принимает для
`MySqlDbType.JSON` только строки: он не умеет привязывать параметры `JsonElement`/`JsonDocument`/
`JsonNode` и всегда читает колонку `json` как `string`. Поэтому NextORM поддерживает оба движка через
**текстовое** хранение. `Auto` и `Text` передают JSON-текст, который разбирает сервер, а `Native`
отклоняется до выполнения команды.

В SQL Server ситуация обратная. В версиях 2016–2022 нативного типа JSON нет, поэтому JSON хранится в
`nvarchar`. В версиях 2025+ есть отдельный тип `json`, доступный, только если контекст объявляет
major-версию 17+ или подходящую редакцию движка Azure/Fabric. Тот же конвертер передаёт данные как
текст, поэтому `Auto`, `Text` и `Native` сохраняют одинаковые байты. Нативная колонка `json` принимает
только документы-объекты и массивы. Сервер отклоняет скалярные корни и документ JSON `null` с ошибкой
13609; для таких значений используйте хранение `Text`.

Например, в этой модели объект `Address` хранится в JSON-колонке:

```csharp
// JSON-колонка хранит этот сериализуемый граф объектов.
public sealed class Address
{
    public string? City { get; set; }
    public List<string> Lines { get; set; } = [];
    public DateTimeOffset UpdatedAt { get; set; }
}

[SqlTable("customers")]
public sealed class Customer
{
    public long Id { get; set; }

    [JsonColumn]
    public Address Address { get; set; } = new();
}
```

Fluent-форма добавляет настройки сериализатора:

```csharp
b.Property(x => x.Address).JsonColumn(o =>
{
    o.Storage = JsonColumnStorage.Text;
    o.Options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
});
```

Объект настроек хранится по ссылке, и его нельзя менять после построения маппинга. Для сборки NativeAOT
контрактные метаданные берутся из source-генерируемого `JsonSerializerContext` со списком хранимых типов
модели; описание сущности, собранное на компиляции, находит его само. См.
[NativeAOT](05-nativeaot.md#json-колонки).
Проверенная поверхность описана на странице [NativeAOT](05-nativeaot.md).

Вставка сериализует отображаемый объект в документ, который хранит колонка. Члены вроде
`DateTimeOffset` конвертера не требуют — `System.Text.Json` пишет их как ISO 8601:

```csharp
session.CreateInsertBuilder<Customer>()
    .Values(new Customer
    {
        Id = 1,
        Address = new Address
        {
            City = "Berlin",
            Lines = ["a", "b"],
            UpdatedAt = new DateTimeOffset(2026, 9, 25, 12, 34, 56, TimeSpan.Zero),
        },
    })
    .Insert();
```

```sql
insert into customers (id, address) values (@p0, @p1)
```

`@p1` несёт сериализованный документ (`JsonElement` в PostgreSQL `jsonb`, `JsonObject` в ClickHouse
`JSON`, `string` в текстовой):

```json
{"City":"Berlin","Lines":["a","b"],"UpdatedAt":"2026-09-25T12:34:56+00:00"}
```

Имена свойств определяются настройками сериализатора; по умолчанию — CLR-имя (`City`), поэтому для
camelCase задайте `JsonNamingPolicy.CamelCase`. Значение JSON в списке `SET` конвертируется так же.

Чтение — обратный процесс: колонка планируется как любая другая, а клиент десериализует документ
обратно в модель:

```csharp
var customer = session.From<Customer>().Where(x => x.Id == 1).ToList().Single();
// customer.Address.City      == "Berlin"
// customer.Address.Lines     == ["a", "b"]
// customer.Address.UpdatedAt == 2026-09-25T12:34:56+00:00
```

```sql
select id, address
 from customers
 where id = 1
```

На клиенте движок читает колонку как представление провайдера (`JsonElement` в PostgreSQL `jsonb`,
`JsonObject` в ClickHouse `JSON`, `string` в текстовой) и выполняет `ConvertFromProvider` конвертера,
то есть `JsonElement.Deserialize<Address>()`, `JsonObject.Deserialize<Address>()` или
`JsonSerializer.Deserialize<Address>(text)`. `System.Text.Json`
восстанавливает граф и превращает `"UpdatedAt"` из ISO 8601 обратно в `DateTimeOffset` — снова без
конвертера и ручного разбора.

### JSON в запросах

Свойство с JSON-маппингом планируется как любая конвертируемая колонка, поэтому работает и в
проекциях, и в сравнениях. Скалярная проекция материализует модель, а не представление провайдера:

```csharp
var addresses = session.From<Customer>().Select(x => x.Address).ToList();
```

Константа в сравнении с JSON-колонкой сериализуется в представление провайдера до биндинга параметра,
поэтому предикат сравнивается с хранимым документом (равенство документов в нативной колонке
`jsonb`/`JSON`, равенство строк в текстовой):

```csharp
var berlin = new Address { City = "Berlin", Lines = [], UpdatedAt = DateTimeOffset.UnixEpoch };
session.From<Customer>().Where(x => x.Address == berlin).ToList();
```

```sql
select id, address
 from customers
 where address = @p0
```

`@p0` несёт сериализованный `Address` (`JsonElement` в PostgreSQL `jsonb`, `JsonObject` в ClickHouse
`JSON`, JSON-строка в текстовой колонке). Та же конвертация применяется внутри анонимной проекции
(`Select(x => new { x.Address })`). Сравнение идёт по сериализованному представлению, поэтому совпадает,
когда хранимый документ равен сериализованной константе — то есть настройки сериализатора должны быть
стабильными.

## Матрица провайдеров

Конвертер выполняется в приложении, поэтому не зависит от провайдера; различается лишь
представление, которое должно читаться и биндироваться. В таблице перечислены доступные
представления:

| Провайдер | Нативный JSON | Текст | enum-as-string |
|---|---|---|---|
| PostgreSQL | `jsonb` (чтение/запись через `JsonElement`) | `text` | `text` |
| SQL Server | `json` в 2025+ с объявленной major-версией 17+ или редакцией движка Azure/Fabric SQL database (перевозится как `string`; только корни-объекты и массивы), иначе `—` | `nvarchar(max)` | `nvarchar` |
| MySQL / MariaDB | — (настоящая колонка `json` в MySQL 8 / `JSON` = `LONGTEXT` + `json_valid()` в MariaDB, обе через текст) | `longtext` | `longtext` |
| SQLite | — (`TEXT`) | `TEXT` | `TEXT` |
| ClickHouse | `JSON` (чтение/запись через `JsonObject`, корень-объект) | `String` | `String` |
| In-memory | CLR-значение | CLR-значение | CLR-значение |

## Семантика NULL

По умолчанию SQL `NULL` отображается в `null`-значение модели, и конвертер не вызывается.
Переопределите `ConvertsNulls` в `true`, чтобы прогонять `NULL` через конвертер. Политика хранится
в экземпляре конвертера — единственный источник истины.

## Запросы и генерируемый SQL

Конвертер не меняет форму запроса: он только преобразует значения на входе и выходе, поэтому колонка
планируется как любая другая. Примеры ниже используют сущность `Order` из начала гайда и показывают
вывод PostgreSQL; другие диалекты отличаются только регистром ключевых слов и квотированием
идентификаторов (см. [матрицу провайдеров](#матрица-провайдеров)).

### Запишите сконвертированное значение

INSERT передаёт представление провайдера связанным параметром:

```csharp
session.CreateInsertBuilder<Order>()
    .Values(new Order { Id = 1, Status = Status.Active })
    .Insert();
```

```sql
insert into orders (id, status) values (@p0, @p1)
```

`@p1` несёт сконвертированное значение `'Active'` (строковая форма перечисления), а не номер
перечисления. Константа в списке `SET` конвертируется так же:

```csharp
session.CreateUpdateBuilder<Order>()
    .Set(x => x.Status, Status.Closed)
    .Where(x => x.Id == 1)
    .Update();
```

```sql
update orders set status = @p0 where id = 1
```

### Прочитайте сконвертированное значение

Движок читает колонку как представление провайдера и выполняет `ConvertFromProvider` в приложении:

```csharp
var orders = session.From<Order>()
    .Where(x => x.Id == 1)
    .ToList();
```

```sql
select id, status
 from orders
 where id = 1
```

`status` читается как `text` и построчно конвертируется в `Status`.

### Фильтруйте по сконвертированному значению

Константа в сравнении с колонкой-конвертером тоже конвертируется, поэтому предикат связывает
хранимое представление:

```csharp
session.From<Order>().Where(x => x.Status == Status.Active).ToList();
```

```sql
select id, status
 from orders
 where status = @p0
```

`@p0` несёт `'Active'`. Захваченная переменная ведёт себя так же, а список значений конвертируется
поэлементно в `in`-список:

```csharp
var state = Status.Active;
session.From<Order>().Where(x => new[] { state, Status.Closed }.Contains(x.Status)).ToList();
```

```sql
select id, status
 from orders
 where status in (@p0, @p1)
```

Конвертер применяется только к стороне-значению сравнения; операнд, ссылающийся на другую колонку,
сохраняет обычный SQL, поэтому `(int)x.Status == x.Id + 1` не конвертируется. Составное значение
конвертируется целиком, а не по слагаемым: `Where(x => x.Code == a + b)` привязывает один параметр
со значением `ConvertToProvider(a + b)` (то же для захваченного `a ?? b` или тернарника и для
конкатенации строк). В `case`/`switch` на стороне-значении конвертируются только ветви, а тест
сохраняет обычный SQL.

### Спроецируйте сконвертированное свойство

Скалярная проекция конвертируемого свойства материализует модель, а не provider-представление:

```csharp
session.From<Order>().Where(x => x.Id == 1).Select(x => x.Status).ToList();
```

```sql
select status
 from orders
 where id = 1
```

Результат — `[Status.Active]`: колонка читается как `text` и построчно конвертируется обратно, как и
при чтении сущности. Анонимная проекция или member-init (`Select(x => new { x.Status })`) несёт ту же
конверсию.

## In-memory контекст

In-memory провайдер хранит CLR-объекты как есть: отдельного представления провайдера у него нет,
поэтому конвертеры там не применяются (чтение — identity). Это задокументированная согласованная
семантика.

## Ограничения

- JSON-колонка хранит один граф объекта; навигационные свойства и циклы не поддерживаются.
- `[JsonColumn]` нельзя сочетать с `[ValueConverter]` на одном свойстве.
