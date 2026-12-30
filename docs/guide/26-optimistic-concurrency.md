# Optimistic concurrency and change tracking

> nextorm deliberately has no change tracking and no identity map, so concurrency is explicit: put the
> expected token in `Where`, and read `0` affected rows as a conflict. This page shows that pattern, how
> to read the new token back, the token-guarded upsert, and how to build a thin change-tracking layer on
> top when you want `SaveChanges`-style ergonomics.

**Prerequisites:** [Data modification (UPDATE)](19-update-statement.md) · [Data modification (MERGE)](21-merge-statement.md) · [Transactions](23-transactions.md) · [Entities and metadata](../getting-started/03-entities-and-metadata.md)

## Why there is no built-in change tracker

A change tracker is useful only when the framework **owns** the loaded entity. It keeps the instance in an identity map, remembers its original values, detects mutations, and turns them into `UPDATE`s in `SaveChanges`. nextorm does not take on that role; it provides an explicit query and DML surface ([Limitations and out-of-scope features](../advanced/limitations.md)):

* every terminal (`ToList`, `Update`, `Insert`, `Merge`, `Delete`, ...) issues exactly one command and
  returns its result;
* a loaded row is a plain POCO the caller owns; the context never sees it again;
* there is no identity map, no original-values snapshot and no "changed properties" concept.

Because nextorm does not retain a loaded entity, it cannot remember the token value from the read and add a concurrency check automatically. The pattern needs two primitives that nextorm already provides: a `WHERE` predicate that compares the token and the affected-row count. Optimistic concurrency is therefore a **pattern** built on the explicit API, not an `IfUnchanged`/`WithRefresh` feature shipped by the library.

## The token column

Optimistic concurrency needs a value that changes on every write. Map it as an ordinary property; nextorm
compares it like any other column.

| Token | Provider | Mapped as | Notes |
|---|---|---|---|
| `long` / `int` version | all | `long Version { get; set; }` | application-managed; increment in the same statement |
| `rowversion` / `timestamp` | SQL Server | `byte[] Version { get; }` | database-managed; mark computed |
| `TIMESTAMP ... ON UPDATE CURRENT_TIMESTAMP` | MySQL / MariaDB | `DateTime Version { get; set; }` | database-managed |
| `xmin` (system column) | PostgreSQL | `uint Revision { get; set; }` | no native rowversion column; map the system column with `[Column("xmin")]` and mark it computed, `uint` is the CLR type for `xid` |

```csharp
[SqlTable("orders")]
public interface IOrder
{
    [Key] long Id { get; }
    string Status { get; set; }
    long Version { get; set; }   // application-managed concurrency token
}
```

A database-managed token is never written by the application, so mark it computed
(`[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` or `.Computed()`) — `Set(entity)` then skips it
automatically.

Choose a pattern based on the operation you need:

| Situation | Pattern |
|---|---|
| Update an existing row and detect a stale write | On providers that report affected rows, put the key and original token in `Where`; treat zero affected rows as a conflict. |
| Return the updated token from the same statement | Use `Returning` on a provider that supports it. |
| The row may or may not exist | Use a token-guarded `MERGE` on a provider that supports conditional branches. |
| Add `SaveChanges`-style tracking | Build a user-land tracker from the explicit update and batch APIs. |

## Check on update

To guard the write, keep the token read with the row and include both the key and that original token in `Where`. The example uses an application-managed version and increments it in the same SQL statement; for a database-managed token, compare it in `Where` but do not add it to `Set`:

```csharp
public sealed class ConcurrencyException(string message) : Exception(message);

var originalVersion = order.Version;

var affected = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Set(o => o.Version, o => o.Version + 1)          // portable: bump in SQL
    .Where(o => o.Id == order.Id && o.Version == originalVersion)
    .Update();

if (affected == 0)
    throw new ConcurrencyException($"Order {order.Id} was modified by someone else.");
```

```sql
-- PostgreSQL
update orders set status = @p0, version = version + 1 where (id = @p1 and version = @p2)
```

* `Where` is the same predicate translator as a query `WHERE`, so `Version == originalVersion` binds the
  token as a parameter, not as inline SQL.
* `Set(o => o.Version, o => o.Version + 1)` increments atomically in the database — no
  read-modify-write race in application code.
* Drop the version predicate and the update becomes *last write wins*.
* For a database-managed token, do not `Set` it at all (it is computed); only compare it in `Where`.

`0` affected rows is deliberately ambiguous: the row may have been deleted, or its token may have
changed. If you need to tell the two apart, run one extra `FirstOrDefault` on the key.

## Read the new token back

A successful update changes the token. If the provider can return rows, request the new value in the same statement:

```csharp
var row = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Set(o => o.Version, o => o.Version + 1)
    .Where(o => o.Id == order.Id && o.Version == order.Version)
    .Returning(o => new { o.Id, o.Version })          // UPDATE ... RETURNING / OUTPUT
    .Single();

order.Version = row.Version;                          // caller-owned write-back
```

