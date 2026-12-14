# Schema migrations from C# models

This section shows how to generate DDL migrations from your C# entity models and mapping options.
You change the model, run the generator, review the produced SQL, and apply it with
[goose](https://github.com/pressly/goose). The generator never connects to a database and never
applies anything itself. For the reverse direction — generating C# models from an existing
database — see [Scaffolding providers and options](../advanced/schema-scaffolding.md).

## Decide how schema changes reach the database

Three workflows cover most projects. Pick one as the source of truth for schema changes; mixing
them without discipline makes the model, the database, and the migration history drift apart.

| Workflow | Source of truth | What you run | Use it when |
|---|---|---|---|
| Generate DDL from the model (this section) | C# models and mapping options | A `*MigrationHistory.Generate` call after each model change, then `goose up` | The model and the schema evolve together in code |
| Scaffold from the database | The existing database | The `Nextorm.Scaffold` CLI, which writes C# mappings and a repository context | The database already exists and the code should follow it |
| Hand-written SQL | SQL files you write yourself | `goose up` on your own migrations | The generator refuses a transition, or the change is data-dependent |

The scaffolding CLI does not change the schema or perform migrations; it only reads database
metadata and writes C#. Hand-written migrations are also part of the generated workflow: the
generator reserves their versions in the history and continues from the last generated snapshot.

## How generation works

Generation is a pipeline from C# types to a goose SQL file. A database dialect appears only in
the last step, where the schema difference is rendered as SQL.

1. **Collect the models.** Pass every target entity type explicitly, or pass assemblies to
   `MigrationModels.Discover` as shown in
   [Discover models for offline migrations](model-migrations.md). Discovery returns the annotated
   types in those assemblies plus the types you list explicitly; it does not scan dependent
   assemblies.
2. **Project the target schema.** Each model is projected through the same `DataContextBuilder`
   mapping options your application uses at runtime: physical table and column names, keys,
   nullability, and the storage type *after* value conversion. A `long` property with a converter
   to text becomes a text column, so the DDL follows the stored shape, not the CLR type.
3. **Diff against the last snapshot.** The generator reads the latest snapshot paired with the
   SQL files in your snapshot and migration directories, and compares it with the target schema.
   It does not read the database, so it cannot know whether a table has rows or what values a
   backfill should use.
4. **Receive the artifacts.** The result is a `(Version, Sql, Snapshot)` tuple, or `null` when
   the target schema matches the snapshot. Your code — or the dotnet tool below — writes the artifacts as a versioned pair —
   `00002_add_remark.sql` and `00002_add_remark.snapshot.json` — and keeps both files together in
   source control. An empty history starts at version 1 with an Initial migration.
5. **Review, then apply with goose.** Read the SQL before you commit and apply it; generated SQL
   is editable text. Apply the committed files separately with `goose up`, using the command for
   your provider from [Generate migration history](migration-history.md).

Run the generator whenever models or mappings change, before you apply the migration. Running it
again with an unchanged model returns `null` and writes nothing, which confirms that the history
is in sync with the model.

### What the artifacts contain

The SQL file is a goose migration. Generated history SQL is forward-only: it contains an
`-- +goose Up` section and no Down section, so write a Down yourself only if your process requires
one. The snapshot is a JSON description of the target schema — tables, columns, storage types,
nullability, and keys — and is the comparison base for the next generation. Keep the snapshot
unchanged when you edit generated SQL in a way that still produces the target schema, such as the
rename edit below.

Each migration set — one database or schema scope — uses its own pair of directories for SQL files
and snapshots, with a single writer. Do not share directories across sets. Goose keeps its own
version journal inside the database; the generator only reads your files, so table and column
names, credentials, and connection strings stay out of the generation step. Server providers take
their goose driver and connection from the `GOOSE_DRIVER` and `GOOSE_DBSTRING` environment
variables; keep credentials out of the migration history.

### How providers render the DDL

The dialect classes you use at runtime (`SqliteDialect`, `PostgresDialect`, and so on) own the
provider's SQL rendering, including the two pieces migrations reuse: the column storage-type map
and physical identifier quoting. Each provider package also contains its own migration engine
behind its public `*MigrationHistory` entry point:

1. **Projection.** The provider reads the same entity metadata your `DataContextBuilder` produces,
   then maps each property to a storage type through the dialect's column-type map and quotes
   identifiers with the dialect's quoting — for example `"public"."stock"` in PostgreSQL,
   `` `stock` `` in MySQL and MariaDB, and `[dbo].[stock]` in SQL Server. Migrations add their own
   identifier validation (length limits, control characters) on top of that quoting.
2. **Diff.** The provider compares the projected schema with the latest snapshot, in its own JSON
   format, and chooses the statements for the change (create, add, or — with `removeObjects: true`
   — drop), including its refusals.
3. **Rendering.** Statement templates are provider code, so engine specifics differ: ClickHouse
   scripts carry `-- +goose NO TRANSACTION`, SQLite cannot alter columns in place so its manual
   transitions rebuild tables, and MariaDB reuses the MySQL engine with MariaDB-specific
   rendering and snapshots.

Because projection, diff, and rendering live in the provider, a model change produces the same
logical migration everywhere, but the SQL text — and a few supported transitions — depend on the
provider. Per-provider commands and limits are in
[Generate migration history](migration-history.md).

The dialect keeps two type maps with different jobs: `MakeTypeName` names types in query casts,
while `MakeColumnType` names column storage types for DDL. Where they disagree it is about
cast-only semantics (for example PostgreSQL `uint` casts to `xid` for the `xmin` system column
but stores as `bigint`); precision-bearing types such as `decimal` use the same definition in
both, so a cast cannot lose scale against the column type.

### What the generator refuses

Because generation is offline, the generator refuses transitions that need data knowledge or a
human decision, and reports the table and column in the diagnostic instead of guessing:

- adding a required column to a populated table without a value for existing rows;
- changing the type of an existing column;
- making an existing nullable column required;
- adding a foreign key to an existing column (except through the explicit opt-in APIs).

For these cases, write a manual goose migration, bring the data in line first, and then update the
model and snapshot as described in [Discover models for offline migrations](model-migrations.md).
Removals are the opposite default: pass `removeObjects: true` with the remaining models in a
separate call, and review the data-loss warning above each drop.

### Let the dotnet tool write the pair for you

Skip the program: implement `IMigrationDesignTimeFactory` once in your application assembly, and
the [`nextorm-migrate` dotnet tool](dotnet-tool.md) loads it, calls the provider generator with
your own mapping options, writes the versioned pair, and verifies in CI with `--check` that the
committed history matches the model. Installation, commands, and exit codes are in
[Generate migrations with the dotnet tool](dotnet-tool.md).

## Examples: change the model, get the next DDL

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

With an empty history, generation produces version 1 — an Initial migration with one
`CREATE TABLE` per model, plus the matching snapshot:

```sql
-- +goose Up
CREATE TABLE "main"."inventory" (
    "quantity" INTEGER NOT NULL
);
```

Write the pair as `00001_initial.sql` and `00001_initial.snapshot.json`, review the SQL, and apply
it with `goose -dir migrations/sqlite sqlite3 inventory.db up`. Full provider commands are in
[Generate migration history](migration-history.md).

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

The next generation adds only the new table and leaves the existing one untouched:

```sql
-- +goose Up
CREATE TABLE "main"."audit_log" (
    "stored_number" INTEGER NOT NULL
);
```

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

Generation produces an `ALTER TABLE` addition; no backfill is needed because existing rows read
as `NULL`:

```sql
-- +goose Up
ALTER TABLE "main"."inventory" ADD COLUMN "remark" TEXT;
```

### Add a required field to a populated table

Make the new property non-nullable and generation refuses, naming the table and column: it will
not invent a default for existing rows. Write a manual migration that adds the column, fills it
with a value you choose, and then enforces `NOT NULL`, and update the model in step. The SQLite
walkthrough is in
[Add a required column to a populated SQLite table](model-migrations.md#add-a-required-column-to-a-populated-sqlite-table);
the other providers follow the same shape with their own SQL.

### Remove a field or an entity

Drop the property from the model — or omit the entity from the model list — and generate with
`removeObjects: true`, passing only the remaining models. The generated SQL drops the column or
table behind a data-loss warning. Review the warning and back up your data before you save the
pair and apply it. See
[Remove a managed SQLite table or column](migration-history.md#remove-a-managed-sqlite-table-or-column)
for the step-by-step form.

### Rename a field

Rename the mapped column from `remark` to `memo`. The generator cannot tell a rename from a drop
plus an add, so with `removeObjects: true` it emits both statements with a data-loss warning and
no `RENAME`. If the change is a rename, replace the drop and add in the SQL file with your
provider's rename statement, add the reverse rename in a Down section if you keep one, and save
the generated snapshot unchanged — it describes the target schema, not the transition. The full
procedure is in [Review an ambiguous column rename](model-migrations.md#review-an-ambiguous-column-rename).

### Beyond additions

To introduce a foreign key, opt in explicitly with the provider's `GenerateWithForeignKey` API
instead of `Generate`; see
[Opt in to a PostgreSQL foreign key](model-migrations.md#opt-in-to-a-postgresql-foreign-key).
For sharded models, generate per bucket variant or share one Initial across bucket schemas or
databases; see [Generate a migration for one PostgreSQL bucket](model-migrations.md#generate-a-migration-for-one-postgresql-bucket).
