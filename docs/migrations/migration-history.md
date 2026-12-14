# Generate migration history

See [Schema migrations from C# models](index.md) for the motivation and architecture. Use the migration generators on this page to create a goose SQL file and a schema snapshot from your mapping and to extend the history when the mapping changes. The generators read the local history and don't connect to a database; apply the generated SQL with goose. For model discovery before generation, manual transitions that the generator refuses, foreign-key opt-ins for PostgreSQL, SQL Server, MySQL and MariaDB, and bucket modes, see [Discover models for offline migrations](model-migrations.md).

## Generate a SQLite Initial migration from a model

For a new SQLite database, use `SqliteInitialMigration.Generate<TEntity>` from
`NextORM.Sqlite` with the same `DataContextBuilder` mapping options as your application.
Supply the entity type explicitly; generation doesn't open a database or require a query first.

```csharp
var initial = SqliteInitialMigration.Generate<InventoryItem>(mappingOptions);
Directory.CreateDirectory("migrations/sqlite");
Directory.CreateDirectory("snapshots/sqlite");
File.WriteAllText("migrations/sqlite/00001_initial.sql", initial.Sql);
File.WriteAllText("snapshots/sqlite/00001_initial.json", initial.Snapshot);
```

Review the editable SQL and keep the snapshot with it in source control. If you edit
the SQL, make sure it still produces the schema described by the snapshot. With goose
installed, apply the migration to a new SQLite database:

```shell
goose -dir migrations/sqlite sqlite3 inventory.db up
```

Use this generator only for an empty migration history and one ordinary, non-sharded
table in SQLite's `main` schema. It doesn't discover models, read migration history,
generate follow-up migrations or foreign keys, or support other providers. Computed
columns, identity mappings and other unsupported storage mappings are rejected. The
generated down migration drops the table and its data. This API is separate from the
Scaffold CLI.

## Add a table and a nullable column after Initial

Pass the same `DataContextBuilder`, the contents of the latest snapshot in the SQLite
migration set, and **all** model types in the target schema to `SqliteAdditiveMigration.Generate`.
You can use the Initial snapshot directly. A manual SQL migration without a snapshot does not change the comparison base.

```csharp
var next = SqliteAdditiveMigration.Generate(mappingOptions,
    File.ReadAllText("snapshots/sqlite/00001_initial.json"),
    typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    File.WriteAllText("migrations/sqlite/00003_add_audit.sql", migration.Sql);
    File.WriteAllText("snapshots/sqlite/00003_add_audit.json", migration.Snapshot);
}
```

Choose a new unused version number in the SQL directory, leave prior files unchanged,
and apply with `goose -dir migrations/sqlite sqlite3 inventory.db up`.
If the schemas match, the result is `null`: write neither file. The generator does not
read the database, scan the history directory, or generate Down SQL. It supports only
new ordinary tables and nullable non-key columns on existing tables; changes or
removals of existing columns or keys are not supported.

## Remove a managed SQLite table or column

Call `SqliteAdditiveMigration.GenerateRemovals` explicitly instead of `Generate`.
Pass the latest snapshot and the full set of remaining managed models. Omitting a
managed table or column means dropping it. Review the separate data-loss warning
above each `DROP` in the SQL and back up your data before saving the new SQL and
snapshot pair and applying it with goose as shown above.

`DROP COLUMN` requires SQLite 3.35 or later. This supports ordinary tables and
non-key columns without blocking dependencies. The generator does not inspect the
database, handle dependencies, infer renames, or generate Down SQL. Do not omit
managed objects you intend to keep.

## Track one managed SQLite migration set

Create two dedicated directories for the same SQLite set: one for SQL and one for
snapshots. Pass both paths with the mapping options and full target model list.
Empty history produces Initial for the entire set. Later calls use the latest
snapshot with matching SQL in that set. Manual SQL needs no snapshot but reserves
its version. Do not share these directories across sets or providers.

```csharp
var next = SqliteMigrationHistory.Generate(mappingOptions, "migrations/sqlite",
    "snapshots/sqlite", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/sqlite/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/sqlite/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

When the result is `null`, write nothing. Legacy `<name>.json` snapshots also work
when the stem matches the SQL file. Use one writer per set: the API does not write
files or lock directories. Review both artifacts before applying them with
`goose -dir migrations/sqlite sqlite3 inventory.db up`. Removals require a separate
call with `removeObjects: true` and all remaining models. Review each warning. Do
not mix additions and removals in one call; the SQLite version and dependency
restrictions above still apply. The generated SQL has no Down section.

### Opt in to one foreign key in SQLite Initial

With empty history, call `SqliteMigrationHistory.GenerateWithForeignKey` with the
same directories and both model types. Pass a `SqliteMigrationForeignKey` with the
constraint name and the physical dependent table, dependent column, principal table,
and principal column names, in that order. Both tables must be ordinary managed
tables in `main`, and the referenced column must be the single-column primary key.
The constraint is in the generated CREATE TABLE and matching snapshot. Enable
SQLite foreign key enforcement on connections that write data.

Ordinary `Generate` does not introduce a foreign key. Returning to it after opting in
retains the constraint and its snapshot metadata. The API never changes manual SQL
or history. Adding a constraint to an existing column requires a manual table rebuild;
the generator refuses it rather than emitting replacement SQL.

## Track PostgreSQL migration history

Create dedicated `migrations/postgres` and `snapshots/postgres` directories for one
set. Pass your application's mapping options and all target model types. Empty
history produces Initial; later calls use the last paired PostgreSQL snapshot.
Manual SQL reserves a version but doesn't replace that snapshot. Write nothing on `null`.

```csharp
var next = PostgresMigrationHistory.Generate(mappingOptions, "migrations/postgres",
    "snapshots/postgres", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/postgres/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/postgres/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/postgres postgres "$GOOSE_DBSTRING" up
```

Use dedicated history and a single writer. The API only reads history; review both
artifacts before applying. Target PostgreSQL schemas must already exist (`public`
is the default). This supports ordinary non-sharded tables, new tables and nullable
column additions. For removals without blocking dependencies, call separately with
`removeObjects: true` and all remaining models. Review each data-loss warning and
back up data. Down, rename, FK and complex changes are not generated.

## Track MySQL migration history

Create dedicated `migrations/mysql` and `snapshots/mysql` directories for one
set. Pass your application's mapping options and all target model types. Empty
history produces Initial; later calls use the last paired MySQL snapshot.
Manual SQL reserves a version but doesn't replace that snapshot. Write nothing on `null`.

```csharp
var next = MySqlMigrationHistory.Generate(mappingOptions, "migrations/mysql",
    "snapshots/mysql", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/mysql/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/mysql/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/mysql mysql "$GOOSE_DBSTRING" up
```

Use dedicated history and a single writer. The API only reads history; review both
artifacts before applying. Select the destination database in the DSN; enable `multiStatements=true` for
scripts with multiple statements. Explicitly mapped databases must already exist. This supports ordinary non-sharded tables, new tables and nullable
column additions. For removals without blocking dependencies, call separately with
`removeObjects: true` and all remaining models. Review each data-loss warning and
back up data. Down, rename, and complex changes are not generated. To opt in to a simple FK, see
[Model migrations](model-migrations.md#opt-in-to-a-mysql-foreign-key).

## Track MariaDB migration history

Create dedicated `migrations/mariadb` and `snapshots/mariadb` directories for one
set. Pass your application's mapping options and all target model types. Empty
history produces Initial; later calls use the last paired MariaDB snapshot.
Manual SQL reserves a version but doesn't replace that snapshot. Write nothing on `null`.

```csharp
var next = MariaDbMigrationHistory.Generate(mappingOptions, "migrations/mariadb",
    "snapshots/mariadb", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/mariadb/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/mariadb/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/mariadb mysql "$GOOSE_DBSTRING" up
```

Use dedicated history and a single writer. The API only reads history; review both
artifacts before applying. Select the destination database in the DSN; enable `multiStatements=true` for
scripts with multiple statements. Explicitly mapped databases must already exist. This supports ordinary non-sharded tables, new tables and nullable
column additions. For removals without blocking dependencies, call separately with
`removeObjects: true` and all remaining models. Review each data-loss warning and
back up data. Ordinary `Generate` does not generate Down, renames, foreign keys, or complex changes.
For the separate opt-in API, see [Opt in to a MariaDB foreign key](model-migrations.md#opt-in-to-a-mariadb-foreign-key).

Use the goose `mysql` driver with MariaDB. Keep MySQL and MariaDB snapshots separate: they have different provider tags.

## Track SQL Server migration history

Create dedicated `migrations/sqlserver` and `snapshots/sqlserver` directories for one
set. Pass your application's mapping options and all target model types. Empty
history produces Initial; later calls use the last paired SQL Server snapshot.
Manual SQL reserves a version but doesn't replace that snapshot. Write nothing on `null`.

```csharp
var next = SqlServerMigrationHistory.Generate(mappingOptions, "migrations/sqlserver",
    "snapshots/sqlserver", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/sqlserver/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/sqlserver/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/sqlserver mssql "$GOOSE_DBSTRING" up
```

Use dedicated history and a single writer. The API only reads history; review both
artifacts before applying. Target SQL Server schemas must already exist (`dbo`
is the default). This supports ordinary non-sharded tables, new tables and nullable
column additions. For removals without blocking dependencies, call separately with
`removeObjects: true` and all remaining models. Review each data-loss warning and
back up data. This call does not generate Down, renames, foreign keys, or complex changes.
For explicit foreign-key management, see [model migrations](model-migrations.md#opt-in-to-a-sql-server-foreign-key).

Set `GOOSE_DBSTRING` to a `sqlserver://…?database=…` DSN with the TLS settings required by the target server. Do not store credentials in migration history.

## Track ClickHouse migration history

Create dedicated `migrations/clickhouse` and `snapshots/clickhouse` directories for one
set. Pass your application's mapping options and all target model types. Empty
history produces Initial; later calls use the last paired ClickHouse snapshot.
Manual SQL reserves a version but doesn't replace that snapshot. Write nothing on `null`.

```csharp
var next = ClickHouseMigrationHistory.Generate(mappingOptions, "migrations/clickhouse",
    "snapshots/clickhouse", false, typeof(InventoryItem), typeof(AuditEntry));
if (next is { } migration)
{
    var name = $"{migration.Version:D5}_update_schema";
    using var sql = new StreamWriter(File.Open($"migrations/clickhouse/{name}.sql", FileMode.CreateNew));
    using var snapshot = new StreamWriter(File.Open($"snapshots/clickhouse/{name}.snapshot.json", FileMode.CreateNew));
    sql.Write(migration.Sql);
    snapshot.Write(migration.Snapshot);
}
```

```shell
goose -dir migrations/clickhouse clickhouse "$GOOSE_DBSTRING" up
```

Set `GOOSE_DBSTRING` to `clickhouse://host:9000/database` with the required authentication and TLS. Keep credentials out of history. Create the database first; unqualified tables use the connection database. Use dedicated history and a single writer. Review SQL and the snapshot before applying. This supports ordinary non-sharded MergeTree tables, new tables and non-key column additions. For removals without blocking dependencies, pass `removeObjects: true` separately with all remaining models. Review each data-loss warning and back up data. Down, renames and complex changes are not generated. DDL runs without a transaction.

Use `Generate` for ordinary migrations. To explicitly request a physical foreign key, call `GenerateWithForeignKey` with a `ClickHouseMigrationForeignKey` describing the constraint name and the two physical table/column pairs. The call throws `NotSupportedException` naming the relationship, both for Initial and for a column already in the migration history. It does not contact the database or create or change SQL or snapshots. ClickHouse cannot enforce physical referential integrity; NextORM does not emulate it or substitute a sorting or primary key.

## Add a required column in a managed table

The regular `Generate` refuses required additions without a value for existing rows. For tables guaranteed empty, call `GenerateForEmptyTables` on `PostgresMigrationHistory`, `ClickHouseMigrationHistory`, `SqliteMigrationHistory`, `MySqlMigrationHistory`, `MariaDbMigrationHistory`, or `SqlServerMigrationHistory` with the same directories and full set of models. The generated migration warns you to verify emptiness and keep writes paused until goose finishes. The generator does not query the database. If rows exist or you cannot guarantee emptiness, write a manual migration: add the column as nullable, backfill existing rows with agreed values, then enforce the required type. On SQLite, enforcing the final constraint in a manual migration can require rebuilding the table. Do not rely on CLR or implicit database defaults.
