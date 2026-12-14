# Team workflow and CI/CD

## Develop and merge

Commit the mapping, generated SQL and snapshot in one change. Maintain one writer per migration set. If two branches produce the same next version, merge the models, retain the already accepted history and regenerate the other branch's unapplied changes against it. Review any custom SQL separately; never resolve the collision by only renaming a snapshot. This is a recommended Git workflow, not an automatic conflict resolver.

Never rewrite a migration already applied to a shared environment. Correct it with a new forward migration. Test the complete history on an empty database and the upgrade path on representative data.

## Continuous integration

Build the application and run the same factory used in development:

```shell
nextorm-migrate --assembly path/to/Shop.dll --factory Shop.ShopMigrationFactory --check
```

0 means no pending model changes, 2 means changes are pending, 1 means an error. The check writes no migration files (directories may be created). It does not verify database drift. Run a separate integration job applying committed SQL with goose.

## Deployment and recovery

Deploy reviewed, immutable SQL from the release artifact using goose and environment-specific connection settings. Do not regenerate in production. Run once per target history with a suitably restricted migration identity; avoid simultaneous deployers. Take backups and test restore before destructive changes. Prefer additive schema changes before deploying application code; remove old columns only after all consumers are updated.

If goose fails, inspect the journal, schema and data before retrying. Some engines auto-commit DDL; a failed migration can leave partial changes. Restore or create a reviewed corrective plan rather than marking a version applied blindly. Generated SQL has no Down section: recovery is not automatic. See [manual transitions](model-migrations.md).

---

[← Previous: Advanced migration scenarios](model-migrations.md) · [Next: Providers and sharding →](providers.md)
