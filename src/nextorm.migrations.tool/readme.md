# Nextorm migration generation tool

`nextorm-migrate` generates the next goose migration from C# models at design time. It loads an
`IMigrationDesignTimeFactory` from your application assembly, calls the provider migration
generator with your application's own mapping options, and writes the versioned SQL file and
schema snapshot pair. Review the SQL, then apply it with goose.

```shell
dotnet tool install --global nextorm.migrations.tool
nextorm-migrate --assembly path/to/YourApp.dll
nextorm-migrate --assembly path/to/YourApp.dll --dry-run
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
