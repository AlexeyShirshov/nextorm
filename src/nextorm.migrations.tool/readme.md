# Nextorm migration generation tool

`nextorm-migrate` generates the next goose migration from C# models at design time. It loads an
`IMigrationDesignTimeFactory` from your application assembly, calls the provider migration
generator with your application's own mapping options, and writes the versioned SQL file and
schema snapshot pair. Review the SQL, then apply it with goose.

```shell
dotnet tool install --global nextorm.migrations.tool
nextorm-migrate --assembly path/to/YourApp.dll
nextorm-migrate --assembly path/to/YourApp.dll --dry-run
nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52 --bucket-mode shared-initial
```

When `--factory` is omitted, the tool selects the single eligible design-time factory in
`--assembly`: a public concrete class with a public parameterless constructor that implements
`IMigrationDesignTimeFactory`. Types in referenced assemblies are not considered. Missing or
ambiguous discovery fails with exit code 1 and writes nothing; the ambiguity message lists the
candidate full names in a deterministic order so you can choose one explicitly.

If one assembly contains several independent migration sets, pass the full factory type name:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.BillingMigrationsDesignTime
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.IdentityMigrationsDesignTime
```

`--assembly` is always required, and explicit `--factory` selection keeps the same behavior as
before. `--dry-run` writes no SQL or snapshot files and exits with code 2 when the model differs
from the latest snapshot, so CI can verify that the committed history is in sync. In ordinary
mode it still creates missing migration and snapshot directories; sharded modes create no output
directories or files with `--dry-run`. Dry-run compares your C# models with the latest snapshot
file only: it does not run `goose status`, connect to a database, or validate the actual database
schema or applied migrations.

## Snapshot-only mode

`--snapshot-only` writes only one JSON snapshot and no SQL. It covers two workflows:

- **Existing history, manual SQL migration.** Add the next manual goose SQL file, update the model
  mapping, and run `nextorm-migrate --assembly path/to/YourApp.dll --snapshot-only`. The target is
  the single unpaired SQL migration at the top of the managed history; the output is
  `<full SQL file name without .sql>.snapshot.json`, keeping leading zeros and the suffix. Pass
  `--version <n>` to select the positive goose SQL version explicitly. Missing target, multiple
  unpaired SQL files, duplicate numeric versions, invalid history, orphan snapshots, and an
  existing snapshot under either recognized name (`.json` or `.snapshot.json`) fail with exit code 1
  and distinct diagnostics without changing history. The SQL file and earlier snapshots are never
  modified. Normal generation then returns `No schema changes` for the aligned model, and a later
  supported change continues at the next version after the manual SQL.
- **Existing database, empty history.** With empty migration and snapshot directories, the same
  command writes exactly `00000_baseline.snapshot.json` (snapshot version 0, not a goose SQL or
  applied version). Nonempty history, including an existing baseline snapshot, is rejected without
  writing. Only this reserved baseline file is recognized by normal generation as the initial
  pairing exception; arbitrary orphan JSON files remain errors. Until real pairs exist, generation
  compares against the baseline; the first generated real diff and its snapshot get version 1.
  Later generation compares with the latest real pair and numbers the next migration as the
  maximum real SQL version plus one. The baseline does not create or apply any Initial SQL and
  does not register a goose version.

In ordinary mode `--snapshot-only` cannot be combined with `--dry-run`, and `--version` is valid
only with `--snapshot-only`. The mode does not connect to a database, execute SQL, run goose, or
change goose history. The snapshot records the **intended target schema** produced from the models
and mapping options; it does not prove that the database matches it, that manual SQL matches it, or
that the migration was applied. Before accepting a baseline, check the mapping against the real
database; before deploying a manual migration, review both the manual SQL and the target snapshot.

## Sharded (bucket) migrations

`nextorm-migrate` generates sharded artifacts for single-bucket variants, shared bucket Initial
migrations and mixed global/bucket upgrades. Configure the same sharding topology your application
uses in the design-time factory (`DataContextBuilder.UseSharding`), then select a mode with
`MigrationToolSettings.Bucket` (`new MigrationBucketSettings(mode, bucketId, globalDirectory)`) or
with the CLI flags. The generator stays offline: it does not connect to a database, provision
buckets, apply SQL, or change goose journals.

| Mode | CLI | Factory `MigrationBucketSettings` | Models |
|---|---|---|---|
| Single-bucket variant | `--bucket 52` or `--bucket 52 --bucket-mode variant` | `new MigrationBucketSettings(MigrationBucketMode.Variant, 52)` | one bucket-local model set |
| Shared initial | `--bucket 52 --bucket-mode shared-initial` | `new MigrationBucketSettings(MigrationBucketMode.SharedInitial, 52)` | exactly one bucket-local model |
| Mixed global + bucket upgrade | `--bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global` | `new MigrationBucketSettings(MigrationBucketMode.MixedUpgrade, 52, "migrations/global")` | exactly two models, in order `[globalModel, bucketModel]` |

```shell
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52 --bucket-mode shared-initial
nextorm-migrate --assembly path/to/YourApp.dll --bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global
```

`--bucket` takes a nonnegative 32-bit integer and defaults to `variant` mode when `--bucket-mode`
is omitted. Factory settings may stand alone, or CLI flags may supply the same values or repeat
matching factory values. Without any shard settings or flags the tool keeps the ordinary path.
Conflicting factory and CLI values, a missing bucket ID, a missing mixed global directory, a
global directory outside mixed mode, wrong model counts, or `RemoveObjects` with shared-initial or
mixed-upgrade fail with exit code 1 and write no artifacts; the tool never falls back to another
mode.

Artifacts use deterministic names and separate histories:

- **Variant:** `00001_initial.sql` + `00001_initial.snapshot.json`, then
  `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json`. The SQL targets the concrete bucket
  (`bucket_52` schema or database, or the suffixed table on SQLite). Re-running the unchanged model
  prints `No schema changes`, exits 0 and rewrites nothing.
- **Shared initial:** `00001_initial.sql` carries the provider template and `-- +goose envsub on`;
  `00001_initial.snapshot.json` stores the template (`bucket_${BUCKET}` or the SQLite table-suffix
  template), not a concrete bucket. Re-running the unchanged model for any bucket prints `No schema
  changes`, exits 0 and rewrites nothing; a changed model after Initial is refused. Shared Initial
  supports only the Initial script, not Down or later migrations.
- **Mixed upgrade:** version `previousVersion + 1` named `NNNNN_mixed.sql` in the global migration
  directory and in the bucket migration directory, plus one `NNNNN_mixed.snapshot.json` in the
  snapshot directory. Both the global and bucket models must have additive changes. Missing
  history, an unpaired or orphan snapshot, a baseline snapshot, a history mismatch, or a change in
  only one scope fails with exit code 1 and writes nothing. Re-running the unchanged model with
  both scopes unchanged prints `No schema changes`, exits 0 and leaves every existing artifact
  byte-identical.

`--dry-run` in a sharded mode evaluates the same selected artifact with the same validation and
prints the pending version: exit `2` when changes are pending, `0` when the selected variant,
shared-initial or mixed-upgrade model is unchanged, `1` on error. It creates no output directories
and writes no files, including the global directory.

`--snapshot-only` is supported in single-bucket variant mode only. With empty migration and
snapshot directories it writes `00000_baseline.snapshot.json`; with existing history it writes
`<sql-stem>.snapshot.json` for the unique unpaired top SQL migration. Combined with `--dry-run`
it evaluates that snapshot without writing (`2` when the snapshot is pending, `1` on error).
Shared-initial and mixed-upgrade refuse `--snapshot-only` and the combination with `--dry-run`
with exit code 1 without writing. `--version` is not supported in sharded bucket modes.

Supported bucket layouts:

| Provider | Supported bucket layout | Global scope |
|---|---|---|
| PostgreSQL | schema `bucket_<id>` (`SchemaPerBucket`) | connection schema for mixed (`public`) |
| SQL Server | schema `bucket_<id>` (`SchemaPerBucket`) | `dbo` |
| MySQL | database `bucket_<id>` (`SchemaPerBucket`) | connection database |
| MariaDB | database `bucket_<id>` (`SchemaPerBucket`); own snapshot tag | connection database |
| ClickHouse | database `bucket_<id>` (`SchemaPerBucket`) | connection database |
| SQLite | table suffix `<table>_<id>` in `main` (`TableSuffix`) | `main` |

Unsupported combinations fail explicitly: SQLite `BucketPlacementMode.SchemaPerBucket` is refused
for all three modes (use `TableSuffix`), and ClickHouse has no physical foreign keys in any mode.
Sharded generation does not emit foreign keys; cross-shard foreign keys remain restricted (direct
provider APIs refuse foreign keys across different bucket databases). Explicit foreign-key
opt-ins and empty-table generation remain custom generator API workflows.

Provision each bucket schema/database/table yourself and choose the target connection for goose.
Apply the global script once and the templated bucket script per bucket with a validated `BUCKET`
and a separate goose journal per bucket; see the migration guides in the documentation for complete
factory, apply and journal examples.
