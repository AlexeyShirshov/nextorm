# Discover models for offline migrations

Use `MigrationModels.Discover` to select models from assemblies that you explicitly provide. It
includes closed, non-abstract classes and closed interfaces directly marked with `[Table]` or
`[SqlTable]`, plus any types you explicitly register in the call. It does not automatically scan
referenced assemblies or include unannotated types. Discovery needs no query or cache warm-up.

```csharp
using NextORM.Core;
using NextORM.Sqlite;

var models = MigrationModels.Discover([typeof(Order).Assembly], typeof(ImportLog));
var next = SqliteMigrationHistory.Generate(
    applicationMappingOptions, migrationDirectory, snapshotDirectory, false, models);
```

Here `Order` is an annotated model and `ImportLog` is a model you include explicitly. Supply the
same `DataContextBuilder` mapping options that your application uses: the provider resolves table and
column names and converter storage types from that configuration. Use the corresponding migration
history generator for PostgreSQL, SQL Server, MySQL, MariaDB, or ClickHouse.

Keep both history directories for the same migration set. Generation reads local history, not the
database. If the effective schema is unchanged, the generator returns `null` without rewriting
history. Otherwise save the returned goose SQL and snapshot as a matching pair. Discovery does not
add support for sharded models or new schema transitions. For trimmed applications, use an explicit
type list rather than assembly scanning.
