# Провайдеры и параметры генерации

Здесь можно выбрать генератор, настроить вывод или уточнить, как обновлять модели после изменения
схемы. [`Nextorm.Scaffold`](https://www.nuget.org/packages/Nextorm.Scaffold) — инструмент .NET
для Linux x64. Версия `1.0.0` требует glibc 2.38 или новее. Инструмент не входит в NuGet-пакет
`nextorm.extensions` с операторами запросов.
Команда инструмента — `dotnet-nextorm scaffold`. Установка и первый запрос описаны в руководстве
[Генерация моделей из существующей базы данных](../getting-started/05-existing-database.md).
Внутренний проект `Nextorm.Scaffolding` находится в
[репозитории `nextorm.extensions`](https://github.com/AlexeyShirshov/nextorm.extensions).

## Создать миграцию SQLite Initial из модели

Для новой базы SQLite вызовите `SqliteInitialMigration.Generate<TEntity>` из
`NextORM.Sqlite` с теми же настройками маппинга `DataContextBuilder`, что и у
приложения. Укажите тип модели явно. Генератор не открывает БД и не требует
предварительного запроса.

```csharp
var initial = SqliteInitialMigration.Generate<InventoryItem>(mappingOptions);
Directory.CreateDirectory("migrations/sqlite");
Directory.CreateDirectory("snapshots/sqlite");
File.WriteAllText("migrations/sqlite/00001_initial.sql", initial.Sql);
File.WriteAllText("snapshots/sqlite/00001_initial.json", initial.Snapshot);
```

Проверьте редактируемый SQL и храните его вместе со снимком в системе контроля
версий. Если измените SQL, убедитесь, что он по-прежнему создаёт схему из снимка.
Установив goose, примените миграцию к новой базе SQLite:

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
```

Используйте генератор только при пустой истории миграций для одной обычной
нешардированной таблицы в схеме `main`. Он не ищет модели, не читает историю,
не создаёт последующие миграции или внешние ключи и не поддерживает другие
провайдеры. Вычисляемые колонки, identity и другие неподдерживаемые варианты
маппинга отклоняются. Откат удаляет таблицу вместе с данными. Этот API не
относится к Scaffold CLI.

## Добавить таблицу и nullable-колонку после Initial

Передайте `SqliteAdditiveMigration.Generate` тот же `DataContextBuilder`, содержимое
последнего снимка набора SQLite и **все** типы целевой схемы. Снимок Initial подходит
напрямую. Ручной SQL без снимка не меняет выбор базы сравнения.

```csharp
var next = SqliteAdditiveMigration.Generate(mappingOptions,
    File.ReadAllText("snapshots/sqlite/00001_initial.json"),
    typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    File.WriteAllText("migrations/sqlite/00003_add_audit.sql", migration.Sql);
    File.WriteAllText("snapshots/sqlite/00003_add_audit.json", migration.Snapshot);
}
```

Выберите новый свободный номер версии в каталоге SQL, не перезаписывайте старые файлы
и примените миграцию через `goose -dir migrations/sqlite sqlite3 inventory.db up`.
При совпадении схем результат `null`: ничего не записывайте. Генератор не читает БД,
не открывает историю сам и не создаёт Down. Поддерживаются только новые обычные
таблицы и nullable-колонки без ключа в существующих таблицах; изменения и удаления
существующих колонок и ключей не поддерживаются.

## Удалить управляемую таблицу или колонку в SQLite

Явно вызовите `SqliteAdditiveMigration.GenerateRemovals` вместо `Generate`, передав
последний снимок и полный список остающихся управляемых моделей. Отсутствие таблицы
или колонки в целевой модели означает удаление. Проверьте отдельное предупреждение
о потере данных перед каждым `DROP` в SQL, сделайте резервную копию и только потом
сохраните новую пару SQL/снимок и примените через goose, как описано выше.

Нужна SQLite 3.35 или новее для `DROP COLUMN`. Поддерживаются обычные таблицы и
неключевые колонки без блокирующих зависимостей. Генератор не проверяет живую БД,
не обрабатывает зависимости, не определяет переименования и не создаёт Down.
Не исключайте из целевого списка управляемые объекты, которые нужно сохранить.

## Вести историю управляемого набора SQLite

Создайте два выделенных каталога одного набора SQLite: для SQL и для снимков.
Передайте их вместе с настройками маппинга и полным списком типов. Пустая история
даёт Initial для всего набора; затем выбирается последний снимок с соответствующим
SQL того же набора. Ручной SQL может не иметь снимка, но занимает номер версии.
Не смешивайте наборы или провайдеры в этих каталогах.

```csharp
var next = SqliteMigrationHistory.Generate(mappingOptions, "migrations/sqlite",
    "snapshots/sqlite", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/sqlite/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/sqlite/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

При `null` не создавайте файлов. Снимки в прежнем формате `<имя>.json` также
читаются, если основа имени совпадает с SQL. Обрабатывайте набор одним процессом:
API не записывает файлы и не блокирует каталог. Проверьте оба файла перед применением
через `goose -dir migrations/sqlite sqlite3 inventory.db up`. Удаления требуют
отдельного вызова с `removeObjects: true` и полным списком оставшихся моделей;
проверьте каждое предупреждение. Нельзя смешивать добавления с удалениями в одном
вызове; ограничения SQLite и зависимости описаны выше. Down не генерируется.

### Явно включить внешний ключ в SQLite Initial

При пустой истории вызовите `SqliteMigrationHistory.GenerateWithForeignKey` с теми же
каталогами и типами обеих моделей. Передайте `SqliteMigrationForeignKey`: имя
ограничения и физические имена зависимой таблицы, её колонки, главной таблицы и
её колонки — в этом порядке. Обе таблицы должны быть обычными управляемыми
таблицами в `main`, а целевая колонка — одноколоночным первичным ключом.
Ограничение попадает в CREATE TABLE и соответствующий снимок. Включите контроль
внешних ключей в подключениях, которые записывают данные.

Обычный `Generate` не добавляет внешний ключ. Возврат к нему сохраняет созданное
ограничение и его описание в снимке. API не меняет ручной SQL и историю.
Для добавления ограничения к существующей колонке перестройте таблицу вручную:
генератор откажется вместо выдачи SQL для замены таблицы.

## Вести историю миграций PostgreSQL

Создайте отдельные каталоги `migrations/postgres` и `snapshots/postgres` для одного
набора. Передайте тот же маппинг, что использует приложение, и все целевые типы.
Пустая история даёт Initial; затем используется последний парный снимок PostgreSQL.
Ручной SQL занимает номер, но не заменяет снимок. При `null` не создавайте файлов.

```csharp
var next = PostgresMigrationHistory.Generate(mappingOptions, "migrations/postgres",
    "snapshots/postgres", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/postgres/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/postgres/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up
```

Используйте выделенную историю и одного писателя. API только читает историю;
проверьте оба артефакта перед применением. Целевые схемы PostgreSQL должны уже
существовать (по умолчанию `public`). Поддерживаются обычные нешардированные таблицы,
новые таблицы и nullable-колонки. Для удалений без блокирующих зависимостей вызовите
отдельно с `removeObjects: true`, передав все остающиеся модели. Прочтите каждое
предупреждение о потере данных и сделайте резервную копию. Down, rename, FK и сложные
изменения не генерируются.

## Вести историю миграций MySQL

Создайте отдельные каталоги `migrations/mysql` и `snapshots/mysql` для одного
набора. Передайте тот же маппинг, что использует приложение, и все целевые типы.
Пустая история даёт Initial; затем используется последний парный снимок MySQL.
Ручной SQL занимает номер, но не заменяет снимок. При `null` не создавайте файлов.

```csharp
var next = MySqlMigrationHistory.Generate(mappingOptions, "migrations/mysql",
    "snapshots/mysql", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/mysql/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/mysql/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up
```

Используйте выделенную историю и одного писателя. API только читает историю;
проверьте оба артефакта перед применением. Укажите в DSN тестовую или целевую БД MySQL; для скриптов с несколькими
операторами включите `multiStatements=true`. Указанные в маппинге базы должны существовать. Поддерживаются обычные нешардированные таблицы,
новые таблицы и nullable-колонки. Для удалений без блокирующих зависимостей вызовите
отдельно с `removeObjects: true`, передав все остающиеся модели. Прочтите каждое
предупреждение о потере данных и сделайте резервную копию. Down, rename и сложные изменения не генерируются. Для явного включения простого FK см.
[Миграции моделей](model-migrations.md#явное-включение-внешнего-ключа-mysql).

## Вести историю миграций MariaDB

Создайте отдельные каталоги `migrations/mariadb` и `snapshots/mariadb` для одного
набора. Передайте тот же маппинг, что использует приложение, и все целевые типы.
Пустая история даёт Initial; затем используется последний парный снимок MariaDB.
Ручной SQL занимает номер, но не заменяет снимок. При `null` не создавайте файлов.

```csharp
var next = MariaDbMigrationHistory.Generate(mappingOptions, "migrations/mariadb",
    "snapshots/mariadb", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/mariadb/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/mariadb/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up
```

Используйте выделенную историю и одного писателя. API только читает историю;
проверьте оба артефакта перед применением. Укажите в DSN тестовую или целевую БД MariaDB; для скриптов с несколькими
операторами включите `multiStatements=true`. Указанные в маппинге базы должны существовать. Поддерживаются обычные нешардированные таблицы,
новые таблицы и nullable-колонки. Для удалений без блокирующих зависимостей вызовите
отдельно с `removeObjects: true`, передав все остающиеся модели. Прочтите каждое
предупреждение о потере данных и сделайте резервную копию. Обычный `Generate` не создаёт Down,
переименования, внешние ключи и сложные изменения. Для отдельного API см.
[Явное включение внешнего ключа MariaDB](model-migrations.md#явное-включение-внешнего-ключа-mariadb).

Для MariaDB используйте драйвер goose `mysql`. Не смешивайте снимки MySQL и MariaDB: у них разные метки провайдера.

## Вести историю миграций SQL Server

Создайте отдельные каталоги `migrations/sqlserver` и `snapshots/sqlserver` для одного
набора. Передайте тот же маппинг, что использует приложение, и все целевые типы.
Пустая история даёт Initial; затем используется последний парный снимок SQL Server.
Ручной SQL занимает номер, но не заменяет снимок. При `null` не создавайте файлов.

```csharp
var next = SqlServerMigrationHistory.Generate(mappingOptions, "migrations/sqlserver",
    "snapshots/sqlserver", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/sqlserver/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/sqlserver/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up
```

Используйте выделенную историю и одного писателя. API только читает историю;
проверьте оба артефакта перед применением. Целевые схемы SQL Server должны уже
существовать (по умолчанию `dbo`). Поддерживаются обычные нешардированные таблицы,
новые таблицы и nullable-колонки. Для удалений без блокирующих зависимостей вызовите
отдельно с `removeObjects: true`, передав все остающиеся модели. Прочтите каждое
предупреждение о потере данных и сделайте резервную копию. Этот вызов не генерирует Down,
переименования, внешние ключи и сложные изменения. Явное включение внешнего ключа
описано в [руководстве по миграциям моделей](model-migrations.md).

Используйте DSN `sqlserver://…?database=…` в `GOOSE_DBSTRING`, настройте TLS для целевого сервера и не храните учётные данные в истории.

## Вести историю миграций ClickHouse

Создайте отдельные каталоги `migrations/clickhouse` и `snapshots/clickhouse` для одного
набора. Передайте тот же маппинг, что использует приложение, и все целевые типы.
Пустая история даёт Initial; затем используется последний парный снимок ClickHouse.
Ручной SQL занимает номер, но не заменяет снимок. При `null` не создавайте файлов.

```csharp
var next = ClickHouseMigrationHistory.Generate(mappingOptions, "migrations/clickhouse",
    "snapshots/clickhouse", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/clickhouse/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/clickhouse/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up
```

Задайте `GOOSE_DBSTRING` как `clickhouse://host:9000/database` с необходимой аутентификацией и TLS, не сохраняя секреты в истории. База должна существовать; без явного имени используется текущая база подключения. Используйте отдельную историю и одного автора. Проверьте SQL и снимок перед применением. Поддерживаются обычные нешардированные таблицы MergeTree, новые таблицы и добавление неключевых колонок. Для удаления без блокирующих зависимостей отдельно передайте `removeObjects: true` и все оставшиеся модели. Проверьте предупреждения о потере данных и сделайте резервную копию. Down, переименования и сложные переходы не генерируются. DDL выполняется без транзакции.

Для обычных миграций используйте `Generate`. Чтобы явно запросить физический внешний ключ, вызовите `GenerateWithForeignKey`, передав `ClickHouseMigrationForeignKey` с именем ограничения и двумя парами физических имён таблицы и колонки. Вызов возвращает `NotSupportedException` с указанием связи как для Initial, так и для колонки из существующей истории миграций. Он не подключается к БД, не создаёт и не меняет SQL или снимки. ClickHouse не поддерживает физическое ограничение ссылочной целостности; NextORM не эмулирует его и не подменяет ключом сортировки или первичным ключом.

## Добавить обязательную колонку в управляемую таблицу

Обычный `Generate` не добавляет обязательную колонку без значения для существующих строк. Для гарантированно пустых таблиц вызовите `GenerateForEmptyTables` у `PostgresMigrationHistory`  , `ClickHouseMigrationHistory`, `SqliteMigrationHistory`, `MySqlMigrationHistory`, `MariaDbMigrationHistory` или `SqlServerMigrationHistory` с теми же каталогами и полным набором моделей. Выходная миграция предупреждает о предусловии: проверьте пустоту и остановите запись до окончания применения goose. Генератор не подключается к БД. Если строки существуют или пустоту гарантировать нельзя, подготовьте ручной SQL: добавьте допускающую NULL колонку, заполните старые строки согласованными значениями и сделайте колонку обязательной. В SQLite для установки ограничения вручную может потребоваться пересоздать таблицу. Не полагайтесь на значения CLR или неявные значения БД.

## Поддерживаемые базы данных

CLI читает метаданные базы и создаёт классы C# с маппингом и `RepositoryContext` поверх
`IDataContext` приложения. Инструмент не генерирует обёртки для хранимых процедур и табличных
функций, не выполняет миграции и не добавляет отслеживание изменений. Набор объектов зависит
от генератора:

| СУБД | `--provider` в CLI | Источник и объекты |
|---|---|---|
| SQLite | `sqlite` | Существующий файл; таблицы, представления и виртуальные таблицы в `main`. Для объявленных внешних ключей генерирует навигации, если связанные таблицы включены в выборку. |
| PostgreSQL | `postgresql` | Подключение к серверу; обычные, секционированные и внешние таблицы, а также обычные и материализованные представления. |
| MySQL | `mysql` | Подключение к серверу; базовые таблицы одной схемы. Для сервера MariaDB используйте `mariadb`. |
| MariaDB | `mariadb` | Подключение к серверу; базовые таблицы и представления одной схемы. |
| SQL Server | `sqlserver` или `mssql` | Подключение к серверу; пользовательские таблицы, представления и внешние таблицы. |
| ClickHouse | Недоступен | [`ClickHouseSchemaGenerator.GenerateFromCatalog`](https://github.com/AlexeyShirshov/nextorm.extensions/blob/main/src/Generators/Nextorm.Contexts.ClickHouse/ClickHouseSchemaGenerator.cs) принимает метаданные таблиц и представлений. Сам генератор не подключается к серверу и не выводит реляционные ключи. |

Если нужно сгенерировать код для одной таблицы или представления MariaDB программно, см.
[`LiveCatalogGenerator.Generate`](https://github.com/AlexeyShirshov/nextorm.extensions/blob/main/src/Generators/Nextorm.Contexts.LiveCatalog/LiveCatalogGenerator.cs).
Каждый генератор поддерживает свой набор SQL-типов. Если тип столбца не поддерживается, генератор
сообщает имя объекта, имя столбца и SQL-тип вместо того, чтобы пропустить столбец.

## Параметры CLI

Следующие параметры задают источник, отбор объектов и выходные файлы:

| Параметр | Назначение |
|---|---|
| `--provider` | Обязательный параметр: провайдер CLI. |
| `--database` | Путь к существующему файлу SQLite. Обязателен для SQLite, остальные провайдеры его отклоняют. |
| `--connection-env` | Имя переменной окружения со строкой подключения. Обязателен для PostgreSQL, MySQL, MariaDB и SQL Server. SQLite его отклоняет. |
| `--schema`, `--exclude-schema` | Включают или исключают схемы. Для MySQL и MariaDB нужна ровно одна включённая схема, которая не исключена. SQLite не принимает фильтры по схемам. |
| `--table`, `--exclude-table` | Включают или исключают объекты по точному имени из БД, без префикса схемы и с учётом регистра. Чтобы выбрать объект в определённой схеме, ограничьте и схему. Исключения имеют приоритет. |
| `--namespace`, `--context`, `--output-dir` | Обязательные параметры: пространство имён C#, имя контекста в PascalCase и выходной каталог. |
| `--models-dir` | Подкаталог моделей внутри `--output-dir`. По умолчанию — `Models`. |
| `--single-file` | Записывает модели и контекст в один файл. Несовместим с `--models-dir`. |
| `--import` | Загружает параметры из JSON-файла. |
| `--force` | Разрешает перезаписать файлы, сгенерированные для того же контекста, и удаляет устаревшие сгенерированные модели из выбранного каталога. |
| `--customize` | Недоступен в опубликованном инструменте Native AOT. В сборках без AOT загружает доверенную `.dll` с одной реализацией `IScaffoldInterceptor` с публичным конструктором без параметров. |

Чтобы строка подключения не попала в команду или конфигурацию в Git, передавайте имя переменной
через `--connection-env`. Используйте учётную запись с правами только на чтение нужных метаданных.

## JSON-конфигурация

Передайте в `--import` путь к JSON-объекту с именами параметров без `--`. Пример выбирает две
таблицы MySQL. Перед запуском задайте переменную окружения `SHOP_DB_CONNECTION`:

```json
{
  "provider": "mysql",
  "connection-env": "SHOP_DB_CONNECTION",
  "schema": ["shop"],
  "table": ["products", "orders"],
  "namespace": "ShopDemo.Data",
  "context": "ShopRepositoryContext",
  "output-dir": "Generated"
}
```

Для одиночных значений приоритет у командной строки. Списки из обоих источников объединяются.
Значение `true` в файле включает флаг `force` или `single-file`. Относительные пути `database`,
`output-dir` и `customize` из файла отсчитываются от каталога файла. Путь `models-dir` отсчитывается
от выходного каталога.

## Повторная генерация

Без `--force` CLI отказывается заменять существующие файлы. С `--force` он проверяет маркер
контекста в первой строке: файл без подходящего маркера не перезаписывается. CLI также удаляет
устаревшие `*.g.cs` с тем же маркером в выбранном каталоге моделей.

Храните написанный вручную код в отдельных файлах. Запросы приложения можно вынести в отдельный
класс или метод расширения. После повторной генерации просмотрите изменения, соберите приложение
и выполните запрос к обновлённой схеме.
