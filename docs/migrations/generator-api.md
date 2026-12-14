# Migration generator API

This guide is for developers building custom generators. The examples below are not `nextorm-migrate` commands. Use application mapping options and the complete model set for each migration history.

## Generate a migration for one PostgreSQL bucket

For a `SchemaPerBucket` mapping, call `GenerateForVariant` with the explicit bucket variant and
models belonging to that migration set. Use the same variant and history for initial and later migrations.

```csharp
using NextORM.Core;
using NextORM.Postgres;

var next = PostgresMigrationHistory.GenerateForVariant(applicationMappingOptions,
    new MappingVariant("52"), migrationDirectory, snapshotDirectory, false, typeof(LedgerEntry));
```

The SQL targets the physical bucket schema (for example, `bucket_52`). Changing the owner alone
requires no new migration. Provision the bucket schema before applying the SQL and select the target
connection yourself. The generator neither contacts shard owners nor moves data. Keep using `Generate`
for ordinary models; do not mix ordinary and bucket models in the same migration history.

## Opt in to a PostgreSQL foreign key

Call `PostgresMigrationHistory.GenerateWithForeignKey` instead of `Generate` and pass
a `PostgresMigrationForeignKey` with the constraint name and the mapped physical schema,
table, and column names for both ends:

```csharp
var key = new PostgresMigrationForeignKey(
    "order_customer", "public", "orders", "customer_id", "public", "customers", "id");
var migration = PostgresMigrationHistory.GenerateWithForeignKey(
    options, sqlDirectory, snapshotDirectory, key, typeof(Order), typeof(Customer));
```

Both tables must be ordinary managed tables in the same database. The columns must have
the same PostgreSQL storage type, and the referenced column must be the sole primary-key
column. Generation works offline; before applying with goose to existing tables, verify
that existing rows satisfy the constraint. Choose a name not used by a manually created
constraint. Composite and cross-shard foreign keys are outside this workflow.

Switch back to `Generate` to stop requesting the constraint. This does not drop or replace
an existing constraint. The snapshot retains previously generated foreign keys; constraints
created only in manual SQL remain outside generator management.

## Opt in to a SQL Server foreign key

Call `SqlServerMigrationHistory.GenerateWithForeignKey` instead of `Generate` and pass
a `SqlServerMigrationForeignKey` with the constraint name and the mapped physical schema,
table, and column names for both ends:

```csharp
var key = new SqlServerMigrationForeignKey(
    "order_customer", "dbo", "orders", "customer_id", "dbo", "customers", "id");
var migration = SqlServerMigrationHistory.GenerateWithForeignKey(
    options, sqlDirectory, snapshotDirectory, key, typeof(Order), typeof(Customer));
```

Both tables must be ordinary managed tables in the same database. The columns must have
the same SQL Server storage type, and the referenced column must be the sole primary-key
column. Generation works offline; before applying with goose to existing tables, verify
that existing rows satisfy the constraint. Choose a name unique within the dependent table’s schema, including manually created
constraints. Composite and cross-shard foreign keys are outside this workflow.

Switch back to `Generate` to stop requesting the constraint. This does not drop or replace
an existing constraint. The snapshot retains previously generated foreign keys; constraints
created only in manual SQL remain outside generator management.

## Opt in to a MySQL foreign key

Call `MySqlMigrationHistory.GenerateWithForeignKey` instead of `Generate`:

```csharp
var key = new MySqlMigrationForeignKey("stock_parent", "", "stock", "parent_id",
    "", "parents", "id");
var migration = MySqlMigrationHistory.GenerateWithForeignKey(options, migrationDirectory,
    snapshotDirectory, key, typeof(Stock), typeof(Parent));
```

Pass physical identifiers and all target models. Empty schema names mean the database
selected by the goose connection. Both tables must be ordinary, non-sharded InnoDB tables
in the same database. The columns must have matching indexable storage types, and the
referenced column must be the sole primary-key column. The opt-in adds the constraint to
SQL and the snapshot for both Initial and existing tables. Before applying with goose,
verify that existing tables use InnoDB and their rows satisfy the constraint.

Ordinary `Generate` adds no new foreign keys. Switching back to `Generate` neither drops
nor replaces the managed constraint; later snapshots retain it. Unmodeled manual constraints
and history are left alone. This workflow does not support composite or cross-shard keys,
other dialects, automatic foreign-key removal or replacement, or complex transitions.

## Opt in to a MariaDB foreign key

Call `MariaDbMigrationHistory.GenerateWithForeignKey` instead of `Generate`:

```csharp
var key = new MySqlMigrationForeignKey("stock_parent", "", "stock", "parent_id",
    "", "parents", "id");
var migration = MariaDbMigrationHistory.GenerateWithForeignKey(options, migrationDirectory,
    snapshotDirectory, key, typeof(Stock), typeof(Parent));
```

