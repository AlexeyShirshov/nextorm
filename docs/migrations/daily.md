# Daily development

Continue the [quick start](quickstart.md). After every model change, build the project, run the same nextorm-migrate command, inspect both artifacts, apply to a disposable development database, then commit. Keep the entire model list in the factory: omitting an entity is not the same as ignoring it. When adding AuditEntry, add typeof(AuditEntry) to the factory.

## Examples

The examples follow one model set. SQL fragments show the SQLite rendering; other providers render
the same schema difference in their own dialect.

### Start from an initial model

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}
```

Build the Shop project from the quick start and run the generator from the project directory (use the actual assembly path if the TFM differs):

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

With an empty history, generation produces version 1 — an Initial migration with one
`CREATE TABLE` per model, plus the matching snapshot:

```sql
-- +goose Up
CREATE TABLE "main"."inventory" (
    "quantity" INTEGER NOT NULL
);
```

The tool writes the pair as `00001_initial.sql` and `00001_initial.snapshot.json`, review the SQL, and apply
it with `goose -dir migrations/sqlite sqlite3 inventory.db up`.

### Add an entity

Add the `AuditEntry` class to the Shop project:

```csharp
[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}
```

Update `ShopMigrationFactory` to return both model types:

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

Then run:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

The next generation adds only the new table and leaves the existing one untouched:

```sql
-- +goose Up
CREATE TABLE "main"."audit_log" (
    "stored_number" INTEGER NOT NULL
);
```

The tool creates `migrations/sqlite/00002_migration.sql` and `snapshots/sqlite/00002_migration.snapshot.json`.

### Add a nullable field

Add a nullable property to an existing model:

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

Keep both models in the factory and run generation again:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Generation produces an `ALTER TABLE` addition; no backfill is needed because existing rows read
as `NULL`:

```sql
-- +goose Up
ALTER TABLE "main"."inventory" ADD COLUMN "remark" TEXT;
```

The tool creates `migrations/sqlite/00003_migration.sql` and `snapshots/sqlite/00003_migration.snapshot.json`.

The following scenarios are independent alternatives, each starting from the state after version 3 (`remark` exists and both models are in the factory). Do not run them sequentially in one history.

### Add a required field to a populated table

Add a required `ReorderLevel` property to `Inventory`:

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

Keep both models in the factory and run generation:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

The generator exits with code 1 and a diagnostic (excerpt from the implementation):

```text
Cannot add required column "main"."inventory"."reorder_level" without a value for existing rows.
```

No SQL or snapshot is written. The generator does not connect to the database and cannot know whether rows exist. For this simple table without dependencies, manually create `migrations/sqlite/00004_migration.sql`. Back up the database and pause writes. This example chooses 10 for existing rows, with no permanent DEFAULT. SQLite requires a table rebuild for this transition:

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

Apply the SQL through Goose and verify that rows and the new column are correct. To synchronize the snapshot, temporarily point the factory at two new empty directories, retaining both models and the same mapping:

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

Copy only `tmp/snapshots/sqlite/00001_initial.snapshot.json` to `snapshots/sqlite/00004_migration.snapshot.json`. Do not apply the temporary Initial SQL. Restore the original factory directories and repeat build and generation: the result is `No schema changes`. Commit the model, manual SQL and new snapshot. For tables with dependencies see the [SQLite walkthrough](model-migrations.md#add-a-required-column-to-a-populated-sqlite-table).

### Remove a field

Remove the `Remark` property from `Inventory`:

```csharp
[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}
```

Keep both models and explicitly enable object removal in the factory:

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

Generated SQL:

```sql
-- +goose Up
-- WARNING: data loss: dropping column "main"."inventory"."remark".
ALTER TABLE "main"."inventory" DROP COLUMN "remark";
```

The tool writes `migrations/sqlite/00004_migration.sql` and `snapshots/sqlite/00004_migration.snapshot.json`. Deletion destroys data: review the warning, dependencies and backup before applying through Goose. Restore `removeObjects` to `false` afterwards.

### Remove an entity

This is a separate example starting from the state after migration version 3, independently of the field-removal example. Remove `AuditEntry`, introduced in the “Add an entity” section, from the factory model list. It maps to the `audit_log` table. You can delete the class itself if it is no longer needed. Leave `Inventory` unchanged. Keep only `Inventory` in the factory and enable object removal:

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

Generated SQL:

```sql
-- +goose Up
-- WARNING: data loss: dropping table "main"."audit_log".
DROP TABLE "main"."audit_log";
```

The tool writes `migrations/sqlite/00004_migration.sql` and `snapshots/sqlite/00004_migration.snapshot.json`. Deletion destroys data: review the warning, dependencies and backup before applying through Goose. Restore `removeObjects` to `false` afterwards.

### Rename a field

Change the mapped column name from `remark` to `memo`, keeping the property type unchanged:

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

Keep both models and set `removeObjects: true` in the factory as in the drop-column example. Run generation:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

The generator cannot distinguish a rename from a drop plus an add and produces:

```sql
-- +goose Up
-- WARNING: data loss: dropping column "main"."inventory"."remark".
ALTER TABLE "main"."inventory" DROP COLUMN "remark";
ALTER TABLE "main"."inventory" ADD COLUMN "memo" TEXT;
```

Do not apply this SQL if you need to preserve data. Replace its Up section with:

```sql
-- +goose Up
ALTER TABLE "main"."inventory" RENAME COLUMN "remark" TO "memo";
```

Keep the generated JSON snapshot unchanged: it describes the target schema. Review the SQL and apply through Goose. Restore `removeObjects` to `false`.

### Beyond additions

To introduce a foreign key, opt in explicitly with the provider's `GenerateWithForeignKey` API
instead of `Generate`; see
[Opt in to a PostgreSQL foreign key](model-migrations.md#opt-in-to-a-postgresql-foreign-key).
For sharded models, generate per bucket variant or share one Initial across bucket schemas or
databases; see [Generate a migration for one PostgreSQL bucket](model-migrations.md#generate-a-migration-for-one-postgresql-bucket).

---

[← Previous: Quick start](quickstart.md) · [Next: Existing databases →](existing.md)
