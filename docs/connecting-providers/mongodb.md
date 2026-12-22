# MongoDB

Use `nextorm.mongodb` to query and change documents in a single mapped collection with NextORM's query and write builders. You can use the same MongoDB client for NextORM and for operations you run directly through the driver.

**Before you begin:** [Quickstart](../getting-started/02-quickstart.md) · A reachable MongoDB server and a test database where you can read and write documents.

## Register the provider

Install `nextorm.mongodb` and import `NextORM.MongoDB`. Pass an `IMongoDatabase` from the MongoDB driver to `UseMongoDB`. The database you pass determines where NextORM reads and writes documents. Your application owns the client; disposing a NextORM context doesn't dispose it.

If you use [dependency injection](../getting-started/04-dependency-injection.md), register the provider with `services.AddNextOrmContext(builder => builder.UseMongoDB(database))`, where `database` comes from your shared client. Resolve `IDataContext` from the scope.

## Databases, collections, and C# types

A **collection** is a named group of BSON documents in a MongoDB database. Think of it as a table in SQL: each document is like a row, with named fields.

NextORM uses the type name as the collection name by default, so `From<Product>()` and the write builders for `Product` use the `Product` collection. If you store products in a collection named `products`, apply `[Table("products")]` from `System.ComponentModel.DataAnnotations.Schema` to the class. Use `[Column("name")]` to map an ordinary property to an existing BSON field with a different name.

Map exactly one non-generated key with `[Key]` or fluent mapping. NextORM always maps that property to `_id` and uses the driver's serializer for the property type. Match the key's C# type to the BSON values in the existing collection; a string key is stored as a BSON string. For whole-entity reads, a class needs a public parameterless constructor and the mapped properties need public setters. A missing or BSON `null` field reads as the default value of the property type.

## Insert, read, update, and delete a document

Run this example against an empty test database named `nextorm_demo`:

```csharp
using System.ComponentModel.DataAnnotations;
using MongoDB.Driver;
using NextORM.Core;
using NextORM.MongoDB;

using var client = new MongoClient("MONGODB_URI");
using var context = new DataContextBuilder()
    .UseMongoDB(client.GetDatabase("nextorm_demo"))
    .CreateDataContext();

var inserted = context.CreateInsertBuilder<Product>()
    .Value(p => p.Code, "P1").Value(p => p.Name, "Pen").Insert();
var name = context.From<Product>().Where(p => p.Code == "P1")
    .Select(p => p.Name).Single();
var updated = context.CreateUpdateBuilder<Product>().Set(p => p.Name, "Pencil")
    .Where(p => p.Code == "P1").Update();
var deleted = context.CreateDeleteBuilder<Product>()
    .Where(p => p.Code == "P1").Delete();

public sealed class Product
{
    [Key] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
```

Replace `MONGODB_URI` with your connection string. If the `Product` collection doesn't exist, MongoDB creates it on the first successful insert. The document looks like this immediately after `Insert()`:

```json
{ "_id": "P1", "Name": "Pen" }
```

Confirm that `inserted`, `updated`, and `deleted` are each `1`, and that `name` is `"Pen"`. The final call removes the document.

## Filter, sort, and page documents

Compare a direct mapped property with a literal or a captured local variable. You can use `==`, `!=`, `<`, `<=`, `>`, and `>=` where the property type allows them, and combine predicates with `&&`, `||`, and `!`. Use a consistent BSON type per field because MongoDB applies the comparison and sort rules.

With a populated `Product` collection and an open `context`, fetch the second page of products named `"Pen"`:

```csharp
var productName = "Pen";
var page = await context.From<Product>()
    .Where(p => p.Name == productName)
    .OrderBy(p => p.Code)
    .Offset(10).Limit(10)
    .Select(p => new { p.Code, p.Name })
    .ToListAsync(cancellationToken);
```

Pass your application's cancellation token as `cancellationToken`. MongoDB filters, sorts by the unique key, skips the first ten matches, and returns up to ten more. NextORM constructs the result from the selected fields. You can select the whole entity, a single property, or direct properties in a constructor or member initializer.

## Write behavior

The write builders report how many documents each operation affected:

| Operation | What to supply | Result |
|---|---|---|
| Insert | Explicit field values, including a non-null key | Number of inserted documents |
| Update | Constant `Set` assignments with a filter, or an entity with its key | Number of matched documents, including unchanged matches |
| Delete | A filter, an entity key, or explicit `All()` | Number of removed documents |

An update changes mapped fields without replacing the document. Unmapped fields are preserved, and you can't assign to `_id`. Use the synchronous or asynchronous terminals for each write. A delete without a predicate or explicit `All()` throws `InvalidOperationException` before sending a data command.

## Limits

The provider doesn't run raw SQL, joins, aggregates (including `Count`), or set operations. It doesn't support computed expressions in filters or projections, array or document comparisons, positional sorting, explicit null placement, returning or generated-key terminals, conflict handling, or ordered or bounded deletes. It doesn't expose `ITransactionManager`.

If an expression such as `p.Name.StartsWith("P")` throws `NotSupportedException`, use a supported property comparison or run that query through the MongoDB driver. NextORM doesn't fall back to evaluating unsupported expressions on the client.

Configured query filters are rejected. SQL-specific mappings (including schemas, value converters, generated columns, and mapping variants), routing, interceptors, and unacknowledged writes are also unsupported.

## Supported features

This table lists the features marked as supported for this provider in the [feature matrix](../features/feature-matrix.md). Follow a code for its description and guide.

| Category | Feature codes |
| --- | --- |
| Query composition | [`QCC-001`](../features/index.md#qcc-001), [`QCC-003`](../features/index.md#qcc-003), [`QCC-004`](../features/index.md#qcc-004), [`QCC-005`](../features/index.md#qcc-005) |
| Query execution | [`QEX-001`](../features/index.md#qex-001), [`QEX-002`](../features/index.md#qex-002), [`QEX-003`](../features/index.md#qex-003) |
| LINQ and repositories | [`QLN-001`](../features/index.md#qln-001), [`QLN-002`](../features/index.md#qln-002) |
| Data contexts | [`DCX-001`](../features/index.md#dcx-001), [`DCX-002`](../features/index.md#dcx-002), [`DCX-003`](../features/index.md#dcx-003) |
| Data mapping | [`DMP-001`](../features/index.md#dmp-001), [`DMP-002`](../features/index.md#dmp-002) |
| Data writes | [`DWR-001`](../features/index.md#dwr-001), [`DWR-002`](../features/index.md#dwr-002), [`DWR-003`](../features/index.md#dwr-003) |
| Engine extension contracts | [`SPE-001`](../features/index.md#spe-001) |
| Integrations and tools | [`PIN-005`](../features/index.md#pin-005) |

## See also

- [Provider support matrix](overview.md#support-matrix)
- [Dependency injection](../getting-started/04-dependency-injection.md)
