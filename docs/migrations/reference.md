# Reference and troubleshooting

| Symptom | Action |
|---|---|
| No migration | Rebuild; verify factory, model list, mapping and directories. A matching snapshot is a normal no-op. |
| Unexpected drops | Check the full model list and removal opt-in; stop before applying. |
| Required column or incompatible type refused | Choose a backfill or conversion rule; use [manual SQL](model-migrations.md). |
| Database differs despite successful check | Compare actual catalog and goose journal separately. |
| Missing assembly or factory | Verify output path, full type name and public parameterless constructor. |

[CLI options and exit codes](quickstart.md#run-the-tool); [provider API and discovery](model-migrations.md#write-your-own-generator-program-instead).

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
   It does not read the database, so it cannot know whether a table has rows or what values a
   backfill should use.
4. **Receive the artifacts.** The result is a `(Version, Sql, Snapshot)` tuple, or `null` when
   the target schema matches the snapshot. Your code — or the dotnet tool below — writes the artifacts as a versioned pair —
   `00002_add_remark.sql` and `00002_add_remark.snapshot.json` — and keeps both files together in
   source control. An empty history starts at version 1 with an Initial migration.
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

---

[← Previous: Providers and sharding](providers.md)
