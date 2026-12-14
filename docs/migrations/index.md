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

Generation is a pipeline from C# types to a goose SQL file. The provider's dialect supplies the
column-type map and identifier quoting, and its migration engine renders the schema difference
as SQL.

1. **Collect the models.** Pass every target entity type explicitly — from your own program, or
   from the design-time factory the dotnet tool loads. The list is the complete migration set;
   generation assumes nothing about models you did not pass. In your own program you can
   alternatively let `MigrationModels.Discover` select the annotated types from an assembly that
   contains exactly the set — see [Advanced migration scenarios](model-migrations.md).
2. **Project the target schema.** Each model is projected through the same `DataContextBuilder`
   mapping options your application uses at runtime: physical table and column names, keys,
   nullability, and the storage type *after* value conversion. A `long` property with a converter
   to text becomes a text column, so the DDL follows the stored shape, not the CLR type.
3. **Diff against the last snapshot.** The generator reads the latest snapshot paired with the
   SQL files in your snapshot and migration directories, and compares it with the target schema.
   With no real pairs yet, it compares against the reserved `00000_baseline.snapshot.json` created
   for an existing database. It does not read the database, so it cannot know whether a table has
   rows or what values a backfill should use.
4. **Receive the artifacts.** The result is a `(Version, Sql, Snapshot)` tuple, or `null` when
   the target schema matches the snapshot. Your code — or the dotnet tool below — writes the artifacts as a versioned pair —
   `00002_add_remark.sql` and `00002_add_remark.snapshot.json` — and keeps both files together in
   source control. An empty history without a baseline starts at version 1 with an Initial
   migration; with a baseline snapshot, the first generated real diff and its snapshot start at
   version 1 without an Initial SQL file.
