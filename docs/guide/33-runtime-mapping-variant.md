# Runtime mapping variant

Use a mapping variant when one entity class can address multiple physical locations and the application
chooses which one: a database per tenant, an `orders` table per tenant in one database
(`orders_acme`, `orders_beta`), or a schema per tenant. The table, schema, and even column names can
depend on who is asking.

The usual alternatives are worse. A generated class per tenant multiplies the model and the migrations;
setting the name on every call scatters one decision across the code and breaks as soon as a join mixes two
sources; a global rename cannot serve two tenants from one process. NextORM keeps one mapped class and
makes the naming layer a **runtime lookup**, so the same `Order` renders `orders_acme` for one caller and
`orders_beta` for another on the same connection.

That lookup is the *mapping variant*: a key that the mapping layer turns into a table name, a schema,
column names and a parameter prefix.

## Terms

| Term | Meaning |
| --- | --- |
| [`MappingVariant`](xref:NextORM.Core.MappingVariant) | A `readonly record struct` around a nullable `string` key. It is the value passed around, stored and compared. |
| Key | Whatever the application puts inside a variant. Here a tenant slug (`acme`), in [sharding](35-sharding-and-horizontal-partitioning.md) a bucket number. The library never interprets it. |
| Default variant | `MappingVariant.Default` — the empty key, i.e. the ordinary mapping: SQL text and parameter names stay exactly what they were before variants existed. |
| [`IEntityVariantResolver`](xref:NextORM.Core.IEntityVariantResolver) | Answers *which* variant applies to an entity type, to an instance, or to a set of key values. |
| [`IEntityMetadataProvider`](xref:NextORM.Core.IEntityMetadataProvider) | Answers *what* a variant maps to: entity metadata (table, schema, properties) and column names. |

## How it works

The engine asks two questions, one per seam:

1. **Which variant?** The builders consult `IEntityVariantResolver` — `Resolve(Type)` for a read, an
   insert, an update/delete by predicate or a truncate, `Resolve(Type, object)` for a command whose target
   is an entity instance, `Resolve(Type, IReadOnlyList<object?>)` for explicit key values. Returning
   `MappingVariant.Default` keeps the ordinary mapping, which is what
   [`DefaultEntityVariantResolver`](xref:NextORM.Core.DefaultEntityVariantResolver) does for everything.
2. **What does the variant map to?** `IEntityMetadataProvider.GetMetadata(entityType, variant)` returns the
   table and schema for that variant, and `GetColumnName(property, variant, convention)` the column name.
   [`DefaultEntityMetadataProvider`](xref:NextORM.Core.DefaultEntityMetadataProvider) is the reflection
   mapping and ignores the variant, so names only change once a provider derives them from the key.

Both defaults are installed unless replaced on the builder:

```csharp
var builder = new DataContextBuilder()
    .UseVariantResolver(resolver)               // IEntityVariantResolver
    .UseEntityMetadataProvider(provider);       // IEntityMetadataProvider
```

Pass a variant when you create the builder to select the mapping for one command without changing
the context's default. For example, use `From<T>(variant)` for a query or
`CreateMergeBuilder<T>(variant)` for a merge.

Everything derived from a variant is keyed by it, which is what makes two variants coexist in one context:
metadata is cached per `(entity type, variant)`, plans are cached per variant, generated parameter names get
the variant prefix (`MappingVariant.ParameterPrefix`), and DML renders the variant's target and columns.

## What a variant isolates

- **Metadata** is cached per `(entity type, variant)`, so two variants never share a table, schema or column
  list. The default provider owns that cache; a custom provider keeps its own state and must isolate it the
  same way.
- **Plans** are keyed by the variant as well: the same query text is reused for the same variant and never
  reused across variants, including through the value-free plan-reuse shortcuts.
- **Parameter names** get the variant prefix (`MappingVariant.ParameterPrefix`, for example `acme_`):
  `... where total > $acme_minimum`.
- **DML** renders the variant's target and columns: insert, update, delete and truncate all resolve their
  variant before the statement is built.
- **The connection is not part of a mapping variant.** A variant maps names on the context's own connection;
  reaching another server is a separate layer.

