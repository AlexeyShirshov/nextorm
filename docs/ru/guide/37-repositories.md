# Репозитории и контекст приложения

В этом руководстве вы настроите контекст приложения, чтобы использовать
одни и те же именованные репозитории и запросы в нескольких сервисах.

## Сессия контекста и репозитория

`app.Session` и `app.Orders.Session` предоставляют одну заимствованную сессию
`IDataSession`. Начните запрос к сущности с `app.Session.From<Order>()`.
Расширения для подготовки и выполнения с явным `IDataContext`, а также
перегрузки `From` с репозиторием или построителем сохраняют путь `app.DataContext`.
См. [переход на Session API](../getting-started/06-data-session-migration.md).

## Зачем нужен `RepositoryContext`?

Код приложения может работать с `IDataSession` провайдера напрямую.
Свой класс на базе `RepositoryContext` пригодится, когда нескольким сервисам
нужны одни и те же точки входа и запросы. Например, внедрите `AppRepositoryContext`, чтобы
каждый сервис мог начать с `app.Orders` или вызвать `app.QueryUnpaidOrders()`,
не повторяя условие «заказ не оплачен».

NextORM предоставляет базовый класс `NextORM.Core.Repositories.RepositoryContext`.
Напишите `AppRepositoryContext` вручную или [сгенерируйте его из существующей
базы](../getting-started/05-existing-database.md). Базовый класс хранит переданный
`IDataSession` и предоставляет защищённый метод `Repository<T>()`, который
создаёт и переиспользует репозиторий для типа сущности. Запросы по-прежнему
выполняет провайдер. Этот слой не создаёт отдельного соединения или транзакции.

`IRepository<Order>` — точка входа для одного типа сущностей. Контекст
приложения объединяет такие точки входа (`Orders`, `Customers`) и хранит
методы с общими запросами. Для каждой сущности не нужно писать отдельный
класс репозитория. Если вам достаточно `dataContext.From<Order>()`,
используйте его напрямую: и свой контекст на базе `RepositoryContext`, и
репозитории необязательны.

## Именованный доступ к сущности

Оба вызова считают заказы, используя один и тот же контекст базы данных,
маппинг и фильтры. Здесь и в следующих примерах используйте токен отмены,
полученный от вызывающего кода:

```csharp
var countFromContext = await dataContext.From<Order>()
    .CountAsync(cancellationToken);
var countFromRepository = await app.Orders.CountAsync(cancellationToken);
```

Здесь `dataContext` — тот же экземпляр, что и `app.Session`. Свойство
`app.Orders` имеет тип `IRepository<Order>`: это не таблица и не список уже
загруженных заказов. Обращение к свойству не читает строки. В этом примере
запрос выполняет `CountAsync()`.

Доменный репозиторий может предоставлять прикладную операцию, например
`FindUnpaidOrders`, и скрывать, как устроен запрос к базе. `IRepository<T>`
в NextORM не определяет такие операции: запрос и его условия по-прежнему
задаёт вызывающий код. Репозиторий также не отслеживает изменения сущностей
и не сохраняет их через `SaveChanges`.

**Перед началом:** Сопоставьте `Order` и `Customer` с таблицами базы данных с
уникальными значениями `Id`. В примерах также используются `Order.CustomerId`,
`Order.IsArchived` и `Order.IsPaid`. См. [«Сущности и метаданные»](../getting-started/03-entities-and-metadata.md)
и [«Внедрение зависимостей»](../getting-started/04-dependency-injection.md).

## Настройте контекст приложения

1. Унаследуйте контекст приложения от `RepositoryContext`.
   Объявите свойства для сущностей и вынесите повторно используемые запросы
   в методы, такие как `QueryUnpaidOrders()`:

   ```csharp
   using NextORM.Core;
   using NextORM.Core.Repositories;

   public sealed class AppRepositoryContext(IDataSession provider)
       : RepositoryContext(provider)
   {
       public IRepository<Order> Orders => Repository<Order>();
       public IRepository<Customer> Customers => Repository<Customer>();

       public EntityBuilder<Order> QueryUnpaidOrders() =>
           Orders.Query().Where(order => !order.IsPaid);
   }
   ```

2. После регистрации провайдера как `IDataSession` с временем жизни `scoped`
   зарегистрируйте контекст приложения в той же коллекции сервисов:

   ```csharp
   services.AddScoped<AppRepositoryContext>();
   ```

