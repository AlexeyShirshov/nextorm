# Advanced migration scenarios

When a model change is not a plain addition or removal, the generator refuses to emit it because
the safe SQL depends on your existing data and rules. This page shows how to complete those
changes as manual migrations: column type changes, nullability tightening, required columns on
populated tables, ambiguous renames, explicit foreign keys, and bucket (sharded) layouts. Ordinary
generation — initial migrations, added tables
and nullable columns, explicit removals — is covered in
[Schema migrations from C# models](index.md), which explains why migrations come from the model
and how generation fits together with goose.

Find the diagnostic you get in the table. Each row links to the manual procedure for that change.
Every procedure repeats the same snapshot discipline: write the manual SQL under the next version,
bring the data in line, then write the matching target snapshot with `nextorm-migrate --snapshot-only`
(or the provider `*MigrationHistory.GenerateSnapshotOnly` API) so the next generation returns
`null`. The snapshot records the **intended target schema** from your models and mapping options;
it does not prove that the manual SQL matches it or that the migration was applied. Review both the
manual SQL and the target snapshot before deploying.

| Generator refuses or needs an explicit mode | Manual route |
|---|---|
| Adding a required column to a populated table | [Backfill, then set `NOT NULL`](#add-a-required-column-to-a-populated-postgresql-table) |
| Changing an existing column's type | [Convert with your own rule](#convert-an-existing-postgresql-text-column-to-integer) |
| Making a nullable column `NOT NULL` | [Fill `NULL` values first](#make-an-existing-postgresql-text-column-not-null) |
| Renaming a column looks like drop + add | [Edit the generated SQL to `RENAME`](#review-an-ambiguous-column-rename) |
| Adding a foreign key to an existing column | [Rebuild, or opt in explicitly](#add-a-foreign-key-to-an-existing-sqlite-column) |
| Bucket (sharded) model | [Sharded migrations with the nextorm-migrate tool](#sharded-migrations-with-the-nextorm-migrate-tool) |

On this page, pass model types explicitly, as in the basic workflow: supply the same
`DataContextBuilder` mapping options your application uses, because the provider resolves table and
column names and converter storage types from that configuration, and pass the full model list for
the migration set. Keep both history directories for the same set: generation reads local history,
not the database. If the effective schema is unchanged, the generator returns `null` without
rewriting history; otherwise save the returned goose SQL and snapshot as a matching pair.

## Sharded migrations with the nextorm-migrate tool

Use the `nextorm-migrate` dotnet tool for sharded models in all three modes: one bucket variant,
one shared Initial across buckets, or a mixed global/bucket additive upgrade. No console program or
direct provider generator call is needed. The factory returns the same `ShardTopology` your
application uses and selects the mode with `MigrationToolSettings.Bucket` (or the CLI flags).
Common tool options, exit codes and the full option table are in
[Schema migrations from C# models](index.md#sharded-bucket-migrations).

| Mode | Factory `MigrationBucketSettings` | CLI | Models |
|---|---|---|---|
| Single-bucket variant | `new MigrationBucketSettings(MigrationBucketMode.Variant, 52)` | `--bucket 52` or `--bucket 52 --bucket-mode variant` | one bucket-local model set |
| Shared initial | `new MigrationBucketSettings(MigrationBucketMode.SharedInitial, 52)` | `--bucket 52 --bucket-mode shared-initial` | exactly one bucket-local model |
| Mixed global + bucket upgrade | `new MigrationBucketSettings(MigrationBucketMode.MixedUpgrade, 52, "migrations/ledger-global")` | `--bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/ledger-global` | exactly two models, in order `[globalModel, bucketModel]` |

Complete factory example (switch the mode and model list for the other two modes):

```csharp
using NextORM.Core;
using NextORM.Postgres;

public sealed class LedgerMigrationsDesignTime : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        CreateOptions(),
        [typeof(LedgerEntry)],
        new MigrationToolSettings(
            MigrationProviderKind.Postgres, "migrations/ledger", "snapshots/ledger")
        {
            Bucket = new MigrationBucketSettings(MigrationBucketMode.SharedInitial, 52),
        });

    private static DataContextBuilder CreateOptions()
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Host=west;Database=ledger"); // use your application connection strings
        return new DataContextBuilder().UsePostgres().UseSharding(topology);
    }
}
```

For mixed-upgrade the same factory returns `[typeof(GlobalCategory), typeof(LedgerEntry)]` and
sets `Bucket = new MigrationBucketSettings(MigrationBucketMode.MixedUpgrade, 52, "migrations/ledger-global")`;
for a single-bucket variant it returns `[typeof(LedgerEntry)]` with
`MigrationBucketMode.Variant, 52`. Use the provider package and `MigrationProviderKind` matching
your database; on SQLite configure `BucketPlacementMode.TableSuffix`.

CLI examples:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52 --bucket-mode shared-initial
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52 --bucket-mode mixed-upgrade \
  --global-migration-directory migrations/ledger-global
```

The generator stays offline: it does not connect to a database, provision buckets, execute SQL or
change goose journals. Factory settings and CLI flags may be used in either configuration route;
matching values are accepted and conflicting values fail with exit code 1 without writing files.
An invalid or missing bucket ID, a global directory outside mixed-upgrade mode, wrong model counts
or `RemoveObjects` with shared-initial or mixed-upgrade also fails with exit code 1 and writes
nothing; no refusal silently switches modes.

### Deterministic artifacts, versions and combinations

- **Variant:** `00001_initial.sql` + `00001_initial.snapshot.json`, then
  `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json`; the SQL targets the concrete bucket
  (`bucket_<id>` schema/database or `<table>_<id>` on SQLite). Re-running the unchanged model prints
  `No schema changes`, exits 0 and rewrites nothing.
- **Shared initial:** one `00001_initial.sql` (provider template with `-- +goose envsub on`) and one
  `00001_initial.snapshot.json` storing the template (`bucket_${BUCKET}` or SQLite table-suffix
  template), not a concrete bucket. Re-running the unchanged model for any bucket prints
  `No schema changes`, exits 0 and rewrites nothing; a changed model after Initial fails with exit
  code 1 and writes nothing. Shared Initial supports only the Initial script, without Down or later
  migrations, and refuses a baseline snapshot.
- **Mixed upgrade:** version `previousVersion + 1` writes `NNNNN_mixed.sql` in the global migration
  directory and in the bucket migration directory plus one `NNNNN_mixed.snapshot.json` in the
  snapshot directory. Both global and bucket models need additive changes; existing shared history
  must pair every SQL with its snapshot (no baseline or orphans). Missing history, mapping
  conflicts, a history mismatch or a change in only one scope fails with exit code 1 and leaves the
  existing tree byte-identical. Re-running the unchanged model with both scopes unchanged prints
  `No schema changes`, exits 0 and leaves the existing tree byte-identical.
- **`--dry-run`** evaluates the selected sharded mode with the same validation and exits `2` when
  pending, `0` for an unchanged variant, shared-initial or mixed-upgrade model and `1` on error; it
  creates no output directories or files, including the global directory.
- **`--snapshot-only`** is supported only in variant mode: empty migration and snapshot directories
  write `00000_baseline.snapshot.json`; existing history writes `<sql-stem>.snapshot.json` for the
  unique unpaired top SQL migration. Combined with `--dry-run` it evaluates the snapshot without
  writing (`2` pending, `1` error). Shared-initial and mixed-upgrade refuse `--snapshot-only` and
  `--snapshot-only --dry-run` with exit 1 before writing; `--version` is not supported in sharded
  bucket modes.

### Supported layouts, restrictions and applying SQL

| Provider | Supported bucket layout | Global scope |
|---|---|---|
| PostgreSQL | schema `bucket_<id>` (`SchemaPerBucket`) | connection schema (`public`) |
| SQL Server | schema `bucket_<id>` (`SchemaPerBucket`) | `dbo` |
| MySQL | database `bucket_<id>` (`SchemaPerBucket`) | connection database |
| MariaDB | database `bucket_<id>` (`SchemaPerBucket`); own snapshot tag | connection database |
| ClickHouse | database `bucket_<id>` (`SchemaPerBucket`) | connection database |
| SQLite | table suffix `<table>_<id>` in `main` (`TableSuffix`) | `main` |

Unsupported combinations are refused without artifacts: SQLite `BucketPlacementMode.SchemaPerBucket`
is refused in all three modes (use `TableSuffix`); `RemoveObjects` is refused with shared-initial
and mixed-upgrade; ClickHouse has no physical foreign keys in any mode. The sharded generator does
not add foreign keys and the cross-shard restriction is preserved: a foreign key whose dependent
and principal tables land in different bucket databases is refused before any artifact is created
(MySQL/MariaDB cannot cross databases; PostgreSQL/SQL Server refuse different shard databases,
while two schemas on one shard database remain valid). Do not add cross-shard keys manually.
Explicit foreign-key opt-ins and empty-table generation remain custom generator API workflows.

Provision every bucket schema/database/table beforehand and select the target connection yourself;
the tool writes files only. Apply the generated SQL with goose:

- **Variant:** keep one migration and snapshot directory pair per bucket; apply that bucket's SQL
  to its provisioned schema/database with goose and a dedicated goose journal (`-table`) per
  bucket. On SQLite apply the table-suffix SQL to the database file that holds the suffixed tables.
- **Shared Initial:** keep the shared templated SQL in one migration directory and the snapshot once
  in the snapshot directory. Validate `BUCKET` as a canonical nonnegative 32-bit integer
  immediately before each goose invocation (`envsub` interpolates raw text, not a SQL parameter),
  and give every bucket its own goose journal over the same migration directory:

```bash
bucket=${BUCKET-}
if [[ ! $bucket =~ ^(0|[123456789][0123456789]{0,9})$ ]] ||
   (( 10#$bucket > 2147483647 )); then
    printf '%s\n' 'BUCKET must be a canonical nonnegative 32-bit integer' >&2
    exit 2
fi
BUCKET="$bucket" goose -dir "$migration_dir" -table "goose_bucket_${bucket}" up
```

- **Mixed upgrade:** keep the global SQL in its own global migration directory and the bucket SQL
  in the bucket migration directory; save the shared target snapshot once in the snapshot
  directory. Apply the global script once with a dedicated global journal, then apply the bucket
  script to each provisioned bucket with the validated `BUCKET` and per-bucket journals. Never
  point one goose journal at both directories.

### Custom generator API

The provider API sections below document direct `*MigrationHistory` entry points for custom
generator programs; they are separate from the tool workflow above and are not needed when you use
`nextorm-migrate`.

## Generate a migration for one PostgreSQL bucket

**Custom generator API.** This direct provider call is for a custom generator program; for normal
tool use, configure the sharded workflow above instead.

For a `SchemaPerBucket` mapping, call `GenerateForVariant` with the explicit bucket variant and
models belonging to that migration set. Use the same variant and history for initial and later migrations.

```csharp
using NextORM.Core;
using NextORM.Postgres;

var next = PostgresMigrationHistory.GenerateForVariant(applicationMappingOptions,
    new MappingVariant("52"), migrationDirectory, snapshotDirectory, false, typeof(LedgerEntry));
```

The SQL targets the physical bucket schema (for example, `bucket_52`). Changing the owner alone
requires no new migration. Provision the bucket schema before applying the SQL and select the target
connection yourself. The generator neither contacts shard owners nor moves data. Keep using `Generate`
for ordinary models; do not mix ordinary and bucket models in the same migration history.

## Review an ambiguous column rename

The generator compares column names; it cannot know whether removing `note` and adding `memo`
is a rename. If you enable destructive changes, it emits a drop and add with a data-loss warning,
not an inferred rename. Review the SQL before applying it.

This workflow is available for PostgreSQL, SQLite, MySQL, MariaDB, SQL Server, and ClickHouse.
Enable it with `removeObjects: true`. Use it for one nullable, non-key column in an existing,
non-sharded table, with unchanged type and no blocking dependencies. If both names refer to the
same column, replace the generated drop and add in the goose `Up` section with your provider's
rename statement. For PostgreSQL, for example:

```sql
ALTER TABLE "public"."stock" RENAME COLUMN "note" TO "memo";
```

SQLite also uses `RENAME COLUMN` (qualify the table with `main` if needed). MySQL, MariaDB, and
ClickHouse use `ALTER TABLE` followed by the table and `RENAME COLUMN`; quote identifiers with
backticks. Preserve ClickHouse's `-- +goose NO TRANSACTION` directive. For SQL Server, use
`EXEC sp_rename N'dbo.stock.note', N'memo', N'COLUMN';`.

In `Down`, reverse the rename. Save only the SQL edit and keep the generated snapshot unchanged:
it describes the target schema, not how you get there. Apply the edited migration with goose. The
existing values follow the renamed column, and generating again with the same target model and
history produces no new migration.

## Convert an existing PostgreSQL text column to integer

For an ordinary, non-sharded table, the generator does not automatically convert an existing non-key column from `text` to `integer`. It cannot guarantee that the existing values can be converted safely without an explicit rule. It reports the affected column without reading the database or writing migration files.

Write a manual goose migration that defines the conversion for existing values and specifies what to do with values that cannot be converted. Review that rule before applying the migration.

## Make an existing PostgreSQL text column NOT NULL

For an ordinary, non-sharded table, the generator refuses to make an existing nullable, non-key `text` column `NOT NULL` when it cannot assume the table is empty. It names the table and column without reading the database or writing migration files.

Write a manual goose migration that specifies what to do with existing `NULL` values. Bring the data into compliance before setting `NOT NULL`. Adding a new nullable non-key column without changing the existing column is still supported.

## Backfill a nullable PostgreSQL text column

Use a data-only goose migration to fill one existing non-key `text NULL` column in an ordinary, non-sharded managed table. The example fills missing `stock.value` entries with `unknown` and leaves all other rows and values intact.

1. Add a new versioned SQL file in the same migration directory. Use a version after the latest migration. Keep the model and existing schema snapshots unchanged; do not add a snapshot for this data-only migration.
2. In the new file, write the `Up` section. Replace the table, column and text literal with the actual names and your chosen value:

   ```sql
   -- +goose Up
   UPDATE public.stock
   SET value = 'unknown'
   WHERE value IS NULL;
   ```

3. Apply the file with goose using the same database and migration history. Confirm that the migration is listed as applied and that only the previously missing values changed. Treat this example as forward-only: resetting every `unknown` to `NULL` would also erase pre-existing values.
4. Generate again with the unchanged model to confirm that there is no schema migration. A later supported schema change uses the next version after the manual migration; leave the manual SQL file in history.

This migration changes data, not the column definition. The column still accepts `NULL`; adding a `NOT NULL` constraint requires a separate schema migration.

## Set NOT NULL after the PostgreSQL backfill

After the backfill, verify that the column contains no `NULL` values. Prevent writes that can introduce new `NULL` values before applying the constraint.

1. Add a manual SQL file at the next version in the same goose history. For the `stock.value` example, use:

   ```sql
   -- +goose Up
   ALTER TABLE public.stock ALTER COLUMN value SET NOT NULL;
   ```

2. Apply the file with goose against the same database and migration history. Verify that the column is still `text` and no longer accepts `NULL`. This migration does not repeat the backfill.
3. Update the model mapping to make the column required. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `PostgresMigrationHistory.GenerateSnapshotOnly` with the same PostgreSQL mapping options) to write the target snapshot for the unpaired manual SQL migration. The manual SQL and earlier snapshots stay unchanged; no temporary Initial SQL is generated. Review the manual SQL and target snapshot before deploying.
4. Generate against the original directories with the aligned model to confirm that no migration is returned. Keep both manual SQL files in history. A subsequent supported additive change uses the next version and retains the `NOT NULL` constraint.

## Add a required column to a populated PostgreSQL table

For an ordinary, non-sharded table, use a manual migration when adding a required column needs a value for existing rows. NextORM does not choose that value or generate the backfill.

1. Choose a value for existing rows. In the next SQL file in the existing goose history, add the column, fill it, and enforce `NOT NULL`. This example uses `10` for every existing row in `public.stock`. Keep the three statements in the same goose transaction; don't add `NO TRANSACTION`:

   ```sql
   -- +goose Up
   ALTER TABLE public.stock ADD COLUMN reorder_level integer;
   UPDATE public.stock SET reorder_level = 10;
   ALTER TABLE public.stock ALTER COLUMN reorder_level SET NOT NULL;
   ```

2. Apply the file with goose against the same database and history. Verify that the existing rows and their previous values remain, and that each row now has `reorder_level = 10`. The column is `integer NOT NULL` and has no server default. Supply a value on future inserts.
3. Add the required column to the model mapping. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `PostgresMigrationHistory.GenerateSnapshotOnly` with the same PostgreSQL options) to write the target snapshot under the manual SQL migration's file stem. Keep the earlier SQL files and snapshots untouched; no temporary Initial SQL is generated.
4. Generate from the original directories with the aligned model. Expect no migration. The next supported additive change uses the next version without adding or filling `reorder_level` again.

## Convert an existing ClickHouse String column to Int32

For an ordinary, non-sharded ClickHouse table, migration generation refuses to change an existing non-key column from `String` to `Int32` when the other column properties stay the same. Without a conversion rule, the generator cannot safely convert existing values. The diagnostic names the table, column, and types without reading the database or writing migration files.

Write a manual goose migration that defines how to convert existing values and how to handle values that cannot be converted or are outside the `Int32` range. You can still add a nullable non-key column without changing existing column types.

## Require values in an existing ClickHouse String column

For an ordinary, non-sharded ClickHouse table, the generator refuses to tighten an existing non-key column from `Nullable(String)` to `String`. Write a manual migration that decides how to handle existing `NULL` values and makes sure none remain before removing `Nullable`. The generator neither reads the database nor chooses replacement values. You can still generate and apply a migration that adds a new nullable non-key column without changing the existing one.

## Add a required column to a populated ClickHouse table

Use a manual goose migration to add a non-key `Int32` column to an ordinary, non-sharded `MergeTree` table. NextORM doesn't choose a value for existing rows. Back up the table and pause writes until you verify the migration. ClickHouse doesn't roll back these statements as a group; if a statement fails, inspect the schema and mutation status before retrying.

1. Choose a value for existing rows. In the next SQL file in the same goose history, add the column with a temporary `DEFAULT`, materialize it, and remove the default only after materialization finishes. Adding the column alone can return `10` on reads without storing it in the existing parts. This example uses `10`:

   ```sql
   -- +goose NO TRANSACTION
   -- +goose Up
   ALTER TABLE stock ADD COLUMN reorder_level Int32 DEFAULT 10;
   ALTER TABLE stock MATERIALIZE COLUMN reorder_level SETTINGS mutations_sync = 1;
   ALTER TABLE stock MODIFY COLUMN reorder_level REMOVE DEFAULT;
   ```

2. Apply the file with goose. Verify that `reorder_level` is `Int32`, not `Nullable(Int32)`, has no declared default, and contains `10` in every existing row. Compare the row count, original values, and remaining schema with their pre-migration state. Supply the column explicitly in later inserts: omitting it can still use the type's implicit value (`0`), not `10`.
3. Map `reorder_level` as a required column. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `ClickHouseMigrationHistory.GenerateSnapshotOnly` with the full updated mapping and the same ClickHouse options) to write the target snapshot under the manual migration's file stem. Keep the earlier files untouched; no temporary Initial SQL is generated.
4. Run generation against the original history with the aligned mapping. Verify that it returns no migration. The next supported additive change should keep the column and its values without recreating it or repeating the backfill.

## Convert an existing SQL Server nvarchar(max) column to int

For an ordinary, non-sharded SQL Server table, migration generation refuses to change an existing non-key column from `nvarchar(max)` to `int` when the other column properties stay the same. The diagnostic names the table, column, and types. Generation does not query the database or create a migration or snapshot for the refused change.

Write a manual goose migration that defines how to convert existing values, including how to handle non-convertible values and values outside the `int` range. Adding a nullable non-key column without changing existing column types is still supported.

## Change an existing SQL Server column to NOT NULL

For an ordinary, non-sharded table, the generator refuses to make an existing nullable non-key `nvarchar(max)` column `NOT NULL` when there is no guarantee that the column contains no `NULL` values and no rule for handling them. The diagnostic identifies the table and column without querying the database or writing a migration.

Write a manual goose migration that defines how to handle existing `NULL` values and brings the data into compliance before setting `NOT NULL`. Adding a new nullable non-key column without changing the existing column is still supported.

## Add a required column to a populated SQL Server table

For an ordinary, non-sharded table, use a manual goose migration. NextORM doesn't choose a value for existing rows or generate the backfill. Back up the database before you migrate.

1. In the next SQL file in the existing goose history, add the non-key column with a value you choose for existing rows. In this example, `WITH VALUES` fills the rows with `10`, and the next statement drops the temporary `DEFAULT` constraint in the same goose transaction:

   ```sql
   -- +goose Up
   ALTER TABLE dbo.stock ADD reorder_level int NOT NULL
       CONSTRAINT DF_stock_reorder_level_migration DEFAULT (10) WITH VALUES;
   ALTER TABLE dbo.stock DROP CONSTRAINT DF_stock_reorder_level_migration;
   ```

2. Apply the file to the same database with goose. Verify that `reorder_level` is `int NOT NULL`, contains `10` in all existing rows, and has no permanent `DEFAULT`. Verify that the original values and manual foreign key remain intact. Supply a value explicitly in subsequent inserts.
3. Map `reorder_level` as a required column. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `SqlServerMigrationHistory.GenerateSnapshotOnly` with the full updated mapping and the same SQL Server options) to write the target snapshot under the manual migration's file stem. Keep the earlier files untouched; no temporary Initial SQL is generated. A foreign key created only in manual SQL remains outside generator management.
4. Run generation against the original history with the aligned mapping. It should produce no migration. The next supported additive change continues the history without recreating the column or manual foreign key or repeating the backfill.

## Add a required column to a populated MySQL table

Use a manual goose migration to add a non-key `INT NOT NULL` column to an ordinary, non-sharded InnoDB table. NextORM doesn't choose the value for existing rows or generate the backfill.

Back up the database and pause writes to `stock` until the migration finishes. MySQL DDL implicitly commits: if a statement fails, inspect the schema and data before retrying rather than assuming goose rolled back the preceding statements.

1. Choose a value for existing rows. In the next SQL file in the existing goose history, add the column as nullable, fill it, then enforce `NOT NULL`. This example assigns `10` without creating a permanent default:

   ```sql
   -- +goose NO TRANSACTION
   -- +goose Up
   ALTER TABLE stock ADD COLUMN reorder_level INT NULL;
   UPDATE stock SET reorder_level = 10;
   ALTER TABLE stock MODIFY COLUMN reorder_level INT NOT NULL;
   ```

2. Apply the file with goose to the same database. Verify that all existing rows have `reorder_level = 10`, their previous values and any existing manual foreign key remain intact, and the column has no server default. Supply a value on future inserts.
3. Map `reorder_level` as a required column. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `MySqlMigrationHistory.GenerateSnapshotOnly` with the complete updated mapping and the same MySQL options) to write the target snapshot under the manual migration's file stem. Keep the earlier files untouched; no temporary Initial SQL is generated. A foreign key created only in manual SQL stays outside generator management.
4. Generate against the original history with the aligned mapping. Expect no migration. The next supported additive change uses the next version without recreating the column or manual foreign key or repeating the backfill.

## Add a required column to a populated MariaDB table

Use a manual goose migration to add a non-key `INT NOT NULL` column to an ordinary, non-sharded InnoDB table. NextORM doesn't choose the value for existing rows or generate the backfill.

Back up the database and pause writes to `stock` until the migration finishes. MariaDB DDL implicitly commits: if a statement fails, inspect the schema and data before retrying rather than assuming goose rolled back the preceding statements.

1. Choose a value for existing rows. In the next SQL file in the existing goose history, add the column as nullable, fill it, then enforce `NOT NULL`. This example assigns `10` without creating a permanent default:

   ```sql
   -- +goose NO TRANSACTION
   -- +goose Up
   ALTER TABLE stock ADD COLUMN reorder_level INT NULL;
   UPDATE stock SET reorder_level = 10;
   ALTER TABLE stock MODIFY COLUMN reorder_level INT NOT NULL;
   ```

2. Apply the file with goose to the same database. Verify that all existing rows have `reorder_level = 10`, their previous values and any existing manual foreign key remain intact, and the column has no server default. Supply a value on future inserts.
3. Map `reorder_level` as a required column. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `MariaDbMigrationHistory.GenerateSnapshotOnly` with the complete updated mapping and the same MariaDB options) to write the target snapshot under the manual migration's file stem. Keep the earlier files untouched; no temporary Initial SQL is generated. A foreign key created only in manual SQL stays outside generator management.
4. Generate against the original history with the aligned mapping. Expect no migration. The next supported additive change uses the next version without recreating the column or manual foreign key or repeating the backfill.

## Convert an existing MySQL or MariaDB TEXT column to INT

For an ordinary, non-sharded MySQL or MariaDB table that uses InnoDB, migration generation refuses to change an existing non-key column from `TEXT` to `INT` when no conversion rule is supplied and the other column properties stay the same. The diagnostic names the table and column. Generation does not query the database or create a migration or snapshot for the refused change.

Write a manual goose migration that defines how to convert existing values, including what to do with values that cannot be converted or are outside the `INT` range. Adding a nullable non-key column without changing existing column types is still supported.

## Make an existing MySQL or MariaDB TEXT column NOT NULL

For an ordinary, non-sharded MySQL or MariaDB table that uses InnoDB, the generator refuses to make an existing nullable, non-key `TEXT` column `NOT NULL` without a guarantee that no `NULL` values exist or a rule for handling them. It names the table and column without reading the database or writing migration files.

Write a manual goose migration that defines how to handle existing `NULL` values. Bring the data into compliance before setting `NOT NULL`. You can still add a new nullable non-key column without changing the existing column.

## Convert an existing SQLite TEXT column to INTEGER

For an ordinary, non-sharded table, migration generation refuses to change an existing non-key column from `TEXT` to `INTEGER` when no conversion rule is provided. It names the table and column without reading the database or writing migration files.

Write a manual goose migration to rebuild the table. Define how to transfer existing values, including what to do with values that cannot be converted. Review that rule before applying the migration.

## Make an existing SQLite TEXT column NOT NULL

For an ordinary, non-sharded table, the generator refuses to make an existing nullable, non-key `TEXT` column `NOT NULL` without a guarantee that no `NULL` values exist or a rule for handling them. It names the table and column without reading the database or writing migration files.

Write a manual goose migration that defines how to handle existing `NULL` values. Bring the data into compliance before setting `NOT NULL`. Adding a new nullable non-key column without changing the existing column is still supported.

## Add a foreign key to an existing SQLite column

NextORM does not automatically add a foreign key to an existing SQLite column. For two ordinary, non-sharded, managed tables in the same database, use a manual goose migration to rebuild the child table. The referenced column must be the parent table’s single-column primary key.

Before migrating, back up the database and check that every non-null child key matches a parent row. Resolve incompatible data separately, and prevent writes between the check and the migration. For this example, `child` has no inbound foreign keys, indexes, or triggers. If your table has dependencies, account for them and preserve its other schema objects in the rebuild.

1. Add a manual SQL file at the next version in the existing goose history. With foreign-key enforcement enabled on the migration connection, use the default goose transaction:

   ```sql
   -- +goose Up
   CREATE TABLE child_new (
       Id INTEGER NOT NULL PRIMARY KEY,
       OwnerId INTEGER NOT NULL,
       CONSTRAINT fk_owner FOREIGN KEY (OwnerId) REFERENCES parent (Id)
   );
   INSERT INTO child_new (Id, OwnerId) SELECT Id, OwnerId FROM child;
   DROP TABLE child;
   ALTER TABLE child_new RENAME TO child;
   ```

2. Apply the manual file with goose against the same database and history. Verify the copied rows, the foreign key metadata, and that `PRAGMA foreign_key_check` returns no rows.
3. With the full updated mapping and `new SqliteMigrationForeignKey("fk_owner", "child", "OwnerId", "parent", "Id")`, call `SqliteMigrationHistory.GenerateSnapshotOnlyWithForeignKey(options, migrationDirectory, snapshotDirectory, key, models)` and save the returned snapshot under the manual SQL migration's file stem. Review the manual SQL and target snapshot; earlier versions remain unchanged and no temporary Initial SQL is generated.
4. Generate again against the original history with the unchanged model. The snapshot records the managed foreign key, so generation should produce no migration; later snapshots retain the relationship.

## Add a required column to a populated SQLite table

If existing rows need a value for a required column, write a manual goose migration. NextORM doesn't choose the value or rebuild the table automatically. This example adds the non-key `Priority` column to an ordinary, non-sharded `child` table with an existing foreign key to `parent`.

Back up the database and prevent concurrent writes. This example assumes no inbound foreign keys, indexes, or triggers on `child`. If your schema differs, account for its dependencies and preserve its other schema objects before using a rebuild.

1. Add the next SQL file to the existing goose history. Keep foreign-key enforcement enabled on the migration connection and use the default goose transaction. Choose the value for existing rows explicitly: `7` is an example, not a permanent `DEFAULT`.

   ```sql
   -- +goose Up
   CREATE TABLE child_new (
       Id INTEGER NOT NULL PRIMARY KEY,
       OwnerId INTEGER NOT NULL,
       Priority INTEGER NOT NULL,
       CONSTRAINT fk_owner FOREIGN KEY (OwnerId) REFERENCES parent (Id)
   );
   INSERT INTO child_new (Id, OwnerId, Priority)
       SELECT Id, OwnerId, 7 FROM child;
   DROP TABLE child;
   ALTER TABLE child_new RENAME TO child;
   ```

2. Apply the migration with goose to the same database. Verify that `Priority` is `INTEGER NOT NULL` without a default, existing rows have the chosen value, and `PRAGMA foreign_key_check` returns no violations. Future inserts must supply the value.
3. Add the required property to the mapping. Run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only` (or `SqliteMigrationHistory.GenerateSnapshotOnly` with the full updated mapping) to write the target snapshot under the manual migration's file stem. The snapshot retains the managed foreign key from the previous snapshot; keep all earlier files and no temporary Initial SQL is generated.
4. Generate against the original history. The unchanged mapping should produce no migration. Later snapshots retain the column and the FK without repeating the backfill.

## Opt in to a PostgreSQL foreign key

Call `PostgresMigrationHistory.GenerateWithForeignKey` instead of `Generate` and pass
a `PostgresMigrationForeignKey` with the constraint name and the mapped physical schema,
table, and column names for both ends:

```csharp
var key = new PostgresMigrationForeignKey(
    "order_customer", "public", "orders", "customer_id", "public", "customers", "id");
var migration = PostgresMigrationHistory.GenerateWithForeignKey(
    options, sqlDirectory, snapshotDirectory, key, typeof(Order), typeof(Customer));
```

Both tables must be ordinary managed tables in the same database. The columns must have
the same PostgreSQL storage type, and the referenced column must be the sole primary-key
column. Generation works offline; before applying with goose to existing tables, verify
that existing rows satisfy the constraint. Choose a name not used by a manually created
constraint. Composite and cross-shard foreign keys are outside this workflow.

Switch back to `Generate` to stop requesting the constraint. This does not drop or replace
an existing constraint. The snapshot retains previously generated foreign keys; constraints
created only in manual SQL remain outside generator management.

## Opt in to a SQL Server foreign key

Call `SqlServerMigrationHistory.GenerateWithForeignKey` instead of `Generate` and pass
a `SqlServerMigrationForeignKey` with the constraint name and the mapped physical schema,
table, and column names for both ends:

```csharp
var key = new SqlServerMigrationForeignKey(
    "order_customer", "dbo", "orders", "customer_id", "dbo", "customers", "id");
var migration = SqlServerMigrationHistory.GenerateWithForeignKey(
    options, sqlDirectory, snapshotDirectory, key, typeof(Order), typeof(Customer));
```

Both tables must be ordinary managed tables in the same database. The columns must have
the same SQL Server storage type, and the referenced column must be the sole primary-key
column. Generation works offline; before applying with goose to existing tables, verify
that existing rows satisfy the constraint. Choose a name unique within the dependent table’s schema, including manually created
constraints. Composite and cross-shard foreign keys are outside this workflow.

Switch back to `Generate` to stop requesting the constraint. This does not drop or replace
an existing constraint. The snapshot retains previously generated foreign keys; constraints
created only in manual SQL remain outside generator management.

## Opt in to a MySQL foreign key

Call `MySqlMigrationHistory.GenerateWithForeignKey` instead of `Generate`:

```csharp
var key = new MySqlMigrationForeignKey("stock_parent", "", "stock", "parent_id",
    "", "parents", "id");
var migration = MySqlMigrationHistory.GenerateWithForeignKey(options, migrationDirectory,
    snapshotDirectory, key, typeof(Stock), typeof(Parent));
```

Pass physical identifiers and all target models. Empty schema names mean the database
selected by the goose connection. Both tables must be ordinary, non-sharded InnoDB tables
in the same database. The columns must have matching indexable storage types, and the
referenced column must be the sole primary-key column. The opt-in adds the constraint to
SQL and the snapshot for both Initial and existing tables. Before applying with goose,
verify that existing tables use InnoDB and their rows satisfy the constraint.

Ordinary `Generate` adds no new foreign keys. Switching back to `Generate` neither drops
nor replaces the managed constraint; later snapshots retain it. Unmodeled manual constraints
and history are left alone. This workflow does not support composite or cross-shard keys,
other dialects, automatic foreign-key removal or replacement, or complex transitions.

## Opt in to a MariaDB foreign key

Call `MariaDbMigrationHistory.GenerateWithForeignKey` instead of `Generate`:

```csharp
var key = new MySqlMigrationForeignKey("stock_parent", "", "stock", "parent_id",
    "", "parents", "id");
var migration = MariaDbMigrationHistory.GenerateWithForeignKey(options, migrationDirectory,
    snapshotDirectory, key, typeof(Stock), typeof(Parent));
```

Pass physical identifiers and all target models. Empty schema names mean the database
selected by the goose connection. Both tables must be ordinary, non-sharded InnoDB tables
in the same database. The columns must have matching indexable storage types, and the
referenced column must be the sole primary-key column. The opt-in adds the constraint to
SQL and the snapshot for both Initial and existing tables. Before applying with goose,
verify that existing tables use InnoDB and their rows satisfy the constraint.

Ordinary `Generate` adds no new foreign keys. Switching back to `Generate` neither drops
nor replaces the managed constraint; later snapshots retain it. Unmodeled manual constraints
and history are left alone. This workflow does not support composite or cross-shard keys,
other dialects, automatic foreign-key removal or replacement, or complex transitions.

## Share one PostgreSQL Initial across bucket schemas

**Custom generator API.** The sharded provider API sections from here through "Share one SQLite
Initial across bucket tables" call `*MigrationHistory` directly for custom generator programs; use
the `nextorm-migrate` tool workflow above for factory and CLI generation.

For one schema-per-bucket model, call `PostgresMigrationHistory.GenerateBucketInitial(options,
52, migrationDirectory, snapshotDirectory, typeof(LedgerEntry))`. Save the returned SQL and
snapshot as `1_initial.sql` and `1_initial.snapshot.json` in the respective shared directories.
The bucket ID selects mapping metadata; neither that ID nor the owner is stored in the artifacts.
Projecting the same unchanged model for another bucket against the shared snapshot returns `null`.
This mode supports only Initial, not Down or later migrations.

Provision each target schema beforehand. Set `GOOSE_DRIVER=postgres` and configure `GOOSE_DBSTRING`
privately. Run the following Bash snippet with `BUCKET` set for each invocation. Keep validation
immediately before goose: `envsub` interpolates raw text, not a SQL parameter. Each bucket uses its
own goose journal but the same migration directory. Do not invoke goose directly with unchecked input.

```bash
bucket=${BUCKET-}
if [[ ! $bucket =~ ^(0|[123456789][0123456789]{0,9})$ ]] ||
   (( 10#$bucket > 2147483647 )); then
    printf '%s\n' 'BUCKET must be a canonical nonnegative 32-bit integer' >&2
    exit 2
fi
BUCKET="$bucket" goose -dir "$migration_dir" -table "goose_bucket_${bucket}" up
```

### Generate a mixed public and bucket upgrade

Call `PostgresMigrationHistory.GenerateMixedBucketUpgrade` with the previous version,
its shared snapshot path, a representative bucket ID, and the public and bucket model
types. Both scopes must have additive changes. The method returns the next version,
two Up scripts and one target snapshot; it does not write files or connect to a database.

Save both SQL scripts with the returned version prefix in separate Goose directories.
Keep the shared Initial SQL in the bucket directory and save the target snapshot once,
outside both SQL directories. Apply the public script once with a dedicated public journal.
Then apply the bucket script to each provisioned bucket with the validated `BUCKET` value
and its own journal, as shown above. Do not point one Goose journal at both directories.

## Share one MySQL or MariaDB Initial across bucket databases

For one schema-per-bucket model, call `MySqlMigrationHistory.GenerateBucketInitial` (or
`MariaDbMigrationHistory.GenerateBucketInitial` for MariaDB) with a representative bucket ID.
Save the returned SQL and snapshot as `1_initial.sql` and `1_initial.snapshot.json` in the
respective shared directories. The bucket ID selects mapping metadata; neither that ID nor the
owner is stored in the artifacts. Projecting the same unchanged model for another bucket against
the shared snapshot returns `null`. This mode supports only Initial, not Down or removals.

Provision each bucket database (for example `bucket_52`) beforehand; the generator does not
create databases or connect to a server. The shared SQL templates the database name as
`bucket_${BUCKET}` and enables goose `envsub` only around the templated statement. Validate
`BUCKET` as a canonical nonnegative 32-bit integer immediately before invoking goose, exactly as
in the PostgreSQL snippet above, and use a separate goose journal per bucket database with the
same migration directory. Use the goose `mysql` driver for both MySQL and MariaDB, and keep
MySQL and MariaDB snapshots separate: they carry different provider tags.

For separate per-bucket histories, call `GenerateForVariant` with an explicit `MappingVariant`
for the bucket. Ordinary `Generate` refuses a sharded model instead of emitting an unbucketed
table: select the variant, bucket or mixed entry point explicitly.

### Generate a mixed connection-database and bucket upgrade

Call `GenerateMixedBucketUpgrade` with the previous version, its shared snapshot path, a
representative bucket ID, and the connection-database and bucket model types. The global model
must map to the connection database (no schema); the bucket model must map to its bucket
database. Both scopes must have additive changes. The method returns the next version, two Up
scripts and one target snapshot; it does not write files or connect to a database. Save both
scripts in separate goose directories, apply the connection-database script once with its own
journal, then apply the templated bucket script to each provisioned bucket database with the
validated `BUCKET` value and its own journal.

A foreign key whose dependent and principal tables land in different bucket databases is
refused before any artifact is produced: MySQL and MariaDB foreign keys cannot cross databases.

## Share one SQL Server Initial across bucket schemas

For one schema-per-bucket model, call `SqlServerMigrationHistory.GenerateBucketInitial` with a
representative bucket ID and save the artifacts as above. The template schema is
`[bucket_${BUCKET}]`; provision each bucket schema beforehand. The `GenerateForVariant`,
ordinary-generation guard and mixed-upgrade rules are the same as for MySQL, except that the
global model maps to `dbo`.

A foreign key between tables whose bucket shards resolve to different databases is refused
before generation; verify the shard connection strings name the intended databases, because two
schemas on one shard database remain a valid single-database foreign key.

## Share one ClickHouse Initial across bucket databases

For one schema-per-bucket model, call `ClickHouseMigrationHistory.GenerateBucketInitial` with a
representative bucket ID and save the artifacts as above. The template database is
``bucket_${BUCKET}``; provision each bucket database beforehand. The generated scripts carry
`-- +goose NO TRANSACTION`, as ordinary ClickHouse migrations do. The `GenerateForVariant`,
ordinary-generation guard and mixed-upgrade rules are the same as for MySQL, except that the
global model maps to the connection database (no schema).

ClickHouse has no physical foreign keys in any mode: ordinary generation never emits one, and
`GenerateWithForeignKey` always refuses with a concrete diagnostic, without touching history.

## Share one SQLite Initial across bucket tables

SQLite has no per-bucket schemas inside one database file. The supported bucket placement is
`BucketPlacementMode.TableSuffix`: each bucket's tables live in `main` with a numeric suffix,
for example `ledger_entries_52`. For one table-suffix model, call
`SqliteMigrationHistory.GenerateBucketInitial` with a representative bucket ID. The shared SQL
templates the table name as `ledger_entries_${BUCKET}` and enables goose `envsub` only around
that statement. Apply it once per bucket into the same database file, validating `BUCKET` as a
canonical nonnegative 32-bit integer immediately before invoking goose and using a separate
goose journal (`-table`) per bucket, so a repeat run for the same bucket is a no-op.

Configuring `BucketPlacementMode.SchemaPerBucket` for SQLite bucket generation is refused with
an explicit diagnostic naming the table-suffix placement; it is never silently mapped to a
non-bucket table. `GenerateForVariant` with a bucket variant and
`GenerateMixedBucketUpgrade` (a `main` model plus a suffixed bucket model) follow the same
rules as the other providers.

## Write your own generator program instead

The tool covers ordinary generation and the three sharded bucket workflows (single-bucket
variant, shared bucket Initial and mixed global/bucket upgrade). Write your own small console
program when you need a generator entry point the tool does not expose — explicit foreign-key
opt-ins or empty-table generation — or when your pipeline already runs a custom generator.

Reference the provider package (here `Nextorm.Postgres`) and call its generator directly. Pass the
same mapping options your application uses and the complete model list, then write the returned
pair yourself:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var options = new DataContextBuilder().UsePostgres();
var models = new[] { typeof(Order), typeof(Customer) };
var removeObjects = args.Contains("--remove-objects");

var next = PostgresMigrationHistory.Generate(
    options, "migrations/postgres", "snapshots/postgres", removeObjects, models);
if (next is null)
{
    Console.WriteLine("No schema changes.");
    return;
}

var (version, sql, snapshot) = next.Value;
var stem = version == 1 ? "00001_initial" : $"{version:D5}_migration";
Directory.CreateDirectory("migrations/postgres");
Directory.CreateDirectory("snapshots/postgres");
File.WriteAllText($"migrations/postgres/{stem}.sql", sql);
File.WriteAllText($"snapshots/postgres/{stem}.snapshot.json", snapshot);
Console.WriteLine($"Generated version {version}: review the SQL, then apply it with goose.");
```

Build and run the program like any console app; pass `--remove-objects` in a separate run when the
change is a removal.

Why discover models by hand at all? In your own program you are the tool: if one assembly contains
exactly the migration set's models — a dedicated models project, say — scanning it with
`MigrationModels.Discover` (from the `nextorm.migrations.design` package) saves you maintaining a
type list that duplicates the assembly contents, and the list cannot drift when models are added.
The discovery scope contract lives in Core `EntityMetadataModels.Discover` and `MigrationModels.Discover`
delegates to it, so migration discovery and Core metadata initialization agree on the same set. It
scans only the assemblies you pass and needs reflection metadata that trimmed applications may not
preserve. When an assembly mixes several migration sets, or the set is small, pass the types
explicitly instead — the factory example above does. The
[snippet below](#discover-models-from-an-assembly-optional)
shows the call.

## Discover models from an assembly (optional)

If you generate migrations from your own console program or a custom tool instead of the
`nextorm-migrate` dotnet tool, and one assembly contains exactly the models of the migration set,
`MigrationModels` (in the `nextorm.migrations.design` package, referenced with `PrivateAssets=all`)
can select them instead of a hand-maintained type list:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

var models = MigrationModels.Discover([typeof(Order).Assembly], typeof(ImportLog));
var next = SqliteMigrationHistory.Generate(
    applicationMappingOptions, migrationDirectory, snapshotDirectory, false, models);
```

`MigrationModels.Discover` delegates to Core `EntityMetadataModels.Discover`, so both return the same
deduplicated scope: the types you list explicitly plus closed, non-abstract classes and closed
interfaces in the supplied assemblies directly marked with `[Table]` or `[SqlTable]`. Open generic,
abstract and unannotated types are skipped, referenced assemblies are not scanned, and discovery
never reads the metadata cache. An explicitly listed POCO is included without a table attribute or
registration, while an unannotated type in a scanned assembly never becomes a model automatically.
The explicit design-time path is unchanged: `MigrationDesignTime(..., IReadOnlyList<Type> models, ...)`
and a factory returning `CreateMigrationDesignTime()` keep accepting an explicit POCO list.

Core also initializes metadata for the same scope without a query or database connection:

```csharp
using NextORM.Core;

var metadata = EntityMetadataModels.Initialize(
    [typeof(Order).Assembly],
    typeof(ImportLog));
```

`Initialize` accepts the assembly scope with explicit types, a model-type list, an optional
`MappingVariant`, or your `DataContextBuilder` (with an optional explicit variant). It resolves each
selected type through the ordinary metadata paths, preserving existing published mappings (including
fluent mappings), generated metadata and startup registrations, and publishes the result in the normal
cache without extending its lifetime. Both discovery and reflective metadata building require
preserved reflection metadata: in trimmed or Native AOT applications pass an explicit model list
whose metadata is preserved. For a complete console program skeleton, see
[Write your own generator program instead](#write-your-own-generator-program-instead).
