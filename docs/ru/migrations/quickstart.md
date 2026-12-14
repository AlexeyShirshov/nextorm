# Быстрый старт: новая база

Начните с пустой тестовой SQLite-базы и модели складских остатков. Сервер БД не понадобится. Установите .NET SDK, совместимый с релизом, и [goose](https://github.com/pressly/goose). Команды выполняйте из каталога проекта. Используйте согласованные версии пакетов и инструмента.

```shell
dotnet new console -n Shop
cd Shop
dotnet add package nextorm.sqlite
dotnet add package nextorm.migrations.design
dotnet tool install --global nextorm.migrations.tool
```

Добавьте файл Models.cs (оставьте Program.cs из шаблона). Включите nullable reference types в проекте.

Создайте публичный неабстрактный класс, реализующий `IMigrationDesignTimeFactory`, с публичным конструктором без параметров (в этом примере достаточно неявного конструктора). Имя класса и пространство имён выбираете вы: `ShopMigrationFactory` и `Shop` ниже — лишь пример, NextORM не требует именно таких имён. Инструмент загружает тип, указанный в параметре `--factory`, и вызывает `CreateMigrationDesignTime()`, чтобы получить настройки.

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
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite"));
}
```

Соберите проект и подставьте фактический каталог целевой платформы из вывода сборки вместо TFM.

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/TFM/Shop.dll --factory Shop.ShopMigrationFactory
```

Проверьте Initial SQL и соответствующий снимок в указанных каталогах. Выполните:

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
goose -dir migrations/sqlite sqlite3 inventory.db status
nextorm-migrate --assembly bin/Debug/TFM/Shop.dll --factory Shop.ShopMigrationFactory --check
```

Последняя команда должна вернуть 0. Она проверяет снимок, а не inventory.db. Реальную схему проверьте отдельно клиентом SQLite. Зафиксируйте модель, фабрику, SQL и снимок, но не тестовую базу. Далее — [повседневная разработка](daily.md).

## Настройка инструмента и другие провайдеры


Используйте dotnet-тул `nextorm-migrate`, чтобы генерировать следующую миграцию, не написав
программу в своём проекте. Генераторы провайдеров — это API библиотек: они возвращают SQL и снимок
в памяти, а файлы записывает ваш код. Каждый проект в итоге повторяет одну и ту же небольшую
программу — вызвать `Generate`, обработать неизменённый случай, создать каталоги и записать
версионированную пару. Тул заменяет эту программу: он загружает design-time фабрику из собранной
сборки приложения, вызывает генератор провайдера с настройками маппинга вашего приложения и сам
записывает пару.

Тул не применяет миграции и не подключается к базе данных. Сгенерированный SQL по-прежнему
проверяете вы и применяете его через goose, как описано в архитектуре выше.

### Зачем нужен тул

- **Одна настройка вместо программы в каждом проекте.** Без тула каждый проект носит консольную
  программу (или сниппет `dotnet run`), которая дублирует создание каталогов, именование версий и
  запись пары под своего провайдера.
- **Ваши настоящие настройки маппинга.** Универсальный тул не может восстановить ваш
  `DataContextBuilder` — fluent-маппинги, конвертеры, конвенции именования и топология шардинга
  живут в вашем коде. Паттерн фабрики закрывает этот разрыв: сборка приложения передаёт те же
  настройки, что использует контекст данных, поэтому сгенерированный DDL не может молча разойтись
  с рантайм-маппингом.
- **Контроль дрейфа в CI.** `--check` генерирует в памяти, ничего не записывает и завершается
  с кодом 2, когда модель отличается от последнего снимка. CI падает, если кто-то изменил модели,
  но не зафиксировал сгенерированную пару миграции.

### Установите тул

Установите тул глобально:

```shell
dotnet tool install --global nextorm.migrations.tool
```

Используйте версию тула той же линейки релизов, что и пакеты провайдеров. Для обновления позже
выполните:

```shell
dotnet tool update --global nextorm.migrations.tool
```

### Добавьте design-time фабрику

Подключите пакет design-time API с `PrivateAssets=all`, чтобы он не попадал в рантайм-приложение:

```xml
<PackageReference Include="nextorm.migrations.design" PrivateAssets="all" />
```

Реализуйте `IMigrationDesignTimeFactory` в проекте, которому принадлежат модели. Дайте публичной неабстрактной фабрике произвольное имя и публичный конструктор без параметров. Она возвращает настройки маппинга, полный список целевых моделей и настройки провайдера. Например, фабрику для PostgreSQL можно назвать `PostgresMigrationFactory` в пространстве имён `YourApp`:

```csharp
using NextORM.Core;
using NextORM.Postgres;

