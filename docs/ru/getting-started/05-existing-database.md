# Сгенерируйте модели из существующей базы данных

Если у вас есть существующая база данных, инструмент Nextorm может сгенерировать по её схеме
классы C# и `RepositoryContext`. В этом примере используется учебная база SQLite: вы создадите
её и выполните запрос через сгенерированный контекст, не подключаясь к базе приложения.
Инструмент читает схему и пишет файлы C#. Он не создаёт базу и не выполняет миграции.

## Перед началом

- Используйте Linux x64 с glibc 2.38 или новее. Опубликованный инструмент — нативная программа.
- Установите .NET 11 SDK и консольную утилиту `sqlite3`.
- Откройте Bash в каталоге, где можно создать `ShopDemo`. Выполняйте все команды из этого каталога.

## Сгенерируйте файлы C#

1. Установите [`Nextorm.Scaffold`](https://www.nuget.org/packages/Nextorm.Scaffold) как глобальный
   инструмент .NET:

   ```bash
   dotnet tool install --global Nextorm.Scaffold
   ```

   Если после установки Bash не находит `dotnet-nextorm`, добавьте `$HOME/.dotnet/tools` в `PATH`.

2. Создайте приложение, которое будет использовать сгенерированные файлы:

   ```bash
   dotnet new console --name ShopDemo --framework net11.0
   ```

3. Добавьте в приложение провайдер SQLite:

   ```bash
   dotnet add ShopDemo/ShopDemo.csproj package nextorm.sqlite --version 1.0.11
   ```

4. Создайте учебную базу с одним товаром:

   ```bash
   sqlite3 ShopDemo/shop.db <<'SQL'
   CREATE TABLE products (
     id INTEGER PRIMARY KEY,
     name TEXT NOT NULL
   );
   INSERT INTO products (id, name) VALUES (1, 'Notebook');
   SQL
   ```

5. Запустите генерацию:

   ```bash
   dotnet-nextorm scaffold --provider sqlite \
     --database ShopDemo/shop.db --output-dir ShopDemo/Generated \
     --namespace ShopDemo.Data --context ShopRepositoryContext
   ```

   Инструмент выведет `Generated 2 file(s)` и путь к результату. В `ShopDemo/Generated`
   появятся `Models/Products.g.cs` с маппингом таблицы и столбцов и
   `ShopRepositoryContext.cs` с репозиторием `Products`.

## Выполните запрос

1. Замените содержимое `ShopDemo/Program.cs` следующим кодом. Провайдер SQLite создаёт
   контекст данных, а сгенерированный `ShopRepositoryContext` использует его для запросов:

   ```csharp
   using Microsoft.Data.Sqlite;
   using NextORM.Core;
   using NextORM.Sqlite;
   using ShopDemo.Data;

   var settings = new SqliteConnectionStringBuilder
   {
       DataSource = args[0],
       Mode = SqliteOpenMode.ReadOnly,
   };
   using var connection = new SqliteConnection(settings.ToString());
   connection.Open();

   var builder = new DataSessionBuilder().UseSqliteSession(connection);
   using var dataSession = builder.CreateDataSession();
   var shop = new ShopRepositoryContext(dataSession);
   Console.WriteLine(await shop.Products.CountAsync(CancellationToken.None));
   ```

2. Запустите приложение. Оно выведет `1` — число строк в таблице `products`:

   ```bash
   dotnet run --project ShopDemo -- "$PWD/ShopDemo/shop.db"
   ```

## Добавьте миграции модели в существующую базу данных

Чтобы развивать существующую базу из изменений C# моделей без повторного применения SQL
создания таблиц, начните историю миграций со снимка baseline вместо начальной SQL-миграции.

1. Установите тул миграций и добавьте пакет design-time API в приложение:

   ```bash
   dotnet tool install --global nextorm.migrations.tool
   dotnet add ShopDemo/ShopDemo.csproj package nextorm.migrations.design
   ```

2. Добавьте design-time фабрику с теми же настройками маппинга и сгенерированной моделью
   (`ShopDemo/ShopMigrationsDesignTime.cs`):

   ```csharp
   using NextORM.Core;
   using ShopDemo.Data;

   public sealed class ShopMigrationsDesignTime : IMigrationDesignTimeFactory
   {
       public MigrationDesignTime CreateMigrationDesignTime() => new(
           new DataSessionBuilder().UseSqliteSession(),
           [typeof(Products)],
           new MigrationToolSettings(
               MigrationProviderKind.Sqlite, "migrations/sqlite", "snapshots/sqlite"));
   }
   ```

3. Соберите проект и создайте baseline-снимок при пустых каталогах миграций и снимков:

   ```bash
   dotnet build ShopDemo
   mkdir -p migrations/sqlite snapshots/sqlite
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll --snapshot-only
   ```

   При единственной подходящей фабрике `--factory` необязателен. Команда записывает только
   `snapshots/sqlite/00000_baseline.snapshot.json`; SQL не создаётся, подключения к базе нет,
   версия goose не регистрируется. Версия 0 в имени файла — локальная метка снимка, а не версия
   goose SQL. До принятия baseline сверьте сгенерированный маппинг с реальной базой данных:
   снимок фиксирует **намеренную схему** и не доказывает эквивалентность базы. Обычная генерация
   для неизменённой модели сообщает `No schema changes`:

   ```bash
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll
   ```

4. Добавьте nullable-свойство `Description` в маппинг `Products` и сгенерируйте первую реальную
   миграцию:

   ```bash
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll
   ```

   Тул запишет `migrations/sqlite/00001_migration.sql` и
   `snapshots/sqlite/00001_migration.snapshot.json`: версия 1 — первый реальный дифф, без файла
   Initial SQL и без заранее зарегистрированной baseline-версии goose. Проверьте SQL и целевой
   снимок, затем примените миграцию через goose:

   ```bash
   goose -dir migrations/sqlite sqlite3 ShopDemo/shop.db up
   ```

   Goose отметит версию 1 в базе данных; существующая таблица `products` и её строка сохранятся,
   а новая nullable-колонка добавится. Следующие поддерживаемые изменения модели продолжатся с
   версии 2 и далее от реальной истории SQL.

Если изменение модели требует ручного SQL (например, обязательная колонка или смена типа),
добавьте следующий ручной SQL-файл goose, обновите маппинг и выполните
`nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll --snapshot-only` (или укажите
`--version <n>`), чтобы записать соответствующий `<sql-stem>.snapshot.json`. Режим не создаёт SQL
и не меняет базу данных; проверьте и ручной SQL, и целевой снимок перед развёртыванием. Тул
никогда не запускает goose и не проверяет схему базы данных.

## Что дальше

- Чтобы выбрать таблицы или обновить модель после изменения схемы, см.
  [Провайдеры и параметры генерации](../advanced/schema-scaffolding.md).
- Чтобы использовать общие запросы в нескольких сервисах, см.
  [Репозитории и контекст приложения](../guide/37-repositories.md).
