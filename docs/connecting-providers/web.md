# Web provider (OData)

Install `nextorm.web` for read-only queries against an OData v4 service:

```bash
dotnet add package nextorm.web
```

Import `NextORM.Core` and configure a `DataContextBuilder` with `UseOData`.
Register each model with `Map<T>(entitySet)` and use the exact service field names
in its `JsonPropertyName` attributes. See [Query an OData service](../guide/30-streaming-data.md#query-an-odata-service)
for an example and supported query shapes.

If you used `WebContext` or `WebQuery<T>` from the core package, add
`nextorm.web` and rebuild. These types keep the `NextORM.Core` namespace.
