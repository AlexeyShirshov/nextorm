# Query a Valkey index

Use this guide to map an existing HASH or JSON index and query it with Nextorm.
For server and client prerequisites, see the [Valkey provider](../connecting-providers/valkey.md).

## Map the index

Configure the index and its properties together in `From<T>(cfg)`. Use
`HasValkeyIndex` for the index name and storage format, and
`Property(...).HasValkeyField(...)` for each indexed property.

This example uses a connected standalone `GlideClient` named `client`. The
external HASH index `books` has a `TEXT` attribute named `title` and a
`NUMERIC SORTABLE` attribute named `year`, backed by hash fields with the same
names:

```csharp
using NextORM.Core;
using NextORM.Valkey;

using var context = new ValkeyDataContext(client, ownsClient: false);
var books = context.From<Book>(mapping =>
{
    mapping.HasValkeyIndex("books", ValkeyStorageKind.Hash);
    mapping.Property(book => book.Title)
        .HasValkeyField("title", "title", ValkeyFieldKind.Text);
    mapping.Property(book => book.Year)
        .HasValkeyField("year", "year", ValkeyFieldKind.Numeric, sortable: true);
});

var recent = await books
    .Where(book => book.Year >= 2020)
    .OrderByDescending(book => book.Year)
    .Limit(20)
    .Select(book => book.Title)
    .ToListAsync();

public sealed class Book
{
    public string Title { get; set; } = "";
    public int Year { get; set; }
}
```

With `ownsClient: false`, you dispose the client separately. Pass `true` to
transfer that responsibility to the context.

Pass the callback on the first `From<T>(cfg)` call for a type on this context.
Later `From<T>()` calls reuse the configuration. Use the standard
`HasConversion(...)` on the property builder to configure a converter.

`alias` names the indexed attribute used in queries; `storagePath` names the
source field or path used for reading. For a JSON index, use
`ValkeyStorageKind.Json` and match the externally configured paths and aliases,
for example `$.details.title` with alias `title`. A HASH field that is absent,
a missing JSON path, and an explicit JSON `null` are distinct representations.
Choose the matching `ValkeyNullSemantics` for materialization; a nullable
mapping does not imply that a null predicate is translatable. Identity is
opt-in: choose a `ValkeyKeyMode` and mark one property with `Key()`. For
`ReturnedKey`, configure that property's converter from `string` or `byte[]`.

## Search text

Use the shared `SqlFunctions.Sql.contains` predicate to match a token in an
indexed `TEXT` property. Use `ValkeySearch.Score()` to read the relevance
score returned by Valkey:

```csharp
var hits = await context.From<Book>()
    .Where(book => SqlFunctions.Sql.contains(book.Title, "database"))
    .Select(book => new { book.Title, Score = ValkeySearch.Score() })
    .Limit(20)
    .ToListAsync();
```

Valkey accepts one literal token in `contains`. It escapes punctuation and
rejects whitespace in the token. Use `ValkeySearch.Phrase` for a phrase and
`ValkeySearch.Prefix` for a token prefix. Tokenization and
matching follow the index configuration, not .NET string rules.
`string.Contains` is not full-text search. `Score()` returns the native
`double` from `WITHSCORES` on Search 1.3.0 GA. BM25STD is internal to the server
path: the provider exposes no scorer selection or guarantee about score
scale, stability, or equivalence to another implementation. Don't combine
score projection with grouping or vector search.

## Find the nearest vectors

Use the shared `VectorSearch` API. This example assumes an existing HASH
index named `vector-books` with a `TEXT` field named `title` and a
two-dimensional `FLOAT32` vector field named `embedding` configured with
`FLAT` and `L2`. Configure the index in `From<VectorBook>(cfg)` and query it:

