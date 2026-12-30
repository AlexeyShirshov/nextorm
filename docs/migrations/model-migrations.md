# Advanced migration scenarios

Some C# model changes need information NextORM cannot infer from a model, such as the values of existing rows. Use a manual migration in these cases, but keep generating the target schema snapshot from C#.

## Automatic generation limitations

| C# model or mapping change | Generator behavior |
|---|---|
| Add an entity or nullable property | Generates a migration for supported models. |
| Add a required property to an existing table | May refuse because it cannot choose values for existing rows. |
| Change a property's storage type or tighten nullability | May require a manual migration; the generator cannot inspect or convert existing values. |
| Rename a mapped column or table | Use `RenameFromAttribute` on the property or entity in ordinary migrations. The generator does not infer renames. See the provider limits in this guide. |
| Add a foreign key | Explicit foreign-key generation is available from a custom C# program, not through the CLI. |
| Sharded models | Use the supported [sharded CLI modes](providers.md). |

Mapping attributes, fluent configuration, nullability, keys and converters determine the effective schema. For example, a converter can make a numeric CLR property use a text storage type. If the effective schema has not changed, there is no new migration. Do not enable object removal just to bypass a diagnostic.

## libSQL ordinary migrations

Select `MigrationProviderKind.LibSql` in the design-time factory for ordinary libSQL migrations. Generation is offline: the tool writes goose SQL and a snapshot tagged `"Provider":"libsql"` and never connects to a database; apply the SQL externally (for example with Goose) against a direct libSQL endpoint. libSQL SQL names tables without a `"main".` qualifier, and generation refuses SQL forms sqld does not admit (temporary tables or views, `ATTACH`, index DDL) instead of reporting success. Removal and rename migrations are refused for libSQL, including when `RemoveObjects` is set: write those migrations manually. Sharded bucket modes do not support libSQL and refuse the provider. Generated history migrations are forward-only (Up); write any Down SQL manually.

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

`RenameFromAttribute` is a migration hint, not a query-mapping override. The default behavior without the hint remains unchanged. A missing, conflicting, or incompatible old column produces a diagnostic rather than a drop/add substitution. This path covers PostgreSQL ordinary migration generation and does not guarantee preservation of every database dependency.

## Rename a mapped PostgreSQL table

Put `RenameFromAttribute` on the target entity and map it to the new physical name. Use the exact former table name, without the schema. The CLR entity name may change at the same time. For example, if `old_orders` has an integer `id` key, preserve that mapping:

```csharp
[SqlTable("archived_orders")]
[RenameFrom("old_orders")]
public sealed class ArchivedOrder
{
    [System.ComponentModel.DataAnnotations.Key]
    [System.ComponentModel.DataAnnotations.Schema.Column("id")]
    public int Id { get; set; }
}
```

Generate one ordinary migration with the table in the same schema and its column mappings unchanged. The generator reads the prior snapshot and emits `ALTER TABLE ... RENAME TO`, which keeps existing rows and ordinary indexes. It does not rename the indexes themselves. Missing sources, competing mappings, or an occupied target in the prior snapshot are rejected, not replaced with drop and create operations. Moving schemas, combining this rename with other changes, and renaming a table with snapshot-managed foreign keys are not supported by this path. Check the live schema and dependencies before applying.

Review and apply the generated migration once, and save its target snapshot alongside it. A new Initial migration creates the table under its current name. In either case the saved hint does not repeat the rename when you generate a later migration; it does not make the previously generated SQL safe to reapply.

## Rename on SQLite, SQL Server, MySQL, MariaDB, and ClickHouse

In ordinary migrations, use the same property hint for a column or entity hint for a table. Use the exact former physical name in the same schema or database. These providers generate native rename operations and can combine them with changes that their ordinary generator already supports. Keep a renamed column's storage type, nullability, and key participation unchanged. ClickHouse cannot rename a sorting-key or nested column through this path.

Use the generated SQL with a database version that supports the emitted rename syntax. Before applying it, check external dependencies such as views, triggers, and application SQL; the generator does not rewrite those definitions. Removal and mixed bucket migrations do not apply explicit renames. A saved target snapshot records the hint so it does not produce another rename during generation. A new Initial migration creates the current names directly. These rules do not make the generated SQL safe to apply twice.

## Repeat-safe nullable column additions on PostgreSQL (opt-in)

By default, generation emits unconditional SQL and applying the same migration twice fails on the existing object. For one specific case you can opt in to repeat-safe generation: set `Idempotent = true` on `MigrationToolSettings` in your design-time factory (ordinary mode), or call `PostgresMigrationHistory.GenerateIdempotent` from your own generator program.

The generated statement for adding an ordinary nullable column to an existing PostgreSQL table checks the current definition in the database catalog before acting:

- the column is absent: it is added with the required type and nullability, and existing rows are preserved;
- the column already exists with a compatible definition (same canonical type including any type modifier, nullable, no default, identity or generated expression): the statement succeeds without recreating the column or changing its values;
- a column with the same name but an incompatible definition already exists: the statement fails with a conflict diagnostic, and neither the column nor its data is changed.

The option changes nothing else: generation stays offline, the snapshot and SQL/snapshot history contracts are the same as ordinary generation, Goose history is not modified automatically, and `--snapshot-only` is unaffected because it emits no SQL. Without the opt-in, the generated SQL is exactly as before. The generated statement is wrapped in Goose `-- +goose StatementBegin` / `-- +goose StatementEnd` annotations, so Goose applies the whole block as one statement instead of splitting it at the semicolons inside.

