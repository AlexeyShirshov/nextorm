# Внедрение зависимостей

> Зарегистрируйте сессию NextORM на область DI через `AddNextOrmSession` или сохраните существующую регистрацию `AddNextOrmContext`.

**Предварительные требования:** [Установка](01-installation.md) · [Быстрый старт](02-quickstart.md).

## Зарегистрируйте сессию

Для SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse или in-memory
зарегистрируйте сессию через `AddNextOrmSession`. Например, для существующего
файла SQLite:


```csharp
services.AddNextOrmSession(b => b.UseSqliteSession(databasePath));
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var session = scope.ServiceProvider.GetRequiredService<IDataSession>();
```

Этот путь создаёт построитель внутри фабрики, вызывает `CreateDataSession()`
и регистрирует `IDataSession`, а не `IDataSession` или отдельный
`DataSessionBuilder`. Для нескольких сессий используйте `AddKeyedNextOrmSession`
и разрешайте `IDataSession` по тому же ключу. Для типа, который контейнер может
создать сам, `AddNextOrmSession<T>()` регистрирует `T` и `IDataSession` как один
экземпляр в области DI. Освобождение такого `T` должно быть идемпотентным.

Далее описан сохранённый API `AddNextOrmContext`. Не смешивайте его настройки
фабрики с Session API: см. [переход на Session API](06-data-session-migration.md).

## Обзор

Выберите регистрацию через делегат настройки, если нужно настроить SQL-провайдер вызовами `Use…`.
Регистрация по типу подходит, когда контейнер может сам создать контекст, например
[`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession). Оба варианта доступны через
[`ServiceCollectionExtensions`](xref:NextORM.Core.ServiceCollectionExtensions) из
[`NextORM.Core`](xref:NextORM.Core) и работают с любым контейнером
`Microsoft.Extensions.DependencyInjection`.

Регистрация через делегат настройки добавляет scoped
[`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) и фабрику
[`IDataSession`](xref:NextORM.Core.IDataSession). Фабрика вызывает
[`CreateDataSession`](xref:NextORM.Core.DataSessionBuilder.CreateDataSession). Регистрация по типу
добавляет конкретный контекст со сроком жизни scoped и направляет `IDataSession` на тот же экземпляр.
Контейнер создаёт `TContext`, поэтому должен уметь разрешить параметры его конструктора.

Эти регистрации гарантируют:

* конкретный тип контекста регистрируется **один раз на область**, и получение конкретного типа и
  [`IDataSession`](xref:NextORM.Core.IDataSession) даёт **один и тот же экземпляр**;
* делегат настройки **обязателен** для регистрации на основе фабрики - передача `null` выбрасывает
  `ArgumentNullException` во время регистрации, а не во время разрешения;
* сам [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) является scoped, поэтому каждая область получает свежий построитель.