Pass physical identifiers and all target models. Empty schema names mean the database
selected by the goose connection. Both tables must be ordinary, non-sharded InnoDB tables
in the same database. The columns must have matching indexable storage types, and the
referenced column must be the sole primary-key column. The opt-in adds the constraint to
SQL and the snapshot for both Initial and existing tables. Before applying with goose,
verify that existing tables use InnoDB and their rows satisfy the constraint.

Ordinary `Generate` adds no new foreign keys. Switching back to `Generate` neither drops
nor replaces the managed constraint; later snapshots retain it. Unmodeled manual constraints
and history are left alone. This workflow does not support composite or cross-shard keys,
other dialects, automatic foreign-key removal or replacement, or complex transitions.

## Share one PostgreSQL Initial across bucket schemas

For one schema-per-bucket model, call `PostgresMigrationHistory.GenerateBucketInitial(options,
52, migrationDirectory, snapshotDirectory, typeof(LedgerEntry))`. Save the returned SQL and
snapshot as `1_initial.sql` and `1_initial.snapshot.json` in the respective shared directories.
The bucket ID selects mapping metadata; neither that ID nor the owner is stored in the artifacts.
Projecting the same unchanged model for another bucket against the shared snapshot returns `null`.
This mode supports only Initial, not Down or later migrations.

Provision each target schema beforehand. Set `GOOSE_DRIVER=postgres` and configure `GOOSE_DBSTRING`
privately. Run the following Bash snippet with `BUCKET` set for each invocation. Keep validation
immediately before goose: `envsub` interpolates raw text, not a SQL parameter. Each bucket uses its
own goose journal but the same migration directory. Do not invoke goose directly with unchecked input.

```bash
bucket=${BUCKET-}
if [[ ! $bucket =~ ^(0|[123456789][0123456789]{0,9})$ ]] ||
   (( 10#$bucket > 2147483647 )); then
    printf '%s\n' 'BUCKET must be a canonical nonnegative 32-bit integer' >&2
    exit 2
fi
BUCKET="$bucket" goose -dir "$migration_dir" -table "goose_bucket_${bucket}" up
```

### Generate a mixed public and bucket upgrade

Call `PostgresMigrationHistory.GenerateMixedBucketUpgrade` with the previous version,
its shared snapshot path, a representative bucket ID, and the public and bucket model
types. Both scopes must have additive changes. The method returns the next version,
two Up scripts and one target snapshot; it does not write files or connect to a database.

Save both SQL scripts with the returned version prefix in separate Goose directories.
Keep the shared Initial SQL in the bucket directory and save the target snapshot once,
outside both SQL directories. Apply the public script once with a dedicated public journal.
Then apply the bucket script to each provisioned bucket with the validated `BUCKET` value
and its own journal, as shown above. Do not point one Goose journal at both directories.

## Share one MySQL or MariaDB Initial across bucket databases

For one schema-per-bucket model, call `MySqlMigrationHistory.GenerateBucketInitial` (or
`MariaDbMigrationHistory.GenerateBucketInitial` for MariaDB) with a representative bucket ID.
Save the returned SQL and snapshot as `1_initial.sql` and `1_initial.snapshot.json` in the
respective shared directories. The bucket ID selects mapping metadata; neither that ID nor the
owner is stored in the artifacts. Projecting the same unchanged model for another bucket against
the shared snapshot returns `null`. This mode supports only Initial, not Down or removals.

Provision each bucket database (for example `bucket_52`) beforehand; the generator does not
create databases or connect to a server. The shared SQL templates the database name as
`bucket_${BUCKET}` and enables goose `envsub` only around the templated statement. Validate
`BUCKET` as a canonical nonnegative 32-bit integer immediately before invoking goose, exactly as
in the PostgreSQL snippet above, and use a separate goose journal per bucket database with the
same migration directory. Use the goose `mysql` driver for both MySQL and MariaDB, and keep
MySQL and MariaDB snapshots separate: they carry different provider tags.

For separate per-bucket histories, call `GenerateForVariant` with an explicit `MappingVariant`
for the bucket. Ordinary `Generate` refuses a sharded model instead of emitting an unbucketed
table: select the variant, bucket or mixed entry point explicitly.

### Generate a mixed connection-database and bucket upgrade

Call `GenerateMixedBucketUpgrade` with the previous version, its shared snapshot path, a
representative bucket ID, and the connection-database and bucket model types. The global model
must map to the connection database (no schema); the bucket model must map to its bucket
database. Both scopes must have additive changes. The method returns the next version, two Up
scripts and one target snapshot; it does not write files or connect to a database. Save both
scripts in separate goose directories, apply the connection-database script once with its own
journal, then apply the templated bucket script to each provisioned bucket database with the
validated `BUCKET` value and its own journal.

