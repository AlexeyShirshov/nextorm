# Daily development

When the model changes, NextORM compares its effective schema with the last snapshot and generates just the next migration. Continue with the Shop project and version 1 from the [quick start](quickstart.md).

After each change, build and run:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll
```

Review the generated migration and snapshot, apply the SQL to your development database with Goose, then commit the model and artifacts together.

## Select the models

For a migration set containing all annotated entities in one or more assemblies, return `MigrationModels.Discover([typeof(Inventory).Assembly])` from your factory. The tool includes classes and interfaces directly marked with `[Table]` or `[SqlTable]`, excluding open generics and abstract classes from automatic discovery. It scans only the assemblies you supply, not every loaded assembly.

An ordinary convention-mapped POCO has no table attribute, so it must be included explicitly to avoid treating DTOs as tables. You can combine discovery with explicit models:

```csharp
MigrationModels.Discover([typeof(Inventory).Assembly], typeof(LegacyItem))
```

Here `LegacyItem` is an existing convention-mapped model. The lists are combined without duplicates. If several modules share an assembly but migrate independently, use explicit lists such as `[typeof(Inventory), typeof(AuditEntry)]` in each factory instead. The model list is the complete target set, not just the models that changed.

Discovery requires preserved reflection metadata; it is not a NativeAOT-safe assembly scan. For runtime metadata initialization without queries, see [Entities and metadata](../getting-started/03-entities-and-metadata.md).

## Add an entity

Add this class to the Shop project:

```csharp
[Table("audit_log")]
public sealed class AuditEntry
{
    [Column("stored_number")]
    public int Number { get; set; }
}
```

The factory from Quick start finds it automatically. With an explicit model list, add `typeof(AuditEntry)` to that list. Build and generate again. Version 2 adds the new table without recreating the inventory table.

## Add a nullable field

Add this property to Inventory:

```csharp
[Column("remark")]
public string? Remark { get; set; }
```

Build and generate. Version 3 adds the column to the existing table; existing rows can have null values.

## Add a required field

Unlike a nullable field, adding a required field to an existing table can require values for existing rows. For example, add this property to Inventory:

```csharp
[Column("reorder_level")]
public int ReorderLevel { get; set; }
```

Build and generate. If the generator refuses the change, it reports the table and column; C# initializers do not define a backfill for existing rows. Write the manual migration yourself and use [snapshot-only generation](model-migrations.md#synchronize-the-snapshot-after-a-manual-migration) to record the new schema. The generator will then use that snapshot for the next change.

The following removal and rename examples are independent alternatives from version 3, not a sequence to execute on the same model.

## Remove fields or entities

To intentionally remove the remark column, delete the Remark property. To remove the audit table, remove AuditEntry from the migration model set (for discovery, delete its model or switch to a suitable explicit selection).

Allow intentional schema removals in the factory:

```csharp
new MigrationToolSettings(MigrationProviderKind.Sqlite,
    "migrations/sqlite", "snapshots/sqlite", removeObjects: true)
```

Build and generate. Inspect any data-loss warnings before applying; deletion cannot be undone by a snapshot. Restore `removeObjects: false` afterward so the generator refuses future unintended removals.

## Rename a field

Changing only a CLR property name while keeping the same physical column name requires no migration. Changing the mapping from `remark` to `memo` changes the schema:

```csharp
[Column("memo")]
public string? Remark { get; set; }
```

NextORM cannot infer rename intent. It may report a removed and added column; with removals enabled it may generate a destructive drop and add. Do not apply that SQL if you want to keep the data. Adjust the migration yourself, keeping its generated target snapshot, or use the [manual migration workflow](model-migrations.md).

---

[← Previous: Quick start](quickstart.md) · [Next: Existing databases →](existing.md)
