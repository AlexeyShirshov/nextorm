# Пакет метаданных OData (`nextorm.odata`)

`nextorm.odata` — отдельный NuGet-пакет, который формирует документ метаданных OData
(`$metadata`, CSDL для OData 4.0) по переданной модели сущностей Nextorm: типы сущностей,
свойства с их типами EDM, ключи, типы перечислений и объявленные навигации. Пакет только
генерирует документ метаданных — он не хостит службу OData и не обрабатывает OData-запросы
(для *запросов* к службе OData используйте [веб-провайдер](../connecting-providers/web.md)).
Генерация ведёт документ через `XmlWriter` прямо в переданные вызывающим `Stream`,
`TextWriter` или `XmlWriter` — для отдачи `$metadata` промежуточная строка документа не нужна.

## Установка

```sh
dotnet add package nextorm.odata
```

Пакет тянет `nextorm.core`. Пакет провайдера базы данных не требуется: генерация работает
только по модели сущностей и никогда не обращается к базе данных.

## Генерация `$metadata` по типам сущностей

```csharp
using NextORM.Core;
using NextORM.OData;

var metadata = ODataMetadataGenerator.Generate("MyShop", typeof(Order), typeof(Line));
```

Каждый переданный тип разрешается через стандартные метаданные Nextorm — те же атрибуты,
соглашения о ключах (`[Key]`, `Id`/`<TypeName>Id`) и кэшированные сопоставления, что
использует запрос, — и становится одним типом сущности в документе; тип с ключом также
становится одним набором сущностей (entity set), а тип без ключа набора не получает
(см. «Ключи» ниже):

```xml
<edmx:Edmx Version="4.0" xmlns:edmx="http://docs.oasis-open.org/odata/ns/edmx">
  <edmx:DataServices>
    <Schema Namespace="MyShop" xmlns="http://docs.oasis-open.org/odata/ns/edm">
      <EntityType Name="Order">
        <Key>
          <PropertyRef Name="Id" />
        </Key>
        <Property Name="Id" Type="Edm.Int32" Nullable="false" />
        <Property Name="CustomerName" Type="Edm.String" Nullable="true" />
        …
      </EntityType>
      <EntityContainer Name="Default">
        <EntitySet Name="Orders" EntityType="MyShop.Order" />
      </EntityContainer>
    </Schema>
  </edmx:DataServices>
</edmx:Edmx>
```

### Отдача `$metadata` из потока

Чтобы отдать документ из веб-эндпоинта, передайте поток тела ответа: генерация пишет через
`XmlWriter` прямо в него, без промежуточной строки документа, и оставляет поток открытым
(сброшен, но не закрыт — распоряжается им вызывающий код):

```csharp
app.MapGet("/$metadata", (HttpContext context) =>
{
    context.Response.ContentType = "application/edmx+xml";
    ODataMetadataGenerator.Generate("MyShop", context.Response.Body, typeof(Order), typeof(Line));
    return Task.CompletedTask;
});
```

Модель полностью разрешается и проверяется до первого записанного байта, поэтому ошибка
модели не трогает приёмник. Те же перегрузки для приёмника есть у `ODataModelBuilder`
(`Generate(Stream)`, `Generate(TextWriter)`, `Generate(XmlWriter)`); вариант без параметров,
возвращающий `string`, остаётся удобным путём для вызывающих, которым документ нужен текстом.

## Явная передача модели

Используйте `ODataModelBuilder`, когда модель — не просто набор типов: fluent-сопоставление,
ранее разрешённый `IEntityMetadata` (включая нестандартные варианты сопоставления) или
собственные имена наборов сущностей и контейнера:

```csharp
var metadata = new ODataModelBuilder("MyShop")
    .Entity<Order>(cfg =>
    {
        cfg.Table("Orders");
        cfg.Property(o => o.Id).Key();
        cfg.Property(o => o.Total).DecimalPrecision(18, 2);
    })
    .Entity(typeof(Line), lineMetadata)   // явно переданный IEntityMetadata
    .EntitySet("OrderSummaries", typeof(Order))
    .EntityContainer("Shop")
    .Generate();
```

