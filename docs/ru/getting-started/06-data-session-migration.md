# Переход на Session API

Если приложение использует API `DataContext`, это руководство поможет перейти
на NextORM 1.3.1. В этом выпуске удалены прежние имена типов и изменены
публичные сигнатуры. Обновите исходный код и пересоберите зависимые сборки.
Схема базы данных при этом не меняется.

## Перед началом

Используйте согласованные пакеты ядра и провайдера с поддержкой Session API.
Проверьте регистрацию провайдера и выясните, кто владеет соединением или
клиентом. При переходе сохраните настройки соединения, область DI и владельца.

## Соответствие имён

| Прежний API | Session API |
|---|---|
| `IDataContext`, `DataContext` | `IDataSession`, `DataSession` |
| `DataContextBuilder` | `DataSessionBuilder` |
| `SqliteDataContext`, `PostgresDataContext`, `SqlServerDataContext` | `SqliteDataSession`, `PostgresDataSession`, `SqlServerDataSession` |
| `MySqlDataContext`, `MariaDbDataContext`, `ClickHouseDataContext` | `MySqlDataSession`, `MariaDbDataSession`, `ClickHouseDataSession` |
| `InMemoryDataContext` | `InMemoryDataSession` |
| `RepositoryContext.DataContext`, `IRepository<T>.DataContext` | `RepositoryContext.Session`, `IRepository<T>.Session` |
| `AddNextOrmContext`, `AddKeyedNextOrmContext` | `AddNextOrmSession`, `AddKeyedNextOrmSession` |
| `CreateDataContext` | `CreateDataSession` |

Имя `RepositoryContext` не меняется. Используйте `IDataSession` в сигнатурах
методов, принимающих провайдер, в том числе при передаче сессии подготовленной
команде.

## Переведите регистрацию и вызовы

1. Для SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse и in-memory
   меняйте регистрацию и настройку построителя вместе. Например, для
   существующего файла SQLite замените:

   ```csharp
   services.AddNextOrmContext(b => b.UseSqlite(databasePath));
   ```

   На:

   ```csharp
   services.AddNextOrmSession(b => b.UseSqliteSession(databasePath));
   ```

   Вне DI используйте `new DataSessionBuilder().UseSqliteSession(databasePath).CreateDataSession()`.
   Другие провайдеры перечислены в разделе [Подключение провайдеров](../connecting-providers/overview.md).
2. Принимайте `IDataSession` в конструкторе контекста приложения и передавайте
   его в `base(session)`. Начинайте запрос с `app.Session.From<Customer>()` или
   именованного репозитория, например `app.Customers.Query()`.
3. Проверьте переход в активной области DI. Разрешите `IDataSession`, убедитесь,
   что это тот же объект, что `app.Session` и `app.Customers.Session`, и выполните
   типичный запрос чтения. Контекст и репозитории заимствуют сессию; её
   освобождает область DI. Если вы создали сессию сами, освободите её сами.

Подробнее см. [владение соединениями](../infrastructure/01-connections.md) и
[внедрение зависимостей](04-dependency-injection.md). Слой не добавляет
отслеживание изменений или неявную единицу работы.

## Совместимость и откат

NextORM 1.3.1 несовместим с прежним API на уровне исходного кода и сборок.
После обновления исходников пересоберите все сборки, которые используют
прежний API. Для отката восстановите предыдущие версии пакетов вместе
с соответствующим им кодом приложения.
