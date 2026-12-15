# Team workflow and CI/CD

When several developers change the C# models of the same application, each can generate a migration from the same JSON snapshot. Different Git branches may then contain migrations with the same version number but different schema changes.

NextORM compares models with the latest snapshot in local history. The generator does not know about changes in other branches. When merging branches, reconcile the migration history; in CI, check that it matches the current models.

## Working across branches

Suppose the latest migration in the shared branch is version 3. One developer adds a property to the `Inventory` model and another adds a new entity. Both run `nextorm-migrate` and obtain version 4.

If the first developer's changes have already been merged, the second developer should:

1. Update from the shared branch and merge the C# model changes.
2. Retain the accepted version 4 migration and its snapshot. Remove the conflicting SQL file and snapshot from the second branch if they have not been applied in a shared environment.
3. Build the project and generate again:

   ```shell
   dotnet build
   nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll
   ```

4. Review the new version 5 migration. It should describe the remaining model change relative to version 4.

If the conflicting migration contains manually authored SQL, review and adapt it separately. Renaming a snapshot file alone does not update the schema it describes.

Include C# model changes, mapping configuration changes (if any), generated SQL and the corresponding JSON snapshot in one Git commit or coordinated pull request. Other developers then receive both the new model and the history the generator uses to determine the next change. This is a recommended workflow, not a CLI requirement.

Do not rewrite migrations already applied in a shared environment. Create a new migration to correct them.

## Check migrations in CI

A developer can change a C# model and forget to run the generator. To prevent releasing such a change without a migration, add a CI check comparing current models with the latest JSON snapshot.

After building the application, run `nextorm-migrate` with `--dry-run`:

```shell
dotnet build
nextorm-migrate --assembly bin/Debug/net11.0/Shop.dll --dry-run
```

Use your project's actual assembly path; specify `--factory` if there are several factories. The CLI returns these exit codes:

| Code | Result |
|---|---|
| 0 | No schema changes. |
| 2 | The model has changed; a migration is needed. |
| 1 | Generation error. |

Configure CI to fail the check on a nonzero exit code. In this mode, the generator does not write migration files, although it may create directories.

The check compares models with the snapshot, not with a live database. To verify SQL execution, use a separate integration test that applies committed migrations to a test database and verifies upgrading from the previous version.

If the application has independent migration sets, run dry-run separately for each factory. For a sharded migration set, include its bucket/mode options; see [Providers and sharding](providers.md).

## Deployment

Generating and applying migrations are separate operations. CI checks model consistency with migration history; deployment uses the reviewed SQL files from the release. Do not regenerate migrations in production.

NextORM does not apply migrations or manage the Goose journal. If deployment fails, recovery depends on the database state and the database engine's behavior. The generator does not automate recovery.

---

[← Previous: Advanced migration scenarios](model-migrations.md) · [Next: Providers and sharding →](providers.md)
