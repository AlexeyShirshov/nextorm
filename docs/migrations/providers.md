# Providers and sharding

Keep SQL and snapshots in separate directories for every provider and migration set. Do not reuse a PostgreSQL snapshot for SQLite. Generate and test each target independently.

All six providers support the basic Initial, create, add and explicitly enabled removal workflows. SQL types, transactional DDL and supported transitions differ. ClickHouse refuses foreign key generation; SQLite may require rebuilding a table. See [generator limitations](model-migrations.md).

## Sharding

The `nextorm-migrate` CLI does not yet support sharded model migrations. Changing a bucket owner alone does not change the schema. Data movement and bucket placement changes are not automatic migrations.

---

[← Previous: Team workflow and CI/CD](deployment.md) · [Next: Reference and troubleshooting →](reference.md)
