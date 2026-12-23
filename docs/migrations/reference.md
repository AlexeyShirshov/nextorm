# Troubleshooting

Use this guide when `nextorm-migrate` does not create an expected migration, fails, or proposes an unwanted schema change.

## No migration is generated

The console message `No schema changes` means the generator found no difference between the current model schema and the latest JSON snapshot. This is normal when the schema has not changed.

If you expected a migration, run `dotnet build` and check that:

- `--assembly` points to the current build output.
- The factory includes the changed entity (for discovery, check the selected assemblies and table attributes; list unannotated POCOs explicitly) and uses the application's mapping settings.
- The factory specifies the SQL and snapshot directories for the intended migration set.

A C# code change does not always change the schema: renaming a property while retaining its mapped column name may not require a migration.

## Assembly or factory not found

Check that the project builds and `--assembly` points to an existing DLL. If the assembly contains several eligible factories, the tool lists them; specify the full name of the intended factory in `--factory`. If exactly one exists, omit the option. The class must be public, non-abstract, implement `IMigrationDesignTimeFactory`, and have a public parameterless constructor.

See the [quick start](quickstart.md) for a factory and invocation example.

## The generator rejects a model change

For example, adding a required property to an existing SQLite table can produce:

```text
Cannot add required column "main"."inventory"."reorder_level" without a value for existing rows.
```

The generator does not read database contents and cannot decide what values existing rows should receive. If the change is needed, follow the manual migration and JSON snapshot workflow in [Advanced migration scenarios](model-migrations.md).

For other unsupported changes, such as a storage type change or tightened nullability, inspect the generator's diagnostic.

## The generator proposes dropping a table or column

If the removal was not intended, do not apply the migration. Check the factory's entity list, attributes and mapping settings. For example, omitting a previously included entity type can be interpreted as removing its table. Enable `removeObjects` only for intentional removals.

## The CI check returns a nonzero exit code

With `--dry-run`, exit code 2 means pending schema changes and exit code 1 means an error. In the first case, generate the missing migration; in the second, read the console diagnostic and resolve the error. See [Check migrations in CI](deployment.md).

Exit code 0 confirms that the current model schema matches the latest snapshot, not the live database. If the database differs from the expected schema, separately check which migrations were applied.

## A snapshot-only run fails

With existing history, check that exactly one SQL migration at the top of the history has no snapshot, that the filename version is unique, and that the existing snapshots correspond to their SQL files. Do not rename older snapshots to bypass an error. A baseline requires empty history. See [Advanced scenarios](model-migrations.md#synchronize-the-snapshot-after-a-manual-migration).

## A sharded run fails

Check that the factory uses the intended topology, provider and history directories. Check the bucket ID and mode, model count and order, and matching factory/CLI settings. Shared Initial does not support changed models after creation; mixed-upgrade needs additive changes in both scopes and existing shared history. See [Providers and sharding](providers.md).

---

[← Previous: Providers and sharding](providers.md)
