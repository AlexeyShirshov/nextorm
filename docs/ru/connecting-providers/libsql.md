# Подключение к libSQL

Используйте `nextorm.libsql`, чтобы выполнять SQL на удалённом сервере или работать с локальной репликой и синхронизировать её вручную. В этом руководстве показано, как выбрать режим, проверить подключение и отправить зафиксированные изменения.

**Перед началом:** [Быстрый старт](../getting-started/02-quickstart.md) · Доступный SQL-сервер для прямого режима или совместимый сервер синхронизации для реплики.

## Выбор режима подключения

Строка подключения определяет, где выполняются запросы:

| Режим | Строка подключения | Где выполняется SQL | Синхронизация |
|---|---|---|---|
| Прямой | `Data Source` без `Replica Path` | На удалённом сервере `sqld` | Локальной базы нет; `Sync` и `Push` бросают `InvalidOperationException` до подключения |
| Реплика | `Data Source` и `Replica Path` | В локальном файле реплики | Явная загрузка через `Sync` и отправка через `Push` |

Сервер синхронизации и сервер прямого SQL могут иметь разные адреса. Обычный `sqld` выполняет прямые SQL-запросы. Для реплики укажите в `Data Source` совместимый сервер синхронизации, например запущенный через `tursodb --sync-server`.

## Регистрация провайдера

Установите `nextorm.libsql` и импортируйте `NextORM.LibSql`. `UseLibSql` настраивает `LibSqlDataContext` на базе ADO.NET-драйвера Turso. Вызов `UseSqlite` и аккаунт Turso Cloud не нужны. Для автономного файла SQLite без удалённого сервера используйте [провайдер SQLite](sqlite.md).

При [внедрении зависимостей](../getting-started/04-dependency-injection.md) зарегистрируйте `services.AddNextOrmContext(builder => builder.UseLibSql(connectionString))` и получите `IDataContext` из области видимости. Для вызовов `Sync` и `Push` приведите контекст к `LibSqlDataContext`.

## Прямой SQL к sqld

Чтобы проверить подключение без создания таблицы, выполните `FromSql` с параметром:

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = new DataContextBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataContext();

var value = db.FromSql("select @value as value", new { value = "connected" })
    .Select(row => row.GetString("value"))
    .Single();
```

Замените адрес из примера адресом своего SQL-сервера. Убедитесь, что `value` равно `"connected"`.

## Локальная реплика

Для примера возьмите пустую тестовую базу на сервере синхронизации и новый локальный файл. Откройте реплику до `Push`, чтобы начальная загрузка, если она нужна, произошла при открытии. Загрузите изменения с сервера, зафиксируйте локальную запись и отправьте её:

```csharp
using NextORM.Core;
using NextORM.LibSql;

const string settings = "Data Source=http://127.0.0.1:8081;"
    + "Replica Path=./replica.db;Sync Interval=0";
await using var replica = (LibSqlDataContext)new DataContextBuilder()
    .UseLibSql(settings)
    .CreateDataContext();

await replica.EnsureConnectionOpenAsync(default);
await replica.Sync();

await using (await replica.ExecuteRawAsync(
    "create table sync_markers (id text primary key)"))
{
}

using (var transaction = ((ITransactionManager)replica).BeginTransaction())
{
    await using (await replica.ExecuteRawAsync(
        "insert into sync_markers values ($id)", [new("$id", "from-local")],
        default))
    {
    }
    transaction.Commit();
}

