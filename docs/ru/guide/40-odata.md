# OData

Nextorm работает с протоколом OData в обе стороны:

- **Запросы к сервису.** Провайдер OData `nextorm.odata` — это read-only клиент OData v4,
  реализующий запросную поверхность протокола: вы пишете типизированные запросы Nextorm,
  а он переводит их в запросы OData — `$filter`, `$orderby`, `$top`/`$skip`, `$select`,
  `$expand`, `$search`, `$apply`, `$compute`, пакеты и тела запросов — и отображает
  JSON-результаты обратно.
- **Отдача своей модели.** Пакет `nextorm.edm` формирует EDMX-документ модели Nextorm
  (см. [пакет метаданных EDM](../advanced/edm-metadata-package.md)); сервис OData отдаёт
  именно этот документ как `$metadata`, а последний раздел этого руководства показывает,
  как потоково отдавать его из веб-эндпоинта.

## Запросы к сервису OData

Используйте провайдер OData, чтобы читать данные из сервиса OData v4. Вы
пишете типизированный запрос Nextorm, а сервис применяет фильтры, сортировку
и разбивку на страницы перед отправкой результата. Провайдер работает как
клиент OData v4 и поддерживает только чтение.

## Адрес сервиса, наборы сущностей и модели

Перед запуском примеров [установите и настройте провайдер OData](../connecting-providers/odata.md).

Используйте класс с открытым конструктором без параметров и открытыми
свойствами с сеттерами. Провайдер OData берёт имена из штатных метаданных
Nextorm. В `[Table]` укажите имя набора сущностей — именованной коллекции
сервиса, например `Orders`. Используйте `[Column]`, если имя свойства в
сервисе отличается от имени в CLR. Эти имена можно задать и через fluent API.

## Запрос к набору сущностей

Запрос выбирает два заказа с наименьшей суммой больше 10 и возвращает
только их идентификаторы и суммы:

```csharp
using System;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

using var context = new DataContextBuilder()
    .UseOData(new Uri("https://example.com/odata/"))
    .CreateDataContext();

var orders = context.From<Order>();
var rows = await orders
    .Where(order => order.Total > 10m)
    .OrderBy(order => order.Total)
    .Limit(2)
    .Select(order => new { order.Id, order.Total })
    .ToListAsync();

[Table("Orders")]
public sealed class Order
{
    [Column("OrderID")]
    public int Id { get; set; }

    [Column("Amount")]
    public decimal Total { get; set; }
}
```

Подставьте URL, имя набора и имена полей вашего сервиса. В результате будет
не более двух строк со свойствами `Id` и `Total`; HTTP-запрос использует
имена сервиса `OrderID` и `Amount`.

При выполнении запроса провайдер переводит его `QueryCommand` в такой
OData-запрос. В примерах GET значения параметров показаны до URL-кодирования:

```text
GET /odata/Orders?$filter=(Amount gt 10)&$orderby=Amount&$top=2&$select=OrderID,Amount
```

## Поиск, страницы и подсчёт

Если сервис поддерживает `$search` для набора `Orders`, передайте поисковое
выражение OData в `Search`. Сервис сам определяет, по каким полям искать, и
применяет и `$search`, и фильтр `Where`. Пример ищет фразу `express delivery`
или слово `pickup` среди заказов на сумму больше 10, считает все совпадения
и возвращает вторую страницу: до 10 заказов в порядке их идентификаторов:

```csharp
var matches = orders
    .Search("\"express delivery\" OR pickup")
    .Where(order => order.Total > 10m);

var count = await matches.CountAsync();
var page = await matches
    .OrderBy(order => order.Id)
    .Offset(10)
    .Limit(10)
    .ToListAsync();
```

Эти вызовы отправляют два запроса. Запрос подсчёта использует те же фильтр и
поисковое выражение, что и запрос страницы, без сортировки и пагинации:

```text
GET /odata/Orders/$count?$filter=(Amount gt 10)&$search="express delivery" OR pickup
GET /odata/Orders?$filter=(Amount gt 10)&$search="express delivery" OR pickup&$orderby=OrderID&$skip=10&$top=10
```

