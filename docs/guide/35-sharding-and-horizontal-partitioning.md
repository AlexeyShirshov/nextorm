# Sharding and horizontal partitioning

Sharding lets one entity type use tables or schemas on several database servers. A **bucket** is the
logical place for a table or schema; a **shard** is the physical server that stores it. A bucket's number
stays fixed when you add or remove servers, so its table or schema name stays the same:

- A **shard** is one server with its own connection string. It is a deployment detail: today there may
  be three of them, tomorrow ten.
- A **bucket** is the stable unit of placement. Its number never changes and never depends on the number
  of shards; it decides the physical table or schema name.
- A **bucket belongs to a shard** through consistent hashing, so a server can be added or removed
  without renaming a single table.

The application addresses data by bucket. Shard ids identify servers only: they never appear in SQL
identifiers, and query results are not grouped by shard.

## Why buckets and shards are separate

A bucket is the stable logical address of a table or schema; a shard is the physical server that currently
stores that bucket. Keeping these separate lets the ring assign the same bucket to a different server when
the shard set changes, without changing the bucket's table or schema name. The library calculates the
bucket and selects its shard, but it does not move the bucket's rows.

The responsibilities are split as follows:

| Concern | Application | nextorm |
|---|---|---|
| Address a row | Declares the shard key and supplies its value, or supplies a known bucket variant. | Resolves the key to a stable bucket. |
| Name and place data | Creates the schema or table for each bucket. | Derives its physical name from the bucket and maps the bucket to a shard. |
| Move a bucket to another shard | Copies the affected rows to the new owner. | Recomputes bucket ownership from the ring. |

## Set up sharding

Use these steps to configure sharding and route work by key or bucket:

1. Choose a fixed `bucketCount` and a bucket placement mode. The bucket count belongs to the data and has
   no library default.