A foreign key whose dependent and principal tables land in different bucket databases is
refused before any artifact is produced: MySQL and MariaDB foreign keys cannot cross databases.

## Share one SQL Server Initial across bucket schemas

For one schema-per-bucket model, call `SqlServerMigrationHistory.GenerateBucketInitial` with a
representative bucket ID and save the artifacts as above. The template schema is
`[bucket_${BUCKET}]`; provision each bucket schema beforehand. The `GenerateForVariant`,
ordinary-generation guard and mixed-upgrade rules are the same as for MySQL, except that the
global model maps to `dbo`.

A foreign key between tables whose bucket shards resolve to different databases is refused
before generation; verify the shard connection strings name the intended databases, because two
schemas on one shard database remain a valid single-database foreign key.

## Share one ClickHouse Initial across bucket databases

For one schema-per-bucket model, call `ClickHouseMigrationHistory.GenerateBucketInitial` with a
representative bucket ID and save the artifacts as above. The template database is
``bucket_${BUCKET}``; provision each bucket database beforehand. The generated scripts carry
`-- +goose NO TRANSACTION`, as ordinary ClickHouse migrations do. The `GenerateForVariant`,
ordinary-generation guard and mixed-upgrade rules are the same as for MySQL, except that the
global model maps to the connection database (no schema).

ClickHouse has no physical foreign keys in any mode: ordinary generation never emits one, and
`GenerateWithForeignKey` always refuses with a concrete diagnostic, without touching history.

## Share one SQLite Initial across bucket tables

SQLite has no per-bucket schemas inside one database file. The supported bucket placement is
`BucketPlacementMode.TableSuffix`: each bucket's tables live in `main` with a numeric suffix,
for example `ledger_entries_52`. For one table-suffix model, call
`SqliteMigrationHistory.GenerateBucketInitial` with a representative bucket ID. The shared SQL
templates the table name as `ledger_entries_${BUCKET}` and enables goose `envsub` only around
that statement. Apply it once per bucket into the same database file, validating `BUCKET` as a
canonical nonnegative 32-bit integer immediately before invoking goose and using a separate
goose journal (`-table`) per bucket, so a repeat run for the same bucket is a no-op.

Configuring `BucketPlacementMode.SchemaPerBucket` for SQLite bucket generation is refused with
an explicit diagnostic naming the table-suffix placement; it is never silently mapped to a
non-bucket table. `GenerateForVariant` with a bucket variant and
`GenerateMixedBucketUpgrade` (a `main` model plus a suffixed bucket model) follow the same
rules as the other providers.

## Write your own generator program instead

The `nextorm-migrate` CLI supports ordinary generation. Use a small console program when you need a generator method the CLI does not expose — explicit foreign-key opt-ins, bucket variants
and shared bucket Initial migrations, or empty-table generation — or when your pipeline already
runs a custom generator.

Reference the provider package (here `Nextorm.Postgres`) and call its generator directly. Pass the
same mapping options your application uses and the complete model list, then write the returned
pair yourself:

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

Build and run the program like any console app; pass `--remove-objects` in a separate run when the
change is a removal.

To avoid maintaining a model list in your console program, if one assembly contains
exactly the migration set's models — a dedicated models project, say — scanning it with
`MigrationModels.Discover` (from the `nextorm.migrations.design` package) saves you maintaining a
type list that duplicates the assembly contents, and the list cannot drift when models are added.
Keep these limitations in mind: discovery scans only the assemblies you pass,
includes every annotated type in them, and needs reflection metadata that trimmed applications
may not preserve. When an assembly mixes several migration sets, or the set is small, pass the
types explicitly instead — the dotnet tool's factory always does. The
[snippet below](#discover-models-from-an-assembly-optional)
shows the call.

## Discover models from an assembly (optional)

If you generate migrations from your own console program or a custom tool instead of the
`nextorm-migrate` dotnet tool, and one assembly contains exactly the models of the migration set,
`MigrationModels` (in the `nextorm.migrations.design` package, referenced with `PrivateAssets=all`)
can select them instead of a hand-maintained type list:

```csharp
using NextORM.Core;
using NextORM.Sqlite;

var models = MigrationModels.Discover([typeof(Order).Assembly], typeof(ImportLog));
var next = SqliteMigrationHistory.Generate(
    applicationMappingOptions, migrationDirectory, snapshotDirectory, false, models);
```

Discovery includes closed, non-abstract classes and closed interfaces directly marked with
`[Table]` or `[SqlTable]`, plus any types you list explicitly. It does not scan referenced
assemblies or include unannotated types. When one assembly contains models from several migration
sets, pass the types explicitly instead — and prefer an explicit list in trimmed applications,
where assembly scanning may not see every type. For a complete console program skeleton, see
[Write your own generator program instead](#write-your-own-generator-program-instead).

---

[← Advanced migration scenarios](model-migrations.md)
