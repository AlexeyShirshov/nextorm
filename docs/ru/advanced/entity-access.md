# Авторизация доступа к сущностям

Используйте [`IEntityAccessPolicy`](xref:NextORM.Core.IEntityAccessPolicy) вместе с [`DataContext.ConfigureRawSqlPolicy`](xref:NextORM.Core.DataContext.ConfigureRawSqlPolicy(System.Boolean)), чтобы применять правила доступа на уровне сущностей ко всем SQL-операциям до выполнения команды и выдачи результатов.

## Запретите raw SQL при запуске приложения

Авторизация на уровне сущностей имеет смысл только при глобальном запрете прямого SQL. Вызовите `ConfigureRawSqlPolicy` один раз при старте приложения, до создания любого SQL-контекста NextORM:

```csharp
NextORM.Core.DataContext.ConfigureRawSqlPolicy(disallowRawSql: true);
```

Настройка действует на все SQL-контексты NextORM в процессе (созданные напрямую и через DI) и отклоняет пользовательский SQL, несопоставленные SQL-источники, а также raw SQL в подготовленных запросах и пакетах. Если не вызвать этот метод, первый SQL-контекст фиксирует значение `false`, а любой последующий вызов настройки выбросит `InvalidOperationException`. Подробнее см. в разделе [Запрет выполнения raw SQL](../guide/14-raw-sql.md#запрет-выполнения-raw-sql).

## Реализация политики доступа

Реализуйте интерфейс `IEntityAccessPolicy` и его единственный метод проверки:

```csharp
bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext);
```

* `entityType` — сопоставленный CLR-тип сущности, а не имя таблицы или тип проекции.
* `operation` — значение [`EntityOperation`](xref:NextORM.Core.EntityOperation): `Select`, `Insert`, `Update` или `Delete`.
* `dataContext` — контекст, выполняющий операцию. Используйте его, чтобы определить права текущего вызывающего; NextORM не предоставляет встроенный список контроля доступа.

Верните `true`, чтобы разрешить операцию, или `false`, чтобы запретить её. NextORM не кэширует решения о доступе, а один экземпляр политики может использоваться в нескольких контекстах одновременно, поэтому реализация должна быть потокобезопасной и опираться на права, уже доступные приложению.

В этом примере всем контекстам, кроме административных, разрешён только `Select` для `Order`:

```csharp
using System;
using NextORM.Core;

public sealed class ReadOnlyOrderPolicy(Func<IDataContext, bool> isAdmin) : IEntityAccessPolicy
{
    public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext)
        => isAdmin(dataContext) || (entityType == typeof(Order) && operation == EntityOperation.Select);
}
```

## Регистрация политики

Регистрируйте политику через стандартные методы регистрации интерцепторов на `DataContextBuilder` — отдельный флаг или метод настройки политики не нужен.

Чтобы применить экземпляр ко всем контекстам, которые создаёт builder, вызовите `AddInterceptor`:

```csharp
var builder = new DataContextBuilder()
    .UseSqlite("app.db")
    .AddInterceptor(new ReadOnlyOrderPolicy(ctx => /* проверка прав */ false));

using var ctx = builder.CreateDataContext();
```

Чтобы получать политику из контейнера внедрения зависимостей (DI), зарегистрируйте реализацию как сервис и вызовите `AddInterceptor<T>()` или `AddInterceptor(Type)`:

```csharp
services.AddScoped<ReadOnlyOrderPolicy>();

services.AddNextOrmContext(builder => builder
    .UseSqlite(connectionString)
    .AddInterceptor<ReadOnlyOrderPolicy>());
```

Порядок вызова, дедупликацию и правила ошибок DI см. в разделе [Правила регистрации](../infrastructure/02-interceptors.md#правила-регистрации).

## Как NextORM проверяет доступ

Во время выполнения NextORM собирает каждую уникальную пару `(entityType, operation)`, необходимую команде, и вызывает `IsAllowed` для каждой из них:

* Для запроса с соединением двух сопоставленных сущностей требуется `Select` на обе сущности.
* Для вставки из запроса требуется `Insert` на целевую сущность и `Select` на сопоставленные источники.

Если `IsAllowed` возвращает `false` хотя бы для одной пары, NextORM выбрасывает `UnauthorizedAccessException` до открытия соединения, выполнения любой части команды или выдачи результатов (включая потоковое чтение). NextORM повторяет проверку при каждом выполнении, даже если переиспользует подготовленный или кэшированный план запроса.

### Подготовленные bulk-insert CTE

Если вызвать `PrepareBuffered()` или `PrepareStreaming()` для bulk-insert CTE на контексте без `IEntityAccessPolicy`, NextORM сохраняет снимок синхронного источника `IEnumerable<T>` на этапе подготовки, чтобы сохранить семантику побочных эффектов. При последующем выполнении такого подготовленного запроса на контексте с интерцептором доступа NextORM проверяет все обязательные пары, привязывает фильтры строк и формирует операцию на исполняющем контексте до любого эффекта в БД и без повторного перечисления источника.

## Непрозрачный SQL и политика raw SQL

Доступ к сущностям требует только пары, которые можно установить по сопоставленной provenance. Если provenance команды нельзя свести к операциям над сущностями (пользовательский raw SQL, вызов хранимой процедуры, источники только по имени), доступ к сущностям её не заявляет: исполнение регулируется исключительно процессной политикой raw SQL. Запрещайте raw SQL через `ConfigureRawSqlPolicy(disallowRawSql: true)`, если непрозрачные команды не должны выполняться вообще. Вызов `BindEntity` не создаёт provenance для raw-источника.

Для сопоставленных операций оба механизма действуют независимо: отключение запрета raw SQL не отменяет проверку доступа к сущностям, а разрешение политики (`true`) не отменяет действие `ConfigureRawSqlPolicy(disallowRawSql: true)`.

## Область действия и ограничения

* Авторизация доступа к сущностям распространяется только на выполнение SQL через NextORM.
* Она не влияет на контексты `InMemoryDataContext`, `FileContext` и `WebContext`.
* Она не охватывает прямой доступ через ADO.NET и не заменяет защиту на уровне строк (RLS) в СУБД.
* Без зарегистрированного `IEntityAccessPolicy` поведение не меняется.

## Статическая политика уровня процесса

`IEntityAccessPolicy` — это политика конкретного контекста и запроса: она вызывается на каждом исполнении, включая cache hit, и получает исполняющий контекст.

Политика, которая не зависит от состояния запроса, может быть настроена один раз при старте и использоваться всеми контекстами:

```csharp
DataContext.ConfigureEntityAccessPolicy(new ApplicationAccessPolicy());
```

Статическая политика проверяется один раз на подготовленный план (решение мемоизируется на плане), поэтому при повторном использовании закешированного плана она больше не вызывается. Запросы без кеша проверяются на каждом исполнении. Настраивайте её до создания любого SQL-контекста: как и политика raw SQL, она задаётся один раз на процесс; без явной настройки первый SQL-контекст фиксирует значение «нет политики».

Статическая политика реализует `IEntityAccessPolicy` и не заменяет динамические политики: решение, зависящее от контекста, регистрируется на билдере через `AddEntityAccessPolicy(...)`, является read-only на время жизни контекста и вызывается на каждом исполнении, включая cache hit. Если билдер создан с провайдером сервисов, `AddEntityAccessPolicy<T>()` или `AddEntityAccessPolicy(Type)` разрешает политику из DI один раз на создание контекста.

## См. также

* [Глобальные фильтры запросов](query-filters.md)
* [Сырой SQL](../guide/14-raw-sql.md)
* [Интерцепторы](../infrastructure/02-interceptors.md)
* [Внедрение зависимостей](../getting-started/04-dependency-injection.md)