## Правила именования

- **Имя типа сущности** — простое имя CLR-типа (`Order`).
- **Имя набора сущностей** — имя сопоставленной таблицы (`[Table("Orders")]` или fluent
  `Table(...)`), а если сопоставление таблицу не объявляет — имя CLR-типа. Переопределение:
  `EntitySet(name, entityType)`. Набор получают только типы с ключом; явный
  `EntitySet(...)` для типа без ключа завершается явной ошибкой (см. «Ошибки и ограничения»).
- **Имена свойств** — имена CLR-свойств. Сопоставление колонок — деталь хранения и не
  переименовывает свойства OData.
- **Ключи** — все свойства, помеченные моделью как ключевые, в порядке модели (порядок
  составного ключа сохраняется). Сущность без ключа не получает ни элемент `Key`, ни
  `EntitySet`: набор сущностей OData требует тип с ключом, иначе документ семантически
  невалиден. Тип сущности и её свойства при этом по-прежнему выводятся, а ключ не изобретается.
- **Контейнер** — имя `Default`, если не задано методом `EntityContainer(name)`.

## Соответствие типов

| Тип CLR | Тип EDM |
| --- | --- |
| `bool`, `byte`, `sbyte`, `short`, `int`, `long` | `Edm.Boolean`, `Edm.Byte`, `Edm.SByte`, `Edm.Int16`, `Edm.Int32`, `Edm.Int64` |
| `ushort`, `uint` | `Edm.Int32`, `Edm.Int64` (в OData нет более широких беззнаковых примитивов) |
| `float`, `double`, `decimal` | `Edm.Single`, `Edm.Double`, `Edm.Decimal` (объявленные точность и масштаб становятся фасетами CSDL) |
| `string`, `char`, `Uri` | `Edm.String` |
| `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan` | `Edm.Guid`, `Edm.DateTimeOffset`, `Edm.DateTimeOffset`, `Edm.Date`, `Edm.TimeOfDay`, `Edm.Duration` |
| `byte[]` | `Edm.Binary` |
| перечисление | генерируемый `EnumType` в схеме (для `[Flags]` — `IsFlags="true"`) |
| `List<T>`/массивы сопоставленного типа | `Collection(…)` |

Допустимость null берётся из объявленной модели: `Nullable<T>` и аннотации вида `string?`
дают `Nullable="true"`; свойство с конвертером типизируется по **провайдерскому** типу
(JSON-колонка поэтому выглядит как `Edm.String`, конвертер enum-в-строку — тоже
`Edm.String`).

Объявленные навигации (`[Relationship]` или fluent `HasMany`/`HasOne`) становятся элементами
`NavigationProperty`; объявления отношений без свойства навигации не имеют представления в
OData и пропускаются (свойства внешнего ключа при этом по-прежнему выводятся).

## Ошибки и ограничения

Генерация завершается явной ошибкой вместо выдачи неверного документа:

- сопоставленный тип свойства без соответствия EDM (например, `ulong` или вложенный объект
  без конвертера) вызывает `NotSupportedException` с именем свойства — сопоставьте его
  конвертером значений, объявите отношением или исключите сущность;
- свойство с парой колонок диапазона (`RangeColumns`) вызывает `NotSupportedException`;
- nullable-ключ, навигация к сущности вне модели, дублирующиеся имена сущностей или наборов,
  явный `EntitySet(...)` для типа сущности без ключа и недопустимые идентификаторы CSDL
  вызывают `InvalidOperationException` / `ArgumentException` с указанием проблемного члена
  в сообщении;
- хранища динамических колонок не являются частью фиксированной схемы и не выводятся.

Вывод детерминирован для заданной модели: XML CSDL 4.0 в UTF-8 с CRLF в конце строк.
Перегрузка для `Stream` пишет эти байты UTF-8 прямо в приёмник; строковая перегрузка
возвращает тот же документ текстом. Генерация — чистая функция переданной модели и никогда
не запрашивает базу данных.
