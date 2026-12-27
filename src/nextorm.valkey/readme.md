# Nextorm — Valkey provider

`nextorm.valkey` runs read-only Nextorm queries against externally managed
Valkey Search indexes over HASH and JSON documents. It isn't a SQL dialect or
a replacement for the Valkey client.

The package targets .NET 10 and .NET 11. The server target is standalone
Valkey Core 9.1.0 or later with Valkey Search 1.3.0 GA and, for JSON indexes,
a compatible Valkey JSON module. Live compatibility verification is pending.

1. Create and populate a Search index outside Nextorm.
2. Pass a connected standalone `GlideClient` to
   `new ValkeyDataContext(client, ownsClient: false)`. Pass `true` if the
   context should dispose the client.
3. In the first `From<TEntity>(cfg)` call, configure the existing index with
   `HasValkeyIndex` and each indexed property with `Property(...).HasValkeyField(...)`.
   Set `alias` to the indexed attribute and `storagePath` to the HASH field
   or JSON path.

The context checks index metadata before searching. Unsupported queries
don't fall back to client evaluation. Indexed numeric operations use
`double` semantics and can lose `decimal` or large `long` precision.
Paging isn't snapshot-consistent. The provider doesn't support writes,
index administration, transactions, raw SQL, or cluster use.

`ValkeySearch.Score()` exposes the module's native `WITHSCORES` value. The
server's internal scorer is not configurable through Nextorm, and the
provider doesn't guarantee the algorithm or score scale.

See [Query a Valkey index](https://github.com/AlexeyShirshov/nextorm/blob/main/docs/connecting-providers/valkey.md)
for mapping, full-text score and vector distance examples, and query limits.