```sql
-- PostgreSQL / SQLite
update orders set status = @p0, version = version + 1 where (id = @p1 and version = @p2) returning id, version

-- SQL Server
update orders set status = @p0, version = version + 1 output inserted.id, inserted.version where (id = @p1 and version = @p2)
```

`Returning` is available on PostgreSQL (`RETURNING`), SQLite (`RETURNING`, 3.35+) and SQL Server
(`OUTPUT`), on the predicate form only. MySQL/MariaDB and ClickHouse reject it — there, re-select the row
(inside the same transaction, if any) to obtain the new token. There is no framework-side "refresh":
nextorm does not hold your entity, so *you* assign the returned value, exactly like after any other read.

## PostgreSQL `xmin`

A PostgreSQL table has no `rowversion` column, but every row carries the `xmin` system column — the
transaction that last wrote it. Map it to an ordinary `uint` property (`uint` is the CLR type `xid` maps
to), and no separate version column is needed:

```csharp
[SqlTable("orders")]
public interface IOrder
{
    [Key] long Id { get; }
    string Status { get; set; }
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    [Column("xmin")] uint Revision { get; set; }   // system column, never written by the application
}
```

`xmin` is database-managed, so the property is marked computed
(`[DatabaseGenerated(DatabaseGeneratedOption.Computed)]` or `.Computed()`) and must never be `Set`; with
computed set, `.Set(entity)` skips it and an entity insert leaves the column alone. The check
and the write-back are the same as for any token — compare `Revision` in `Where` and read the new value
back with `Returning`:

```csharp
var affected = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Where(o => o.Id == order.Id && o.Revision == order.Revision)
    .Update();                                        // stale token → 0 rows

// The same check and the read-back can be combined in one statement:
var row = session.CreateUpdateBuilder<IOrder>()
    .Set(o => o.Status, "paid")
    .Where(o => o.Id == order.Id && o.Revision == order.Revision)
    .Returning(o => new { o.Id, o.Revision })         // UPDATE ... RETURNING xmin
    .Single();

order.Revision = row.Revision;
```

```sql
-- PostgreSQL
update orders set status = @p0 where (id = @p1 and xmin = @p2) returning xmin
```

The update is self-maintaining: `xmin` is the id of the transaction that last modified the row, so only a
write from a different transaction yields a new token (repeated writes in the same transaction keep it),
and there is nothing to bump in the `SET` clause.

Use `xmin` as an **equality** token only. Transaction ids are not monotonic, so never order by
`Revision` and never compare it with `<`/`>` — only `Revision == original` in `Where`. A `uint`
comparison/write parameter binds as PostgreSQL `xid`, a 32-bit transaction id subject to wraparound, so
an individual value is opaque.

## Token-guarded upsert

When the same row may or may not exist, a full `MERGE` can insert or update atomically and refuse a stale
match, on providers that render conditional branches (SQL Server, PostgreSQL 15+):

```csharp
session.CreateMergeBuilder<IOrder>()
    .Using(order)                                     // entity, batch or server-side query
    .OnKeys()
    .WhenMatched((t, s) => t.Version == s.Version)
    .ThenUpdate((t, s) => new { Status = s.Status })
    .WhenNotMatched().ThenInsert()
    .Merge();
```

Each update assignment names its destination and an explicit right-hand side:
`.ThenUpdate((t, s) => new { Status = s.Status })`.

```sql
-- SQL Server
merge into orders as target using (values (@p0, @p1, @p2)) as source (id, status, version) on target.id = source.id when matched and target.version = source.version then update set target.status = source.status when not matched then insert (id, status, version) values (source.id, source.status, source.version);

-- PostgreSQL 15+
merge into orders as target using (values (@p0, @p1, @p2)) as source (id, status, version) on target.id = source.id when matched and target.version = source.version then update set status = source.status when not matched then insert (id, status, version) values (source.id, source.status, source.version)
```

* A `WHEN MATCHED AND <token>` branch that does **not** fire leaves the existing row untouched — this is
  *skip if stale*, not *fail if stale*. Read the affected-row count or a `Returning` projection if you
  need to react; for a hard "throw on conflict", use the update pattern above.
* The conditional branch (`WHEN MATCHED AND ...`) is supported on SQL Server and PostgreSQL 15+ only;
  SQLite/MySQL/MariaDB support the key upsert only and reject the general `MERGE`. See
  [MERGE](21-merge-statement.md).

## Rolling your own change tracking

This example tracks only `Status`. `Load` stores the entity, its original status, and its version. `SaveChanges` compares the current status with that snapshot, batches the guarded updates, then reads the versions back to detect a missing row or a stale token and refresh the snapshot. Even a tracker for one entity type can send the writes as **one batch** instead of making one round trip per row:

```csharp
public sealed class OrderVersion
{
    public long Id { get; set; }
    public long Version { get; set; }
}

public sealed class OrderTracker
{
    private readonly IDataSession _ctx;
    private readonly Dictionary<long, (IOrder Entity, long Version, string Status)> _original = new();

    public OrderTracker(IDataSession session) => _ctx = session;

    public List<IOrder> Load()
    {
        var rows = _ctx.From<IOrder>().ToList();
        foreach (var row in rows)
            _original[row.Id] = (row, row.Version, row.Status);   // snapshot
        return rows;
    }

    public int SaveChanges()
    {
        var changed = _original
            .Where(x => x.Value.Entity.Status != x.Value.Status)  // detect changes
            .ToArray();
        if (changed.Length == 0)
            return 0;

        var batch = _ctx.CreateBatchBuilder();
        foreach (var (id, (entity, version, _)) in changed)
            batch.Update(_ctx.CreateUpdateBuilder<IOrder>()
                .Set(o => o.Status, entity.Status)
                .Set(o => o.Version, o => o.Version + 1)
                .Where(o => o.Id == id && o.Version == version));

        var ids = changed.Select(x => x.Key).ToArray();
        var result = batch
            .AddQuery(_ctx.From<IOrder>()
                .Where(o => ids.Contains(o.Id))
                .Select(o => new OrderVersion { Id = o.Id, Version = o.Version }))
            .Execute();

        var updated = result.Read<OrderVersion>().ToDictionary(r => r.Id);
        foreach (var (id, (entity, version, _)) in changed)
        {
            // absent → deleted; unchanged token → the UPDATE matched nothing
            if (!updated.TryGetValue(id, out var row) || row.Version == version)
                throw new ConcurrencyException($"Order {id} was modified or deleted.");
            _original[id] = (entity, row.Version, entity.Status);   // new snapshot
        }
        return changed.Length;
    }
}
```

* One `UPDATE ... WHERE id = @p AND version = @v` per changed row plus the read-back `SELECT` travel as
  a single batch — one round trip on one session ([Executing statements in one batch](25-sql-batch.md)).
* `BatchBuilder.Execute` requires at least one result-bearing query, so the read-back is not optional;
  that query is also the per-row conflict oracle. `RecordsAffected` is one driver total across the whole
  batch, so it can only say *that* some row conflicted, never *which* one.
* A row missing from the result was deleted; a row whose token still equals the original one did not
  match its `WHERE`. The new tokens are written back into the snapshot, so a second `SaveChanges` on
  the same tracker starts from the current values.
* The batch path needs `ISqlDialect.SupportsBatch` — PostgreSQL, SQL Server, SQLite, MySQL and MariaDB.
  ClickHouse and the in-memory context reject batches, so keep the per-row loop (one `Update()` per
  changed row) there.

Wrap `SaveChanges` in a transaction so a conflict rolls the whole unit of work back:

```csharp
await using var tx = await ((ITransactionManager)session).BeginTransactionAsync();
try
{
    tracker.SaveChanges();
    await tx.CommitAsync();
}
catch
{
    await tx.RollbackAsync();
    throw;
}
```

To generalise, diff the mapped properties instead of one field — `DataSessionCache.Metadata[typeof(T)].Properties`
exposes the mapping ([`IPropertyMetadata`](xref:NextORM.Core.IPropertyMetadata)) — or generate a typed
tracker with a source generator. nextorm deliberately stops at the primitives: an identity map, lazy
loading, `SaveChanges` ordering and a "changed property" model are out of scope
([Limitations and out-of-scope features](../advanced/limitations.md)).

## Provider support

| Provider | Token check (`WHERE` + row count) | `RETURNING` / `OUTPUT` on `UPDATE` | Conditional `MERGE` branch |
|---|---|---|---|
| PostgreSQL | yes | `RETURNING` | yes (15+) |
| SQL Server | yes | `OUTPUT` | yes |
| SQLite | yes | `RETURNING` (3.35+) | — (key upsert only) |
| MySQL / MariaDB | yes | — | — (key upsert only) |
| ClickHouse | predicate required; `UPDATE` reports **no** affected-row count | — | — |
| In-memory | — (query-only) | — | — |

ClickHouse is the notable exception: `ALTER TABLE ... UPDATE` reports no affected-row count, so the
`0 == conflict` test cannot be used there. Use a token in the `SET` expression that only matches the
expected value, or re-read the row, to detect contention.

## See also

- [Data modification (UPDATE)](19-update-statement.md)
- [Data modification (MERGE)](21-merge-statement.md)
- [Transactions](23-transactions.md)
- [Executing statements in one batch](25-sql-batch.md)
- [Data modification (INSERT)](17-insert-statement.md)
- [Data modification (DELETE)](18-delete-statement.md)
- [Limitations and out-of-scope features](../advanced/limitations.md)