namespace YourApp;

public sealed class PostgresMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        MakeOptions(),
        [typeof(Order), typeof(Customer)],
        new MigrationToolSettings(
            MigrationProviderKind.Postgres, "migrations/postgres", "snapshots/postgres"));

    private static DataContextBuilder MakeOptions() => new DataContextBuilder().UsePostgres();
}
```

Соберите проект, чтобы тул мог загрузить результирующую сборку. Относительные каталоги в
настройках разрешаются от рабочего каталога, в котором вы запускаете тул.

### Запустите тул

Запустите тул против собранной сборки приложения:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.PostgresMigrationFactory
```

Следующие параметры управляют запуском:

| Параметр | Значение |
|---|---|
| `--assembly <path>` | Собранная сборка, содержащая тип фабрики. Обязателен. |
| `--factory <type>` | Точное полное имя выбранного вами типа фабрики, включая пространство имён, если оно объявлено (например, `Shop.ShopMigrationFactory`). Обязателен. |
| `--check` | Ничего не записывать; завершиться с кодом 2, когда ожидаются изменения схемы. |
| `--help` | Напечатать строку использования. |

Тул завершает работу в следующем порядке:

1. Загружает сборку и разрешает её зависимости рядом с ней.
2. Создаёт экземпляр фабрики и читает design-time настройки.
3. Создаёт каталоги миграций и снимков, если их нет.
4. Вызывает генератор провайдера, выбранного в настройках, с удалениями, когда установлен
   `RemoveObjects`.
5. Записывает пару как `00001_initial.sql` + `00001_initial.snapshot.json` для версии 1 или
   `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json` для следующих версий — либо сообщает
   `No schema changes` и ничего не записывает, когда модель совпадает с последним снимком.

Коды возврата позволяют скриптам различать исходы:

| Код возврата | Значение |
|---|---|
| 0 | Пара миграции записана либо модель совпадает с последним снимком. |
| 1 | Запуск завершился ошибкой: неверные аргументы, отсутствующие сборка или фабрика, либо диагностика генератора. Прочитайте сообщение в stderr, прежде чем повторять. |
| 2 | Только `--check`: ожидаются изменения схемы, файлы не записывались. |

В CI запускайте проверку после сборки приложения, чтобы изменение модели без зафиксированной
миграции проваливало сборку:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.PostgresMigrationFactory --check
```

### Применяйте миграцию через goose

Тул записывает файлы; применяет их goose. Выполните команду для вашего провайдера из каталога решения:

| Провайдер | Команда |
|---|---|
| SQLite | `goose -dir migrations/sqlite sqlite3 inventory.db up` |
| PostgreSQL | `goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up` |
| MySQL | `goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up` |
| MariaDB | `goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up` |
| SQL Server | `goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up` |
| ClickHouse | `goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up` |

Для SQL Server задайте `GOOSE_DBSTRING` как DSN `sqlserver://…?database=…` с настройками TLS вашего
сервера; для ClickHouse — как `clickhouse://host:9000/database`, и сначала создайте базу данных.
Учётные данные не храните в истории миграций.

### Учитывайте ограничения

Тул вызывает обычный `Generate` для провайдера из своих настроек, включая удаления, когда фабрика
устанавливает `RemoveObjects: true`. Специализированные точки входа генераторов он не предоставляет:
варианты бакетов и общие начальные миграции бакетов, явное включение внешних ключей и генерация
для пустых таблиц по-прежнему вызывают API провайдеров из вашего кода. Полную консольную
программу и эти рабочие процессы см. в разделе
[Напишите собственную программу генерации](model-migrations.md#напишите-собственную-программу-генерации)
на странице «Продвинутые сценарии миграций».

Тул загружает собранную сборку; проект за вас он не собирает. Сначала соберите, затем запустите
тул и проверьте сгенерированный SQL, прежде чем фиксировать пару и применять её через goose.


