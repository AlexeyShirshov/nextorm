# Quick start: a new database

Generate the schema of a new database directly from C# models. NextORM creates SQL and a JSON snapshot; Goose applies the SQL. Use SQLite here so no database server is needed.

Install the .NET 11 SDK and [Goose](https://github.com/pressly/goose). Use matching NextORM 1.1.7 or later package and tool versions.

```shell
dotnet new console -n Shop
cd Shop
dotnet add package nextorm.sqlite
dotnet add package nextorm.migrations.design
dotnet tool install --global nextorm.migrations.tool
```

If the tool is already installed, update it with `dotnet tool update --global nextorm.migrations.tool`. Set `PrivateAssets="all"` on the design package's PackageReference in your project so it does not flow transitively to consumers.

## Describe the model and mapping

Add Models.cs with the following code. Keep the template Program.cs and nullable reference types enabled.

The design-time factory tells the tool which provider, mapping, models and history directories to use. In a real application, reuse the mapping configuration that your data context uses. Keep the factory independent of database connections.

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
        new DataSessionBuilder().UseSqliteSession(),
        MigrationModels.InitializeFromMetadata([typeof(Inventory).Assembly]),
        new MigrationToolSettings(MigrationProviderKind.Sqlite,
            "migrations/sqlite", "snapshots/sqlite"));
}
```

`MigrationModels.InitializeFromMetadata` first initializes metadata for annotated entities in the supplied assembly and then returns everything published in the metadata, so adding another annotated model (or registering one fluently beforehand) does not require editing the factory. See [Daily development](daily.md#select-the-models) for the `Discover` variant, explicit lists and convention-based entities.

## Generate the migration

Run from the Shop project directory:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll
```

Use your actual assembly output path if it differs. The tool selects the only eligible factory in that assembly. It writes `migrations/sqlite/00001_initial.sql` and `snapshots/sqlite/00001_initial.snapshot.json`. Review the generated files.

To check whether the current model requires a migration without creating files, run:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --dry-run
```

Exit code 0 means the model matches its snapshot, 2 means a migration would be generated, and 1 means an error. Ordinary dry-run may create output directories but writes no SQL or snapshot files. It does not check the live database.

## Apply and verify

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
goose -dir migrations/sqlite sqlite3 inventory.db status
```

Goose status reports applied versions. Inspect the database in your SQLite client to verify that the generated inventory table has the required quantity column. Commit the C# model, factory and migration artifacts, not the disposable database.

## Select a factory

The factory can have any name and namespace. Automatic selection considers public, concrete, non-open-generic classes implementing `IMigrationDesignTimeFactory` with public parameterless constructors in the DLL passed to `--assembly`, not in its dependencies. If there are several, the tool lists their full names and exits with code 1. Select the desired migration set explicitly:

```shell
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --factory Shop.ShopMigrationFactory
```

Use separate factories and directories for independent databases or modules; paths are relative to the working directory.

| Option | Meaning |
|---|---|
| `--assembly <path>` | Built application DLL. Required. |
| `--factory <type>` | Full factory type name. Optional; use it to select among multiple factories. |
| `--dry-run` | Evaluate generation without writing SQL or snapshots. |
| `--snapshot-only [--version <n>]` | Record a target snapshot for a manual migration or baseline an existing database. See [Advanced scenarios](model-migrations.md) and [Existing databases](existing.md). |
| `--bucket <id>`, `--bucket-mode <mode>`, `--global-migration-directory <dir>` | Select a sharded migration. See [Providers and sharding](providers.md). |
| `--help` | Show supported options. |

## Applying migrations with other providers

The tool writes files; goose applies them. Run the command for your provider from the same working directory:

| Provider | Command |
|---|---|
| SQLite | `goose -dir migrations/sqlite sqlite3 inventory.db up` |
| PostgreSQL | `goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up` |
| MySQL | `goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up` |
| MariaDB | `goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up` |
| SQL Server | `goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up` |
| ClickHouse | `goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up` |
| libSQL | Apply the reviewed SQL externally against a direct libSQL endpoint (for example with Goose and your endpoint's driver and DSN); generation itself stays offline. See [Providers and sharding](providers.md). |

For SQL Server, set `GOOSE_DBSTRING` to a `sqlserver://…?database=…` DSN with the TLS settings your
server requires; for ClickHouse, to `clickhouse://host:9000/database`, and create the database
first. Keep credentials out of the migration history.

The tool supports ordinary and [sharded migrations](providers.md). Explicit foreign-key and empty-table generation workflows still require a custom C# generator program; see [Advanced scenarios](model-migrations.md#write-your-own-generator-program-instead).

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`PIN-004`](../features/index.md#pin-004) | Model migrations CLI (`nextorm-migrate`) |

---

[← Previous: Overview](index.md) · [Next: Daily development →](daily.md)
