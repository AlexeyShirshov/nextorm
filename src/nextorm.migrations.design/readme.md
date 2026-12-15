# Nextorm — migration design-time API

[![NuGet](https://img.shields.io/nuget/v/nextorm.migrations.design?logo=nuget)](https://www.nuget.org/packages/nextorm.migrations.design)

`nextorm.migrations.design` carries the design-time contract for generating Nextorm schema
migrations: implement `IMigrationDesignTimeFactory` in your application, return your runtime
mapping options, models, and provider settings, and let the
[nextorm.migrations.tool](https://www.nuget.org/packages/nextorm.migrations.tool) generate the
next goose SQL file and schema snapshot pair. `MigrationModels.Discover` delegates to Core
`EntityMetadataModels.Discover`, sharing the model-scope contract with offline metadata
initialization. `MigrationModels.InitializeFromMetadata` first initializes that annotated scope
through Core `EntityMetadataModels.Initialize` and then returns every type published in the
entity metadata, so fluent registrations made beforehand (for example by a static constructor)
are included alongside the annotated entities.

Reference this package with `PrivateAssets=all` in the project that contains the factory, so it
stays a design-time-only dependency and never ships in the runtime application.

For sharded models, return the application's `ShardTopology` in the options and set
`MigrationToolSettings.Bucket` to a `MigrationBucketSettings`:

```csharp
var settings = new MigrationToolSettings(
    MigrationProviderKind.Postgres, "migrations/ledger", "snapshots/ledger")
{
    Bucket = new MigrationBucketSettings(
        MigrationBucketMode.MixedUpgrade, 52, "migrations/ledger-global"),
};
```

`MigrationBucketMode.Variant` generates one bucket history, `SharedInitial` one shared Initial SQL
template and snapshot, and `MixedUpgrade` separate global and bucket SQL streams plus one target
snapshot. The `nextorm-migrate` CLI can supply or repeat the same values with `--bucket`,
`--bucket-mode` and `--global-migration-directory`; conflicting values fail with exit code 1.
