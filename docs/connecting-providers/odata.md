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

## Supported features

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-002`](../features/index.md#qcc-002), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005), [`QCC-011`](../features/index.md#qcc-011) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003) |
| Query functions | [`QFN-001`](../features/index.md#qfn-001), [`QFN-002`](../features/index.md#qfn-002) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002) |
| Commands and batches | [`DCM-005`](../features/index.md#dcm-005) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001) |
| Integrations and tools | [`PIN-005`](../features/index.md#pin-005) |
