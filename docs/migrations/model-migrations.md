# Advanced migration scenarios

Some C# model changes need information NextORM cannot infer from a model, such as the values of existing rows. Use a manual migration in these cases, but keep generating the target schema snapshot from C#.

## Automatic generation limitations

| C# model or mapping change | Generator behavior |
|---|---|
| Add an entity or nullable property | Generates a migration for supported models. |
| Add a required property to an existing table | May refuse because it cannot choose values for existing rows. |
| Change a property's storage type or tighten nullability | May require a manual migration; the generator cannot inspect or convert existing values. |
| Rename a mapped column or table | PostgreSQL ordinary migrations can preserve a mapped column rename when you mark its exact previous name with `RenameFromAttribute`. Table renames and unmarked renames are not inferred. |
| Add a foreign key | Explicit foreign-key generation is available from a custom C# program, not through the CLI. |
| Sharded models | Use the supported [sharded CLI modes](providers.md). |

Mapping attributes, fluent configuration, nullability, keys and converters determine the effective schema. For example, a converter can make a numeric CLR property use a text storage type. If the effective schema has not changed, there is no new migration. Do not enable object removal just to bypass a diagnostic.

## Synchronize the snapshot after a manual migration

If the automatic generator cannot create a transition, write the required SQL separately and use `--snapshot-only` to record the target mapping without generating SQL. For example, if the latest migration is version 3:

1. Add your own migration file `00004_add_reorder_level.sql` in the existing migration directory.
2. Update the C# model and mapping to describe the new schema. Keep the same factory, model set and directories.
3. Build and run:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --snapshot-only
```

The tool writes `00004_add_reorder_level.snapshot.json` in the configured snapshot directory. It derives the filename from the unpaired SQL file at the top of history, and neither rewrites the SQL nor earlier snapshots. If necessary, select the positive SQL version explicitly:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --snapshot-only --version 4
```

The target must be the unique unpaired top SQL migration in a valid managed history. An existing snapshot, duplicate version, orphan snapshot, missing target or ambiguous history is an error. Ordinary `--snapshot-only` cannot be combined with `--dry-run`; `--version` is only for ordinary snapshot-only generation.

Run ordinary generation against the same history to confirm that the model matches its snapshot. Review the manual migration and snapshot before applying SQL with Goose. The snapshot records the intended target schema, not whether SQL was applied or whether the actual database matches it. Data-only SQL migrations do not need snapshots.

For an existing database with no NextORM migration history, the same switch creates a [baseline snapshot](existing.md). For a single sharded bucket, use [variant mode](providers.md).

## Renaming objects

For an ordinary PostgreSQL migration, mark the new mapped property with `RenameFromAttribute` and keep its current physical name in `ColumnAttribute`. The generator emits `ALTER TABLE ... RENAME COLUMN` only when the matching prior snapshot contains the declared old column and its storage shape is compatible. It does not infer renames from similar names, CLR members, types, or table structure.

```csharp
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;

public sealed class Message
{
    [Column("memo")]
    [RenameFrom("remark")]
    public string? Memo { get; set; }
}
```

Use the hint for the migration that changes the physical column from `remark` to `memo`. Keep the same schema and table, and do not combine this rename with another schema change in that generated migration. Review and apply the generated SQL through your normal Goose workflow, then store its target snapshot with the migration. The snapshot records the hint so a later generation does not repeat the rename; a fresh Initial migration creates only the current column name.

`RenameFromAttribute` is a migration hint, not a query-mapping override. The default behavior without the hint remains unchanged. A missing, conflicting, or incompatible old column produces a diagnostic rather than a drop/add substitution. This path covers PostgreSQL ordinary migration generation; it does not add table renames or guarantee preservation of every database dependency.

## Write your own generator program instead

Use the CLI for ordinary and sharded migrations. Write a console program if your build or deployment pipeline needs to handle the generated artifacts itself, or if you need explicit foreign-key or empty-table generation that the CLI does not expose.

Create a console project, reference the `nextorm.postgres` provider and the project containing your existing Order and Customer models. In Program.cs, reuse the application's mapping options and complete model set. This is an example for ordinary generation; use the provider entry point appropriate to your requirements.

```csharp
using NextORM.Core;
using NextORM.Postgres;

var options = new DataContextBuilder().UsePostgres();
var models = new[] { typeof(Order), typeof(Customer) };
var removeObjects = args.Contains("--remove-objects");
const string migrations = "migrations/postgres";
const string snapshots = "snapshots/postgres";
Directory.CreateDirectory(migrations);
Directory.CreateDirectory(snapshots);

var next = PostgresMigrationHistory.Generate(
    options, migrations, snapshots, removeObjects, models);

if (next is null)
{
    Console.WriteLine("No schema changes.");
    return;
}

var (version, sql, snapshot) = next.Value;
var hasBaseline = File.Exists(Path.Combine(snapshots, "00000_baseline.snapshot.json"));
var stem = version == 1 && !hasBaseline ? "00001_initial" : $"{version:D5}_migration";
File.WriteAllText(Path.Combine(migrations, stem + ".sql"), sql);
File.WriteAllText(Path.Combine(snapshots, stem + ".snapshot.json"), snapshot);
Console.WriteLine($"Generated version {version}: review the SQL, then apply it with goose.");
```

This program generates the next pair and stores it in your chosen directories. Run it with `dotnet run`; use `dotnet run -- --remove-objects` for an intentional removal. Review the SQL before applying it. Keep one writer per history.

If all annotated models belong to a single migration set, you can use `MigrationModels.InitializeFromMetadata` (or `MigrationModels.Discover`) from `nextorm.migrations.design` instead of the explicit model list, just as in [Daily development](daily.md#select-the-models).

---

[← Previous: Existing databases](existing.md) · [Next: Team workflow and CI/CD →](deployment.md)
