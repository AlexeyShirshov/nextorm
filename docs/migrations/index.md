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
C# models + effective mapping
           |
           v
NextORM compares with previous snapshot
           |
           +--> versioned SQL --> review --> goose --> database
           |
           +--> target JSON snapshot --> Git
```

Generation is offline: no connection, no inspection of actual rows, no automatic application. Goose records applied versions in its own database journal. Commit SQL and snapshots together. Review SQL before deployment; the generated history is forward-only.

Use [Scaffold](../advanced/schema-scaffolding.md) for the opposite direction (database to C#). For unsupported transitions write SQL manually. Automatic index DDL, automatic baseline adoption and resharding are outside the current scope.