`CountAsync()` запрашивает число через `/$count` без материализации
сущностей. Он не поддерживает пагинацию или предзагрузку. `AnyAsync()`
проверяет наличие результата: запрашивает не более одного подходящего
элемента и не поддерживает предзагрузку.

Чтобы получить строки и общее число совпадений в одном ответе коллекции,
вызовите `ToListWithCount()`:

```csharp
var (rows, totalCount) = await matches
    .OrderBy(order => order.Id)
    .Offset(10)
    .Limit(10)
    .ToListWithCount();
```

Провайдер отправляет `$count=true`. Сервис считает совпадения с учётом
фильтра и поиска до пагинации. Строки могут прийти на нескольких страницах.
Первый запрос выглядит так:

```text
GET /odata/Orders?$filter=(Amount gt 10)&$search="express delivery" OR pickup&$orderby=OrderID&$skip=10&$top=10&$count=true
```

## Запросы к связанным данным

Сопоставляйте свойства связанных типов через те же метаданные. Имена для
`$expand` берутся из навигационных свойств родительской модели. Чтобы отобрать
строки по сопоставленной коллекции, используйте `Any()` или `Any(predicate)` внутри
`Where`. Например, `Where(order => order.Lines.Any(line => line.Quantity > 10))`
отбирает заказы без загрузки их позиций. Если сопоставленные имена —
`Lines` и `Quantity`, провайдер отправляет такой запрос:

```text
GET /odata/Orders?$filter=Lines/any(n0:(n0/Quantity gt 10))
```

Вызовите `LoadWith`, чтобы загрузить сопоставленную ссылку или коллекцию
вместе с каждой строкой результата. Если у `Order` есть коллекция `Lines`,
а у каждой `Line` — ссылка `Product`, загрузите оба уровня:

```csharp
var withLines = await orders
    .LoadWith(order => order.Lines,
        ctx => ctx.From<Line>().LoadWith(line => line.Product))
    .ToCommand()
    .ToListAsync();
```

Если сопоставленные имена — `Lines` и `Product`, запрос выглядит так:

```text
GET /odata/Orders?$expand=Lines($expand=Product)
```

Если сервис поддерживает соответствующие параметры, в дочернем запросе к
коллекции можно использовать `Where`, `OrderBy`, `Search` и пагинацию.
Вызовите `SelectFields` внутри `LoadWith`, чтобы выбрать скалярные свойства
дочерней сущности. Остальные свойства сохранят значения CLR по умолчанию.
`SelectFields` работает и в корневом запросе; `Select` задаёт отдельную форму
результата и не сочетается с `LoadWith`.

## Вычисления и агрегаты на сервисе

Используйте `Select`, чтобы вернуть сопоставленные поля и скалярные вычисления
в одном результате:

```csharp
var adjusted = await orders
    .Select(order => new { order.Id, Adjusted = order.Total * 1.05m })
    .ToListAsync();
```

Провайдер задаёт вычисление через `$compute` и добавляет сгенерированное
имя в `$select`. В результате это значение доступно как `Adjusted`:

```text
GET /odata/Orders?$select=OrderID,NextormComputed0&$compute=(Amount mul 1.05) as NextormComputed0
```

Для группировки по сопоставленным скалярным полям используйте `GroupBy` и агрегаты,
например `SqlFunctions.Sql.sum`, `avg`, `min` или `max`, в проекции. Провайдер
переводит группировку и агрегаты в `$apply`. Например, при группировке
по сопоставленному полю `CustomerId` и суммировании `Total` запрос выглядит так:

```text
GET /odata/Orders?$apply=groupby((CustomerId),aggregate(Amount with sum as NextormAggregate0))
```

Операторы пакета `NextORM.Extensions` — `SelectGroup` и `SelectGroupHaving` — понижаются в тот же
конвейер `$apply`: ключи группировки выводятся из проекции вместо явного `GroupBy`, а условие
`SelectGroupHaving` добавляется как `filter(...)` после `groupby`, то есть фильтрует уже
сгруппированные строки на сервисе. Отправляются только отображаемые скалярные ключи и
поддерживаемые агрегаты (`count`, `sum`, `avg`, `min`, `max`, `count_distinct`); всё остальное
отклоняется до запроса и никогда не группируется локально. См.
[SelectGroup](05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup).

