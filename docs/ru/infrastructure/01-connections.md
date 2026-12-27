# Соединения

> Посмотрите, как NextORM получает, переиспользует и освобождает соединение с базой данных, и чем роль жизненного цикла соединения отличается от самого контекста.

**Предварительные требования:** [Быстрый старт](../getting-started/02-quickstart.md) · [Внедрение зависимостей](../getting-started/04-dependency-injection.md) · [Переиспользование запросов](../engine/03-plan-cache-and-reuse.md).

## Владение соединением сессии

Если вы создаёте `SqliteDataSession` со строкой подключения, сессия владеет
созданным соединением. Если вы передаёте `DbConnection`, соединение остаётся
у вызывающего кода. Аналогично, `UseSqliteSession` принимает путь к файлу
или заимствуемое соединение, а `CreateDataSession()` возвращает `IDataSession`.
Освобождайте созданную вручную сессию самостоятельно; зарегистрированную
через `AddNextOrmSession` освобождает область DI. `RepositoryContext`
сессию не освобождает. Синхронные и асинхронные способы освобождения
описаны далее для сохранённого API контекстов.

## Обзор

SQL-провайдеры ([`SqliteDataSession`](xref:NextORM.Sqlite.SqliteDataSession), [`SqlServerDataSession`](xref:NextORM.SqlServer.SqlServerDataSession) и [`PostgresDataSession`](xref:NextORM.Postgres.PostgresDataSession)) наследуются от [`DataSession`](xref:NextORM.Core.DataSession). `DataSession` реализует и [`IDataSession`](xref:NextORM.Core.IDataSession), и [`IConnectionManager`](xref:NextORM.Core.IConnectionManager).

Выбирайте способ передачи соединения по тому, кто им владеет: при передаче строки подключения
соединение создаёт контекст и он же им владеет; при передаче `DbConnection` им владеете вы. Провайдер
in-memory реализует только [`IDataSession`](xref:NextORM.Core.IDataSession), поскольку соединения у
него нет.

## Строка подключения против переданного соединения

Выберите строку подключения, если контекст должен создать соединение и владеть им. Передайте
`DbConnection`, если соединением должен владеть и управлять ваш код. Каждый SQL-провайдер
предоставляет оба конструктора, а расширения builder `Use…` оборачивают их:

```csharp
// A: контекст создаёт соединение из строки и владеет им.
using var owned = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());

// B: соединением владеет вызывающий код; контекст повторно использует именно этот экземпляр.
using var supplied = new SqliteConnection("Data Source=app.db");
using var reused = new SqliteDataSession(supplied, new DataSessionBuilder());

// Те же варианты через builder:
var builderA = new DataSessionBuilder().UseSqliteSession("app.db");
var builderB = new DataSessionBuilder().UseSqliteSession(supplied);
```

[`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString) возвращает строку, с которой был создан контекст, либо собственную [`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString) переданного соединения, когда контекст был создан из соединения:

```csharp
using var session = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());
session.ConnectionString; // "Data Source=:memory:"

using var supplied = new SqliteConnection("Data Source=:memory:");
using var ctx2 = new SqliteDataSession(supplied, new DataSessionBuilder());
ctx2.ConnectionString; // supplied.ConnectionString
```

## Переиспользование соединения

[`GetConnection`](xref:NextORM.Core.DataSession.GetConnection) создаёт соединение при первом обращении и возвращает **тот же** экземпляр при каждом последующем вызове. [`EnsureConnectionOpen`](xref:NextORM.Core.DataSession.EnsureConnectionOpen) открывает его, если оно закрыто; `EnsureConnectionOpenAsync(CancellationToken)` — отменяемая асинхронная форма. Например, повторные вызовы возвращают один экземпляр:

```csharp
using var session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());

session.EnsureConnectionOpen();

bool same = ReferenceEquals(session.GetConnection(), session.GetConnection()); // true
```

Поскольку соединение переиспользуется, переданное соединение — это способ сохранить базу данных, привязанную к соединению, живой. База данных SQLite `:memory:` привязана к своему соединению, поэтому таблица, созданная через переданное соединение, видна контексту только потому, что контекст работает именно на этом соединении:

```csharp
using var supplied = new SqliteConnection("Data Source=:memory:");
supplied.Open();

using (var setup = supplied.CreateCommand())
{
    setup.CommandText = "create table simple_entity (id integer primary key);" +
                        "insert into simple_entity (id) values (42);";
    setup.ExecuteNonQuery();
}

using var session = new SqliteDataSession(supplied, new DataSessionBuilder());
var rows = session.From<ISimpleEntity>().Select(x => x.Id).ToList(); // [42]
```

## Правила освобождения

* **Созданное контекстом** соединение (созданное из строки подключения) освобождается `Dispose()` / `DisposeAsync()`. Кэшированные подготовленные команды, которые были привязаны к нему, сбрасываются, чтобы перепривязаться при следующем использовании.
* **Переданное** соединение никогда не освобождается контекстом — оно остаётся в том состоянии, в котором было. Им владеет вызывающая сторона.

Примеры показывают, как освобождается соединение при каждом варианте владения:

```csharp
var owned = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());
var ownedConn = owned.GetConnection();
owned.EnsureConnectionOpen();
owned.Dispose();
// ownedConn.State == ConnectionState.Closed

using var supplied = new SqliteConnection("Data Source=:memory:");
supplied.Open();
using (var session = new SqliteDataSession(supplied, new DataSessionBuilder()))
{
    session.EnsureConnectionOpen();
}
// supplied.State == ConnectionState.Open
```

Поскольку [`IDataSession`](xref:NextORM.Core.IDataSession) регистрируется в DI как scoped и реализует `IDisposable`/`IAsyncDisposable`, освобождение scope автоматически освобождает созданное контекстом соединение. См. [Dependency injection](../getting-started/04-dependency-injection.md).

## [`IConnectionManager`](xref:NextORM.Core.IConnectionManager)

Жизненный цикл соединения — это отдельная роль, намеренно не входящая в [`IDataSession`](xref:NextORM.Core.IDataSession), чтобы провайдер без соединения (контекст in-memory) не был вынужден реализовывать пустую заглушку:

```csharp
public interface IConnectionManager
{
    DbConnection GetConnection();
    void EnsureConnectionOpen();
    Task EnsureConnectionOpenAsync(CancellationToken cancellationToken = default);
}
```

[`DataSession`](xref:NextORM.Core.DataSession) реализует его, поэтому приведение контекста даёт то же соединение, что и публичный [`GetConnection`](xref:NextORM.Core.DataSession.GetConnection):

```csharp
using var session = new SqliteDataSession("Data Source=app.db", new DataSessionBuilder());
bool same = ReferenceEquals(((IConnectionManager)session).GetConnection(), session.GetConnection()); // true
```

## Транзакции

Транзакция — тоже отдельная роль, поэтому контекст без соединения (in-memory) её не реализует.
[`DataSession`](xref:NextORM.Core.DataSession) реализует
[`ITransactionManager`](xref:NextORM.Core.ITransactionManager): начните транзакцию через
`BeginTransaction*` или встройтесь в существующую транзакцию ADO.NET через `UseTransaction`.
Savepoints (`CreateSavepoint*`/`RollbackToSavepoint*`/`ReleaseSavepoint*`) выполняются в активной
транзакции или во встроенной через `UseTransaction` и никогда не меняют её владение.
Её поддерживают SQLite, PostgreSQL, SQL Server и MySQL/MariaDB; ClickHouse её отклоняет, а провайдер
in-memory её не реализует. Полный гайд — [Транзакции](../guide/23-transactions.md).

## Таймаут команды

Каждая команда, которую выполняет nextorm, экспонирует ADO.NET-свойство `DbCommand.CommandTimeout` (в секундах). По умолчанию действует значение провайдера: nextorm не трогает свойство, пока вы не зададите таймаут.

Задайте общий для контекста дефолт через [`UseCommandTimeout`](xref:NextORM.Core.DataSessionBuilder.UseCommandTimeout(System.Int32)); он применяется ко всем командам `SELECT`, DML и `ExecuteScalar` создаваемых builder'ом контекстов:

```csharp
using var session = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .UseCommandTimeout(15)
    .CreateDataSession();
```

Переопределите его для отдельного запроса через `WithCommandTimeout(seconds)` на builder'е или на построенной команде ([`EntityBuilder<TEntity>`](xref:NextORM.Core.EntityBuilder`1), [`EntityBuilder`](xref:NextORM.Core.EntityBuilder) и [`QueryCommand<TResult>`](xref:NextORM.Core.QueryCommand`1)):