3. Внедрите `AppRepositoryContext` в сервис, который разрешается в этой области
   видимости. Чтобы проверить настройку, дождитесь результата
   `app.Orders.CountAsync(cancellationToken)`: метод возвращает число заказов,
   доступных с учётом фильтров провайдера.

Контекст приложения заимствует провайдер: он не выполняет команды сам и не
освобождает провайдер. Через `app.Session` доступен тот же экземпляр
`IDataSession`. Маппинг, глобальные фильтры, транзакции и кеш остаются у провайдера.

## Запускайте независимые запросы

Начинайте каждый запрос с репозитория. Например, прочитайте активные заказы,
а затем посчитайте архивные: условие первого запроса не перейдёт во второй.

```csharp
var activeOrders = await app.Orders.Query().Where(o => !o.IsArchived)
    .ToListAsync(cancellationToken);
var archivedCount = await app.Orders.Query().Where(o => o.IsArchived)
    .CountAsync(cancellationToken);
```

Чтобы прочитать только идентификаторы заказов через fluent API, вызовите `Select` на `Query()`:

```csharp
var orderIds = await app.Orders.Query().Select(order => order.Id)
    .ToListAsync(cancellationToken);
```

Агрегатные запросы также можно выполнять прямо на репозитории. В этом примере
`Order.Id` имеет числовой тип:

```csharp
var count = app.Orders.Count();
var highestId = app.Orders.Max(order => order.Id);
var averageId = await app.Orders.AvgAsync(order => order.Id, cancellationToken);
```

Для `LongCount`, `Min`, `Sum`, `Stdev`, `Stdevp`, `Var` и `Varp` тоже доступны
синхронные и асинхронные вызовы прямо на репозитории. Типы результатов и поддержку
провайдеров см. в разделе [Группировка и агрегаты](05-grouping-and-aggregates.md).

Запрос можно также начать с `Page` или `LeftJoin`.
Методы вроде `AnyAsync` и `ToArrayAsync` сразу выполняют запрос. Каждый вызов
начинает независимый запрос: контекст кеширует репозиторий, а не построитель.
Если нужная перегрузка или метод конкретного провайдера недоступны на
репозитории, получите построитель через `Query()`.

## Используйте репозиторий как нативный источник LINQ

`IRepository<T>` наследует `IQueryable<T>`, поэтому репозиторий можно
использовать напрямую везде, где раньше был нужен
`repository.Query().AsQueryable()`. Обзор провайдера, его корни и правила
выполнения см. в разделе [LINQ-провайдер](38-linq-provider.md). Обращение к
свойству по-прежнему не читает
строки: нативный корень создаётся лениво и делегирует в
`Query().AsQueryable()` с тем же маппингом, фильтрами и владением контекстом.
При подключённом `System.Linq` стандартные вызовы `Where`, `Select`,
`OrderBy` и `GroupBy` привязываются к `System.Linq.Queryable` поверх этого
корня, а композиция отложена — SQL не выполняется, пока вы не материализуете
запрос:

```csharp
IQueryable<Order> orders = app.Orders;

var unpaidIds = from o in app.Orders
                where o.Amount > 100
                orderby o.Id descending
                select o.Id;

// Для подключения добавьте using NextORM.Linq; в начало файла.
var rows = await unpaidIds.ToListAsync(cancellationToken);

// Fluent-построитель по-прежнему доступен одним явным вызовом:
var fluentRows = await app.Orders.Query().Where(o => o.Amount > 100)
    .ToListAsync(cancellationToken);
```