```csharp
var vectorBooks = context.From<VectorBook>(mapping =>
{
    mapping.HasValkeyIndex("vector-books", ValkeyStorageKind.Hash);
    mapping.Property(book => book.Title)
        .HasValkeyField("title", "title", ValkeyFieldKind.Text);
    mapping.Property(book => book.Embedding)
        .HasValkeyField("embedding", "embedding", ValkeyFieldKind.Vector,
            loadable: false,
            vector: new ValkeyVectorOptions(2, "L2", "FLAT", "FLOAT32"));
});

var queryVector = new Vector([0.12f, -0.34f]);
var neighbors = await vectorBooks
    .VectorSearch(book => book.Embedding, queryVector,
        VectorDistanceMetric.Euclidean, 10,
        (book, distance) => new { book.Title, Distance = distance },
        VectorSearchMode.Exact)
    .ToListAsync();

public sealed class VectorBook
{
    public string Title { get; set; } = "";
    public Vector Embedding { get; set; } = new([]);
}
```

Match `Cosine`, `Euclidean`, or `DotProduct` to the field's `COSINE`, `L2`,
or `IP` metric, respectively. Use `Exact` with `FLAT` and
`Approximate` with `HNSW`. Valkey rejects metric or mode mismatches.
The shared API returns Euclidean distance instead of squared L2 and
negative inner product instead of `1 - dot`.

The server applies `Where` filters before selecting up to `topK` nearest
neighbors, then returns them in ascending distance order. Paging and `Any`,
`First`, and `Single` operate within that bounded set without changing K.
KNN `Count`/`LongCount`,
grouping, and conflicting sorts are excluded. `Last` is only meaningful if
the server can reverse the order without changing the top-K set. A stored
vector payload is distinct from an indexed vector or its distance; omit the
payload from the projection unless the mapping declares a readable stored
representation. The projection in the example reads only the title and
distance, so `Embedding` can be mapped with `loadable: false`.

## How Nextorm translates a query

The fluent builder creates a `QueryCommand`. Nextorm prepares its expressions
and uses the entity metadata to resolve the Valkey index and attribute aliases.
For example, `book.Year >= 2020` becomes `@year:[2020 +inf]` with the `year`
alias from the mapping.

At execution, the provider binds parameter values and validates the index
schema using `FT.INFO`. It sends ordinary reads and vector searches as
`FT.SEARCH`, and grouping and aggregate projections as `FT.AGGREGATE`.
Valkey performs the search and aggregation; Nextorm decodes the returned values
into the requested result. Unsupported expressions fail with an error.

## Query and consistency limits

The server-side target includes mapped NUMERIC and TAG predicates,
projections, schema-compatible sorting, paging, and ordinary `Any` and
unpaged `Count`/`LongCount`. The aggregate target includes grouping by
NUMERIC or TAG keys, `Count`, `Sum`, `Min`, `Max`, `Average`, and `Having`
over aggregate results. Not every combination translates; in particular,
don't assume scalar count over paging or grouping means LINQ
count-of-sequence. Search comparisons, sorting, computed numeric
projections, and numeric aggregates use `double` semantics. `decimal`
values and `long` values beyond 2^53 can lose precision even when the stored
value can be read exactly.
Do not use NUMERIC equality as an exact identity or access-control boundary.
Use an exact key or a TAG mapping with matching case and separator semantics.

Use `Offset`, `Limit`, or `Page`. `Limit(0)` is unbounded, not an empty page;
for KNN it's still bounded by K. For unchanged data, the target is to read
all matching rows or report that server limits prevent complete enumeration,
not silently return the default ten hits. There are no snapshots, read
transactions, or locks: concurrent changes can cause skipped or duplicate
rows between pages. Don't rely on order among equal sort keys.

Queries use one index. Unsupported shapes fail before a data query; the
provider doesn't filter, sort, group, or join data on the client. Writes,
index administration, raw SQL and procedures, joins, user subqueries,
`LoadWith`, set and window operations, `Distinct`, grouping sets and rollups,
JSON/CSV export streaming, cluster use, `FT.HYBRID`, `ADDSCORES`, vector range,
cursors, and half-precision vectors are outside the contract.
