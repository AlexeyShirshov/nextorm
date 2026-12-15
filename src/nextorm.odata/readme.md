# nextorm.odata

Install:

```sh
dotnet add package nextorm.odata
```

Generate an OData `$metadata` (CSDL) document from a Nextorm entity model — no OData
service hosting, the package only renders the metadata document:

```csharp
using NextORM.Core;
using NextORM.OData;

var metadata = new ODataModelBuilder("MyApp")
    .Entity<Order>()
    .Entity<Line>()
    .Generate();
```

Or stream the document straight into a caller-owned stream — for example a web response body —
without materializing a string: the destination stays open and remains the caller's to dispose.

```csharp
ODataMetadataGenerator.Generate("MyApp", responseBodyStream, typeof(Order), typeof(Line));
```

Entity types, properties, EDM types, keys and declared navigations come from the supplied
Nextorm mapping (attributes, fluent `From<T>` configuration, or an explicitly built
`IEntityMetadata`). The document is OData 4.0 CSDL.
