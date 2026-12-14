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
| Understand a diagnostic or API | [Reference](reference.md) |

## Three different states

The C# model describes the desired schema. The JSON snapshot describes the last recorded target schema. The actual database is whatever SQL has successfully been applied to it. These can differ.

```text
C# models + effective mapping       Previous JSON snapshot (from Git)
               |                                  |
               +----------------+-----------------+
                                v
                       NextORM: schema diff
                                |
               +----------------+-----------------+
               v                                  v
        SQL migration                     New JSON snapshot
               |                                  |
            Review                               Git
               |                                  |
             Goose                    Input for the next generation
               |
        Actual database
```

For the first generation there is no previous snapshot: NextORM creates the Initial migration and its snapshot. On subsequent runs it compares the effective model with the latest snapshot for this migration set. If the schemas match, it creates no new migration pair. The new snapshot records the target schema, not whether Goose has applied the SQL.

Generation is offline: no connection, no inspection of actual rows, no automatic application. Goose records applied versions in its own database journal. Commit SQL and snapshots together. Review SQL before deployment; the generated history is forward-only.

Use [Scaffold](../advanced/schema-scaffolding.md) for the opposite direction (database to C#). For unsupported transitions write SQL manually. Automatic index DDL, automatic baseline adoption and resharding are outside the current scope.
