# Advanced migration scenarios

In [daily development](daily.md), you change a C# model, build the project, run `nextorm-migrate`, and apply the generated SQL with Goose. This guide covers changes that require more than that workflow.

The generator compares the current model mapping with the latest JSON snapshot. It does not inspect database contents, so it cannot choose a value for a new required column or decide how to convert existing values.

## Choose a migration scenario

| What you want to do | Example |
|---|---|
| Add a required column | [PostgreSQL](#add-a-required-column-to-a-populated-postgresql-table) · [SQLite](#add-a-required-column-to-a-populated-sqlite-table) |
| Change a column type | [Convert text to integer](#convert-an-existing-postgresql-text-column-to-integer) |
| Disallow NULL | [Set NOT NULL](#make-an-existing-postgresql-text-column-not-null) |
| Rename a column | [Rename without losing data](#review-an-ambiguous-column-rename) |
| Add a foreign key | [SQLite](#add-a-foreign-key-to-an-existing-sqlite-column) · [PostgreSQL](#opt-in-to-a-postgresql-foreign-key) |
| Sharded database migrations | Not yet supported by the CLI |

## Run the generator

For ordinary changes, use the factory from the [quick start](quickstart.md):

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Replace the assembly path and factory name with those of your project. If generation fails, read the console diagnostic to identify the unsupported change. The table above lists scenarios, not verbatim errors.

The CLI does not yet support sharded model migrations or dedicated foreign-key generation modes. If you are building a custom generator, see the [generator API guide](generator-api.md).

## Synchronize the snapshot after a manual migration

If `nextorm-migrate` cannot automatically generate SQL for a change to the C# model, write the SQL migration manually and assign it the next version number, test it on a test database, and apply it with Goose. A schema change also needs a JSON snapshot of the new model. In the current version, temporarily point generation at empty SQL and snapshot directories, then copy only the JSON snapshot into the original history using the manual migration's filename stem. Do not apply the temporary Initial SQL. Restore the original directories.

Running the CLI again with the unchanged model should report `No schema changes`; a direct generator API call returns `null`. A data-only SQL migration does not need a new schema snapshot.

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
3. Update the model mapping to make the column required. Generate an initial snapshot from the complete updated mapping in empty SQL and snapshot directories, using the same PostgreSQL mapping options. Save only that snapshot in the original snapshot directory, with the same version as the manual schema migration. Do not apply or add the temporary initial SQL to the existing history, and do not replace older snapshots.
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
3. Add the required column to the model mapping. Generate an initial snapshot from the complete updated mapping in empty SQL and snapshot directories with the same PostgreSQL options. Copy only that snapshot into the original snapshot directory under the manual migration's version. Keep the earlier SQL files and snapshots; don't apply the temporary initial SQL.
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
3. Map `reorder_level` as a required column. Run `ClickHouseMigrationHistory.Generate` with the full updated mapping and the same ClickHouse options in empty SQL and snapshot directories. Copy only the generated snapshot into the original snapshot directory at the manual migration's version. Keep the earlier files and don't apply the temporary Initial SQL.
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
3. Map `reorder_level` as a required column. Run `SqlServerMigrationHistory.Generate` with the full updated mapping and the same SQL Server options in empty SQL and snapshot directories. Copy only the resulting snapshot to the original snapshot directory under the manual migration's version. Keep the earlier files and don't apply the temporary Initial SQL. A foreign key created only in manual SQL remains outside generator management.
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
3. Map `reorder_level` as a required column. Use `MySqlMigrationHistory.Generate` with the complete updated mapping and the same MySQL options in empty SQL and snapshot directories. Copy only the resulting snapshot to the original snapshot directory under the manual migration's version. Keep the earlier files and don't apply the temporary Initial SQL. A foreign key created only in manual SQL stays outside generator management.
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
3. Map `reorder_level` as a required column. Use `MariaDbMigrationHistory.Generate` with the complete updated mapping and the same MariaDB options in empty SQL and snapshot directories. Copy only the resulting snapshot to the original snapshot directory under the manual migration's version. Keep the earlier files and don't apply the temporary Initial SQL. A foreign key created only in manual SQL stays outside generator management.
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
3. Use `SqliteMigrationHistory.GenerateWithForeignKey` with the full mapping and `new SqliteMigrationForeignKey("fk_owner", "child", "OwnerId", "parent", "Id")` in empty SQL and snapshot directories. Save only the resulting snapshot in the original snapshot directory at the manual migration’s version. Keep the previous versions and do not apply the temporary Initial SQL.
4. Generate again with the same FK configuration against the original history. The unchanged mapping should produce no migration. Keep the FK configuration for the next supported additive change so the new snapshot retains the relationship.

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
3. Add the required property to the mapping. Use `SqliteMigrationHistory.GenerateWithForeignKey` with the full updated mapping and the same FK configuration in empty SQL and snapshot directories. Save only the resulting snapshot in the original history under the manual migration's version. Keep all earlier files and don't apply the temporary Initial SQL.
4. Generate against the original history. The unchanged mapping should produce no migration. Keep the same FK configuration for the next supported additive change so it retains the column and the FK without repeating the backfill.

---

[← Previous: Existing databases](existing.md) · [Next: Team workflow and CI/CD →](deployment.md)
