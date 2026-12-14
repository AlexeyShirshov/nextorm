# Generate migrations with the dotnet tool

Use the `nextorm-migrate` dotnet tool to generate the next migration without writing a program in
your project. The provider generators are library APIs: they return the SQL and snapshot in memory,
and your code writes the files. Every project ends up repeating the same small program — call
`Generate`, handle the unchanged case, create the directories, and write the versioned pair. The
tool replaces that program: it loads a design-time factory from your built assembly, calls the
provider generator with your application's own mapping options, and writes the pair for you.

The tool does not apply migrations and does not connect to a database. You still review the
generated SQL and apply it with goose, as described in
[Schema migrations from C# models](index.md).

## Why use the tool

- **One setup instead of a program per project.** Without the tool, each project carries a console
  program (or a `dotnet run` snippet) that duplicates directory creation, version naming, and pair
  writing for its provider.
- **Your real mapping options.** A generic tool cannot reconstruct your `DataContextBuilder` —
  fluent mappings, converters, naming conventions, and sharding topology live in your code. The
  factory pattern closes that gap: your assembly supplies the exact options your data context
  uses, so the generated DDL cannot silently diverge from the runtime mapping.
- **A CI gate for drift.** `--check` generates in memory, writes nothing, and exits with code 2
  when the model differs from the latest snapshot. CI fails when someone changes models without
  committing the generated migration pair.

## Install the tool

Install the tool globally:

```shell
dotnet tool install --global nextorm.migrations.tool
```

Use a tool version from the same release train as your provider packages. To update later, run:

```shell
dotnet tool update --global nextorm.migrations.tool
```

## Add the design-time factory

Reference the design-time API package with `PrivateAssets=all`, so it stays out of the runtime
application:

```xml
<PackageReference Include="nextorm.migrations.design" PrivateAssets="all" />
```

Implement `IMigrationDesignTimeFactory` once, in the project that owns the models. The factory is
a public class with a parameterless constructor; it returns the mapping options, the complete
target model list, and the provider settings:

```csharp
using NextORM.Core;
using NextORM.Postgres;

public sealed class MigrationsDesignTime : IMigrationDesignTimeFactory
{
    public MigrationDesignTime CreateMigrationDesignTime() => new(
        MakeOptions(),
        MigrationModels.Discover([typeof(Order).Assembly]),
        new MigrationToolSettings(
            MigrationProviderKind.Postgres, "migrations/postgres", "snapshots/postgres"));

    private static DataContextBuilder MakeOptions() => new DataContextBuilder().UsePostgres();
}
```

Build the project so the tool can load the resulting assembly. Relative directories in the
settings are resolved from the working directory you run the tool in.

With trimming or NativeAOT publish, pass an explicit model list instead of `MigrationModels.Discover`,
as noted in [Discover models for offline migrations](model-migrations.md).

## Run the tool

Run the tool against the built application assembly:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.MigrationsDesignTime
```

The following options control the run:

| Option | Meaning |
|---|---|
| `--assembly <path>` | Built assembly that contains the factory type. Required. |
| `--factory <type>` | Full factory type name, including its namespace. Required. |
| `--check` | Write nothing; exit with code 2 when schema changes are pending. |
| `--help` | Print the usage line. |

The tool completes in this order:

1. Loads the assembly and resolves its dependencies next to it.
2. Creates the factory instance and reads the design-time settings.
3. Creates the migration and snapshot directories when they do not exist.
4. Calls the provider generator selected in the settings, with removals when `RemoveObjects` is set.
5. Writes the pair as `00001_initial.sql` + `00001_initial.snapshot.json` for version 1, or
   `NNNNN_migration.sql` + `NNNNN_migration.snapshot.json` for later versions — or reports
   `No schema changes` and writes nothing when the model matches the latest snapshot.

Exit codes let scripts branch on the outcome:

| Exit code | Meaning |
|---|---|
| 0 | A migration pair was written, or the model matches the latest snapshot. |
| 1 | The run failed: bad arguments, a missing assembly or factory, or a generator diagnostic. Read the message on stderr before retrying. |
| 2 | `--check` only: schema changes are pending and no files were written. |

In CI, run the check after building your application, so a model change without a committed
migration fails the build:

```shell
nextorm-migrate --assembly path/to/YourApp.dll --factory YourApp.MigrationsDesignTime --check
```

## Know the limits

The tool calls ordinary `Generate` for the provider in its settings, including removals when the
factory sets `RemoveObjects: true`. It does not expose the specialized generator entry points:
bucket variants and shared bucket Initial migrations, explicit foreign-key opt-ins, and
empty-table generation still call the provider APIs from your own code. See
[Discover models for offline migrations](model-migrations.md) for those workflows.

The tool loads a built assembly; it does not build your project for you. Build first, then run the
tool, and review the generated SQL before you commit the pair and apply it with goose.