When `AcrossBuckets()` batches reads, it can send queries with different bucket variants over the
same shard connection. Each query keeps its own mapping and parameter prefix. An explicit
`CreateBatchBuilder()` batch requires one mapping variant across its routed steps, even if two
variants would use the same connection. See [Mapping variants and connections in a batch](25-sql-batch.md#mapping-variants-and-connections).

## A tenant variant

The rest of the page is one example: the entity `Order` is mapped to the table `orders` without a schema,
and the key is a tenant slug, so `acme` renders `orders_acme` / `total_acme`, `beta` renders `orders_beta` /
`total_beta`, and the default variant renders `orders` / `total`.

**1. Resolve the key.**

```csharp
public sealed class TenantVariantResolver : IEntityVariantResolver
{
    // The key is the tenant slug, "acme" here; the ambient tenant decides it for every call.
    public MappingVariant Resolve(Type entityType)
        => new(AmbientTenant.Current
            ?? throw new InvalidOperationException("A tenant must be set before querying tenant-mapped entities."));

    public MappingVariant Resolve(Type entityType, object entity) => Resolve(entityType);

    public MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => Resolve(entityType);
}
```

**2. Map the key onto physical names.**

```csharp
public sealed class TenantMetadataProvider : IEntityMetadataProvider
{
    private readonly DefaultEntityMetadataProvider _inner = new();

    public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
    {
        var metadata = _inner.GetMetadata(entityType, MappingVariant.Default);
        if (variant == MappingVariant.Default)
            return metadata;

        var tenant = variant.Key ?? throw new InvalidOperationException("A tenant variant needs a key.");
        return new TenantMetadata(metadata, tenant);
    }

    public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
        => variant == MappingVariant.Default
            ? _inner.GetColumnName(property, variant, convention)
            : $"{variant.Key}_{_inner.GetColumnName(property, MappingVariant.Default, convention)}";
}

// IEntityMetadata with the tenant suffix: table "orders" -> "orders_acme"; properties are reused as is.
internal sealed class TenantMetadata(IEntityMetadata inner, string tenant) : IEntityMetadata
{
    public IReadOnlyList<IPropertyMetadata> Properties => inner.Properties;
    public string? TableName => $"{inner.TableName}_{tenant}";
    public string? Schema => inner.Schema;
    public bool IsTableNameAuto => inner.IsTableNameAuto;
}
```

**3. Wire both into the context.**

```csharp
var builder = new DataContextBuilder()
    .UseVariantResolver(new TenantVariantResolver())
    .UseEntityMetadataProvider(new TenantMetadataProvider());

using var context = new PostgresDataContext(connectionString, builder);   // the provider's connection string
```

From here `context.From<Order>()` reads `orders_acme` while `AmbientTenant.Current` is `"acme"`, and
`orders_beta` while it is `"beta"`.

Points worth keeping:

- **Always delegate the default variant.** A provider that rewrites `MappingVariant.Default` changes the
  behaviour of every existing query.
- **Reuse the inner `Properties`** when the variant only changes the table or schema. A fresh
  `IPropertyMetadata` that exposes just `PropertyInfo` and `ColumnName` loses `IsKey`, `IsIdentity`,
  the value converter, range columns, duration and decimal precision — DML and materialization then break.
- **`GetColumnName` is the column seam.** For a non-default variant the renderer asks the provider for every
  column name (query projection, `WHERE`, `INSERT` column list, `UPDATE`/`DELETE`, `RETURNING`), and the
  result is materialized positionally, so a renamed column list stays consistent between SQL and rows.
- **The provider is trusted code.** The key is not escaped; quoting does not make an arbitrary key safe.
  Validate the key (for example `^[a-z0-9_]{1,32}$`) or map it to an allow-listed physical name.

## An explicit variant on one command

To select a known variant for one command, pass it when you create the builder:

```csharp
var variant = new MappingVariant("acme");      // the tenant slug — the same key as above

var orders = context.From<Order>(variant)      // reads orders_acme
    .Where(order => order.Total > 100m)
    .ToList();

var incoming = new Order { Id = 1, Tenant = "acme", Total = 250m };

context.CreateMergeBuilder<Order>(variant)
    .Using(incoming)                           // writes orders_acme
    .OnKeys().WhenMatchedUpdate().WhenNotMatchedInsert()
    .Merge();
```

### Choose how to supply the variant

Use the resolver for the context's usual mapping. To select a non-default variant for one command,
pass it as follows:

| Operation | Where to pass the variant |
|---|---|
| Query | `From<T>(variant)` or `From<T>(options: o => o.UseVariant(variant))` to combine it with source options. |
| Insert, update, delete, merge, or truncate | Pass `variant` to the factory, for example `CreateDeleteBuilder<T>(variant)`. |
| Bulk insert | Set `BulkInsertOptions.MappingVariant`, or use `CreateBulkInsertBuilder<T>(o => o.UseVariant(variant))`. |

The variant applies to that command only; it never changes the context's default mapping. A joined
source, subquery, or CTE can use its own variant. For example, a statement can read `orders_acme`
in the outer query and `orders_beta` in a subquery, provided both are accessible from the same
database connection.

For queries and regular mutations, omit the variant when the resolver already selects the right table.
`incoming.Tenant` does not select the merge target: without an explicit variant,
`CreateMergeBuilder` resolves the variant from the entity **type**. For a sharded merge, pass the
bucket variant explicitly.

## Run a batch for explicit SQLite variants

Use a SQLite context for this synchronous example. Pass the variants to the batch rather than
attaching a variant to each step:

```csharp
var rows = context.ExecuteVariantBatch([new("3"), new("5")], batch =>
    batch.AddQuery(batch.From<Order>().Select(order => order.Id)));
```

Variants on the same connection share one batch. Groups on different connections can run in
parallel. Within each variant, NextORM preserves step order. Result sets follow the supplied
variant order, not completion order. There is no global execution order or transaction across
connections. When you use `Create`, each variant has its own managed temporary table.
`AddQuery` registers a result query without executing SQL. The query in this SQLite example
reads an existing table. On PostgreSQL, if the registered query directly reads a deferred
`AsTempTable()` source as shown in the linked example, the batch drops and recreates that
variant's temporary table before reading it. SQL passed to `Raw`
isn't rewritten or isolated from other statements on that connection. For a complete example with
temporary state and cleanup, see [Run one declaration for several SQLite variants](25-sql-batch.md#run-one-declaration-for-several-sqlite-variants).

On MySQL and MariaDB, use the same `ExecuteVariantBatch` entry with `Create` for managed temporary
tables. Each variant gets a separate internal name and its own bound values in the group's
shared session. SQL passed to `Raw` doesn't resolve the managed name or isolate its effects.
See the [managed temporary-table example](25-sql-batch.md#run-one-declaration-for-several-sqlite-variants).

For SQLite and PostgreSQL, `CreateView` uses a distinct internal view name per variant in the group's shared
session. Use `Read` and `Drop` with the same logical name. Bound parameters are allowed in the
read, not in the view definition. `Raw` does not resolve the managed name or isolate its own
effects. See the [managed view example and PostgreSQL notes](25-sql-batch.md#read-a-managed-temporary-view-in-a-sqlite-variant-batch).

On PostgreSQL, build `AsTempTable()` from a query scoped by `batch.From<T>()`
inside the declaration, then use `context.From(source)` without specifying the
variant again. You can read it directly or wrap the read in one derived
projection with `context.From(nested)`. Both forms materialize the same
source for the current variant. See [Read a deferred PostgreSQL table in a variant batch](25-sql-batch.md#read-a-deferred-postgresql-table-in-a-variant-batch).

For a PostgreSQL `UPDATE … FROM … RETURNING` CTE, build the update from two
`batch.From<T>()` sources, then register the read of its returned rows first.
You can add one ordinary table read using `batch.From<T>()` as the next step.
See [Read updated rows in a PostgreSQL variant batch](25-sql-batch.md#read-updated-rows-in-a-postgresql-variant-batch).

To read the current variant's managed `work` table instead, use `ReadNested`
between the CTE result and `Drop`. It resolves the table declared by `Create`
in that variant, without specifying a variant or a physical name again. See
[Read a managed work table after a PostgreSQL update CTE](25-sql-batch.md#read-a-managed-work-table-after-a-postgresql-update-cte).

For SQL Server, use `SqlServerVariantVariables.For(batch)` inside the `ExecuteVariantBatch`
declaration to create managed integer variables. Distinct internal names, not separate
sessions, isolate each variant's scalar and table variable. `Raw` still uses the group's shared
session and retains its own effects. See [Use managed integer variables in a SQL Server variant batch](25-sql-batch.md#use-managed-integer-variables-in-a-sql-server-variant-batch).

## Limitations

- The default provider builds the same mapping for every variant: names only change when a provider derives
  them from the key.
- One variant means one cached plan per query shape: many tenants times many shapes grows the plan cache,
  and each entry holds its own prepared statement.
- A variant renames objects; it does not add predicates. A table shared by several tenants still needs the
  tenant column in the query or in a [global query filter](../advanced/query-filters.md).

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DMP-003`](../features/index.md#dmp-003) | `MappingVariant` for a SQL source |
