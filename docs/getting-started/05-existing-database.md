# Generate models from an existing database

If you have an existing database, use the Nextorm scaffolding tool to generate C# models and a
`RepositoryContext`, then run a query through the generated context. This example uses a sample
SQLite database so you can try it without connecting to an application database. Scaffolding
reads the schema and writes C# files; it doesn't create or migrate the database.

## Before you begin

- Use Linux x64 with glibc 2.38 or later. The published tool for this example is a native executable.
- Install the .NET 11 SDK and the `sqlite3` command-line client.
- Open Bash in a directory where you can create `ShopDemo`. Run all commands from that directory.

## Generate the C# files

1. Install [`Nextorm.Scaffold`](https://www.nuget.org/packages/Nextorm.Scaffold) as a global
   .NET tool:

   ```bash
   dotnet tool install --global Nextorm.Scaffold
   ```

   If Bash can't find `dotnet-nextorm` after installation, add `$HOME/.dotnet/tools` to `PATH`.

2. Create the application that will use the generated files:

   ```bash
   dotnet new console --name ShopDemo --framework net11.0
   ```

3. Add the SQLite provider to the application:

   ```bash
   dotnet add ShopDemo/ShopDemo.csproj package nextorm.sqlite --version 1.0.11
   ```

4. Create a sample database with one product:

   ```bash
   sqlite3 ShopDemo/shop.db <<'SQL'
   CREATE TABLE products (
     id INTEGER PRIMARY KEY,
     name TEXT NOT NULL
   );
   INSERT INTO products (id, name) VALUES (1, 'Notebook');
   SQL
   ```

5. Run the scaffolder:

   ```bash
   dotnet-nextorm scaffold --provider sqlite \
     --database ShopDemo/shop.db --output-dir ShopDemo/Generated \
     --namespace ShopDemo.Data --context ShopRepositoryContext
   ```

   The tool reports `Generated 2 file(s)` followed by the output path. In `ShopDemo/Generated`
   you get `Models/Products.g.cs` with the table and column mappings and
   `ShopRepositoryContext.cs` with a `Products` repository.

## Run a query

1. Replace `ShopDemo/Program.cs` with the following code. The SQLite provider creates the data
   context; the generated `ShopRepositoryContext` uses that same context to run queries:

   ```csharp
   using Microsoft.Data.Sqlite;
   using NextORM.Core;
   using NextORM.Sqlite;
   using ShopDemo.Data;

   var settings = new SqliteConnectionStringBuilder
   {
       DataSource = args[0],
       Mode = SqliteOpenMode.ReadOnly,
   };
   using var connection = new SqliteConnection(settings.ToString());
   connection.Open();

   var builder = new DataSessionBuilder().UseSqliteSession(connection);
   using var dataSession = builder.CreateDataSession();
   var shop = new ShopRepositoryContext(dataSession);
   Console.WriteLine(await shop.Products.CountAsync(CancellationToken.None));
   ```

2. Run the application. It prints `1`, the number of rows in `products`:

   ```bash
   dotnet run --project ShopDemo -- "$PWD/ShopDemo/shop.db"
   ```

## Add model migrations to the existing database

To evolve the existing database from C# model changes without replaying the table creation SQL,
start its migration history with a baseline snapshot instead of an Initial SQL migration.

1. Install the migration tool and add the design-time package to the application:

   ```bash
   dotnet tool install --global nextorm.migrations.tool
   dotnet add ShopDemo/ShopDemo.csproj package nextorm.migrations.design
   ```

2. Add a design-time factory that supplies the same mapping options and the scaffolded model
   (`ShopDemo/ShopMigrationsDesignTime.cs`):

   ```csharp
   using NextORM.Core;
   using ShopDemo.Data;

   public sealed class ShopMigrationsDesignTime : IMigrationDesignTimeFactory
   {
       public MigrationDesignTime CreateMigrationDesignTime() => new(
           new DataSessionBuilder().UseSqliteSession(),
           [typeof(Products)],
           new MigrationToolSettings(
               MigrationProviderKind.Sqlite, "migrations/sqlite", "snapshots/sqlite"));
   }
   ```

3. Build the project and create the baseline snapshot with empty migration and snapshot
   directories:

   ```bash
   dotnet build ShopDemo
   mkdir -p migrations/sqlite snapshots/sqlite
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll --snapshot-only
   ```

   With a single eligible factory `--factory` is optional. The command writes only
   `snapshots/sqlite/00000_baseline.snapshot.json`; it generates no SQL, connects to no database,
   and registers no goose version. The file's version 0 is a local snapshot marker, not a goose
   SQL version. Verify that the scaffolded mapping matches the real database before accepting
   the baseline: the snapshot records the **intended schema** and does not prove database
   equivalence. Running normal generation for the unchanged model reports `No schema changes`:

   ```bash
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll
   ```

4. Add a nullable `Description` property to the `Products` mapping, then generate the first real
   migration:

   ```bash
   nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll
   ```

   The tool writes `migrations/sqlite/00001_migration.sql` and
   `snapshots/sqlite/00001_migration.snapshot.json`: version 1 is the first real diff, with no
   Initial SQL file and no pre-registered goose baseline version. Review the SQL and target
   snapshot, then apply the migration with goose:

   ```bash
   goose -dir migrations/sqlite sqlite3 ShopDemo/shop.db up
   ```

   Goose records version 1 in the database; the existing `products` table and its row are
   preserved and the new nullable column is added. Later supported model changes continue at
   version 2 and the next numbers after the real SQL history.

For a model change that needs manual SQL (for example a required column or a type change), write
the next manual goose SQL file, update the mapping, and run
`nextorm-migrate --assembly ShopDemo/bin/Debug/net11.0/ShopDemo.dll --snapshot-only` (or pass
`--version <n>`) to write the matching `<sql-stem>.snapshot.json`. The mode writes no SQL and does
not modify the database; review both the manual SQL and the target snapshot before deploying.
The tool never runs goose or validates the database schema.

## Next steps

- To select tables or refresh the model after a schema change, see [Scaffolding providers and
  options](../advanced/schema-scaffolding.md).
- To share common queries across services, see [Repositories and application
  context](../guide/37-repositories.md).
