# Переход на Session API

Если приложение уже использует NextORM, это руководство поможет перевести
регистрацию провайдера и доступ через репозитории на Session API. Схема базы
данных при этом не меняется.

## Перед началом

Используйте согласованные пакеты ядра и провайдера с поддержкой Session API.
Проверьте регистрацию провайдера и выясните, кто владеет соединением или
клиентом. При переходе сохраните настройки соединения, область DI и владельца.

## Соответствие имён

| API совместимости | Session API |
|---|---|
| `IDataContext`, `DataContext` | `IDataSession`, `DataSession` |
| `SqliteDataContext`, `PostgresDataContext`, `SqlServerDataContext` | `SqliteDataSession`, `PostgresDataSession`, `SqlServerDataSession` |
| `MySqlDataContext`, `MariaDbDataContext`, `ClickHouseDataContext` | `MySqlDataSession`, `MariaDbDataSession`, `ClickHouseDataSession` |
| `InMemoryDataContext` | `InMemoryDataSession` |
| `RepositoryContext.DataContext`, `IRepository<T>.DataContext` | `RepositoryContext.Session`, `IRepository<T>.Session` |
| `AddNextOrmContext`, `AddKeyedNextOrmContext` | `AddNextOrmSession`, `AddKeyedNextOrmSession` |
| `CreateDataContext` | `CreateDataSession` |

Имена `RepositoryContext` и `DataContextBuilder` не меняются. Таблица показывает
соответствие точек входа, а не взаимозаменяемость сигнатур: запрос к сущности
начинается с `IDataSession.From<T>()`, а расширения, например выполнение
подготовленной команды с явно переданным провайдером, по-прежнему принимают
`IDataContext`.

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

   Вне DI используйте `UseSqliteSession(databasePath)` в паре с `CreateDataSession()`.
   Не сочетайте старые `Use…` с `CreateDataSession`: методы создания читают
   разные фабрики. Для MongoDB и Valkey см.
   [совместимую регистрацию](../connecting-providers/overview.md#совместимая-регистрация-провайдера).
2. Принимайте `IDataSession` в конструкторе контекста приложения и передавайте
   его в `base(session)`. Начинайте запрос с `app.Session.From<Customer>()` или
   именованного репозитория, например `app.Customers.Query()`. Для операций,
   требующих прежний контракт, сохраните обращение через `DataContext`.
3. Проверьте переход в активной области DI. Разрешите `IDataSession`, убедитесь,
   что это тот же объект, что `app.Session` и `app.Customers.Session`, и выполните
   типичный запрос чтения. Контекст и репозитории заимствуют сессию; её
   освобождает область DI. Если вы создали сессию сами, освободите её сами.

Подробнее см. [владение соединениями](../infrastructure/01-connections.md) и
[внедрение зависимостей](04-dependency-injection.md). Слой не добавляет
отслеживание изменений или неявную единицу работы.

## Совместимость и откат

Слой дополняет прежний API. Исходный код может сохранить старые регистрации,
конструкторы и свойства; скомпилированный код может по-прежнему обращаться к
этим членам. Слой не меняет протоколы обмена, хранимые данные или схему и сам
по себе не требует повышения версии как для несовместимого изменения.
`PublicAPI.Unshipped.txt` фиксирует добавления API, но не объявляет выпуск и
не назначает номер версии. Этот слой не устанавливает срок удаления старого API.

Для отката восстановите прежнюю регистрацию вместе с прежними параметрами
провайдера. Не регистрируйте оба пути в расчёте получить один экземпляр:
`IDataContext` и `IDataSession` — разные типы службы, и независимые регистрации
могут создать два провайдера.