await replica.Push();
```

Замените адрес из примера адресом своего сервера синхронизации. Чтобы проверить отправку, откройте вторую реплику с другим путём к файлу, вызовите `Sync` и найдите строку `from-local` в таблице `sync_markers`.

`Sync` загружает изменения без отправки локальных записей. `Push` отправляет зафиксированные изменения из открытой реплики без загрузки. Конфликты разрешает драйвер: при отправке побеждает последняя запись. Используйте только один контекст на файл реплики одновременно.

## Параметры подключения

Задайте нужные ключи в строке подключения для `UseLibSql`:

| Ключ | Где использовать |
|---|---|
| `Data Source` | Обязателен в обоих режимах. Укажите абсолютный URL удалённого сервера. |
| `Auth Token` | В любом режиме, если сервер требует токен. |
| `Replica Path` | Выбирает режим реплики и задаёт путь к локальному файлу. `:memory:` недопустим. |
| `Sync Interval` | Только для реплики. Опустите ключ или задайте `0`: NextORM не запускает синхронизацию по расписанию. |
| `Read Your Writes`, `TLS` | Принимаются только в прямом режиме. |

## Поддержка SQL и отличия от SQLite

Провайдер использует SQL семейства SQLite: `LIMIT`/`OFFSET` для постраничной выборки, нативные `NULLS FIRST`/`NULLS LAST` и `ON CONFLICT` для вставки или обновления по ключу. Поддерживаются `RETURNING` при вставке и транзакции через `ITransactionManager`. В сгенерированном SQL параметры имеют вид `$name`. В режиме реплики используйте `$name` в `FromSql`; для параметров сырых команд указывайте префикс явно, если он отличается от `$`.

Провайдер libSQL не устанавливает клиентские функции SQLite для регулярных выражений, дисперсии или полнотекстового ранжирования. Эмуляция табличных параметров SQLite и специальная генерация SQL для табличных функций SQLite недоступны.

Билдеры запросов проверяют возможности диалекта libSQL. Например, `CreateUpdateJoinBuilder` не генерирует `UPDATE ... FROM` для libSQL. Если сервер принимает команду, которую билдеры не генерируют, её можно отправить через `ExecuteRaw`. Результат зависит от сервера и драйвера. Выполнение сырого SQL не регистрирует клиентские функции из `nextorm.sqlite`.

## Ошибки подключения

По сообщению об ошибке проверьте выбранный режим и адрес сервера:

| Признак | Что проверить |
|---|---|
| `Sync` или `Push` сообщает, что нужна локальная реплика | Задайте `Replica Path` и укажите сервер синхронизации в `Data Source`. |
| `Push` сообщает, что реплика должна быть открыта | Вызовите `EnsureConnectionOpenAsync` перед `Push`. |
| При открытии реплики возникает ошибка драйвера | Проверьте совместимость сервера, доступность и аутентификацию. NextORM возвращает исходную ошибку без перехода в прямой режим. |
| Контекст не создаётся из-за параметров подключения | Проверьте URL удалённого сервера, путь к файлу реплики, если он задан, и допустимые ключи для выбранного режима. |

## Поддерживаемые фичи

Эта таблица перечисляет фичи, отмеченные для этого провайдера в [матрице фичей](../features/feature-matrix.md). По коду можно открыть описание и гайд.

| Категория | Коды фичей |
| --- | --- |
| Построение и композиция запросов | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-006`](../features/index.md#qcc-006), [`QCC-007`](../features/index.md#qcc-007), [`QCC-008`](../features/index.md#qcc-008), [`QCC-009`](../features/index.md#qcc-009), [`QCC-010`](../features/index.md#qcc-010), [`QCC-011`](../features/index.md#qcc-011), [`QCC-012`](../features/index.md#qcc-012), [`QCC-013`](../features/index.md#qcc-013), [`QCC-014`](../features/index.md#qcc-014), [`QCC-016`](../features/index.md#qcc-016), [`QCC-019`](../features/index.md#qcc-019), [`QCC-020`](../features/index.md#qcc-020), [`QCC-021`](../features/index.md#qcc-021), [`QCC-022`](../features/index.md#qcc-022), [`QCC-023`](../features/index.md#qcc-023), [`QCC-024`](../features/index.md#qcc-024) |
| Выполнение запросов | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003), [`QEX-004`](../features/index.md#qex-004), [`QEX-005`](../features/index.md#qex-005) |
| Функции запросов | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ и репозитории | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002), [`QLN-003`](../features/index.md#qln-003) |
| SQL в запросах | [`QSL-001`](../features/index.md#qsl-001), [`QSL-002`](../features/index.md#qsl-002), [`QSL-003`](../features/index.md#qsl-003) |
| Контексты данных | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Сопоставление данных | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002), [`DMP-003`](../features/index.md#dmp-003) |
| Наблюдение и политики доступа | [`DOB-001`](../features/index.md#dob-001), [`DOB-002`](../features/index.md#dob-002), [`DOB-003`](../features/index.md#dob-003), [`DOB-004`](../features/index.md#dob-004), [`DOB-005`](../features/index.md#dob-005) |
| Изменение данных | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003), [`DWR-004`](../features/index.md#dwr-004), [`DWR-008`](../features/index.md#dwr-008), [`DWR-009`](../features/index.md#dwr-009), [`DWR-010`](../features/index.md#dwr-010), [`DWR-012`](../features/index.md#dwr-012) |
| Команды и пакеты | [`DCM-001`](../features/index.md#dcm-001) |
| Транзакции и точки сохранения | [`DSS-001`](../features/index.md#dss-001) |
| Расширение движка | [`SPE-001`](../features/index.md#spe-001), [`SPE-002`](../features/index.md#spe-002), [`SPE-003`](../features/index.md#spe-003) |
| Операторы пакета расширений | [`PEX-001`](../features/index.md#pex-001), [`PEX-002`](../features/index.md#pex-002), [`PEX-003`](../features/index.md#pex-003) |
| Интеграции и инструменты | [`PIN-005`](../features/index.md#pin-005) |

## См. также

- [Матрица поддержки провайдеров](overview.md#матрица-поддержки)
- [Сырой SQL](../guide/14-raw-sql.md)
- [Транзакции](../guide/23-transactions.md)
