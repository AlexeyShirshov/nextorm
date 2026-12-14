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

Add a second model and pass both types:

```csharp
[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}
```

Update the factory model list to `[typeof(Inventory), typeof(AuditEntry)]`, then run:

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

### Add a required field to a populated table

Add a new required property and run the generator:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

The generator refuses the change, naming the table and column: it will
not invent a default for existing rows. Write a manual migration that adds the column, fills it
with a value you choose, and then enforces `NOT NULL`, and update the model in step. The SQLite
walkthrough is in
[Add a required column to a populated SQLite table](model-migrations.md#add-a-required-column-to-a-populated-sqlite-table);
the other providers follow the same shape with their own SQL.

### Remove a field or an entity

Drop the property from the model — or omit the entity from the model list — and generate with
`removeObjects: true`, passing only the remaining models. For the CLI, set `RemoveObjects: true` in the factory's `MigrationToolSettings`, then run:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

The generated SQL drops the column or
table behind a data-loss warning. Review the warning and back up your data before you save the
pair and apply it.

### Rename a field

Rename the mapped column from `remark` to `memo`. The generator cannot tell a rename from a drop
plus an add, so with `removeObjects: true` it emits both statements with a data-loss warning and
no `RENAME`. After changing the mapping and enabling `RemoveObjects: true` in the factory, run:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

If the change is a rename, replace the drop and add in the SQL file with your
provider's rename statement, add the reverse rename in a Down section if you keep one, and save
the generated snapshot unchanged — it describes the target schema, not the transition. The full
procedure is in [Review an ambiguous column rename](model-migrations.md#review-an-ambiguous-column-rename).

### Beyond additions

To introduce a foreign key, opt in explicitly with the provider's `GenerateWithForeignKey` API
instead of `Generate`; see
[Opt in to a PostgreSQL foreign key](model-migrations.md#opt-in-to-a-postgresql-foreign-key).
For sharded models, generate per bucket variant or share one Initial across bucket schemas or
databases; see [Generate a migration for one PostgreSQL bucket](model-migrations.md#generate-a-migration-for-one-postgresql-bucket).

---

[← Previous: Quick start](quickstart.md) · [Next: Existing databases →](existing.md)
