# Providers and sharding

Keep SQL and snapshots in separate directories for every provider and migration set. Do not reuse a PostgreSQL snapshot for SQLite. Generate and test each target independently.

All six providers support the basic Initial, create, add and explicitly enabled removal workflows. SQL types, transactional DDL and supported transitions differ. ClickHouse refuses foreign key generation; SQLite may require rebuilding a table. See [provider-specific recipes](model-migrations.md).

## Bucket topology

For sharded models distinguish physical mapping (SchemaPerBucket or TableSuffix), bucket identity and current owner connection. Generate using the specialized provider API, not the ordinary CLI. Keep bucket and shared history separate; use a separate goose journal table per bucket and a shared journal per target database. Apply shared SQL once. Changing the owner alone is not a schema change. Data movement and changing the bucket layout are not automatic migrations.

Follow the tested [bucket recipes](model-migrations.md#generate-a-migration-for-one-postgresql-bucket) and [shared Initial](model-migrations.md#share-one-postgresql-initial-across-bucket-schemas) for actual APIs and commands. Do not assume every topology works with every dialect. If deployment is interrupted, inspect each bucket journal and its physical schema before resuming.

---

[← Previous: Team workflow and CI/CD](deployment.md) · [Next: Reference and troubleshooting →](reference.md)