Keyed-варианты ([`AddKeyedNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddKeyedNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder},System.Object))) регистрируют построитель и [`IDataSession`](xref:NextORM.Core.IDataSession) под ключом сервиса, так что могут сосуществовать несколько по-разному настроенных контекстов.

## Регистрация контекста

Для SQL-провайдера настройте построитель в делегате параметров:

```csharp
var services = new ServiceCollection();

services.AddNextOrmContext(builder => builder.UseSqlite("app.db"));
```

Если для настройки провайдера нужна другая зависимость, например `ILoggerFactory`, используйте
перегрузку с `IServiceProvider`:

```csharp
services.AddNextOrmContext((sp, builder) =>
{
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
    builder
        .UseSqlServer(connectionString)
        .UseLoggerFactory(loggerFactory);
});
```

Если приложению нужны несколько по-разному настроенных контекстов, задайте им ключи:

```csharp
services.AddKeyedNextOrmContext(builder => builder.UsePostgres(reportingConnectionString), "reporting");
services.AddKeyedNextOrmContext<InMemoryDataSession>("audit"); // generic keyed type path
```

Создайте провайдер после регистрации обоих контекстов и получайте контекст с ключом из области:

```csharp
using var provider = services.BuildServiceProvider();
using var scope = provider.CreateScope();
var reporting = scope.ServiceProvider.GetRequiredKeyedService<IDataSession>("reporting");
```

Путь параметров регистрирует только [`IDataSession`](xref:NextORM.Core.IDataSession) и scoped
[`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder). Он не регистрирует конкретный тип
провайдера, например [`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession),
[`SqlServerDataSession`](xref:NextORM.SqlServer.SqlServerDataSession) или
[`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession). При такой регистрации получайте
`IDataSession`.

Для контекста, который контейнер может создать напрямую, используйте путь типа. В пределах одной
области конкретный тип и `IDataSession` указывают на один экземпляр:

```csharp
var typeServices = new ServiceCollection();
typeServices.AddNextOrmContext<InMemoryDataSession>();

using var typeProvider = typeServices.BuildServiceProvider();
using var typeScope = typeProvider.CreateScope();

var viaInterface = typeScope.ServiceProvider.GetRequiredService<IDataSession>();
var viaConcrete = typeScope.ServiceProvider.GetRequiredService<InMemoryDataSession>();
// viaInterface and viaConcrete are the same instance
```

## Интерцепторы через DI

Интерцептор можно зарегистрировать по типу сервиса, а не готовым экземпляром; builder разрешает его из области, создавшей builder:

```csharp
services.AddScoped<TimingInterceptor>();

services.AddNextOrmContext(builder => builder
    .UseSqlite("app.db")
    .AddInterceptor<TimingInterceptor>()); // или .AddInterceptor(typeof(TimingInterceptor))
```

Разрешение происходит один раз на создание контекста, поэтому scoped-, singleton- и transient-времена жизни соблюдаются, а владение освобождением остаётся за контейнером. Type-регистрация требует builder с DI — на отдельном builder она падает при `CreateDataSession()`, а незарегистрированный сервис — ошибкой `GetRequiredService` самого контейнера до вызова фабрики контекста. Порядок, дедупликацию и контракт ошибок см. в [«Интерцепторы»](../infrastructure/02-interceptors.md).

## Настройка построителя напрямую

[`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) можно также использовать без контейнера - именно это и вызывает DI-фабрика:

```csharp
var builder = new DataSessionBuilder()
    .UseSqlite("app.db")
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(false);

using var dataSession = builder.CreateDataSession();
// Without a Use… call (or an assigned Factory) CreateDataSession() throws
// InvalidOperationException("Session is not set").
```

| Член | Назначение |
|---|---|
| [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory) | `Func<DataSessionBuilder, IDataSession>`; задаётся расширениями `Use…` или назначьте свой, чтобы обойти провайдеры. |
| `UseLoggerFactory(ILoggerFactory)` | Создаёт логгеры контекста, команды и перечислителя из фабрики. |
| `LogSensitiveData(bool)` | Управляет тем, записываются ли значения параметров в логи. |
| [`CreateDataSession`](xref:NextORM.Core.DataSessionBuilder.CreateDataSession) | Вызывает [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory); выбрасывает `InvalidOperationException("Session is not set")`, когда ни один провайдер не настроен. |

Расширения провайдеров ([`UseSqlite`](xref:NextORM.Sqlite.SqliteDataSessionOptionsBuilderExtensions.UseSqlite(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection))/[`UseSqlServer`](xref:NextORM.SqlServer.SqlServerDataSessionOptionsBuilderExtensions.UseSqlServer(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection))/[`UsePostgres`](xref:NextORM.Postgres.PostgresDataSessionOptionsBuilderExtensions.UsePostgres(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)), в пакетах провайдеров) принимают либо строку подключения, либо `DbConnection`:

```csharp
builder.UseSqlite("app.db");              // context creates and owns the connection
builder.UseSqlite(connection);            // context reuses the supplied connection
builder.UseSqlServer("Server=localhost;Database=app;Trusted_Connection=True;");
builder.UsePostgres("Host=localhost;Database=app");
```

Контекст, созданный из переданного подключения, оставляет это подключение открытым при освобождении контекста; контекст, создавший собственное подключение, закрывает его. В сборках `DEBUG` `UseSqlite(string)` также проверяет, что файл существует.

## Времена жизни

| Регистрация | Сервис | Время жизни | Примечания |
|---|---|---|---|
| [`AddNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder})) | `T` | scoped | один раз на область |
| [`AddNextOrmContext`](xref:NextORM.Core.ServiceCollectionExtensions.AddNextOrmContext(Microsoft.Extensions.DependencyInjection.IServiceCollection,System.Action{NextORM.Core.DataSessionBuilder})) | [`IDataSession`](xref:NextORM.Core.IDataSession) | scoped | перенаправляет на тот же экземпляр `T` |
| `AddNextOrmContext(Action<…>)` | [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) | scoped | создаётся заново для каждой области |
| `AddNextOrmContext(Action<…>)` | [`IDataSession`](xref:NextORM.Core.IDataSession) | scoped | `builder.CreateDataSession()` |
| `AddKeyedNextOrmContext(…, key)` | keyed [`IDataSession`](xref:NextORM.Core.IDataSession) / [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder) | scoped | разрешается по ключу |