2. Declare the shard key on each entity you want to route (see [Declare a shard key](#declare-a-shard-key)).
3. Create a `ShardTopology`, add its shard connection strings, register it with `UseSharding`, and configure
   the default topology for unrouted work (see [Configure the topology](#configure-the-topology)).
4. Route point operations with the shard-key equality or an explicit bucket, and group multi-row writes by
   bucket (see [Route a single row](#route-a-single-row) and [Per-bucket and per-shard work](#per-bucket-and-per-shard-work)).
5. Provision the bucket tables or schemas yourself. If a bucket changes owner, copy its rows in the
   application; nextorm does not migrate them.

Sharding builds on the [runtime mapping variant](33-runtime-mapping-variant.md): the bucket travels as a
`MappingVariant`, the topology decorates the metadata provider and the router resolves it. The variant
mechanism is independent of sharding and is described on its own page.

`IShardTopology : IHostTopology` — the sharding topology is no separate mechanism: it inherits the general
topology contract ("give me a connection for this statement") and adds the ring, the shards and the
placement mode on top, exactly like `RoundRobinTopology` is another such topology. `TryGetHost` receives
the same `TopologyContext`: the bucket arrives in `context.Variant` (the router put it there in its variant-resolver
role), the ring turns it into a shard id and the shard id into a connection string. A pinned
`context.HostId` overrules the bucket. With no bucket variant the topology does not claim the statement,
and it stays on the context connection — the same `false` any other topology returns.

## Declare a shard key

A shard key is one or more readable instance properties. You can declare it with an attribute:

```csharp
[ShardKey(nameof(Tenant))]
public sealed class Order
{
    public int Id { get; set; }
    public string Tenant { get; set; } = "";
    public decimal Total { get; set; }
}
```

To declare the key without an attribute, call `HasShardKey` when you first map the entity
in a context configured with `UseSharding`:

```csharp
var orders = context.From<Order>(map => map.HasShardKey(x => x.Tenant));
var shipments = context.From<Shipment>(map =>
    map.HasShardKey(x => new { x.Tenant, x.Region }));
```

For a composite key, list the properties in key order. The mapping is process-wide: configure it
before the first read or write of that entity type. The default router prefers `HasShardKey` to
`[ShardKey]`. If you pass a custom `IShardKeyProvider` to `UseSharding`, that provider defines the key
instead.

Fluent shard-key mappings don't expire. If you call `DataContextCache.Clear()`, register the mapping
again before using the entity.

The key values are hashed with a fixed, deterministic, non-cryptographic function, so the same key
resolves to the same bucket in every process and after a restart. Supported value types are `int`,
`long`, `short`, `byte`, `Guid`, `string`, `bool`, `DateTime`, `DateTimeOffset`, `decimal` and `null`;
any other type throws at route time.

## Configure the topology

`ShardTopology` owns the bucket count, the placement mode, the ring and the connection string of every
shard. The bucket count is required — there is no default, because it is a property of the data, not of
the library:

```csharp
var topology = new ShardTopology(bucketCount: 1024);
topology.AddShard("pg-1", "Host=pg-1;Database=app");
topology.AddShard("pg-2", "Host=pg-2;Database=app");

var builder = new DataContextBuilder()
    .UseSharding(topology)
    .UseDataRouting(routing => routing
        // The simplest topology: one connection string. It serves only statements that never
        // reach a bucket — unsharded entities, raw SQL and the context transaction. It is not a
        // routing target and never decides where a sharded statement runs.
        .UseDefaultTopology("main", "Host=pg-1;Database=app_master"));

using var context = new PostgresDataContext(builder);
```

The context is created from the builder alone: its own connection comes from the default topology, and
passing a connection string to the constructor as well is rejected. Every statement routed to a bucket runs
on that bucket's shard connection, which the context opens lazily, one per shard, from the topology — the
default host is never part of that decision.

`UseSharding` adds no second mechanism — it assembles sharding from the same three layers:

- **the variant**: `ShardRouter` *becomes* the `IEntityVariantResolver`, and
  `ShardEntityMetadataProvider` wraps the current `IEntityMetadataProvider`, so your own provider keeps
  working and must still delegate the default variant;
- **the routing**: the same topology is registered in the topology table
  (`builder.AddTopology(topology)`) under the name `"sharding"`, and `ShardRouteResolver` is an ordinary
  `IEntityRouteResolver` that claims the sharded types and any statement carrying a bucket variant;
- **the sharding**: what a bucket is, where it lives physically and what the shard key hashes.

### Placement of a bucket

The placement mode decides how a bucket becomes a physical name. Both modes depend on the bucket number
only, never on the shard set.

With `SchemaPerBucket` — the default — the bucket becomes the schema and the table keeps its mapped name:

```text
{placeholder}_{bucket}.{table}
```

`{placeholder}` is the schema the entity is mapped to, or the literal `bucket` when it declares no
schema; `{table}` is the mapped table name, unchanged. With `TableSuffix` the table name carries the
suffix and the schema does not change:

| Entity | Bucket | `SchemaPerBucket` (default) | `TableSuffix` |
| --- | --- | --- | --- |
| `Order` — table `Orders`, no schema | 1 | `bucket_1.Orders` | `Orders_1` |
| `Invoice` — schema `sales`, table `invoices` | 1 | `sales_1.invoices` | `sales.invoices_1` |
| `Order` | 7 | `bucket_7.Orders` | `Orders_7` |

```csharp
// SchemaPerBucket is the default; ask for the suffixed table explicitly.
var byTable = new ShardTopology(bucketCount: 1024, BucketPlacementMode.TableSuffix);
```

The same answer is available to code that composes SQL itself:

```csharp
var placement = context.GetPhysicalTableName<Order>(new MappingVariant("1"));
// placement.Schema == "bucket_1", placement.TableName == "Orders"
// placement.QualifiedName == "bucket_1.Orders"
```

### Raw SQL and the bucket name

Raw SQL is opaque to the planner, so it is never rewritten by accident. When the statement itself needs
the bucket's physical name, bind the entity to the raw source and use one of the tokens:

| Token | Expands to |
| --- | --- |
| `{table}` | the mapped table name, e.g. `Orders_1` |
| `{schema}` | the mapped schema, e.g. `sales_1` or `bucket_1` |
| `{qualified}` | `<schema>.<table>`, or the table alone when the entity declares no schema |

```csharp
var top = context.FromSql("select Id, Tenant, Total from {qualified} where Total > @min", new { min = 100 })
    .BindEntity<Order>(["Id", "Tenant", "Total"])
    .WithShardKey(tenant)                    // or pass an explicit bucket variant to From
    .Select(order => new { order.Id, order.Total })
    .OrderByDescending(row => row.Total)
    .ToList();
```

The tokens are expanded while the plan is built, from the bound entity's metadata and the command's
mapping variant — the same point where a mapped source gets its name — so the executed SQL carries
`bucket_7.Orders` (or `Orders_7`) and the statement runs on that bucket's shard. Quoting follows the
context (`QuoteIdentifiers`). A fragment without any of the three tokens is emitted verbatim, and braces
that are not a token are left alone. `{schema}` on an entity that declares no schema is an error: use
`{table}` or `{qualified}`.

`ExecuteRaw`/`ExecuteProcedure` run on the context's own connection and carry no variant, so they cannot
address a bucket's table on its shard; use `FromSql` with a variant for that, or compose the statement for a
context already pointed at the shard.

### Custom hash functions

Both hashing stages are replaceable. `ConsistentHashRing` accepts a `BucketHash` (key bytes → bucket)
and a `ShardHash` (bucket + shard id → score) delegate, and `UseSharding` accepts any `IShardTopology`,
so a custom topology can expose that ring instead of the built-in one:

```csharp
var ring = new ConsistentHashRing(
    shardIds: ["pg-1", "pg-2"],
    bucketCount: 1024,
    bucketHash: (key, count) => MyHash.ToBucket(key, count),
    shardHash: (bucket, shardId) => MyHash.Score(bucket, shardId));

var topology = new MyTopology(ring);   // any IShardTopology implementation

var builder = new DataContextBuilder()
    .UseSharding(topology)
    // Only for what never reaches a bucket: unsharded entities, raw SQL, the context transaction.
    .UseDataRouting(routing => routing.UseDefaultTopology("main", "Host=pg-1;Database=app_master"));

using var context = new PostgresDataContext(builder);
```

A custom function must be deterministic across processes and restarts: routing is stored in the data,
so changing the function moves rows. Bucket and shard identifiers are validated; a shard id must not be
empty, and it is never rendered into SQL.

## Route a single row

`INSERT`, `UPDATE` and `DELETE` resolve the bucket from the entity instance and execute on the owning
shard connection:

```csharp
context.CreateInsertBuilder<Order>()
    .Values(new Order { Id = 1, Tenant = "acme", Total = 10m })
    .Insert();

context.Update(new Order { Id = 1, Tenant = "acme", Total = 12m });
context.Delete(new Order { Id = 1, Tenant = "acme" });
```

A point read routes from an equality on the shard key in the predicate:

```csharp
var orders = context.From<Order>()
    .Where(order => order.Tenant == tenant)
    .Select(order => order.Total)
    .ToList();
```

The bucket also works from an explicit key or variant:

```csharp
context.From<Order>().WithShardKey(tenant).ToList();
context.From<Order>(new MappingVariant("512")).ToList();   // the bucket number as text
```

`WithShardKey` takes one value per key property, in the declared order; the section
[The bucket of a row](#the-bucket-of-a-row) below covers the accepted value types and how to ask the
router for a bucket without a query.

A predicate that carries no shard-key equality is **rejected before SQL** instead of silently reading
the default table or scanning every shard. Add the equality, call `WithShardKey(...)`, or fan out over
buckets.

## The bucket of a row

`WithShardKey(...)` takes the shard-key values **in declared order** — a composite key has one value per
property — and returns a builder whose variant is the bucket that tuple hashes to:

```csharp
context.From<Order>().WithShardKey(tenant);          // Order declares [ShardKey(nameof(Tenant))]
// the same as: context.From<Order>(router.ResolveShard(typeof(Order), [tenant]))
```

A composite key takes one value per property, in the declared order:

```csharp
[ShardKey(nameof(Tenant), nameof(Region))]
public sealed class Shipment { /* ... */ }

context.From<Shipment>().WithShardKey(tenant, region);
```

* The order comes from `HasShardKey`, `[ShardKey]`, or the custom `IShardKeyProvider` passed to
  `UseSharding(topology, keyProvider)`.
* The value count must match the key exactly, and `null` is a value like any other.
* The value **types** are part of the key: `int 5` and `long 5` hash to different buckets, and only
  `null`, `int`, `long`, `short`, `byte`, `Guid`, `string`, `bool`, `DateTime`, `DateTimeOffset` and
  `decimal` are supported. An enum, `uint`, `double`, `float` or `char` key property throws
  `ArgumentException` instead of hashing.
* It returns a new builder: the one you called it on stays unscoped. When you already know the bucket,
  `From<Order>(new MappingVariant("512"))` is the same thing.

### Ask the context for a bucket

`GetShardRouter()` returns the router the context routes with, so a bucket can be resolved without
building a query and without keeping the topology at hand. `TryGetShardRouter` reports whether sharding is
configured at all:

```csharp
var router = context.GetShardRouter();             // throws when the context is not sharded

int bucket = router.GetBucket(order);              // from an instance: reads the key properties
MappingVariant variant = router.GetScope(bucket);    // that bucket as a variant

var same  = router.ResolveShard(typeof(Order), [order.Tenant]);   // from explicit values
var shard = router.GetShard(bucket);                              // "pg-2"
```

`GetShardRouter()` is the object `UseSharding` installed as the builder's variant resolver and the context
kept, so a bucket resolved here is exactly the bucket the statement would execute on. `GetBucket` throws
for an entity type that declares no shard key, and `Resolve` returns `MappingVariant.Default` for it. The
rest of the contract — `GetShardKey`, `ShardIds`, `BucketCount` — is listed on `IShardRouter`.

For a list of rows the context does the same work in bulk: `GroupByBucket(rows)` resolves every instance and
returns one group per bucket, ordered by bucket number, each carrying `Bucket`, the addressing `Variant` and
its `Rows`.

A shard's connection string is topology data, not routing data: the context opens the shard's connection
itself from the shard id, and only code that opens its own ADO.NET connection needs the topology.

### Per-bucket and per-shard work

A write is routed from the instance, so a group of rows does not need its bucket computed by hand — it
needs **one SQL statement per bucket**, because a bucket is a physical table on a shard. `GroupByBucket` resolves
every row with the context's own router and hands back one group per bucket. A multi-row insert takes the
group's rows and writes them in one round trip; rows of different buckets in one insert are rejected before
SQL, since one `INSERT` names one table:

```csharp
foreach (var entitiesPerBucket in context.GroupByBucket(orders))
{
    context.CreateInsertBuilder<Order>()
        .Values(entitiesPerBucket.Rows)  // one multi-row INSERT per bucket
        .Insert();
}
```

When the rows are already collected in one list, the insert builder can take the mixed list itself:
`ValuesAcrossBuckets` groups the rows by bucket (the same grouping `GroupByBucket` returns), and the
terminal runs one INSERT per bucket and returns the total number of inserted rows. Buckets that share a
physical shard run sequentially on that shard; different shards run in parallel, bounded by the
`parallelism` argument (clamped to `[1, shardCount]`, defaulting to the number of shards the rows touch):

```csharp
var inserted = await context.CreateInsertBuilder<Order>()
    .ValuesAcrossBuckets(orders)                    // rows of every bucket, one call
    .InsertAcrossBucketsAsync(parallelism: 4, cancellationToken);
```

The synchronous terminal is `InsertAcrossBuckets(parallelism: ...)`. Builder options set before
`ValuesAcrossBuckets` — `OnConflictDoNothing()`, `IgnoreFilters(...)` — apply to every per-bucket
insert, and the plain one-bucket `Values(...).Insert()` path is unchanged. There is no cross-shard
atomicity: every shard group is attempted even when another shard fails, the remaining buckets of the
failed shard are skipped, the first failure is thrown, and rows already inserted stay inserted.

To run several statements on one bucket, use a batch: one session, one round trip, one variant.

```csharp
foreach (var entitiesPerBucket in context.GroupByBucket(orders))
{
    context.CreateBatchBuilder()
        .Insert(context.CreateInsertBuilder<Order>().Values(entitiesPerBucket.Rows))
        .Query(context.From<Order>(entitiesPerBucket.Variant).Select(order => order.Id))
        .ToList();                   // every step on that bucket's shard, one round trip
}
```

The same holds for a read: address the **bucket**, not the shard, and let the router pick the server.
`GetPhysicalTableName<Order>(variant)` answers where that bucket lives physically (`bucket_7.Orders`, or
`Orders_7` in the suffix mode); [One batch, one topology](34-routing-data-to-topologies.md#one-batch-one-topology)
has the batch rule in full.

### When a pin is needed

Routing picks a host **per command**, so reads, writes and batches need no pin — the bucket already
decides the server. A pin is for the opposite case: state that must outlive one command on one server.

`PinHost(topology, hostId)` keeps every command of that topology on one host until the handle is disposed:

- a server-side session you prepared — a temp table, `SET`, an advisory lock, a prepared statement — where
  the next command has to reach the same connection;
- read-your-write on a picker that rotates (`RoundRobinTopology`), where two commands would otherwise land
  on different servers;
- a shard you are about to load and want to keep warm.

```csharp
var router = context.GetShardRouter();
var shards = context.GroupByBucket(orders)
    .GroupBy(entitiesPerBucket => router.GetShard(entitiesPerBucket.Bucket));

foreach (var shard in shards)
{
    using var pin = context.PinHost("sharding", shard.Key);   // for this topology a host id is a shard id
    // every command of the topology runs on that shard until the block ends
}
```

For a shard topology a host id **is** a shard id, and a pin overrules the bucket: while it is alive every
command of that topology runs on the pinned shard, whatever bucket its variant names. Group by shard before
pinning, and never address another shard's bucket inside the block. The default topology cannot be pinned —
its host is fixed when the context is created, because unrouted commands, raw SQL and the context
transaction run there. A pin belongs to the topology, not to the context: a newer pin replaces an older
one, disposing the older handle then does nothing, and `UnpinHost` releases it without a handle.

## Fan out over buckets

`AcrossBuckets()` runs the query once per bucket and returns **one result vector per bucket**. The array
is indexed by bucket number — its length is the configured bucket count — and the library never merges,
re-orders or aggregates across buckets:

```csharp
var totals = context.From<Order>()
    .AcrossBuckets()
    .Where(order => order.Total > 100m)
    .Select(order => order.Total)
    .ToList();

// totals.Length == bucketCount; totals[b] holds the rows of bucket b
var grandTotal = totals.SelectMany(vector => vector).Sum();   // the caller decides
```

Per-bucket operators (`Where`, `OrderBy`, `Distinct`, `Select`) apply to every bucket independently:
`OrderBy` sorts each vector, it does not produce a globally ordered sequence.

Scalar terminals return one value per bucket:

```csharp
int[] counts = context.From<Order>().AcrossBuckets().Count();
bool[] any = context.From<Order>().AcrossBuckets().Any();
Order[] first = context.From<Order>().AcrossBuckets().OrderBy(order => order.Id).First();
```

`AcrossBuckets(...).Buckets` lists the buckets the fan-out covers. `AsAsyncEnumerable()` streams the
result one vector at a time in bucket order, sequentially, so a large fan-out does not have to
materialize every bucket at once.

### Update rows across buckets

Define a typed `UPDATE` once and execute it over all or selected buckets — no manual per-bucket
routing or scheduling:

```csharp
int[] updated = context.CreateUpdateBuilder<Order>()
    .Set(order => order.Status, "archived")
    .Where(order => order.Total > 100m)
    .AcrossBuckets()
    .Update();   // one affected-row count per bucket, in bucket order

// selected buckets only; results keep the supplied order
int[] selected = await context.CreateUpdateBuilder<Order>()
    .Set(order => order.Status, "archived")
    .Where(order => order.Total > 100m)
    .AcrossBuckets([3, 5], parallelism: 1)
    .UpdateAsync(cancellationToken);
```

Starting from a shard query works too; a predicate already applied to the query becomes part of the
update filter:

```csharp
int[] counts = context.From<Order>().AcrossBuckets()
    .CreateUpdateBuilder<Order>()
    .Set(order => order.Status, "archived")
    .Update();
```

Both entry points return a `ShardUpdateBuilder<TEntity>`: its `Set`/`Where`/`IgnoreFilters`
calls mirror `UpdateBuilder<TEntity>`, `Buckets` lists the buckets the fan-out covers in
result order, and `Update()`/`UpdateAsync()`/`ToSql()` are the terminals.

Each bucket executes its own copy of the statement under its own mapping variant, so the bucket
table (or schema), its shard connection and the applicable global query filters are preserved per
bucket; `IgnoreFilters()` on the builder applies in every bucket. Parallelism is bounded across
**physical shards**, exactly like the read fan-out: buckets that share a shard run sequentially on
that shard's connection, different shards run in parallel up to the limit (the shard count by
default; `parallelism: 1` serializes the whole fan-out — see
[Execution and parallelism](#execution-and-parallelism)). The context must be configured with a
shard router (`UseSharding`); selected buckets must be distinct and within the topology.
`ToSql()` renders the per-bucket statements without executing them.

There is no transaction or atomicity across shards: when the fan-out uses several connections, a
failure in one bucket aborts the call while other buckets may already have been updated. The
row-returning `Returning()` form is not fanned out — route a single bucket as usual, or read the
updated rows back with `AcrossBuckets()` after the update.

### Prepare the fan-out once and reuse it

`PrepareBuffered()` freezes the query shape and the ordered bucket set of a buffered fan-out. The
prepared handle does not keep the context that created it: execute it through any context with a
compatible provider/dialect and an equivalent mapping for the entity, with fresh positional values
on every call:

```csharp
var prepared = context.From<Order>()
    .AcrossBuckets()
    .Where(order => order.Total > SqlFunctions.Parameter<decimal>(0))
    .Select(order => order.Total)
    .PrepareBuffered();

context.Dispose();

List<decimal>[] rows = prepared.ToList(otherContext, 100m);          // one value set for every bucket
List<decimal>[] more = await prepared.ToListAsync(otherContext, cancellationToken, 200m);
decimal[][] arrays = prepared.ToArray(otherContext, 100m);            // the same rows, one array per bucket
decimal[][] moreArrays = await prepared.ToArrayAsync(otherContext, cancellationToken, 200m);
int[] counts = prepared.Count(otherContext, 100m);                    // one server-side count per bucket
int[] moreCounts = await prepared.CountAsync(otherContext, cancellationToken, 200m);
bool[] any = prepared.Any(otherContext, 100m);                        // one server-side existence per bucket
bool[] moreAny = await prepared.AnyAsync(otherContext, cancellationToken, 300m);
await foreach (var vector in prepared.AsAsyncEnumerable(otherContext, cancellationToken, 100m))
{
    // vector holds one bucket's rows (empty for an empty bucket), in fixed bucket order
}
```

The entity facade (without `Select`) also exposes the cardinality terminals `First` and `Single`,
selected at execution on the same handle — one row per bucket, bounded on the server exactly like
the ordinary terminals:

```csharp
var preparedEntities = context.From<Order>()
    .AcrossBuckets()
    .Where(order => order.Total > SqlFunctions.Parameter<decimal>(0))
    .PrepareBuffered();

Order[] firsts = preparedEntities.First(otherContext, 100m);    // the first matching row of every bucket
Order[] singles = preparedEntities.Single(otherContext, 200m);  // the only matching row of every bucket
```

A bucket with no matching row fails `First`, and a bucket with zero or more than one matching row
fails `Single`; the whole call throws, just as the immediate `ShardQuery<TEntity>` terminals do —
there is no partial result.

Results keep the supplied bucket order, including empty buckets, and the ordinary batching
applies: on a batch-eligible shape each participating shard connection receives one send per
invocation. A context whose provider/dialect differs, or whose effective mapping for the entity
cannot be established as equivalent, is refused with `InvalidOperationException` before any SQL
reaches a shard.

The terminal is chosen at execution, on the same handle: `Count → ToList → Count` returns the
count of the second call for its own values, not a stale result of the first. `ToArray`/`ToArrayAsync`
are the array form of the buffered list (empty buckets stay empty arrays), and `Any`/`AnyAsync`
return one server-side existence result per bucket — `false` for an empty bucket — without
materializing the rows. `AsAsyncEnumerable` streams the rows the same way the ordinary terminal
does: one vector per bucket, sequentially in the fixed bucket order including empty vectors,
never one flattened stream of rows. Streaming is not batched: like ordinary `AsAsyncEnumerable`,
it executes one bucket at a time on that bucket's current connection and yields its vector
before moving to the next bucket, so stopping an enumeration early does not run the buckets it
never reached. The count, existence, first and single shapes are built at their first use through
the handle and reused while they stay compatible — preparing the fan-out does not build shapes for
terminals that are never called. Ownership is re-resolved on every invocation, so when a bucket's
owner changes between runs the same handle regroups the buckets by their current connections
without re-preparing. Concurrent calls through separate compatible contexts may overlap; each
call applies its own values, routing and access checks. The prepared surface currently exposes
the buffered list (`ToList`/`ToListAsync`), its array form (`ToArray`/`ToArrayAsync`), count
(`Count`/`CountAsync`), existence (`Any`/`AnyAsync`) and streaming (`AsAsyncEnumerable`)
terminals on both facades, plus `First` and `Single` on the entity facade; the other terminals
stay on the immediate `ShardQuery` API.

### Read selected buckets or run a manual scoped batch

Use a SQLite context for these calls. If buckets 3 and 5 resolve to one connection, select just
those buckets or use the manual scoped batch entry for the same read:

```csharp
var vectors = context.From<Order>().AcrossBuckets([3, 5], parallelism: null)
    .Select(order => order.Id).ToList();
var results = context.CreateBatchBuilder()
    .AddQuery(context.From<Order>().Select(order => order.Id))
    .AcrossBuckets([new("3"), new("5")])
    .Execute();
```

The selected fan-out preserves the supplied bucket order. Eligible reads share the same batch
planner and executor as the manual scoped batch. In the manual call, SQLite variants on the same
connection share one physical batch; groups on different connections run in parallel. Steps
preserve their order within each variant, and result sets follow the input variant order
regardless of completion order (`AsAsyncEnumerable()` streams one `BatchResult` per variant in
that order). There is no global execution order or transaction across connections. For temporary
tables and verbatim `Raw`, use the manual entry described in
[Executing statements in one batch](25-sql-batch.md): declarations run with the same captured
inputs for every variant, temporary tables are dropped and recreated per variant on a shared
session, and parameterized `Raw` names are uniquified per variant copy — `Raw` effects remain
in the shared SQL session.

For MySQL and MariaDB, the same manual and selected-`AcrossBuckets` read calls use the common
batch planner and executor when buckets 3 and 5 share a shard connection. Each call sends one
joined SQL command in that session. To manage a temporary table, use the manual
[`CreateTempTable` declaration](25-sql-batch.md#run-one-declaration-for-several-mapping-variants).
The table is recreated per variant on the session; `Raw` effects remain in the shared session.

For a SQLite or PostgreSQL group's deferred temporary view, declare `AsTempView()` once and read
it in the manual scoped batch. The group's connection stays the same; the view is created before
its read and dropped after, per variant. `Raw` runs in that session and its effects are not
isolated. Bind parameters in the reading query, not in the view definition. For PostgreSQL, the
compatible group uses one native batch on one connection. See the
[deferred view example](25-sql-batch.md#read-a-deferred-temporary-view-in-a-scoped-batch).

On PostgreSQL, a direct read of a deferred `AsTempTable()` source declared once keeps its drop,
creation, and read on the same connection for each variant. Register the read with
`AddQuery(context.From(source).Select(...))`; you don't pass the variant again. A single derived
projection over that read also uses the same variant source and connection. See
[Read a deferred PostgreSQL table in a scoped batch](25-sql-batch.md#read-a-deferred-postgresql-table-in-a-scoped-batch).

For PostgreSQL, the manual scoped batch can also run one `UPDATE … FROM … RETURNING` CTE and
read its returned rows first, with an optional ordinary table read in the same variant. The
update and both reads stay in the group's batch on one session. See
[Read updated rows in a PostgreSQL scoped batch](25-sql-batch.md#read-updated-rows-in-a-postgresql-scoped-batch).

You can also create the work table with `CreateTempTable`, read the update's `RETURNING` rows,
read that same `work` through a derived select, and drop it. Each compatible group still uses one
batch and one session. See
[Read a managed work table after a PostgreSQL update CTE](25-sql-batch.md#read-a-managed-work-table-after-a-postgresql-update-cte).

On SQL Server, the manual scoped batch also supports managed integer variables inside an
eligible group's single batch and session. Use `SqlServerVariantVariables.For(batch)` on the
builder before scoping it. Only the managed variable names are isolated per variant copy; `Raw`
effects remain in the group's session. See the
[SQL Server variable example](25-sql-batch.md#use-managed-integer-variables-in-a-sql-server-scoped-batch).

## Execution and parallelism

The fan-out groups buckets by their owning shard:

- `ToList` and `ToArray` (including their async versions) batch eligible queries that share a
  shard connection when the provider supports it. Each bucket still has its own result set.
  Generated parameter names include the bucket's mapping variant. When batching doesn't apply,
  for example because a query uses caller-supplied SQL parameter names that can't be scoped to the
  bucket, queries run sequentially on that shard;
- different shards run **in parallel**, up to a limit that defaults to the number of shards;
- `AcrossBuckets(parallelism: 1)` serializes the whole fan-out; the value is clamped to
  `[1, shardCount]`.

```csharp
var vectors = await context.From<Order>()
    .AcrossBuckets(parallelism: 4)
    .Where(order => order.Total > 0m)
    .ToListAsync(cancellationToken);
```

## Cache, identity and rebalancing

- Plans, metadata and row materializers are keyed by `(entity type, mapping variant)`, so two buckets never
  share a prepared statement, a parameter prefix or a cached table name.
- The variant-less shortcuts (the shared `Any` command, the scalar-terminal artifacts) are bypassed for a
  bucket-scoped builder: a scoped statement is rendered and executed for that bucket only.
- A bucket's placement depends on its number alone. Adding or removing a server never renames a table or
  a schema, so no redeploy and no DDL change is needed.
- Consistent (rendezvous) hashing is used without virtual nodes: a new shard takes over only the buckets
  it wins (about `1/(K+1)` of them), and removing a shard returns exactly those buckets to their previous
  owners. With the built-in avalanche score, 4096 buckets spread over three shards as
  32.25 / 34.30 / 33.45 %.
- When a bucket changes owner, its rows still live in the old server. Copying them is the application's
  responsibility; the library only computes the ring and the placement.

## Sharding as data routing

Sharding is one rule in the general routing model. `ShardTopology` implements `IHostTopology` (see
[Routing data to topologies](34-routing-data-to-topologies.md)): the shard router claims the entity types
that declare a shard key or carry a bucket variant, and the topology turns the bucket into the owning
shard's connection string. These are exactly the two contracts sharding is built on — the generic
`IHostTopology` and [`MappingVariant`](33-runtime-mapping-variant.md). Sharding neither extends nor
replaces them: it only decides who puts the bucket into the variant and what that bucket means physically.
The rest of the routing machinery — the single-topology rule for one statement, host pinning and
transactions on a routed host — applies to sharded statements unchanged:

```csharp
// Keep a session on one shard, for example one you are about to load.
context.PinHost("sharding", "pg-2");
```

The topology name sharding rules refer to is `"sharding"`.

With `CreateBatchBuilder()`, run one batch per bucket: the ordinary builder rejects steps from
different buckets. When reading a lazy temporary table for bucket `b`, give the source query the
same variant so the `CREATE ... AS SELECT` and read share a session
([One batch, one topology](34-routing-data-to-topologies.md#one-batch-one-topology)).
With `AcrossBuckets(variants)` on the batch builder, one physical batch uses one session per
connection group; a single call can use one or several such groups. `Raw` runs in its group's
session and its effects there are not isolated by variant.

## Limitations

- Fan-out results are per-bucket vectors. Global `ORDER BY`, `LIMIT`/`OFFSET`, `DISTINCT` and aggregates
  across buckets are not composed: combine the vectors on the client.
- A fan-out can use one connection or several. When it uses several, there is no transaction or
  atomicity across connections.
- Data migration during rebalancing, distributed transactions (2PC) and online shard-count changes that
  keep a bucket table on the old server are out of scope.
- A `params`-supplied value that only exists at execution time cannot be extracted from the predicate;
  capture the value in a closure, call `WithShardKey(...)`, or fan out.
- For [bulk inserts](22-bulk-insert.md), pass one bucket's `MappingVariant` and supply only rows
  for that bucket. Bulk insert doesn't split rows across shards; use
  `ValuesAcrossBuckets(...).InsertAcrossBucketsAsync(...)` for a mixed-bucket typed insert instead.
- A mixed-bucket insert (`ValuesAcrossBuckets`) has no cross-shard atomicity, ordering guarantee or
  retry: a failed shard stops its remaining buckets, other shards are still attempted, and the first
  failure is thrown with already-inserted rows left in place.
- `ExecuteRaw`/`ExecuteProcedure` run on the context connection and carry no variant: address a bucket's
  table on its shard with `FromSql` under a variant, or with a context already pointed at that shard.

## Features in this guide

Follow a code for the feature description and provider support.

| Code | Feature |
| --- | --- |
| [`DRT-002`](../features/index.md#drt-002) | Select a bucket by key with `WithShardKey` in a SQL context |
| [`DRT-003`](../features/index.md#drt-003) | Read across buckets with `AcrossBuckets` |
