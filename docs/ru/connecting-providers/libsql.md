# Подключение к libSQL

Установите `nextorm.libsql` и импортируйте `NextORM.LibSql`. `UseLibSql` настраивает `LibSqlDataContext` на базе ADO.NET-драйвера Turso. Вызов `UseSqlite` и аккаунт Turso Cloud не нужны.

## Прямой SQL к sqld

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataContext();
```

В этом режиме SQL выполняется на удалённом сервере. Локальная база не создаётся, а `Sync` и `Push` выдают `InvalidOperationException` до подключения.

## Локальная реплика

В `Data Source` укажите **совместимый сервер синхронизации**: это не обязательно тот же сервер, который принимает прямой SQL. Добавьте `Replica Path`, чтобы выбрать режим реплики. При первом открытии драйвер может загрузить начальное состояние в новый файл. Автоматическая синхронизация не запускается.

```csharp
await using var replica = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8081;Replica Path=./replica.db;Sync Interval=0")
    .CreateDataContext();

await replica.EnsureConnectionOpenAsync(cancellationToken);
await replica.Sync(cancellationToken); // Только загрузка изменений.
// Внесите и зафиксируйте локальные изменения перед отправкой.
await replica.Push(cancellationToken); // Только отправка зафиксированных изменений.
```

Откройте реплику до вызова `Push`, чтобы отправка не запускала начальную загрузку. Опустите `Sync Interval` или задайте `0`. Если сервер требует токен, задайте `Auth Token`. Используйте только один контекст на файл реплики одновременно. Конфликты разрешает драйвер; при отправке побеждает последняя запись. Если сервер несовместим или недоступен, открытие завершается исходной ошибкой драйвера без смены режима.

В режиме реплики используйте параметры `$name` в `FromSql`. Для параметров сырых команд указывайте префикс явно, если он отличается от `$`.

Провайдер libSQL не устанавливает клиентские функции SQLite для регулярных выражений, дисперсии или ранжирования FTS и не предоставляет эмуляцию табличных параметров SQLite. Для реплики используйте отдельный сервер синхронизации, например `tursodb --sync-server`: обычный `sqld` предназначен для прямого SQL.
