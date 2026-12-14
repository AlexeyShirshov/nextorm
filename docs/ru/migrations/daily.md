# Повседневная разработка

Продолжите [быстрый старт](quickstart.md). После каждого изменения модели соберите проект, запустите ту же команду nextorm-migrate, проверьте оба артефакта, примените миграцию к тестовой базе и зафиксируйте изменения. Фабрика должна содержать полный набор моделей: пропуск сущности не означает её игнорирование. При добавлении AuditEntry включите typeof(AuditEntry) в фабрику.

## Примеры

Примеры следуют за одним набором моделей. Фрагменты SQL показывают рендеринг для SQLite; другие
провайдеры отображают ту же разницу схем в своём диалекте.

### Начните с начальной модели

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}
```

Соберите проект Shop из быстрого старта и запустите генератор из каталога проекта (для другого TFM укажите фактический путь к сборке):

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

При пустой истории генерация создаёт версию 1 — начальную миграцию с одним `CREATE TABLE` на
каждую модель плюс соответствующий снимок:

```sql
-- +goose Up
CREATE TABLE "main"."inventory" (
    "quantity" INTEGER NOT NULL
);
```

Инструмент записывает пару как `00001_initial.sql` и `00001_initial.snapshot.json`, проверьте SQL и примените
её через `goose -dir migrations/sqlite sqlite3 inventory.db up`.

### Добавьте сущность

Добавьте класс `AuditEntry` в проект Shop:

```csharp
[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}
```

Обновите `ShopMigrationFactory`, чтобы она возвращала обе модели:

```csharp
public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory), typeof(AuditEntry)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite"));
}
```

Затем выполните:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Следующая генерация добавляет только новую таблицу и не трогает существующую:

```sql
-- +goose Up
CREATE TABLE "main"."audit_log" (
    "stored_number" INTEGER NOT NULL
);
```

Будут созданы `migrations/sqlite/00002_migration.sql` и `snapshots/sqlite/00002_migration.snapshot.json`.

### Добавьте nullable-поле

Добавьте nullable-свойство в существующую модель:

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }

    [Column("remark")]
    public string? Remark { get; set; }
}
```

Оставьте обе модели в фабрике и снова выполните генерацию:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Генерация создаёт добавление через `ALTER TABLE`; заполнение не нужно, потому что существующие
строки читаются как `NULL`:

```sql
-- +goose Up
ALTER TABLE "main"."inventory" ADD COLUMN "remark" TEXT;
```

Будут созданы `migrations/sqlite/00003_migration.sql` и `snapshots/sqlite/00003_migration.snapshot.json`.

Следующие сценарии — независимые альтернативы, каждый начинается со состояния после версии 3 (поле `remark` существует, обе модели входят в фабрику). Не выполняйте их последовательно в одной истории.

### Добавьте обязательное поле в заполненную таблицу

Добавьте обязательное свойство `ReorderLevel` в `Inventory`:

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }

    [Column("remark")]
    public string? Remark { get; set; }

    [Column("reorder_level")]
    public int ReorderLevel { get; set; }

}
```

Оставьте обе модели в фабрике и запустите генерацию:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Генератор завершится с кодом 1 и диагностикой (фрагмент сообщения из реализации):

```text
Cannot add required column "main"."inventory"."reorder_level" without a value for existing rows.
```

SQL и снимок не создаются. Генератор не обращается к базе и не знает, есть ли строки. Для этой простой таблицы без зависимостей создайте вручную `migrations/sqlite/00004_migration.sql`. Сделайте резервную копию и остановите запись. В примере значение для старых строк — 10, без постоянного DEFAULT. SQLite требует перестроения таблицы для такого перехода:

```sql
-- +goose Up
CREATE TABLE "main"."inventory_new" (
    "quantity" INTEGER NOT NULL,
    "remark" TEXT,
    "reorder_level" INTEGER NOT NULL
);
INSERT INTO "main"."inventory_new" ("quantity", "remark", "reorder_level")
    SELECT "quantity", "remark", 10 FROM "main"."inventory";
