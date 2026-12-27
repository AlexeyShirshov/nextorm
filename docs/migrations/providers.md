# Providers and sharding

Choose the provider in the design-time factory. Keep a separate SQL and snapshot history per provider and independent migration set: the same C# property can have a different physical storage type in another database.

Six migration providers support the ordinary CLI and the three sharded modes below. libSQL supports the ordinary CLI (including `--snapshot-only`) only; sharded generation refuses the libSQL provider. For runtime topology and the shard key, see [Sharding and horizontal partitioning](../guide/35-sharding-and-horizontal-partitioning.md).

## Choose a sharded migration workflow

| Goal | Mode |
|---|---|
| Generate a concrete migration history for one bucket | `--bucket 52` (or `--bucket-mode variant`) |
| Generate one Initial template for every bucket | `--bucket 52 --bucket-mode shared-initial` |
| Upgrade both a global model and a bucket model in one release | `--bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global` |

Use the topology your application already uses in the design-time factory. The generator does not connect to any shard, provision databases or schemas, move data or apply migrations.

## Migrate one bucket

Use variant mode when each bucket needs its own SQL and snapshot history. For example, in a PostgreSQL application named Ledger, use this model and design-time factory. Here the example topology has 128 buckets; replace it with your runtime topology (no real connection is opened).

```csharp
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.Postgres;

[Table("ledger_entries")]
[ShardKey(nameof(Id))]
public sealed class LedgerEntry
{
    [Key]
    [Column("entry_id")]
    public int Id { get; set; }

    [Column("description")]
    public string Description { get; set; } = "";
}

public sealed class LedgerMigrations : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime()
    {
        var topology = new ShardTopology(128, BucketPlacementMode.SchemaPerBucket);
        topology.AddShard("west", "Host=west.invalid;Database=ledger");
        var options = new DataSessionBuilder().UsePostgresSession().UseSharding(topology);

        return new MigrationDesignTime(options, [typeof(LedgerEntry)],
            new MigrationToolSettings(MigrationProviderKind.Postgres,
                "migrations/bucket-52", "snapshots/bucket-52"));
    }
}
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52
```

This creates version 1 SQL and a snapshot for schema `bucket_52`. For later changes, keep the same bucket ID and history directories. To target another bucket, configure separate directories for its SQL and snapshots; the CLI does not automatically append the bucket ID to directory names.

If a factory is dedicated to one bucket, put the selection into its settings instead of repeating CLI options:

```csharp
new MigrationToolSettings(MigrationProviderKind.Postgres,
    "migrations/bucket-52", "snapshots/bucket-52")
{
    Bucket = new MigrationBucketSettings(MigrationBucketMode.Variant, 52)
}
```

Then the plain `nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll` command selects bucket 52.

## Generate one Initial shared by all buckets

Use shared-initial mode when every bucket has the same initial schema. Start with exactly one bucket-local model (LedgerEntry) and new empty shared directories. In the factory above change the MigrationToolSettings argument to:

```csharp
new MigrationToolSettings(MigrationProviderKind.Postgres,
    "migrations/ledger", "snapshots/ledger")
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52 --bucket-mode shared-initial
```

Version 1 consists of `00001_initial.sql` and `00001_initial.snapshot.json`. Both describe a template rather than the concrete bucket name. Deploy the same files to every bucket; the ID passed to the tool selects the mapping for projection, not the only deployment target.

The mode generates the Initial only, without Down, and refuses later changed models or baseline snapshots. An unchanged model produces no new migration. Use separate histories for independent variant generation.

## Generate a mixed global and bucket upgrade

If you have a shared Initial and need to add objects in both scopes, mixed-upgrade writes two SQL files with one target snapshot. This mode currently requires exactly two models, in order: global model, then bucket-local model.

For example, after the shared Initial above, add a global model (no shard key):

```csharp
[Table("ledger_categories")]
public sealed class GlobalCategory
{
    [Key]
    [Column("category_id")]
    public int Id { get; set; }
}
```

Add a nullable property `public string? Note { get; set; }` to LedgerEntry. Change the factory to return both models in the required order and retain the shared history directories:

