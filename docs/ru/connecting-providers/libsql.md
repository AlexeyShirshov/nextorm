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

Установите `nextorm.libsql` и импортируйте `NextORM.LibSql`. `UseLibSql` настраивает `LibSqlDataSession` на базе ADO.NET-драйвера Turso. Вызов `UseSqlite` и аккаунт Turso Cloud не нужны. Для автономного файла SQLite без удалённого сервера используйте [провайдер SQLite](sqlite.md).

При [внедрении зависимостей](../getting-started/04-dependency-injection.md) зарегистрируйте `services.AddNextOrmContext(builder => builder.UseLibSql(connectionString))` и получите `IDataSession` из области видимости. Для вызовов `Sync` и `Push` приведите контекст к `LibSqlDataSession`.

## Прямой SQL к sqld

Чтобы проверить подключение без создания таблицы, выполните `FromSql` с параметром:

```csharp
using NextORM.Core;
using NextORM.LibSql;

await using var db = new DataSessionBuilder()
    .UseLibSql("Data Source=http://127.0.0.1:8080")
    .CreateDataSession();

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
await using var replica = (LibSqlDataSession)new DataSessionBuilder()
    .UseLibSql(settings)
    .CreateDataSession();

await replica.EnsureConnectionOpenAsync(default);
await replica.Sync();

await using (await replica.ExecuteRawAsync(
    "create table sync_markers (id text primary key)"))
{
}

using (var transaction = ((ITransactionManager)replica).BeginTransaction())
{
    await replica.CreateInsertBuilder<SyncMarker>()
        .Value(x => x.Id, "from-local")
        .InsertAsync();
    transaction.Commit();
}

await replica.Push();

[SqlTable("sync_markers")]
public sealed class SyncMarker
{
    public string Id { get; set; } = string.Empty;
}
```

Замените адрес из примера адресом своего сервера синхронизации. Чтобы проверить отправку, откройте вторую реплику с другим путём к файлу, вызовите `Sync` и найдите строку `from-local` в таблице `sync_markers`.

`Sync` загружает изменения без отправки локальных записей. `Push` отправляет зафиксированные изменения из открытой реплики без загрузки. Конфликты разрешает драйвер: при отправке побеждает последняя запись. Используйте только один контекст на файл реплики одновременно.

## Маршрутизация и шардирование прямых подключений

Для [маршрутизации по топологиям](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) и [шардирования](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) зарегистрируйте провайдер без строки подключения и поручите топологии передавать по одной прямой строке подключения на хост или шард:

```csharp
using NextORM.Core;
using NextORM.LibSql;

var topology = new ShardTopology(8, BucketPlacementMode.TableSuffix);
topology.AddShard("server-a", "Data Source=http://127.0.0.1:8080");
topology.AddShard("server-b", "Data Source=http://127.0.0.1:8081");

await using var db = new DataSessionBuilder()
    .UseLibSql()
    .UseSharding(topology)
    .UseDataRouting(routing => routing.UseDefaultTopology("main", "Data Source=http://127.0.0.1:8080"))
    .CreateDataSession();
```

Перегрузка `UseLibSql()` без параметров создаёт контекст из одного только билдера. Зарегистрируйте топологию через `UseDataRouting` (или шарды — через `UseSharding`) и выберите топологию по умолчанию через `UseDefaultTopology` до создания контекста; команды, которые обслуживает топология по умолчанию, используют строку подключения её хоста. Перегрузка `UseLibSql(connectionString)` сохраняет прежнее поведение без маршрутизации для прямых контекстов и контекстов с репликой.

Режим реплики в маршрутизируемом или шардированном контексте недоступен. В контексте, созданном через `UseLibSql()` без параметров, строка подключения хоста или шарда с `Replica Path`, а также вызовы `Sync` и `Push` в маршрутизируемом контексте отклоняются с ошибкой, которая прямо называет маршрутизацию реплик libSQL неподдерживаемой, причём до выполнения любого SQL. Передача строки подключения в `UseLibSql(connectionString)` вместе с маршрутизацией или шардированием по-прежнему даёт обычную ошибку создания контекста только из билдера. Для маршрутизируемых и шардированных контекстов используйте прямые строки подключения хостов, а для `Sync` и `Push` — контекст с репликой без маршрутизации.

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

