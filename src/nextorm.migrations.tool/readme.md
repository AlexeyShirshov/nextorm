# Nextorm migration generation tool

`nextorm-migrate` generates the next goose migration from C# models at design time. It loads an
`IMigrationDesignTimeFactory` from your application assembly, calls the provider migration
generator with your application's own mapping options, and writes the versioned SQL file and
schema snapshot pair. Review the SQL, then apply it with goose.

```shell
dotnet tool install --global nextorm.migrations.tool
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.MigrationsDesignTime
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.MigrationsDesignTime --check
```

`--check` writes nothing and exits with code 2 when the model differs from the latest snapshot,
so CI can verify that the committed history is in sync.