Чтобы передать готовую цепочку преобразований OData, вызовите
`web.From<Order>().Apply<TResult>(pipeline)`
через `WebContext`. Сопоставьте JSON-имена полей результата с именами,
которые возвращает сервис.

## Специальные возможности OData

По умолчанию контекст использует OData 4.0. Передайте `new Version(4, 1)`
в `UseOData` или конструктор `WebContext`, чтобы отправлять заголовки OData
`4.01` и использовать синтаксис 4.01, например `in` для проверки вхождения.
Доступность параметров и функций зависит от сервиса.

Чтобы вызвать функцию с сопоставленными полями и захваченными значениями,
используйте `ODataFunctions.Call<TResult>` в скалярном выражении.
Используйте `ODataFunctions.Parameter`, если функция сервиса принимает
именованные аргументы. Для функции, привязанной к сопоставленному ресурсу,
вызовите `ODataFunctions.CallBound<TResult>`. Имя канонической функции,
например `geo.distance`, передайте в `Call`. Используйте
`ODataFunctions.Expression<TResult>` для доверенного синтаксиса OData без
прямого аналога в C#.

Чтобы сравнивать перечисления и использовать `HasFlag`, укажите полное имя
типа EDM в атрибуте `[ODataTypeName("ServiceNamespace.TypeName")]` на CLR-типе.

Для обращения по ключу, вызова импортированной функции или запроса `/$ref`
вызовите `WebContext.ReadResource`, чтобы прочитать тело ответа, либо
`ReadCollection<TResult>`, чтобы перечислить элементы коллекции JSON.
Передайте путь относительно корня сервиса и словарь значений параметров без
URL-кодирования. Например, если сервис публикует набор `Orders`, можно
прочитать аннотацию с числом дочерних элементов:

```csharp
using var web = new WebContext(new Uri("https://example.com/odata/"));
var options = new Dictionary<string, string> { ["$expand"] = "Lines($count=true)" };
await foreach (var item in web.ReadCollection<System.Text.Json.JsonElement>(
    "Orders", options))
{
    Console.WriteLine(item);
}
```

Используйте доверенный синтаксис OData в пути и значениях параметров. Для
типизированных элементов коллекции используйте JSON-имена свойств сервиса.

## Как устроен провайдер

Провайдер переводит поддерживаемые выражения в параметры OData: `Where` —
в `$filter`, сортировку — в `$orderby`, `Offset` и `Limit` — в `$skip`
и `$top`. `Select`, `Search` и `LoadWith` преобразуются в `$select`, `$search`
и `$expand`. Для поддерживаемых функций используйте обычные выражения C#.
Например, если у `Order` есть сопоставленное поле `Description`, используйте
`order.Description.Contains("pickup")` для поиска по подстроке или
`order.Description.Length` как ключ сортировки. Для условий по
сопоставленной коллекции используйте `Any` и `All`. Неподдерживаемые
выражения провайдер отклоняет без локального выполнения. При повторном
запуске подготовленной команды фильтры и вычисляемые проекции используют
текущие значения захваченных переменных.

Контекст владеет HTTP-клиентом. Он читает страницы
JSON и формирует результат из выбранных полей или сущностей. Для основного
набора результатов и раскрытых коллекций контекст следует по обязательным
ссылкам `@odata.nextLink` только на том же источнике, в пределах корневого
пути сервиса и по поддерживаемым путям. Контекст не передаёт учётные данные
приложения или файлы cookie и не следует за перенаправлениями. Освободите
контекст после работы.

## Передача параметров запроса в теле

Если сервис OData 4.01 поддерживает `/$query`, можно отправлять параметры
первого запроса в теле POST с типом `text/plain`. Используйте этот режим,
если фильтр или другие параметры не помещаются в URL:

```csharp
using var context = new DataContextBuilder()
    .UseOData(serviceRoot, new Version(4, 1), useQueryBody: true)
    .CreateDataContext();

var rows = await context.From<Order>()
    .Where(order => order.Total > 10m)
    .ToListAsync();
```

