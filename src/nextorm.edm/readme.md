# nextorm.edm

Install:

```sh
dotnet add package nextorm.edm
```

Generate an EDMX document (CSDL 4.0) from a Nextorm entity model — the document OData
services serve as `$metadata`. This is an EDM exporter, not a protocol implementation: the
package only renders the EDM document:

```csharp
using NextORM.Core;
using NextORM.Edm;

var metadata = new EdmModelBuilder("MyApp")
    .Entity<Order>()
    .Entity<Line>()
    .Generate();
```

Or stream the document straight into a caller-owned stream — for example a web response body —
without materializing a string: the destination stays open and remains the caller's to dispose.

```csharp
EdmMetadataGenerator.Generate("MyApp", responseBodyStream, typeof(Order), typeof(Line));
```

Entity types, properties, EDM types, keys and declared navigations come from the supplied
Nextorm mapping (attributes, fluent `From<T>` configuration, or an explicitly built
`IEntityMetadata`). The document is an EDMX (CSDL 4.0) document.