The opt-in currently covers only that one operation. Everything else is refused at generation time with an explicit error instead of silently emitting unguarded SQL: other providers, sharded bucket modes, initial or new-table creation, required or key columns, removals (including combining the opt-in with `RemoveObjects`), and foreign keys. Defaults, computed columns, backfills, extra constraints, type changes, a Down section, and index DDL remain outside this opt-in; use a manual migration for them.

### Repeat-safe simple index additions on PostgreSQL (opt-in)

From your own generator program (there is no CLI switch for this, just as for explicit foreign keys), you can also ask for one ordinary, non-unique, single-column index in the Up direction by calling `PostgresMigrationHistory.GenerateIdempotentWithIndex` with a `PostgresMigrationIndex` expressed using physical identifiers (index name, schema, table, column). For example, to add `ix_stock_note` on `public.stock(note)` as migration 002 after the nullable-column migration 001 above:

```csharp
var index = new PostgresMigrationIndex("ix_stock_note", "public", "stock", "note");
var next = PostgresMigrationHistory.GenerateIdempotentWithIndex(
    options, migrations, snapshots, index, typeof(Stock));
```

The generated statement checks the current catalog definition before acting, exactly like the column guard:

- no object occupies the index name: the index is created with the required definition (single-column `btree` index on the named table and column, non-unique);
- an object with that name already exists with a compatible definition (same table and single key column, `btree`, non-unique and non-primary, valid, no predicate or expression, default ordering): the statement succeeds without recreating it or changing any data;
- an object with that name exists with an incompatible definition (for example a unique index, an index on a different column, or an expression/predicate index): the statement fails with a conflict diagnostic, and neither the object nor any data is changed.

The recorded index becomes part of the target snapshot (`Indexes`), so generating again for the same models returns no migration, and later ordinary, idempotent-column or removal migrations preserve it (a removal that drops its table or column drops the record with the object). Everything outside this slice is still refused at generation time instead of silently emitting unguarded SQL: initial or new tables, required or key columns, expression, predicate, unique or multi-column indexes, Down for any other operation, foreign keys, removals combined with the opt-in, other providers, and sharded modes. The default (no opt-in) generation is unchanged and never emits index DDL.

A migration that adds only the index also carries an explicit, guarded Down section for that index only, wrapped in the same Goose `StatementBegin`/`StatementEnd` annotations. Running that Down explicitly (`goose down` for this migration; it is not part of automatic replay) drops only the target index when its current catalog definition is still compatible (including a default operator class and the column's collation), leaving the table, the earlier nullable column, all values and every other object — including a differently named index left over from an earlier version of the migration — unchanged, and Goose records the rollback of exactly this migration. If the target index is already absent, the Down succeeds as a no-op without changing schema or data, and Goose still records that this Down executed. If an incompatible object occupies the target name in the target schema, the Down fails with the conflict diagnostic, neither drops nor replaces that object, changes no data and records no successful rollback. This Down is not automatic cleanup of old effects and promises no broader Down: it never drops the column or table from earlier migrations. A migration combining the column and index remains Up-only. Generation never resets the Goose journal.

Replay after fixing a migration works as follows, and only in a disposable development or test database. Suppose the original 002 created a differently named index, the fixed 002 above creates `ix_stock_note`, and you reset both Goose journal entries explicitly (`DELETE FROM goose_db_version WHERE version_id IN (1, 2) AND is_applied = true`) and run `goose up` again: migration 001 is accepted without recreating the column or changing its values, the fixed 002 creates the target index, and the old index from the original 002 **remains** — it is not removed automatically and is not counted as the target index. Generation never resets the Goose journal for you. If that leftover index is unwanted, drop it yourself with a separate explicit dev-only action (for example `DROP INDEX`) after replay; if the old effect occupies the target index name incompatibly, the fixed migration fails with the conflict diagnostic above and no Goose success is recorded, so resolve that drift manually in dev before replaying. Never reset the Goose journal in production: ship a new forward migration there instead.

### Repeat-safe initial creation on MariaDB (opt-in)

Separate from the PostgreSQL slices above, ordinary-mode generation with `Idempotent = true` on a MariaDB target supports one restricted initial shape: an empty migration and snapshot history and exactly one model whose single table is unqualified (no schema) and has one `int` primary-key column with a simple lowercase identifier. For that shape the generated initial migration wraps the `CREATE TABLE` in a catalog check: the table is created only when absent, a compatible existing table is accepted unchanged, and an incompatible object under the same name fails with a conflict diagnostic without changing data. Every other MariaDB shape is refused at generation time with an explicit error instead of emitting unguarded SQL. The PostgreSQL opt-ins above are unchanged.

## Write your own generator program instead

Use the CLI for ordinary and sharded migrations. Write a console program if your build or deployment pipeline needs to handle the generated artifacts itself, or if you need explicit foreign-key or empty-table generation that the CLI does not expose.

Create a console project, reference the `nextorm.postgres` provider and the project containing your existing Order and Customer models. In Program.cs, reuse the application's mapping options and complete model set. This is an example for ordinary generation; use the provider entry point appropriate to your requirements.

```csharp
using NextORM.Core;
using NextORM.Postgres;

var options = new DataSessionBuilder().UsePostgresSession();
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