DROP TABLE "main"."inventory";
ALTER TABLE "main"."inventory_new" RENAME TO "inventory";
```

Примените SQL через Goose и проверьте сохранность строк и новой колонки. Для синхронизации снимка временно направьте фабрику в два новых пустых каталога, сохранив обе модели и прежний маппинг:

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
```

```csharp
public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory), typeof(AuditEntry)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "tmp/migrations/sqlite", "tmp/snapshots/sqlite"));
}
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Скопируйте только `tmp/snapshots/sqlite/00001_initial.snapshot.json` в `snapshots/sqlite/00004_migration.snapshot.json`. Не применяйте временный Initial SQL. Верните исходные каталоги в фабрике и повторите сборку и генерацию: результат — `No schema changes`. Зафиксируйте модель, ручной SQL и новый снимок. Для таблиц с зависимостями см. [подробный сценарий SQLite](model-migrations.md#добавить-обязательную-колонку-в-заполненную-таблицу-sqlite).

### Удалите поле

Уберите свойство `Remark` из `Inventory`:

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}
```

Сохраните обе модели и явно разрешите удаление объектов в фабрике:

```csharp
public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory), typeof(AuditEntry)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite", removeObjects: true));
}
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Сгенерированный SQL:

```sql
-- +goose Up
-- WARNING: data loss: dropping column "main"."inventory"."remark".
ALTER TABLE "main"."inventory" DROP COLUMN "remark";
```

Тул создаёт `migrations/sqlite/00004_migration.sql` и `snapshots/sqlite/00004_migration.snapshot.json`. Удаление необратимо для данных: проверьте предупреждение, зависимости и резервную копию перед применением через Goose. Верните `removeObjects` в `false` после завершения.

### Удалите сущность

Это отдельный пример, который начинается с состояния после миграции версии 3, независимо от примера удаления поля. Удалите сущность `AuditEntry`, добавленную в разделе «Добавьте сущность», из списка моделей фабрики. Ей соответствует таблица `audit_log`. Сам класс можно удалить, если он больше не нужен. Модель `Inventory` оставьте без изменений. В фабрике оставьте только `Inventory` и разрешите удаление объектов:

```csharp
public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite", removeObjects: true));
}
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Сгенерированный SQL:

```sql
-- +goose Up
-- WARNING: data loss: dropping table "main"."audit_log".
DROP TABLE "main"."audit_log";
```

Тул создаёт `migrations/sqlite/00004_migration.sql` и `snapshots/sqlite/00004_migration.snapshot.json`. Удаление необратимо для данных: проверьте предупреждение, зависимости и резервную копию перед применением через Goose. Верните `removeObjects` в `false` после завершения.

### Переименуйте поле

Измените имя отображаемой колонки с `remark` на `memo`, оставив тип свойства прежним:

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }

    [Column("memo")]
    public string? Remark { get; set; }

}
```

Оставьте обе модели и включите `removeObjects: true` в фабрике, как в примере удаления колонки. Запустите генерацию:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Генератор не отличает переименование от удаления с добавлением и выдаёт:

```sql
-- +goose Up
-- WARNING: data loss: dropping column "main"."inventory"."remark".
ALTER TABLE "main"."inventory" DROP COLUMN "remark";
ALTER TABLE "main"."inventory" ADD COLUMN "memo" TEXT;
```

Не применяйте этот SQL, если нужно сохранить данные. Замените его секцию Up на:

```sql
-- +goose Up
ALTER TABLE "main"."inventory" RENAME COLUMN "remark" TO "memo";
```

Оставьте сгенерированный JSON-снимок без изменений: он описывает целевую схему. Проверьте SQL и примените через Goose. Верните `removeObjects` в `false`.

### За пределами добавлений

Чтобы ввести внешний ключ, явно включите его через API провайдера `GenerateWithForeignKey` вместо
`Generate`; см.
[Явное включение внешнего ключа PostgreSQL](model-migrations.md#явное-включение-внешнего-ключа-postgresql).
Для шардированных моделей генерируйте по варианту бакета или используйте общую начальную миграцию
для схем или баз данных бакетов; см.
[Миграция одного бакета PostgreSQL](model-migrations.md#миграция-одного-бакета-postgresql).

---

[← Назад: Быстрый старт](quickstart.md) · [Далее: Существующая база →](existing.md)
