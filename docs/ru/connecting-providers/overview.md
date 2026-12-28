# Обзор провайдеров

> Выберите пакет провайдера для своего источника данных.

**Предварительные требования:** [Быстрый старт](../getting-started/02-quickstart.md) · [Внедрение зависимостей](../getting-started/04-dependency-injection.md)

## Создание сессии

Для SQLite, PostgreSQL, SQL Server, MySQL, MariaDB, ClickHouse и in-memory
используйте соответствующий `Use…Session` вместе с `CreateDataSession()`
или `AddNextOrmSession`. Для существующего файла SQLite:


```csharp
using var session = new DataContextBuilder()
    .UseSqliteSession(databasePath)
    .CreateDataSession();
```

## Совместимая регистрация провайдера

MongoDB и Valkey используют прежнюю фабрику. Передайте базу из общего клиента
MongoDB или подключённый standalone-клиент GLIDE соответственно:


```csharp
using IDataSession mongo = new DataContextBuilder()
    .UseMongoDB(database)
    .CreateDataContext();

using IDataSession valkey = new DataContextBuilder()
    .UseValkey(client, ownsClient: false)
    .CreateDataContext();
```

`CreateDataContext()` возвращает `IDataContext`, который уже реализует
`IDataSession`: преобразование не создаёт ни второй провайдер, ни владельца
клиента. MongoDB не освобождает клиент; для Valkey `ownsClient: false`
оставляет клиента у вызывающего кода. В DI сохраняйте `AddNextOrmContext`,
разрешайте `IDataContext` в области и передавайте тот же объект как `IDataSession`.
`UseMongoDB` и `UseValkey` не заполняют `SessionFactory`: они не работают
с `CreateDataSession()` и не дают прямого разрешения через `AddNextOrmSession`.
См. [переход на Session API](../getting-started/06-data-session-migration.md).

## Обзор

Пакет `nextorm` включает движок запросов и провайдер для работы в памяти.
Для подключения к базе данных, локальному файлу или веб-сервису установите пакет соответствующего провайдера.

Каждый SQL-провайдер предоставляет две части:

1. **диалект** — объект без состояния, который формирует различающийся для баз данных SQL: маркеры
   параметров, постраничную выборку, заключение имён в кавычки, имена функций и проверку возможностей; и
2. **контекст** — подкласс [`DataContext`](xref:NextORM.Core.DataContext), который знает, как создавать соединение и параметры, и
   предоставляет диалект через своё свойство `Dialect`.

Ядро строит SQL через [`ISqlDialect`](xref:NextORM.Core.ISqlDialect). Поведение запросов — проекции,
фильтры, соединения, группировки, операции над множествами, общие табличные выражения (CTE) и оконные
функции — одинаково для SQL-провайдеров. Диалект определяет, как каждую операцию записать в SQL.
Специфичные для провайдера скалярные функции, пользовательские функции (UDF) и табличные функции
(TVF) перечислены в матрице поддержки.

## Выбор провайдера

| Ситуация | Пакет NuGet |
|---|---|
| Локальная разработка, тесты, встраиваемая база данных, небольшие приложения | [`nextorm.sqlite`](sqlite.md) |
| Прямое подключение к libSQL или синхронизируемые реплики Turso | [`nextorm.libsql`](libsql.md) |
| Microsoft SQL Server или Azure SQL | [`nextorm.sqlserver`](sqlserver.md) |
| PostgreSQL | [`nextorm.postgres`](postgres.md) |
| Встроенный PostgreSQL в вашем процессе, без Npgsql и сервера | [`nextorm.pginline`](pginline.md) |
| MySQL | [`nextorm.mysql`](mysql.md) |
| MariaDB | [`nextorm.mariadb`](mariadb.md) |
| ClickHouse | [`nextorm.clickhouse`](clickhouse.md) |
| Базовый CRUD в MongoDB | [`nextorm.mongodb`](mongodb.md) |
| Чтение через существующий индекс Valkey Search | [`nextorm.valkey`](valkey.md) |
| Чтение локального CSV или листа XLSX | [`nextorm.file`](file.md) |
| Чтение из сервиса OData v4 | [`nextorm.odata`](odata.md) |
| Запросы в памяти и тесты без базы данных | [`nextorm`](in-memory.md) |

Дополнительные пакеты: [`nextorm.entityframeworkcore`](../advanced/integration-efcore.md)
для интеграции с EF Core и [`nextorm.extensions`](../advanced/extensions-package.md) для дополнительных операторов запросов.