В [реестре фич по провайдерам](../features/provider-registry.md) суффикс `LIBSQL`
обозначает этот провайдер. В таблицах перечислены его фичи из [матрицы](../features/feature-matrix.md).
Требования к версиям и режимам см. в [условиях поддержки](../features/feature-matrix.md#условия-поддержки).

### Построение и композиция запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qcc-001-libsql"></a>[`QCC-001-LIBSQL`](#qcc-001-libsql) | [Фильтр `Where` по сравнению свойства со значением](../features/index.md#qcc-001) | [Найдите заказы по статусу](../guide/03-filtering-where.md#найдите-заказы-по-статусу) |
| <a id="qcc-002-libsql"></a>[`QCC-002-LIBSQL`](#qcc-002-libsql) | [Фильтр с `??` над nullable-свойством](../features/index.md#qcc-002) | [COALESCE (??) и CAST](../scalar-functions/04-conditionals-and-conversion.md) |
| <a id="qcc-003-libsql"></a>[`QCC-003-LIBSQL`](#qcc-003-libsql) | [Проекция `Select` сопоставленных свойств](../features/index.md#qcc-003) | [Выберите нужные поля](../guide/02-projections.md#выберите-нужные-поля) |
| <a id="qcc-004-libsql"></a>[`QCC-004-LIBSQL`](#qcc-004-libsql) | [Сортировка `OrderBy` по сопоставленному полю](../features/index.md#qcc-004) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-libsql"></a>[`QCC-005-LIBSQL`](#qcc-005-libsql) | [Пагинация `Offset` + `Limit`](../features/index.md#qcc-005) | [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md) |
| <a id="qcc-006-libsql"></a>[`QCC-006-LIBSQL`](#qcc-006-libsql) | [Соединение `INNER JOIN`](../features/index.md#qcc-006) | [Внутреннее соединение](../guide/04-joins.md#внутреннее-соединение) |
| <a id="qcc-007-libsql"></a>[`QCC-007-LIBSQL`](#qcc-007-libsql) | [Соединение `LEFT JOIN`](../features/index.md#qcc-007) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-008-libsql"></a>[`QCC-008-LIBSQL`](#qcc-008-libsql) | [Соединение `RIGHT JOIN`](../features/index.md#qcc-008) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-009-libsql"></a>[`QCC-009-LIBSQL`](#qcc-009-libsql) | [Соединение `FULL JOIN`](../features/index.md#qcc-009) | [Внешние соединения](../guide/04-joins.md#внешние-соединения) |
| <a id="qcc-010-libsql"></a>[`QCC-010-LIBSQL`](#qcc-010-libsql) | [Соединение `CROSS JOIN`](../features/index.md#qcc-010) | [Перекрёстное соединение](../guide/04-joins.md#перекрёстное-соединение) |
| <a id="qcc-011-libsql"></a>[`QCC-011-LIBSQL`](#qcc-011-libsql) | [Группировка по полю и подсчёт строк в группе](../features/index.md#qcc-011) | [GroupBy](../guide/05-grouping-and-aggregates.md#groupby) |
| <a id="qcc-012-libsql"></a>[`QCC-012-LIBSQL`](#qcc-012-libsql) | [Нерекурсивный CTE (`With`)](../features/index.md#qcc-012) | [Нерекурсивный CTE](../guide/10-cte.md#нерекурсивный-cte) |
| <a id="qcc-013-libsql"></a>[`QCC-013-LIBSQL`](#qcc-013-libsql) | [Типизированный рекурсивный CTE (`AsRecursiveCte`)](../features/index.md#qcc-013) | [Типизированный рекурсивный CTE](../guide/10-cte.md#типизированный-рекурсивный-cte) |
| <a id="qcc-014-libsql"></a>[`QCC-014-LIBSQL`](#qcc-014-libsql) | [`Union` двух совместимых выборок](../features/index.md#qcc-014) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-016-libsql"></a>[`QCC-016-LIBSQL`](#qcc-016-libsql) | [`ROW_NUMBER()` с условием окна в `OVER`](../features/index.md#qcc-016) | [Номер строки по секции](../guide/11-window-functions.md#номер-строки-по-секции) |
| <a id="qcc-019-libsql"></a>[`QCC-019-LIBSQL`](#qcc-019-libsql) | [`UnionAll`](../features/index.md#qcc-019) | [Union и UnionAll](../guide/08-set-operations.md#union-и-unionall) |
| <a id="qcc-020-libsql"></a>[`QCC-020-LIBSQL`](#qcc-020-libsql) | [`Intersect`](../features/index.md#qcc-020) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-021-libsql"></a>[`QCC-021-LIBSQL`](#qcc-021-libsql) | [`Except`](../features/index.md#qcc-021) | [Intersect и Except](../guide/08-set-operations.md#intersect-и-except) |
| <a id="qcc-022-libsql"></a>[`QCC-022-LIBSQL`](#qcc-022-libsql) | [`UnionBy`](../features/index.md#qcc-022) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-023-libsql"></a>[`QCC-023-LIBSQL`](#qcc-023-libsql) | [`IntersectBy`](../features/index.md#qcc-023) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |
| <a id="qcc-024-libsql"></a>[`QCC-024-LIBSQL`](#qcc-024-libsql) | [`ExceptBy`](../features/index.md#qcc-024) | [Ключевые операции над множествами (UnionBy / IntersectBy / ExceptBy)](../guide/08-set-operations.md#ключевые-операции-над-множествами-unionby--intersectby--exceptby) |

### Выполнение запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qex-001-libsql"></a>[`QEX-001-LIBSQL`](#qex-001-libsql) | [Подготовленная типизированная команда запроса](../features/index.md#qex-001) | [Явная подготовка](../engine/03-plan-cache-and-reuse.md#явная-подготовка) |
| <a id="qex-002-libsql"></a>[`QEX-002-LIBSQL`](#qex-002-libsql) | [Буферизованное чтение `ToListAsync`](../features/index.md#qex-002) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-003-libsql"></a>[`QEX-003-LIBSQL`](#qex-003-libsql) | [Асинхронное перечисление `ToAsyncEnumerable`](../features/index.md#qex-003) | [Терминалы и формы результата](../engine/02-execution-and-rows.md#терминалы-и-формы-результата) |
| <a id="qex-004-libsql"></a>[`QEX-004-LIBSQL`](#qex-004-libsql) | [Потоковый экспорт `WriteJson` (плоская проекция)](../features/index.md#qex-004) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |
| <a id="qex-005-libsql"></a>[`QEX-005-LIBSQL`](#qex-005-libsql) | [Потоковый экспорт `WriteCsv` (плоская проекция)](../features/index.md#qex-005) | [Потоковое сохранение данных: обзор](../guide/30-streaming-data.md#обзор) |

### Функции запросов

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qfn-001-libsql"></a>[`QFN-001-LIBSQL`](#qfn-001-libsql) | [`SqlFunctions.Sql.count()` без `GroupBy` и пагинации](../features/index.md#qfn-001) | [Подсчёт](../guide/05-grouping-and-aggregates.md#подсчёт) |
| <a id="qfn-002-libsql"></a>[`QFN-002-LIBSQL`](#qfn-002-libsql) | [`SqlFunctions.Sql.avg(x)` по числовому полю](../features/index.md#qfn-002) | [Типы результата и аргументы AVG](../guide/05-grouping-and-aggregates.md#типы-результата-и-аргументы-avg) |

### LINQ и репозитории

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qln-001-libsql"></a>[`QLN-001-LIBSQL`](#qln-001-libsql) | [`AsQueryable().Where().Select()` с простой проекцией](../features/index.md#qln-001) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-002-libsql"></a>[`QLN-002-LIBSQL`](#qln-002-libsql) | [`IRepository<T>` как корень простого LINQ-запроса](../features/index.md#qln-002) | [Начните с сопоставленного источника](../guide/38-linq-provider.md#начните-с-сопоставленного-источника) |
| <a id="qln-003-libsql"></a>[`QLN-003-LIBSQL`](#qln-003-libsql) | [LINQ `Join` по ключам двух сопоставленных источников](../features/index.md#qln-003) | [Составляйте запрос стандартными операторами](../guide/38-linq-provider.md#составляйте-запрос-стандартными-операторами) |

### SQL в запросах

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="qsl-001-libsql"></a>[`QSL-001-LIBSQL`](#qsl-001-libsql) | [Сырой табличный источник `FromSql`](../features/index.md#qsl-001) | [Композиция сырого SQL как источника FROM](../guide/14-raw-sql.md#композиция-сырого-sql-как-источника-from) |
| <a id="qsl-002-libsql"></a>[`QSL-002-LIBSQL`](#qsl-002-libsql) | [Замена SQL типизированного запроса (`WithSql`)](../features/index.md#qsl-002) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |
| <a id="qsl-003-libsql"></a>[`QSL-003-LIBSQL`](#qsl-003-libsql) | [SQL-параметры в `FromSql`](../features/index.md#qsl-003) | [Необработанный SQL (Raw SQL): обзор](../guide/14-raw-sql.md#обзор) |

### Контексты данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcx-001-libsql"></a>[`DCX-001-LIBSQL`](#dcx-001-libsql) | [Контекст `IDataSession` и освобождение ресурсов](../features/index.md#dcx-001) | [Соединения](../infrastructure/01-connections.md) |
| <a id="dcx-002-libsql"></a>[`DCX-002-LIBSQL`](#dcx-002-libsql) | [Регистрация `IDataSession` в DI](../features/index.md#dcx-002) | [Регистрация контекста](../getting-started/04-dependency-injection.md#регистрация-контекста) |
| <a id="dcx-003-libsql"></a>[`DCX-003-LIBSQL`](#dcx-003-libsql) | [Настройка источника через `DataSessionBuilder`](../features/index.md#dcx-003) | [Регистрация провайдера](../connecting-providers/overview.md#регистрация-провайдера) |

### Сопоставление данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dmp-001-libsql"></a>[`DMP-001-LIBSQL`](#dmp-001-libsql) | [Привязка сопоставленных свойств CLR к данным](../features/index.md#dmp-001) | [Сущности и метаданные: обзор](../getting-started/03-entities-and-metadata.md#обзор) |
| <a id="dmp-002-libsql"></a>[`DMP-002-LIBSQL`](#dmp-002-libsql) | [Переименование поля источника в метаданных](../features/index.md#dmp-002) | [Сущности и метаданные: атрибуты](../getting-started/03-entities-and-metadata.md#атрибуты) |
| <a id="dmp-003-libsql"></a>[`DMP-003-LIBSQL`](#dmp-003-libsql) | [Вариант маппинга `MappingVariant` для SQL-источника](../features/index.md#dmp-003) | [Runtime mapping variant (вариант сопоставления): термины](../guide/33-runtime-mapping-variant.md#термины) |

### Маршрутизация и шардирование

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="drt-001-libsql"></a>[`DRT-001-LIBSQL`](#drt-001-libsql) | [Маршрутизация `UseDataRouting` по топологиям](../features/index.md#drt-001) | [Маршрутизация по структуре](../guide/34-routing-data-to-topologies.md#маршрутизация-по-структуре) |
| <a id="drt-002-libsql"></a>[`DRT-002-LIBSQL`](#drt-002-libsql) | [Выбор бакета по ключу (`WithShardKey`) в SQL-контексте](../features/index.md#drt-002) | [Маршрутизация одной строки](../guide/35-sharding-and-horizontal-partitioning.md#маршрутизация-одной-строки) |
| <a id="drt-003-libsql"></a>[`DRT-003-LIBSQL`](#drt-003-libsql) | [Чтение по нескольким бакетам (`AcrossBuckets`)](../features/index.md#drt-003) | [Fan-out по бакетам](../guide/35-sharding-and-horizontal-partitioning.md#fan-out-по-бакетам) |

Маршрутизация и шардирование работают на прямых подключениях. Параметры реплики в маршрутизируемом или шардированном контексте отклоняются по имени; см. [Маршрутизация и шардирование прямых подключений](#маршрутизация-и-шардирование-прямых-подключений).

### Наблюдение и политики доступа

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dob-001-libsql"></a>[`DOB-001-LIBSQL`](#dob-001-libsql) | [Журналирование выполненной SQL-команды](../features/index.md#dob-001) | [Логирование](../infrastructure/04-logging.md) |
| <a id="dob-002-libsql"></a>[`DOB-002-LIBSQL`](#dob-002-libsql) | [Перехват команды (`IQueryInterceptor`)](../features/index.md#dob-002) | [Интерцептор запросов](../infrastructure/02-interceptors.md#интерцептор-запросов) |
| <a id="dob-003-libsql"></a>[`DOB-003-LIBSQL`](#dob-003-libsql) | [Перехват открытия соединения (`IConnectionInterceptor`)](../features/index.md#dob-003) | [Интерцептор соединения](../infrastructure/02-interceptors.md#интерцептор-соединения) |
| <a id="dob-004-libsql"></a>[`DOB-004-LIBSQL`](#dob-004-libsql) | [Наблюдение за подготовкой (`IQueryPreparationInterceptor`)](../features/index.md#dob-004) | [Диагностика подготовки запросов](../infrastructure/02-interceptors.md#диагностика-подготовки-запросов) |
| <a id="dob-005-libsql"></a>[`DOB-005-LIBSQL`](#dob-005-libsql) | [Политика чтения сущности (`IEntityAccessPolicy`)](../features/index.md#dob-005) | [Две разновидности политик: статическая и динамическая](../advanced/entity-access.md#две-разновидности-политик-статическая-и-динамическая) |

### Изменение данных

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dwr-001-libsql"></a>[`DWR-001-LIBSQL`](#dwr-001-libsql) | [Вставка записи с явным ключом](../features/index.md#dwr-001) | [Запись значений](../guide/17-insert-statement.md#запись-значений) |
| <a id="dwr-002-libsql"></a>[`DWR-002-LIBSQL`](#dwr-002-libsql) | [Обновление константой по условию](../features/index.md#dwr-002) | [Присваивания](../guide/19-update-statement.md#присваивания) |
| <a id="dwr-003-libsql"></a>[`DWR-003-LIBSQL`](#dwr-003-libsql) | [Удаление по фильтру](../features/index.md#dwr-003) | [Удаление строк по предикату](../guide/18-delete-statement.md#удаление-строк-по-предикату) |
| <a id="dwr-004-libsql"></a>[`DWR-004-LIBSQL`](#dwr-004-libsql) | [Вставка или обновление по ключу (`Merge`)](../features/index.md#dwr-004) | [Upsert (key merge)](../guide/21-merge-statement.md#upsert-key-merge) |
| <a id="dwr-008-libsql"></a>[`DWR-008-LIBSQL`](#dwr-008-libsql) | [Возврат строк после вставки (`Returning`)](../features/index.md#dwr-008) | [Возврат вставленных строк](../guide/17-insert-statement.md#возврат-вставленных-строк) |
| <a id="dwr-009-libsql"></a>[`DWR-009-LIBSQL`](#dwr-009-libsql) | [Возврат строк после обновления (`Returning`)](../features/index.md#dwr-009) | [Возврат обновлённых строк](../guide/19-update-statement.md#возврат-обновлённых-строк) |
| <a id="dwr-010-libsql"></a>[`DWR-010-LIBSQL`](#dwr-010-libsql) | [Возврат строк после удаления (`Returning`)](../features/index.md#dwr-010) | [Возврат удалённых строк](../guide/18-delete-statement.md#возврат-удалённых-строк) |
| <a id="dwr-012-libsql"></a>[`DWR-012-LIBSQL`](#dwr-012-libsql) | [Массовая вставка `Portable`](../features/index.md#dwr-012) | [Режимы выполнения](../guide/22-bulk-insert.md#режимы-выполнения) |

### Схема и миграции

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dsc-006-libsql"></a>[`DSC-006-LIBSQL`](#dsc-006-libsql) | [История модельных миграций средствами NextORM](../features/index.md#dsc-006) | [Провайдеры и шардинг](../migrations/providers.md) |

### Команды и пакеты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dcm-001-libsql"></a>[`DCM-001-LIBSQL`](#dcm-001-libsql) | [Параметризованная команда `ExecuteRaw`](../features/index.md#dcm-001) | [Выполнение сырых команд (ExecuteRaw)](../guide/14-raw-sql.md#выполнение-сырых-команд-executeraw) |

### Транзакции и точки сохранения

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="dss-001-libsql"></a>[`DSS-001-LIBSQL`](#dss-001-libsql) | [Начало, фиксация и откат транзакции](../features/index.md#dss-001) | [Запуск транзакции](../guide/23-transactions.md#запуск-транзакции) |

### Расширение движка

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="spe-001-libsql"></a>[`SPE-001-LIBSQL`](#spe-001-libsql) | [Роли планирования и выполнения `IDataSession`](../features/index.md#spe-001) | [Контекст и роли](../advanced/api-reference.md#контекст-и-роли) |
| <a id="spe-002-libsql"></a>[`SPE-002-LIBSQL`](#spe-002-libsql) | [Провайдерный SQL-диалект `ISqlDialect`](../features/index.md#spe-002) | [Карта публичных хуков](../advanced/extensibility.md#карта-публичных-хуков) |
| <a id="spe-003-libsql"></a>[`SPE-003-LIBSQL`](#spe-003-libsql) | [Структурное построение SQL-запроса (`IQueryComponent.BuildQuery`)](../features/index.md#spe-003) | [Кто что реализует и кто это вызывает](../advanced/extensibility.md#кто-что-реализует-и-кто-это-вызывает) |

### Операторы пакета расширений

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pex-001-libsql"></a>[`PEX-001-LIBSQL`](#pex-001-libsql) | [`SelectGroup` по свойству с `count()`](../features/index.md#pex-001) | [Группировка, выведенная из проекции: SelectGroup](../guide/05-grouping-and-aggregates.md#группировка-выведенная-из-проекции-selectgroup) |
| <a id="pex-002-libsql"></a>[`PEX-002-LIBSQL`](#pex-002-libsql) | [`SelectGroupHaving` со сравнением счётчика](../features/index.md#pex-002) | [SelectGroupHaving](../guide/05-grouping-and-aggregates.md#selectgrouphaving) |
| <a id="pex-003-libsql"></a>[`PEX-003-LIBSQL`](#pex-003-libsql) | [`SelectWhereMin` / `SelectWhereMax` для одиночного ключа](../features/index.md#pex-003) | [Выбор экстремальной строки (SelectWhereMin / SelectWhereMax)](../advanced/extensions-package.md#выбор-экстремальной-строки-selectwheremin--selectwheremax) |

### Интеграции и инструменты

| Код фичи провайдера | Фича | Гайд |
| --- | --- | --- |
| <a id="pin-004-libsql"></a>[`PIN-004-LIBSQL`](#pin-004-libsql) | [CLI модельных миграций `nextorm-migrate`](../features/index.md#pin-004) | [Сгенерируйте миграцию](../migrations/quickstart.md#сгенерируйте-миграцию) |
| <a id="pin-005-libsql"></a>[`PIN-005-LIBSQL`](#pin-005-libsql) | [Экспорт EDM из CLR-модели без подключения к источнику](../features/index.md#pin-005) | [Генерация EDM-документа по типам сущностей](../advanced/edm-metadata-package.md#генерация-edm-документа-по-типам-сущностей) |

## См. также

- [Матрица поддержки провайдеров](overview.md#матрица-поддержки)
- [Сырой SQL](../guide/14-raw-sql.md)
- [Транзакции](../guide/23-transactions.md)
