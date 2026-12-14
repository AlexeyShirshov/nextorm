# Advanced migration scenarios

[Daily development](daily.md) shows how to generate migrations after changing C# models. This guide describes generator limitations and schema snapshots when automatic generation is unavailable.

## Which changes the generator considers

`nextorm-migrate` obtains entity metadata through the factory, uses the application's mapping settings, and compares the resulting schema with the latest JSON snapshot. It does not connect to the database or inspect its contents.

For example, changing a `[Column]` attribute changes the physical column name, and changing a property type may change its storage type. If the effective schema remains unchanged, no migration is generated.

## Automatic generation limitations

| C# model or mapping change | Generator behavior |
|---|---|
| Add an entity or nullable column | Generates a migration for supported models. |
| Add a required column to an existing table | May reject the change because it cannot choose values for existing rows. |
| Change an existing column's storage type | Unsupported conversions require a manual migration. |
| Make a nullable column required | The generator cannot determine how to handle existing NULL values. |
| Rename a column or table | Does not automatically recognize rename intent; may detect a removal and addition. |
| Add a foreign key | Dedicated foreign-key generation modes are not yet exposed by the CLI. |
| Sharded models | Migration generation through the CLI is not yet supported. |

If generation fails, read the diagnostic in the console. Do not enable object removal merely to bypass a generation error: doing so may cause data loss.

## Synchronize the snapshot after a manual migration

If `nextorm-migrate` cannot automatically generate a migration for a C# model change:

1. Add your own SQL file to the migration directory with the next version number.
2. Update the C# models and mapping settings to describe the target schema.
3. Temporarily configure new, empty SQL and snapshot directories in the factory. Keep the original provider, mapping settings and complete entity set.
4. Build the project and run the generator as usual:

   ```shell
   dotnet build
   nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
   ```

   Use your project's assembly path and factory name.

5. Copy only the resulting JSON snapshot into the original snapshot directory. Its name must match the manual migration: for example, `00004_migration.snapshot.json` for `00004_migration.sql`. Do not apply the temporary Initial SQL or add it to the history.
6. Restore the original directories in the factory, build the project and run the generator again. With an unchanged model, it should report `No schema changes`.

The snapshot describes the target schema; it does not prove that the manual migration has been applied or matches that schema. A data-only migration does not require a new snapshot.

## Renaming objects

For example, replacing `[Column("remark")]` with `[Column("memo")]` on the `Remark` property makes the generator detect a missing column and a new one. It does not yet recognize this as a rename.

To preserve existing data, do not apply a generated drop and add. Edit the migration manually while retaining the generated target snapshot, or use the snapshot workflow above for a manual migration.

## Write your own generator program instead

To generate migrations from C# instead of running `nextorm-migrate`, create a console project, reference the `Nextorm.Postgres` provider package and add a project reference to the assembly containing your `Order` and `Customer` models.

In `Program.cs`, use your application's mapping settings and include every managed entity:

```csharp
using NextORM.Core;
using NextORM.Postgres;

var options = new DataContextBuilder().UsePostgres();
var models = new[] { typeof(Order), typeof(Customer) };
var removeObjects = args.Contains("--remove-objects");

var next = PostgresMigrationHistory.Generate(
    options, "migrations/postgres", "snapshots/postgres", removeObjects, models);
if (next is null)
{
    Console.WriteLine("No schema changes.");
    return;
}

var (version, sql, snapshot) = next.Value;
var stem = version == 1 ? "00001_initial" : $"{version:D5}_migration";
Directory.CreateDirectory("migrations/postgres");
Directory.CreateDirectory("snapshots/postgres");
File.WriteAllText($"migrations/postgres/{stem}.sql", sql);
File.WriteAllText($"snapshots/postgres/{stem}.snapshot.json", snapshot);
Console.WriteLine($"Generated version {version}: review the SQL, then apply it with goose.");
```

Run the program from the project directory with `dotnet run`. It writes SQL and a JSON snapshot. If the schema has not changed, no files are created. To explicitly allow object removal, use `dotnet run -- --remove-objects`.

The CLI does not yet support sharded model migrations or dedicated foreign-key generation modes.

---

[← Previous: Existing databases](existing.md) · [Next: Team workflow and CI/CD →](deployment.md)
