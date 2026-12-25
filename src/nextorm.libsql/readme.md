# Nextorm libSQL provider

Use `UseLibSql` for direct SQL to a network `sqld` or for a local replica with explicit pull and push. No SQLite context or Turso Cloud account is required. For routed and sharded contexts, use the parameterless `UseLibSql()` overload and let the topology supply direct connection strings; replica options in a routed or sharded context are refused by name.

See the [libSQL provider guide](https://alexeyshirshov.github.io/nextorm/connecting-providers/libsql.html) for connection strings, sync behavior, and limitations.
