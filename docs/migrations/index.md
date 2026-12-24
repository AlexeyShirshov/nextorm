# Schema and migrations

NextORM generates editable SQL migrations from C# models and their effective mapping. Goose applies them independently. Choose a workflow:

| Your situation | Start here |
|---|---|
| New database | [Quick start](quickstart.md) |
| Change an existing model | [Daily development](daily.md) |
| Already have a database | [Existing databases](existing.md) |
| Change data, types or constraints | [Advanced scenarios](model-migrations.md) |
| Work in a team or deploy | [Team workflow and CI/CD](deployment.md) |
| Multiple providers or shards | [Providers and sharding](providers.md) |
| Resolve a generation error | [Troubleshooting](reference.md) |

## Three different states

The C# model describes the desired schema. The JSON snapshot describes the last recorded target schema. The actual database is whatever SQL has successfully been applied to it. These can differ.

[![Migration lifecycle: model and previous history feed NextORM; SQL and JSON are committed together; Goose applies SQL and history feeds the next generation.](../assets/diagrams/migration-lifecycle.svg)](../assets/diagrams/migration-lifecycle.svg)

The paths shown are examples: configure them in `MigrationToolSettings`. Generation reads local files (normally a Git checkout), not a Git server. SQL history is also used to allocate migration version numbers. Goose can apply reviewed SQL locally before committing; deployed environments should use the committed SQL history.

For example, `nextorm-migrate` writes `00001_initial.sql` and `00001_initial.snapshot.json` for version 1, then `00002_migration.sql` and `00002_migration.snapshot.json` for version 2. Subsequent generated pairs share the same version and filename stem; the version is padded to at least five digits. Manually authored SQL migrations can use descriptive names and reserve their own version numbers.

With an empty history and no baseline snapshot, NextORM creates the Initial migration and its snapshot. On subsequent runs it compares the effective model with the latest snapshot for this migration set. If the schemas match, it creates no new migration pair. The new snapshot records the target schema, not whether Goose has applied the SQL.

Generation is offline: no connection, no inspection of actual rows, no automatic application. Goose records applied versions in its own database journal. Commit SQL and snapshots together. Review SQL before deployment; the generated history is forward-only.

Use [Scaffold](../advanced/schema-scaffolding.md) for the opposite direction (database to C#). For unsupported transitions write SQL manually. For an existing database, start with a [baseline snapshot](existing.md) instead of Initial SQL. When a manual migration changes the schema, use `--snapshot-only` to record its target model. Automatic index DDL, live schema reconciliation and resharding are outside the current scope.

---

[Next: Quick start →](quickstart.md)
