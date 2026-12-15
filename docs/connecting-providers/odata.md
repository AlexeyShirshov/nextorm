# OData provider

Install `nextorm.odata` for read-only queries against an OData v4 service:

```bash
dotnet add package nextorm.odata
```

Import `NextORM.Core` and call `UseOData` on a `DataContextBuilder`. Pass the
base URL of a trusted service, preferably HTTPS, without an entity-set name,
credentials, query string, or fragment. Map models using the standard Nextorm
entity metadata.

If you used `WebContext` or `WebQuery<T>` from the core package, add
`nextorm.odata` and rebuild. These types keep the `NextORM.Core` namespace.

See the [OData guide](../guide/40-odata.md) for mapping,
query examples, and read limits.
