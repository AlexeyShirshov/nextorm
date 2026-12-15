# OData metadata package (`nextorm.odata`)

`nextorm.odata` is a separate NuGet package that renders an OData `$metadata` document
(OData 4.0 CSDL) from a supplied Nextorm entity model: entity types, properties with their
EDM types, keys, enum types and declared navigations. It only generates the metadata
document — it does not host an OData service or process OData queries (to *query* an OData
service, use the [web provider](../connecting-providers/web.md) instead). Generation streams
the document through an `XmlWriter` straight into a caller-supplied `Stream`, `TextWriter`
or `XmlWriter` — serving `$metadata` needs no intermediate document string.

## Install

```sh
dotnet add package nextorm.odata
```

The package pulls in `nextorm.core`. No provider package is required: generation works from
the entity model alone and never touches a database.

## Generate `$metadata` from entity types

```csharp
using NextORM.Core;
using NextORM.OData;

var metadata = ODataMetadataGenerator.Generate("MyShop", typeof(Order), typeof(Line));
```

Each supplied type is resolved through the standard Nextorm metadata — the same attributes,
key conventions (`[Key]`, `Id`/`<TypeName>Id`) and cached mappings a query would use — and
becomes one entity type in the document; a keyed type also becomes one entity set, while a
keyless type gets no entity set (see *Keys* below):

```xml
<edmx:Edmx Version="4.0" xmlns:edmx="http://docs.oasis-open.org/odata/ns/edmx">
  <edmx:DataServices>
    <Schema Namespace="MyShop" xmlns="http://docs.oasis-open.org/odata/ns/edm">
      <EntityType Name="Order">
        <Key>
          <PropertyRef Name="Id" />
        </Key>
        <Property Name="Id" Type="Edm.Int32" Nullable="false" />
        <Property Name="CustomerName" Type="Edm.String" Nullable="true" />
        …
      </EntityType>
      <EntityContainer Name="Default">
        <EntitySet Name="Orders" EntityType="MyShop.Order" />
      </EntityContainer>
    </Schema>
  </edmx:DataServices>
</edmx:Edmx>
```

### Serve `$metadata` from a stream

To serve the document from a web endpoint, pass the response body stream: generation writes
through an `XmlWriter` directly into it, with no intermediate document string, and leaves the
stream open (flushed, not closed — it remains the caller's to dispose):

```csharp
app.MapGet("/$metadata", (HttpContext context) =>
{
    context.Response.ContentType = "application/edmx+xml";
    ODataMetadataGenerator.Generate("MyShop", context.Response.Body, typeof(Order), typeof(Line));
    return Task.CompletedTask;
});
```

The model is fully resolved and validated before the first byte is written, so a model error
leaves the destination untouched. The same destination overloads exist on `ODataModelBuilder`
(`Generate(Stream)`, `Generate(TextWriter)`, `Generate(XmlWriter)`); the parameterless
`Generate()` returning a `string` remains as a convenience for callers that already hold the
document as text.

## Supply the model explicitly

Use `ODataModelBuilder` when the model is not just a set of types — a fluent mapping, a
previously resolved `IEntityMetadata` (including non-default mapping variants), or custom
entity set/container names:

```csharp
var metadata = new ODataModelBuilder("MyShop")
    .Entity<Order>(cfg =>
    {
        cfg.Table("Orders");
        cfg.Property(o => o.Id).Key();
        cfg.Property(o => o.Total).DecimalPrecision(18, 2);
    })
    .Entity(typeof(Line), lineMetadata)   // an explicitly supplied IEntityMetadata
    .EntitySet("OrderSummaries", typeof(Order))
    .EntityContainer("Shop")
    .Generate();
```

## Naming rules

- **Entity type name** — the CLR type's simple name (`Order`).
- **Entity set name** — the mapped table name (`[Table("Orders")]` or a fluent `Table(...)`),
  or the CLR type name when the mapping declares no table. Override it with
  `EntitySet(name, entityType)`. Only keyed entity types get an entity set; an explicit
  `EntitySet(...)` for a keyless type fails loudly (see *Failures and limits*).
- **Property names** — the CLR property names. Column mapping is storage detail and does not
  rename OData properties.
- **Keys** — every property the model marks as a key, in model order (composite keys keep
  their order). A keyless entity emits no `Key` element and no `EntitySet`: an OData entity
  set requires a keyed entity type, so emitting one would make the document semantically
  invalid. Its entity type and properties are still emitted, and no key is invented.
- **Container** — named `Default` unless set with `EntityContainer(name)`.

## Type mapping

| CLR type | EDM type |
| --- | --- |
| `bool`, `byte`, `sbyte`, `short`, `int`, `long` | `Edm.Boolean`, `Edm.Byte`, `Edm.SByte`, `Edm.Int16`, `Edm.Int32`, `Edm.Int64` |
| `ushort`, `uint` | `Edm.Int32`, `Edm.Int64` (OData has no wider unsigned primitives) |
| `float`, `double`, `decimal` | `Edm.Single`, `Edm.Double`, `Edm.Decimal` (declared precision/scale become CSDL facets) |
| `string`, `char`, `Uri` | `Edm.String` |
| `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan` | `Edm.Guid`, `Edm.DateTimeOffset`, `Edm.DateTimeOffset`, `Edm.Date`, `Edm.TimeOfDay`, `Edm.Duration` |
| `byte[]` | `Edm.Binary` |
| enum | a generated `EnumType` in the schema (`[Flags]` enums get `IsFlags="true"`) |
| `List<T>`/arrays of a mapped type | `Collection(…)` |

Nullability comes from the declared model: `Nullable<T>` and `string?`-style annotations map
to `Nullable="true"`; a converter property is typed by its **provider** type (a JSON column
therefore appears as `Edm.String`, an enum-to-string converter as `Edm.String`).

Declared navigations (`[Relationship]` or fluent `HasMany`/`HasOne`) become
`NavigationProperty` elements; relationship declarations without a navigation property have
no OData representation and are skipped (their foreign-key properties are still emitted).

## Failures and limits

Generation fails loudly instead of emitting a wrong document:

- a mapped property type with no EDM mapping (for example `ulong`, or a nested object
  without a converter) throws `NotSupportedException` naming the property — map it with a
  value converter, declare it as a relationship, or exclude the entity;
- a range-pair property (`RangeColumns`) throws `NotSupportedException`;
- a nullable key property, a navigation to an entity outside the model, duplicated entity
  or entity set names, an explicit `EntitySet(...)` for a keyless entity type, and invalid
  CSDL identifiers throw `InvalidOperationException` / `ArgumentException` with the
  offending member in the message;
- dynamic-columns stores are not part of a fixed schema and are omitted.

The output is deterministic for a given model: UTF-8 CSDL 4.0 XML with CRLF line endings.
The `Stream` overload writes those UTF-8 bytes directly to the destination; the `string`
overload returns the same document as text. Generation is a pure function of the supplied
model and never queries a database.