В первом запросе провайдер передаёт закодированный параметр `$filter` в теле:

```http
POST /odata/Orders/$query
Content-Type: text/plain; charset=utf-8

$filter=%28Amount%20gt%2010%29
```

Если вы создаёте `WebContext` напрямую, задайте `UseQueryBody = true`.
Следующие страницы провайдер по-прежнему читает через GET по ссылкам сервиса.

Чтобы отправить через POST только отдельный запрос, вызовите `WithQueryBody()`
на запросе сущности, на команде после `Select` или на `WebQuery` до проекции.
Вызов `WithQueryBody(false)` отправляет конкретный запрос через GET, даже
если в контексте по умолчанию включён POST.

## Пакетное чтение

Используйте `CreateBatchBuilder` с `AddQuery` и `ExecuteAsync`, чтобы
отправить несколько запросов чтения через один `POST /$batch`:

```csharp
var orders = context.From<Order>();
var result = await context.CreateBatchBuilder()
    .AddQuery(orders.Where(order => order.Total > 10m).Select(order => order.Id))
    .AddQuery(orders.Where(order => order.Total <= 10m).Select(order => order.Id))
    .ExecuteAsync();

var largerOrders = result.Read<int>();
var smallerOrders = result.Read<int>();
```

Порядок наборов результатов совпадает с порядком запросов. Для OData 4.0
провайдер использует формат multipart, для 4.01 — JSON. По умолчанию операции
в пакете используют GET. Для OData 4.01 вызовите `WithQueryBody()` на нужной
команде перед `AddQuery`, чтобы отправить её как `POST /$query` внутри пакета.
Сервис должен поддерживать `/$query` внутри JSON-пакетов. Если операция завершается ошибкой,
пакет выбрасывает исключение с её HTTP-статусом. Дополнительные страницы
результатов загружаются отдельно по ссылкам сервиса. Пакеты OData
поддерживают асинхронное чтение с буферизацией, в том числе один набор
результатов через `Query(...).ToListAsync()`.

## Лимиты чтения и ошибки

Размер страницы ограничен 16 МиБ. На все запросы и материализацию в рамках
одного чтения коллекции отводится 60 секунд. Для основного набора результатов
и раскрытых коллекций действуют общие пределы: 10 000 страниц, 128 МиБ данных
и 10 000 материализованных элементов вместе с раскрытыми сущностями.

При ошибке HTTP, превышении лимита или сбое обязательного продолжения
чтение в список завершается ошибкой без частичного результата.
При перечислении через `ToAsyncEnumerable` уже выданные строки остаются
доступны, а исключение возникает в момент сбоя.

## Отдача EDM модели как `$metadata`

Пакет `nextorm.edm` формирует EDMX-документ модели Nextorm — документ, который сервис
OData отдаёт по адресу `$metadata` (правила именования, соответствие типов и ошибки см. в
[пакете метаданных EDM](../advanced/edm-metadata-package.md)). Чтобы отдавать его из
веб-эндпоинта, передайте поток тела ответа в `Generate`: документ пишется через `XmlWriter`
прямо в поток, без промежуточной строки документа, и поток остаётся открытым (сброшен, но не
закрыт — распоряжается им вызывающий код):

```csharp
app.MapGet("/$metadata", (HttpContext context) =>
{
    context.Response.ContentType = "application/edmx+xml";
    EdmMetadataGenerator.Generate("MyShop", context.Response.Body, typeof(Order), typeof(Line));
    return Task.CompletedTask;
});
```

Модель полностью разрешается и проверяется до первого записанного байта, поэтому ошибка
модели не трогает тело ответа. Те же перегрузки для приёмника есть у `EdmModelBuilder`
(`Generate(Stream)`, `Generate(TextWriter)`, `Generate(XmlWriter)`); вариант без параметров,
возвращающий `string`, остаётся удобным путём для вызывающих, которым документ нужен текстом.
Обратите внимание на границу ответственности: `nextorm.edm` только формирует EDM-документ —
хостинг службы и реализация операций с данными за `$metadata` остаются за хостом.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCM-005`](../features/index.md#dcm-005) | Пакет запросов OData (`$batch` только для чтения) |
