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

Добавьте вторую модель и передайте оба типа:

```csharp
[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}
```

Обновите список моделей фабрики до `[typeof(Inventory), typeof(AuditEntry)]`, затем выполните:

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

### Добавьте обязательное поле в заполненную таблицу

Добавьте новое обязательное свойство и запустите генератор:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Генератор отклонит изменение, назвав таблицу и колонку:
значение по умолчанию для существующих строк он не выдумывает. Напишите ручную миграцию, которая добавляет колонку, заполняет её выбранным вами
значением и затем устанавливает `NOT NULL`, и обновите модель в том же шаге. Пошагово для SQLite
это разобрано в
[Добавить обязательную колонку в заполненную таблицу SQLite](model-migrations.md#добавить-обязательную-колонку-в-заполненную-таблицу-sqlite);
у остальных провайдеров форма та же, свой SQL.

### Удалите поле или сущность

Уберите свойство из модели — или не передавайте сущность в списке моделей — и сгенерируйте с
`removeObjects: true`, передав только оставшиеся модели. В CLI включите `RemoveObjects: true` в `MigrationToolSettings` фабрики, затем выполните:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Сгенерированный SQL удаляет колонку или
таблицу под предупреждением о потере данных. Проверьте предупреждение и сделайте резервную копию
данных, прежде чем сохранять пару и применять её.

### Переименуйте поле

Переименуйте отображаемую колонку с `remark` в `memo`. Генератор не может отличить переименование
от удаления с добавлением, поэтому с `removeObjects: true` он выдаёт оба оператора с
предупреждением о потере данных и без `RENAME`. После изменения маппинга и включения `RemoveObjects: true` в фабрике выполните:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Если изменение — переименование, замените удаление
и добавление в SQL-файле оператором переименования вашего провайдера, добавьте обратное
переименование в секцию Down, если вы её ведёте, и сохраните сгенерированный снимок без правок:
он описывает целевую схему, а не переход к ней. Полная процедура —
в разделе [Проверьте неоднозначное переименование колонки](model-migrations.md#проверьте-неоднозначное-переименование-колонки).

### За пределами добавлений

Чтобы ввести внешний ключ, явно включите его через API провайдера `GenerateWithForeignKey` вместо
`Generate`; см.
[Явное включение внешнего ключа PostgreSQL](model-migrations.md#явное-включение-внешнего-ключа-postgresql).
Для шардированных моделей генерируйте по варианту бакета или используйте общую начальную миграцию
для схем или баз данных бакетов; см.
[Миграция одного бакета PostgreSQL](model-migrations.md#миграция-одного-бакета-postgresql).

---

[← Назад: Быстрый старт](quickstart.md) · [Далее: Существующая база →](existing.md)