Выберите пакет по первой таблице. Чтобы сравнить все 13 провайдеров, см.
[матрицу фичей](../features/feature-matrix.md) и [реестр провайдеров](../features/provider-registry.md). Отдельные SQL-операции и ограничения
диалектов перечислены в [детальной матрице поддержки](#матрица-поддержки).

## Регистрация провайдера

Каждый пакет SQL-провайдера добавляет методы расширения `UseXxx` для [`DataContextBuilder`](xref:NextORM.Core.DataContextBuilder).
SQLite, PostgreSQL, SQL Server, MySQL, MariaDB и ClickHouse также принимают существующий
`DbConnection`. Для [libSQL](libsql.md#регистрация-провайдера) передайте строку подключения в `UseLibSql`.
Для [Valkey](valkey.md#регистрация-провайдера) передайте подключённый клиент GLIDE и признак владения
им в `UseValkey`; для [in-memory провайдера](in-memory.md#регистрация-и-использование) вызовите
`UseInMemoryContext`.

Например, настройте контекст SQLite через построитель:

```csharp
using NextORM.Core;
using NextORM.Sqlite;      // или nextorm.sqlserver / nextorm.postgres

var builder = new DataContextBuilder().UseSqlite("app.db");   // перегрузка для конкретного провайдера
using var ctx = builder.CreateDataContext();                   // возвращает IDataContext
```

Для регистрации через внедрение зависимостей используйте:

```csharp
services.AddNextOrmContext(builder => builder.UseSqlite("app.db"));
```

См. [Внедрение зависимостей](../getting-started/04-dependency-injection.md): там описаны регистрации
с ключом и универсальные регистрации.

## Матрица поддержки

Матрица описывает API NextORM. В столбце libSQL «не поддерживается» означает, что провайдер NextORM не предоставляет операцию через указанный API. Из этого нельзя заключить, примет ли сервер эквивалентный сырой SQL. Клиентские функции SQLite, которые регистрирует `nextorm.sqlite`, например `stdev` и `var`, провайдер `nextorm.libsql` не регистрирует. «Не указано» означает, что матрица не утверждает поддержку. Для MongoDB SQL-операции без прямого аналога могут быть неприменимы.

Valkey читает документы HASH и JSON через существующий индекс Valkey Search.
Провайдер поддерживает фильтры и проекции по сопоставленным полям.
Поддерживаемые варианты группировки и агрегирования
описаны в разделе [Ограничения запросов и согласованности](valkey.md#ограничения-запросов-и-согласованности).
Пометка «не применимо» в столбце Valkey относится к возможностям, специфичным для SQL.

Эта таблица охватывает отдельные формы других провайдеров. Подтверждённые формы PgInline см. в [общей матрице](../features/feature-matrix.md) и в разделе [ограничений PgInline](pginline.md#ограничения).

| Возможность | SQLite | [libSQL](libsql.md) | SQL Server | PostgreSQL | MySQL | MariaDB | ClickHouse | [MongoDB](mongodb.md) | [Valkey](valkey.md) | In-memory |
|---|---|---|---|---|---|---|---|---|---|---|
| Пакет | `nextorm.sqlite` | `nextorm.libsql` | `nextorm.sqlserver` | `nextorm.postgres` | `nextorm.mysql` | `nextorm.mariadb` | `nextorm.clickhouse` | `nextorm.mongodb` | `nextorm.valkey` | встроен в `nextorm` |
| Маркер параметра | `$name` | `$name` | `@name` | `@name` | `@name` | `@name` | `@name` | не применимо | не применимо | не применимо |
| Табличные параметры (`ProcedureParameter.Table<T>`) | JSON-документ `json_each` | не поддерживается | нативно `SqlDbType.Structured` + `TypeName` | типизированный массив / документ `jsonb` | JSON-документ `JSON_TABLE` | JSON-документ `JSON_TABLE` | связанный `Array(T)`/`Array(Tuple(...))` + `arrayJoin` | не поддерживается | не применимо | бросает `NotSupportedException` |
| Транзакции (`ITransactionManager`) | поддерживается | прямой режим и режим реплики | поддерживается | поддерживается | поддерживается | поддерживается | бросает `NotSupportedException` | не поддерживается | не поддерживается | не применимо (нет соединения) |
| Savepoints (создание / откат к / освобождение) | поддерживается | не поддерживается | поддерживается (release — no-op) | поддерживается | поддерживается | поддерживается | бросает `NotSupportedException` | не поддерживается | не поддерживается | не применимо (нет соединения) |
| `INSERT ... VALUES` | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается (малые батчи) | вставка явных значений с заданным `_id` | не поддерживается | бросает `NotSupportedException` |
| Массовая вставка (`CreateBulkInsertBuilder`) | переносимый `INSERT ... VALUES` (встроенного пути нет) | переносимый `INSERT ... VALUES` | встроенный `SqlBulkCopy` | встроенный бинарный `COPY` | встроенный `MySqlBulkCopy` (`LOAD DATA LOCAL INFILE`) | встроенный `MySqlBulkCopy` (`LOAD DATA LOCAL INFILE`) | встроенный `InsertBinaryAsync` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Режимы массовой вставки (`BulkInsertMode` `Auto`/`Native`/`Portable`) | только переносимый путь; `Native` отклоняется | только переносимый путь | все три | все три | все три | все три | все три | не применимо | не поддерживается | не применимо |
| Флаги массового копирования (`CheckConstraints`/`TableLock`/`KeepNulls`/`FireTriggers`) | `CheckConstraints=false` через временную прагму вне транзакции; `KeepNulls=false` только для формы, эквивалентной значениям по умолчанию; остальные флаги отклоняются | не указано | `SqlBulkCopyOptions` (только встроенный путь) | `KeepNulls=false` только для формы, эквивалентной значениям по умолчанию; остальные флаги отклоняются | `KeepNulls=false` только для формы, эквивалентной значениям по умолчанию; остальные флаги отклоняются | `CheckConstraints=false` через временное управление сеансом; `KeepNulls=false` только для формы, эквивалентной значениям по умолчанию; остальные флаги отклоняются | `KeepNulls=false` только для формы, эквивалентной значениям по умолчанию; остальные флаги отклоняются | не применимо | не применимо | бросает `NotSupportedException` |
| Вставка или обновление по ключу (`CreateMergeBuilder`) | `ON CONFLICT ... DO UPDATE` | `ON CONFLICT ... DO UPDATE` | `MERGE ... USING (VALUES ...)` | `ON CONFLICT ... DO UPDATE` | `ON DUPLICATE KEY UPDATE` | `ON DUPLICATE KEY UPDATE` | бросает `NotSupportedException` | не поддерживается | не поддерживается | выполняется в контексте |
| Полный `MERGE` (`WhenMatched`/`WhenNotMatched`, ветки) | бросает `NotSupportedException` | не поддерживается | `MERGE ... WHEN MATCHED THEN ...` | `MERGE ... WHEN MATCHED THEN ...` (15+) | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Условие совпадения merge (`On`/`WhenMatched(condition)`) | бросает `NotSupportedException` | не поддерживается | `ON <condition>` / `WHEN ... AND <condition>` | `ON <condition>` / `WHEN ... AND <condition>` | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Выражения-присваивания merge (`ThenUpdate(assignments)`/`ThenInsert(assignments)`) | key upsert: роли target + source, нативный `excluded.<col>` | вставка или обновление по ключу: `excluded.<col>` | полный/key `MERGE`: target + source; `excluded` отклоняется (нет proposed-строки) | полный `MERGE` и `ON CONFLICT`: target + source, нативный `excluded.<col>` | key upsert: target + source, нативный `VALUES(<col>)`; batch/query-источник с чтением роли source отклоняется | как MySQL, с отдельным живым покрытием | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `MERGE ... RETURNING`/`OUTPUT` (`Returning`) | бросает `NotSupportedException` | не поддерживается | `OUTPUT inserted.<col>` | `RETURNING target.<col>` (17+) | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `DELETE` (`CreateDeleteBuilder`/`Delete`) | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | `ALTER TABLE ... DELETE ... SETTINGS mutations_sync = 1` | по ключу, фильтру или через явный `All()` | не поддерживается | бросает `NotSupportedException` |
| `UPDATE` (`CreateUpdateBuilder`/`Update(entity)`) | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | `ALTER TABLE ... UPDATE ... SETTINGS mutations_sync = 1` | константные `Set` или обновление по ключу сущности | не поддерживается | бросает `NotSupportedException` |
| `UPDATE ... RETURNING` (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<col>` | `RETURNING` | бросает `NotSupportedException` | `RETURNING` при настроенной версии ≥13.0; иначе бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `UPDATE ... FROM` (`CreateUpdateJoinBuilder`) | `UPDATE ... FROM` | не поддерживается | `UPDATE <alias> ... FROM ... JOIN` | `UPDATE ... FROM` | `UPDATE ... JOIN ... SET` | `UPDATE ... JOIN ... SET` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `DELETE ... RETURNING` (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT deleted.<col>` | `RETURNING` | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `TRUNCATE` (`CreateTruncateBuilder`) | бросает `NotSupportedException` | не поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Потоковое чтение LOB (`ToStream`/`ToTextReader`) | поддерживается (одна колонка `byte[]`/`string`; источник должен раскрывать `rowid`) | не поддерживается | поддерживается (одна колонка `byte[]`/`string`) | поддерживается (одна колонка `byte[]`/`string`) | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | поддерживается (одна колонка `byte[]`/`string`; возвращает принадлежащий вызывающему `MemoryStream`/`StringReader`) |
| Объект чтения нескольких колонок (`ToDataReader`/`ToDataReaderAsync`) | поддерживается (буферизованный, без локатора; LOB читается не частями) | не поддерживается | поддерживается | поддерживается | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Материализация запроса (`ToTempTable`/`ToTable`) | `CREATE [TEMPORARY] TABLE ... AS SELECT` | не поддерживается | `SELECT ... INTO` (`ToTable`; уровня сессии через `#name`) | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE [TEMPORARY] TABLE ... AS SELECT` | `CREATE TABLE ... ENGINE = MergeTree ... AS SELECT` (`ToTable`) | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| История модельных миграций (`MigrationProviderKind`, `nextorm-migrate`) | поддерживается (обычный и шардированный режимы) | поддерживается (только обычный режим; шардированная генерация отклоняется) | поддерживается (обычный и шардированный режимы) | поддерживается (обычный и шардированный режимы) | поддерживается (обычный и шардированный режимы) | поддерживается (обычный и шардированный режимы) | поддерживается (обычный и шардированный режимы) | не поддерживается | не поддерживается | не поддерживается |
| Батч (`Batch`) | `;`-склеенная команда | не поддерживается | `;`-склеенная команда (не `SqlBatch`) | `NpgsqlBatch` | `MySqlBatch` | `MySqlBatch` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| `DELETE ... USING`/join (`From<T>().Join(...).Delete()`, INNER) | бросает `NotSupportedException` | не поддерживается | `DELETE <a> FROM ... JOIN ...` | `DELETE FROM ... USING ...` | `DELETE <a> FROM ... JOIN ...` | `DELETE <a> FROM ... JOIN ...` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Сгенерированный ключ (`ReturningIdentity`/`ReturningKey`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<col>` | `RETURNING` | запасной вариант `LAST_INSERT_ID()` | запасной вариант `LAST_INSERT_ID()` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Identity-функция (`ReturningIdentity<TKey>()`) | `last_insert_rowid()` | не поддерживается | `SCOPE_IDENTITY()` | `lastval()` | `LAST_INSERT_ID()` | `LAST_INSERT_ID()` | бросает `NotSupportedException` | не поддерживается | не применимо | бросает `NotSupportedException` |
| Возврат вставленных строк (`Returning`) | `RETURNING` | `RETURNING` | `OUTPUT inserted.<cols>` | `RETURNING` | бросает `NotSupportedException` | бросает `NotSupportedException` | бросает `NotSupportedException` | не поддерживается | не поддерживается | бросает `NotSupportedException` |
| Только limit | `limit n` | `limit n` | `top(n)` | `limit n` | `limit n` | `limit n` | `limit n` | `Limit` | `Limit` | take в процессе |
| Limit + offset | `limit n offset m` | `limit n offset m` | `offset m rows fetch next n rows only` | `limit n offset m` | `limit n offset m` | `limit n offset m` | `limit n offset m` | `Offset` + `Limit` | `Limit` + `Offset` (или `Page`) | skip/take в процессе |
| Только offset | `limit -1 offset m` | `limit -1 offset m` | `offset m rows` | `offset m` | `limit 18446744073709551615 offset m` | `limit 18446744073709551615 offset m` | `limit 18446744073709551615 offset m` | `Offset` | `Offset` | skip в процессе |
| Разбиение на страницы без `ORDER BY` | допускается | допускается | внедряет `order by (select null as anyorder)` | допускается | допускается | допускается | допускается | допускается | допускается без явной сортировки; без снимка данных | допускается |
| Явное размещение NULL (`NullsPosition`) | нативные `NULLS FIRST`/`NULLS LAST` | `NULLS FIRST`/`NULLS LAST` | переносимая эмуляция через `CASE` | нативное | переносимая эмуляция через `CASE` | переносимая эмуляция через `CASE` | нативное | не поддерживается | не поддерживается | соблюдается в процессе |
| `INTERSECT ALL` / `EXCEPT ALL` (`*ALL`) | бросает `NotSupportedException` | не поддерживается | бросает `NotSupportedException` | поддерживается | бросает `NotSupportedException` | поддерживается | поддерживается | не поддерживается | не поддерживается | по буферизованным источникам |
| Ключевое слово рекурсивного CTE | `with recursive` | `with recursive` | `with` (плюс `option (maxrecursion n)`) | `with recursive` | `with recursive` | `with recursive` | `with` (рекурсивные CTE не поддерживаются) | не применимо | не применимо | не применимо |
| Именованные окна / `GROUPS` / `EXCLUDE` | именованное окно + `GROUPS` + `EXCLUDE` | не поддерживается | провайдер NextORM не включает | именованное окно + `GROUPS` + `EXCLUDE` | только именованное окно | только именованное окно | именованное окно + `GROUPS` | не поддерживается | не поддерживается | не применимо |
| Конкатенация строк | `\|\|` | `\|\|` | `+` | `\|\|` | `concat(a, b)` | `concat(a, b)` | `concat(a, b)` | не поддерживается | не применимо | не применимо |
| Логический литерал | `1` / `0` | `1` / `0` | `1` / `0` (через `bit`) | `true` / `false` | `1` / `0` (`true` / `false`) | `1` / `0` (`true` / `false`) | `true` / `false` | не применимо | не применимо | не применимо |
| `??` (coalesce) | `ifnull(a, b)` | `coalesce(a, b)` | `isnull(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | `coalesce(a, b)` | не поддерживается | не применимо | не применимо |
| `stdev` / `stdevp` | `stdev` / `stdevp` (пользовательские) | не поддерживается | `stdev` / `stdevp` (нативные) | `stddev` / `stddev_pop` | `stddev_samp` / `stddev_pop` | `stddev_samp` / `stddev_pop` | `stddevSamp` / `stddevPop` | не поддерживается | не поддерживается | не применимо |
| `var` / `varp` | `var` / `varp` (пользовательские) | не поддерживается | `var` / `varp` (нативные) | `variance` / `var_pop` | `var_samp` / `var_pop` | `var_samp` / `var_pop` | `varSamp` / `varPop` | не поддерживается | не поддерживается | не применимо |
| `date_trunc` | бросает | не поддерживается | `datetrunc(...)` (2022+) | поддерживается | бросает | бросает | `dateTrunc(...)` | не поддерживается | не применимо | бросает |
| Арифметика дат (`date_add`, `date_diff`, `end_of_month`, `date_from_parts`, `DateTime.Add*`) | `datetime(x, n \|\| ' days')` / `date(...)` / разность `strftime` | не поддерживается | поддерживается | поддерживается | поддерживается | поддерживается | `addDays(...)` … / `toLastDayOfMonth(...)` | не поддерживается | не применимо | бросает |
| Приведение / части даты (`SqlFunctions.ClickHouse.to_*`) | бросает | не поддерживается | бросает | бросает | бросает | бросает | `toDate`/`toDateTime`/`toDate32`, `toYear`/…, `toStartOf*`, `toMonday`, `toYYYYMM`/`toYYYYMMDD`, `toUnixTimestamp` | не поддерживается | не применимо | бросает |
| `string_agg` | `group_concat(x, delimiter)` | не поддерживается | поддерживается (2017+) | поддерживается | `group_concat(x separator delimiter)` | `group_concat(x separator delimiter)` | `arrayStringConcat(groupArray(...), ...)` | не поддерживается | не применимо | поддерживается (вычисляется in process) |
| Полнотекст `contains` / `freetext` (кросс-провайдерные) | бросает | не поддерживается | `contains` / `freetext` | `to_tsvector(...) @@ ...tsquery(...)` | `match(...) against(...)` | `match(...) against(...)` | бросает | не поддерживается | `contains` для одного токена; `ValkeySearch.Phrase` / `Prefix` для других вариантов поиска | бросает |
| Полнотекстовое ранжирование / score | бросает | не поддерживается | `containstable` / `freetexttable` (`RANK`, табличная функция) | `ts_rank` / `ts_rank_cd` | бросает | бросает | бросает | не поддерживается | `ValkeySearch.Score()` (`WITHSCORES`) | бросает |
| Полнотекстовый поиск только в SQLite (FTS3/FTS4/FTS5) | функции запросов `SqlFunctions.Sqlite` (`Match`, FTS5 `FTS5bm25`/`Highlight`/`Snippet`/`Rank`, помощники FTS3/4, табличный `MatchTable` FTS5; для FTS3/4 `Rank` нужна зарегистрированная на соединении UDF `rank`) | не поддерживается | бросает | бросает | бросает | бросает | бросает | не поддерживается | не применимо | бросает |
| Регулярные выражения (`Regex.IsMatch` / `Regex.Replace`, константный шаблон) | `s regexp ...` / `regexp_replace(...)` (регистрируемые) | не поддерживается | `regexp_like(...)` / `regexp_replace(...)` (2025+) | `s ~ ...` / `regexp_replace(...)` | `regexp_like(...)` / `regexp_replace(...)` | `s regexp ...` / `regexp_replace(...)` | `match(...)` / `replaceRegexpAll(...)` | не поддерживается | не поддерживается | нативно `System.Text.RegularExpressions` |
| Битовые / статистические / `-If` агрегаты | бросает | не поддерживается | бросает | поддерживается | бросает | бросает | `groupBit*`, `corr`/`covarPop`, `countIf`/… | не поддерживается | не применимо | бросает |
| `multi_if` (многоветвевный) | бросает | не поддерживается | бросает | бросает | бросает | бросает | `multiIf(c1, v1, …, else)` | не поддерживается | не применимо | не применимо |
| `lag_in_frame` / `lead_in_frame` | бросает | не поддерживается | бросает | бросает | бросает | бросает | `lagInFrame` / `leadInFrame` | не поддерживается | не применимо | не применимо |
| Квотирование идентификаторов / псевдонимов | одинарные кавычки: `as 't1'` | идентификаторы в двойных кавычках; `as 't1'` | квадратные скобки: `as [t1]` | двойные кавычки: `as "t1"` | обратные кавычки: `` as `t1` `` | обратные кавычки: `` as `t1` `` | обратные кавычки: `` as `t1` `` | не применимо | не применимо | не применимо |
| Псевдоним производной таблицы (подзапрос в `FROM`) | не требуется | не требуется | требуется | требуется | требуется | требуется | требуется | не применимо | не применимо | не применимо |
| Переопределение источника на запрос (`WithSchema`/`WithDatabase`/`WithServer`) | schema = attached-база (`main.t`); database — то же; server бросает | `schema.t`; `WithDatabase` и `WithServer` не поддерживаются | `schema.t`, `db.schema.t`, `server.db.schema.t` | `schema.t`; database/server бросают | `db.t` (database = schema); server бросает | как в MySQL | `db.t` (database = schema); server бросает | не поддерживается | не применимо | бросает (нет SQL-источника) |
| Псевдоним табличной функции | не требуется | не применимо | требуется | требуется | требуется | требуется | требуется | не применимо | не применимо | источник TVF не поддерживается |
| Соединение `LEFT` / `RIGHT` / `FULL` / `CROSS` | да | поддерживается | да | да | без `FULL` | без `FULL` | да | не поддерживается | не поддерживается | да |
| Возможность соединения `RIGHT` / `FULL` | поддерживается | поддерживается | поддерживается | поддерживается | только `RIGHT` | только `RIGHT` | поддерживается | не поддерживается | не поддерживается | поддерживается |
| Нативный JSON (`json`/`jsonb`) / JSON-функции | JSON1 только через `SqlFunctions.Sqlite` (кросс-провайдерный API `Json.*` не замаплен) | нет трансляции `Json.*` и `SqlFunctions.Sqlite` | JSON как текст: `json_value`/`json_query`/`json_modify`/`isjson` (`nvarchar`); в SQL Server 2025+ есть нативный тип `json`, доступный для `[JsonColumn]` только из контекста, объявившего major-версию 17+ или редакцию движка Azure/Fabric SQL database (текстовый транспорт, только корни-объекты и массивы) | нативные `json`/`jsonb` + `json_agg`/`json_build_object` + операторы `->`/`->>`/`#>`/`@>`/`?` | `json_value`/`json_query`/`json_modify`/`isjson` поверх `JSON_EXTRACT`/`JSON_SET`; настоящая колонка `json` (MySQL 8) достигается через **текстовое** хранение (`Auto`/`Text`) — `Native` отклоняется, у драйвера нет привязки JSON | те же функции, что в MySQL; `JSON` — псевдоним `LONGTEXT` + CHECK `json_valid()` (сообщается как `longtext`), используется через текстовое хранение, `Native` отклоняется | строковый JSON `JSONExtract*`/`visitParam*`, JSONPath `json_value`/`json_query`/`json_exists`, `json_all_paths`/`to_json_string`; нативная колонка `JSON` (корень-объект) через `[JsonColumn]`/`JsonObject`/`JsonDocument`/`JsonElement` | не применимо | чтение сопоставленных JSON-путей через `JSON.GET`; без SQL-функций JSON | не применимо |
| Массивы / higher-order функции / `ARRAY JOIN` | бросает | не поддерживается | бросает | нативные массивы (`any`/`all`, `cardinality`, `array_agg`) | бросает | бросает | `Array(T)`, `arrayMap`/`arrayFilter`/`arrayExists`/… (higher-order), `ARRAY JOIN` (`ArrayJoin`/`LeftArrayJoin`) | не поддерживается | не применимо | бросает |
| Нативные range-типы / range поверх пары скаляров | пара `[RangeColumns]` | не поддерживается | пара `[RangeColumns]` | нативные `int4range`…`daterange` + multirange (`Range<T>`/`Range<T>[]`); пара тоже принимается | пара `[RangeColumns]` | пара `[RangeColumns]` | пара `[RangeColumns]` | не поддерживается | не применимо | CLR `Range<T>`/`Range<T>[]` |
| Темпоральные таблицы (`FOR SYSTEM_TIME`) | бросает | не поддерживается | `AS OF`/`BETWEEN`/`FROM … TO`/`CONTAINED IN`/`ALL` | бросает | бросает | `AS OF`/`BETWEEN`/`FROM … TO`/`ALL` (`CONTAINED IN` бросает) | бросает | не поддерживается | не применимо | бросает |
| Модифицирующие CTE | бросает | не поддерживается | бросает | `With(name, insert/update/delete)` (тело требует `RETURNING`) | бросает | бросает | бросает | не поддерживается | не применимо | бросает |
| Модификаторы запроса (`DISTINCT ON`/`WITH TIES`/`TABLESAMPLE`) | бросает | не поддерживается | `WITH TIES`; только `TABLESAMPLE SYSTEM` | `DISTINCT ON`; `WITH TIES`; `TABLESAMPLE SYSTEM`/`BERNOULLI` | бросает | бросает | бросает (есть свой `SAMPLE`) | не поддерживается | не применимо | бросает |
| Источник `PIVOT` / `UNPIVOT` | бросает | не поддерживается | нативные T-SQL `PIVOT`/`UNPIVOT` (сырые идентификаторы и значения pivot, всегда безопасно квотируемые) | бросает | бросает | бросает | бросает | не поддерживается | не применимо | бросает |
| Клаузулы ClickHouse (`FINAL`/`SAMPLE`/`PREWHERE`/`SETTINGS`/`LIMIT n BY`/`WITH TOTALS`/`GLOBAL IN`) | бросает | не поддерживается | бросает | бросает | бросает | бросает | `Final()`/`Sample()`/`PreWhere()`/`Settings()`/`LimitBy()`/`WithTotals()`/`global_in` | не поддерживается | не применимо | бросает |
| Строгость соединений (`ANY`/`ALL`/`ASOF`, `SEMI`/`ANTI`/`PASTE`) / `GLOBAL` | бросает | не поддерживается | бросает | бросает | бросает | бросает | `WithStrictness(...)` / `Global()` | не поддерживается | не применимо | бросает |
| Словари (`dictGet`) | бросает | не поддерживается | бросает | бросает | бросает | бросает | `dict_get`/`dict_get_or_default`/`dict_has`/… (нужен настроенный dictionary) | не поддерживается | не применимо | бросает |
| Провайдерные табличные функции (`FROM`-источник) | `json_each`/`json_tree` | нет трансляции табличных функций SQLite | `string_split`/`openjson`/`containstable`/`freetexttable` | `generate_series`/`unnest`/`regexp_matches`/`jsonb_to_recordset` | бросает | бросает | `numbers`/`zeros`/`generateRandom`/`values` (`url`/`s3`/`file`/`remote`/`cluster` объявлены заранее, распределённое исполнение вне области) | не поддерживается | не применимо | источник TVF не поддерживается |
| Фильтрующие агрегаты (`FILTER (WHERE …)` / `-If`) | ANSI `count(*) filter (where …)` | не поддерживается | бросает | ANSI `filter (where …)` (9.4+; доступность зависит от версии) | бросает | бросает | комбинатор `-If` (`countIf`/`sumIf`/…) | не поддерживается | не применимо | бросает |
| Ordered-set / boolean / regression агрегаты | бросает | не поддерживается | оконная форма `percentile_cont(f) within group (order by x) over (…)` (2012+) | `percentile_cont`/`percentile_disc`/`mode`, `bool_and`/`bool_or`/`every`, `regr_*` | бросает | оконная `percentile_cont` (10.3+) | `quantile*`/`median` (своё семейство); нет `bool_and`/`regr_*` | не поддерживается | не применимо | бросает |
| Медиана (нативная композиция) | бросает `NotSupportedException` (`SqlFunctions.Sqlite.median`) | не поддерживается | `SqlFunctions.SqlServer.median(v).Over(…)` → `percentile_cont(0.5) within group (order by v) over (…)`, аналитическая: одна строка на входную строку, окно только с `partition by` | `SqlFunctions.Postgres.median(() => v)` → `percentile_cont(0.5) within group (order by v)`, агрегат: одна строка на группу; выражение сортировки должно быть с плавающей точкой | бросает `NotSupportedException` (`SqlFunctions.MySql.median`; сообщение называет MySQL) | `SqlFunctions.MySql.median(v).Over(…)` → `percentile_cont(0.5) within group (order by v) over (…)`, аналитическая: одна строка на входную строку, окно только с `partition by` | `SqlFunctions.ClickHouse.median(v)` → `toFloat64(median(v))`, агрегат: одна строка на группу | не поддерживается | не применимо | бросает `NotSupportedException` |
| Общий `percentile(fraction, value)` | бросает `NotSupportedException` (`SqlFunctions.Sqlite.percentile`) | не поддерживается | бросает `NotSupportedException` (`SqlFunctions.SqlServer.percentile`) | бросает `NotSupportedException` (`SqlFunctions.Postgres.percentile`) | бросает `NotSupportedException` (`SqlFunctions.MySql.percentile`, называет MySQL) | бросает `NotSupportedException` (`SqlFunctions.MySql.percentile`, называет MariaDB) | бросает `NotSupportedException` (`SqlFunctions.ClickHouse.percentile`) | не поддерживается | не применимо | бросает `NotSupportedException` |
| Настройки и последовательности PostgreSQL | бросает | не поддерживается | бросает | `current_setting`/`set_config`, `nextval`/`setval`/`currval`/`lastval` | бросает | последовательности через `SqlFunctions.MySql` (`next_value_for`/`nextval`/`setval`/`lastval`) | бросает | не поддерживается | не применимо | бросает |
| Провайдерная библиотека скалярных функций (`SqlFunctions.<Provider>`) | `SqlFunctions.Sqlite` (core-скаляры, JSON1, дата, математика, запросы FTS3/4/5) | нет отдельной библиотеки | `SqlFunctions.SqlServer` (T-SQL-библиотека, XML-методы, JSON-как-текст, `string_split`/`openjson`) | `SqlFunctions.Postgres` (массивы, JSON/JSONB, ranges, семейства агрегатов, full-text `ts_*`, настройки/последовательности, `regexp_*`) | `SqlFunctions.MySql` (строки/дата/хэши/inet/JSON) | наследует `SqlFunctions.MySql` + добавки MariaDB (`nvl`, `add_months`, `to_char`, `xxh3`, последовательности, …); `months_between`/`to_date`/`to_number`, `xxh3`/`xxh32` и генераторы UUID зависят от версии (12.2.1 / 12.3 / 12.2.1; 13.1; 11.7) и отклоняются контекстом без версии | `SqlFunctions.ClickHouse` (quantile/uniq/topK/sequence-агрегаты, массивы, map, хэши, словари, табличные функции) | не поддерживается | не применимо | нет (`SqlFunctions.Sql` вычисляет in-process) |
| Row values / кортежи (`(a, b)`, доступ к элементу, сравнение строк) | плоский конструктор `(a, b)` как прямой операнд предиката `==`/`!=` (`.ItemN` inline сворачивается; проекция/сортировка/группировка/аргументы функций и серверный `.ItemN` бросают `NotSupportedException`) | не указано | бросает `NotSupportedException` | `ROW(a, b)`, `(row).fN`, `ROW(...) = ROW(...)`; одна сырая колонка `ROW(...)` (арность 1..7) материализуется в `System.Tuple<...>` через `ExecuteRaw(...).Read<T>()` по обычной строке подключения, а зарегистрированный вызывающим именованный composite — в именованный тип, когда вызывающий предоставляет настроенный `NpgsqlDataSource`; `ValueTuple`, арность ≥8, вложенный/пустой `ROW`, несколько/смешанные колонки-записи, незарегистрированный composite и composite, объявленный как `System.Tuple`, бросают `NotSupportedException` | плоский конструктор `(a, b)` как прямой операнд предиката `==`/`!=` (`.ItemN` inline сворачивается; серверный `.ItemN` бросает) | как в MySQL | `tuple(a, b)`, `tupleElement`, сравнение | не поддерживается | не применимо | бросает `NotSupportedException` |
| Tuple `IN`/`Contains` по списку значений (арность 1..7) | `(a, b) IN (VALUES (@p0, @p1), ...)` | не поддерживается | бросает `NotSupportedException` для **любой** формы кортежа (включая null-коллекцию/элемент, арность ≥8 и вложенные кортежи) — `SQL Server does not support tuple IN/Contains translation.` | `ROW(a, b) IN (ROW(@p0, @p1), ...)` | `(a, b) IN ((@p0, @p1), ...)` | как в MySQL | `tuple(a, b) IN (tuple(@p0, @p1), ...)`; `global_in` формирует SQL `GLOBAL IN` | не поддерживается | не применимо | вычисляет в памяти по строкам таблицы (`Enumerable.Contains`; не отклоняет запрос) |
| Поиск ближайших векторов (`VectorSearch`) | не указано | не указано | [SQL Server 2025+](sqlserver.md#поиск-по-векторам) | [pgvector](postgres.md#pgvector) | не указано | не указано | [ClickHouse 25.8](clickhouse.md#поиск-по-векторам) | не указано | [Существующий векторный индекс](valkey.md#найдите-ближайшие-векторы), `FLAT` (точный поиск) или `HNSW` (приближённый) | не указано |

Явное размещение NULL ([`NullsPosition`](xref:NextORM.Core.NullsPosition)) поддерживается напрямую в SQLite, libSQL,
PostgreSQL и ClickHouse (`NULLS FIRST`/`NULLS LAST`) и **портируемая эмуляция `CASE`** в SQL Server, MySQL
и MariaDB (`CASE WHEN k IS NULL THEN … END ASC, k`); размещение не зависит от направления. SQL Server,
MySQL и MariaDB отклоняют формы `DISTINCT`/`DISTINCT ON`, которые не позволяют повторить ключ
(см. [Сортировка и постраничная выборка](../guide/06-sorting-and-paging.md#упорядочивание-null-и-размещение)).

## Различия провайдеров: решения по унификации

Там, где провайдеры различаются, nextorm либо **унифицирует** поведение, либо отклоняет
неподдерживаемую возможность с `NotSupportedException`, либо **документирует** различие и сохраняет
поведение конкретного провайдера. Решение по каждому известному расхождению:

| Различие | Решение | Обоснование / средство проверки |
|---|---|---|
| Принимаемые поля `date_add`/`date_diff`/`date_trunc` | **Проверять поддержку поля у провайдера** | `SupportsDateAddField`/`SupportsDateDiffField`/`SupportsDateTruncField` отклоняют неподдерживаемое поле; единый нормализованный набор молча менял бы результат (SQLite сворачивает `millisecond`/`quarter`, в SQL Server нет `decade`/`century`/`millennium`). |
| `FULL JOIN` в MySQL/MariaDB | **Отклонять без эмуляции** | `SupportsFullJoin => false`; переписывание в `LEFT JOIN … UNION … RIGHT JOIN` меняет форму строк и правила устранения дублей, а также может ухудшить план. Поэтому nextorm не выполняет такое преобразование автоматически. |
| `CUBE`/`GROUPING SETS` в MySQL/MariaDB (и весь `ROLLUP`/`CUBE`/`GROUPING SETS` в in-memory) | **Отклонять без эмуляции** | `SupportsCube`/`SupportsGroupingSets`; эмуляция через `UNION ALL` умножает сканирования и меняет семантику (`GROUPING()`), поэтому для таких запросов используйте сырой SQL. |
| NULL-семантика `GREATEST`/`LEAST` | **Документированное различие** | PostgreSQL/SQL Server 2022+/ClickHouse игнорируют аргументы `NULL`; MySQL/MariaDB и SQLite возвращают `NULL`, если хотя бы один аргумент равен `NULL`. Доступность определяется `SupportsGreatestLeast`; поведение с `NULL` не переписывается. |
| Кросс-провайдерные скалярные функции (`left`/`rpad`/`concat_ws`/`translate`/`ascii`/…) | **Унифицировать, проверяя имя функции** | [`IScalarFunctions`](xref:NextORM.Core.IScalarFunctions) формирует SQL в нативной для каждого провайдера форме (SQLite `substr`/`unicode`, заполнение строк в SQL Server через `REPLICATE`, ClickHouse `*UTF8`); провайдер отклоняет имя, для которого у него нет SQL-аналога. Семантика `NULL` у `concat_ws` и отрицательный `n` у `left`/`right` остаются документированными различиями. |
| Шаблоны форматирования дат/чисел (`to_char`, `FORMAT`, `strftime`, `formatDateTime`) | **Закрыто — не унифицируемо** | Языки шаблонов несовместимы, поэтому форматирование остаётся провайдерными UDF `[SqlFunction]`; единого портируемого аргумента `template` нет. |
| `FOR JSON` / `FOR XML` | **Только SQL Server** | `SupportsForJson`/`SupportsForXml`. |
| Хинты уровня инструкции | **Унифицировано** | SQL Server `OPTION (...)`, PostgreSQL/MySQL/MariaDB встроенный `/*+ ... */`; SQLite/ClickHouse не имеют такого синтаксиса и отклоняют эти хинты (см. [Хинты запросов](../guide/15-query-hints.md)). |
| Метки запроса (`WithTag`) | **Унифицировано** | Портируемый блочный комментарий `/* tag */` сразу после `SELECT` на всех SQL-провайдерах; нативные SQL Server `OPTION (LABEL)` и ClickHouse `log_comment` не используются, in-memory принимает вызов как no-op (см. [Метки запроса](../guide/15-query-hints.md)). |
| Блокирующие табличные хинты vs index hints | **Оставить провайдерным** | У `WITH (NOLOCK)` нет аналога среди index hints MySQL/MariaDB/SQLite (`USE INDEX`/`INDEXED BY` меняют план, а не блокировки), поэтому подключён только SQL Server (`SupportsTableHints`). |
| Хинты join / подзапроса / области видимости | **Две формы** | SQL Server помещает хинт соединения в `INNER LOOP JOIN`, а хинт области — в `WITH (...)` для каждой таблицы; PostgreSQL/MySQL/MariaDB объединяют все три в `/*+ ... */`; SQLite/ClickHouse/in-memory их отклоняют (см. [Хинты запросов](../guide/15-query-hints.md)). |
| Режимы ожидания блокировки строк (`NOWAIT`/`SKIP LOCKED`) | **Унифицировано** | [`ILockRenderer.Render`](xref:NextORM.Core.ILockRenderer.Render(NextORM.Core.LockMode,NextORM.Core.LockWaitMode,NextORM.Core.KeywordCase)) формирует нативный SQL для каждого поддерживающего провайдера: PostgreSQL/MySQL/MariaDB добавляют `NOWAIT`/`SKIP LOCKED` (MySQL переключает разделяемую блокировку на `FOR SHARE`), SQL Server добавляет `NOWAIT`/`READPAST` к табличному хинту (`READPAST` приближает `SKIP LOCKED`); SQLite/ClickHouse/in-memory отклоняют блокировку строк. |
| Сырой SQL как композируемый источник `FROM` | **Унифицировано** | `FromSql` + `SupportsRawSqlSource` у всех SQL-провайдеров (см. [Сырой SQL](../guide/14-raw-sql.md)). |
| Уровни переопределения источника на запрос | **Поддержка зависит от уровня** | `MakeQualifiedTableName` и `SupportsCrossDatabase`/`SupportsLinkedServer` определяют доступность: провайдер, не поддерживающий нужный уровень, отклоняет `WithDatabase`/`WithServer` через `NotSupportedException`, а не молча удаляет квалификатор. Схема/имя таблицы и сырой `WithTableExpression` доступны на всех SQL-провайдерах. |
| `INTERSECT ALL`/`EXCEPT ALL` | **Отклонять неподдерживаемые операции** | PostgreSQL, MariaDB и ClickHouse поддерживают эти варианты в SQL. In-memory вычисляет их по буферизованным источникам. |
| Синтаксис, зависящий от версии сервера (`FILTER` в PostgreSQL; `UPDATE ... RETURNING` и нативные функции после 11.4 в MariaDB) | **Проверять по явно настроенной версии** | Провайдер хранит серверную `Version`; `SupportsUpdateReturning` сообщает, доступен ли синтаксис в MariaDB. PostgreSQL включает ANSI `FILTER` с версии 9.4 и сохраняет прежнее поведение, если версия не задана (предполагается ≥9.4). MariaDB включает `UPDATE ... RETURNING` только при явно заданной версии 13.0+, а каждую функцию после 11.4 — при достижении её минимальной версии. NextORM не определяет версию работающего сервера автоматически. PostgreSQL дополнительно фиксирует одну версию для конкретного типа контекста на всё время жизни процесса; MariaDB этого ограничения не накладывает, поскольку каждый контекст несёт собственный диалект и набор возможностей. |

Строки таблицы [ограничений](../advanced/limitations.md) описывают итоговое поведение в рантайме.

**Агрегаты вариативности унифицированы, а не оставлены документированным различием.** `Stdev`/`Stdevp`/
`Var`/`Varp` и восемь форм фасада `Sql.stdev*`/`Sql.var*` возвращают структурно nullable `T?` на каждом
провайдере: выборочный результат при нуле или одном вносящем вклад непустом значении — `null`,
генеральный при нуле — `null`, при одном — `0.0`, а два и более значений сохраняют установленную
формулу провайдера. Контракт кардинальности одинаков для SQLite, PostgreSQL, SQL Server, MySQL/MariaDB
и ClickHouse; различается только нативное имя функции (`stddev`/`stddev_pop`/`variance`/`var_pop`,
`stddev_samp`/`stddev_pop`/`var_samp`/`var_pop`, `stddevSamp`/`stddevPop`/`varSamp`/`varPop`). Статус
проверки каждого провайдера указан на его собственной странице.

### Проверка версии сервера

Доступность таких возможностей определяется **явно заданной версией** — nextorm никогда не опрашивает
работающий сервер. Передайте версию при создании контекста (у контекста
провайдера есть перегрузка конструктора с параметром `Version`); если её не задать, PostgreSQL предполагает версию 9.4 или новее и добавляет `FILTER (WHERE ...)`, а
MariaDB оставляет `UPDATE ... RETURNING` и нативные функции после 11.4 отключёнными. Фильтрующие
агрегаты PostgreSQL требуют 9.4+ и бросают `NotSupportedException` ниже; `UPDATE ... RETURNING` в MariaDB
требует явной версии 13.0+, а `months_between`/`to_number` (12.2.1), `to_date` (12.3) и генераторы UUID
(11.7) — каждый своего минимума, а поиск по векторам требует явной 11.7+ (метрика `DotProduct` отклоняется по имени при любой версии).
PostgreSQL закрепляет одну неизменяемую версию сервера за **конкретным типом контекста** на всё время
жизни процесса, поскольку закэшированный SQL `SELECT` зависит от наличия `FILTER`: второй контекст
PostgreSQL того же конкретного типа, запрашивающий другую версию, бросает `InvalidOperationException`,
поэтому для каждой версии PostgreSQL следует объявить отдельный подкласс контекста. MariaDB **не
накладывает такой защиты**: каждый контекст несёт собственный диалект и предикат возможностей, поэтому
на одном типе контекста допустимы разные версии. `RETURNING` у insert/delete и `ANY_VALUE` (`any_agg`,
13.2) не затрагиваются.

## Как подключается диалект

Диалект реализует [`ISqlDialect`](xref:NextORM.Core.ISqlDialect) или наследуется от [`SqlDialectBase`](xref:NextORM.Core.SqlDialectBase). В [`SqlDialectBase`](xref:NextORM.Core.SqlDialectBase) абстрактными являются только
[`MakeParam`](xref:NextORM.Core.ISqlDialect.MakeParam(System.String)) и [`MakePage`](xref:NextORM.Core.ISqlDialect.MakePage(NextORM.Core.Paging,System.Text.StringBuilder,NextORM.Core.KeywordCase)); у всех остальных членов есть рабочее значение по умолчанию ANSI, поэтому диалект
переопределяет только то, что отличается. Различия возможностей (разбиение на страницы, требующее `ORDER BY`, обязательные
псевдонимы подзапросов, `INTERSECT ALL`/`EXCEPT ALL`) выражаются свойствами, а не особыми случаями в
построителе SQL.

```csharp
// The built-in dialects are singletons exposed as a static Instance.
ISqlDialect sqlite = SqliteDialect.Instance;
ISqlDialect sqlServer = SqlServerDialect.Instance;
ISqlDialect postgres = PostgresDialect.Instance;
ISqlDialect mysql = MySqlDialect.Instance;
ISqlDialect mariaDb = MariaDbDialect.Instance;
ISqlDialect clickHouse = ClickHouseDialect.Instance;
```

Контекст провайдера возвращает свой диалект из переопределённого свойства:

```csharp
public class SqliteDataContext : DataContext
{
    public override ISqlDialect Dialect => SqliteDialect.Instance;
    // CreateDbConnection / CreateParam are provider specific.
}
```

Контракт диалекта намеренно исключает создание соединения/параметров (`CreateConnection`/
`CreateParam`) и отображение столбцов (`MapColumnExpression`): они находятся на контексте, потому что это
отдельная ось от SQL-текста.

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`DCX-003`](../features/index.md#dcx-003) | Настройка источника через `DataContextBuilder` |
| [`DCX-004`](../features/index.md#dcx-004) | Переданное приложением соединение `DbConnection` |

## См. также

- [SQLite](sqlite.md)
- [libSQL](libsql.md)
- [SQL Server](sqlserver.md)
- [PostgreSQL](postgres.md)
- [PgInline](pginline.md)
- [MySQL](mysql.md)
- [MariaDB](mariadb.md)
- [ClickHouse](clickhouse.md)
- [In-memory](in-memory.md)
- [MongoDB](mongodb.md)
- [Valkey](valkey.md)
- [Ограничения и неподдерживаемые возможности](../advanced/limitations.md)

---

Source: `src/nextorm.core/DataContext/Dialect/ISqlDialect.cs`, `src/nextorm.core/DataContext/Dialect/SqlDialectBase.cs`,
`tests/nextorm.sqlite.tests/Dialect/SqliteDialectTests.cs`, `tests/nextorm.sqlserver.tests/Dialect/SqlServerDialectTests.cs`,
`tests/nextorm.postgres.tests/Dialect/PostgresDialectTests.cs`, `tests/nextorm.mysql.tests/Dialect/MySqlDialectTests.cs`,
`tests/nextorm.mariadb.tests/Dialect/MariaDbDialectTests.cs`, `tests/nextorm.clickhouse.tests/Dialect/ClickHouseDialectTests.cs`.
