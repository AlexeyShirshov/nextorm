# Быстрый старт: новая база

Создайте схему новой базы из C#-моделей. NextORM генерирует SQL и JSON-снимок, Goose применяет SQL. Для примера используем SQLite, чтобы не настраивать сервер базы данных.

Установите .NET 11 SDK и [Goose](https://github.com/pressly/goose). Используйте согласованные версии пакетов и инструмента NextORM 1.1.7 или новее.

```shell
dotnet new console -n Shop
cd Shop
dotnet add package nextorm.sqlite
dotnet add package nextorm.migrations.design
dotnet tool install --global nextorm.migrations.tool
```

Если инструмент уже установлен, обновите его командой `dotnet tool update --global nextorm.migrations.tool`. В PackageReference пакета design в проекте задайте `PrivateAssets="all"`, чтобы зависимость не передавалась транзитивно.

## Опишите модель и маппинг

Добавьте файл Models.cs. Оставьте шаблонный Program.cs и включённые nullable reference types.

Design-time фабрика сообщает инструменту, какой провайдер, маппинг, модели и каталоги истории использовать. В реальном приложении переиспользуйте конфигурацию маппинга вашего контекста. Фабрике не нужно подключаться к базе.

```csharp
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Sqlite;

namespace Shop;

[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}

public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataSessionBuilder().UseSqliteSession(),
        MigrationModels.InitializeFromMetadata([typeof(Inventory).Assembly]),
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite"));
}
```

`MigrationModels.InitializeFromMetadata` сначала инициализирует метаданные аннотированных сущностей в указанной сборке, а затем возвращает всё, что опубликовано в метаданных: при добавлении новой такой модели (или при предварительной fluent-регистрации) менять фабрику не нужно. См. [выбор моделей](daily.md#выбор-моделей) о варианте `Discover`, явных списках и сущностях без атрибутов.

## Сгенерируйте миграцию

Из каталога проекта Shop выполните:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll
```

Если путь к собранной DLL отличается, укажите фактический путь. Инструмент автоматически выбирает единственную подходящую фабрику в этой сборке и записывает `migrations/sqlite/00001_initial.sql` и `snapshots/sqlite/00001_initial.snapshot.json`. Проверьте полученные файлы.

Чтобы выяснить, нужна ли миграция, не создавая файлов, выполните:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --dry-run
```

Код 0 означает совпадение модели и снимка, 2 — необходимость генерации миграции, 1 — ошибку. В обычном режиме dry-run может создать каталоги, но не записывает SQL и снимки. Проверки реальной базы он не выполняет.

## Примените и проверьте миграцию

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
goose -dir migrations/sqlite sqlite3 inventory.db status
```

Goose status показывает применённые версии. Откройте базу в SQLite-клиенте и убедитесь, что таблица inventory содержит обязательную колонку quantity. Сохраните в Git C#-модель, фабрику и файлы миграций, но не тестовую базу.

## Выберите фабрику

Имя и пространство имён фабрики произвольны. Автоматический поиск выполняется только в DLL, указанной через `--assembly`, без просмотра зависимых сборок. Подходят публичные неабстрактные классы без открытых параметров типа, реализующие `IMigrationDesignTimeFactory` и имеющие публичный конструктор без параметров. При наличии нескольких инструмент выводит их полные имена и завершает работу с кодом 1. Укажите нужную:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Для независимых баз или модулей используйте отдельные фабрики и каталоги. Относительные пути отсчитываются от рабочего каталога.

| Параметр | Назначение |
|---|---|
| `--assembly <path>` | Собранная DLL приложения. Обязателен. |
| `--factory <type>` | Полное имя фабрики. Необязателен; нужен для выбора при наличии нескольких фабрик. |
| `--dry-run` | Выполнить генерацию без записи SQL и снимков. |
| `--snapshot-only [--version <n>]` | Записать снимок для ручной миграции или начать историю существующей базы. См. [Сложные сценарии](model-migrations.md) и [Существующая база](existing.md). |
| `--bucket <id>`, `--bucket-mode <mode>`, `--global-migration-directory <dir>` | Выбрать режим шардированной миграции. См. [Провайдеры и шардинг](providers.md). |
| `--help` | Показать поддерживаемые параметры. |

## Применение миграций с другими провайдерами

Тул записывает файлы; применяет их goose. Выполните команду для вашего провайдера из того же рабочего каталога:

| Провайдер | Команда |
|---|---|
| SQLite | `goose -dir migrations/sqlite sqlite3 inventory.db up` |
| PostgreSQL | `goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up` |
| MySQL | `goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up` |
| MariaDB | `goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up` |
| SQL Server | `goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up` |
| ClickHouse | `goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up` |
| libSQL | Применяйте проверенный SQL внешним процессом к прямому эндпоинту libSQL (например, Goose с драйвером и DSN вашего эндпоинта); сама генерация остаётся офлайновой. См. [Провайдеры и шардинг](providers.md). |

Для SQL Server задайте `GOOSE_DBSTRING` как DSN `sqlserver://…?database=…` с настройками TLS вашего
сервера; для ClickHouse — как `clickhouse://host:9000/database`, и сначала создайте базу данных.
Учётные данные не храните в истории миграций.

Инструмент поддерживает обычные и [шардированные миграции](providers.md). Явная генерация внешних ключей и переходы для заведомо пустых таблиц по-прежнему требуют собственной программы на C# — см. [Сложные сценарии](model-migrations.md#напишите-собственную-программу-генерации).

## Фичи в этом гайде

Коды ведут к описаниям и отметкам поддержки для каждого провайдера.

| Код | Фича |
| --- | --- |
| [`PIN-004`](../features/index.md#pin-004) | CLI модельных миграций `nextorm-migrate` |

---

[← Назад: Обзор](index.md) · [Далее: Повседневная разработка →](daily.md)
