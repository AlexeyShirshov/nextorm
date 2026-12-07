# Web provider (OData)

Install `nextorm.web` for read-only queries against an OData v4 service:

```bash
dotnet add package nextorm.web
```

Import `NextORM.Core` and call `UseOData` on a `DataContextBuilder`. Pass the
base URL of a trusted service, preferably HTTPS, without an entity-set name,
credentials, query string, or fragment. Map models using the standard Nextorm
entity metadata.

If you used `WebContext` or `WebQuery<T>` from the core package, add
`nextorm.web` and rebuild. These types keep the `NextORM.Core` namespace.

See [Query an OData service](../guide/40-odata-queries.md) for mapping,
query examples, and read limits.
