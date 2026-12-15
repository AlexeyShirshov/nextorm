# Adopt migrations in an existing project

To start using NextORM Migrations with an existing database, first record the current mapped schema as a baseline. This lets the generator calculate subsequent changes instead of trying to create tables that already exist.

## Create a baseline

1. If you already have NextORM models, use their actual mapping configuration. Otherwise use [Scaffold](../advanced/schema-scaffolding.md) to generate models from the existing database. Review the mapping against the database: table and column names, types, nullability, keys and managed objects.
2. Install the migration tool and design package, and configure the design-time factory as in [Quick start](quickstart.md). Use new empty migration and snapshot directories for this history.
3. Build the application and create the snapshot without SQL, using its actual DLL path:

   ```shell
   dotnet build
   nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --snapshot-only
   ```

The tool writes `00000_baseline.snapshot.json` in the snapshot directory. It creates no Initial SQL and does not register any version in Goose. Version 0 is only the baseline of the generator's local history.

## Generate the first real migration

After creating the baseline, ordinary generation returns `No schema changes` until you change the effective schema. For example, add a nullable property to a mapped C# entity, build the project and run:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll
```

The tool writes `00001_migration.sql` and `00001_migration.snapshot.json`. Review them and apply the SQL with Goose to the existing database; no dummy Initial or manually registered Goose version is required. For later changes, the next version follows the latest SQL history.

The baseline is a declaration of the intended starting schema, not a comparison with the real database. The tool neither connects to it nor imports the history of another migration system. Choose a new independent history rather than copying old migration version numbers. If a history already exists, use the [manual migration snapshot workflow](model-migrations.md#synchronize-the-snapshot-after-a-manual-migration) instead; a baseline cannot overwrite that history.

---

[← Previous: Daily development](daily.md) · [Next: Advanced migration scenarios →](model-migrations.md)
