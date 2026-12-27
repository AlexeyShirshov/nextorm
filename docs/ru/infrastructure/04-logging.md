# Логирование

> Подключите `ILoggerFactory` к [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder), чтобы захватывать выполняемый SQL, значения параметров и сообщения жизненного цикла соединения.

**Предварительные требования:** [Соединения](01-connections.md) · [Внедрение зависимостей](../getting-started/04-dependency-injection.md) · [Переиспользование запросов](../engine/03-plan-cache-and-reuse.md).

## Обзор

Логирование настраивается для каждого контекста через [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder): `UseLoggerFactory(ILoggerFactory)` включает его, а `LogSensitiveData(bool)` решает, могут ли значения параметров попадать в вывод. Расширения провайдеров `Use…` и регистрация DI на основе options возвращают один и тот же builder, поэтому конфигурация логирования не зависит от провайдера.

## Подключение `ILoggerFactory`

Установите фабрику на [`DataSessionBuilder`](xref:NextORM.Core.DataSessionBuilder); контекст создаёт свои логгеры в конструкторе.

```csharp
using Microsoft.Extensions.Logging;

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder.AddConsole().SetMinimumLevel(LogLevel.Debug);
});

var builder = new DataSessionBuilder()
    .UseSqliteSession("app.db")
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(false);

using var session = builder.CreateDataSession();
```

## Три логгера

Фабрика создаёт три логгера. В таблице указаны категория и назначение каждого:

| Член | Категория | Назначение |
|---|---|---|
| [`Logger`](xref:NextORM.Core.QueryCommand.Logger) | тип контекста (например, `nextorm.sqlite.SqliteDataSession`) | сообщения о соединении и командах. Доступен на [`IContextEnvironment`](xref:NextORM.Core.IContextEnvironment). |
| `CommandLogger` | тип [`QueryCommand`](xref:NextORM.Core.QueryCommand) | привязывается к командам, построенным [`From`](xref:NextORM.Core.DataSessionExtensions.From(NextORM.Core.IDataSession,System.String)) / `From(...)`. Доступен на [`IContextEnvironment`](xref:NextORM.Core.IContextEnvironment). |
| [`ResultSetEnumeratorLogger`](xref:NextORM.Core.InMemoryDataSession.ResultSetEnumeratorLogger) | `NextORM.Core.ResultSetEnumerator` | сообщения жизненного цикла потоковой передачи (`Trace` при `MoveNext`, `Debug` при открытии соединения или освобождении читателя). Внутренний. |

## [`LogSensitiveData`](xref:NextORM.Core.DataSessionBuilder.LogSensitiveData(System.Boolean))

`LogSensitiveData(bool)` управляет тем, записываются ли значения параметров и строка подключения. По умолчанию — `false`:

* SQL логируется на уровне `Debug` как `Executing query: {sql}`;
* при `LogSensitiveData(false)` параметризованный запрос дополнительно логирует `Use LogSensitiveData to see param values`;
* при `LogSensitiveData(true)` логируется каждое имя и значение параметра, а создание соединения логирует `Creating connection with {connStr}` вместо просто `Creating connection`.

Включайте это только тогда, когда приёмник логов является доверенным: значения параметров могут содержать персональные данные.

## Логирование команд

Буферизованные терминалы ([`ToList`](xref:NextORM.Core.EntityBuilderExtensions.ToList``1(NextORM.Core.EntityBuilder{``0},System.ReadOnlySpan{System.Object})), [`First`](xref:NextORM.Core.EntityBuilderExtensions.First``1(NextORM.Core.EntityBuilder{``0})), [`ExecuteScalar`](xref:NextORM.Core.QueryCommand`1.ExecuteScalar(System.ReadOnlySpan{System.Object})), ...) логируют команду через [`Logger`](xref:NextORM.Core.QueryCommand.Logger) перед её выполнением. Потоковые терминалы используют [`ResultSetEnumeratorLogger`](xref:NextORM.Core.InMemoryDataSession.ResultSetEnumeratorLogger), который также выдаёт `Move next` на уровне `Trace`. Оба пути работают на уровне `Debug`, поэтому уровень логирования настроенной фабрики должен допускать `Debug`, чтобы что-либо появилось:

```csharp
var builder = new DataSessionBuilder()
    .UseSqlServerSession(connectionString)
    .UseLoggerFactory(loggerFactory)
    .LogSensitiveData(true); // включает значения параметров в вывод
```

## Различия провайдеров

Логирование ведёт себя одинаково во всех провайдерах; различается только тип соединения. См. [Соединения: различия провайдеров](01-connections.md#различия-провайдеров).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DOB-001`](../features/index.md#dob-001) | Журналирование выполненной SQL-команды |

## См. также

* [Телеметрия](06-telemetry.md)

* [Соединения](01-connections.md)
* [Внедрение зависимостей](../getting-started/04-dependency-injection.md)
* [Переиспользование запросов: кэш планов и `PrepareBuffered`](../engine/03-plan-cache-and-reuse.md)
* [Указатель документации](../index.md)

---

Source: `src/nextorm.core/DI/DataSessionBuilder.cs:20` ([`UseLoggerFactory`](xref:NextORM.Core.DataSessionBuilder.UseLoggerFactory(Microsoft.Extensions.Logging.ILoggerFactory))).