5. **Review, then apply with goose.** Read the SQL before you commit and apply it; generated SQL
   is editable text. Apply the committed files separately with `goose up`, using the command for
   your provider from [Apply the migration with goose](#apply-the-migration-with-goose) below.

Run the generator whenever models or mappings change, before you apply the migration. Running it
again with an unchanged model returns `null` and writes nothing, which confirms that the history
is in sync with the model.

### What the artifacts contain

The SQL file is a goose migration. Generated history SQL is forward-only: it contains an
`-- +goose Up` section and no Down section, so write a Down yourself only if your process requires
one. The snapshot is a JSON description of the target schema — tables, columns, storage types,
nullability, keys, and provider-specific metadata or explicitly managed foreign keys — and is the
comparison base for the next generation. It records the **intended schema** from your models and
mapping options; it does not prove that an existing database, manual SQL, or applied migration
matches it. Keep the snapshot unchanged when you edit generated SQL in a way that still produces
the target schema, such as the rename edit below.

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
provider. Per-provider limits are summarized in the refusal list below; the goose commands are
in [Apply the migration with goose](#apply-the-migration-with-goose).

The dialect keeps two type maps with different jobs: `MakeTypeName` names types in query casts,
while `MakeColumnType` names column storage types for DDL. Where they disagree it is about
cast-only semantics (for example PostgreSQL `uint` casts to `xid` for the `xmin` system column
but stores as `bigint`); precision-bearing types such as `decimal` use the same definition in
both, so a cast cannot lose scale against the column type.

### What the generator refuses

Because generation is offline, the generator refuses transitions that need data knowledge or a
human decision, and reports the table and column in the diagnostic rather than choosing a rule
for you:

- adding a required column to a populated table without a value for existing rows;
- changing the type of an existing column;
- making an existing nullable column required;
- adding a foreign key to an existing column (except through the explicit opt-in APIs).

For these cases, write a manual goose migration, bring the data in line first, and then update the
model and snapshot as described in [Advanced migration scenarios](model-migrations.md).
Removals are the opposite default: pass `removeObjects: true` with the remaining models in a
separate call, and review the data-loss warning above each drop.

## Generate migrations with the dotnet tool

Use the `nextorm-migrate` dotnet tool to generate the next migration without writing a program in
your project. The provider generators are library APIs: they return the SQL and snapshot in memory,
and your code writes the files. Every project ends up repeating the same small program — call
`Generate`, handle the unchanged case, create the directories, and write the versioned pair. The
tool replaces that program: it loads a design-time factory from your built assembly, calls the
provider generator with your application's own mapping options, and writes the pair for you.

The tool does not apply migrations and does not connect to a database. You still review the
generated SQL and apply it with goose, as described in the architecture above.

### Why use the tool

- **One setup instead of a program per project.** Without the tool, each project carries a console
  program (or a `dotnet run` snippet) that duplicates directory creation, version naming, and pair
  writing for its provider.
- **Your real mapping options.** A generic tool cannot reconstruct your `DataContextBuilder` —
  fluent mappings, converters, naming conventions, and sharding topology live in your code. The
  factory pattern closes that gap: your assembly supplies the exact options your data context
  uses, so the generated DDL cannot silently diverge from the runtime mapping.
- **A CI gate for drift.** `--dry-run` generates in memory, writes no SQL or snapshot files, and
  exits with code 2 when the model differs from the latest snapshot. CI fails when someone changes
  models without committing the generated migration pair.

### Install the tool

Install the tool globally:

```shell
dotnet tool install --global nextorm.migrations.tool
```

Use a tool version from the same release train as your provider packages. To update later, run:

```shell
dotnet tool update --global nextorm.migrations.tool
```

### Add the design-time factory

Reference the design-time API package with `PrivateAssets=all`, so it stays out of the runtime
application:

```xml
<PackageReference Include="nextorm.migrations.design" PrivateAssets="all" />
```

Implement `IMigrationDesignTimeFactory` once for each migration set, in the project that owns the
models. The factory is a public class with a public parameterless constructor; it returns the
mapping options, the complete target model list, and the provider settings. An assembly can hold
several factories, one per independent migration set; a single factory needs no explicit
selection:

```csharp
using NextORM.Core;
using NextORM.Postgres;

public sealed class MigrationsDesignTime : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        MakeOptions(),
        [typeof(Order), typeof(Customer)],
        new MigrationToolSettings(
            MigrationProviderKind.Postgres, "migrations/postgres", "snapshots/postgres"));

    private static DataContextBuilder MakeOptions() => new DataContextBuilder().UsePostgres();
}
```

Build the project so the tool can load the resulting assembly. Relative directories in the
settings are resolved from the working directory you run the tool in.

### Run the tool

Run the tool against the built application assembly. When the assembly contains exactly one
eligible design-time factory, `--factory` is optional:

```shell
nextorm-migrate --assembly path/to/YourApp.dll
```

Without `--factory`, the tool selects the only eligible factory in `--assembly`: a public
concrete class with a public parameterless constructor that implements
`IMigrationDesignTimeFactory`. It scans only the named assembly, not its dependencies. If the
assembly has no eligible factory or more than one, the run fails with exit code 1, writes no
migration or snapshot files, and the ambiguity message lists the candidate full type names in a
deterministic order.

The following options control the run:

| Option | Meaning |
|---|---|
| `--assembly <path>` | Built assembly that contains the factory type. Required. |
| `--factory <type>` | Full factory type name, including its namespace. Optional. Pass it to select one factory when the assembly contains several migration sets; explicit selection keeps the same behavior. |
| `--dry-run` | Write no SQL or snapshot files; exit with code 2 when schema changes are pending. Missing migration and snapshot directories are still created. |
| `--snapshot-only` | Write only the target JSON snapshot; write no SQL and do not connect to a database. Targets the unique unpaired top SQL migration, or creates `00000_baseline.snapshot.json` in empty migration and snapshot directories. Cannot be combined with `--dry-run`. |
| `--version <n>` | Positive goose SQL version for `--snapshot-only`. Optional when exactly one unpaired top SQL migration exists; the selected SQL must still be the top of a valid managed history. |
| `--help` | Print usage and factory selection guidance. |

The tool completes in this order:

1. Loads the assembly and resolves its dependencies next to it.
2. Selects the factory: an explicit `--factory` wins; otherwise the assembly must contain exactly
   one eligible factory. Only the selected type is instantiated.
3. Creates the factory instance and reads the design-time settings.
4. Creates the migration and snapshot directories when they do not exist. This also happens with
   `--dry-run`; dry-run writes no SQL or snapshot files. In `--snapshot-only` mode the directories
   are created only after a successful snapshot computation; failures in that mode write nothing.
5. Calls the provider generator selected in the settings, with removals when `RemoveObjects` is set.
   With `--snapshot-only`, it instead computes the full target snapshot without diffing or writing
   SQL.
6. Writes the pair as `00001_initial.sql` + `00001_initial.snapshot.json` for version 1 without a
   baseline, or `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json` for later versions and for
   the first real diff after a baseline — or reports `No schema changes` and writes nothing when
   the model matches the latest snapshot. In `--snapshot-only` mode it writes only the snapshot:
   `<sql-stem>.snapshot.json` for a manual target, or `00000_baseline.snapshot.json` for empty
   history.

If factory selection, factory creation, or reading its settings fails, the tool creates no
migration or snapshot directories or files.

Exit codes let scripts branch on the outcome:

| Exit code | Meaning |
|---|---|
| 0 | A migration pair or snapshot was written, or the model matches the latest snapshot. |
| 1 | The run failed: bad arguments, a missing assembly, no eligible factory, an ambiguous or unknown factory, a generator diagnostic, or an invalid/blocked snapshot-only request. Read the message on stderr before retrying. |
| 2 | `--dry-run` only: schema changes are pending and no SQL or snapshot files were written. |

`--dry-run` is an offline comparison of your C# models with the latest snapshot file, not a
database check. It does not run `goose status`, inspect applied migration versions, connect to a
database, or validate the actual database schema.

### Snapshot-only: manual SQL and existing databases

`--snapshot-only` writes only the JSON snapshot for your current models and mapping options. It
does not write SQL, connect to a database, execute SQL, or run goose.

Two workflows share the mode:

- **Manual migration in an existing history.** Keep every earlier migration as a valid SQL and
  snapshot pair (a recognized baseline may precede them). Add the next manual goose SQL file,
  update the model mapping, and run:

  ```shell
  nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only
  nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only --version 2
  ```

  The target is the unique unpaired SQL migration at the top of the managed history. The file is
  named `<full SQL file name without .sql>.snapshot.json`, preserving leading zeros and the
  suffix (for example `00002_add_priority.snapshot.json`). `--version <n>` selects the positive
  goose SQL version explicitly; the selected SQL must still be the unpaired top of a valid
  history. A missing target, multiple unpaired SQL files, duplicate numeric versions, invalid
  history, an orphan snapshot, or an existing snapshot under either recognized name (`.json` or
  `.snapshot.json`) fails with exit code 1 and a distinct diagnostic without changing history.
  The manual SQL and earlier snapshots are not modified. Normal generation then reports
  `No schema changes`; a later supported change continues after the manual SQL version. Use this
  instead of generating a temporary Initial snapshot in separate directories and copying it.

- **Baseline for an existing database.** With empty migration and snapshot directories, the same
  command writes exactly `00000_baseline.snapshot.json`. Its local snapshot version is 0; it is
  not a goose SQL or applied migration version. Any nonempty history, including an existing
  baseline snapshot, is rejected without writing. Only this reserved file is recognized by normal
  generation as the initial pairing exception; arbitrary orphan JSON snapshots remain errors.
  While no real SQL/snapshot pair exists, normal generation compares the model with the baseline;
  the first generated real diff and its snapshot receive version 1, without an Initial SQL file.
  Real migrations after the baseline form SQL/snapshot pairs, with the next version equal to the
  maximum real SQL version plus one. The complete walkthrough for a populated SQLite database is
  in [Generate models from an existing database](../getting-started/05-existing-database.md).

The snapshot records the **intended target schema** derived from your models and effective mapping
options, including provider-specific metadata and supported mapping variants; it does not prove
that the database matches the model, that manual SQL matches the snapshot, or that SQL was
applied. Before accepting a baseline, verify the mapping against the real database. Before
deploying a manual migration, review both the manual SQL and the target snapshot. Outside
`--snapshot-only`, explicit foreign-key and bucket-variant workflows remain provider library APIs;
the tool does not expose those specialized entry points.

In CI, run the check after building your application, so a model change without a committed
migration fails the build. If the assembly has a single factory, omit `--factory`; for multiple
migration sets, pass the same `--factory` you use for generation:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --dry-run
```

### Multiple migration sets in one assembly

Each migration set — one database or schema scope — needs its own `IMigrationDesignTimeFactory`
implementation and its own SQL and snapshot directory pair. With two factories in the assembly,
automatic discovery is ambiguous, so pass the full type name for each set explicitly:

```csharp
public sealed class BillingMigrationsDesignTime : IMigrationDesignTimeFactory { /* ... */ }

public sealed class IdentityMigrationsDesignTime : IMigrationDesignTimeFactory { /* ... */ }
```

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.BillingMigrationsDesignTime
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.IdentityMigrationsDesignTime --dry-run
```

Keep each set's directories separate; never point both factories at the same migration and
snapshot directories.

### Apply the migration with goose

The tool writes files; goose applies them. Run the command for your provider from the solution directory:

| Provider | Command |
|---|---|
| SQLite | `goose -dir migrations/sqlite sqlite3 inventory.db up` |
| PostgreSQL | `goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up` |
| MySQL | `goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up` |
| MariaDB | `goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up` |
| SQL Server | `goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up` |
| ClickHouse | `goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up` |

For SQL Server, set `GOOSE_DBSTRING` to a `sqlserver://…?database=…` DSN with the TLS settings your
server requires; for ClickHouse, to `clickhouse://host:9000/database`, and create the database
first. Keep credentials out of the migration history.

### Know the limits

The tool calls ordinary `Generate` for the provider in its settings, including removals when the
factory sets `RemoveObjects: true`; `--snapshot-only` computes the same full target projection and
serialization without diffing or writing SQL. The tool does not expose the specialized generator
entry points: bucket variants and shared bucket Initial migrations, explicit foreign-key opt-ins,
and empty-table generation still call the provider APIs from your own code (the provider
`GenerateSnapshotOnlyForVariant` and `GenerateSnapshotOnlyWithForeignKey` APIs cover the
corresponding snapshot-only workflows). See
[Write your own generator program instead](model-migrations.md#write-your-own-generator-program-instead)
in Advanced migration scenarios for a complete console program and those workflows.

The tool loads a built assembly; it does not build your project for you. Build first, then run the
tool, and review the generated SQL before you commit the pair and apply it with goose.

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
with a value you choose, and then enforces `NOT NULL`, update the model in step, and write the
target snapshot with `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only`. The SQLite
walkthrough is in
[Add a required column to a populated SQLite table](model-migrations.md#add-a-required-column-to-a-populated-sqlite-table);
the other providers follow the same shape with their own SQL.

### Remove a field or an entity

Drop the property from the model — or omit the entity from the model list — and generate with
`removeObjects: true`, passing only the remaining models. The generated SQL drops the column or
table behind a data-loss warning. Review the warning and back up your data before you save the
pair and apply it.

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
