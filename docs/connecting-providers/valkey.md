# Valkey provider

Use `nextorm.valkey` to read HASH and JSON documents through an existing Valkey
Search index. `ValkeyDataContext` uses a standalone GLIDE client, not a SQL
`DataContext` or dialect. It doesn't write documents or manage indexes.

Install the provider package:

```bash
dotnet add package nextorm.valkey
```

The deployment target is standalone Valkey Core 9.1.0 or later with Valkey
Search 1.3.0 GA. For JSON indexes, install a compatible Valkey JSON module.
The package targets .NET 10 and .NET 11. Live compatibility verification is
pending; these are targets, not a verified deployment matrix.

Create the index, configure key prefixes and schema, and populate the
documents outside Nextorm. Give the context access to read index metadata
(`FT.INFO`), read module versions (`MODULE LIST`) and the Search result cap
(`CONFIG GET search.max-nonvector-search-results-fetched`), and run the relevant
search commands. Schema preflight checks the
mapping before the provider sends a data query; if the metadata is missing,
inaccessible, or incompatible, fix the index, permissions, or mapping rather
than expecting a key scan or client-side fallback.

For JSON Search projections, also grant `JSON.GET` on the indexed keys. The
provider reads only the projected JSON paths for the hits returned by Search.
It preserves Search's hit order, limit, score, and distance. A missing path
and an explicit JSON null are distinct. The two reads don't share a snapshot:
if a document changes, the projection uses the later field values and fails
if those values don't match the mapping. If the hit's document has disappeared
when read, the query fails instead of skipping it.

Use a trusted Valkey endpoint, restrict access to the indexed keys, and set
GLIDE request and server-side query timeouts. Canceling the caller doesn't
cancel server work. The provider limits outstanding GLIDE commands to 16 per
client, counting canceled waits until the underlying client command completes.
Reply limits apply after GLIDE receives the reply, not before it allocates.
Use process memory limits if the endpoint or its data isn't under your control.

See [Query a Valkey index](../guide/38-valkey-reader.md) for mapping and search
examples, numeric semantics, and paging restrictions.
