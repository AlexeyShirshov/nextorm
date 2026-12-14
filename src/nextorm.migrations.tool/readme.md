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
from the latest snapshot, so CI can verify that the committed history is in sync. It still creates
missing migration and snapshot directories. Dry-run compares your C# models with the latest
snapshot file only: it does not run `goose status`, connect to a database, or validate the actual
database schema or applied migrations.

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

`--snapshot-only` cannot be combined with `--dry-run`, and `--version` is valid only with
`--snapshot-only`. The mode does not connect to a database, execute SQL, run goose, or change goose
history. The snapshot records the **intended target schema** produced from the models and mapping
options; it does not prove that the database matches it, that manual SQL matches it, or that the
migration was applied. Before accepting a baseline, check the mapping against the real database;
before deploying a manual migration, review both the manual SQL and the target snapshot.
