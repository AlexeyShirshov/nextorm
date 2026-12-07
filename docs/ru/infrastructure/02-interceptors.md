# Интерцепторы

Используйте интерцепторы, чтобы отслеживать подготовку SQL-запросов, выполнение команд или открытие соединения, а также проверять доступ к сущностям в SQL-операциях без наследования от `DataContext`.

## Обзор

Выберите интерцептор в зависимости от того, что нужно отслеживать:

| Интерфейс | Что отслеживает | Обратные вызовы |
|---|---|---|
| [`IQueryPreparationInterceptor`](xref:NextORM.Core.IQueryPreparationInterceptor) | [Подготовка запросов](#диагностика-подготовки-запросов) | `OnPreparation` |
| [`IQueryInterceptor`](xref:NextORM.Core.IQueryInterceptor) | [Выполнение команд](#интерцептор-запросов) | `CommandInitialized`, `CommandExecuting`, `CommandExecuted`, `CommandFailed` |
| [`IConnectionInterceptor`](xref:NextORM.Core.IConnectionInterceptor) | [Открытие соединения](#интерцептор-соединения) | `ConnectionOpening`, `ConnectionOpened` |

## Диагностика подготовки запросов

Используйте `IQueryPreparationInterceptor`, чтобы считать попадания в кэш планов, промахи и обходы кэша или измерять длительность этапов подготовки, например построения ключа кэша и генерации SQL. Приложение агрегирует и экспортирует эти данные независимо от семплирования трассировки.

### Реализация обработчика подготовки

В конце подготовки NextORM вызывает `OnPreparation(in QueryPreparationObservation observation)` для каждого зафиксированного события, выбранного через `Events`. Чтобы запросить замеры длительности для отдельных событий, задайте `TimedEvents`. По умолчанию `Events` включает все виды событий, а `TimedEvents` не включает ни одного.

Тип события доступен в `observation.Event`. Если для события не запрошен замер, `observation.Elapsed` равен `null`. Свойство `Outcome` заполнено у событий, которые сообщают результат работы с кэшем или подготовки.

Успешная подготовка даёт один логический результат: `Hit`, `Miss` или `Bypass`. Проверки кэша и успешные записи в кэш — отдельные события; их число может отличаться от числа логических результатов. Неуспешная подготовка не даёт успешного результата, а исключение в интерцепторе не меняет исход запроса.

Этот пример подписывается на события `Result` и выводит результат подготовки:

```csharp
using System;
using NextORM.Core;

public sealed class PreparationLogger : IQueryPreparationInterceptor
{
    public QueryPreparationEvents Events => QueryPreparationEvents.Result;

    public void OnPreparation(in QueryPreparationObservation observation)
        => Console.WriteLine($"Query preparation: {observation.Outcome}");
}
```

### Регистрация интерцептора подготовки запросов

Чтобы зарегистрировать экземпляр, вызовите `AddPreparationInterceptor` на builder до создания контекста:

```csharp
var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddPreparationInterceptor(new PreparationLogger());

using var ctx = builder.CreateDataContext();
```

Чтобы получать интерцептор из контейнера зависимостей (DI), зарегистрируйте реализацию как сервис и вызовите `AddInterceptor<T>()` в конфигурации контекста:

```csharp
services.AddScoped<PreparationLogger>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<PreparationLogger>());
```

Оба способа настраивают контексты, которые создаёт builder. Добавить интерцептор подготовки в уже созданный `DataContext` нельзя.

## Настройте проверку доступа к сущностям в SQL-операциях

Реализуйте [`IEntityAccessInterceptor`](xref:NextORM.Core.IEntityAccessInterceptor),
чтобы применять правила доступа вашего приложения к сопоставленным сущностям.
Этот интерфейс расширяет `IQueryInterceptor`. Реализуйте метод:

```csharp
bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext);
```

`entityType` — сопоставленный CLR-тип сущности, а не имя таблицы или тип
проекции. `operation` — значение
[`EntityOperation`](xref:NextORM.Core.EntityOperation): `Select`, `Insert`,
`Update` или `Delete`. Используйте `dataContext`, контекст выполнения операции,
чтобы проверить права текущего вызывающего. Кто выполняет операцию, определяет
ваше приложение. В NextORM нет встроенного списка контроля доступа.

Зарегистрируйте экземпляр через `builder.AddInterceptor(instance)`. Если
builder создан через контейнер внедрения зависимостей, зарегистрируйте
реализацию как сервис и вызовите `AddInterceptor<T>()` или
`AddInterceptor(Type)`. Отдельная регистрация политики или флаг не нужны.

Во время выполнения NextORM проверяет каждую уникальную пару «тип сущности —
операция». Например, для соединения двух сопоставленных сущностей нужен
`Select` на обе сущности, а для вставки из запроса — `Insert` на целевую
сущность и `Select` на сопоставленные источники. Чтобы разрешить пару,
верните `true`, чтобы запретить — `false`. При отказе по любой паре NextORM
выбрасывает `UnauthorizedAccessException` до выполнения любой части операции
и до выдачи результатов, в том числе при потоковом чтении. При каждом новом
выполнении NextORM повторяет проверку, даже если переиспользует подготовленный
или кэшированный план. Решения о доступе не кэшируются.

Если интерцептор доступа зарегистрирован, NextORM отклоняет непрозрачный
SQL: команды, для которых нельзя определить требуемые пары, например
пользовательский SQL или вызов хранимой процедуры. `BindEntity` не снимает
это ограничение для raw SQL. [Запрет raw SQL](../guide/14-raw-sql.md)
действует независимо: его отключение не отменяет проверку доступа к
сущностям, а разрешение интерцептора не отменяет запрет raw SQL.

Политика распространяется только на выполнение SQL через NextORM. Она не
влияет на контексты InMemory, File и Web, не охватывает прямой доступ через
ADO.NET и не заменяет защиту на уровне строк в СУБД. Без интерцептора
доступа поведение не меняется.

Если вызвать `PrepareBuffered()` или `PrepareStreaming()` для bulk-insert CTE
на контексте без интерцептора доступа к сущностям, NextORM сохраняет снимок
синхронного источника `IEnumerable<T>` во время подготовки для сохранения прежнего
поведения (поэтому пользовательский `IEnumerable<T>` с побочными эффектами будет
перечислен на этапе подготовки). При последующем выполнении такого
подготовленного запроса на контексте с интерцептором доступа NextORM заново
проверяет все обязательные пары, привязывает фильтры строк и формирует
операцию на исполняющем контексте до любого эффекта в БД и без повторного
перечисления источника.

## Интерцептор запросов

Используйте `IQueryInterceptor`, чтобы записывать выполняемый SQL, замерять длительность команд, регистрировать ошибки провайдера или задавать настройки команды, например таймаут. Обработчики получают события обычных SQL-команд, включая мутации. Выполнение SQL-батчей эти обработчики не отслеживают. См. [Трассировка SQL-батчей](06-telemetry.md#трассировка-sql-батчей).

### Реализация обработчиков команд

Каждый обработчик получает [`CommandEventData`](xref:NextORM.Core.CommandEventData) и `DbCommand`. У методов интерфейса есть пустые реализации по умолчанию, поэтому реализуйте только нужные обработчики:

| Обработчик | Когда NextORM его вызывает |
|---|---|
| `CommandInitialized` | После создания команды и привязки параметров. Срабатывает в том числе при первом использовании на соединении плана из кэша, построенного на другом соединении. При переиспользовании команды на том же соединении не срабатывает; для некэшируемой команды мутации срабатывает при каждом выполнении. |
| `CommandExecuting` | Непосредственно перед каждым выполнением, со значениями параметров этого вызова. |
| `CommandExecuted` | После успешного выполнения команды провайдером. Обработчик получает затраченное время как `TimeSpan`. Для команд чтения замер заканчивается, когда провайдер возвращает объект чтения, до чтения строк. |
| `CommandFailed` | Если выполнение завершилось исключением. Обработчик получает исключение провайдера, которое NextORM пробрасывает без изменений. |

Используйте `CommandInitialized` для настроек вроде таймаута. Не меняйте `CommandText`: NextORM может повторно использовать команду на том же соединении.

Этот пример выводит SQL до выполнения, затраченное время после успеха и тип исключения после ошибки:

```csharp
using System;
using System.Data.Common;
using NextORM.Core;

public sealed class TimingInterceptor : IQueryInterceptor
{
    public void CommandExecuting(CommandEventData eventData, DbCommand command)
        => Console.WriteLine($"executing: {eventData.Sql}");

    public void CommandExecuted(
        CommandEventData eventData, DbCommand command, TimeSpan elapsed)
        => Console.WriteLine($"executed in {elapsed.TotalMilliseconds:F1} ms");

    public void CommandFailed(
        CommandEventData eventData, DbCommand command, Exception exception)
        => Console.WriteLine($"failed: {exception.GetType().Name}");
}
```

### Регистрация интерцептора запросов

Чтобы применить экземпляр ко всем контекстам, которые создаёт builder, вызовите на нём `AddInterceptor`:

```csharp
var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddInterceptor(new TimingInterceptor());

using var ctx = builder.CreateDataContext();
```

Чтобы получать интерцептор из DI, зарегистрируйте его тип и вызовите `AddInterceptor<T>()`:

```csharp
services.AddScoped<TimingInterceptor>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<TimingInterceptor>());
```

Чтобы добавить экземпляр в один уже созданный контекст, вызовите `ctx.AddInterceptor(new TimingInterceptor())` на `DataContext`. В интерфейсе `IDataContext` этого метода нет.

## Интерцептор соединения

Используйте `IConnectionInterceptor`, чтобы отслеживать открытие соединения, например записывать источник данных или считать открытия.

### Реализация обработчиков соединения

NextORM вызывает `ConnectionOpening` непосредственно перед открытием соединения, а `ConnectionOpened` — после успешного открытия. Оба обработчика получают [`ConnectionEventData`](xref:NextORM.Core.ConnectionEventData): свойство `Connection` содержит `DbConnection`. У обоих методов есть пустые реализации по умолчанию.

Обработчики срабатывают и при синхронном, и при асинхронном открытии. Если запрос переиспользует уже открытое соединение, NextORM их не вызывает.

Этот пример выводит тип соединения перед открытием и источник данных после открытия:

```csharp
using System;
using NextORM.Core;

public sealed class AuditConnectionInterceptor : IConnectionInterceptor
{
    public void ConnectionOpening(ConnectionEventData eventData)
        => Console.WriteLine($"opening {eventData.Connection.GetType().Name}");

    public void ConnectionOpened(ConnectionEventData eventData)
        => Console.WriteLine($"opened {eventData.Connection.DataSource}");
}
```

### Регистрация интерцептора соединения

Чтобы применить экземпляр ко всем контекстам, которые создаёт builder, вызовите на нём `AddInterceptor`:

```csharp
var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddInterceptor(new AuditConnectionInterceptor());

using var ctx = builder.CreateDataContext();
```

Чтобы получать интерцептор из DI, зарегистрируйте его тип и вызовите `AddInterceptor<T>()`:

```csharp
services.AddScoped<AuditConnectionInterceptor>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<AuditConnectionInterceptor>());
```

Чтобы добавить экземпляр в один уже созданный контекст, вызовите `ctx.AddInterceptor(new AuditConnectionInterceptor())` на `DataContext`. В интерфейсе `IDataContext` этого метода нет.

## Правила регистрации

`AddInterceptor<T>()` и `AddInterceptor(Type)` требуют builder с доступом к DI. Builder получает сервис указанного типа из своей области видимости один раз при создании контекста. Контейнер управляет временем жизни интерцептора и освобождает его.

Указанный тип должен быть закрытым ссылочным типом и реализовывать хотя бы один интерфейс интерцептора. Открытый обобщённый тип или тип значения приводит к `ArgumentException`, а `null` — к `ArgumentNullException`. Полученный экземпляр подключается к каждому конвейеру, интерфейс которого он реализует.

Для экземпляра ключ регистрации — его фактический тип, для регистрации по типу — указанный тип сервиса. При совпадении ключей действует первая регистрация, даже если вы смешиваете оба способа. В каждом конвейере NextORM вызывает интерцепторы в порядке регистрации. Интерцепторы, добавленные непосредственно в контекст, вызываются после зарегистрированных на builder.

Если у builder нет доступа к DI, при регистрации по типу `CreateDataContext()` выбрасывает `InvalidOperationException` до вызова фабрики. Это относится и к мосту EF Core (`CreateNextOrmContext`): в `configure` передайте builder экземпляр. Если builder имеет доступ к DI, но сервис не зарегистрирован, ошибка возникает при получении сервиса, также до вызова фабрики.

Если вы используете один экземпляр интерцептора в нескольких контекстах, его обработчики могут вызываться параллельно. На одном контексте и соединении выполняйте только одну операцию за раз. Добавление интерцептора команд или соединений в контекст не меняет обработчики, уже выбранные для события.

## Ограничения

* Эти интерцепторы применяются к SQL-контекстам. `InMemoryDataContext` их не вызывает.
* Обработчики команд не отслеживают выполнение SQL-батчей. См. [Трассировка SQL-батчей](06-telemetry.md#трассировка-sql-батчей).
* Отдельного интерцептора преобразования исключений нет. Чтобы преобразовать исключение провайдера в исключение приложения, обработайте его вокруг терминальной операции. Для потокового запроса обработайте исключение во время перечисления результатов.

## См. также

* [Телеметрия и трассировка](06-telemetry.md)
* [Соединения](01-connections.md)
* [Кэш планов и переиспользование запросов](../engine/03-plan-cache-and-reuse.md)
* [Внедрение зависимостей](../getting-started/04-dependency-injection.md)
* [Справочник API](../advanced/api-reference.md)