Поскольку [`IDataSession`](xref:NextORM.Core.IDataSession) является scoped и реализует `IDisposable`/`IAsyncDisposable`, освобождение области освобождает контекст (а для контекстов, владеющих им, - подключение). Не получайте контексты из корневого провайдера - всегда создавайте область.

## Различия провайдеров

[`UseLoggerFactory`](xref:NextORM.Core.DataSessionBuilder.UseLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory)) и [`LogSensitiveData`](xref:NextORM.Core.DataSessionBuilder.LogSensitiveData(System.Boolean)) ведут себя одинаково во всех провайдерах; различается только расширение `Use…`, выбирающее провайдер.

| Провайдер | Расширение | Перегрузки |
|---|---|---|
| SQLite | [`UseSqlite`](xref:NextORM.Sqlite.SqliteDataSessionOptionsBuilderExtensions.UseSqlite(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string filepath`, `DbConnection` |
| libSQL | [`UseLibSql`](xref:NextORM.LibSql.LibSqlDataSessionOptionsBuilderExtensions.UseLibSql(NextORM.Core.DataSessionBuilder,System.String)) | `string connectionString`, без параметров (routed/sharded) |
| SQL Server | [`UseSqlServer`](xref:NextORM.SqlServer.SqlServerDataSessionOptionsBuilderExtensions.UseSqlServer(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| PostgreSQL | [`UsePostgres`](xref:NextORM.Postgres.PostgresDataSessionOptionsBuilderExtensions.UsePostgres(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| MySQL | [`UseMySql`](xref:NextORM.MySql.MySqlDataSessionOptionsBuilderExtensions.UseMySql(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| MariaDB | [`UseMariaDb`](xref:NextORM.MariaDb.MariaDbDataSessionOptionsBuilderExtensions.UseMariaDb(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| ClickHouse | [`UseClickHouse`](xref:NextORM.ClickHouse.ClickHouseDataSessionOptionsBuilderExtensions.UseClickHouse(NextORM.Core.DataSessionBuilder,System.Data.Common.DbConnection)) | `string connectionString`, `DbConnection` |
| In-memory | нет | зарегистрируйте [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) напрямую или назначьте [`SessionFactory`](xref:NextORM.Core.DataSessionBuilder.SessionFactory) |

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCX-002`](../features/index.md#dcx-002) | Регистрация `IDataSession` в DI |

## См. также

* [Установка](01-installation.md)
* [Быстрый старт](02-quickstart.md)
* [Сущности и метаданные](03-entities-and-metadata.md)
* [Логирование](../infrastructure/04-logging.md)
* [Индекс документации](../index.md)

---

Source: `tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:13`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:43`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:58`,
`tests/nextorm.core.tests/DependencyInjection/DependencyInjectionTests.cs:71`;
`src/nextorm.core/DI/ServiceCollectionExtensions.cs:73`;
`src/nextorm.core/DI/DataSessionBuilder.cs:20`;
`src/nextorm.sqlite/DI/SqliteDataSessionOptionsBuilderExtensions.cs:8`;
`src/nextorm.sqlserver/DI/SqlServerDataSessionOptionsBuilderExtensions.cs:8`;
`src/nextorm.postgres/DI/PostgresDataSessionOptionsBuilderExtensions.cs:8`.