```csharp
var ids = session.From<ISimpleEntity>()
    .WithCommandTimeout(5)          // только этот запрос
    .Select(x => x.Id)
    .ToList();

var slowIds = session.From<ISimpleEntity>()
    .Select(x => x.Id)
    .WithCommandTimeout(120)        // и на QueryCommand<T>
    .ToList();
```

Примечания:

* Без вызова (`null`) и при значении ноль или меньше действует дефолт провайдера; свойство не меняется, поэтому при неиспользовании настройки нет никаких затрат. `WithCommandTimeout(0)` снимает per-query-переопределение и наследует контекстный дефолт.
* Итоговое значение входит в ключ план-кэша: два в остальном одинаковых запроса с разными таймаутами не делят кэшированную команду, и таймаут никогда не «протекает» из одного запроса в другой. Контексты с разными [`UseCommandTimeout`](xref:NextORM.Core.DataSessionBuilder.UseCommandTimeout(System.Int32)) тоже не делят кэшированный план.
* Per-query-переопределение доступно для запросов на чтение; DML-команды и батчи всегда используют контекстный дефолт.
* У in-memory-контекста нет команды, он игнорирует настройку.
* Особенность провайдера: `ClickHouse.Driver` 1.4.0 экспонирует унаследованное свойство, но HTTP-запрос ограничивается `Timeout` соединения (по умолчанию две минуты), а не `CommandTimeout`; там значение не действует. См. [Ограничения](../advanced/limitations.md).

## Различия провайдеров

В таблице указаны тип соединения и особенности каждого провайдера:

| Провайдер | Тип соединения | Примечания |
|---|---|---|
| SQLite | `SqliteConnection` | `OnConnectionCreated` регистрирует пользовательские агрегатные функции (`stdev`, `stdevp`, `var`, `varp`) и для созданных, и для переданных соединений. |
| SQL Server | `SqlConnection` | Обратного вызова для соединения нет; значение параметра null отправляется как `DBNull`. |
| PostgreSQL | `NpgsqlConnection` | Обратного вызова для соединения нет; значение параметра null отправляется как `DBNull`. |
| MySQL | `MySqlConnection` | Обратного вызова для соединения нет; значение параметра null отправляется как `DBNull`. |
| MariaDB | `MySqlConnection` | Использует драйвер и диалект MySQL; значение параметра null отправляется как `DBNull`. |
| ClickHouse | `ClickHouseConnection` | Параметры отправляются как HTTP query-параметры; для null нельзя вывести тип ClickHouse, поэтому задайте тип параметра на уровне драйвера. |
| In-memory | нет | [`InMemoryDataSession`](xref:NextORM.Core.InMemoryDataSession) реализует только [`IDataSession`](xref:NextORM.Core.IDataSession) и не предоставляет [`GetConnection`](xref:NextORM.Core.DataSession.GetConnection)/[`IConnectionManager`](xref:NextORM.Core.IConnectionManager). |

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCX-001`](../features/index.md#dcx-001) | Контекст `IDataSession` и освобождение ресурсов |

## См. также

* [Логирование](04-logging.md)
* [Переиспользование запросов: кэш планов и `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
* [Внедрение зависимостей](../getting-started/04-dependency-injection.md)
* [Быстрый старт](../getting-started/02-quickstart.md)
* [Указатель документации](../index.md)

---

Source: `tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:24` (created connection),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:32` (stable across calls),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:40` (supplied instance),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:49` (supplied stays open),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:63` (owned is disposed),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:76` / `:84` ([`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString)),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:93` ([`IConnectionManager`](xref:NextORM.Core.IConnectionManager)),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:101` (SQLite functions on a supplied connection),
`tests/nextorm.sqlite.tests/Raw/ConnectionManagementTests.cs:116` (queries use the supplied connection);
`src/nextorm.core/DataSession/Roles/IConnectionManager.cs:10`,
`src/nextorm.core/DataSession/Roles/IContextEnvironment.cs:8`,
`src/nextorm.core/DataSession/DataSession.cs:106` ([`GetConnection`](xref:NextORM.Core.DataSession.GetConnection)),
`src/nextorm.core/DataSession/DataSession.cs:176` ([`ConnectionString`](xref:NextORM.Core.DataSession.ConnectionString)).