Даже голый корень экспортирует свою команду без выполнения:
`((IQueryable<Order>)app.Orders).ToQueryCommand()`. Для явной работы с командой
используйте `unpaidIds.ToQueryCommand().ToListAsync(cancellationToken)`.
См. [асинхронные терминалы и совместное использование с EF Core](38-linq-provider.md#async-terminals).
Независимые цепочки не
разделяют состояние, а нематериализованный запрос можно перечислять повторно —
в точности как контрольный `.Query().AsQueryable()`. Запросы по-прежнему
выполняет база данных через существующий нативный провайдер; клиентского
fallback для неподдерживаемых форм нет — они отклоняются там же, где их
отклоняет контрольный путь.

## Используйте queryable-источник на стороне сервера

Статический тип аргумента-источника определяет, как NextORM его потребляет, —
значение времени выполнения этот выбор изменить не может:

| Статический тип источника | Обработка |
|---|---|
| `IQueryable<T>` (включая репозиторий или нативный запрос) | Серверная: SQL-подзапрос, `MERGE ... USING (<select>)` или `INSERT ... SELECT`, без лишнего отдельного `SELECT` для источника |
| `EntityBuilder<T>` / `QueryCommand<T>` | Серверная через существующие маршруты построителя/команды |
| `IEnumerable<T>` / `IList<T>` / массивы / списки | Клиентские списки значений или батчи, даже если в рантайме объект — нативный запрос |

```csharp
IQueryable<Order> query = app.Orders.Where(o => o.IsPaid);
IEnumerable<Order> values = query;

merge.Using(query);   // серверный источник-запрос
merge.Using(values);  // альтернатива: клиентский батч
```

То же правило статического типа применяется к `SqlFunctions.Sql.@in` /
`not_in` и к mapped-перегрузке `InsertBuilder.Values(source, mapping)`.
`AsEnumerable()` выбирает клиентский маршрут и сам по себе строки не читает;
последующее перечисление выполнит источник. Сохраняйте статический тип
queryable для SQL-источника и типизируйте последовательность коллекцией, если
нужно клиентское потребление. Ненативные queryable-источники или источники из
другого контекста на серверном маршруте отклоняются до чтения любых строк.

## Миграция: что изменилось в существующем коде

Это **ломающее изменение исходного кода**, зафиксированное по требованиям
работы над репозиториями; оно не представляется как общая обратная
совместимость:

- `IRepository<TEntity>` теперь наследует `IQueryable<TEntity>`. Внешним
  реализациям интерфейса нужно предоставить унаследованные члены (или
  отказаться от прямой реализации интерфейса и использовать встроенный
  репозиторий).
- При подключённом `System.Linq` вызовы, которые раньше запускали fluent-построитель, —
  `Where`, `Select`, `SelectMany`, одноключевой `GroupBy`, `Distinct`,
  выраженные `OrderBy`/`OrderByDescending` и синхронные `Any`, `Count`,
  `LongCount`, `First`, `FirstOrDefault`, `Single`, `SingleOrDefault`, `Min`,
  `Max` и `Sum`, — теперь привязываются к `System.Linq.Queryable` поверх
  нативного корня. Чтобы сохранить семантику построителя, используйте
  `repository.Query()`, например `repository.Query().OrderBy(...).Limit(...)`.
- Проверьте объявления `var`: `var ids = rows.Select(r => r.Id)` теперь
  выводит `IQueryable<int>` вместо `QueryCommand<int>`, а повторный `OrderBy`
  — это вторичная сортировка поверх нативного корня, а не перезапуск
  построителя.
- Каждый выведенный стартер сохраняется как обычный статический форвардер,
  `RepositoryExtensions.Where(repository, predicate)` и так далее, для явных
  вызовов и бинарей, скомпилированных под предыдущий релиз. Этот объём
  форвардинга — не общая гарантия совместимости для перекомпилированного
  исходного кода, рефлексии или сторонних реализаций.
- Селектор без подходящей перегрузки `Queryable` — например,
  `Expression<Func<Row, short>>` для `Sum`, — больше не разрешается в
  расширение репозитория. Используйте `rows.Query().Sum(selector)` или
  статический форвардер `RepositoryExtensions.Sum(rows, selector)`.

Не пересекающиеся с LINQ операции NextORM (предикатные соединения,
пользовательские параметры сортировки, алиасы, `Page`/`Limit`, параметры
маппинга, DML и async-помощники) сохраняют свои существующие вызовы.

Для `Repository<T>(configure)` действует то же правило первой регистрации
маппинга на процесс, что и для `From<T>(configure)`.

## Переиспользуйте и дополняйте запросы из своего контекста

Вынесите условие в метод контекста, если оно нужно в нескольких местах, но
каждое из них дополняет запрос по-своему. `QueryUnpaidOrders()` возвращает новый
`EntityBuilder<Order>` с условием «заказ не оплачен». Метод не выполняет SQL и
не загружает заказы. Например, добавьте фильтр по покупателю, чтобы получить
его неоплаченные заказы, или вызовите тот же метод, чтобы посчитать все
неоплаченные заказы:

```csharp
var orders = await app.QueryUnpaidOrders()
    .Where(order => order.CustomerId == customerId)
    .ToListAsync(cancellationToken);

var unpaidCount = await app.QueryUnpaidOrders().CountAsync(cancellationToken);
```

`customerId` — идентификатор покупателя, чьи заказы нужно получить. Запрос
списка учитывает оба условия. Подсчёт выполняет отдельный запрос без фильтра
по покупателю. Выполняйте оба запроса в области видимости, которой
принадлежит контекст провайдера.

Возвращайте `EntityBuilder<Order>`, если вызывающему коду нужно дополнить
запрос до выполнения. Чтобы скрыть API доступа к данным, выполните запрос
внутри метода и верните данные, а не построитель.

## Переиспользуйте подготовленный запрос между экземплярами контекста

Если один и тот же запрос выполняется с разными значениями параметров,
подготовьте его один раз и сохраните в статическом поле. Добавьте эти члены
в `AppRepositoryContext` и подключите `System.Collections.Generic`, `System.Threading`
и `System.Threading.Tasks`:

```csharp
private static IPreparedBufferedQueryCommand<Order>? _unpaidByCustomerPrepared;
private static object? _prepareLock;

public Task<List<Order>> FindUnpaidByCustomer(
    int customerId, CancellationToken cancellationToken)
{
    var prepared = LazyInitializer.EnsureInitialized(
        ref _unpaidByCustomerPrepared,
        ref _prepareLock,
        () => QueryUnpaidOrders()
            .Where(o => o.CustomerId == SqlFunctions.Parameter<int>(0))
            .PrepareBuffered(cancellationToken: cancellationToken));

    return prepared.ToListAsync(this.DataContext, cancellationToken, customerId);
}
```

При первом вызове `LazyInitializer` подготавливает запрос под блокировкой.
Следующие вызовы, в том числе из других областей видимости DI, переиспользуют
запрос и передают `customerId` как параметр `0`. В статическом поле нет ни
результатов, ни контекста. `this.DataContext` — свойство, унаследованное от
`RepositoryContext`. Оно возвращает совместимый `IDataContext` сессии,
переданной в конструктор. В `ToListAsync`
передавайте провайдер, а не сам `AppRepositoryContext`. Метод передаёт токен отмены
при первичной подготовке и при каждом выполнении.

Используйте общее поле только для экземпляров с одним провайдером, одинаковым
маппингом и одинаковой формой запроса. Если арендаторы используют разные схемы
или таблицы, подготовьте отдельный запрос для каждого маппинга. На одном
соединении выполняйте один и тот же подготовленный запрос последовательно.
Подробнее см. [«Кэш планов и повторное использование»](../engine/03-plan-cache-and-reuse.md).

## Используйте репозиторий в `From` или `Join`

Чтобы обратиться к отображённой таблице напрямую, передайте репозиторий.
Например, соедините заказы с покупателями без подзапросов:

```csharp
var withCustomers = app.DataContext.From(app.Orders)
    .Join(app.Customers, (order, customer) => order.CustomerId == customer.Id);
```

`From` и `Join` отклоняют репозитории, привязанные к другому экземпляру
`IDataContext`. Чтобы использовать отфильтрованный запрос как производный
источник, передайте его построитель:

```csharp
var archived = app.Orders.Query().Where(o => o.IsArchived);
var fromArchived = app.DataContext.From(archived);
```

## Изменяйте данные через репозиторий

Чтобы удалить архивный заказ по идентификатору, вызовите `DeleteAsync()`
на запросе с условием:

```csharp
var deleted = await app.Orders.Query().Where(o => o.Id == orderId && o.IsArchived)
    .DeleteAsync(cancellationToken);
```

На провайдере, который сообщает число затронутых строк, `deleted` равен `1`,
если заказ подходит под условие и доступен с учётом активных фильтров, и `0`,
если подходящего заказа нет. Команда использует тот же провайдер и участвует
в его активной транзакции, если она открыта.

`MakeInsert()`, `MakeUpdate()` и `MakeDelete()` каждый раз создают новый
построитель. Используйте `MakeDelete()`, если нужен метод построителя,
например `ToSql()`, `Returning(...)` или `All()`. Чтобы очистить таблицу на
провайдере с поддержкой `TRUNCATE TABLE`, вызовите `app.Orders.Truncate()` или
`await app.Orders.TruncateAsync(cancellationToken)`. О лимитах, ограничениях
провайдеров и очистке порциями см. [«Изменение данных (DELETE)»](18-delete-statement.md).
