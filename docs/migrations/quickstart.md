# Quick start: a new database

Start with a disposable empty SQLite database and an inventory model. This avoids needing a database server. Install the .NET SDK compatible with the release and [goose](https://github.com/pressly/goose). Run the commands from your project directory. Use the same released version of the tool, design package and provider.

```shell
dotnet new console -n Shop
cd Shop
dotnet add package nextorm.sqlite
dotnet add package nextorm.migrations.design
dotnet tool install --global nextorm.migrations.tool
```

Add the following to a new file Models.cs (keep the template Program.cs). Enable nullable reference types in the project.

Create a public, non-abstract class implementing `IMigrationDesignTimeFactory`, with a public parameterless constructor (the implicit constructor is sufficient here). Choose any class name and namespace: `ShopMigrationFactory` and `Shop` below are just examples, not names required by NextORM. The tool loads the type specified by `--factory` and calls `CreateMigrationDesignTime()` to obtain its settings.

```csharp
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Sqlite;

namespace Shop;

[Table("inventory")]
public sealed class Inventory
{
    [Column("quantity")]
    public int Quantity { get; set; }
}

public sealed class ShopMigrationFactory : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder().UseSqlite(),
        [typeof(Inventory)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite"));
}
```

## Generate the migration

Build the project and use the actual target framework directory printed by the build (replace TFM below). Run the commands individually: the optional trial run is expected to return exit code 2 when the migration is needed.

```shell
dotnet build

# Optional: dry run without writing migration files
nextorm-migrate --assembly bin/Debug/TFM/Shop.dll --factory Shop.ShopMigrationFactory --check

# Generate the migration and snapshot
nextorm-migrate --assembly bin/Debug/TFM/Shop.dll --factory Shop.ShopMigrationFactory
```

On empty migration history, the trial run returns 2 because the Initial migration is needed. Exit code 0 means the model already matches the latest snapshot; exit code 1 means an error (resolve it before generating). The trial run does not write SQL or snapshot files, although it may create their directories. It does not access the database or execute SQL.

After successful generation, review the Initial SQL and its matching JSON snapshot in the configured directories. There is no need to run the trial again immediately after generation. Its main use is in [CI/CD](deployment.md), to detect model changes without corresponding migrations.

## Apply and verify the migration in the database

Once you have reviewed the SQL, use Goose to apply it to the SQLite database:

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
goose -dir migrations/sqlite sqlite3 inventory.db status
```

The status command shows which SQL migration versions are recorded as applied in the database. To verify the actual schema, open `inventory.db` in a SQLite client and execute:

```sql
PRAGMA table_info('inventory');
```

The result should include the `quantity` column with type `INTEGER` and `notnull = 1`. Goose status alone does not verify the actual schema either. Commit the model, factory, SQL and snapshot, not the disposable database. Continue with [daily development](daily.md).

## Tool configuration and other providers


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
- **A CI gate for drift.** `--check` generates in memory, writes no migration or snapshot files, and exits with code 2
  when the model differs from the latest snapshot. CI fails when someone changes models without
  committing the generated migration pair.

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

Implement `IMigrationDesignTimeFactory` in the project that owns the models. Give the public, non-abstract factory any name, with a public parameterless constructor. It returns the mapping options, the complete target model list and the provider settings. For example, a PostgreSQL factory can be called `PostgresMigrationFactory` in the `YourApp` namespace:

```csharp
using NextORM.Core;
using NextORM.Postgres;

namespace YourApp;

public sealed class PostgresMigrationFactory : IMigrationDesignTimeFactory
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

Run the tool against the built application assembly:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.PostgresMigrationFactory
```

The following options control the run:

| Option | Meaning |
|---|---|
| `--assembly <path>` | Built assembly that contains the factory type. Required. |
| `--factory <type>` | The exact full name of your factory type, including its namespace if declared (e.g. `Shop.ShopMigrationFactory`). Required. |
| `--check` | Write no migration or snapshot files (directories may be created); exit with code 2 when schema changes are pending. |
| `--help` | Print the usage line. |

The tool completes in this order:

1. Loads the assembly and resolves its dependencies next to it.
2. Creates the factory instance and reads the design-time settings.
3. Creates the migration and snapshot directories when they do not exist.
4. Calls the provider generator selected in the settings, with removals when `RemoveObjects` is set.
5. Writes the pair as `00001_initial.sql` + `00001_initial.snapshot.json` for version 1, or
   `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json` for later versions — or reports
   `No schema changes` and writes nothing when the model matches the latest snapshot.

Exit codes let scripts branch on the outcome:

| Exit code | Meaning |
|---|---|
| 0 | A migration pair was written, or the model matches the latest snapshot. |
| 1 | The run failed: bad arguments, a missing assembly or factory, or a generator diagnostic. Read the message on stderr before retrying. |
| 2 | `--check` only: schema changes are pending and no migration or snapshot files were written. |

In CI, run the check after building your application, so a model change without a committed
migration fails the build:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.PostgresMigrationFactory --check
```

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
factory sets `RemoveObjects: true`. It does not expose the specialized generator entry points:
bucket variants and shared bucket Initial migrations, explicit foreign-key opt-ins, and
empty-table generation still call the provider APIs from your own code. See
[Write your own generator program instead](model-migrations.md#write-your-own-generator-program-instead)
in Advanced migration scenarios for a complete console program and those workflows.

The tool loads a built assembly; it does not build your project for you. Build first, then run the
tool, and review the generated SQL before you commit the pair and apply it with goose.

---

[← Previous: Overview](index.md) · [Next: Daily development →](daily.md)