```csharp
return new MigrationDesignTime(options,
    [typeof(GlobalCategory), typeof(LedgerEntry)],
    new MigrationToolSettings(MigrationProviderKind.Postgres,
        "migrations/ledger", "snapshots/ledger"));
```

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Ledger.dll --bucket 52 --bucket-mode mixed-upgrade --global-migration-directory migrations/global
```

The tool writes `migrations/global/00002_mixed.sql`, `migrations/ledger/00002_mixed.sql` and `snapshots/ledger/00002_mixed.snapshot.json`. Keep the global and bucket SQL streams separate. The existing Initial and its snapshot remain unchanged.

Mixed mode needs existing shared history with matching SQL/snapshot pairs and additive changes to both scopes; a change in only one scope is refused. A wholly unchanged model returns `No schema changes`. It cannot start from a snapshot-only baseline.

To put mixed mode in the factory instead, set the following property on MigrationToolSettings:

```csharp
Bucket = new MigrationBucketSettings(
    MigrationBucketMode.MixedUpgrade, 52, "migrations/global")
```

For shared Initial the corresponding setting is `Bucket = new MigrationBucketSettings(MigrationBucketMode.SharedInitial, 52)`. CLI options and factory settings may be used separately or repeated with matching values. Conflicts, missing IDs, wrong model counts and invalid layout fail rather than silently selecting another mode.

## Supported layouts and options

| Provider | Bucket placement | Global scope in mixed mode |
|---|---|---|
| PostgreSQL | `SchemaPerBucket`: schema bucket_52 | Connection schema (typically public) |
| SQL Server | `SchemaPerBucket`: schema bucket_52 | dbo |
| MySQL / MariaDB | `SchemaPerBucket`: database bucket_52 | Connection database |
| ClickHouse | `SchemaPerBucket`: database bucket_52 | Connection database |
| SQLite | `TableSuffix`: ledger_entries_52 in main | main |
| libSQL | Not supported (ordinary mode only) | — |

libSQL does not support sharded migration generation: select `MigrationProviderKind.LibSql` only for ordinary mode (including `--snapshot-only`), and the CLI refuses `--bucket` generation for libSQL. SQLite does not support schema-per-bucket migration generation. Sharded CLI generation does not emit foreign keys. Disabling `RemoveObjects` is required for shared-initial and mixed-upgrade. Changing a bucket owner, placement mode or bucket count is not an automatic data migration.

- `--dry-run` works in all three modes without creating output directories or artifacts: 0 unchanged, 2 pending, 1 error.
- `--snapshot-only` works only in variant mode for an empty-history baseline or the unique unpaired top SQL migration. It may be combined with `--dry-run` to evaluate the pending snapshot without writing it (exit 2 when a snapshot would be written, 1 on error; an already paired target is an error).
- `--version` is not supported with any sharded mode.

## Apply the generated files

Choose the shard connection using your application's bucket-to-shard mapping. Provision any required database or schema first. Goose applies SQL; use an independent journal for each bucket that shares a database and a separate global journal. The following are PostgreSQL examples; set GOOSE_DBSTRING to the correct target connection for each command:

```shell
# Variant only
goose -dir migrations/bucket-52 -table goose_bucket_52 postgres "$GOOSE_DBSTRING" up

# Mixed-upgrade only: apply the global stream first
goose -dir migrations/global -table goose_global postgres "$GOOSE_DBSTRING" up

# Shared Initial or mixed-upgrade: apply to each bucket (example: 52)
BUCKET=52 goose -dir migrations/ledger -table goose_bucket_52 postgres "$GOOSE_DBSTRING" up
```

For mixed-upgrade, apply the global stream once per target database before applying the bucket stream to each bucket. These are different workflows; do not apply variant and shared histories to the same bucket.

The shared SQL substitutes the `BUCKET` environment variable as text. Always validate the deployed ID as a canonical nonnegative 32-bit integer before passing it to Goose; never use untrusted raw input. Unchanged templates and snapshots can be reused across environments with the same placement. Only the deployment selects the connection and journal.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DSC-006`](../features/index.md#dsc-006) | NextORM model migration history |

---

[← Previous: Team workflow and CI/CD](deployment.md) · [Next: Troubleshooting →](reference.md)
